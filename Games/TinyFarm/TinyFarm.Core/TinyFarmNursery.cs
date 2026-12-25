namespace TinyFarm.Core;

// Pen order is permanent. Chicken slots are append-only and every other
// species has one home. A home and its arrival date identify a resident
// even after a rename, or when two generations share a name.
public enum AnimalHome { Hen, HenTwo, HenThree, Cow, Goat, Duck, Rabbit, Sheep, Alpaca, Pig }
public enum Marking { Native, Chestnut, Dapple }
public enum Temper { Steady, Gentle, Thrifty }
public enum Match { Briar, Brook, Foster }
public enum NurseryAction { Reserve, Welcome }

public sealed record NurseryIntent(NurseryAction Action, AnimalHome Home, Match Match,
    int Day, int Revision, int HomeDay) : GameIntent;

public sealed record Resident(AnimalHome Home, string Name, int HomeDay, int Trust, int Output,
    int Milked, bool Adult, bool Fed, bool Collect, Temper Temper);

public sealed record Pairing(AnimalHome Home, Match Mate, int Started, int HomeDay);
public sealed record Heritage(int Generation, Marking Coat, Temper Temper);
public sealed record Retirement(Resident Animal, Pairing Pair, int Moved, string Young);
public sealed record FamilyMember(Resident Animal, Heritage Line, string? Sire, int ArchiveIndex);

public sealed record NurseryProgress(IReadOnlyList<Retirement> Retired, Pairing? Pending = null);

public static partial class TinyFarmNursery
{
    public const string Prefix = "tinyfarm-generations-l9;";
    public static readonly SceneId Common = new("willow-common");
    public const int Price = 6;
    public const int Meals = 4;
    public const int Trust = 3;
    public static readonly Heritage Founder = new(1, Marking.Native, Temper.Steady);

    public static bool Enabled(TinyFarmState state) => TinyFarmShow.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static NurseryProgress Book(TinyFarmState state) => state.Slice?.Nursery ?? new([]);
    public static int Revision(NurseryProgress book) => book.Retired.Count * 2 + (book.Pending is null ? 0 : 1);

    public static AnimalHome Home(FibreKind kind) => AnimalHome.Duck + (int)kind;
    public static AnimalHome Home(DairyKind kind) => kind == DairyKind.Cow ? AnimalHome.Cow : AnimalHome.Goat;
    public static bool Hen(AnimalHome home) => home <= AnimalHome.HenThree;
    public static string Species(AnimalHome home) => Hen(home) ? "Hen" : home.ToString();
    public static int Maturity(AnimalHome home) => home switch
    {
        AnimalHome.Cow => 4,
        >= AnimalHome.Duck => TinyFarmWool.Profile((FibreKind)(home - AnimalHome.Duck)).Maturity,
        _ => 3
    };
    public static int Due(Pairing pair) => pair.Started + (Hen(pair.Home) || pair.Home == AnimalHome.Duck ? 2 : 3);

    public static int Tend(int trust, Temper temper)
    {
        int gain = trust == 0 && temper == Temper.Gentle ? 2 : 1;
        return Math.Min(10, trust + gain);
    }

    public static int MaxTrust(int day, int arrival, Temper temper) =>
        Math.Min(10, day - arrival + (temper == Temper.Gentle ? 2 : 1));

    public static bool Spare(Temper temper, int day, int arrival) =>
        temper == Temper.Thrifty && day > arrival && (day - arrival) % 4 == 0;

    public static Resident[] Residents(TinyFarmState state)
    {
        var list = new List<Resident>();
        foreach (var bird in state.Slice?.Pasture?.Flock ?? [])
        {
            list.Add(new Resident((AnimalHome)list.Count, bird.Name, bird.HomeDay, bird.Trust, bird.Laid,
                0, bird.Adult, bird.Morning is not (HenMorning.Hungry or HenMorning.Arrived), bird.Eggs > 0, bird.Temper));
        }
        foreach (var animal in state.Slice?.Barn?.Herd ?? [])
        {
            list.Add(new Resident(Home(animal.Kind), animal.Name, animal.HomeDay, animal.Trust, animal.Bottles,
                animal.Milked, animal.Adult, animal.Fed, animal.MilkDay > 0, animal.Temper));
        }
        foreach (var animal in state.Slice?.Wool?.Animals ?? [])
        {
            list.Add(new Resident(Home(animal.Kind), animal.Name, animal.HomeDay, animal.Trust, animal.Gathered,
                0, animal.Adult, animal.Meal.HasValue, animal.Ready, animal.Temper));
        }
        return list.ToArray();
    }

    // The regional stud book supplies a new, unrelated sire for each match.
    // A founder starts a marked line. Later crosses alternate the two traits
    // retained from the dam. No numerical bonus accumulates down the line.
    public static Heritage Child(Heritage dam, Match mate)
    {
        if (mate == Match.Foster)
        {
            return Founder;
        }
        var coat = mate == Match.Briar ? Marking.Chestnut : Marking.Dapple;
        var temper = mate == Match.Briar ? Temper.Gentle : Temper.Thrifty;
        if (dam.Generation == 1)
        {
            return new Heritage(2, coat, temper);
        }
        return dam.Generation % 2 == 0
            ? new Heritage(dam.Generation + 1, coat, dam.Temper)
            : new Heritage(dam.Generation + 1, dam.Coat, temper);
    }

    public static Heritage Line(TinyFarmState state, AnimalHome home, int at = int.MaxValue)
    {
        var line = Founder;
        foreach (var row in Book(state).Retired)
        {
            if (row.Moved > at)
            {
                break;
            }
            if (row.Animal.Home == home)
            {
                line = Child(line, row.Pair.Mate);
            }
        }
        return line;
    }

    public static string Sire(Pairing pair) => pair.Mate == Match.Foster
        ? "Foster" : $"{pair.Mate} #{pair.Started}";

    // A foster handover starts an unrelated line in the same stall. The
    // older pedigree remains reachable from any of its retirement cards.
    public static FamilyMember[] Pedigree(TinyFarmState state, Resident focus)
    {
        var members = new List<FamilyMember>();
        var line = Founder;
        string? sire = null;
        var records = Book(state).Retired;
        for (int i = 0; i < records.Count; i++)
        {
            var entry = records[i];
            if (entry.Animal.Home != focus.Home)
            {
                continue;
            }
            members.Add(new FamilyMember(entry.Animal, line, sire, i));
            line = Child(line, entry.Pair.Mate);
            if (entry.Pair.Mate == Match.Foster)
            {
                if (entry.Moved > focus.HomeDay)
                {
                    return members.ToArray();
                }
                members.Clear();
                sire = null;
            }
            else
            {
                sire = Sire(entry.Pair);
            }
        }
        var current = Residents(state).Single(row => row.Home == focus.Home);
        members.Add(new FamilyMember(current, line, sire, -1));
        return members.ToArray();
    }

    public static string YoungName(TinyFarmState state, AnimalHome home)
    {
        string[] names = ["Pippin", "Fern", "Mallow", "Juniper", "Tansy", "Maple", "Honey", "Basil",
            "Pepper", "Sage", "Blossom", "Linden", "Poppy", "Sorrel", "Clover", "Hazel"];
        var book = Book(state);
        var used = Residents(state).Select(row => row.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var row in book.Retired.Where(row => row.Animal.Home == home).TakeLast(4))
        {
            used.Add(row.Animal.Name);
        }
        int offset = ((int)home + book.Retired.Count) % names.Length;
        return names.Skip(offset).Concat(names.Take(offset)).First(name => !used.Contains(name));
    }

    public static string? Blocked(TinyFarmState state, NurseryIntent order)
    {
        var book = Book(state);
        var resident = Residents(state).FirstOrDefault(row => row.Home == order.Home);
        if (resident is null || order.HomeDay != resident.HomeDay || !Enum.IsDefined(order.Match)
            || !Enum.IsDefined(order.Action) || order.Day != TinyFarmCommerce.Today(state)
            || order.Revision != Revision(book))
        {
            return "The register has changed. Check the family again.";
        }
        if (order.Action == NurseryAction.Reserve)
        {
            if (book.Pending is not null)
            {
                return "One family at a time. Visit the nursery first.";
            }
            if (!resident.Adult)
            {
                return "Raise this youngster to adulthood first.";
            }
            if (order.Match != Match.Foster && (!resident.Fed || resident.Trust < Trust))
            {
                return "Pairing needs breakfast today and at least 3 trust.";
            }
            return state.Actor(TinyFarmIds.Player).Money < Price ? "Bring 6 coins for nursery care." : null;
        }
        if (book.Pending is not { } pair || pair.Home != order.Home || pair.Mate != order.Match)
        {
            return "This family has no reservation.";
        }
        if (order.Day < Due(pair))
        {
            return $"The nursery opens on {TinyFarmCalendar.Date(Due(pair))}.";
        }
        return resident.Collect ? $"Collect {resident.Name}'s produce before retirement." : null;
    }
}
