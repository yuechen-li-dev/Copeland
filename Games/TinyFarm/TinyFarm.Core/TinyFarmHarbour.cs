namespace TinyFarm.Core;

public enum HarbourRoute { Growers, Merchants, Cooks }
public enum HarbourAction { Sign, Dispatch, Collect, Barter, Charter }

public sealed record HarbourIntent(HarbourAction Action, HarbourRoute Route, int Day) : GameIntent;
public sealed record OverseasOrder(HarbourRoute Route, int Signed, int Sent = 0);
public sealed record HarbourProgress(OverseasOrder? Order = null, int Completed = 0, int Paid = 0,
    HarbourRoute? Charter = null, int Chartered = 0, int Bartered = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    int Contacts = 0);

public sealed record TradingPartner(string Port, string Name, string Role, string Greeting, string Reply,
    ProductId Import, string Goods, ProductId Supply, int Count, int Fee, string Use,
    string Charter, string Benefit, string Opening);
public sealed record OverseasLetter(ProductId Cargo, int Quantity, int Price, string Message);

public static class TinyFarmHarbour
{
    public const string Prefix = "tinyfarm-merchant-seasons-e6;";
    public static readonly ProductId Shell = new("shell-grit");
    public static readonly ProductId Indigo = new("sea-indigo");
    public static readonly ProductId Honey = new("blossom-honey");
    public static readonly ProductId Cake = new("honey-cake");

    public static readonly IReadOnlyList<TradingPartner> Partners =
    [
        new("Fern Isle", "Nima", "Seed keeper",
            "I used to carry a whole beach up to the nursery in my pockets. A pinch of crushed shell keeps the seed trays draining.",
            "The school has planted a little Willowmere bed. Every child here knows the name of your river.",
            Shell, "Shell grit", new("maize"), 1, 3, "Sela trades a pouch for 3 maize packets on her shelves.",
            "Agricultural exchange", "Sela takes 2c off every imported seed packet. Saving seed in the Almanac gives one extra planting.",
            "Nima and Sela lay a row of wet seed trays along the rail. By dusk every tray has a name."),
        new("Blue Strait", "Oren", "Cargo master",
            "My mother wove this pattern. Count the little boats along the hem. She put one in for every year I came home.",
            "The quay hands know your mark now. I saw a boy tracing it in the salt on the warehouse steps.",
            Indigo, "Sea indigo", TinyFarmIds.Turnip, 2, 0, "Wrap a squash in the cloth at Sela's scales for 30c.",
            "Merchant harbour", "Sela pays 2c more per crop at the scales. Each new overseas order pays an extra 6c.",
            "The first weights arrive on the morning boat. Oren finds a level board and Sela opens the scales."),
        new("Ember Bay", "Lale", "Pastry cook",
            "Our bees work the orange terraces. Bram says the scent gets through two doors and a flour sack.",
            "Your parcel lasted one supper. A little girl stayed behind to scrape the bowls and asked where you live.",
            Honey, "Blossom honey", TinyFarmProcessing.Meal, 1, 4, "Bram bakes it with 1 flour into honey cake at the tavern.",
            "Culinary destination", "Ship preserves, Harvest Bowls and honey cakes for 5c more each. Bram takes 2c off house dishes and bowl cooking.",
            "Bram sets out a single long table. Lale hands the first spoon to the scullion who polished it.")
    ];

    // Each row is a season. The signing date fixes the letter until the boat returns.
    private static readonly OverseasLetter[,] Letters =
    {
        {
            new(new("potato"), 3, 32, "We've cut beds into the black rock. Would you spare a few tubers for the first row?"),
            new(new("stoneground-flour"), 3, 26, "Our sailmaker pays her apprentices in bread on launch day. Send the white flour Ada mills."),
            new(new("peanut-butter"), 1, 29, "The first apricots are in. I want a roasted nut filling for my little market cakes.")
        },
        {
            new(new("maize"), 3, 28, "Our beans are up to my knees. Send me three ears for next year's living trellis."),
            new(new("sunflower-oil"), 1, 28, "The lighthouse wick is down to its last drop. One bottle will see the fleet home."),
            new(new("pickled-beans"), 1, 35, "It's too hot to light the oven. Send something sharp and green to eat with cold rice.")
        },
        {
            new(new("squash"), 2, 32, "I want to try your runners under the orchard trees. Send two good squash, seeds and all."),
            new(new("cornmeal"), 3, 30, "The tide runs low this month. We're packing flatbread for the long walk across the sands."),
            new(new("peppers-in-oil"), 1, 44, "Help me keep a bit of summer on our table. I can still taste your sweet green peppers.")
        },
        {
            new(new("sweet-potato"), 3, 30, "The glasshouse stays warm even in a gale. Send roots to start slips by the south wall."),
            new(new("purple-jam"), 1, 33, "Our crew has had six weeks of ship's biscuit. A little purple jam would make me a hero."),
            new(new("harvest-bowl"), 1, 52, "We're opening the hall to anyone who needs a hot meal. Teach us your three-crop porridge.")
        }
    };

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmGlass.Enabled(state) || state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true && state.Slice?.Fair is not null;

    public static bool Unlocked(TinyFarmState state) => Enabled(state)
        && state.Slice!.Ferry is { Opened: > 0 } && TinyFarmGold.Wave(state) == TinyFarmGold.Trials.Count;

    public static TradingPartner Partner(HarbourRoute route) => Partners[(int)route];

    public static HarbourRoute Passenger(TinyFarmState state, int crossing) =>
        (HarbourRoute)(((crossing - state.Slice!.Ferry!.Opened) / TinyFarmFerry.Interval) % Partners.Count);

    public static OverseasLetter Letter(TinyFarmState state, HarbourRoute route, int signed)
    {
        var letter = Letters[(int)TinyFarmCalendar.Date(signed).Season, (int)route];
        return letter with { Price = letter.Price + OrderBonus(state, signed) };
    }

    public static int OrderBonus(TinyFarmState state, int signed)
    {
        int extra = TinyFarmLane.Built(state, LaneProject.Post, signed) ? 3 : 0;
        if (state.Slice?.Harbour is { Charter: HarbourRoute.Merchants } log && log.Chartered <= signed)
        {
            extra += 6;
        }
        return extra;
    }

    public static int Deadline(TinyFarmState state, int signed)
    {
        int opened = state.Slice!.Ferry!.Opened;
        return signed + 2 * TinyFarmFerry.Interval - (signed - opened) % TinyFarmFerry.Interval;
    }

    public static HarbourProgress Progress(TinyFarmState state)
    {
        var log = state.Slice?.Harbour ?? new HarbourProgress();
        if (log.Order is { Sent: 0 } order && TinyFarmFerry.NextVisit(state) > Deadline(state, order.Signed))
        {
            return log with { Order = null };
        }
        return log;
    }

    public static bool CanCharter(HarbourProgress log) =>
        log is { Completed: > 0, Charter: null, Order: null };

    public static int SeedPrice(TinyFarmState state, int price) =>
        state.Slice?.Harbour?.Charter == HarbourRoute.Growers ? price - 2 : price;

    public static int KitchenBonus(TinyFarmState state, ProductId product)
    {
        if (state.Slice?.Harbour?.Charter != HarbourRoute.Cooks)
        {
            return 0;
        }
        bool eligible = TinyFarmCellar.Enabled(state) && TinyFarmCellar.IsJar(product)
            || TinyFarmGlass.Sweets.Any(row => row.Output == product)
            || product == Cake || product == TinyFarmProcessing.Bowl
            || TinyFarmProcessing.Find(product)?.Action == TradeAction.Pack;
        return eligible ? 5 : 0;
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Harbour is not { } log)
        {
            return;
        }
        if (!Unlocked(state))
        {
            throw new InvalidDataException("Overseas commerce needs all three seed trials.");
        }
        int start = TinyFarmExchange.Entry(state, TinyFarmGold.Pepper).Arrived;
        int today = TinyFarmCommerce.Today(state);
        int opened = state.Slice.Ferry!.Opened;
        bool Crossing(int day) => day >= start && day <= today && (day - opened) % TinyFarmFerry.Interval == 0;
        if (log.Contacts is < 0 or > 7 || log.Contacts != 0 && log.Bartered == 0 && log.Completed == 0
            || log.Completed < 0 || log.Completed == 0 && log.Paid != 0
            || log.Completed > 0 && (!Crossing(log.Paid) || log.Completed > (log.Paid - start) / TinyFarmFerry.Interval)
            || log.Bartered != 0 && !Crossing(log.Bartered)
            || log.Charter is null && log.Chartered != 0
            || log.Charter is { } route && (!Enum.IsDefined(route) || log.Chartered > today
                || log.Chartered < start + TinyFarmFerry.Interval || log.Completed == 0 || log.Completed == 1 && log.Chartered < log.Paid)
            || log.Order is { } order && (!Enum.IsDefined(order.Route) || order.Signed < start || order.Signed > today
                || order.Signed < Math.Max(log.Paid, log.Chartered) || order.Sent != 0 && (!Crossing(order.Sent)
                    || order.Sent < order.Signed || order.Sent > Deadline(state, order.Signed))))
        {
            throw new InvalidDataException("Invalid overseas order, charter or passenger history.");
        }
    }
}
