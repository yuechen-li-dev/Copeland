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
    private static void Wool(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("wool");
        var state = game.State;
        var book = TinyFarmWool.Progress(state);
        var player = TinyFarmIds.Player;
        var animal = game.Resident;
        var kind = game.Pen;
        var profile = TinyFarmWool.Profile(kind);
        int day = TinyFarmCommerce.Today(state);
        string notice = game.WoolNotice;
        string controls = "Left / right   Animal     Up / down   Chore     Enter   Confirm     X   Next page";
        string weather = TinyFarmCalendar.Rains(day) ? "Wet" : "Clear";
        Panel("frame", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("heading", "WOOL & WHISKERS", 72, 58, 423, true, TextSize.H1);
        Label("date", $"{TinyFarmCalendar.Date(day)}    {weather}", 492, 69, 329);
        Label("coins", $"{state.Actor(player).Money} coins", 841, 69, 180, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 57, 171, style: TinyFarmUiTheme.Button()));

        Button(WoolButton.Pens, "Animals", 69, 114, 265);
        Button(WoolButton.Wheel, "Spinning wheel", 347, 114, 281);
        Button(WoolButton.Vat, "Dye bath", 641, 114, 273);
        Button(WoolButton.Samples, $"Samples   {book.Samples.Count}", 927, 114, 276);
        if (game.WoolPage == WoolButton.Samples)
        {
            Label("index", "A thread from every dye bath   /   The last twelve swatches", 83, 182, 1043, true);
        }
        else if (game.WoolPage == WoolButton.Vat && book.Bath is { } bath)
        {
            Label("in-use", $"{bath.Producer}   /   {bath.Kind}     The bath holds one skein.", 83, 182, 1080, true);
        }
        else
        {
            int tabs = game.WoolPage == WoolButton.Vat ? 4 : 5;
            int stride = 1145 / tabs;
            for (int i = 0; i < tabs; i++)
            {
                var pen = (FibreKind)i;
                string tag = pen.ToString();
                if (game.WoolPage != WoolButton.Pens)
                {
                    var input = game.WoolPage == WoolButton.Wheel ? YarnStage.Raw : YarnStage.Natural;
                    tag += "   " + Count(pen, input);
                }
                Button(WoolButton.Duck + i, tag, 69 + i * stride, 170, stride - 11, pen == kind);
            }
        }

        Panel("portrait", 69, 227, 342, 346, 0x365C49FF);
        Panel("page", 424, 227, 779, 346, 0x203F35FF);
        if (game.WoolPage == WoolButton.Pens)
        {
            Pens();
        }
        else
        {
            Workshop();
        }
        Label("notice", notice, 73, 592, 1131, true);
        Label("controls", controls, 73, 636, 1130);

        void Pens()
        {
            Caption(animal?.Name ?? profile.Name, animal?.Adult == true ? kind.ToString() : profile.Young);
            if (animal is null)
            {
                if (kind == FibreKind.Alpaca && !TinyFarmWoodland.Introduced(state))
                {
                    Title("A letter from across the water");
                    Paragraph("locked", "Meet Amaru at Willow Landing and accept the potato seeds. She can then send a young alpaca to live on the green.", 451, 331, 675);
                    Hint("Restore the ferry landing and visit the seed exchange when Amaru arrives.");
                    return;
                }
                Title($"A {profile.Young.ToLowerInvariant()} for the green");
                Paragraph("story", profile.Story, 451, 316, 691);
                string product = kind == FibreKind.Alpaca ? "fleece" : profile.Fibre.ToLowerInvariant();
                Label("cost", $"Grown in {profile.Maturity} fed dawns    /    First {product} by dawn {profile.Maturity + profile.Interval}", 451, 445, 718);
                Button(WoolButton.Welcome, $"Welcome   /   {profile.Price}c", 451, 506, 354);
                Label("meals", "Includes 8 meals", 853, 517, 305);
                Hint("Each animal has a private rack. Missed meals pause growth and leave trust intact.");
                return;
            }
            if (game.NamingAnimal)
            {
                Title("A name for the gate");
                Label("draft", game.AnimalDraft + "_", 451, 325, 678, true, TextSize.H1);
                Label("length", "Up to twelve letters, spaces, hyphens or apostrophes.", 451, 406, 713);
                Button(WoolButton.SaveName, "Keep name / Enter", 451, 500, 344);
                Button(WoolButton.CancelName, "Cancel / ESC", 809, 500, 358);
                controls = "Type a name     Enter   Keep     ESC   Cancel";
                return;
            }
            string stage = animal.Adult ? $"{profile.Fibre}   {animal.Coat}/{profile.Interval}"
                : $"Growth   {animal.Growth}/{profile.Maturity}";
            string meal = animal.Meal?.ToString() ?? "None";
            Label("progress", stage, 453, 251, 344, true, TextSize.H1);
            Label("trust", $"Trust {animal.Trust}/10   /   {animal.Goal}", 453, 314, 365);
            Label("ate", $"Breakfast   {meal}", 453, 357, 371);
            Label("rack", $"Meals   {animal.Rack.Count}/12", 453, 398, 371, true);
            string care = kind is FibreKind.Sheep or FibreKind.Alpaca ? "Tend / dry" : "Tend";
            Button(WoolButton.Tend, animal.Tended == day ? "Tended today" : care, 821, 242, 349);
            Button(WoolButton.Gather, profile.Chore + " x" + profile.Yield, 821, 296, 349);
            Button(WoolButton.Rename, "Rename", 821, 350, 349);
            string feedTip = kind is FibreKind.Duck or FibreKind.Pig
                ? "Fill the rack    /    Milled feed only"
                : "Fill the rack    /    Feed in bag or hay in silo";
            Label("feed-tip", feedTip, 453, 452, 709);
            int feeds = kind is FibreKind.Duck or FibreKind.Pig ? 3 : 4;
            for (int i = 0; i < feeds; i++)
            {
                var feed = (WoolFeed)i;
                Button(WoolButton.Protein + i, $"{feed} {TinyFarmWool.Stock(state, feed)}", 442 + i * 186, 501, 178);
            }
            if (kind == FibreKind.Pig)
            {
                Hint(TinyFarmWoodland.Closed(state) ?? "East basket to hunt. Brush loose bristles here, then X to bind a truffle brush.");
            }
            if (animal.Ready)
            {
                Hint(TinyFarmWool.Blocked(state, game.WoolOrder(WoolButton.Gather))
                    ?? (animal.Soft(day) ? "Soft fibre ready. Each bundle keeps its 3c premium through spinning and dyeing."
                        : "Ready to collect. Tend at trust 3 or finish on balanced feed for soft fibre."));
            }
            if (animal.Rack.Count == 0)
            {
                Hint("The rack is empty. Mill soybeans or maize. Rabbits, sheep and alpacas eat hay.");
            }
            Hint("Winter slows an unsettled coat. Tend daily or feed balanced meals. Ducks moult faster in rain.");
        }

        void Workshop()
        {
            var lot = game.Thread;
            controls = "Left / right   Fibre     Enter   Work     X   Next page";
            if (game.WoolPage == WoolButton.Samples)
            {
                controls = "Up / down   Browse swatches     X   Animals     ESC   Close";
                if (lot is null)
                {
                    Caption("Sample book", "No swatches yet");
                    Title("The first skein");
                    Paragraph("blank", "Gather fibre from a grown animal. Spin it, then steep the yarn overnight with one crop or a handful of flowers.", 451, 328, 675);
                    Hint("Each swatch keeps the animal's name, diet, softness, colour and dates.");
                    return;
                }
                Origin(lot);
                Title($"{lot.Stage}   /   {TinyFarmWool.Profile(lot.Kind).Fibre}");
                Label("dye", $"{lot.Plant}   /   Dyed {TinyFarmDairy.Stamp(lot.Dyed)}   /   {lot.Price}c", 451, 433, 709, true);
                Button(WoolButton.Previous, "<   Newer", 451, 502, 344);
                Button(WoolButton.Next, "Older   >", 810, 502, 356);
                Hint($"Swatch {game.Swatch + 1} of {book.Samples.Count}. The sample stays here when the yarn is sold.");
                return;
            }
            if (lot is not null)
            {
                Origin(lot);
            }
            else
            {
                Caption(profile.Fibre, "No stock");
            }
            if (game.WoolPage == WoolButton.Wheel)
            {
                if (kind == FibreKind.Pig)
                {
                    Title(book.Brush ? "Truffle brush packed" : "Bind a truffle brush");
                    Paragraph("brush", "For ivory truffles, tend at trust 5 or higher on the first clear day after rain or snow.", 451, 413, 681);
                    if (!book.Brush)
                    {
                        Button(WoolButton.Bind, "Bind one bundle of bristles   /   Enter", 451, 504, 723);
                    }
                    Hint(book.Brush ? "Your brush lasts. Ship extra bristles or offer some to Hilda." : "Collect bristles from your grown pig. The brush stays in the hunting basket.");
                    return;
                }
                Title($"Spin {profile.Fibre.ToLowerInvariant()}");
                if (lot is null)
                {
                    Paragraph("missing", profile.Story, 451, 310, 680);
                }
                int price = TinyFarmWool.Item(kind, YarnStage.Natural).SellPrice + (lot?.Bonus ?? 0);
                Label("produce", $"1 bundle   /   1 natural skein   /   {price}c", 451, 431, 703, true);
                Button(WoolButton.Spin, "Spin one skein   /   Enter", 451, 504, 723);
                Hint(kind == FibreKind.Duck ? "Wrap the down around the wheel's linen core for a light, warm yarn."
                    : "Spin the first bundle in the stack. Ship the natural yarn or dye it for another 12c.");
                return;
            }
            if (book.Bath is not null)
            {
                bool ready = book.Bath.Dyed < day;
                Title(ready ? "Ready to lift" : "Taking colour");
                Label("soak", $"{lot!.Plant}   /   {lot.Stage} yarn   /   {lot.Price}c", 451, 428, 701, true);
                Button(WoolButton.Lift, "Lift skein   /   Enter", 451, 504, 722);
                Hint(ready ? "The colour has set. It can stay here until you have room." : $"Ready on {TinyFarmDairy.Stamp(lot.Dyed + 1)}.");
                return;
            }
            var plant = game.DyeChoice;
            var colour = TinyFarmWool.Colour(plant);
            Title($"Dye {profile.Fibre.ToLowerInvariant()}   /   {colour}");
            controls = "Left / right   Fibre    Up / down   Dye plant    Enter   Soak    X   Samples";
            string supply;
            if (plant is DyePlant.Clover or DyePlant.Wildflowers)
            {
                var field = TinyFarmWool.DyeField(state, plant);
                supply = field is null ? "No flowers available" : $"1 meal from {field} paddock";
            }
            else
            {
                supply = $"Bag   {state.ProductCount(player, TinyFarmWool.Pigment(plant))}   /   Need 1";
            }
            Button(WoolButton.Plant, plant + "   >", 451, 421, 307);
            Label("source", supply, 788, 433, 390);
            int value = TinyFarmWool.Item(kind, colour).SellPrice + (lot?.Bonus ?? 0);
            Button(WoolButton.Dye, $"Soak overnight   /   {colour} yarn   {value}c", 451, 503, 721);
            Hint("Rose from radish or wildflowers. Leaf from spinach or clover. Paddock dyes use one meal.");
        }

        void Origin(FibreLot lot)
        {
            Caption(lot.Producer, $"Lot {lot.Number}   /   {lot.Stage}");
            string grade = lot.Soft ? "Soft   +3c" : "Standard";
            Label("origin", $"{lot.Producer}   /   {lot.Feed}   /   {grade}", 451, 312, 709, true);
            string dates = $"Gathered {TinyFarmDairy.Stamp(lot.Gathered)}";
            if (lot.Spun > 0)
            {
                dates += "    Spun " + TinyFarmDairy.Stamp(lot.Spun);
            }
            Label("dates", dates, 451, 365, 728);
        }

        int Count(FibreKind pen, YarnStage stage) => state.ProductCount(player, TinyFarmWool.Item(pen, stage).Id);

        void Hint(string message)
        {
            if (notice.Length == 0)
            {
                notice = message;
            }
        }

        void Title(string text) => Label("title", text, 450, 247, 729, true, TextSize.H1);

        void Caption(string name, string detail)
        {
            Label("name", name, 97, 461, 296, true, TextSize.H1);
            Label("detail", detail, 97, 522, 292);
        }

        void Button(WoolButton button, string text, int x, int y, int width, bool active = false)
        {
            if (game.WoolFocus == button && !game.NamingAnimal)
            {
                text = "> " + text;
                active = true;
            }
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Wool[button], x, y, width,
                style: TinyFarmUiTheme.Button(selected: active || game.WoolPage == button)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Paragraph(string id, string text, int x, int y, int width)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, width, id: key.Child(id),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), x, y));
        }

        void Panel(string id, int x, int y, int width, int height, uint color)
        {
            nodes.Add(StandardUI.Panel(x, y, width, height, id: key.Child(id), style: TinyFarmUiTheme.Panel(color)));
        }
    }
}
