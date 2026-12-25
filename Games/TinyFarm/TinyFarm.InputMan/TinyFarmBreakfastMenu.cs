using InputMan.Core;
using TinyFarm.Core;
using static TinyFarm.InputMan.TinyFarmMenuMessage;
using Kind = TinyFarm.InputMan.TinyFarmMenuCommand;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public bool AtBreakfast => Screen == TinyFarmScreen.Crafting && CraftingState.Breakfast is not null;
    public BreakfastPage BreakfastPage => CraftingState.Breakfast!;
    public int BreakfastCount => TinyFarmBreakfast.Plates.Count(plate => Learned(plate.Recipe));
    public BreakfastPlate BreakfastDish => BreakfastPage.Plates.Single(plate => plate.Matches(CraftInputs));
    public CookingRecipeInput? BreakfastChoice(int slot) => CraftingState.BreakfastChoices[slot];

    private void ToggleBreakfast()
    {
        if (!TinyFarmBreakfast.Enabled(State))
        {
            return;
        }
        if (AtBreakfast)
        {
            CraftingState.Breakfast = null;
            ClearCounter();
            Status = "Home recipes   /   T for the breakfast table.";
            return;
        }
        CraftingState.Technique = KitchenTechnique.Home;
        ChooseBreakfast(TinyFarmBreakfast.Pages[0]);
    }

    private bool OnHand(CookingRecipeInput input) =>
        TinyFarmCrafting.IsSupplied(Definitions, input.Product)
        || State.ProductCount(TinyFarmIds.Player, input.Product) >= input.Count;

    private void ChooseBreakfast(BreakfastPage page, BreakfastPlate? requested = null)
    {
        ClearCounter();
        CraftingState.Breakfast = page;
        // Start with a dish we can actually make, preferring a new discovery.
        var plate = requested ?? page.Plates
            .Where(candidate => candidate.Slots.All(slot => slot.Length == 0
                || slot.Any(input => TinyFarmBreakfast.Available(State, input.Product))))
            .OrderBy(candidate => candidate.Slots.Count(slot => slot.Length != 0 && !slot.Any(OnHand)))
            .ThenBy(candidate => Learned(candidate.Recipe))
            .First();

        for (int i = 0; i < plate.Slots.Length; i++)
        {
            var options = plate.Slots[i].Where(input => TinyFarmBreakfast.Available(State, input.Product));
            CraftingState.BreakfastChoices[i] = options.FirstOrDefault(OnHand) ?? options.FirstOrDefault();
        }
        StageBreakfast();
    }

    private void StageBreakfast()
    {
        CraftInputCounts.Clear();
        foreach (var input in CraftingState.BreakfastChoices)
        {
            if (input is not null)
            {
                CraftInputCounts.Add(input.Product, input.Count);
            }
        }
        var dish = BreakfastDish;
        SelectedCraftRecipe = Learned(dish.Recipe) ? dish.Recipe : null;
        var missing = CraftInputs.FirstOrDefault(input => !OnHand(input));
        if (missing is not null)
        {
            Status = $"Need {missing.Count} {Definitions.Item(missing.Product).Name}. " + BreakfastSource(missing.Product);
        }
        else if (State.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent < CraftQuote.SpiritCost)
        {
            Status = "Too tired to cook. Eat or rest first.";
        }
        else
        {
            Status = SelectedCraftRecipe is null
                ? "Cook once to record this dish. Bram serves a rotating selection from your book."
                : "Recipe learned. Swap an ingredient to try another version.";
        }
    }

    private static string BreakfastSource(ProductId id)
    {
        if (TinyFarmProvisioner.Stock.Any(item => item.Product == id))
        {
            return "Hilda takes coins or feed at the red door, 08:00 to 18:00.";
        }
        return id.Value switch
        {
            "stoneground-flour" => "Buy wheat at Sela's and grind it at Willow Mill.",
            "apple" or "pear" or "grapes" => "Pick ripe fruit in your orchard.",
            "pineapple" or "cured-vanilla" => "Check the conservatory and curing tray.",
            "blossom-honey" => "Trade with Lale at Willow Landing.",
            "bell-pepper" => "Check Sela's shelves for peppers.",
            _ => "Use the arrows to substitute another harvest from your bag."
        };
    }

    private void SwapBreakfast(int slot, int step)
    {
        var choices = BreakfastPage.Choices(State, slot);
        int index = Array.IndexOf(choices, BreakfastChoice(slot));
        CraftingState.IngredientRow = slot;
        CraftingState.BreakfastChoices[slot] = choices[(index + step + choices.Length) % choices.Length];
        StageBreakfast();
    }

    private void HandleBreakfastInput(InputFrame input)
    {
        int row = IngredientRow;
        if (input.WasPressed(GameControls.UiDown))
        {
            row = row == 2 ? -1 : row + 1;
        }
        if (input.WasPressed(GameControls.UiUp))
        {
            row = row == -1 ? 2 : row - 1;
        }
        CraftingState.IngredientRow = row;
        int step = (input.WasPressed(GameControls.UiRight) ? 1 : 0) - (input.WasPressed(GameControls.UiLeft) ? 1 : 0);
        if (step != 0 && row < 0)
        {
            var pages = TinyFarmBreakfast.Pages;
            ChooseBreakfast(pages[((int)BreakfastPage.Family + step + pages.Length) % pages.Length]);
        }
        else if (step != 0)
        {
            SwapBreakfast(row, step);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            DispatchMenu(TinyFarmUiActions.Craft);
        }
        else if (input.WasPressed(GameControls.BrewStyle))
        {
            DispatchMenu(TinyFarmUiActions.Eat);
        }
    }

    private void HandleBreakfastAction(TinyFarmMenuMessage message)
    {
        switch (message)
        {
            case Breakfast(var family) when Enum.IsDefined(family):
                ChooseBreakfast(TinyFarmBreakfast.Pages[(int)family]);
                break;
            case Swap(var slot, var step) when slot is >= 0 and < 3 && step is -1 or 1:
                SwapBreakfast(slot, step);
                break;
            case Recipe(var id) when Learned(id) && BreakfastPage.Plates.FirstOrDefault(p => p.Recipe == id) is { } dish:
                ChooseBreakfast(BreakfastPage, dish);
                break;
            case Command(Kind.Craft) when CraftStation is SceneObjectId station:
                if (!CraftQuote.IngredientsAvailable || State.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent < CraftQuote.SpiritCost)
                {
                    StageBreakfast();
                    return;
                }
                Execute(new CraftIntent(station, CraftInputs, SelectedCraftRecipe));
                if (Learned(BreakfastDish.Recipe))
                {
                    SelectedCraftRecipe = BreakfastDish.Recipe;
                }
                break;
            case Command(Kind.Eat) when CraftQuote.Output is ProductId output:
                Execute(new EatIntent(output));
                break;
        }
    }
}
