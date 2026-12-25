namespace TinyFarm.Core;

// The first six values also index the painted shop sheet, left to right.
public enum TradePage { Shelves, Scales, Mill, Forge, Tavern, Board, Crock, Butcher, Guild, Smoke }
public enum TradeAction { Wheat, Bundle, Seed, Sell, Grind, Collect, Forge, Soup, Special, Bake, Accept, Deliver, Pepper, LocalSeed, HouseMeal, Pack, Unseal, HarvestBowl, Nursery, Parcel, HoneyCake, MillBrew, TavernBrew, Provision, Barter, Breakfast,
    GuildSale, DressGame, Identify, Outfit, Smoke, Unrack, PackRation }

public sealed record TradeIntent(TradeAction Action, int Day, ProductId? Product = null) : GameIntent;

public sealed record CommerceProgress(
    int StockDay = 0, int Sacks = 0, bool Bundle = false, bool Special = false,
    int MillReady = 0, bool Forged = false, int AcceptedDay = 0, int PaidDay = 0,
    int PaidOrderDay = 0, int Completed = 0);

public sealed record VillageCommission(ActorId Client, ProductId Product, int Count, int Reward, string Request, string Thanks);

public sealed record TradeCounter(SceneId Scene, ActorId Keeper, string Name, int Opens, int Closes, string Directions)
{
    public string Hours => $"{TinyFarmCommerce.Clock(Opens)} - {TinyFarmCommerce.Clock(Closes)}";
}

/// <summary>Coins are signed from the player's point of view. The resolver rebuilds the offer before paying.</summary>
public sealed record TradeOffer(
    TradeIntent Intent, string Label, string Details, int Coins, string Verb,
    IReadOnlyList<CookingRecipeInput> Inputs, ProductId? Output = null, int Quantity = 1,
    string? Unavailable = null);

public static class TinyFarmCommerce
{
    public const string Prefix = "tinyfarm-commerce-v4;";
    public const int MillingMinutes = 60;
    public const int DailySacks = 2;
    public const int CommissionDays = 3;
    public static readonly ProductId Wheat = new("wheat-sack");
    public static readonly ProductId Flour = new("stoneground-flour");
    public static readonly ProductId Pie = new("mill-pie");
    private static readonly ActorId Ada = new("ada");
    private static readonly ActorId Bram = new("bram");
    private static readonly ActorId Nell = new("nell");
    private static readonly TradeCounter Store = new(TinyFarmSceneIds.GeneralStore, TinyFarmIds.Sela,
        "General Store", 480, 1080, "Visit Sela's Store in the northeast.");
    private static readonly TradeCounter Kitchen = new(TinyFarmSceneIds.Tavern, Bram,
        "Copper Kettle", 420, 1260, "Visit the Copper Kettle in the northwest.");
    private static readonly TradeCounter Workshop = new(TinyFarmSceneIds.Mill, Ada,
        "Willow Mill", 540, 1080, "Visit Willow Mill in the southeast.");
    private static readonly string[] Specials = ["pickled-radish", "spinach-stew", "roast-eggplant", "cabbage-rolls"];

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmFestival.Enabled(state)
        || state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true && state.Slice?.Fair is not null;

    public static int Today(TinyFarmState state) => TinyFarmCalendar.FarmDay(state.Minute);

    public static CommerceProgress Progress(TinyFarmState state)
    {
        int day = Today(state);
        var book = state.Slice?.Commerce ?? new CommerceProgress();
        if (book.StockDay != day)
        {
            book = book with { StockDay = day, Sacks = 0, Bundle = false, Special = false };
        }
        if (book.AcceptedDay > 0 && day - book.AcceptedDay >= CommissionDays)
        {
            book = book with { AcceptedDay = 0 };
        }
        return book;
    }

    public static string Clock(int minute) => $"{minute % 1440 / 60:00}:{minute % 60:00}";

    public static TradePage LocalPage(SceneId? scene)
    {
        if (scene == TinyFarmGuild.Yard)
        {
            return TradePage.Smoke;
        }
        if (scene == TinyFarmProvisioner.Shop)
        {
            return TradePage.Butcher;
        }
        if (scene == TinyFarmSceneIds.GeneralStore)
        {
            return TradePage.Shelves;
        }
        if (scene == TinyFarmSceneIds.Mill)
        {
            return TradePage.Mill;
        }
        if (scene == TinyFarmSceneIds.Tavern)
        {
            return TradePage.Tavern;
        }
        return TradePage.Board;
    }

    public static TradePage Page(TradeAction action) => action switch
    {
        TradeAction.GuildSale or TradeAction.DressGame or TradeAction.Identify or TradeAction.Outfit => TradePage.Guild,
        TradeAction.Smoke or TradeAction.Unrack or TradeAction.PackRation => TradePage.Smoke,
        TradeAction.Provision or TradeAction.Barter => TradePage.Butcher,
        TradeAction.Wheat or TradeAction.Bundle or TradeAction.Seed or TradeAction.Pepper or TradeAction.LocalSeed or TradeAction.Nursery => TradePage.Shelves,
        TradeAction.Sell or TradeAction.Parcel => TradePage.Scales,
        TradeAction.Grind or TradeAction.Collect or TradeAction.MillBrew => TradePage.Mill,
        TradeAction.Forge => TradePage.Forge,
        TradeAction.Breakfast or TradeAction.Soup or TradeAction.Special or TradeAction.Bake or TradeAction.HouseMeal or TradeAction.HarvestBowl or TradeAction.HoneyCake or TradeAction.TavernBrew => TradePage.Tavern,
        TradeAction.Pack or TradeAction.Unseal => TradePage.Crock,
        TradeAction.Accept or TradeAction.Deliver => TradePage.Board,
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    };

    public static TradeCounter? Counter(TradePage page) => page switch
    {
        TradePage.Shelves or TradePage.Scales => Store,
        TradePage.Mill or TradePage.Forge => Workshop,
        TradePage.Tavern => Kitchen,
        TradePage.Butcher or TradePage.Guild => TinyFarmProvisioner.Counter,
        _ => null
    };

    public static string? Closed(TinyFarmState state, TradeAction action)
    {
        if (Page(action) == TradePage.Smoke)
        {
            return state.CurrentScene == TinyFarmGuild.Yard ? null : "Take the east door inside the Salt & Cleaver.";
        }
        if (Page(action) == TradePage.Crock)
        {
            return state.CurrentScene == TinyFarmSceneIds.Residence ? null : "Use the crock inside your farmhouse.";
        }
        var counter = Counter(Page(action));
        if (counter is null)
        {
            return state.CurrentScene == TinyFarmSceneIds.Town ? null : "Visit the board in Willowmere square.";
        }
        if (state.CurrentScene != counter.Scene)
        {
            return counter.Directions;
        }
        if (action == TradeAction.Collect)
        {
            return null;
        }
        int time = state.Minute % 1440;
        if (time < counter.Opens || time >= counter.Closes)
        {
            return $"Closed. Hours {counter.Hours}.";
        }
        if (state.ActorScene(counter.Keeper).Scene != counter.Scene)
        {
            if (TinyFarmFestival.Enabled(state) && TinyFarmFair.Open(state))
            {
                return "Closed for the fair. Join us in the square!";
            }
            return $"{state.Actor(counter.Keeper).Name} is out. Check C for their rounds.";
        }
        return null;
    }

    public static int WaitMinutes(TinyFarmState state, TradeAction action)
    {
        var counter = Counter(Page(action));
        if (counter is null || state.CurrentScene != counter.Scene)
        {
            return 0;
        }
        if (action == TradeAction.Collect)
        {
            return Math.Max(0, Progress(state).MillReady - state.Minute);
        }
        if (TinyFarmFestival.Enabled(state) && TinyFarmFair.Open(state))
        {
            return 0;
        }
        int time = state.Minute % 1440;
        if (time < counter.Opens)
        {
            return Math.Min(180, counter.Opens - time);
        }
        // Breaks can vary with rain or a village event. Only promise a place to wait.
        if (time + 30 < counter.Closes && state.ActorScene(counter.Keeper).Scene != counter.Scene)
        {
            return 30;
        }
        return 0;
    }

    public static VillageCommission Commission(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        var book = Progress(state);
        int day = book.PaidDay == Today(state) ? book.PaidOrderDay : book.AcceptedDay;
        if (day == 0)
        {
            day = Today(state);
        }
        // Resolve the posting on its original date, even if another crop has since caught on.
        var order = TinyFarmGlass.Order(state, day)
            ?? LocalOrder(state, definitions, day)
            ?? TinyFarmProcessing.Order(state, day)
            ?? Posting(day, definitions);
        return TinyFarmLane.Built(state, LaneProject.Post, day) ? order with { Reward = order.Reward + 3 } : order;
    }

    private static VillageCommission? LocalOrder(TinyFarmState state, TinyFarmDefinitions definitions, int day)
    {
        foreach (var special in TinyFarmTable.Specials)
        {
            var line = TinyFarmTable.Line(state, special.Crop);
            if (line.Recipe != special.Recipe || !TinyFarmTable.Established(line, day))
            {
                continue;
            }
            int interval = day - line.Shared - 1;
            // When two beds open on the same rotation, move the newer order one day.
            var otherCrop = special.Crop == TinyFarmExchange.Potato ? TinyFarmExchange.Tomato : TinyFarmExchange.Potato;
            var other = TinyFarmTable.Line(state, otherCrop);
            bool later = other.Shared < line.Shared || other.Shared == line.Shared && special.Crop == TinyFarmExchange.Tomato;
            if (later && other.Shared > 0 && (line.Shared - other.Shared) % 4 == 0)
            {
                interval--;
            }
            if (interval % 4 != 0)
            {
                continue;
            }
            var produce = definitions.Item(definitions.Crop(special.Crop).HarvestItemId);
            return new VillageCommission(Bram, produce.Id, 2, 2 * produce.SellPrice + 8,
                $"Two more for {special.Name}, please. Yesterday I had to split the last helping three ways.",
                $"I wrote {special.Name} on the slate so often the letters are worn into it.");
        }
        return null;
    }

    private static VillageCommission Posting(int day, TinyFarmDefinitions definitions)
    {
        switch ((day - 1) % 7)
        {
            case 0:
                return new(Bram, Flour, 1, 8, "My starter's hungry. Bring a bag of stoneground flour for the morning loaves.",
                    "Put your ear to the crock. Hear that? Breakfast is alive.");
            case 1:
                return new(Nell, TinyFarmIds.Turnip, 2, 15, "Two little turnips for the bell ringers' stew. A pair of roots for a pair of hands.",
                    "I rang twice for supper. Both of them came running.");
            case 2:
                return new(TinyFarmIds.Elias, Pie, 1, 17, "Something warm for the river watch. A mill pie will fit in my map case.",
                    "A little butter soaked through. Now I can see the river on both sides of the map.");
            case 4:
                return new(Ada, Flour, 2, 13, "Two bags for the apprentices. I'll show them how to test a fresh grind.",
                    "See how it holds a thumbprint? That's how the children know I've changed the stones.");
            case 6:
                return new(TinyFarmIds.Sela, Pie, 1, 18, "A pie for the last customer of the week. They always arrive just as I close.",
                    "They made it just in time. We split it on the step.");
            default:
                var crop = definitions.Item(TinyFarmMarket.Featured(day));
                return new(TinyFarmIds.Mara, crop.Id, 1, TinyFarmMarket.Price(crop, day) + 5,
                    "I'd like a good example of this week's market crop for the garden club.",
                    "I asked them to draw it. Half the class drew the roots and the other half drew lunch.");
        }
    }

    public static IReadOnlyList<TradeOffer> Offers(TinyFarmState state, TinyFarmDefinitions definitions, TradePage page)
    {
        int day = Today(state);
        var book = Progress(state);
        var offers = new List<TradeOffer>();
        var crops = TinyFarmExchange.LocalCrops(definitions);
        var adopted = definitions.Crops
            .Where(crop => TinyFarmTable.Supports(crop.Id) && TinyFarmTable.Established(TinyFarmTable.Line(state, crop.Id), day)
                || TinyFarmGold.IsCrop(crop.Id) && TinyFarmExchange.Entry(state, crop.Id).First > 0)
            .OrderBy(crop => crop.Seasons!.ArtRow);
        switch (page)
        {
            case TradePage.Shelves:
                var wheat = definitions.Item(Wheat);
                offers.Add(new(new(TradeAction.Wheat, day), wheat.Name,
                    $"{DailySacks - book.Sacks} left today. Ada mills one sack into two bags of flour for {MillFee(state)}c.",
                    -wheat.BuyPrice, "Buy sack", [], Wheat, Unavailable: book.Sacks >= DailySacks ? "Sold out until dawn." : null));
                var packet = definitions.Item(crops[(day - 1) % crops.Length].SeedItemId);
                offers.Add(new(new(TradeAction.Bundle, day, packet.Id), Label(packet.Name) + " x2",
                    $"Daily pair. Save 1c against two catalogue packets ({packet.BuyPrice * 2}c). Separate stock.",
                    1 - packet.BuyPrice * 2, "Buy pair", [], packet.Id, 2, book.Bundle ? "Today's pair has sold." : null));
                foreach (var crop in crops)
                {
                    var seed = definitions.Item(crop.SeedItemId);
                    int stock = state.ShopStock.Single(row => row.Product == seed.Id).Count;
                    offers.Add(new(new(TradeAction.Seed, day, seed.Id), Label(seed.Name),
                        $"{stock} left. Same stock and price as the farm catalogue. Restocks at dawn.",
                        -seed.BuyPrice, "Buy packet", [], seed.Id, Unavailable: stock <= 0 ? "Sold out until dawn." : null));
                }
                if (TinyFarmKitchen.PepperAvailable(state))
                {
                    var pepper = definitions.Item(TinyFarmKitchen.Pepper);
                    offers.Add(new(new(TradeAction.Pepper, day), pepper.Name,
                        "Sweet green peppers from Zora's coast run. Toss them into a hot pan just before serving.",
                        -pepper.BuyPrice, "Buy pepper", [], pepper.Id));
                }
                foreach (var crop in adopted)
                {
                    var seed = definitions.Item(crop.SeedItemId);
                    int price = crop.Id == TinyFarmExchange.Potato ? 7 : 12;
                    string detail = "Grown in Willowmere from the planting stock you shared. One planting per packet.";
                    if (TinyFarmGold.IsCrop(crop.Id))
                    {
                        price = seed.BuyPrice;
                        detail = "Amaru's trial crop. Sela can order more now that it grows here. One planting per packet.";
                    }
                    if (state.Slice?.Harbour?.Charter == HarbourRoute.Growers)
                    {
                        price = TinyFarmHarbour.SeedPrice(state, price);
                        detail = "Nursery rate. Includes the 2c harbour discount. One planting per packet.";
                    }
                    offers.Add(new(new(TradeAction.LocalSeed, day, seed.Id), seed.Name,
                        detail,
                        -price, "Buy local seed", [], seed.Id));
                }
                break;
            case TradePage.Scales:
                string scaleNote = state.Slice?.Harbour?.Charter == HarbourRoute.Merchants
                    ? "Includes the 2c harbour premium for selling here."
                    : "Premium crops earn more in the chest.";
                foreach (var crop in crops.Concat(adopted))
                {
                    var produce = definitions.Item(crop.HarvestItemId);
                    int price = TinyFarmLane.Built(state, LaneProject.Market)
                        ? produce.SellPrice : Math.Max(1, produce.SellPrice * 4 / 5);
                    if (state.Slice?.Harbour?.Charter == HarbourRoute.Merchants)
                    {
                        price += 2;
                    }
                    int ship = TinyFarmMarket.NextPrice(state, produce);
                    offers.Add(new(new(TradeAction.Sell, day, produce.Id), Label(produce.Name),
                        $"Cash now, or ship for {ship}c at the next 09:00 pickup. " + scaleNote,
                        price, "Sell one", [new(produce.Id, 1)]));
                }
                break;
            case TradePage.Guild:
            case TradePage.Smoke:
                TinyFarmGuild.AddOffers(offers, state, page);
                break;
            case TradePage.Butcher:
                TinyFarmProvisioner.AddOffers(offers, state);
                break;
            case TradePage.Crock:
                TinyFarmProcessing.AddOffers(offers, state, TradeAction.Pack);
                break;
            case TradePage.Mill:
                if (book.MillReady == 0)
                {
                    offers.Add(new(new(TradeAction.Grind, day), "Grind wheat",
                        $"One sack makes two bags of flour in {GrindTime(state)} min. Take them to Bram or check the board.",
                        -MillFee(state), "Start mill", [new(Wheat, 1)]));
                    TinyFarmProcessing.AddOffers(offers, state, TradeAction.Grind);
                    if (TinyFarmProvisioner.Enabled(state))
                    {
                        foreach (var feed in TinyFarmProvisioner.Feeds.Where(row => row.Wave <= TinyFarmGold.Wave(state)))
                        {
                            var grind = new TradeIntent(TradeAction.Grind, day, feed.Output);
                            offers.Add(new TradeOffer(grind, feed.Name, feed.Story +
                                $" Hilda covers the fee. {GrindTime(state)} min.", 0, "Mill for Hilda", feed.Ingredients));
                        }
                    }
                }
                else
                {
                    bool ready = state.Minute >= book.MillReady;
                    string timing = ready ? "Ready for pickup." : $"Ready at {Clock(book.MillReady)}.";
                    var batch = TinyFarmProcessing.Find(state.Slice?.Gold?.MillProduct);
                    string label = batch is null ? "Flour x2" : $"{batch.Name} x{batch.Count}";
                    offers.Add(new(new(TradeAction.Collect, day, batch?.Output), label,
                        timing + " Your order stays safe here overnight. Collect even when Ada is away.",
                        0, "Collect", [], batch?.Output ?? Flour, batch?.Count ?? 2, ready ? null : timing));
                }
                break;
            case TradePage.Forge:
                offers.Add(new(new(TradeAction.Forge, day), "Tempered fittings",
                    "Ada fits your hoe and watering can. Both charged tools cost 1 less SP permanently. Charging unlocks at Farming 1.",
                    -24, "Forge fittings", [], Unavailable: book.Forged ? "Already fitted to both tools." : null));
                break;
            case TradePage.Tavern:
                var soup = definitions.Item(TinyFarmIds.TurnipSoup);
                var special = definitions.Item(new ProductId(Specials[(day - 1) % Specials.Length]));
                offers.Add(new(new(TradeAction.Bake, day), "Mill pie", "Bring flour and a turnip. " + Meal(definitions.Item(Pie)),
                    -2, "Bake one", [new(Flour, 1), new(TinyFarmIds.Turnip, 1)], Pie));
                offers.Add(new(new(TradeAction.Soup, day), soup.Name, Meal(soup), -soup.SellPrice - 2, "Buy soup", [], soup.Id));
                offers.Add(new(new(TradeAction.Special, day, special.Id), special.Name, "Daily special. " + Meal(special),
                    -special.SellPrice - 2, "Buy dish", [], special.Id, Unavailable: book.Special ? "Sold out until dawn." : null));
                foreach (var house in TinyFarmTable.OnMenu(state))
                {
                    var dish = definitions.Item(house.Item);
                    int discount = state.Slice?.Harbour?.Charter == HarbourRoute.Cooks ? 2 : 0;
                    offers.Add(new(new(TradeAction.HouseMeal, day, house.Item), house.Name,
                        $"Our own {house.Crop.Value} recipe. " + Meal(dish), discount - dish.BuyPrice,
                        "Order one", [], house.Item));
                }
                TinyFarmProcessing.AddOffers(offers, state, TradeAction.HarvestBowl);
                if (TinyFarmBreakfast.Special(state) is { } breakfast)
                {
                    var serving = definitions.Item(breakfast.Product);
                    offers.Add(new(new(TradeAction.Breakfast, day, breakfast.Product), breakfast.Name,
                        "Bram's breakfast board. From your recipe book. " + Meal(serving),
                        -serving.SellPrice - 3, "Order breakfast", [], serving.Id));
                }
                break;
            case TradePage.Board:
                var order = Commission(state, definitions);
                string name = Label(definitions.Item(order.Product).Name);
                string title = $"{name} x{order.Count}";
                if (book.PaidDay == day)
                {
                    offers.Add(new(new(TradeAction.Accept, day), title, order.Thanks,
                        0, "Paid in full", [], Unavailable: "New posting tomorrow."));
                    break;
                }
                bool accepted = book.AcceptedDay > 0;
                var action = accepted ? TradeAction.Deliver : TradeAction.Accept;
                string verb = accepted ? "Hand over" : "Accept job";
                IReadOnlyList<CookingRecipeInput> inputs = accepted ? [new(order.Product, order.Count)] : [];
                offers.Add(new(new(action, day, order.Product), title, order.Request,
                    accepted ? order.Reward : 0, verb, inputs));
                break;
        }
        if (TinyFarmHarbour.Unlocked(state))
        {
            switch (page)
            {
                case TradePage.Shelves:
                    offers.Add(new(new(TradeAction.Nursery, day), "Nursery maize x3",
                        "Sela needs shell grit for her seed trays. Take three maize packets in exchange.",
                        0, "Trade grit", [new(TinyFarmHarbour.Shell, 1)], new ProductId("maize-seed"), 3));
                    break;
                case TradePage.Scales:
                    offers.Add(new(new(TradeAction.Parcel, day), "Indigo parcel",
                        "Sela folds Oren's sea cloth into a sling for one perfect squash. A gift for the voyage home.",
                        30, "Wrap and sell", [new(TinyFarmHarbour.Indigo, 1), new(new("squash"), 1)]));
                    break;
                case TradePage.Tavern:
                    int value = TinyFarmMarket.NextPrice(state, definitions.Item(TinyFarmHarbour.Cake));
                    offers.Add(new(new(TradeAction.HoneyCake, day), "Honey cake",
                        $"Lale's orange blossom cake. Restores 10 HP and 16 SP. Ships for {value}c.",
                        -2, "Bake cake", [new(TinyFarmHarbour.Honey, 1), new(Flour, 1)], TinyFarmHarbour.Cake));
                    break;
            }
        }
        TinyFarmBrewing.AddOrders(offers, state, page);
        return offers;
    }

    public static int MillFee(TinyFarmState state) => TinyFarmLane.Built(state, LaneProject.Wheel) ? 1 : 2;

    public static int GrindTime(TinyFarmState state) =>
        TinyFarmLane.Built(state, LaneProject.Wheel) ? MillingMinutes / 2 : MillingMinutes;

    private static string Label(string itemName) => char.ToUpperInvariant(itemName[0]) + itemName[1..];

    private static string Meal(ItemDefinition item)
    {
        return $"Take home. Restores {item.Food!.HealthRestore} HP and {item.Food.SpiritRestore} SP. Ships for {item.SellPrice}c.";
    }

    public static void Validate(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        if (state.Slice?.Commerce is not CommerceProgress book)
        {
            return;
        }
        int day = Today(state);
        if (!Enabled(state) || !definitions.Items.Any(item => item.Id == Flour)
            || book.StockDay < 1 || book.StockDay > day || book.Sacks is < 0 or > DailySacks
            || book.MillReady < 0 || book.MillReady > (long)state.Minute + MillingMinutes
            || book.AcceptedDay < 0 || book.AcceptedDay > book.StockDay
            || book.PaidDay < 0 || book.PaidDay > book.StockDay
            || book.PaidOrderDay < 0 || book.PaidOrderDay > book.PaidDay
            || (book.PaidOrderDay == 0) != (book.PaidDay == 0)
            || book.PaidDay - book.PaidOrderDay >= CommissionDays
            || book.AcceptedDay > 0 && book.AcceptedDay <= book.PaidDay
            || book.Completed < 0 || book.Completed > book.PaidDay || (book.Completed == 0) != (book.PaidDay == 0))
        {
            throw new InvalidDataException("Invalid local trade, milling or commission record.");
        }
    }
}
