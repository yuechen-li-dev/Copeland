using System.Globalization;

namespace TinyFarm.Core;

public sealed record BreedGiantIntent(CropId Crop) : GameIntent;
public sealed record SowGiantIntent(FarmPlotId Plot, CropId Crop) : GameIntent;
public sealed record MarkSpecimenIntent(ItemId Item, bool Ship) : GameIntent;

// The four spots share a single north-west plant and a single care record.
// Only growing days count. Leaving a ripe crop overnight never changes its weight.
public sealed record GiantCare(int Number, int Variation, int Wet = 0, int Dry = 0,
    int SoilTotal = 0, int SeasonTotal = 0)
{
    public GiantCare Advance(bool watered, SoilSite soil, CropSeasons seasons, int dawn)
    {
        if (!watered)
        {
            return this with { Dry = Dry + 1 };
        }
        int season = seasons.DailyUnits(TinyFarmCalendar.Date(dawn).Season) switch
        {
            9 => 6,
            4 => -6,
            _ => 0
        };
        int quality = (soil.Health + soil.Fertility - 160) / 8 + 2 * (soil.Level - 1);
        return this with
        {
            Wet = Wet + 1,
            SoilTotal = SoilTotal + quality,
            SeasonTotal = SeasonTotal + season
        };
    }

    public int WeightPercent(int level)
    {
        int conditions = (SoilTotal + SeasonTotal) / Math.Max(1, Wet);
        int penalty = Math.Min(30, Dry * 6);
        return TinyFarmGiants.GeneticPercent(level) + Variation + conditions - penalty;
    }
}

public sealed record GiantSpecimen(CropId Crop, FarmPlotId Site, int Level, int PlantedDay, GiantCare Care, int Grams, bool Ship = false);

public static class TinyFarmGiants
{
    public const int SpiritCost = 3;
    public const int RequiredRank = 1;

    public static ProductId Seed(CropId crop) => new($"giant-{crop.Value}-seed");
    public static ItemId Id(int number) => new($"giant-{number}");

    public static string Weight(int grams)
    {
        return (grams / 1000m).ToString("0.00", CultureInfo.InvariantCulture) + " kg";
    }

    // One fruit occupies the bed for a complete ordinary yield cycle plus a day.
    public static CropDefinition Cycle(CropDefinition crop)
    {
        int days = crop.GrowthDays + (crop.Picks - 1) * crop.RegrowDays + 1;
        return crop with { GrowthDays = days, Yield = 1, Picks = 1, RegrowDays = 0 };
    }

    public static int GeneticPercent(int level) => 100 + 3 * (level - 1);

    public static int StandardGrams(CropId crop, int level)
    {
        return ReferenceGrams(crop) * GeneticPercent(level) / 100;
    }

    private static int ReferenceGrams(CropId crop) => crop.Value switch
    {
        "turnip" => 8000,
        "radish" => 4000,
        "carrot" => 6000,
        "cabbage" => 18000,
        "spinach" => 3000,
        "eggplant" => 9000,
        "potato" => 12000,
        "tomato" => 7500,
        "maize" => 11000,
        "squash" => 32000,
        "beans" => 3500,
        "chili" => 2500,
        "sweet-potato" => 14000,
        "peanut" => 2000,
        "soybean" => 3600,
        "sunflower" => 9500,
        "bell-pepper" => 5500,
        _ => throw new ArgumentException("Unknown giant crop.", nameof(crop))
    };

    public static int Variation(FarmPlotId bed, CropId crop, int day, int serial)
    {
        // Stable across processes and independent of the simulation's random stream.
        uint value = unchecked((uint)day * 397u + (uint)serial);
        foreach (char letter in bed.Value + "/" + crop.Value)
        {
            value = unchecked(value * 31 + letter);
        }
        return (int)(value % 7) - 3;
    }

    public static int Grams(CropId crop, GiantCare care, int level)
    {
        return ReferenceGrams(crop) * care.WeightPercent(level) / 100;
    }

    // Assume daily watering and unchanged soil. Include care already recorded
    // and each future dawn's actual season, including New Year's Day.
    public static (int Day, int Grams) Forecast(TinyFarmState state, TinyFarmDefinitions definitions, FarmPlotState bed)
    {
        GiantCare care = bed.Giant ?? throw new ArgumentException("Expected a planted giant.", nameof(bed));
        CropDefinition cycle = Cycle(definitions.Crop(bed.Crop!.Value));
        SoilSite soil = state.Slice!.Fields!.Soil(bed.Id);
        int today = TinyFarmCalendar.FarmDay(state.Minute);
        int bonus = soil.Bonus + TinyFarmFields.SeedBonus(bed.SeedLevel);
        int pick = TinyFarmCalendar.HarvestDay(cycle, bed.GrowthStage, today, bonus);
        for (int day = today + 1; day <= pick; day++)
        {
            care = care.Advance(true, soil, cycle.Seasons!, day);
        }
        return (pick, Grams(cycle.Id, care, bed.SeedLevel));
    }

    public static int Value(TinyFarmDefinitions definitions, CropDefinition crop, int level, int grams, int? pickup = null)
    {
        ItemDefinition produce = definitions.Item(crop.HarvestItemId);
        int price = pickup.HasValue ? TinyFarmMarket.Price(produce, pickup.Value) : produce.SellPrice;
        int ordinary = FarmPlotState.Capacity * crop.Picks * TinyFarmFields.Yield(crop, level) * price;
        // Pay for the extra base day, capped at 20% for quick crops that
        // often round to the same number of dawns as an ordinary bed.
        int paidDays = Math.Max(5, Cycle(crop).GrowthDays - 1);
        long measured = (long)ordinary * (paidDays + 1) * grams;
        // The ordinary yield already includes the genetic premium. Measure
        // exceptional care against a typical specimen of this same seed level.
        long reference = (long)paidDays * StandardGrams(crop.Id, level);
        return (int)((measured + reference / 2) / reference);
    }

    public static int SalePrice(TinyFarmDefinitions definitions, GiantSpecimen specimen, int pickup)
    {
        return Value(definitions, definitions.Crop(specimen.Crop), specimen.Level, specimen.Grams, pickup);
    }

    public static SoilSite Prepare(SoilSite soil, CropId crop)
    {
        for (int cell = 0; cell < FarmPlotState.Capacity; cell++)
        {
            soil = soil.AfterSowing(cell, crop);
        }
        return soil with { Previous = [crop, crop, crop, crop] };
    }

    public static IntentReason CanBreed(TinyFarmState state, CropDefinition crop)
    {
        if (SkillLocked(state))
        {
            return IntentReason.GiantLocked;
        }
        int packets = state.ProductCount(TinyFarmIds.Player, crop.SeedItemId);
        if (packets < FarmPlotState.Capacity)
        {
            return IntentReason.MissingIngredient;
        }
        if (state.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent < SpiritCost)
        {
            return IntentReason.InsufficientSpirit;
        }
        int seeds = state.ProductCount(TinyFarmIds.Player, Seed(crop.Id));
        int slots = state.InventoryStacks.Count(stack => stack.Actor == TinyFarmIds.Player);
        if (seeds >= TinyFarmCrafting.StackLimit || seeds == 0 && slots >= TinyFarmCrafting.Slots(state)
            && packets > FarmPlotState.Capacity)
        {
            return IntentReason.InventoryFull;
        }
        return IntentReason.None;
    }

    private static bool SkillLocked(TinyFarmState state)
    {
        return state.Version < TinyFarmState.GiantSaveVersion || state.CurrentScene != TinyFarmSceneIds.Farm
            || TinyFarmFields.Skill(state).Rank < RequiredRank;
    }

    public static IntentReason CanSow(TinyFarmState state, FarmPlotState? bed, CropId crop)
    {
        if (SkillLocked(state))
        {
            return IntentReason.GiantLocked;
        }
        if (bed is null || !state.FarmPlots.Contains(bed))
        {
            return IntentReason.UnknownPlot;
        }
        if (bed.Count != 0)
        {
            return IntentReason.PlotOccupied;
        }
        if (TinyFarmFields.Covered(state, bed.Id))
        {
            return IntentReason.SoilResting;
        }
        if (state.ProductCount(TinyFarmIds.Player, Seed(crop)) == 0)
        {
            return IntentReason.ItemNotOwned;
        }
        return IntentReason.None;
    }
}
