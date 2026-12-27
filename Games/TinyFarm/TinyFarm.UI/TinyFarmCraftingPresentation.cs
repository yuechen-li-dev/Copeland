using Machina.Core.Actions;
using Machina.Core.Authoring;
using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Standard.Authoring;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void Crafting(List<UiNode> nodes, TinyFarmGame game)
    {
        TinyFarmRpgProfile profile = game.State.Actor(TinyFarmIds.Player).Rpg!;
        TinyFarmCraftQuote quote = game.CraftQuote;
        nodes.Add(StandardUI.Panel(44, 56, 1192, 612, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.StovePanel], style: TinyFarmUiTheme.Panel(TinyFarmUiTheme.MenuBackground)));
        nodes.Add(StandardUI.Label("HOME / COOKING", 66, 78, 900, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.StoveTitle],
            size: TextSize.H1, color: TinyFarmUiTheme.Accent));
        nodes.Add(StandardUI.Label($"SP {profile.SpiritCurrent}/{profile.SpiritMaximum}   Cooking {TinyFarmCrafting.Rank(profile, TinyFarmSkill.Cooking)}   /   world paused", 68, 120, 960, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.StoveSummary],
            size: TextSize.Md, color: TinyFarmUiTheme.Text));
        if (TinyFarmBreakfast.Enabled(game.State))
        {
            nodes.Add(StandardUI.Button("Breakfast / T", TinyFarmUiActions.Breakfast, 592, 80, 182,
                style: TinyFarmUiTheme.Button()));
        }
        if (TinyFarmKitchen.Open(game.State))
        {
            nodes.Add(StandardUI.Button("Kitchen / X", TinyFarmUiActions.Kitchen, 790, 80, 209,
                style: TinyFarmUiTheme.Button()));
        }
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1022, 80, 190,
            style: TinyFarmUiTheme.Button()));
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.StovePanel];
        nodes.Add(StandardUI.Label("RECIPE BOOK", 72, 167, 310, id: key.Child("book"), color: TinyFarmUiTheme.Accent));
        int row = 0;
        foreach (CookingRecipeDefinition recipe in game.StoveRecipes)
        {
            int y = 200 + row * 51;
            string name = game.Definitions.Item(recipe.OutputProduct).Name;
            bool known = profile.Crafting!.Knows(recipe.Id);
            bool selected = game.SelectedCraftRecipe == recipe.Id;
            nodes.Add(StandardUI.Button(name, TinyFarmUiActions.Recipes[recipe.Id], 124, y, 260,
                disabled: !known, style: TinyFarmUiTheme.Button(selected, !known)));
            if (!known)
            {
                string unlock = "Harvest " + string.Join(" or ", game.Definitions.Crops
                    .Where(crop => crop.HarvestRecipe == recipe.Id).Select(crop => crop.Id.Value));
                if (recipe.Id == TinyFarmProvisioner.Breakfast)
                {
                    unlock = "Buy bacon or eggs from Hilda";
                }
                if (recipe.Id == TinyFarmVine.Slaw)
                {
                    unlock = "Collect fruit vinegar";
                }
                if (recipe.Id == TinyFarmCraftingContent.Recipe)
                {
                    unlock = "Read the card at home";
                }
                if (recipe.Id == TinyFarmIds.SauteedHenOfTheWoodsRecipe)
                {
                    unlock = "Mara after Old Burrow";
                }
                nodes.Add(StandardUI.Label(unlock, 124, y + 35, 290, id: key.Child("unlock" + row),
                    size: TextSize.Sm, color: TinyFarmUiTheme.Text));
            }
            row++;
        }
        string clear = TinyFarmKitchen.Open(game.State) ? "Clear home recipe" : "Experiment / clear";
        nodes.Add(StandardUI.Button(clear, TinyFarmUiActions.Experiment, 316, 80, 260,
            style: TinyFarmUiTheme.Button(selected: game.SelectedCraftRecipe is null)));

        ItemDefinition[] ingredients = game.StoveIngredients();
        UiTableColumn[] columns = [new("Ingredient", 205), new("Have", 72), new("Use", 60)];
        UiTableRow[] rows = ingredients.Select((item, index) => new UiTableRow(TinyFarmUiIds.Ingredients[item.Id],
            [item.Name, TinyFarmCrafting.IsSupplied(game.Definitions, item.Id) ? "Free" : game.State.ProductCount(TinyFarmIds.Player, item.Id).ToString(),
                (game.CraftInputs.SingleOrDefault(input => input.Product == item.Id)?.Count ?? 0).ToString()],
            TinyFarmUiActions.AddIngredients[item.Id], game.IngredientRow == index)).ToArray();
        nodes.Add(UI.Anchor(UiDataTable.Build(TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftInputs], columns, rows, colors: TableColors),
            left: 407, top: 164, width: 337, height: 360));
        for (int index = 0; index < ingredients.Length; index++)
        {
            nodes.Add(StandardUI.Button("-", TinyFarmUiActions.RemoveIngredients[ingredients[index].Id], 750, 200 + index * 34, 42,
                style: TinyFarmUiTheme.Button()));
        }
        nodes.Add(StandardUI.Label("Click a row to add one.", 410, 533, 380, id: key.Child("add"), color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Label("Water comes from the stove.", 410, 562, 380, id: key.Child("water"), color: TinyFarmUiTheme.Text));

        ItemDefinition? dish = quote.Output is ProductId product ? game.Definitions.Item(product) : null;
        nodes.Add(StandardUI.Panel(811, 156, 398, 435, id: key.Child("preview"), style: TinyFarmUiTheme.Panel(0x102820FF)));
        nodes.Add(StandardUI.Label(dish?.Name ?? "Test kitchen", 830, 178, 363,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftResult], size: TextSize.H1, color: TinyFarmUiTheme.Accent));
        if (dish?.Food is TinyFarmFoodEffect food)
        {
            int raw = game.CraftInputs.Sum(input => input.Count * TinyFarmMarket.NextPrice(game.State, game.Definitions.Item(input.Product)));
            nodes.Add(StandardUI.Label($"+{food.HealthRestore} HP    +{food.SpiritRestore} SP", 835, 347, 358,
                id: TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftFood], color: TinyFarmUiTheme.Accent));
            nodes.Add(StandardUI.Label($"Ship dish {dish.SellPrice}c   /   Raw {raw}c", 835, 379, 358,
                id: key.Child("sale"), color: TinyFarmUiTheme.Text));
            nodes.Add(StandardUI.Label(quote.Known ? "Learned recipe" : "New discovery   +50% SP cost", 835, 412, 358,
                id: TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftKnowledge], color: TinyFarmUiTheme.Text));
        }
        else
        {
            nodes.Add(StandardUI.Label("Try turnip + water for soup.", 835, 254, 356, id: key.Child("soup"), color: TinyFarmUiTheme.Text));
            nodes.Add(StandardUI.Label("Add rock salt for extra SP.", 835, 292, 356, id: key.Child("salt"), color: TinyFarmUiTheme.Text));
            nodes.Add(StandardUI.Label("Harvest crops to learn recipes.", 835, 350, 356, id: key.Child("learn"), color: TinyFarmUiTheme.Text));
            nodes.Add(StandardUI.Label("A miss keeps your ingredients.", 835, 388, 356, id: key.Child("miss"), color: TinyFarmUiTheme.Text));
        }
        int cookingXp = profile.ProgressionEnabled && TinyFarmCrafting.Rank(profile, TinyFarmSkill.Cooking) < 50 ? quote.Experience : 0;
        int fireXp = profile.ProgressionEnabled && TinyFarmCrafting.Rank(profile, TinyFarmSkill.Fire) < 50 ? quote.FireExperience : 0;
        string cost = $"Cost {quote.SpiritCost} SP   /   Difficulty {quote.Difficulty}";
        if (game.CraftInputs.Count == 0)
        {
            cost = "Add ingredients to see cost";
        }
        else if (dish is null)
        {
            cost = $"No match / {quote.SpiritCost} SP if tried now";
        }
        nodes.Add(StandardUI.Label(cost, 835, 439, 358,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftCost], color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Label($"Cooking XP {cookingXp}   /   Fire XP {fireXp}", 835, 466, 358,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftXp], color: TinyFarmUiTheme.Text));
        string hint = "Ready to cook";
        if (game.CraftInputs.Count == 0)
        {
            hint = "Choose a dish or ingredients";
        }
        else if (!quote.IngredientsAvailable)
        {
            hint = "Missing ingredients";
        }
        else if (profile.SpiritCurrent < quote.SpiritCost)
        {
            hint = "Low SP! Cooking will exhaust you.";
        }
        else if (dish is null)
        {
            hint = "Unknown combination";
        }
        nodes.Add(StandardUI.Label(hint, 835, 500, 358, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftWarning],
            color: TinyFarmUiTheme.Accent));
        bool cannotCook = game.CraftInputs.Count == 0 || !quote.IngredientsAvailable;
        nodes.Add(StandardUI.Button("Cook / ENTER", TinyFarmUiActions.Craft, 828, 537, 195,
            disabled: cannotCook, style: TinyFarmUiTheme.Button(disabled: cannotCook)));
        bool cannotEat = dish is null || game.State.ProductCount(TinyFarmIds.Player, dish.Id) == 0;
        nodes.Add(StandardUI.Button("Eat result", TinyFarmUiActions.Eat, 1037, 537, 154,
            disabled: cannotEat, style: TinyFarmUiTheme.Button(disabled: cannotEat)));
        nodes.Add(StandardUI.Label(game.Status, 72, 617, 1120, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftStatus],
            color: TinyFarmUiTheme.Accent));
        nodes.Add(StandardUI.Label("LEFT-RIGHT recipe   /   DOWN to ingredients   /   LEFT-RIGHT remove or add   /   ENTER cook",
            66, 684, 1140, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.CraftHelp], color: TinyFarmUiTheme.Text));
    }
}

