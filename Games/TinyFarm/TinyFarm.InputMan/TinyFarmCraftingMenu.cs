using InputMan.Core;
using TinyFarm.Core;
using static TinyFarm.InputMan.TinyFarmMenuMessage;
using Kind = TinyFarm.InputMan.TinyFarmMenuCommand;

namespace TinyFarm.InputMan;

/// <summary>Staging is a transient preview, never a second inventory.</summary>
public sealed partial class TinyFarmGame
{
    private TinyFarmCraftingViewState CraftingState => UiScope.GetOrCreate(TinyFarmUiStateKeys.Crafting, () => new TinyFarmCraftingViewState());
    private Dictionary<ProductId, int> CraftInputCounts => CraftingState.Inputs;
    public SceneObjectId? CraftStation
    {
        get => CraftingState.Station;
        private set => CraftingState.Station = value;
    }
    public CookingRecipeId? SelectedCraftRecipe
    {
        get => CraftingState.SelectedRecipe;
        private set => CraftingState.SelectedRecipe = value;
    }
    public IReadOnlyList<CookingRecipeInput> CraftInputs => CraftInputCounts.OrderBy(pair => pair.Key.Value, StringComparer.Ordinal)
        .Select(pair => new CookingRecipeInput(pair.Key, pair.Value)).ToArray();
    public TinyFarmCraftQuote CraftQuote => TinyFarmCrafting.Quote(State, Definitions, TinyFarmIds.Player, CraftInputs, Technique);

    public int IngredientRow => CraftingState.IngredientRow;

    // Sprite index in the kitchen atlas. Salted soup shares the broth illustration.
    private static readonly CookingRecipeId[] DishSprites =
    [
        TinyFarmCraftingContent.Recipe, TinyFarmIds.SauteedHenOfTheWoodsRecipe, TinyFarmEconomyContent.Pickles,
        TinyFarmEconomyContent.Rolls, TinyFarmEconomyContent.Stew, TinyFarmEconomyContent.Roast, TinyFarmVine.Slaw,
        TinyFarmProvisioner.Breakfast
    ];

    public static int DishArt(CookingRecipeId id) => Array.IndexOf(DishSprites, id);

    public IEnumerable<CookingRecipeDefinition> StoveRecipes => Definitions.CookingRecipes
        .Where(recipe => recipe.Crafting is not null && recipe.Note is null && TinyFarmBreakfast.Find(recipe.Id) is null)
        .OrderBy(recipe => recipe.Id == TinyFarmIds.SauteedHenOfTheWoodsRecipe ? -1 : DishArt(recipe.Id));

    public ItemDefinition[] StoveIngredients()
    {
        bool calendar = State.Version >= TinyFarmState.CalendarSaveVersion;
        return Definitions.Items.Where(item => item.Food is null && !TinyFarmNaturalist.Unknown(State, item.Id) &&
                (!calendar || IsRecipeIngredient(item.Id)) &&
                (State.ProductCount(TinyFarmIds.Player, item.Id) > 0 || CraftInputCounts.ContainsKey(item.Id)
                    || TinyFarmCrafting.IsSupplied(Definitions, item.Id)))
            .OrderBy(item => item.Name, StringComparer.Ordinal)
            .Take(9)
            .ToArray();
    }

    private bool IsRecipeIngredient(ProductId product)
    {
        return StoveRecipes.Any(recipe =>
            recipe.Inputs.Any(input => input.Product == product) ||
            recipe.Crafting?.Modifiers.Any(modifier => modifier.Ingredient == product) == true);
    }

    private void HandleCraftInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.CirclePage) || input.WasPressed(GameControls.FruitPage))
        {
            ToggleBreakfast();
            return;
        }
        if (AtBreakfast)
        {
            HandleBreakfastInput(input);
            return;
        }
        if (input.WasPressed(GameControls.Kitchen))
        {
            ToggleKitchen();
            return;
        }
        if (Experimenting)
        {
            HandleKitchenInput(input);
            return;
        }
        if (input.WasPressed(GameControls.UiConfirm))
        {
            if (CraftInputCounts.Count > 0 && CraftQuote.IngredientsAvailable)
            {
                DispatchMenu(TinyFarmUiActions.Craft);
            }
            return;
        }
        int vertical = (input.WasPressed(GameControls.UiDown) ? 1 : 0) - (input.WasPressed(GameControls.UiUp) ? 1 : 0);
        int horizontal = (input.WasPressed(GameControls.UiRight) ? 1 : 0) - (input.WasPressed(GameControls.UiLeft) ? 1 : 0);
        if (vertical == 0 && horizontal == 0)
        {
            return;
        }
        ItemDefinition[] ingredients = StoveIngredients();
        CraftingState.IngredientRow = Math.Clamp(IngredientRow + vertical, -1, ingredients.Length - 1);
        if (horizontal == 0)
        {
            return;
        }
        if (IngredientRow >= 0)
        {
            ProductId product = ingredients[IngredientRow].Id;
            DispatchMenu(horizontal > 0 ? TinyFarmUiActions.AddIngredients[product] : TinyFarmUiActions.RemoveIngredients[product]);
            return;
        }
        // One stop per known recipe, plus the empty experiment at the end.
        TinyFarmCraftingProgress progress = State.Actor(TinyFarmIds.Player).Rpg!.Crafting!;
        CookingRecipeId?[] recipes = StoveRecipes
            .Where(recipe => progress.Knows(recipe.Id))
            .Select(recipe => (CookingRecipeId?)recipe.Id)
            .Append(null)
            .ToArray();
        int current = Array.IndexOf(recipes, SelectedCraftRecipe);
        int next = (current + horizontal + recipes.Length) % recipes.Length;
        DispatchMenu(recipes[next] is CookingRecipeId id ? TinyFarmUiActions.Recipes[id] : TinyFarmUiActions.Experiment);
    }

    private void HandleCraftAction(TinyFarmMenuMessage action)
    {
        if (action is Command(Kind.Breakfast))
        {
            ToggleBreakfast();
            return;
        }
        if (AtBreakfast)
        {
            HandleBreakfastAction(action);
            return;
        }
        if (action is Command(Kind.Kitchen))
        {
            ToggleKitchen();
            return;
        }
        if (Experimenting)
        {
            HandleKitchenAction(action);
            return;
        }
        switch (action)
        {
            case Command(Kind.Experiment):
                CraftingState.IngredientRow = -1;
                SelectedCraftRecipe = null;
                CraftInputCounts.Clear();
                break;
            case Command(Kind.FirstLearnedRecipe):
                StageCraftRecipe(null);
                break;
            case Recipe(var recipe):
                StageCraftRecipe(recipe);
                break;
            case Ingredient(var product, var delta) when delta is -1 or 1:
                if (!Definitions.Items.Any(item => item.Id == product)
                    || State.Version >= TinyFarmState.EconomySaveVersion && !IsRecipeIngredient(product))
                {
                    return;
                }
                int available = TinyFarmCrafting.IsSupplied(Definitions, product) ? 99 : State.ProductCount(TinyFarmIds.Player, product);
                int count = Math.Clamp(CraftInputCounts.GetValueOrDefault(product) + delta, 0, Math.Min(99, available));
                if (count == 0)
                {
                    CraftInputCounts.Remove(product);
                }
                else
                {
                    CraftInputCounts[product] = count;
                }
                if (SelectedCraftRecipe is not null && CraftQuote.Recipe?.Id != SelectedCraftRecipe)
                {
                    SelectedCraftRecipe = null;
                }
                break;
            case Command(Kind.Craft) when CraftStation is SceneObjectId station:
                Execute(new CraftIntent(station, CraftInputs, SelectedCraftRecipe));
                break;
            case Command(Kind.Eat) when CraftQuote.Output is ProductId output:
                Execute(new EatIntent(output));
                break;
        }
    }

    private void StageCraftRecipe(CookingRecipeId? wanted)
    {
        CookingRecipeDefinition? recipe = StoveRecipes.FirstOrDefault(candidate =>
            (wanted is null || candidate.Id == wanted)
            && State.Actor(TinyFarmIds.Player).Rpg?.Crafting?.Knows(candidate.Id) == true);
        if (recipe is null)
        {
            return;
        }
        CraftingState.IngredientRow = -1;
        SelectedCraftRecipe = recipe.Id;
        CraftInputCounts.Clear();
        foreach (CookingRecipeInput input in recipe.Inputs)
        {
            CraftInputCounts[input.Product] = input.Count;
        }
    }

    private void ApplyCraftingFeedback(GameIntent intent, IntentResult result)
    {
        if (State.Version < TinyFarmState.CraftingSaveVersion)
        {
            return;
        }
        GameEvent? opened = result.Events.FirstOrDefault(item => item.Kind == GameEventKind.CraftingStationOpened);
        if (opened?.SceneObject is SceneObjectId station)
        {
            uiFlow.ReturnTo(TinyFarmScreen.Playing);
            uiFlow.Push(TinyFarmScreen.Crafting);
            CraftStation = station;
            CraftingState.Breakfast = null;
            Status = TinyFarmKitchen.Open(State)
                ? "Press X to try Amaru's kitchen notes or select a home recipe here."
                : "Select a recipe or try one turnip and one water. The stove supplies water.";
        }
        else if (result.Events.Any(item => item.Kind == GameEventKind.ItemTaken))
        {
            GameEvent taken = result.Events.First(item => item.Kind == GameEventKind.ItemTaken);
            if (taken.Item == TinyFarmIds.WildMint)
            {
                Status = "Wild mint, tucked away for Mara's supper.";
            }
            else
            {
                Status = taken.Item is ItemId item ? "Picked up " + State.Item(item).Name + ". Open I to read or use it." : "Item collected.";
            }
        }
        else if (result.Events.Any(item => item.Kind == GameEventKind.ForageGathered))
        {
            var gathered = result.Events.First(item => item.Kind == GameEventKind.ForageGathered);
            if (TinyFarmWild.Patches.FirstOrDefault(p => p.Node.Id == gathered.ForageNode) is { } patch)
            {
                if (TinyFarmNaturalist.Unknown(State, patch.Item.Id))
                {
                    string step = TinyFarmNaturalist.Book(State).Rank >= 2
                        ? "U   Compare the sketch." : "Meet Rowan in Bramble Glade.";
                    Status = $"{TinyFarmNaturalist.Name(State, patch.Item)} x{gathered.Amount}   /   Sketch saved. {step}";
                    return;
                }
                var friend = State.Actor(patch.Favourite);
                int pressure = State.ForageNode(patch.Node.Id).Pressure;
                string tip = pressure > WildGrowth.PickCost
                    ? $"Rest for {pressure - WildGrowth.PickCost + 1} dawns."
                    : "Leave it three dawns for full strength.";
                var grade = TinyFarmNaturalist.Book(State).Find(patch.Item.Id)!.LastGrade;
                Status = $"{grade} {patch.Item.Name} x{gathered.Amount}   /   {friend.Name} likes these. {tip}";
                return;
            }
            bool mushrooms = gathered.Product == TinyFarmIds.HenOfTheWoods;
            Status = mushrooms
                ? "Hen-of-the-woods gathered. Saute it at your stove."
                : "Ingredients gathered. Bring them to the stove.";
        }
        else if (intent is CraftIntent && Experimenting)
        {
            KitchenFeedback(result);
        }
        else if (intent is CraftIntent)
        {
            Status = result.Reason switch
            {
                IntentReason.InsufficientSpirit => "Not enough SP. Exhausted; ingredients retained. Eat or rest before trying again.",
                IntentReason.ExperimentFailed => "No recipe matched. 2 SP spent; ingredients retained.",
                IntentReason.MissingIngredient => "Missing ingredients. Nothing spent.",
                IntentReason.InventoryFull => "Make space for the finished dish. Nothing spent.",
                _ when result.Status == IntentResultStatus.Rejected => "Craft rejected: " + result.Reason + ". Nothing spent.",
                _ => "Cooked! " + (result.Events.Any(item => item.Kind == GameEventKind.RecipeLearned) ? "Recipe discovered. " : "")
                    + result.Events.Where(item => item.Kind == GameEventKind.SpiritSpent).Sum(item => item.Amount) + " SP spent   /   "
                    + result.Events.Where(item => item.Kind == GameEventKind.SkillPracticed && item.Skill == TinyFarmSkill.Cooking).Sum(item => item.Amount) + " cooking XP."
            };
        }
        else if (intent is ReadRecipeIntent)
        {
            Status = result.Status switch
            {
                IntentResultStatus.Rejected => "Read failed: " + result.Reason,
                IntentResultStatus.NoOp => "Recipe already learned. Visit the stove to cook.",
                _ => "Recipe learned. Visit the stove to cook."
            };
        }
        else if (intent is EatIntent)
        {
            GameEvent? meal = result.Events.FirstOrDefault(item => item.Kind == GameEventKind.PlayerHealed);
            int spirit = result.Events.Where(item => item.Kind == GameEventKind.SpiritRecovered).Sum(item => item.Amount);
            Status = meal?.Product is ProductId food
                ? $"{Definitions.Item(food).Name} restored {meal.Amount} HP and {spirit} SP."
                : "No food needed or available.";
        }
    }
}
