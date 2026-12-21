using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Standard.Authoring;
using Machina.Standard.Text;
using Machina.Standard.Theme;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void ExperimentalKitchen(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.StovePanel].Child("experimental");
        var state = game.State;
        var profile = state.Actor(TinyFarmIds.Player).Rpg!;
        var pages = game.KitchenPages;
        var inputs = game.CraftInputs;
        var quote = game.CraftQuote;
        var dish = game.VisibleDish;
        var pinned = pages.FirstOrDefault(page => page.Id == game.PinnedNote);
        var pantry = game.Pantry;

        Panel("book", 40, 27, 1200, 666, TinyFarmUiTheme.MenuBackground);
        Label("title", "Experimental Kitchen", 69, 49, 460, true, TextSize.H1);
        Label("sp", $"Cooking {TinyFarmCrafting.Rank(profile, TinyFarmSkill.Cooking)}    SP {profile.SpiritCurrent}/{profile.SpiritMaximum}",
            541, 58, 289, true);
        nodes.Add(StandardUI.Button("Home book / X", TinyFarmUiActions.Kitchen, 836, 47, 207,
            style: TinyFarmUiTheme.Button()));
        nodes.Add(StandardUI.Button("Back / ESC", TinyFarmUiActions.Close, 1057, 47, 154,
            style: TinyFarmUiTheme.Button()));

        for (int i = 0; i < 4; i++)
        {
            var method = (KitchenTechnique)(i + 1);
            int x = 68 + 289 * i;
            string label = game.IngredientRow == -2 && game.Technique == method ? $"> {method}" : method.ToString();
            nodes.Add(StandardUI.Button(label, TinyFarmUiActions.Methods[method], x + 63, 111, 207,
                style: TinyFarmUiTheme.Button(selected: game.Technique == method)));
        }

        Panel("notes", 65, 174, 361, 421, 0x23463DFF);
        Panel("pantry", 436, 174, 350, 421, 0x203D34FF);
        Panel("page", 796, 174, 418, 421, 0x17332EFF);
        Label("notebook", $"NOTEBOOK   /   {game.DiscoveryCount} of {pages.Length}", 88, 189, 315, true);
        for (int i = 0; i < pages.Length; i++)
        {
            var recipe = pages[i];
            bool selected = recipe.Id == game.PinnedNote;
            string name = game.Learned(recipe.Id) ? game.Definitions.Item(recipe.OutputProduct).Name : recipe.Note!.Lead;
            if (selected && game.IngredientRow == -1)
            {
                name = "> " + name;
            }
            nodes.Add(StandardUI.Button(name, TinyFarmUiActions.Recipes[recipe.Id], 127, 220 + i * 41, 281,
                style: TinyFarmUiTheme.Button(selected: selected)));
        }

        Label("ingredients", "PANTRY", 458, 189, 148, true);
        Label("stock", "BAG", 704, 189, 70, true);
        for (int i = 0; i < pantry.Length; i++)
        {
            var item = pantry[i];
            bool included = inputs.Any(input => input.Product == item.Id);
            bool free = TinyFarmCrafting.IsSupplied(game.Definitions, item.Id);
            int held = state.ProductCount(TinyFarmIds.Player, item.Id);
            string count = free ? "Free" : held.ToString();
            var action = included ? TinyFarmUiActions.RemoveIngredients[item.Id] : TinyFarmUiActions.AddIngredients[item.Id];
            string name = item.Id == TinyFarmCommerce.Flour ? "Flour" : item.Name;
            string prefix = game.IngredientRow == i ? "> " : "";
            if (included)
            {
                prefix += "+ ";
            }
            nodes.Add(StandardUI.Button(prefix + name, action, 451, 217 + i * 37, 237,
                style: TinyFarmUiTheme.Button(selected: included)));
            Label("qty" + i, count, 708, 226 + i * 37, 66, included && !free && held == 0);
        }

        string title = dish is null ? "Field notes" : game.Definitions.Item(dish.OutputProduct).Name;
        string copy = pinned?.Note?.Hint ?? "Choose a note or combine ingredients. Each selection uses one. Water is free.";
        if (game.KitchenAdvice.Length > 0)
        {
            title = "Try again";
            copy = game.KitchenAdvice;
        }
        else if (dish is not null)
        {
            copy = dish.Note!.Story;
        }
        Label("heading", title, 818, 190, 382, true, TextSize.H1);
        nodes.Add(StandardUI.Place(StandardUI.Paragraph(copy, 366, id: key.Child("clue"),
            foreground: TinyFarmUiTheme.Text, measurer: measurer), 821, 385));

        string benefit = "Miss   /   2 SP, food kept";
        bool eat = false;
        if (dish is not null)
        {
            var result = game.Definitions.Item(dish.OutputProduct);
            int quantity = state.ProductCount(TinyFarmIds.Player, result.Id);
            benefit = result.Food is { } food
                ? $"+{food.HealthRestore} HP   +{food.SpiritRestore} SP   /   {result.SellPrice}c"
                : $"Ingredient   /   {result.SellPrice}c";
            eat = result.Food is not null && quantity > 0;
            benefit += $"   /   Bag {quantity}";
        }
        Label("recovery", benefit, 820, 471, 379, true);
        string cost = dish is null ? "Discovery   /   Up to 12 SP" : $"Next batch   /   {quote.SpiritCost} SP";
        if (inputs.Count == 0)
        {
            cost = "Choose ingredients";
        }
        else if (!quote.IngredientsAvailable)
        {
            var missing = inputs.First(input => !TinyFarmCrafting.IsSupplied(game.Definitions, input.Product)
                && state.ProductCount(TinyFarmIds.Player, input.Product) < input.Count);
            string item = missing.Product == TinyFarmCommerce.Flour ? "flour" : game.Definitions.Item(missing.Product).Name;
            cost = dish is null ? $"Out of {item}" : $"Next batch needs {item}";
        }
        else if (profile.SpiritCurrent < quote.SpiritCost)
        {
            cost = $"Low SP! Need {quote.SpiritCost} SP";
        }
        Label("cost", cost, 820, 503, 375);
        bool blocked = inputs.Count == 0 || !quote.IngredientsAvailable || profile.SpiritCurrent < quote.SpiritCost;
        string cook = dish is null ? "Try" : "Cook";
        nodes.Add(StandardUI.Button(cook, TinyFarmUiActions.Craft, 815, 540, 121,
            disabled: blocked, style: TinyFarmUiTheme.Button(disabled: blocked)));
        nodes.Add(StandardUI.Button("Clear", TinyFarmUiActions.Experiment, 946, 540, 121,
            style: TinyFarmUiTheme.Button()));
        nodes.Add(StandardUI.Button("Eat", TinyFarmUiActions.Eat, 1077, 540, 118,
            disabled: !eat, style: TinyFarmUiTheme.Button(disabled: !eat)));

        Label("notice", game.Status, 72, 609, 1129, true);
        Label("keys", "UP / DOWN   Focus     LEFT / RIGHT   Change or add     ENTER   Cook     X   Home book", 72, 651, 1130);

        void Panel(string id, int x, int y, int width, int height, uint colour)
        {
            nodes.Add(StandardUI.Panel(x, y, width, height, id: key.Child(id), style: TinyFarmUiTheme.Panel(colour)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }
    }
}
