namespace TinyFarm.Core;

public enum BurrowAction { SetTrap, CheckTrap, TakeSample, Ring }
public sealed record BurrowIntent(BurrowAction Action, int Day) : GameIntent;

// Zero dates denote empty racks and an unset trap. Jobs keep the day they
// started, so a skip across several dawns never discards a finished batch.
public sealed record GuildProgress(
    int Caught = 0, int Trapped = 0, int Slain = 0, bool SampleWaiting = false,
    int Dressed = 0, int Identified = 0, int Sales = 0,
    int Alder = 0, int Oak = 0, int Delivered = 0, int Trips = 0, int Guard = 0);

public static class TinyFarmGuild
{
    public const string Prefix = "tinyfarm-provisioners-guild-l8;";
    public static readonly SceneId Yard = new("smoke-yard");
    public static readonly GridPosition Trap = new(12, 7);
    public static readonly GridPosition Bell = new(5, 3);
    public static readonly ProductId Pheasant = new("wild-pheasant");
    public static readonly ProductId Sample = new("burrow-sample");
    public static readonly ProductId Cut = new("pheasant-cut");
    public static readonly ProductId Jelly = new("amber-jelly");
    public static readonly ProductId Smoked = new("smoked-pheasant");
    public static readonly ProductId Glazed = new("amber-pork");
    public static readonly ProductId Roll = new("trail-roll");
    public static readonly ProductId Pie = new("warden-pie");

    public static readonly IReadOnlyList<ItemDefinition> Items =
    [
        new(Pheasant, "Wild pheasant", 0, 6),
        new(Sample, "Unexamined gel", 0, 0, IsKeyItem: true),
        new(Cut, "Pheasant fillet", 0, 7),
        new(Jelly, "Amber jelly", 0, 8),
        new(Smoked, "Alder pheasant", 0, 14, new(5, 9)),
        new(Glazed, "Amber pork", 0, 32, new(8, 13)),
        new(Roll, "Trail roll", 0, 16, new(7, 16)),
        new(Pie, "Warden pie", 0, 35, new(12, 20))
    ];

    public static bool Enabled(TinyFarmState state) => TinyFarmNursery.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    public static GuildProgress Progress(TinyFarmState state) => state.Slice?.Guild ?? new();

    public static int Protection(ProductId product)
    {
        if (product == Pie)
        {
            return 2;
        }
        return product == Roll ? 1 : 0;
    }

    public static bool Near(TinyFarmState state, GridPosition target)
    {
        const int reach = ScenePosition.UnitsPerTile * 3 / 2;
        return state.CurrentScene == TinyFarmSceneIds.DungeonEntrance
            && state.ActorScene(TinyFarmIds.Player).WorldPosition.SquaredDistance(ScenePosition.FromGrid(target)) <= reach * reach;
    }

    public static string? Blocked(TinyFarmState state, BurrowAction action)
    {
        if (state.Enemy(TinyFarmIds.DungeonSlime).Lifecycle == EnemyLifecycle.Alive)
        {
            return "Clear the burrow first. Face the slime and swing your sword.";
        }
        var book = Progress(state);
        int day = TinyFarmCommerce.Today(state);
        return action switch
        {
            BurrowAction.SetTrap when book.Trapped != 0 => "The basket is already set.",
            BurrowAction.CheckTrap when book.Trapped == 0 || book.Trapped >= day => "Let the basket stand until dawn.",
            BurrowAction.TakeSample when !book.SampleWaiting => "There is no fresh sample here.",
            BurrowAction.Ring when book.SampleWaiting => "Collect the gel before ringing again.",
            BurrowAction.Ring when book.Slain >= day => "The bell needs a quiet night. Try again tomorrow.",
            _ => null
        };
    }

    internal static TinyFarmSliceState Defeat(TinyFarmState state, TinyFarmSliceState slice)
    {
        var cleared = slice with { Defeats = slice.Defeats + 1 };
        if (!Enabled(state))
        {
            return cleared;
        }
        var entry = Progress(state) with { Slain = TinyFarmCommerce.Today(state), SampleWaiting = true };
        return cleared with { Guild = entry };
    }

    public static string Rack(int day, int started, int nights)
    {
        if (started == 0)
        {
            return "Empty";
        }
        return started + nights <= day ? "Ready" : $"Due {TinyFarmCalendar.Date(started + nights)}";
    }

    public static void AddOffers(List<TradeOffer> offers, TinyFarmState state, TradePage page)
    {
        if (!Enabled(state))
        {
            return;
        }
        var book = Progress(state);
        int day = TinyFarmCommerce.Today(state);
        if (page == TradePage.Guild)
        {
            offers.Add(new(new(TradeAction.GuildSale, day, Pheasant), "Sell pheasant",
                "Set the woven trap in cleared Old Burrow. Return after dawn for wild game.", 10, "Sell", [new(Pheasant, 1)]));
            offers.Add(new(new(TradeAction.DressGame, day, Cut), "Dress game",
                "I keep the bones for stock. You get a clean fillet for the alder house out east.", 0,
                "Dress one", [new(Pheasant, 1)], Cut));
            offers.Add(new(new(TradeAction.Identify, day, Jelly), "Identify gel",
                "Slime gel from the crystal bell? Let me check the colour and strain a jar of amber jelly.", 0,
                "Identify", [new(Sample, 1)], Jelly));
            offers.Add(new(new(TradeAction.GuildSale, day, Jelly), "Sell jelly",
                "Only sealed, identified jars. I use the amber kind to glaze pork for the oak house.", 12,
                "Sell", [new(Jelly, 1)]));
            string? closed = book.Delivered == day ? "The scouts have left. Next party tomorrow." : null;
            offers.Add(new(new(TradeAction.Outfit, day, Roll), "Bridge patrol",
                "One trail roll feeds the river watch. Supply one expedition per day for friendship.", 21,
                "Supply patrol", [new(Roll, 1)], Unavailable: closed));
            offers.Add(new(new(TradeAction.Outfit, day, Pie), "Deep survey",
                "A warden pie for the surveyors beyond the burrow. Shares today's patrol slot.", 43,
                "Supply survey", [new(Pie, 1)], Unavailable: closed));
            return;
        }

        AddRack(book.Alder, 1, "Alder", Smoked, [new(Cut, 1)],
            "One night over alder. Collect smoked pheasant for a trail roll.");
        AddRack(book.Oak, 2, "Oak", Glazed, [new(new ProductId("pork"), 1), new(Jelly, 1)],
            "Two nights over oak. Buy pork with coins or feed and have Hilda identify the gel.");
        offers.Add(new(new(TradeAction.PackRation, day, Roll), "Trail roll",
            "A crusty roll from the guild pantry. Restores 7 HP and 16 SP. Blocks one slime hit.", -2,
            "Pack one", [new(Smoked, 1)], Roll));
        offers.Add(new(new(TradeAction.PackRation, day, Pie), "Warden pie",
            "Seal the glaze beneath a golden crust. Restores 12 HP and 20 SP. Blocks two slime hits.", -3,
            "Pack one", [new(Glazed, 1)], Pie));

        void AddRack(int started, int nights, string name, ProductId output, CookingRecipeInput[] inputs, string text)
        {
            if (started == 0)
            {
                offers.Add(new(new(TradeAction.Smoke, day, output), name + " house", text, 0, "Light fire", inputs));
                return;
            }
            string? blocked = started + nights > day ? Rack(day, started, nights) : null;
            offers.Add(new(new(TradeAction.Unrack, day, output), name + " batch",
                "The rack keeps a finished batch safe until you have space. Collect it here at any hour.", 0,
                "Collect", [], output, Unavailable: blocked));
        }
    }

    internal static void Record(TinyFarmState state, TradeIntent trade)
    {
        var book = Progress(state);
        var updated = trade.Action switch
        {
            TradeAction.GuildSale => book with { Sales = checked(book.Sales + 1) },
            TradeAction.DressGame => book with { Dressed = checked(book.Dressed + 1) },
            TradeAction.Identify => book with { Identified = checked(book.Identified + 1) },
            TradeAction.Outfit => book with { Delivered = trade.Day, Trips = book.Trips + 1 },
            TradeAction.Smoke when trade.Product == Smoked => book with { Alder = trade.Day },
            TradeAction.Smoke => book with { Oak = trade.Day },
            TradeAction.Unrack when trade.Product == Smoked => book with { Alder = 0 },
            TradeAction.Unrack => book with { Oak = 0 },
            _ => throw new InvalidOperationException("Unexpected guild order.")
        };
        state.Slice = state.Slice! with { Guild = updated };
    }

    public static void Validate(TinyFarmState state)
    {
        var book = state.Slice?.Guild;
        if (!Enabled(state))
        {
            if (book is not null || state.CurrentScene == Yard)
            {
                throw new InvalidDataException("Unexpected guild progress.");
            }
            return;
        }
        book ??= new GuildProgress();
        int day = TinyFarmCommerce.Today(state);
        int defeats = state.Slice!.Defeats;
        long heldGame = state.InventoryStacks.Where(row => row.Product == Pheasant).Sum(row => (long)row.Count);
        long samples = state.InventoryStacks.Where(row => row.Product == Sample).Sum(row => (long)row.Count);
        long jelly = state.InventoryStacks.Where(row => row.Product == Jelly).Sum(row => (long)row.Count);
        long availableSales = book.Caught - heldGame - book.Dressed + book.Identified - jelly;
        if (new[] { book.Trapped, book.Slain, book.Delivered, book.Alder, book.Oak }.Any(date => date < 0 || date > day)
            || book.Slain != 0 && defeats == 0
            || book.SampleWaiting && (book.Slain == 0 || state.Enemy(TinyFarmIds.DungeonSlime).Lifecycle != EnemyLifecycle.Defeated)
            || book.Caught < 0 || book.Caught >= day || book.Sales < 0 || book.Identified < 0
            || book.Dressed < 0 || book.Dressed + heldGame > book.Caught
            || book.Identified + samples + (book.SampleWaiting ? 1 : 0) > defeats
            || jelly > book.Identified || book.Sales > availableSales
            || book.Alder > 0 && book.Dressed == 0 || book.Oak > 0 && book.Identified == 0
            || book.Trips < 0 || book.Trips > book.Delivered || (book.Delivered == 0) != (book.Trips == 0)
            || book.Guard is < 0 or > 2)
        {
            throw new InvalidDataException("Invalid guild dates, samples, smoke racks or expedition record.");
        }
    }
}
