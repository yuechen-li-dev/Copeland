namespace TinyFarm.Core;

public sealed record HostTastingIntent(int Day, int Revision, ActorId Left, ActorId Right, ProductId Product,
    int Lot, int VaultRevision) : GameIntent;
public sealed record CookTogetherIntent(int Day, int Revision, ActorId Partner) : GameIntent;

public sealed record Serving(ProductId Product, Flavour Profile, int Lot = 0, string? Label = null);
public sealed record Verdict(ActorId Guest, GiftTaste Taste, int Gain, bool Familiar);
public sealed record Gathering(int Day, Serving Sample, Verdict Left, Verdict Right);
public sealed record GiftKeepsake(int Day, Serving Sample, GiftTaste Reaction);
public sealed record Familiarity(Serving Sample, int Days, int Last)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ProductId Product => Sample.Product;
}
public sealed record GuestBook(ActorId Guest, IReadOnlyList<Familiarity> Tried,
    int Visits = 0, GiftKeepsake? Gift = null, int Cooked = 0);
public sealed record CircleProgress(int Revision, IReadOnlyList<GuestBook> Guests, IReadOnlyList<Gathering> History);

public sealed record TablePartner(ActorId Guest, CultureTrait Favourite, CultureTrait Avoid, bool Dry,
    string Welcome, string Delight, string Doubt, string Idea, ItemDefinition Dish, Flavour Profile,
    IReadOnlyList<CookingRecipeInput> Ingredients);

public static partial class TinyFarmCircle
{
    public const string Prefix = "tinyfarm-acquired-taste-c7;";
    public const int Pages = 12;

    public static bool Enabled(TinyFarmState state) => TinyFarmGrand.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static CircleProgress Progress(TinyFarmState state) => state.Slice?.Circle ?? new(0, [], []);

    public static GuestBook Book(TinyFarmState state, ActorId guest) =>
        Progress(state).Guests.FirstOrDefault(row => row.Guest == guest) ?? new GuestBook(guest, []);

    public static bool CanCook(GuestBook book) => book.Visits > 0 && book.Tried.Count >= 2;

    public static TablePartner Partner(ActorId id) => Partners.Single(row => row.Guest == id);

    public static readonly IReadOnlyList<TablePartner> Partners =
    [
        new(new("mara"), CultureTrait.Sweetness, CultureTrait.Acidity, false,
            "I like a little sweetness. Sharp brine makes my ears curl.",
            "Save me the last spoonful. I want to try it on toast.",
            "My ears are doing that thing again. Is there bread?",
            "Shave the turnips thin. You should see the brown of the toast through each slice.",
            Dish("amber-toast", "Amber Toast", 21), new(4, 1, 3, 2), Pair("crisp-turnip", "wheat-sack")),
        new(new("ada"), CultureTrait.Acidity, CultureTrait.Sweetness, false,
            "Give me a bite that wakes me up over the millstones.",
            "There! Heard that right through the wheel.",
            "Half the mill would stop for a nap after that.",
            "Roll the pink edges inward. When you slice the dough you get a little wheel.",
            Dish("rose-wheels", "Rose Pinwheels", 28), new(2, 4, 3, 3), Pair("pickled-radish", "stoneground-flour")),
        new(new("bram"), CultureTrait.Body, CultureTrait.Acidity, false,
            "I want a taste that stays for supper. Easy on the tang.",
            "Round as the bottom of my old soup pot. Another?",
            "That took the polish off the spoon.",
            "Cut a fresh root and an old one the same size. One goes soft. One keeps its bite.",
            Dish("golden-pot", "Golden Hotpot", 26), new(2, 2, 5, 3), Pair("cellar-turnip", "turnip")),
        new(new("nell"), CultureTrait.Aroma, CultureTrait.Body, true,
            "I keep a clear head for the bells. Something fragrant?",
            "That scent hangs in the air like the last note at dusk.",
            "A little heavy before all those stairs.",
            "Chill the pear juice in the belfry. A shaving of carrot turns it the colour of brass.",
            Dish("bell-cooler", "Bellflower Cooler", 25), new(4, 1, 1, 5), Pair("pear-juice", "carrot")),
        new(new("elias"), CultureTrait.Acidity, CultureTrait.Body, true,
            "Nothing alcoholic for me. I like the sting of a green apple.",
            "Like cold water over a new cut in the riverbank.",
            "I'd need a second boat to carry that home.",
            "Press one spinach leaf against the glass. See how the whole river goes green?",
            Dish("river-glass", "River Glass", 24), new(2, 4, 1, 3), Pair("apple-juice", "spinach")),
        new(new("sela"), CultureTrait.Sweetness, CultureTrait.Body, false,
            "Sweet and light. I have to lift sacks after lunch.",
            "I'd hide a second helping under the counter.",
            "I might need help with those sacks after all.",
            "Freeze the grape juice in a saucer. Scrape it over the apple while the slices are still white.",
            Dish("garnet-ice", "Garnet Ice", 19), new(5, 2, 1, 3), Pair("grape-juice", "apple")),
        new(new("iona"), CultureTrait.Aroma, CultureTrait.Acidity, false,
            "Let me smell it first. Sometimes I can tell which tree.",
            "That's the orchard after a warm rain.",
            "A week more on the branch might have helped.",
            "Float a slice of pear in warm apple juice. I'll bring the cups with the blossoms.",
            Dish("pear-tea", "Pear Blossom Tea", 19), new(3, 1, 2, 5), Pair("pear", "apple-juice")),
        new(new("corin"), CultureTrait.Body, CultureTrait.Sweetness, false,
            "Give me something sturdy enough for a day on the slipway.",
            "That'll hold me till the tide turns.",
            "Sweet enough to stick two planks together.",
            "Thread fruit and turnip in turns. Leave a thumb of bare wood at the end for the cook.",
            Dish("sunset-sticks", "Sunset Skewers", 35), new(3, 2, 4, 4), Pair("pineapple", "crisp-turnip")),
        new(new("hilda"), CultureTrait.Body, CultureTrait.Sweetness, false,
            "Something stout for the road. Leave the sugar for my brother.",
            "Good heavens. There goes the bit I meant to save for him.",
            "Has somebody tipped the sugar jar in?",
            "The butter stamp wears away in the heat. Put it on at the table, just before you eat.",
            Dish("daisy-beans", "Daisy Beans", 17), new(2, 1, 4, 4), Pair("soybean", "butter"))
    ];

    private static ItemDefinition Dish(string id, string name, int coins) =>
        new(new ProductId(id), name, 0, coins, new TinyFarmFoodEffect(6, 16));

    private static CookingRecipeInput[] Pair(string first, string second) =>
        [new(new ProductId(first), 1), new(new ProductId(second), 1)];

    public static readonly Flavour[] Juices = [new(4, 2, 3, 2), new(2, 4, 1, 3), new(4, 1, 1, 4), new(5, 3, 2, 4)];

    public static bool Sampleable(ProductId item) => TinyFarmVault.IsDrink(item)
        || TinyFarmCellar.IsJar(item) || TinyFarmVine.Fruits.Any(row => row.Juice.Id == item)
        || Partners.Any(row => row.Dish.Id == item);

    // Jars share stacks, so use the recipe's baseline at its actual lift stage.
    // Bottles have individual labels and retain every modifier, even in blends.
    public static Serving Sample(TinyFarmState state, ProductId product, WineBottle? bottle = null)
    {
        if (TinyFarmVault.IsDrink(product))
        {
            bottle ??= TinyFarmVault.Stack(TinyFarmVault.Progress(state), TinyFarmIds.Player, product).First();
            string label = bottle.First.Year;
            if (bottle.Second is { } second)
            {
                label += " + " + second.Year;
            }
            else if (bottle.First.Cold is not null)
            {
                label += " on ice";
            }
            return new Serving(product, TinyFarmVault.Taste(bottle), bottle.Lot, label);
        }
        for (int i = 0; i < TinyFarmVine.Fruits.Count; i++)
        {
            if (TinyFarmVine.Fruits[i].Juice.Id == product)
            {
                bool graded = state.InventoryStacks.Any(s => s.Actor == TinyFarmIds.Player && s.Product == product
                    && s.Choice + s.Prime == s.Count);
                return JuiceSample(i, graded);
            }
        }
        for (int i = 0; i < TinyFarmCellar.Recipes.Count; i++)
        {
            var row = TinyFarmCellar.Recipes[i];
            if (product == row.Young.Id || product == row.Mature.Id)
            {
                int age = product == row.Young.Id ? row.YoungDay : row.MatureDay;
                var batch = new CrockBatch(1, (Pickle)i, 1);
                return new Serving(product, TinyFarmCultures.Taste(batch, 1 + age).Profile);
            }
        }
        return new Serving(product, Partners.Single(row => row.Dish.Id == product).Profile);
    }

    internal static Serving JuiceSample(int index, bool graded)
    {
        var profile = Juices[index];
        if (graded)
        {
            profile = profile with { Aroma = Math.Min(5, profile.Aroma + 1) };
        }
        return new Serving(TinyFarmVine.Fruits[index].Juice.Id, profile);
    }

    public static Serving[] Tray(TinyFarmState state)
    {
        var samples = new List<Serving>();
        foreach (var stack in state.InventoryStacks.Where(row => row.Actor == TinyFarmIds.Player
            && Sampleable(row.Product) && !TinyFarmVault.IsDrink(row.Product)).OrderBy(row => row.Product.Value, StringComparer.Ordinal))
        {
            samples.Add(Sample(state, stack.Product));
        }
        foreach (var bottle in TinyFarmVault.Progress(state).Bottles.Where(row => row.Store == BottleStore.Bag).DistinctBy(row => row.Lot))
        {
            samples.Add(Sample(state, bottle.Product, bottle));
        }
        return samples.ToArray();
    }

    public static int Days(GuestBook book, ProductId item) =>
        book.Tried.FirstOrDefault(row => row.Product == item)?.Days ?? 0;

    public static GiftTaste Judge(TablePartner partner, Serving sample, int days)
    {
        if (partner.Dry && sample.Lot > 0)
        {
            return GiftTaste.Dislikes;
        }
        var original = TinyFarmFriendships.Taste(partner.Guest, sample.Product);
        if (partner.Dish.Id == sample.Product || original == GiftTaste.Loves)
        {
            return GiftTaste.Loves;
        }
        int[] scores = sample.Profile.Scores();
        int favourite = scores[(int)partner.Favourite - 1];
        int avoid = scores[(int)partner.Avoid - 1];
        int rank = (int)GiftTaste.Accepts;
        if (original == GiftTaste.Dislikes || avoid >= 4 && favourite < 3)
        {
            rank = (int)GiftTaste.Dislikes;
        }
        else if (favourite >= 4)
        {
            rank = (int)GiftTaste.Loves;
        }
        else if (favourite == 3 || original == GiftTaste.Likes)
        {
            rank = (int)GiftTaste.Likes;
        }
        // A second day earns one step, a fourth earns another. A single
        // afternoon of gifts and samples never advances the same taste twice.
        if (days >= 2)
        {
            rank++;
        }
        if (days >= 4)
        {
            rank++;
        }
        return (GiftTaste)Math.Min(rank, (int)GiftTaste.Loves);
    }
}
