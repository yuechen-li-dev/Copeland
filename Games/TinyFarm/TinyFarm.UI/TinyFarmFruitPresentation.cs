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
    private static void FruitPage(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("fruit");
        var state = game.State;
        var fruit = game.SelectedFruit;
        var orchard = TinyFarmVine.Progress(state);
        var row = TinyFarmVine.Fruits[(int)fruit];
        var drink = TinyFarmVine.Bottle(fruit);
        int day = TinyFarmCommerce.Today(state);
        bool souring = game.FruitMode == CellarButton.Vinegar;
        string[] tabs = ["Orchard", "Fruit press", "Vinegar"];
        for (int i = 0; i < tabs.Length; i++)
        {
            var button = CellarButton.Orchard + i;
            Button(button, tabs[i], 69 + i * 232, 115, 222, game.FruitMode == button);
        }
        for (int i = 0; i < TinyFarmVine.Fruits.Count; i++)
        {
            bool selected = (int)fruit == i;
            Button(CellarButton.Grape + i, TinyFarmVine.Fruits[i].Raw.Name, 69 + i * 174, 569, 166,
                selected, souring && orchard.Jar is not null && !selected);
        }
        nodes.Add(StandardUI.Panel(775, 115, 427, 500, id: key.Child("page"),
            style: TinyFarmUiTheme.Panel(0x263E39FF)));
        Label("title", row.Raw.Name, 141, true, TextSize.H1);
        Label("date", TinyFarmCalendar.Date(day).ToString(), 193);
        string action;
        string tip;
        if (game.FruitMode == CellarButton.Orchard && fruit != Fruit.Pineapple)
        {
            var plant = orchard.Get(fruit);
            var stage = TinyFarmVine.Stage(fruit, plant, day);
            var plan = plant ?? new FruitPlant(day, day);
            int bloom = TinyFarmVine.Due(fruit, plan, bloom: true);
            int pick = TinyFarmVine.Due(fruit, plan);
            string care = plan.Tended == 0 ? "Standard" : "Choice";
            Label("stage", $"{stage}   /   {row.Best} favourite", 241, true);
            Label("bloom", $"Bloom   {TinyFarmCalendar.Date(bloom)}", 282);
            Label("pick", $"Pick   {TinyFarmCalendar.Date(pick)}   /   {care} x2", 318);
            Paragraph("care", row.Advice + " Care at bloom gives Choice fruit.", 367);
            Label("count", $"Picks {plan.Picks}   /   In bag {Held(row.Raw)}   /   {row.Raw.SellPrice}c", 491, true);
            action = game.FruitWork switch
            {
                FruitAction.Plant => $"Plant   /   {TinyFarmVine.Price}c",
                FruitAction.Tend => $"Tend   /   {TinyFarmVine.Care} SP",
                FruitAction.Pick => "Pick two",
                _ => $"Growing   /   {pick - day} d to pick"
            };
            tip = "Orchard gate at the northeast farm fence. Plant once. The same roots bear again.";
        }
        else if (game.FruitMode == CellarButton.Orchard)
        {
            Label("source", "The Glass Gardens", 246, true);
            Paragraph("glass", row.Advice, 302);
            Label("count", $"In bag   {Held(row.Raw)}", 464);
            action = "Grown under glass";
            tip = "O   Glass Gardens     /     Use a fresh pineapple at the brewhouse press.";
        }
        else if (souring)
        {
            Label("source", $"{drink.Name}   /   In bag {Held(drink)}", 239, true);
            string timing = $"One bottle   /   {TinyFarmVine.SourDays} dawns";
            if (orchard.Jar is { } jar)
            {
                timing = $"Ready   {TinyFarmCalendar.Date(jar.Started + TinyFarmVine.SourDays)}";
            }
            Label("timing", timing, 289);
            Label("yield", "Two fruit vinegars   /   10c each", 330);
            Paragraph("use", "Keep one apple. Your first vinegar teaches Orchard Slaw at the farmhouse stove.", 387);
            Label("pantry", $"Vinegar in bag   {state.ProductCount(TinyFarmIds.Player, TinyFarmVine.Vinegar)}", 493, true);
            action = game.FruitWork switch
            {
                FruitAction.Sour => "Lay down one bottle",
                FruitAction.Decant => "Collect vinegar",
                _ => "Souring"
            };
            tip = "Use the jar by the brewhouse press. It holds one batch, independent of the vats.";
        }
        else
        {
            Label("source", $"{row.Raw.Name}   /   In bag {Held(row.Raw)}", 240, true);
            Label("juice", $"{row.Juice.Name}   /   In bag {Held(row.Juice)}", 284);
            Label("price", $"Fresh {row.Raw.SellPrice}c   /   Juice {row.Juice.SellPrice}c", 330);
            Paragraph("use", "One fruit makes one jug. Press the best first. The juice keeps its grade.", 383);
            Label("brew", $"{drink.Name}   /   {drink.SellPrice}c", 490, true);
            action = "Press one fruit";
            tip = "Take fruit to the press on the left in the brewhouse. V opens the vats.";
        }
        Button(CellarButton.Primary, action, 801, 550, 376, true, !game.FruitHere || game.FruitWork is null);
        if (game.FruitHere && (fruit != Fruit.Pineapple || game.FruitMode != CellarButton.Orchard))
        {
            tip = "LEFT / RIGHT   Fruit     UP / DOWN   Station     ENTER   Confirm     V   Vats     P   Crocks";
        }
        Label("hint", game.CellarNotice.Length == 0 ? tip : game.CellarNotice, 635, true);

        int Held(ItemDefinition item) => state.ProductCount(TinyFarmIds.Player, item.Id);

        void Label(string id, string text, int y, bool gold = false, TextSize size = TextSize.Md)
        {
            int x = id == "hint" ? 75 : 801;
            nodes.Add(StandardUI.Label(text, x, y, 1185 - x, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Button(CellarButton button, string text, int x, int y, int width, bool selected, bool disabled = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Cellar[button], x, y, width, disabled: disabled,
                style: TinyFarmUiTheme.Button(selected: selected && !disabled, disabled: disabled)));
        }

        void Paragraph(string id, string text, int y)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 375, id: key.Child(id),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), 801, y));
        }
    }
}
