namespace TinyFarm.Core;

public enum ForageCrop { Grass, Clover, Alfalfa, Wildflowers, WinterRye }
public enum PaddockSide { West, East }
public enum GrazingMode { Closed, West, East, Rotate }
public enum SiloMode { Hold, Auto, Winter }
public enum GrazingAction { Divide, Sow, Cut, Open, Close, Rotate, Feeder, Compost, Spread }

public sealed record GrazingIntent(GrazingAction Action, int Day, int Revision,
    PaddockSide Side = PaddockSide.West, ForageCrop Crop = ForageCrop.Grass) : GameIntent;

// A ration from a dairy rack and a meal from the land are mutually exclusive.
// Stored hay loses its fresh forage bonus and has no paddock destination.
public sealed record PastureMeal(PaddockSide? Side = null, ForageCrop? Crop = null);
public sealed record ForageProfile(string Name, int Limit, int Growth, int Recovery, string Hint);
public sealed record Paddock(ForageCrop? Crop = null, int Portions = 0, int Soil = 80)
{
    public int DailyGrowth(FarmSeason season)
    {
        if (Crop is not ForageCrop crop)
        {
            return 0;
        }
        int growth = TinyFarmGrazing.Profile(crop).Growth;
        if (season == FarmSeason.Winter)
        {
            growth = crop == ForageCrop.WinterRye ? 1 : 0;
        }
        else if (crop == ForageCrop.Alfalfa && season == FarmSeason.Summer)
        {
            growth += 2;
        }
        if (Soil < 40)
        {
            growth /= 2;
        }
        return growth;
    }

    internal Paddock FinishDay(FarmSeason season, int eaten)
    {
        if (eaten > 0)
        {
            return this with { Portions = Portions - eaten, Soil = Math.Max(0, Soil - eaten * 6) };
        }
        if (Crop is not ForageCrop crop)
        {
            return this with { Soil = Math.Min(100, Soil + 4) };
        }
        var profile = TinyFarmGrazing.Profile(crop);
        return this with
        {
            Portions = Math.Min(profile.Limit, Portions + DailyGrowth(season)),
            Soil = Math.Min(100, Soil + profile.Recovery)
        };
    }
}

public sealed record GrazingProgress(int Divided, Paddock West, Paddock East,
    GrazingMode Mode = GrazingMode.Closed, PaddockSide Next = PaddockSide.West,
    SiloMode Feeder = SiloMode.Hold, int Hay = 0, int Manure = 0, int ReadyDay = 0,
    int Compost = 0, int First = 0)
{
    public Paddock Get(PaddockSide side) => side == PaddockSide.West ? West : East;

    public GrazingProgress Set(PaddockSide side, Paddock value) =>
        side == PaddockSide.West ? this with { West = value } : this with { East = value };

    public bool DrawHay(FarmSeason season) =>
        Feeder == SiloMode.Auto || Feeder == SiloMode.Winter && season == FarmSeason.Winter;

    public PaddockSide? OpenAt(int day, int herd)
    {
        if (Mode == GrazingMode.Closed || TinyFarmCalendar.Rains(day))
        {
            return null;
        }
        int Available(Paddock plot)
        {
            if (plot.Soil < 20 || TinyFarmCalendar.Date(day).Season == FarmSeason.Winter
                && plot.Crop != ForageCrop.WinterRye)
            {
                return 0;
            }
            return plot.Portions;
        }
        if (Mode != GrazingMode.Rotate)
        {
            var gate = Mode == GrazingMode.West ? PaddockSide.West : PaddockSide.East;
            return Available(Get(gate)) > 0 ? gate : null;
        }

        var other = TinyFarmGrazing.Opposite(Next);
        int preferred = Available(Get(Next));
        int alternate = Available(Get(other));
        if (preferred >= herd || preferred > 0 && preferred >= alternate)
        {
            return Next;
        }
        return alternate > 0 ? other : null;
    }
}

public static class TinyFarmGrazing
{
    public const string Prefix = "tinyfarm-greener-pastures-l5;";
    public const int SiloSize = 64;
    public const int HeapSize = 24;
    public const int CompostCost = 4;
    public const int CompostLimit = 12;

    private static readonly ForageProfile[] Crops =
    [
        new("Grass", 9, 3, 5, "Quick spring and autumn regrowth."),
        new("Clover", 8, 2, 10, "Restores 10 soil per resting dawn."),
        new("Alfalfa", 12, 2, 4, "Double growth in summer. Rich feed."),
        new("Wildflowers", 6, 1, 15, "Restores 15 soil per resting dawn."),
        new("Winter rye", 8, 2, 5, "Grows and feeds through winter.")
    ];

    public static ForageProfile Profile(ForageCrop crop) => Crops[(int)crop];

    public static bool Enabled(TinyFarmState state) => TinyFarmDairy.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static PaddockSide Opposite(PaddockSide side) =>
        side == PaddockSide.West ? PaddockSide.East : PaddockSide.West;

    public static BarnProgress Dawn(BarnProgress barn, int day)
    {
        if (barn.Grazing is not { } land)
        {
            return barn with { Herd = barn.Herd.Select(animal => animal.Wake(day)).ToArray() };
        }
        var season = TinyFarmCalendar.Date(day).Season;
        var herd = barn.Herd.ToArray();
        var gate = land.OpenAt(day, herd.Length);
        var plot = gate is PaddockSide side ? land.Get(side) : null;
        int hay = land.Hay;
        int eaten = 0;
        int fed = 0;
        int? missed = null;
        int first = land.First;
        // With one bite left, let the animal with a full rack eat indoors.
        if (plot?.Portions == 1 && herd.Length == 2
            && herd[first].Meals.Count > 0 && herd[1 - first].Meals.Count == 0)
        {
            first = 1 - first;
        }
        for (int i = 0; i < herd.Length; i++)
        {
            int index = (first + i) % herd.Length;
            var animal = herd[index];
            PastureMeal? meal = null;
            if (plot is not null && eaten < plot.Portions)
            {
                meal = new PastureMeal(gate, plot.Crop);
                eaten++;
            }
            else if (animal.Meals.Count == 0 && hay > 0 && land.DrawHay(season))
            {
                meal = new PastureMeal();
                hay--;
            }
            herd[index] = animal.Wake(day, meal);
            if (herd[index].Fed)
            {
                fed++;
            }
            else
            {
                missed ??= index;
            }
        }
        bool finished = land.ReadyDay == day;
        return barn with
        {
            Herd = herd,
            Grazing = land with
            {
                West = land.West.FinishDay(season, gate == PaddockSide.West ? eaten : 0),
                East = land.East.FinishDay(season, gate == PaddockSide.East ? eaten : 0),
                Next = gate.HasValue ? Opposite(gate.Value) : land.Next,
                First = missed ?? (land.First + 1) % herd.Length,
                Hay = hay,
                Manure = Math.Min(HeapSize, land.Manure + fed),
                Compost = land.Compost + (finished ? 1 : 0),
                ReadyDay = finished ? 0 : land.ReadyDay
            }
        };
    }

    internal static void Validate(BarnProgress barn, int day, bool enabled)
    {
        if (barn.Grazing is not { } land)
        {
            if (barn.Herd.Any(animal => animal.FieldMeal is not null))
            {
                throw new InvalidDataException("Pasture meal without land.");
            }
            return;
        }
        if (!enabled || land.Divided < barn.Built || land.Divided > day
            || !Enum.IsDefined(land.Mode) || !Enum.IsDefined(land.Next) || !Enum.IsDefined(land.Feeder)
            || land.First < 0 || land.First >= barn.Herd.Count
            || land.Hay is < 0 or > SiloSize || land.Manure is < 0 or > HeapSize
            || land.Compost is < 0 or > CompostLimit
            || land.ReadyDay != 0 && (land.ReadyDay <= day || land.ReadyDay > day + 2 || land.Compost == CompostLimit))
        {
            throw new InvalidDataException("Invalid paddock, silo or compost heap.");
        }
        foreach (var plot in new[] { land.West, land.East })
        {
            if (plot is null || plot.Soil is < 0 or > 100 || plot.Portions < 0
                || plot.Crop is null && plot.Portions != 0
                || plot.Crop is ForageCrop crop && (!Enum.IsDefined(crop) || plot.Portions > Profile(crop).Limit))
            {
                throw new InvalidDataException("Invalid forage or soil reserve.");
            }
        }
        foreach (var animal in barn.Herd)
        {
            if (animal.FieldMeal is { } meal && (animal.Breakfast is not null || animal.HomeDay == day
                || day <= land.Divided || meal.Crop.HasValue != meal.Side.HasValue
                || meal.Crop is ForageCrop crop && !Enum.IsDefined(crop)
                || meal.Side is PaddockSide side && !Enum.IsDefined(side)))
            {
                throw new InvalidDataException("Invalid pasture meal.");
            }
        }
    }
}
