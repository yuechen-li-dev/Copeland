namespace TinyFarm.Core;

public enum GrandPage { Garden, Cellar, Letters, Toast, Album }
public enum GrandAction { Garden, Cellar, Sign, Dispatch, Collect, Toast }

public sealed record GrandIntent(GrandAction Action, int Day, int Revision, int VaultRevision,
    ProductId? Product = null, int Lot = 0, HarbourRoute Route = HarbourRoute.Growers) : GameIntent;

public sealed record VintageOrigin(int Beds, HarbourRoute? Charter, ActorId? Friend, int Points);
public sealed record GrandEntry(Serving Sample, WineBottle? Bottle);
public sealed record GrandOrder(HarbourRoute Route, int Signed, int Bonus, int Sent = 0, GrandEntry? Cargo = null);
public sealed record GrandMemory(GrandPage Page, int Day, GrandEntry Entry, int Coins,
    GrandOrder? Letter = null, ActorId? Guest = null, int Gain = 0);
public sealed record GrandProgress(int Revision, GrandOrder? Order, int Ribbons, int Delivered, int Toasts,
    IReadOnlyList<GrandMemory> Album);

public static partial class TinyFarmGrand
{
    public const string Prefix = "tinyfarm-grand-vintage-c8;";
    public const int Pages = 16;

    public static bool Enabled(TinyFarmState state) => TinyFarmProvisioner.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static VintageOrigin? Capture(TinyFarmState state)
    {
        if (!Enabled(state))
        {
            return null;
        }
        var friend = state.Slice!.Friends?.Where(row => row.Points > 0)
            .OrderByDescending(row => row.Points).ThenBy(row => row.Villager.Value, StringComparer.Ordinal).FirstOrDefault();
        return new VintageOrigin(state.Slice.Fields?.Sites.Count ?? 0, state.Slice.Harbour?.Charter,
            friend?.Villager, friend?.Points ?? 0);
    }

    internal static bool ValidOrigin(TinyFarmState state, VatBatch batch)
    {
        if (batch.Origin is not { } origin)
        {
            return true;
        }
        if (!Enabled(state) || origin.Beds < 0 || origin.Beds > (state.Slice!.Fields?.Sites.Count ?? 0)
            || origin.Charter is { } route && (route != state.Slice.Harbour?.Charter || state.Slice.Harbour.Chartered > batch.Filled))
        {
            return false;
        }
        if (origin.Friend is not { } friend)
        {
            return origin.Points == 0;
        }
        return TinyFarmFriendships.IsResident(state, friend) && origin.Points > 0
            && origin.Points <= TinyFarmFriendships.Get(state, friend).Points;
    }

    public static GrandProgress Progress(TinyFarmState state)
    {
        var book = state.Slice?.Grand ?? new GrandProgress(0, null, 0, 0, 0, []);
        if (book.Order is { Sent: 0 } order && TinyFarmFerry.NextVisit(state) > TinyFarmHarbour.Deadline(state, order.Signed))
        {
            return book with { Order = null };
        }
        return book;
    }

    public static GrandEntry[] Tray(TinyFarmState state, GrandPage page)
    {
        var vault = TinyFarmVault.Progress(state);
        var entries = new List<GrandEntry>();
        foreach (var sample in TinyFarmCircle.Tray(state))
        {
            if (page == GrandPage.Garden && sample.Lot > 0 || page == GrandPage.Cellar && sample.Lot == 0
                || page == GrandPage.Toast && sample.Lot == 0 && !Collaboration(sample))
            {
                continue;
            }
            var bottle = sample.Lot == 0 ? null : vault.Bottles.First(row => row.Lot == sample.Lot && row.Store == BottleStore.Bag);
            entries.Add(new GrandEntry(sample, bottle));
        }
        return entries.ToArray();
    }

    private static bool Collaboration(Serving sample) => TinyFarmCircle.Partners.Any(row => row.Dish.Id == sample.Product);

    public static CultureTrait Theme(int day) => TinyFarmCalendar.Date(day).Season switch
    {
        FarmSeason.Spring => CultureTrait.Aroma,
        FarmSeason.Summer => CultureTrait.Acidity,
        FarmSeason.Autumn => CultureTrait.Sweetness,
        _ => CultureTrait.Body
    };

    public static int Strength(GrandEntry entry, CultureTrait trait) => entry.Sample.Profile.Scores()[(int)trait - 1];

    public static int Score(GrandEntry entry, int day)
    {
        int reserve = entry.Bottle?.Reserve == true ? 2 : 0;
        return entry.Sample.Profile.Scores().Sum() + Strength(entry, Theme(day)) + reserve;
    }

    // The dry cup has no barrel bonus. Each season has a winning
    // alcohol-free recipe even without graded fruit from the glasshouse.
    public static (string Name, int Points) Rival(bool cellar, int day)
    {
        var season = TinyFarmCalendar.Date(day).Season;
        if (cellar)
        {
            return season switch
            {
                FarmSeason.Spring => ("Linn's May Mead", 16),
                FarmSeason.Summer => ("Pell's Sour Ale", 17),
                FarmSeason.Autumn => ("Linn's Late Perry", 18),
                _ => ("Pell's Oak Red", 18)
            };
        }
        return season switch
        {
            FarmSeason.Spring => ("Rue's Petal Tea", 15),
            FarmSeason.Summer => ("Kit's Lime Brine", 15),
            FarmSeason.Autumn => ("Rue's Plum Ice", 15),
            _ => ("Kit's Root Pie", 16)
        };
    }

    public static FairRibbon Medal(GrandEntry entry, int day)
    {
        int points = Score(entry, day);
        if (points > Rival(entry.Bottle is not null, day).Points)
        {
            return FairRibbon.Gold;
        }
        return points >= 14 ? FairRibbon.Silver : FairRibbon.Bronze;
    }

    private static int Value(TinyFarmDefinitions definitions, GrandEntry entry) =>
        entry.Bottle?.Price ?? definitions.Item(entry.Sample.Product).SellPrice;

    public static int Prize(TinyFarmDefinitions definitions, GrandEntry entry, int day) =>
        Value(definitions, entry) + 10 * (int)Medal(entry, day);

    public static CultureTrait Request(HarbourRoute route) => route switch
    {
        HarbourRoute.Growers => CultureTrait.Aroma,
        HarbourRoute.Merchants => CultureTrait.Body,
        _ => CultureTrait.Sweetness
    };

    public static GrandOrder Offer(TinyFarmState state, HarbourRoute route)
    {
        int day = TinyFarmCommerce.Today(state);
        return new GrandOrder(route, day, TinyFarmHarbour.OrderBonus(state, day));
    }

    public static bool Matches(GrandOrder order, GrandEntry entry) =>
        Strength(entry, Request(order.Route)) >= 3;

    public static int Payment(TinyFarmDefinitions definitions, GrandOrder order, GrandEntry entry) =>
        Value(definitions, entry) + 8 + order.Bonus + 2 * Strength(entry, Theme(order.Signed));

    public static ActorId? Guest(TinyFarmState state)
    {
        if (!TinyFarmFestival.InSquare(state))
        {
            return null;
        }
        if (TinyFarmFeast.SetUp(state) && state.Slice?.Feast is { } feast && feast.Hosted == TinyFarmCommerce.Today(state))
        {
            return feast.Menu.Friend;
        }
        if (TinyFarmFestival.Playing(state) && TinyFarmFestival.Today(state).Guest is string guest)
        {
            return TinyFarmFestival.Guests.Single(row => row.Key == guest).Friend;
        }
        return null;
    }

    public static bool Mature(GrandEntry entry, int day)
    {
        if (entry.Bottle is not { } bottle)
        {
            return Collaboration(entry.Sample);
        }
        return Ready(bottle.First) && (bottle.Second is null || Ready(bottle.Second));

        bool Ready(Vintage wine) => wine.Batch is { } batch
            && (wine.Reserve || TinyFarmCalendar.Date(batch.Filled).Year < TinyFarmCalendar.Date(day).Year);
    }

    public static bool Done(TinyFarmState state, GrandPage page) =>
        Progress(state).Album.Any(row => row.Day == TinyFarmCommerce.Today(state) && row.Page == page);

    public static string? Closed(TinyFarmState state, GrandPage page, GrandEntry? entry)
    {
        if (page == GrandPage.Letters)
        {
            if (!TinyFarmHarbour.Unlocked(state))
            {
                return "Complete all three seed trials";
            }
            if (Progress(state).Order is not { } order)
            {
                return null;
            }
            if (order.Sent == 0 && (entry is null || !Matches(order, entry)))
            {
                return $"Bring {Request(order.Route)} 3 or higher";
            }
            if (order.Sent == TinyFarmCommerce.Today(state))
            {
                return "Return on the next crossing";
            }
            if (!TinyFarmFerry.AtPier(state) || TinyFarmFerry.Visitor(state) is null)
            {
                return "Pier on ferry days, 9am to 5pm";
            }
            return null;
        }
        if (Done(state, page))
        {
            return "Already celebrated today";
        }
        if (page == GrandPage.Toast)
        {
            if (Guest(state) is not { } guest)
            {
                return "Sit at the fair table or host a feast";
            }
            if (entry is null || !Mature(entry, TinyFarmCommerce.Today(state)))
            {
                return "Bring an old label or a shared dish";
            }
            if (entry.Bottle is not null && TinyFarmCircle.Dry(guest))
            {
                return "This friend wants a shared dish";
            }
            return null;
        }
        if (!TinyFarmFestival.Playing(state))
        {
            return "Meet in the square on fair day";
        }
        return entry is null ? "Bring an entry in your bag" : null;
    }
}
