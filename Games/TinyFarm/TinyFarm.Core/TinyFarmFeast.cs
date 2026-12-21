namespace TinyFarm.Core;

public sealed record FeastMenu(CropId Heritage, ProductId Discovery, HouseRecipe Local, ProductId Dessert,
    ActorId Friend, HarbourRoute? Speaker);
public sealed record FeastRecord(FeastMenu Menu, int Invited, int Ports, int Parcels, int Picks,
    int Points, ProductId? Gift, GiftTaste Taste, MemoryChoice Memory, int Hosted = 0);
public sealed record FeastIntent(FeastMenu Menu, int Day, bool Host) : GameIntent;

public static class TinyFarmFeast
{
    public const string Prefix = "tinyfarm-place-at-the-table-e8;";
    public const int Opens = 16 * 60;
    public const int Closes = 21 * 60;

    public static bool Enabled(TinyFarmState state) => TinyFarmCellar.Enabled(state)
        || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool Ready(TinyFarmState state) => Enabled(state) && state.Slice!.Glass is { FirstSweet: > 0 };

    public static int Contacts(TinyFarmState state)
    {
        var log = state.Slice?.Harbour ?? new HarbourProgress();
        int mask = log.Contacts;
        // Older ledgers retain the last barter date but no past order destinations.
        if (log.Bartered > 0)
        {
            mask |= 1 << (int)TinyFarmHarbour.Passenger(state, log.Bartered);
        }
        return mask;
    }

    public static int Invitations(TinyFarmState state)
    {
        int mask = Contacts(state);
        if (state.Slice?.Harbour?.Charter is { } charter)
        {
            mask |= 1 << (int)charter;
        }
        return mask;
    }

    public static IEnumerable<HarbourRoute> Visitors(int ports) =>
        Enum.GetValues<HarbourRoute>().Where(route => (ports & (1 << (int)route)) != 0);

    public static CropDefinition[] Heritage(TinyFarmState state, TinyFarmDefinitions definitions) =>
        TinyFarmExchange.LocalCrops(definitions).Where(crop => TinyFarmExchange.Entry(state, crop.Id).First > 0).ToArray();

    public static CookingRecipeDefinition[] Discoveries(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        var book = state.Actor(TinyFarmIds.Player).Rpg!.Crafting!;
        return TinyFarmKitchen.Pages(state, definitions)
            .Where(recipe => recipe.OutputProduct != TinyFarmKitchen.Sauce && book.Knows(recipe.Id))
            .ToArray();
    }

    public static Friendship[] Friends(TinyFarmState state) =>
        (state.Slice?.Friends ?? []).Where(bond => bond.Points > 0 && TinyFarmFriendships.IsResident(state, bond.Villager))
            .OrderByDescending(bond => bond.Points).ToArray();

    public static int Cost(TinyFarmState state, FeastMenu menu, int day)
    {
        var local = TinyFarmTable.Specials.Single(row => row.Recipe == menu.Local);
        int price = 6 + local.Price;
        if (TinyFarmLane.Built(state, LaneProject.Market, day))
        {
            price -= 2;
        }
        if (TinyFarmLane.Built(state, LaneProject.Wheel, day))
        {
            price -= 2;
        }
        if (state.Slice?.Harbour is { Charter: HarbourRoute.Cooks } log && log.Chartered <= day)
        {
            price -= 4;
        }
        return price;
    }

    public static ProductId[] Favourites(TinyFarmDefinitions definitions, FeastMenu menu)
    {
        var local = TinyFarmTable.Specials.Single(row => row.Recipe == menu.Local);
        ProductId[] plates = [definitions.Crop(menu.Heritage).HarvestItemId, menu.Discovery, local.Item, menu.Dessert];
        return plates.Where(item => TinyFarmFriendships.Taste(menu.Friend, item) == GiftTaste.Loves).ToArray();
    }

    private static bool Crossing(TinyFarmState state, int day) =>
        (day - state.Slice!.Ferry!.Opened) % TinyFarmFerry.Interval == 0
        && TinyFarmCalendar.Date(day).Day != TinyFarmFair.ShowDay;

    public static int Next(TinyFarmState state)
    {
        var record = state.Slice?.Feast;
        if (record is { Hosted: > 0 })
        {
            return record.Hosted;
        }
        int today = TinyFarmCommerce.Today(state);
        int first = (record?.Invited ?? today) + 1;
        int day = Math.Max(first, today);
        if (day == today && state.Minute % 1440 >= Closes)
        {
            day++;
        }
        while (!Crossing(state, day))
        {
            day++;
        }
        return day;
    }

    public static bool DueToday(TinyFarmState state)
    {
        int today = TinyFarmCommerce.Today(state);
        return state.Slice?.Feast is { Hosted: 0 } record && today > record.Invited && Crossing(state, today);
    }

    public static bool SetUp(TinyFarmState state) => state.Minute % 1440 is >= Opens and < Closes
        && (DueToday(state) || state.Slice?.Feast?.Hosted == TinyFarmCommerce.Today(state));

    public static bool CanHost(TinyFarmState state) => SetUp(state) && TinyFarmFestival.InSquare(state)
        && state.Slice!.Feast!.Hosted == 0;

    internal static bool ValidMenu(TinyFarmState state, TinyFarmDefinitions definitions, FeastMenu menu,
        int day, int ports)
    {
        return Ready(state) && state.Slice!.Glass!.FirstSweet <= day
            && Heritage(state, definitions).Any(row => row.Id == menu.Heritage
                && TinyFarmExchange.Entry(state, row.Id).First <= day)
            && Discoveries(state, definitions).Any(recipe => recipe.OutputProduct == menu.Discovery)
            && TinyFarmTable.OnMenu(state).Any(row => row.Recipe == menu.Local && TinyFarmTable.Line(state, row.Crop).Batch < day)
            && TinyFarmGlass.Sweets.Any(sweet => sweet.Output == menu.Dessert)
            && Friends(state).Any(bond => bond.Villager == menu.Friend)
            && (menu.Speaker is null || Visitors(ports).Contains(menu.Speaker.Value));
    }

    public static void Validate(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        if (state.Slice?.Feast is not { } record)
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        if (record.Menu is null || record.Invited < 1 || record.Invited > day
            || !ValidMenu(state, definitions, record.Menu, record.Invited, record.Ports)
            || (record.Ports & ~Invitations(state)) != 0
            || record.Parcels < 2 || record.Parcels > state.Slice.Harbour!.Completed
            || record.Picks < 1 || record.Picks > TinyFarmExchange.Entry(state, record.Menu.Heritage).Picks
            || record.Points < 1 || record.Points > TinyFarmFriendships.Get(state, record.Menu.Friend).Points
            || !Enum.IsDefined(record.Taste)
            || record.Gift is { } item && !TinyFarmFriendships.Get(state, record.Menu.Friend).Discoveries.Contains(item)
            || record.Memory != MemoryChoice.None && record.Memory != TinyFarmFriendships.Get(state, record.Menu.Friend).Choice
            || record.Hosted != 0 && (record.Hosted <= record.Invited || record.Hosted > day || !Crossing(state, record.Hosted)))
        {
            throw new InvalidDataException("Invalid Willowmere feast invitation, guest or serving date.");
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveFeast(TinyFarmState state, ActorState actor, IntentEnvelope envelope, FeastIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        if (!actor.IsPlayer || definitions is null || !TinyFarmFeast.Ready(state) || day != intent.Day || intent.Menu is null)
        {
            return Rejected(envelope, IntentReason.FeastUnavailable);
        }
        var menu = intent.Menu;
        var slice = state.Slice!;
        var friend = TinyFarmFriendships.Get(state, menu.Friend);
        if (intent.Host)
        {
            if (!TinyFarmFeast.CanHost(state) || slice.Feast!.Menu != menu)
            {
                return Rejected(envelope, IntentReason.FeastUnavailable);
            }
            state.Slice = slice with { Feast = slice.Feast with { Hosted = day } };
            int matches = TinyFarmFeast.Favourites(definitions, menu).Length;
            int gain = TinyFarmFriendships.Store(state, friend, 2 + Math.Min(2, matches));
            return Accepted(envelope, new GameEvent(GameEventKind.FeastChanged, actor.Id, Amount: gain, Day: day));
        }

        int ports = TinyFarmFeast.Invitations(state);
        if (slice.Feast is not null || !TinyFarmFeast.ValidMenu(state, definitions, menu, day, ports))
        {
            return Rejected(envelope, IntentReason.FeastUnavailable);
        }
        int cost = TinyFarmFeast.Cost(state, menu, day);
        if (actor.Money < cost)
        {
            return Rejected(envelope, IntentReason.InsufficientFunds);
        }
        int stock = state.ProductCount(actor.Id, menu.Dessert);
        if (stock < 1)
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        var page = TinyFarmExchange.Entry(state, menu.Heritage);
        var taste = friend.LastOffer is { } gift
            ? TinyFarmFriendships.Taste(state, definitions, menu.Friend, gift)
            : GiftTaste.Accepts;
        var booking = new FeastRecord(menu, day, ports, slice.Harbour!.Completed, page.Picks, friend.Points,
            friend.LastOffer, taste, friend.Choice);
        SetProductCount(state, actor.Id, menu.Dessert, stock - 1);
        ReplaceActor(state, actor with { Money = actor.Money - cost });
        state.Slice = slice with { Feast = booking };
        return Accepted(envelope, new GameEvent(GameEventKind.FeastChanged, actor.Id, Product: menu.Dessert,
            Amount: -cost, Day: day));
    }
}
