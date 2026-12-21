using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Standard.Authoring;
using Machina.Standard.Theme;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void Giants(List<UiNode> nodes, TinyFarmGame game)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("giants");
        TinyFarmState state = game.State;
        CropDefinition crop = game.GiantCrop;
        CropDefinition cycle = TinyFarmGiants.Cycle(crop);
        FarmPlotState? bed = game.FieldBed;
        bool growing = bed?.Giant is not null && bed.Crop == crop.Id;
        int rank = TinyFarmFields.Skill(state).Rank;
        int today = TinyFarmCalendar.FarmDay(state.Minute);
        int level = TinyFarmFields.Level(state, crop.Id);
        string name = game.CropName(crop.Id);
        nodes.Add(StandardUI.Panel(44, 42, 1192, 636, id: key, style: TinyFarmUiTheme.Panel(TinyFarmUiTheme.MenuBackground)));
        nodes.Add(StandardUI.Label("GIANT GARDEN", 68, 62, 340, id: key.Child("title"),
            size: TextSize.H1, color: TinyFarmUiTheme.Accent));
        Label("resources", $"Farming {rank}    /    {state.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent} SP    /    {TinyFarmCalendar.Date(today)}", 454, 71, 540);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 61, 178, style: TinyFarmUiTheme.Button()));
        bool compact = game.KnownCropCount > 6;
        string columns = compact ? "CROP      REGULAR / GIANT" : "CROP       /    POCKETS";
        Label("packets", columns, 75, 111, 340, true);
        int spacing = compact ? 57 : 76;
        foreach (CropDefinition variety in game.GiantRows)
        {
            int row = variety.Seasons!.ArtRow;
            int y = 141 + (row - game.GiantOffset) * spacing;
            bool selected = variety.Id == crop.Id;
            int packets = state.ProductCount(TinyFarmIds.Player, variety.SeedItemId);
            int seeds = state.ProductCount(TinyFarmIds.Player, TinyFarmGiants.Seed(variety.Id));
            uint background = selected ? 0x3D604FFFu : 0x203C32FF;
            nodes.Add(StandardUI.Panel(65, y, 348, spacing - 3, id: key.Child("row" + row), style: TinyFarmUiTheme.Panel(background)));
            string label = $"{game.CropName(variety.Id)}   Lv{TinyFarmFields.Level(state, variety.Id)}";
            if (compact)
            {
                label += $"   {packets} / {seeds}";
            }
            nodes.Add(StandardUI.Button(label,
                TinyFarmUiActions.GiantCrops[variety.Id], compact ? 124 : 152, y + 5, compact ? 284 : 247, style: TinyFarmUiTheme.Button(selected: selected)));
            if (!compact)
            {
                Label("count" + row, $"{packets} regular   {seeds} giant", 157, y + 44, 246);
            }
        }

        nodes.Add(StandardUI.Panel(435, 107, 777, 354, id: key.Child("grow"), style: TinyFarmUiTheme.Panel(0x203D34FF)));
        int stage = -1;
        string heading = $"Giant {name}   /   One seed fills all four spots";
        string growth;
        string detail;
        if (growing && bed?.Giant is GiantCare care)
        {
            level = bed.SeedLevel;
            stage = TinyFarmCalendar.ArtStage(cycle, bed.GrowthStage);
            (int pick, int grams) = TinyFarmGiants.Forecast(state, game.Definitions, bed);
            int percent = bed.GrowthStage * 100 / cycle.RequiredGrowth;
            heading = $"Giant {name} #{care.Number}   /   Lv{level}   /   {percent}%";
            growth = $"{care.Wet} wet dawns   /   {care.Dry} dry   /   Pick {TinyFarmCalendar.Date(pick)} if watered";
            string water = bed.WateredToday ? "Watered today" : "Dry today / E to water";
            detail = $"{water}   /   Projected {TinyFarmGiants.Weight(grams)} at current soil quality";
            if (stage == 3)
            {
                growth = $"Ready at {TinyFarmGiants.Weight(grams)}   /   {care.Wet} wet dawns   /   {care.Dry} dry";
                detail = "Press E after closing to harvest. Weight is now final.";
            }
        }
        else
        {
            int bonus = TinyFarmFields.SeedBonus(level);
            if (bed is not null && bed.Count == 0)
            {
                bonus += TinyFarmGiants.Prepare(state.Slice!.Fields!.Soil(bed.Id), crop.Id).Bonus;
            }
            int pick = TinyFarmCalendar.HarvestDay(cycle, 0, today, bonus);
            int grams = TinyFarmGiants.StandardGrams(crop.Id, level);
            int price = TinyFarmGiants.Value(game.Definitions, crop, level, grams);
            growth = $"Sow now, pick {TinyFarmCalendar.Date(pick)} if wet   /   {TinyFarmGiants.Weight(grams)} standard   /   {price}c base";
            detail = "Healthy soil, seed level, daily water and good seasons add weight.";
        }
        Label("heading", heading, 456, 120, 735, true);
        string[] stages = ["Seed", "Leaves", "Filling", "Prize"];
        for (int i = 0; i < stages.Length; i++)
        {
            string caption = i == stage ? $"[ {stages[i]} ]" : stages[i];
            Label("stage" + i, caption, 540 + i * 186 - caption.Length * 5, 298, 150, stage == i);
        }
        Label("growth", growth, 457, 335, 740, true);
        Label("weight", detail, 457, 365, 740);
        Button(GiantChoice.Breed, "Breed / 4 packets + 3 SP", 458, 407, 355);
        Button(GiantChoice.Sow, "Sow giant / 1 seed", 831, 407, 354);

        nodes.Add(StandardUI.Panel(435, 473, 777, 119, id: key.Child("collection"), style: TinyFarmUiTheme.Panel(0x233D31FF)));
        if (game.SelectedSpecimen is ItemState item && item.Specimen is GiantSpecimen specimen)
        {
            int count = game.Specimens(crop.Id).Length;
            string location = item.Owner == TinyFarmIds.Player ? "Pockets" : "Chest";
            int value = TinyFarmGiants.SalePrice(game.Definitions, specimen, TinyFarmMarket.NextPickup(state));
            string status = specimen.Ship ? "Marked" : "Safe";
            if (state.Slice?.Fair?.Display == item.Id)
            {
                status = "On display";
            }
            Label("specimen", $"{item.Name}   /   {TinyFarmGiants.Weight(specimen.Grams)}   /   Lv{specimen.Level}   /   {location}", 572, 485, 627, true);
            Label("sale", $"{status}   /   {value}c next pickup   /   {count} in collection", 572, 513, 630);
            Button(GiantChoice.Previous, "< Prev", 570, 545, 114);
            Button(GiantChoice.Next, "Next >", 692, 545, 114);
            Button(GiantChoice.Mark, specimen.Ship ? "Keep safe" : "Mark for shipping", 824, 545, 361);
        }
        else
        {
            Label("collection-title", $"COLLECTION   /   Giant {name}", 457, 493, 735, true);
            Label("collect", "Pick one unique specimen. Keep it safe in your pockets or chest.", 457, 524, 736);
            Label("shipping", "Only marked giants in the chest sell at 09:00.", 457, 554, 736);
        }

        string tip = "Breed from four matching packets, then face an empty bed and sow.";
        if (rank < TinyFarmGiants.RequiredRank)
        {
            tip = "Reach Farming 1 with regular crops to breed and sow giants.";
        }
        else if (state.Slice?.Fair?.Display is ItemId id && game.SelectedSpecimen?.Id == id)
        {
            tip = "On display. Press H on the farm to take it down or enter the fair.";
        }
        else if (game.SelectedSpecimen is not null)
        {
            tip = "Mark for shipping and place in the chest to sell. Choose Keep safe before pickup to cancel.";
        }
        Label("notice", game.GiantNotice.Length == 0 ? tip : game.GiantNotice, 70, 609, 1130, true);
        Label("help", "UP / DOWN   Crop      LEFT / RIGHT   Action      ENTER   Use      ESC   Return to farm", 70, 644, 1130);

        void Label(string id, string text, int x, int y, int width, bool accent = false)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id),
                color: accent ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Button(GiantChoice choice, string text, int x, int y, int width)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.GiantActions[choice], x, y, width,
                style: TinyFarmUiTheme.Button(selected: game.GiantFocus == choice)));
        }
    }
}
