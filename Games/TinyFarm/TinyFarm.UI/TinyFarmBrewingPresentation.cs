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
    private static void BrewingPage(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("brewhouse");
        var state = game.State;
        var book = TinyFarmBrewing.Progress(state);
        int day = TinyFarmCommerce.Today(state);
        var vat = book.Get(game.Vessel);
        var stage = TinyFarmBrewing.Stage(vat, day);
        var batch = game.BrewPreview;
        var row = TinyFarmBrewing.Recipes[(int)batch.Recipe];
        string starter = TinyFarmMaster.StarterFor(batch.Culture, batch.Craft).Name;
        bool here = state.CurrentScene == TinyFarmBrewing.Room;
        bool log = game.ReadingBrews;
        int due = TinyFarmBrewing.Due(batch);
        string hint = "LEFT / RIGHT   Vat    UP / DOWN   Recipe or log    X   Starter    R   Method    ENTER   Confirm";
        nodes.Add(StandardUI.Panel(775, 115, 427, 500, id: key.Child("page"),
            style: TinyFarmUiTheme.Panel(0x263E39FF)));

        string[] names = ["Wheat ale", "Brown ale", "Maize beer", "Mead", "Grape wine", "Cider", "Pear wine", "Pineapple"];
        for (int i = 0; i < names.Length; i++)
        {
            bool selected = !log && i == (int)game.BrewChoice;
            Button(CellarButton.Wheat + i, names[i], 69 + 145 * (i % 4), 522 + 47 * (i / 4), 138, selected,
                !log && vat is not null && !selected);
        }
        Button(CellarButton.Log, "Log", 651, 545, 106, log);
        if (log)
        {
            Button(CellarButton.Previous, "Previous", 69, 115, 164, disabled: book.Log.Count < 2);
            Button(CellarButton.Next, "Next", 593, 115, 164, disabled: book.Log.Count < 2);
            Label("orders", $"Mill {book.MillOrders}   /   Tavern {book.TavernOrders}", 284, 126, 293, true);
            Button(CellarButton.Primary, "Back to vats", 801, 551, 376, true);
            if (game.BrewRecord is not { } note)
            {
                Label("title", "Grain & Honey", 801, 145, 374, true, TextSize.H1);
                Paragraph("first", "Fill a vat through the wheat door on the right of the cellar. The last twelve batches will appear here.", 225);
                Paragraph("orders-help", "Ada orders wheat ale or maize beer at the mill. Bram buys brown ale or mead at the tavern. Each takes one bottle daily.", 347);
                Label("hint", "ENTER   Back to vats     V   Crocks", 75, 635, 1120);
                return;
            }
            Label("title", row.Drink.Name, 801, 136, 366, true, TextSize.H1);
            Label("dates", $"#{batch.Number}  {Stamp(batch.Filled)} to {Stamp(note.Bottled)}", 801, 193, 378);
            Label("starter", $"{starter} / {batch.Style}", 801, 230, 378, true);
            Label("grade", $"{batch.Grade}   /   {note.Bottled - batch.Filled} dawns in vat", 801, 267, 375);
            hint = $"Batch {game.BrewPageIndex + 1} of {book.Log.Count}    /    LEFT / RIGHT   Browse    ENTER   Back to vats";
        }
        else
        {
            for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
            {
                string label = TinyFarmBrewing.Stage(book.Get(i), day).ToString();
                Button((CellarButton)i, $"{i + 1}   /   {label}", 69 + 232 * i, 115, 222, i == game.Vessel);
            }
            Label("title", row.Drink.Name, 801, 136, 291, true, TextSize.H1);
            string timing = $"{due - batch.Filled} dawns  /  {Stamp(due)}";
            if (vat is not null)
            {
                timing = stage == VatStage.Ready ? "Ready to bottle" : $"Ready {Stamp(due)}";
                timing = $"#{batch.Number}  /  {timing}";
            }
            Label("dates", timing, 801, 191, 373);
            string supplies = $"Started {Stamp(batch.Filled)} / {batch.Grade}";
            if (vat is null)
            {
                supplies = string.Join("  ", row.Inputs.Select(input =>
                    $"{game.Definitions.Item(input.Product).Name} ({state.ProductCount(TinyFarmIds.Player, input.Product)})"));
            }
            if (vat is null && row.Order is null)
            {
                supplies += $" / {batch.Grade}";
            }
            if (vat is null && batch.Recipe == Brew.Maize)
            {
                int ears = state.ProductCount(TinyFarmIds.Player, row.Inputs[0].Product);
                int meal = state.ProductCount(TinyFarmIds.Player, row.Inputs[1].Product);
                supplies = $"Maize ({ears}) {batch.Grade}  Cornmeal ({meal})";
            }
            Label("supplies", supplies, 801, 227, 382, true);
            bool locked = vat is not null;
            int level = TinyFarmCultures.Level(TinyFarmCultures.Experience(state));
            Button(CellarButton.Starter, starter, 801, 268, 216, disabled: locked);
            Button(CellarButton.Style, batch.Style.ToString(), 1026, 268, 151, disabled: locked || level == 1);
            string verb = stage switch
            {
                VatStage.Empty => $"Fill vat {game.Vessel + 1}",
                VatStage.Ready => "Bottle one",
                _ => $"Brewing   /   {due - day} d left"
            };
            Button(CellarButton.Primary, verb, 801, 551, 376, true, !here || stage == VatStage.Brewing);
            if (!here)
            {
                hint = "Planning only. Enter the wheat door in the cellar to brew.   " + row.Source;
            }
            else if (game.CellarNotice.Length > 0)
            {
                hint = game.CellarNotice;
            }
            else if (stage == VatStage.Ready)
            {
                hint = "ENTER   Bottle now     /     Leave it in the vat and take the purple door to age it in wood.";
            }
        }

        int[] scores = TinyFarmBrewing.Profile(batch).Scores();
        int[] goals = row.Goal.Scores();
        string[] axes = ["Sweetness", "Acidity", "Body", "Aroma"];
        for (int i = 0; i < axes.Length; i++)
        {
            string target = goals[i] > 0 ? $" / {goals[i]}+" : "";
            Label("axis-" + i, $"{axes[i]} {scores[i]}{target}", 801 + i % 2 * 201, 334 + i / 2 * 34, 186, goals[i] > 0);
        }
        string bonus = TinyFarmBrewing.Matches(batch) ? "Both marks  +3c" : "Both marks pay 3c";
        if (log && !TinyFarmBrewing.Matches(batch))
        {
            bonus = "No tasting tip";
        }
        if (batch.Craft?.Specialist == true)
        {
            bonus = $"Brewer incl.   +{TinyFarmBrewing.Tip(batch)}c";
        }
        Label("bonus", $"+{TinyFarmBrewing.Award(batch)} XP    /    {bonus}", 801, 408, 375, true);
        string counter = row.Order == TradeAction.MillBrew ? "Ada at mill" : "Bram at tavern";
        int ship = TinyFarmMarket.NextPrice(state, row.Drink);
        string price = $"Ship {ship}c  /  {counter} {row.Price}c";
        string orderHint = "M   One bottle per counter daily";
        if (book.Started == 0)
        {
            orderHint = "M   Orders after first fill";
        }
        if (!log && vat is null && row.Inputs.Any(input => state.ProductCount(TinyFarmIds.Player, input.Product) < input.Count))
        {
            orderHint = row.Source;
        }
        if (row.Order is null)
        {
            price = $"Ship {ship}c or make vinegar";
            orderHint = "P   Fruit press and vinegar jar";
        }
        Label("orders-price", price, 801, 455, 383);
        Label("order-key", orderHint, 801, 494, 382, true);
        Label("hint", hint, 75, 635, 1128);

        static string Stamp(int day)
        {
            var date = TinyFarmCalendar.Date(day);
            return $"Y{date.Year} {date}";
        }

        void Label(string id, string text, int x, int y, int w, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, w, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Button(CellarButton button, string text, int x, int y, int width, bool selected = false, bool disabled = false)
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
