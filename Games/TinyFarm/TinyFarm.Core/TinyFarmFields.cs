using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public enum FieldAction { Sickle, Compost, Clover, Channel, Wheel, Reservoir }
public sealed record FieldIntent(FieldAction Action, int? Cell = null) : GameIntent;
public sealed record ChargeIntent(int Tier) : GameIntent;
public sealed record SeedLine(CropId Crop, int Level);

public sealed record SoilSite(FarmPlotId Id, IReadOnlyList<CropId?> Previous,
    int Fertility = 80, int Health = 80, int Experience = 0, int CompostDay = 0, int CloverUntil = 0)
{
    [JsonIgnore]
    public int Level => 1 + Experience / 20;

    [JsonIgnore]
    public bool Tired => Fertility < 40 || Health < 40;

    [JsonIgnore]
    public int Bonus => Tired ? -3 : (Level - 1) / 2;

    public SoilSite AfterSowing(int cell, CropId crop)
    {
        if (Previous[cell] is not CropId last)
        {
            return this;
        }
        return last == crop ? Adjust(0, -8, 0) : Adjust(4, 8, 5);
    }

    public SoilSite Adjust(int food, int health, int experience) => this with
    {
        Fertility = Math.Clamp(Fertility + food, 0, 100),
        Health = Math.Clamp(Health + health, 0, 100),
        Experience = Math.Min(80, Experience + experience)
    };
}

// A lifted bed retains its land record. Updates replace arrays so simulation forks
// and replay snapshots never share mutable soil history.
public sealed record FarmProgress(IReadOnlyList<SoilSite> Sites, IReadOnlyList<SeedLine> Seeds, int Irrigation)
{
    public SoilSite Soil(FarmPlotId id)
    {
        return Sites.FirstOrDefault(site => site.Id == id) ?? new SoilSite(id, new CropId?[FarmPlotState.Capacity]);
    }

    public FarmProgress Update(SoilSite site) => this with
    {
        Sites = Sites.Where(old => old.Id != site.Id).Append(site)
            .OrderBy(row => row.Id.Value, StringComparer.Ordinal).ToArray()
    };

    public FarmProgress Register(CropId crop, int level) => this with
    {
        Seeds = Seeds.Where(old => old.Crop != crop).Append(new SeedLine(crop, level))
            .OrderBy(row => row.Crop.Value, StringComparer.Ordinal).ToArray()
    };
}

public readonly record struct FieldQuote(string Hint, IntentReason Reason = IntentReason.None,
    int Price = 0, int Spirit = 0, int Cell = -1);

public static class TinyFarmFields
{
    public static TinyFarmSkillProgress Skill(TinyFarmState state)
    {
        return state.Actor(TinyFarmIds.Player).Rpg?.Skills.SingleOrDefault(row => row.Skill == TinyFarmSkill.Farming)
            ?? new TinyFarmSkillProgress(TinyFarmSkill.Farming);
    }

    public static bool Covered(TinyFarmState state, FarmPlotId id)
    {
        return state.Slice?.Fields?.Sites.Any(site => site.Id == id && site.CloverUntil > 0) == true;
    }

    public static int Level(TinyFarmState state, CropId crop)
    {
        return state.Slice?.Fields?.Seeds.FirstOrDefault(line => line.Crop == crop)?.Level ?? 1;
    }

    public static int SeedBonus(int level) => level / 2;
    public static int Yield(CropDefinition crop, int level) => crop.Yield + level / 5;

    public static int Bonus(TinyFarmState state, FarmPlotId id, int seedLevel)
    {
        return SeedBonus(seedLevel) + (state.Slice?.Fields?.Soil(id).Bonus ?? 0);
    }

    public static bool Supplied(GridPosition tile, int tier) => tier switch
    {
        1 => tile.X == 8 && tile.Y >= 8,
        2 => tile.X >= 5 && tile.Y >= 8,
        3 => true,
        _ => false
    };

    public static int Price(FieldAction action) => action switch
    {
        FieldAction.Compost => 4,
        FieldAction.Channel => 24,
        FieldAction.Wheel => 48,
        FieldAction.Reservoir => 80,
        _ => 0
    };

    public static FieldQuote Quote(TinyFarmState state, TinyFarmDefinitions definitions, FieldIntent intent)
    {
        ActorState player = state.Actor(TinyFarmIds.Player);
        if (state.Slice?.Fields is not FarmProgress fields || state.CurrentScene != TinyFarmSceneIds.Farm
            || !Enum.IsDefined(intent.Action))
        {
            return new("Use the field journal on your farm.", IntentReason.FieldUnavailable);
        }
        int price = Price(intent.Action);
        if (intent.Action >= FieldAction.Channel)
        {
            int tier = (int)intent.Action - (int)FieldAction.Channel + 1;
            if (!TinyFarmSpring.IsRestored(state))
            {
                return new("Restore the spring at the chest.", IntentReason.FieldUnavailable);
            }
            if (fields.Irrigation >= tier)
            {
                return new("Built. Water flows every morning.", IntentReason.AlreadyRepaired);
            }
            if (fields.Irrigation + 1 != tier)
            {
                return new("Build the previous stage first.", IntentReason.FieldUnavailable);
            }
            return Purchase(player, price, "Build now. Waters new beds too.");
        }
        HoePreview preview = TinyFarmCultivation.Preview(state, definitions.Scenes);
        if (preview.Bed is not FarmPlotState bed || preview.Action == HoeAction.Till)
        {
            return new("Stand facing a tilled bed.", IntentReason.UnknownPlot);
        }
        SoilSite soil = fields.Soil(bed.Id);
        int day = TinyFarmCalendar.FarmDay(state.Minute);
        if (soil.CloverUntil > 0)
        {
            return new($"Resting until {TinyFarmCalendar.Date(soil.CloverUntil)}.", IntentReason.SoilResting);
        }
        if (intent.Action == FieldAction.Compost)
        {
            if (soil.CompostDay == day || soil.Fertility == 100 && soil.Health == 100)
            {
                return new("No more compost needed today.", IntentReason.FieldUnavailable);
            }
            if (state.Slice.Barn?.Grazing is { Compost: > 0 } land)
            {
                return new($"Use 1 of {land.Compost} from the barn.");
            }
            return Purchase(player, price, "Spread over all four spots.");
        }
        if (intent.Action == FieldAction.Clover)
        {
            if (bed.Count > 0)
            {
                return new("Clear all four spots first.", IntentReason.PlotOccupied);
            }
            return new($"Rest until {TinyFarmCalendar.Date(day + 2)}.");
        }
        if (bed.Giant is not null)
        {
            return new("Use E to pick a whole giant.", IntentReason.FieldUnavailable);
        }
        int cell = intent.Cell ?? bed.FirstRipe(definitions);
        if (cell is < 0 or >= FarmPlotState.Capacity || bed.PlantAt(cell) is not FarmPlant plant
            || !plant.PlantedByPlayer || plant.GrowthStage < definitions.Crop(plant.Crop).RequiredGrowth)
        {
            return new("Choose your own ripe crop.", IntentReason.CropImmature);
        }
        if (soil.Health < 50)
        {
            return new("Needs 50 health. Add compost.", IntentReason.FieldUnavailable);
        }
        if (plant.SeedLevel < Level(state, plant.Crop) || plant.SeedLevel >= 10)
        {
            return new("Already registered at Sela's.", IntentReason.FieldUnavailable);
        }
        if (plant.SeedLevel > Skill(state).Rank + 1)
        {
            return new($"Requires Farming {plant.SeedLevel - 1}.", IntentReason.FieldUnavailable);
        }
        if (player.Rpg?.SpiritCurrent < 2)
        {
            return new("Rest or eat to recover SP.", IntentReason.InsufficientSpirit);
        }
        string name = definitions.Item(definitions.Crop(plant.Crop).HarvestItemId).Name;
        return new($"Cut #{cell + 1} for Lv{plant.SeedLevel + 1} {name} seed.", Spirit: 2, Cell: cell);
    }

    private static FieldQuote Purchase(ActorState player, int price, string hint)
    {
        if (player.Money < price)
        {
            return new($"Need {price - player.Money} more coins.", IntentReason.InsufficientFunds);
        }
        return new(hint, Price: price);
    }

    public static int ChargeCost(int tier, int rank, bool forged = false)
    {
        return tier * 3 - (rank >= 5 ? 1 : 0) - (forged ? 1 : 0);
    }

    public static IEnumerable<FarmPlotState> Targets(TinyFarmState state, TinyFarmSceneCatalog scenes, int tier)
    {
        if (tier is not (1 or 2) || state.SelectedHotbarSlot is not (1 or TinyFarmCultivation.HoeSlot)
            || state.CurrentScene != TinyFarmSceneIds.Farm)
        {
            yield break;
        }
        ActorSceneState player = state.ActorScene(TinyFarmIds.Player);
        GridPosition origin = player.Position;
        GridPosition front = TinyFarmCultivation.FacingTile(player);
        int dx = front.X - origin.X;
        int dy = front.Y - origin.Y;
        int depth = tier == 1 ? 1 : 3;
        for (int row = 1; row <= depth; row++)
        {
            for (int offset = -1; offset <= 1; offset++)
            {
                var tile = new GridPosition(origin.X + dx * row - dy * offset, origin.Y + dy * row + dx * offset);
                HoePreview preview = TinyFarmCultivation.PreviewAt(state, scenes, tile);
                if (preview.Bed is not FarmPlotState bed)
                {
                    continue;
                }
                bool valid = state.SelectedHotbarSlot == TinyFarmCultivation.HoeSlot
                    ? preview.Action == HoeAction.Till
                    : bed.Count > 0 && !bed.WateredToday;
                if (valid)
                {
                    yield return bed;
                }
            }
        }
    }
}
