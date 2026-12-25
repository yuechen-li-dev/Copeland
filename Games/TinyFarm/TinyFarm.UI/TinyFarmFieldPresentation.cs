using Machina.Core.Nodes;
using Machina.Standard.Authoring;
using Machina.Core.Styling;
using Machina.Standard.Theme;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void Fields(List<UiNode> nodes, TinyFarmGame game)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("fields");
        TinyFarmState state = game.State;
        ActorState player = state.Actor(TinyFarmIds.Player);
        TinyFarmSkillProgress skill = TinyFarmFields.Skill(state);
        string xp = skill.Rank == 50 ? "Master" : $"{skill.Experience}/{TinyFarmRpgProfile.ExperienceToNextRank(skill.Rank)} XP";
        nodes.Add(StandardUI.Panel(44, 48, 1192, 624, id: key, style: TinyFarmUiTheme.Panel(TinyFarmUiTheme.MenuBackground)));
        nodes.Add(StandardUI.Label("FIELD JOURNAL", 70, 70, 380, id: key.Child("title"),
            size: TextSize.H1, color: TinyFarmUiTheme.Accent));
        nodes.Add(StandardUI.Label($"Farming {skill.Rank}   /   {xp}     {player.Rpg!.SpiritCurrent} SP     {player.Money} coins",
            470, 78, 550, id: key.Child("skill"), color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 69, 178, style: TinyFarmUiTheme.Button()));

        string advice = "Face a tilled bed to see soil quality and tend crops. Q selects a spot before opening the journal.";
        if (game.FieldBed is FarmPlotState bed)
        {
            SoilSite soil = state.Slice!.Fields!.Soil(bed.Id);
            string moisture = bed.WateredToday ? "Wet" : "Dry";
            if (TinyFarmCultivation.HasSpringWater(state, bed))
            {
                moisture = "Spring fed";
            }
            string growth = soil.Tired ? "Slow growth" : "Healthy";
            if (soil.Bonus > 0)
            {
                growth = $"Growth +{soil.Bonus}";
            }
            nodes.Add(StandardUI.Label($"Soil Lv{soil.Level}   {soil.Experience}/80 XP   /   {moisture}   /   {growth}",
                72, 126, 546, id: key.Child("site"), color: TinyFarmUiTheme.Accent));
            Gauge("Fertility", 628, soil.Fertility);
            Gauge("Health", 923, soil.Health);
            string history = string.Join(" / ", soil.Previous.Select(crop => crop.HasValue ? game.CropName(crop.Value) : "-"));
            advice = $"Last sown   {history}     Rotate for health and XP. Below 40 slows growth.";
            if (soil.CloverUntil > 0)
            {
                advice = $"Clover until {TinyFarmCalendar.Date(soil.CloverUntil)}. Both soil gauges will recover and crop history will clear.";
            }
        }
        else
        {
            nodes.Add(StandardUI.Label("Land care   /   Soil levels 3 and 5 speed growth", 72, 126, 1030,
                id: key.Child("overview"), color: TinyFarmUiTheme.Accent));
        }
        nodes.Add(StandardUI.Label(advice, 72, 160, 1130, id: key.Child("tip"), color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Label("BED CARE     /     Sela stocks your best seed. Even levels grow faster. Lv5 and Lv10 add yield.",
            72, 202, 1132, id: key.Child("care"), color: TinyFarmUiTheme.Accent));
        nodes.Add(StandardUI.Label("WATERWORKS     /     Restore the spring, then build from left to right for automatic watering.",
            72, 364, 1132, id: key.Child("water"), color: TinyFarmUiTheme.Accent));
        string[] titles = ["Sickle  /  2 SP", "Compost", "Clover  /  Free", "Channel", "Waterwheel", "Reservoir"];
        string[] details = ["Trade plant for seed", "+32 fertility, +12 HP", "+40 fertility, +50 HP",
            "3 beds south of road", "All southern beds", "Adds the west meadow"];
        for (int i = 0; i < titles.Length; i++)
        {
            int x = 66 + i % 3 * 384;
            int y = 232 + i / 3 * 161;
            bool selected = i == game.FieldSelection;
            FieldAction action = (FieldAction)i;
            FieldQuote quote = TinyFarmFields.Quote(state, game.Definitions, game.FieldChoice(action));
            int price = TinyFarmFields.Price(action);
            string label = titles[i];
            if (quote.Reason == IntentReason.AlreadyRepaired)
            {
                label += "  /  Built";
            }
            else if (action == FieldAction.Compost && state.Slice?.Barn?.Grazing is { Compost: > 0 })
            {
                label += "  /  Barn";
            }
            else if (price > 0)
            {
                label += $"  /  {price}c";
            }
            var card = key.Child(action.ToString());
            uint color = selected ? 0x385B4EFFu : 0x1D392FFF;
            nodes.Add(StandardUI.Panel(x, y, 372, 120, id: card, style: TinyFarmUiTheme.Panel(color)));
            nodes.Add(StandardUI.Button(label, TinyFarmUiActions.Fields[action], x + 109, y + 12, 247,
                style: TinyFarmUiTheme.Button(selected: selected)));
            nodes.Add(StandardUI.Label(details[i], x + 111, y + 56, 252, id: card.Child("effect"), color: TinyFarmUiTheme.Text));
            nodes.Add(StandardUI.Label(quote.Hint, x + 12, y + 91, 352, id: card.Child("quote"),
                size: TextSize.Sm, color: quote.Reason == IntentReason.None ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }
        string help = "Arrows + Enter or click to use. A sickle needs 50 health and can raise seeds up to Farming + 2.";
        nodes.Add(StandardUI.Label(game.FieldNotice.Length == 0 ? help : game.FieldNotice,
            72, 536, 1120, id: key.Child("feedback"), color: TinyFarmUiTheme.Accent));
        nodes.Add(StandardUI.Label("Hold G, then release   /   1 water   /   2 till      Sow, water and pick crops to earn Farming XP.",
            72, 580, 1130, id: key.Child("tools"), color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Label("Rank 1   Row of 3 for 3 SP      Rank 3   Hold longer for 3 x 3 at 6 SP      Rank 5   Save 1 SP",
            72, 616, 1130, id: key.Child("ranks"), color: TinyFarmUiTheme.Text));

        void Gauge(string name, int x, int value)
        {
            var gauge = key.Child(name);
            nodes.Add(StandardUI.Label($"{name} {value}", x, 126, 152, id: gauge, color: TinyFarmUiTheme.Text));
            nodes.Add(StandardUI.Panel(x + 146, 132, 110, 9, id: gauge.Child("track"), style: TinyFarmUiTheme.Panel(0x10271FFF)));
            if (value > 0)
            {
                uint color = value < 40 ? 0xF18F71FF : 0x87D8BBFF;
                nodes.Add(StandardUI.Panel(x + 146, 132, value * 1.1f, 9, id: gauge.Child("fill"), style: TinyFarmUiTheme.Panel(color)));
            }
        }
    }
}
