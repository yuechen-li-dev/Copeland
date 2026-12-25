using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public enum DairyKind { Cow, Goat }
public enum BarnGoal { Manger, Graze, Browse, Company, Shelter, Sleep }
public enum BarnAction { Welcome, Brush, Milk, Feed, Name }

public sealed record BarnIntent(BarnAction Action, DairyKind Stall, int Day, int Revision,
    Ration Feed = Ration.Protein, string? Name = null) : GameIntent;

public sealed record BarnObservation(DairyKind Kind, int Hour, bool Wet, bool Winter,
    bool Hungry, bool Paired, bool Met, bool Brushed, int Trust,
    bool Divided = false, PaddockSide? Grazed = null);

public sealed record DairyAnimal(DairyKind Kind, string Name, int HomeDay, IReadOnlyList<Ration> Meals,
    int Growth = 0, int Brushed = 0, int Trust = 0, Ration? Breakfast = null,
    int MilkDay = 0, int Milked = 0, int Bottles = 0, bool Rich = false,
    bool Met = false, BarnGoal From = BarnGoal.Shelter, BarnGoal Goal = BarnGoal.Shelter, int Since = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PastureMeal? FieldMeal = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MilkDiet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] Temper Temper = Temper.Steady)
{
    [JsonIgnore]
    public bool Fed => Breakfast is not null || FieldMeal is not null;
    [JsonIgnore]
    public int Maturity => Kind == DairyKind.Cow ? 4 : 3;
    [JsonIgnore]
    public bool Adult => Growth == Maturity;
    [JsonIgnore]
    public string Stage => Kind switch
    {
        DairyKind.Cow => Adult ? "Cow" : "Calf",
        _ => Adult ? "Goat" : "Kid"
    };

    public int Yield(int day)
    {
        if (MilkDay == 0)
        {
            return 0;
        }
        int amount = Kind == DairyKind.Cow ? 2 : 1;
        if (Brushed == day && (Rich || Kind == DairyKind.Goat))
        {
            amount++;
        }
        return amount;
    }

    internal DairyAnimal Wake(int day, PastureMeal? fieldMeal = null)
    {
        Ration? meal = fieldMeal is null && Meals.Count > 0 ? Meals[0] : null;
        bool fed = meal.HasValue || fieldMeal is not null;
        bool produce = fed && Adult && MilkDay == 0;
        bool comfortable = Kind == DairyKind.Cow && Brushed == day - 1 && Trust >= 4
            && (Met || meal == Ration.Balanced || fieldMeal?.Crop == ForageCrop.Alfalfa);
        return this with
        {
            Breakfast = meal,
            FieldMeal = fieldMeal,
            Meals = meal.HasValue && !TinyFarmNursery.Spare(Temper, day, HomeDay) ? Meals.Skip(1).ToArray() : Meals,
            Growth = fed && !Adult ? Growth + 1 : Growth,
            MilkDay = produce ? day : MilkDay,
            MilkDiet = produce ? meal?.ToString() ?? fieldMeal?.Crop?.ToString() ?? "Hay" : MilkDiet,
            Rich = produce ? comfortable : Rich,
            Met = false
        };
    }
}

public sealed record BarnProgress(int Built, int Revision, IReadOnlyList<DairyAnimal> Herd,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GrazingProgress? Grazing = null);

public static class TinyFarmBarn
{
    public const string Prefix = "tinyfarm-barn-l4;";
    public static readonly SceneId Yard = new("barnyard");
    public static readonly ProductId Milk = new("milk");
    public const int RepairPrice = 18;
    public const int AdoptionPrice = 20;
    public const int RackSize = 12;
    public const int StarterMeals = 8;
    public const int TravelMinutes = 3;

    public static bool Enabled(TinyFarmState state) => TinyFarmGrazing.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool Ready(TinyFarmState state) =>
        state.Slice?.Pasture?.Flock.Any(bird => bird.Laid > 0) == true
        || TinyFarmNursery.Book(state).Retired.Any(row => TinyFarmNursery.Hen(row.Animal.Home) && row.Animal.Output > 0);

    public static DairyAnimal? Find(TinyFarmState state, DairyKind kind) =>
        state.Slice?.Barn?.Herd.FirstOrDefault(animal => animal.Kind == kind);

    // Resolve every crossed shift, even when a sleep or journey skips the whole day.
    // No simulation decisions are made by the renderer.
    internal static void Advance(TinyFarmState state, TinyFarmDefinitions definitions, int target)
    {
        const int shift = 120;
        var barn = state.Slice!.Barn;
        var wool = state.Slice.Wool;
        for (long next = ((long)state.Minute / shift + 1) * shift; next <= target; next += shift)
        {
            int clock = (int)(next % 1440);
            if (clock < TinyFarmCalendar.Dawn || clock >= TinyFarmCalendar.Bedtime)
            {
                continue;
            }
            if (wool is not null)
            {
                wool = TinyFarmWool.Shift(wool, definitions, (int)next);
            }
            if (barn is not null)
            {
                if (clock == TinyFarmCalendar.Dawn)
                {
                    barn = TinyFarmGrazing.Dawn(barn, TinyFarmCalendar.FarmDay((int)next));
                }
                barn = Plan(barn, definitions, (int)next);
            }
        }
        if (barn != state.Slice.Barn || wool != state.Slice.Wool)
        {
            state.Slice = state.Slice with { Barn = barn, Wool = wool };
        }
    }

    internal static BarnProgress Plan(BarnProgress barn, TinyFarmDefinitions definitions, int minute)
    {
        var choose = definitions.ChooseBarnGoal ?? throw new InvalidOperationException("Missing barn routine.");
        int day = TinyFarmCalendar.FarmDay(minute);
        bool winter = TinyFarmCalendar.Date(day).Season == FarmSeason.Winter;
        bool wet = TinyFarmCalendar.Rains(day);
        var herd = barn.Herd.ToArray();
        for (int i = 0; i < herd.Length; i++)
        {
            var animal = herd[i];
            bool hungry = !animal.Fed && day > animal.HomeDay;
            var goal = choose(new BarnObservation(animal.Kind, minute % 1440 / 60, wet, winter,
                hungry, herd.Length == 2, animal.Met, animal.Brushed == day, animal.Trust,
                barn.Grazing is not null, animal.FieldMeal?.Side));
            if (goal != animal.Goal)
            {
                herd[i] = animal with { From = animal.Goal, Goal = goal, Since = minute };
            }
        }
        if (herd.Length == 2 && herd[0].Goal == herd[1].Goal
            && herd[0].Goal is BarnGoal.Company or BarnGoal.Shelter)
        {
            herd[0] = herd[0] with { Met = true };
            herd[1] = herd[1] with { Met = true };
        }
        return barn with { Herd = herd, Revision = checked(barn.Revision + 1) };
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.CurrentScene == Yard && state.Slice?.Pasture is not { Coop: > 0 })
        {
            throw new InvalidDataException("The barnyard has no approach.");
        }
        if (state.Slice?.Barn is not { } barn)
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || !Ready(state) || barn.Built < state.Slice.Pasture!.Coop || barn.Built > day
            || barn.Revision is < 1 or int.MaxValue || barn.Herd is not { Count: 1 or 2 })
        {
            throw new InvalidDataException("Invalid barn or stalls.");
        }
        var kinds = new HashSet<DairyKind>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var animal in barn.Herd)
        {
            if (animal is null || !Enum.IsDefined(animal.Kind) || !kinds.Add(animal.Kind)
                || !TinyFarmPasture.ValidName(animal.Name) || !names.Add(animal.Name)
                || animal.HomeDay < barn.Built || animal.HomeDay > day
                || animal.Meals is null || animal.Meals.Count > RackSize || animal.Meals.Any(feed => !Enum.IsDefined(feed))
                || animal.Breakfast is Ration meal && !Enum.IsDefined(meal)
                || animal.Growth < 0 || animal.Growth > Math.Min(animal.Maturity, day - animal.HomeDay)
                || animal.Brushed != 0 && (animal.Brushed < animal.HomeDay || animal.Brushed > day)
                || animal.Trust is < 0 or > 10 || animal.Trust > TinyFarmNursery.MaxTrust(day, animal.HomeDay, animal.Temper)
                || animal.MilkDay != 0 && (!animal.Adult || animal.MilkDay <= animal.HomeDay + animal.Maturity
                    || animal.MilkDay <= animal.Milked || animal.MilkDay > day)
                || animal.Rich && animal.MilkDay == 0
                || animal.Milked != 0 && (!animal.Adult || animal.Milked <= animal.HomeDay + animal.Maturity || animal.Milked > day)
                || animal.Bottles < 0 || (animal.Bottles == 0) != (animal.Milked == 0)
                || animal.Bottles > 3L * Math.Max(0, day - animal.HomeDay - animal.Maturity)
                || !Enum.IsDefined(animal.From) || !Enum.IsDefined(animal.Goal)
                || animal.Since < (animal.HomeDay - 1L) * 1440 || animal.Since > state.Minute
                || animal.Met && barn.Herd.Count < 2)
            {
                throw new InvalidDataException("Invalid dairy animal, meal queue or milk record.");
            }
        }
        TinyFarmGrazing.Validate(barn, day, TinyFarmGrazing.Enabled(state));
    }
}
