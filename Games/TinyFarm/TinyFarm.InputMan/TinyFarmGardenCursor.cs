using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    // A transient input preference. Saves and replays only need the resulting cell intent.
    private FarmPlotId? selectedBed;
    private int selectedCell;

    public int? SelectedCell(FarmPlotId bed) => selectedBed == bed ? selectedCell : null;

    public CropDefinition Packet => Definitions.Crop(State.SelectedCrop);

    public bool ShowPackets => State.Version >= TinyFarmState.CalendarSaveVersion && State.SelectedHotbarSlot == 1
        && State.CurrentScene == TinyFarmSceneIds.Farm && !CapturesGameplay && Presentation.HudVisible;

    public string CropName(CropId id)
    {
        string name = Definitions.Item(Definitions.Crop(id).HarvestItemId).Name;
        return char.ToUpperInvariant(name[0]) + name[1..];
    }

    public string PacketForecast()
    {
        int today = TinyFarmCalendar.FarmDay(State.Minute);
        int level = TinyFarmFields.Level(State, Packet.Id);
        int bonus = TinyFarmFields.SeedBonus(level);
        if (State.Slice?.Fields is FarmProgress fields && FieldBed is FarmPlotState bed)
        {
            SoilSite soil = fields.Soil(bed.Id);
            int spot = SelectedCell(bed.Id) ?? bed.FirstEmpty();
            if (spot >= 0 && bed.PlantAt(spot) is null)
            {
                soil = soil.AfterSowing(spot, Packet.Id);
                var planting = new FarmPlant(Packet.Id, today, 0, true);
                bonus += TinyFarmGold.CompanionBonus(bed.WithPlant(spot, planting), Packet.Id);
            }
            bonus += soil.Bonus;
        }
        FarmDate harvest = TinyFarmCalendar.Date(TinyFarmCalendar.HarvestDay(Packet, 0, today, bonus));
        CropSeasons seasons = Packet.Seasons!;
        string rate = seasons.DailyUnits(TinyFarmCalendar.Date(today + 1).Season) switch
        {
            9 => "+50%",
            4 => "-33%",
            _ => ""
        };
        return rate.Length == 0 ? $"Pick {harvest}" : $"Pick {harvest}  {rate}";
    }

    public int KnownCropCount => Definitions.Crops.Count(crop => TinyFarmExchange.Known(State, crop.Id));

    private void CycleSeed(int step = 1)
    {
        if (Packet.Seasons is CropSeasons season)
        {
            int count = CatalogueOpen ? TinyFarmExchange.LocalCrops(Definitions).Length : KnownCropCount;
            int row = (season.ArtRow + step + count) % count;
            CropDefinition next = Definitions.Crops.Single(crop => crop.Seasons?.ArtRow == row);
            Execute(new SelectSeedIntent(next.Id));
        }
    }

    private void UpdateGardenCursor(InputFrame input)
    {
        bool cycle = input.WasPressed(GameControls.CycleCell);
        if (!cycle && selectedBed is null)
        {
            return;
        }
        FarmPlotId? target = TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes)?.Plot;
        if (selectedBed != target || State.SelectedHotbarSlot != 1)
        {
            selectedBed = null;
        }
        if (!cycle || State.SelectedHotbarSlot != 1 || target is null)
        {
            return;
        }
        if (State.FarmPlots.Any(bed => bed.Id == target && bed.Giant is not null))
        {
            selectedBed = null;
            return;
        }
        selectedCell = selectedBed is null ? 0 : selectedCell + 1;
        selectedBed = selectedCell < FarmPlotState.Capacity ? target : null;
    }

    private GameIntent ApplyGardenCursor(GameIntent intent)
    {
        if (selectedBed is not FarmPlotId id || intent is not (UseSelectedIntent or InteractIntent))
        {
            return intent;
        }
        selectedBed = null;
        if (intent is UseSelectedIntent)
        {
            return new PlantIntent(id, State.SelectedCrop, selectedCell);
        }
        FarmPlotState bed = State.FarmPlots.Single(plot => plot.Id == id);
        if (bed.PlantAt(selectedCell) is FarmPlant plant
            && plant.GrowthStage >= Definitions.Crop(plant.Crop).RequiredGrowth)
        {
            return new HarvestIntent(id, selectedCell);
        }
        return new WaterIntent(id);
    }

    private string PlantingFeedback(FarmPlotId? id)
    {
        FarmPlotState bed = State.FarmPlots.Single(plot => plot.Id == id);
        if (State.Slice?.Fields?.Soil(bed.Id).Tired == true)
        {
            return "Tired soil slows growth. Press F to add compost or rotate the next crop.";
        }
        if (TinyFarmGold.CompanionBonus(bed, Packet.Id) > 0)
        {
            string care = bed.WateredToday ? "Watered." : "E to water.";
            if (Packet.Id == TinyFarmGold.Squash && bed.FirstEmpty() >= 0)
            {
                return $"Leave a gap for squash. U then Fields to see the bed. {care}";
            }
            return $"Maize supports climbing beans. Both grow faster in this bed. {care}";
        }
        if (Packet.Seasons is not null)
        {
            return bed.WateredToday
                ? "Wet soil. Check the bed at 06:00 for new growth."
                : "Water with E before bed. Q lets you pick a seedling beside ripe crops.";
        }
        if (bed.WateredToday)
        {
            return "Planted in wet soil. This seed will grow overnight.";
        }
        if (bed.FirstRipe(Definitions) >= 0)
        {
            return "Pick ripe turnips first, or select the seedling with Q and press E to water.";
        }
        return bed.Count == FarmPlotState.Capacity
            ? "All four spots are planted. Press E to water the bed."
            : "Planted. Press K to sow another seed or E to water the whole bed.";
    }
}
