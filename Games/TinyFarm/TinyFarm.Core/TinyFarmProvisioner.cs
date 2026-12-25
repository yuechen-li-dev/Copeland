namespace TinyFarm.Core;

public sealed record Provision(string Id, string Name, int Price, int Feed, string Description,
    TinyFarmFoodEffect? Food = null)
{
    public ProductId Product => new(Id);
}

// The feed wagon leaves every seventh evening. A full wagon brings a
// discount for the following week, even if the player skips several dawns.
public sealed record WagonLedger(int Week, int Portions, int Previous, int Lifetime, int LastDelivery);

public static class TinyFarmProvisioner
{
    public const string Prefix = "tinyfarm-salt-and-cleaver-l1;";
    public const int Target = 8;
    public static readonly SceneId Shop = new("salt-and-cleaver");
    public static readonly ActorId Hilda = new("hilda");
    public static readonly TradeCounter Counter = new(Shop, Hilda, "Salt & Cleaver", 480, 1080,
        "Hilda's red door is just west of the south gate.");
    public static readonly CropId Soy = new("soybean");
    public static readonly ProductId Packet = new("soybean-seed");
    public static readonly ProductId Beans = new("soybean");
    public static readonly CookingRecipeId Breakfast = new("bacon-and-eggs");
    public static readonly ProductId Skillet = new("bacon-and-eggs");

    // Row order follows the provisions sheet.
    public static readonly IReadOnlyList<Provision> Stock =
    [
        new("beef", "Beef", 20, 6, "A well-marbled cut from the uplands. My brother wraps it in waxed paper."),
        new("pork", "Pork", 16, 5, "A thick chop from the valley farms. Bram always asks for the end piece."),
        new("chicken", "Chicken", 12, 4, "A whole bird roasted at dawn. Good for the road. Restores 8 HP and 12 SP.", new(8, 12)),
        new("lamb", "Lamb", 18, 5, "From the hill shepherds. They send me a sprig of mint with every rack."),
        new("milk", "Milk", 8, 3, "Morning milk in a glass bottle. Restores 3 HP and 6 SP.", new(3, 6)),
        new("cream", "Cream", 12, 4, "Thick enough to hold up a spoon. The Kettle takes a jug with every order."),
        new("butter", "Butter", 16, 5, "A little sea salt and a wooden daisy stamp. My niece carves the stamps."),
        new("cheese", "Cheese", 20, 6, "A wedge of sharp farmhouse cheese. Restores 6 HP and 10 SP.", new(6, 10)),
        new("egg", "Egg", 5, 2, "One brown egg. Bring bacon too and I'll show you my wagon driver's breakfast."),
        new("bacon", "Bacon", 22, 7, "Applewood smoked. Fry with one egg at your stove for the driver's breakfast."),
        new("sausage", "Sausage", 18, 6, "Two links of smoked sausage with fennel. Restores 6 HP and 9 SP.", new(6, 9)),
        new("ham", "Smoked ham", 26, 8, "The long cure. A slice goes a long way. Restores 9 HP and 14 SP.", new(9, 14))
    ];

    public static readonly IReadOnlyList<FarmBatch> Feeds =
    [
        new(new("soy-feed"), "Protein feed", 2, null, 0, TradeAction.Grind,
            "One soybean makes two portions.", [new(Beans, 1)], 2),
        new(new("grain-feed"), "Grain feed", 2, null, 1, TradeAction.Grind,
            "One ear of maize makes two portions.", [new(new("maize"), 1)], 2),
        new(new("balanced-feed"), "Balanced feed", 2, null, 1, TradeAction.Grind,
            "Mill both together for five portions instead of four.", [new(Beans, 1), new(new("maize"), 1)], 5)
    ];

    public static bool Enabled(TinyFarmState state) => TinyFarmBreakfast.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static int Week(int day) => (day - 1) / 7 + 1;

    public static WagonLedger Ledger(TinyFarmState state)
    {
        int week = Week(TinyFarmCommerce.Today(state));
        var ledger = state.Slice?.Wagon ?? new WagonLedger(week, 0, 0, 0, 0);
        if (ledger.Week == week)
        {
            return ledger;
        }
        int previous = ledger.Week + 1 == week ? ledger.Portions : 0;
        return ledger with { Week = week, Previous = previous, Portions = 0 };
    }

    public static int FeedCount(TinyFarmState state) =>
        Feeds.Sum(row => state.ProductCount(TinyFarmIds.Player, row.Output));

    public static void AddOffers(List<TradeOffer> offers, TinyFarmState state)
    {
        if (!Enabled(state))
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        int discount = Ledger(state).Previous >= Target ? 1 : 0;
        foreach (var item in Stock)
        {
            int price = item.Price - discount;
            offers.Add(new TradeOffer(new TradeIntent(TradeAction.Provision, day, item.Product),
                item.Name, item.Description, -price, "Buy", [], item.Product));
            var inputs = new List<CookingRecipeInput>();
            int remaining = item.Feed;
            foreach (var batch in Feeds)
            {
                int take = Math.Min(remaining, state.ProductCount(TinyFarmIds.Player, batch.Output));
                if (take > 0)
                {
                    inputs.Add(new CookingRecipeInput(batch.Output, take));
                    remaining -= take;
                }
            }
            string? reason = remaining > 0 ? $"Short by {remaining}. Mill feed at Willow Mill." : null;
            offers.Add(new TradeOffer(new TradeIntent(TradeAction.Barter, day, item.Product),
                item.Name, item.Description, 0, $"Trade {item.Feed} feed", inputs, item.Product, Unavailable: reason));
        }
    }

    internal static void Deliver(TinyFarmState state, int day, int portions)
    {
        var ledger = Ledger(state);
        if (day != ledger.LastDelivery)
        {
            TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, Hilda), 1);
        }
        state.Slice = state.Slice! with
        {
            Wagon = ledger with
            {
                Portions = checked(ledger.Portions + portions),
                Lifetime = checked(ledger.Lifetime + portions),
                LastDelivery = day
            }
        };
    }

    public static void Validate(TinyFarmState state)
    {
        if (Enabled(state) && (!TinyFarmFriendships.IsResident(state, Hilda)
            || !state.ShopStock.Any(row => row.Product == Packet)))
        {
            throw new InvalidDataException("Missing Salt & Cleaver resident or soybean stock.");
        }
        if (state.Slice?.Wagon is not { } ledger)
        {
            return;
        }
        if (!Enabled(state) || ledger.LastDelivery < 1 || ledger.LastDelivery > TinyFarmCommerce.Today(state)
            || ledger.Week != Week(ledger.LastDelivery) || ledger.Portions < 2 || ledger.Previous < 0
            || ledger.Previous == 1 || ledger.Week == 1 && ledger.Previous != 0
            || ledger.Lifetime < (long)ledger.Portions + ledger.Previous)
        {
            throw new InvalidDataException("Invalid feed wagon record.");
        }
    }
}
