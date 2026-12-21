using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Standard.Authoring;
using Machina.Standard.Text;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void BedJournal(List<UiNode> nodes, TinyFarmGame game, FarmPlotState bed)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("bed-journal");
        int day = TinyFarmCalendar.FarmDay(game.State.Minute);
        var soil = game.State.Slice!.Fields!.Soil(bed.Id);
        bool giant = bed.Giant is not null;
        bool clover = TinyFarmFields.Covered(game.State, bed.Id);
        Panel("book", 45, 40, 1190, 640, TinyFarmUiTheme.MenuBackground);
        Label("title", "Fields of Gold", 74, 69, 340, true, TextSize.H1);
        BookTabs(nodes, game);
        nodes.Add(StandardUI.Button("Back / ESC", TinyFarmUiActions.Close, 1047, 66, 153,
            style: TinyFarmUiTheme.Button()));
        Panel("garden", 68, 137, 420, 420, 0x142D28FF);
        Panel("page", 506, 137, 696, 420, 0x1F4037FF);
        string moisture = bed.WateredToday ? "Watered" : "Needs water";
        string heading = $"Bed {game.BedNumber} / {game.AlmanacBeds}     {TinyFarmCalendar.Date(day)}     {moisture}";
        Label("date", heading, 531, 160, 645, true);
        string[] compass = ["NW", "NE", "SW", "SE"];
        for (int cell = 0; cell < FarmPlotState.Capacity; cell++)
        {
            int x = 74 + cell % 2 * 210;
            int y = 143 + cell / 2 * 210;
            var plant = bed.PlantAt(cell);
            if (!giant)
            {
                uint color = plant is null ? 0x203B30FFu : 0x345449FFu;
                Panel("tile" + cell, x, y, 198, 198, color);
                Label("corner" + cell, compass[cell], x + 8, y + 8, 50, true, TextSize.Sm);
            }
            int line = 204 + cell * 85;
            if (plant is null)
            {
                string open = clover ? "Clover cover" : "Open soil";
                if (bed.Plants().Any(row => row.Crop == TinyFarmGold.Squash))
                {
                    open = "Room for squash runners";
                }
                Label("space" + cell, $"{compass[cell]}     {open}", 531, line, 632);
                continue;
            }

            var crop = bed.GrowthCrop(game.Definitions, plant);
            int start = plant.Harvests == 0 ? 0 : crop.RegrowthStart;
            int elapsed = plant.GrowthStage - start;
            int percent = elapsed * 100 / (crop.RequiredGrowth - start);
            int bonus = TinyFarmGold.CompanionBonus(bed, plant.Crop);
            int delta = TinyFarmFields.Bonus(game.State, bed.Id, plant.SeedLevel) + bonus;
            int pick = TinyFarmCalendar.HarvestDay(crop, plant.GrowthStage, day, delta);
            string when = percent == 100 ? "Ready" : $"Pick {TinyFarmCalendar.Date(pick)}";
            string name = giant ? "Giant " + game.CropName(crop.Id) : compass[cell] + "   " + game.CropName(crop.Id);
            Label("name" + cell, name, 531, line, 245, true);
            Label("percent" + cell, $"{percent}%", 782, line, 85);
            Label("pick" + cell, when, 880, line, 283, true);
            Panel("track" + cell, 531, line + 30, 632, 6, 0x122F29FF);
            if (percent > 0)
            {
                Panel("bar" + cell, 531, line + 30, 632 * percent / 100, 6, 0xEEC568FF);
            }
            string detail = $"Seed Lv{plant.SeedLevel}     Pick {plant.Harvests + 1}/{crop.Picks}";
            if (bonus > 0)
            {
                detail += $"     Bed bonus +{bonus} each wet dawn";
            }
            Label("effect" + cell, detail, 531, line + 43, 637);
            if (bed.Giant is { } care)
            {
                Label("giant", $"Whole bed     {care.Wet} watered days     {care.Dry} dry days", 531, 300, 645);
                break;
            }
        }
        Label("soil", $"Soil Lv{soil.Level}     Fertility {soil.Fertility}     Health {soil.Health}", 75, 584, 635, true);
        Button(AlmanacButton.Previous, "Previous", 815);
        Button(AlmanacButton.Next, "Next", 1010);
        Label("help", "UP / DOWN   Beds and Amaru's letter     Dates assume daily water and the current neighbours.", 75, 631, 1122);

        void Button(AlmanacButton action, string label, int x)
        {
            nodes.Add(StandardUI.Button(label, TinyFarmUiActions.Almanac[action], x, 576, 180,
                style: TinyFarmUiTheme.Button()));
        }

        void Panel(string id, int x, int y, int width, int height, uint colour)
        {
            nodes.Add(StandardUI.Panel(x, y, width, height, id: key.Child(id), style: TinyFarmUiTheme.Panel(colour)));
        }

        void Label(string id, string label, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(label, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }
    }
}
