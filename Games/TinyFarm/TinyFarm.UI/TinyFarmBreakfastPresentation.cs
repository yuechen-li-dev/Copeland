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
    private static void BreakfastTable(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.StovePanel].Child("breakfast");
        var state = game.State;
        var page = game.BreakfastPage;
        var dish = game.BreakfastDish;
        var player = TinyFarmIds.Player;
        var profile = state.Actor(player).Rpg!;
        var quote = game.CraftQuote;
        int held = state.ProductCount(player, dish.Product);
        int value = game.CraftInputs.Sum(input => TinyFarmMarket.NextPrice(state, game.Definitions.Item(input.Product)) * input.Count);

        Panel("book", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("heading", "THE BREAKFAST TABLE", 74, 59, 455, true, TextSize.H1);
        Label("progress", $"{game.BreakfastCount} / 12 learned", 496, 68, 205);
        Label("spirit", $"SP {profile.SpiritCurrent}/{profile.SpiritMaximum}", 701, 68, 144, true);
        nodes.Add(StandardUI.Button("Home / T", TinyFarmUiActions.Breakfast, 862, 57, 155, style: TinyFarmUiTheme.Button()));
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 57, 171, style: TinyFarmUiTheme.Button()));

        foreach (var tab in TinyFarmBreakfast.Pages)
        {
            bool selected = tab.Family == page.Family;
            string marker = selected && game.IngredientRow == -1 ? ">  " : "";
            nodes.Add(StandardUI.Button(marker + tab.Family, TinyFarmUiActions.BreakfastPages[tab.Family],
                68 + (int)tab.Family * 286, 115, 276, style: TinyFarmUiTheme.Button(selected: selected)));
        }

        Panel("plate", 68, 174, 328, 403, 0x284D40FF);
        Panel("pantry", 410, 174, 401, 403, 0x1E4037FF);
        Panel("journal", 825, 174, 377, 403, 0x27473CFF);
        Label("name", dish.Name, 88, 199, 302, true, TextSize.H1);
        Label("effect", $"+{dish.Hp} HP     +{dish.Sp} SP", 91, 464, 285, true);
        Label("price", $"Ship {dish.Coins}c   /   Raw {value}c", 91, 502, 285);
        Label("held", $"In bag   {held}", 91, 539, 285);

        for (int i = 0; i < page.Categories.Length; i++)
        {
            int y = 197 + i * 98;
            var input = game.BreakfastChoice(i);
            var choices = page.Choices(state, i);
            bool focus = game.IngredientRow == i;
            string label = (focus ? "> " : "") + page.Categories[i];
            string name = "Plain";
            string stock = "Optional";
            bool shortfall = false;
            if (input is not null)
            {
                name = game.Definitions.Item(input.Product).Name;
                name = char.ToUpperInvariant(name[0]) + name[1..];
                if (input.Count > 1)
                {
                    name += " x" + input.Count;
                }
                int available = state.ProductCount(player, input.Product);
                bool free = TinyFarmCrafting.IsSupplied(game.Definitions, input.Product);
                stock = free ? "On tap" : $"Have {available} / {input.Count}";
                shortfall = !free && available < input.Count;
            }
            Label("slot" + i, label, 431, y, 198, focus);
            Label("count" + i, stock, 649, y, 150, shortfall);
            if (choices.Length > 1)
            {
                nodes.Add(StandardUI.Button("<", TinyFarmUiActions.SwapBack[i], 430, y + 32, 51,
                    style: TinyFarmUiTheme.Button(selected: focus)));
                nodes.Add(StandardUI.Button(">", TinyFarmUiActions.SwapNext[i], 740, y + 32, 51,
                    style: TinyFarmUiTheme.Button(selected: focus)));
            }
            Label("choice" + i, name, 501, y + 40, 234, !shortfall);
        }

        int saving = quote.IngredientSaving;
        int xp = profile.ProgressionEnabled && TinyFarmCrafting.Rank(profile, TinyFarmSkill.Cooking) < 50 ? quote.Experience : 0;
        string cost = $"Cook   {quote.SpiritCost} SP   /   {xp} XP";
        Label("cost", cost, 431, 503, 359, true);
        string note = quote.Known ? "Learned" : "Discovery";
        if (saving > 0)
        {
            note += $"    /    Saved {saving} SP";
        }
        Label("rate", note, 431, 538, 350);

        Label("notes", "RECIPE BOOK", 848, 198, 311, true);
        string[] clues = ["Garden greens", "Smoked cuts", "Two eggs", "Beans", "Meat and water", "Meat and dairy",
            "Plain", "Fresh fruit", "Honey or vanilla", "Fresh fruit", "Meat", "Cheese"];
        for (int i = 0; i < page.Plates.Length; i++)
        {
            var entry = page.Plates[i];
            bool learned = game.Learned(entry.Recipe);
            string title = learned ? entry.Name : "?   " + clues[(int)page.Family * 3 + i];
            nodes.Add(StandardUI.Button(title, TinyFarmUiActions.Recipes[entry.Recipe], 845, 232 + i * 46, 335,
                disabled: !learned, style: TinyFarmUiTheme.Button(selected: dish == entry, disabled: !learned)));
        }
        nodes.Add(StandardUI.Place(StandardUI.Paragraph(dish.Tip, 328, id: key.Child("tip"),
            foreground: TinyFarmUiTheme.Text, measurer: measurer), 848, 389));

        bool blocked = !quote.IngredientsAvailable || quote.SpiritCost > profile.SpiritCurrent;
        nodes.Add(StandardUI.Button("Cook / Enter", TinyFarmUiActions.Craft, 845, 517, 184,
            disabled: blocked, style: TinyFarmUiTheme.Button(selected: !blocked, disabled: blocked)));
        nodes.Add(StandardUI.Button("Eat / R", TinyFarmUiActions.Eat, 1040, 517, 140,
            disabled: held == 0, style: TinyFarmUiTheme.Button(disabled: held == 0)));
        Label("message", game.Status, 77, 598, 1120, true);
        Label("help", "UP / DOWN   Category     LEFT / RIGHT   Substitute     Top row changes dish family", 77, 638, 1120);

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Panel(string id, int x, int y, int width, int height, uint color)
        {
            nodes.Add(StandardUI.Panel(x, y, width, height, id: key.Child(id), style: TinyFarmUiTheme.Panel(color)));
        }
    }
}
