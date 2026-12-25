namespace TinyFarm.Core;

public enum FarmSeason { Spring, Summer, Autumn, Winter }

public sealed record CropSeasons(FarmSeason Favoured, FarmSeason Slow, int ArtRow, FarmSeason? AlsoFavoured = null)
{
    public int DailyUnits(FarmSeason season)
    {
        if (season == Favoured || season == AlsoFavoured)
        {
            return 9;
        }
        return season == Slow ? 4 : 6;
    }
}

public readonly record struct FarmDate(int Year, FarmSeason Season, int Day)
{
    public override string ToString() => $"{Season} {Day}";
}

public static class TinyFarmCalendar
{
    public const int Dawn = 6 * 60;
    public const int Bedtime = 22 * 60;
    public const int SeasonLength = 28;
    public const int YearLength = SeasonLength * 4;
    public const int UnitsPerDay = 6;

    // Shipping and NPC schedules use civil dates. Gardens keep yesterday's
    // moisture through midnight, until the next 06:00 boundary.
    public static int FarmDay(int minute) => Math.Max(1, (minute - Dawn) / 1440 + 1);

    public static bool ReturnsHome(TinyFarmState state, int endMinute)
    {
        return state.Slice is not null && state.CurrentScene != TinyFarmSceneIds.DungeonEntrance
            && endMinute >= state.Minute / 1440 * 1440 + Bedtime;
    }

    public static FarmDate Date(int day)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(day, 1);
        int ordinal = day - 1;
        return new FarmDate(ordinal / YearLength + 1,
            (FarmSeason)(ordinal / SeasonLength % 4), ordinal % SeasonLength + 1);
    }

    // Authored weather is reproducible from the date alone, including after a reload.
    public static bool Rains(int day)
    {
        FarmDate date = Date(day);
        return date.Season switch
        {
            FarmSeason.Spring => date.Day is 2 or 6 or 10 or 11 or 15 or 19 or 24 or 27,
            FarmSeason.Summer => date.Day is 5 or 13 or 21 or 26,
            FarmSeason.Autumn => date.Day is 3 or 4 or 9 or 14 or 18 or 22 or 28,
            FarmSeason.Winter => date.Day is 4 or 10 or 17 or 24,
            _ => false
        };
    }

    public static int NextGrowth(CropDefinition crop, int progress, int dawnDay, int bonus = 0)
    {
        int delta = crop.Seasons?.DailyUnits(Date(dawnDay).Season) ?? 1;
        return Math.Min(crop.RequiredGrowth, progress + Math.Max(1, delta + bonus));
    }

    // Earliest harvest assuming watering each remaining day, even across New Year.
    public static int HarvestDay(CropDefinition crop, int progress, int today, int bonus = 0)
    {
        int day = today;
        while (progress < crop.RequiredGrowth)
        {
            day++;
            progress = NextGrowth(crop, progress, day, bonus);
        }
        return day;
    }

    public static int ArtStage(CropDefinition crop, int progress)
    {
        if (progress >= crop.RequiredGrowth)
        {
            return 3;
        }
        return progress == 0 ? 0 : 1 + (progress * 2 >= crop.RequiredGrowth ? 1 : 0);
    }

    public static bool AutoWater(TinyFarmState state, FarmPlotState bed, int day)
    {
        return TinyFarmCultivation.HasSpringWater(state, bed)
            || state.Version >= TinyFarmState.CalendarSaveVersion && Rains(day);
    }
}

public sealed record SelectSeedIntent(CropId Crop) : GameIntent;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveSelectSeed(TinyFarmState state, ActorState actor,
        IntentEnvelope envelope, SelectSeedIntent intent)
    {
        if (!actor.IsPlayer || state.Version < TinyFarmState.CalendarSaveVersion
            || state.Slice is null || !TinyFarmExchange.Known(state, intent.Crop)
            || definitions?.Crops.Any(crop => crop.Id == intent.Crop) != true)
        {
            return Rejected(envelope, IntentReason.UnknownCrop);
        }
        state.Slice = state.Slice with { SelectedCrop = intent.Crop };
        state.SelectedHotbarSlot = 1;
        return Accepted(envelope, new GameEvent(GameEventKind.SeedSelected, actor.Id, Crop: intent.Crop));
    }

    private static int GrowthDay(TinyFarmState state)
    {
        return state.Version >= TinyFarmState.CalendarSaveVersion ? TinyFarmCalendar.FarmDay(state.Minute) : state.Day;
    }

    private void AdvanceClock(TinyFarmState state, ActorId actor, int targetMinute, List<GameEvent> events)
    {
        if (state.Slice?.Barn is not null || state.Slice?.Wool is not null)
        {
            TinyFarmBarn.Advance(state, definitions!, targetMinute);
        }
        int previous = GrowthDay(state);
        state.Minute = targetMinute;
        CollectShipments(state, events);
        int current = GrowthDay(state);
        for (int day = previous + 1; day <= current; day++)
        {
            AdvanceDay(state, actor, day, events);
        }
    }
}
