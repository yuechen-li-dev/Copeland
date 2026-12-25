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
    private static void Grazing(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("grazing");
        var barn = game.State.Slice!.Barn!;
        var selected = game.PaddockSelection;
        int day = TinyFarmCommerce.Today(game.State);
        var tomorrow = TinyFarmCalendar.Date(day + 1);
        Panel("book", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("title", "GREENER PASTURES", 72, 58, 425, true, TextSize.H1);
        Label("date", TinyFarmCalendar.Date(day).ToString(), 492, 69, 257, true);
        Button(GrazingButton.Book, "Stalls / X", 819, 57, 193);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 57, 171, style: TinyFarmUiTheme.Button()));
        if (barn.Grazing is not { } land)
        {
            Panel("plan", 70, 128, 1132, 439, 0x234739FF);
            Label("welcome", "Two gates and a hayloft", 454, 171, 704, true, TextSize.H1);
            Paragraph("letter", "Hilda has a bundle of spare hurdles and five packets of forage seed. The west grass is already knee high. What will you grow on the east side?", 454, 247, 656);
            Paragraph("offer", "Open a gate for breakfast or cut hay for winter. A wet morning keeps the herd inside. Leave feed in the racks or set the silo to Auto.", 454, 354, 656);
            Button(GrazingButton.Divide, "Divide the yard   /   Free", 454, 489, 434);
            Label("entry", "The coop keeps its own grain trough. Only dairy animals eat hay.", 77, 608, 1120);
            return;
        }

        var forecast = TinyFarmGrazing.Dawn(barn, day + 1);
        var next = forecast.Grazing!;
        Field(PaddockSide.West, 69);
        Field(PaddockSide.East, 642);
        Panel("seeds", 69, 282, 1134, 86, 0x203E34FF);
        var crop = TinyFarmGrazing.Profile(game.ForageSelection);
        Button(GrazingButton.Seed, crop.Name + "  >", 176, 295, 259);
        Button(GrazingButton.Sow, "Sow free", 448, 295, 191);
        Button(GrazingButton.Cut, "Cut for hay", 651, 295, 231);
        Button(GrazingButton.Spread, "Spread   +36 soil", 895, 295, 289);
        Label("seed-tip", $"Seed   /   {crop.Limit} max   Base growth +{crop.Growth}.   {crop.Hint}", 177, 340, 1000);
        Button(GrazingButton.Open, "Open " + selected, 69, 380, 258);
        Button(GrazingButton.Rotate, "Rotate from " + selected, 339, 380, 324);
        Button(GrazingButton.Close, "Rest both", 675, 380, 220);
        Label("mode", "Gate   /   " + land.Mode, 924, 391, 277, true);

        Panel("silo", 69, 436, 558, 113, 0x294E40FF);
        Panel("heap", 642, 436, 561, 113, 0x294E40FF);
        int days = land.Hay / barn.Herd.Count;
        string supply = days == 1 ? "1 day" : $"{days} days";
        int reserve = TinyFarmCalendar.SeasonLength * barn.Herd.Count;
        Label("stock", $"Hay {land.Hay}/64   {supply}   Winter goal {reserve}", 182, 451, 436, true);
        Button(GrazingButton.Feeder, $"Silo   /   {land.Feeder}   >", 182, 488, 295);
        Label("manure", $"Manure   {land.Manure}/24     Compost   {land.Compost}", 751, 451, 446, true);
        string heap = land.ReadyDay > day ? $"Ready   {TinyFarmCalendar.Date(land.ReadyDay)}" : "Start heap   /   4 manure";
        Button(GrazingButton.Compost, heap, 751, 488, 412);

        int grazed = forecast.Herd.Count(animal => animal.FieldMeal?.Side is not null);
        int rack = forecast.Herd.Count(animal => animal.Breakfast.HasValue);
        int hay = land.Hay - next.Hay;
        int shortfall = barn.Herd.Count - grazed - rack - hay;
        string weather = TinyFarmCalendar.Rains(day + 1) ? "Shelter" : "Clear";
        string warning = shortfall == 0 ? "All fed" : $"Short by {shortfall}";
        Label("forecast", $"Dawn   /   {tomorrow}   {weather}     Graze {grazed}    Rack {rack}    Hay {hay}     {warning}",
            76, 567, 1128, true);
        string notice = game.GrazingNotice;
        if (notice.Length == 0)
        {
            notice = game.GrazingFocus switch
            {
                GrazingButton.Cut => "Cutting costs 10 soil. Extra forage stays in the paddock if the silo fills.",
                GrazingButton.Feeder => "Hold saves hay. Auto fills gaps all year. Winter only feeds during the 28 days of winter.",
                GrazingButton.Spread => "Use one compost here or press F by a vegetable bed to use it there instead.",
                _ when shortfall > 0 && land.Hay > 0 && !land.DrawHay(tomorrow.Season) =>
                    "The silo is off tomorrow. Choose Auto to cover missing meals.",
                _ => "Soil below 40 slows growth. Below 20 the gate shuts. Use compost here or press F at a farm bed."
            };
        }
        Label("advice", notice, 76, 603, 1121);
        Label("controls", "Left / right   Paddock     Up / down   Action     Enter   Confirm     X   Stalls", 76, 640, 1121);

        void Field(PaddockSide side, int x)
        {
            var field = land.Get(side);
            bool active = side == selected;
            string name = field.Crop is ForageCrop plant ? TinyFarmGrazing.Profile(plant).Name : "Bare soil";
            Panel(side + "-plot", x, 115, 559, 154, active ? 0x38604AFFu : 0x203F35FFu);
            var button = side == PaddockSide.West ? GrazingButton.West : GrazingButton.East;
            Button(button, (active ? ">  " : "") + side + "   /   " + name, x + 161, 126, 378, active);
            Label(side + "-soil", $"Meals   {field.Portions}     Soil   {field.Soil}/100", x + 167, 182, 377, true);
            var after = next.Get(side);
            int change = after.Portions - field.Portions;
            int soil = after.Soil - field.Soil;
            string unit = Math.Abs(change) == 1 ? "meal" : "meals";
            string dawn = change < 0
                ? $"Graze   {change} {unit}   {soil} soil"
                : $"Rest   +{change} {unit}   +{soil} soil";
            Label(side + "-gate", dawn, x + 167, 223, 379);
        }

        void Button(GrazingButton action, string text, int x, int y, int width, bool active = false)
        {
            if (game.GrazingFocus == action)
            {
                text = ">  " + text;
                active = true;
            }
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Grazing[action], x, y, width,
                style: TinyFarmUiTheme.Button(selected: active)));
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
