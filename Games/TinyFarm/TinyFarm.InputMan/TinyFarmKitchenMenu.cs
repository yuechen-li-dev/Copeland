using InputMan.Core;
using TinyFarm.Core;
using static TinyFarm.InputMan.TinyFarmMenuMessage;
using Kind = TinyFarm.InputMan.TinyFarmMenuCommand;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public KitchenTechnique Technique => Screen == TinyFarmScreen.Crafting
        ? CraftingState.Technique : KitchenTechnique.Home;
    public bool Experimenting => Technique != KitchenTechnique.Home;
    public CookingRecipeDefinition[] KitchenPages => TinyFarmKitchen.Pages(State, Definitions);
    public CookingRecipeId? PinnedNote => CraftingState.Pinned;
    public string KitchenAdvice => CraftingState.Advice;
    public int DiscoveryCount => KitchenPages.Count(page => Learned(page.Id));
    public bool Learned(CookingRecipeId recipe) =>
        State.Actor(TinyFarmIds.Player).Rpg?.Crafting?.Knows(recipe) == true;

    public ItemDefinition[] Pantry => KitchenPages.SelectMany(recipe => recipe.Inputs)
        .Select(input => input.Product).Distinct().Select(Definitions.Item)
        .Where(item => !TinyFarmNaturalist.Unknown(State, item.Id))
        .OrderBy(item => item.Name, StringComparer.Ordinal).ToArray();

    public CookingRecipeDefinition? VisibleDish
    {
        get
        {
            var quote = CraftQuote;
            return quote.Known ? quote.Recipe : null;
        }
    }

    private void ToggleKitchen()
    {
        if (!TinyFarmKitchen.Open(State))
        {
            return;
        }
        CraftingState.Technique = Experimenting ? KitchenTechnique.Home : KitchenTechnique.Hearth;
        ClearCounter();
        if (Experimenting)
        {
            CraftingState.Pinned = KitchenPages[0].Id;
            CraftingState.IngredientRow = -2;
            Status = "Choose a note for a clue, or try a combination of your own.";
        }
        else
        {
            Status = "Select a home recipe or press X to experiment.";
        }
    }

    private void ClearCounter()
    {
        CraftInputCounts.Clear();
        SelectedCraftRecipe = null;
        CraftingState.IngredientRow = -1;
        CraftingState.Pinned = null;
        CraftingState.Advice = "";
    }

    // Two rows above the pantry select technique and notebook page respectively.
    private void HandleKitchenInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiConfirm))
        {
            HandleKitchenAction(new Command(Kind.Craft));
            return;
        }
        int step = (input.WasPressed(GameControls.UiDown) ? 1 : 0) - (input.WasPressed(GameControls.UiUp) ? 1 : 0);
        var pantry = Pantry;
        CraftingState.IngredientRow = Math.Clamp(IngredientRow + step, -2, pantry.Length - 1);
        int turn = (input.WasPressed(GameControls.UiRight) ? 1 : 0) - (input.WasPressed(GameControls.UiLeft) ? 1 : 0);
        if (turn == 0)
        {
            return;
        }
        if (IngredientRow == -2)
        {
            int index = ((int)Technique - 1 + turn + 4) % 4;
            HandleKitchenAction(new Method((KitchenTechnique)(index + 1)));
        }
        else if (IngredientRow == -1)
        {
            var pages = KitchenPages;
            int current = Array.FindIndex(pages, page => page.Id == PinnedNote);
            int next = (current + turn + pages.Length) % pages.Length;
            HandleKitchenAction(new Recipe(pages[next].Id));
        }
        else
        {
            HandleKitchenAction(new Ingredient(pantry[IngredientRow].Id, turn));
        }
    }

    private void HandleKitchenAction(TinyFarmMenuMessage action)
    {
        switch (action)
        {
            case Method(var method) when method != KitchenTechnique.Home && Enum.IsDefined(method):
                CraftingState.Technique = method;
                CraftingState.IngredientRow = -2;
                CounterChanged();
                break;
            case Recipe(var id) when KitchenPages.FirstOrDefault(page => page.Id == id) is { } recipe:
                ClearCounter();
                CraftingState.Pinned = id;
                Status = "Follow the clue or try another approach.";
                if (Learned(id))
                {
                    CraftingState.Technique = recipe.Note!.Technique;
                    SelectedCraftRecipe = id;
                    foreach (var input in recipe.Inputs)
                    {
                        CraftInputCounts[input.Product] = input.Count;
                    }
                    Status = "Recipe recalled. Check your supplies before cooking.";
                }
                break;
            case Ingredient(var product, var delta) when delta is 1 or -1:
                int index = Array.FindIndex(Pantry, item => item.Id == product);
                if (index < 0)
                {
                    return;
                }
                CraftingState.IngredientRow = index;
                if (delta > 0)
                {
                    CraftInputCounts[product] = 1;
                }
                else
                {
                    CraftInputCounts.Remove(product);
                }
                CounterChanged();
                break;
            case Command(Kind.Experiment):
                ClearCounter();
                Status = "Counter cleared. Nothing spent.";
                break;
            case Command(Kind.Craft) when CraftStation is SceneObjectId station:
                if (CraftInputCounts.Count > 0 && CraftQuote.IngredientsAvailable)
                {
                    if (State.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent < CraftQuote.SpiritCost)
                    {
                        Status = "Eat a meal or rest before trying that combination.";
                        return;
                    }
                    Execute(new CraftIntent(station, CraftInputs, SelectedCraftRecipe, Technique));
                }
                break;
            case Command(Kind.Eat) when VisibleDish is { } dish:
                Execute(new EatIntent(dish.OutputProduct));
                break;
        }
    }

    private void CounterChanged()
    {
        CraftingState.Advice = "";
        SelectedCraftRecipe = VisibleDish?.Id;
        Status = "Test one of each selected ingredient. A miss costs 2 SP and keeps your ingredients.";
    }

    private void KitchenFeedback(IntentResult result)
    {
        if (result.Reason == IntentReason.ExperimentFailed)
        {
            CraftingState.Advice = TinyFarmKitchen.Advice(State, Definitions, Technique, CraftInputs, PinnedNote);
            Status = "Spent 2 SP. Ingredients kept. Change a technique or ingredient to try again.";
            return;
        }
        if (result.Reason != IntentReason.None)
        {
            Status = result.Reason switch
            {
                IntentReason.InventoryFull => "Your bag is full. Make room for the result. Nothing spent.",
                IntentReason.InsufficientSpirit => "Exhausted. Your ingredients are safe. Eat or rest to recover.",
                _ => "Check the ingredients and try again. Nothing spent."
            };
            return;
        }
        var cooked = result.Events.Single(item => item.Kind == GameEventKind.RecipeCooked);
        var spent = result.Events.Single(item => item.Kind == GameEventKind.SpiritSpent);
        string name = Definitions.Item(cooked.Product!.Value).Name;
        bool discovery = result.Events.Any(item => item.Kind == GameEventKind.RecipeLearned);
        CraftingState.Pinned = cooked.Recipe;
        SelectedCraftRecipe = cooked.Recipe;
        CraftingState.Advice = "";
        Status = discovery
            ? $"Discovered {name}!   /   {spent.Amount} SP   /   Saved in your notebook."
            : $"Made {name}.   /   {spent.Amount} SP   /   Ready in your bag.";
    }
}
