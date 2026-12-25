using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public enum PastureAction { Mend, BuyGate, Roof, BuyRoof, Adopt, Name, Feed, Tend, Collect }
public enum Ration { Protein, Grain, Balanced }
public enum HenMorning { Arrived, Growing, Mature, Hungry, Cold, Full, Laid, Double }

public sealed record PastureIntent(PastureAction Action, int Day, int Revision, int Bird = 0,
    Ration Feed = Ration.Protein, string? Name = null) : GameIntent;

public sealed record Chicken(string Name, int HomeDay, int Growth = 0, int Trust = 0, int Tended = 0,
    int Eggs = 0, int Laid = 0, HenMorning Morning = HenMorning.Arrived,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] Temper Temper = Temper.Steady)
{
    [JsonIgnore]
    public bool Adult => Growth == TinyFarmPasture.Maturity;

    public Chicken Wake(int day, Ration? feed)
    {
        if (feed is null)
        {
            return this with { Morning = HenMorning.Hungry };
        }
        bool tended = Tended == day - 1;
        if (!Adult)
        {
            int growth = Growth + 1;
            return this with
            {
                Growth = growth,
                Morning = growth == TinyFarmPasture.Maturity ? HenMorning.Mature : HenMorning.Growing
            };
        }
        if (Eggs == TinyFarmPasture.NestSize)
        {
            return this with { Morning = HenMorning.Full };
        }
        if (TinyFarmCalendar.Date(day).Season == FarmSeason.Winter && !tended
            && Trust < TinyFarmPasture.Settled && feed != Ration.Balanced)
        {
            return this with { Morning = HenMorning.Cold };
        }
        bool extra = feed == Ration.Balanced && tended && Trust >= TinyFarmPasture.Settled;
        int count = Math.Min(extra ? 2 : 1, TinyFarmPasture.NestSize - Eggs);
        return this with
        {
            Eggs = Eggs + count,
            Laid = checked(Laid + count),
            Morning = count == 2 ? HenMorning.Double : HenMorning.Laid
        };
    }
}

public sealed record PastureProgress(int Visit, int Revision = 0, int Gate = 0, int Coop = 0,
    int First = 0, IReadOnlyList<Chicken>? Birds = null, IReadOnlyList<Ration>? Trough = null)
{
    [JsonIgnore]
    public IReadOnlyList<Chicken> Flock => Birds ?? [];
    [JsonIgnore]
    public IReadOnlyList<Ration> Feed => Trough ?? [];
    [JsonIgnore]
    public int Eggs => Flock.Sum(bird => bird.Eggs);
}

public static class TinyFarmPasture
{
    public const string Prefix = "tinyfarm-old-pasture-l3;";
    public static readonly SceneId Meadow = new("old-pasture");
    public static readonly ProductId Egg = new("egg");
    public const int Maturity = 3;
    public const int Settled = 4;
    public const int NestSize = 3;
    public const int Capacity = 3;
    public const int TroughSize = 12;
    public const int ChickPrice = 16;
    public const int GatePrice = 4;
    public const int RoofPrice = 6;
    public const int NameLimit = 12;

    public static bool Enabled(TinyFarmState state) => TinyFarmBarn.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool AtGate(TinyFarmState state, TinyFarmDefinitions definitions) =>
        state.CurrentScene == TinyFarmSceneIds.Farm && TinyFarmSpatialQueries.SelectInteractionTarget(
            state, TinyFarmIds.Player, definitions.Scenes)?.SceneObject?.Value == "pasture-gate";

    public static void Invite(TinyFarmState state, int day)
    {
        if (Enabled(state) && state.Slice!.Pasture is null && state.Slice.Wagon is { } wagon
            && wagon.Lifetime >= TinyFarmProvisioner.Target && wagon.LastDelivery < day)
        {
            state.Slice = state.Slice with { Pasture = new PastureProgress(day) };
        }
    }

    internal static void Dawn(TinyFarmState state, int day)
    {
        Invite(state, day);
        if (state.Slice?.Pasture is not { Coop: > 0 } yard)
        {
            return;
        }
        var flock = yard.Flock.ToArray();
        int meals = 0;
        int fed = 0;
        for (int i = 0; i < flock.Length; i++)
        {
            int index = (yard.First + i) % flock.Length;
            var bird = flock[index];
            bool available = meals < yard.Feed.Count;
            flock[index] = bird.Wake(day, available ? yard.Feed[meals] : null);
            if (available)
            {
                fed++;
                if (!TinyFarmNursery.Spare(bird.Temper, day, bird.HomeDay))
                {
                    meals++;
                }
            }
        }
        // With a short trough, the first bird to miss a meal eats first tomorrow.
        state.Slice = state.Slice with
        {
            Pasture = yard with
            {
                First = (yard.First + fed) % flock.Length,
                Birds = flock,
                Trough = yard.Feed.Skip(meals).ToArray(),
                Revision = checked(yard.Revision + 1)
            }
        };
    }

    public static bool ValidName(string? name) => name is { Length: > 0 and <= NameLimit }
        && name == name.Trim() && name.Any(char.IsAsciiLetter)
        && name.All(c => char.IsAsciiLetter(c) || c is ' ' or '-' or '\'');

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Pasture is not { } yard)
        {
            if (state.CurrentScene == Meadow)
            {
                throw new InvalidDataException("The pasture has no gate.");
            }
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || state.Slice.Wagon is not { Lifetime: >= TinyFarmProvisioner.Target }
            || yard.Visit < 1 || yard.Visit > day || yard.Revision < 0 || yard.Revision == int.MaxValue
            || yard.Gate != 0 && (yard.Gate < yard.Visit || yard.Gate > day)
            || yard.Gate == 0 && (yard.Coop != 0 || state.CurrentScene == Meadow)
            || yard.Coop != 0 && (yard.Coop < yard.Gate || yard.Coop > day)
            || yard.First < 0 || yard.First >= Math.Max(1, yard.Flock.Count)
            || yard.Feed.Count > TroughSize || yard.Feed.Any(feed => !Enum.IsDefined(feed))
            || yard.Coop == 0 && (yard.Feed.Count != 0 || yard.Flock.Count != 0)
            || yard.Coop != 0 && yard.Flock.Count is < 1 or > Capacity)
        {
            throw new InvalidDataException("Invalid pasture or feeder.");
        }
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bird in yard.Flock)
        {
            if (bird is null || !ValidName(bird.Name) || !names.Add(bird.Name)
                || bird.HomeDay < yard.Coop || bird.HomeDay > day || !Enum.IsDefined(bird.Morning)
                || bird.Growth is < 0 or > Maturity || bird.Growth > day - bird.HomeDay
                || bird.Trust is < 0 or > 10 || bird.Trust > TinyFarmNursery.MaxTrust(day, bird.HomeDay, bird.Temper)
                || bird.Tended != 0 && (bird.Tended < bird.HomeDay || bird.Tended > day)
                || bird.Eggs is < 0 or > NestSize || bird.Eggs > bird.Laid
                || bird.Laid > 2L * Math.Max(0, day - bird.HomeDay - Maturity) || !bird.Adult && bird.Laid != 0)
            {
                throw new InvalidDataException("Invalid chicken or nest.");
            }
        }
    }
}
