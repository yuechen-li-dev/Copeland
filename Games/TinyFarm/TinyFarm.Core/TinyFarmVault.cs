using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public enum Cask { None, Oak, Mulberry }
public enum BottleStore { Bag, Chest, West, East, Reserve, Cold }
public enum VaultAction { Draw, Bottle, Deposit, Retrieve, Blend }

public sealed record VaultIntent(VaultAction Action, int Day, int Revision, int Index,
    int Other = -1, Cask Wood = Cask.None, BottleStore Store = BottleStore.Bag) : GameIntent;

// The vintage year follows the day fermentation began. Old stacks
// have no reliable batch identity, even if a similar drink remains in the log.
public sealed record Vintage(Brew Recipe, VatBatch? Batch = null, int Vat = 0, Cask Wood = Cask.None,
    int Drawn = 0, int Sealed = 0, ActorId? Producer = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ColdFinish? Cold = null)
{
    [JsonIgnore]
    public int Age => Math.Max(0, Sealed - Drawn);
    [JsonIgnore]
    public bool Reserve => Age >= TinyFarmCalendar.SeasonLength;
    [JsonIgnore]
    public string Name => TinyFarmBrewing.Recipes[(int)Recipe].Drink.Name;
    [JsonIgnore]
    public string Year => Batch is null ? "Unmarked" : "Y" + TinyFarmCalendar.Date(Batch.Filled).Year;
    [JsonIgnore]
    public int Price => TinyFarmBrewing.Recipes[(int)Recipe].Drink.SellPrice + TinyFarmVault.Premium(Age) + (Cold?.Premium ?? 0);
}

public sealed record WineBottle(int Lot, Vintage First, Vintage? Second = null, int Blended = 0,
    BottleStore Store = BottleStore.Bag)
{
    [JsonIgnore]
    public ProductId Product => Second is null ? TinyFarmBrewing.Recipes[(int)First.Recipe].Drink.Id : TinyFarmVault.Blend;
    [JsonIgnore]
    public bool Reserve => First.Reserve && (Second is null || Second.Reserve);
    [JsonIgnore]
    public string Name => Second is null ? First.Name : TinyFarmVault.BlendName(First, Second);
    [JsonIgnore]
    public int Price => Second is null ? First.Price : (First.Price + Second.Price) / 2 + TinyFarmVault.Harmony(First, Second);
}

public sealed record VaultProgress(int Revision, int Serial, IReadOnlyList<WineBottle> Bottles,
    Vintage? Oak = null, Vintage? Mulberry = null)
{
    public Vintage? Get(Cask wood) => wood switch
    {
        Cask.Oak => Oak,
        Cask.Mulberry => Mulberry,
        _ => null
    };

    public VaultProgress Set(Cask wood, Vintage? vintage) => wood switch
    {
        Cask.Oak => this with { Oak = vintage },
        Cask.Mulberry => this with { Mulberry = vintage },
        _ => throw new ArgumentOutOfRangeException(nameof(wood))
    };

    public int Count(BottleStore store) => Bottles.Count(bottle => bottle.Store == store);
}

public static class TinyFarmVault
{
    public const string Prefix = "tinyfarm-passing-years-c5;";
    public static readonly SceneId Room = new("reserve-vault");
    public static readonly ProductId Blend = new("house-blend");
    public const int RackSize = 9;
    public const int ReserveSize = 12;
    public const int Row = 7;
    public static int Column(int station) => 1 + station * 3;
    public static int Capacity(BottleStore store) => store == BottleStore.Reserve ? ReserveSize : RackSize;

    public static bool Enabled(TinyFarmState state) => TinyFarmMaster.Enabled(state)
        || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static int Premium(int age) => age switch
    {
        >= TinyFarmCalendar.YearLength => 25,
        >= TinyFarmCalendar.SeasonLength => 14,
        >= 7 => 5,
        _ => 0
    };

    public static string Finish(int age) => age switch
    {
        >= TinyFarmCalendar.YearLength => "Heirloom",
        >= TinyFarmCalendar.SeasonLength => "Reserve",
        >= 7 => "Rested",
        _ => "Young"
    };

    public static Flavour Profile(Vintage wine)
    {
        Flavour taste = wine.Batch is null
            ? TinyFarmBrewing.Recipes[(int)wine.Recipe].Basis
            : TinyFarmBrewing.Profile(wine.Batch);
        if (wine.Cold is not null)
        {
            taste = taste with { Aroma = Math.Min(5, taste.Aroma + 1) };
        }
        if (wine.Age < 7)
        {
            return taste;
        }
        if (wine.Wood == Cask.Oak)
        {
            return taste with
            {
                Body = Math.Min(5, taste.Body + 1),
                Acidity = Math.Max(1, taste.Acidity - (wine.Reserve ? 1 : 0))
            };
        }
        return taste with
        {
            Aroma = Math.Min(5, taste.Aroma + 1),
            Sweetness = Math.Min(5, taste.Sweetness + (wine.Reserve ? 1 : 0))
        };
    }

    public static Flavour Taste(WineBottle bottle)
    {
        var left = Profile(bottle.First);
        if (bottle.Second is not { } second)
        {
            return left;
        }
        var right = Profile(second);
        return new Flavour(Mix(left.Sweetness, right.Sweetness), Mix(left.Acidity, right.Acidity),
            Mix(left.Body, right.Body), Mix(left.Aroma, right.Aroma));

        static int Mix(int a, int b) => (a + b + 1) / 2;
    }

    // Bringing together a fragrant drink and a full-bodied one earns a better price.
    public static int Harmony(Vintage first, Vintage second)
    {
        var a = Profile(first);
        var b = Profile(second);
        bool complementary = a.Body >= 4 && b.Aroma >= 4 || b.Body >= 4 && a.Aroma >= 4;
        return complementary ? 4 : 1;
    }

    public static string BlendName(Vintage first, Vintage second)
    {
        if (first.Year != second.Year && first.Batch is not null && second.Batch is not null)
        {
            return "Turning Year";
        }
        return Harmony(first, second) == 4 ? "Velvet Bell" : "House Blend";
    }

    private static readonly IReadOnlyDictionary<ProductId, Brew> Recipes = Enum.GetValues<Brew>()
        .ToDictionary(brew => TinyFarmBrewing.Recipes[(int)brew].Drink.Id);

    public static VaultProgress Progress(TinyFarmState state)
    {
        if (state.Slice?.Vault is { } book)
        {
            return book;
        }
        var bottles = new List<WineBottle>();
        foreach (var stack in state.InventoryStacks)
        {
            if (!Recipes.TryGetValue(stack.Product, out var recipe))
            {
                continue;
            }
            var store = Place(stack.Actor);
            var vintage = new Vintage(recipe);
            for (int i = 0; i < stack.Count; i++)
            {
                bottles.Add(new WineBottle(bottles.Count + 1, vintage, Store: store));
            }
        }
        return new VaultProgress(0, bottles.Count, bottles);
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Vault is not { } book)
        {
            if (state.InventoryStacks.Any(stack => stack.Product == Blend))
            {
                throw new InvalidDataException("Missing blend labels.");
            }
            return;
        }
        if (!Enabled(state) || book.Bottles is null || book.Revision is < 1 or int.MaxValue
            || book.Serial is < 0 or int.MaxValue || book.Bottles.Any(bottle => bottle?.First is null))
        {
            throw new InvalidDataException("Invalid reserve ledger.");
        }
        int day = TinyFarmCommerce.Today(state);
        var brewery = TinyFarmBrewing.Progress(state);
        var batches = new HashSet<int>();
        for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
        {
            if (brewery.Get(i) is { } active)
            {
                batches.Add(active.Number);
            }
        }
        foreach (var wood in new[] { Cask.Oak, Cask.Mulberry })
        {
            if (book.Get(wood) is { } barrel)
            {
                Check(barrel, wood);
            }
        }
        // Album labels are spent bottles. Check their provenance and lot limits
        // alongside live stock, but never count them toward storage or inventory.
        var labels = book.Bottles.Concat(TinyFarmGrand.Archived(state));
        foreach (var group in labels.GroupBy(bottle => bottle.Lot))
        {
            var bottle = group.First();
            if (bottle.First is null || group.Key < 1 || group.Key > book.Serial || group.Count() > (bottle.Second is null ? 1 : 2)
                || group.Any(copy => !Enum.IsDefined(copy.Store) || copy with { Store = bottle.Store } != bottle
                    || copy.Store == BottleStore.Reserve && !copy.Reserve))
            {
                throw new InvalidDataException("Invalid vintage lot or storage location.");
            }
            if (bottle.Store == BottleStore.Cold && (bottle.Second is not null || bottle.First.Cold is not null
                || state.Slice?.Master?.Cooling is not { } cooling
                || cooling.Started < bottle.First.Sealed || cooling.Started > day
                || state.Slice.Master.Bath <= 0 || cooling.Started < state.Slice.Master.Bath))
            {
                throw new InvalidDataException("Invalid bottle in ice bath.");
            }
            Check(bottle.First, Cask.None);
            if (bottle.Second is { } other)
            {
                Check(other, Cask.None);
                if (bottle.Blended < 1 || bottle.Blended > day
                    || bottle.Blended < Math.Max(bottle.First.Cold?.Due ?? bottle.First.Sealed, other.Cold?.Due ?? other.Sealed))
                {
                    throw new InvalidDataException("Invalid blend date.");
                }
            }
            else if (bottle.Blended != 0)
            {
                throw new InvalidDataException("A single vintage has a blend date.");
            }
        }
        foreach (var place in new[] { BottleStore.West, BottleStore.East, BottleStore.Reserve })
        {
            if (book.Count(place) > Capacity(place))
            {
                throw new InvalidDataException("Overfilled wine rack.");
            }
        }
        foreach (var actor in new[] { TinyFarmIds.Player, TinyFarmIds.ShippingChest })
        {
            foreach (var product in TinyFarmBrewing.Recipes.Select(row => row.Drink.Id).Append(Blend))
            {
                if (Stack(book, actor, product).Count() != state.ProductCount(actor, product))
                {
                    throw new InvalidDataException($"Bottle count does not match {actor.Value} / {product.Value}.");
                }
            }
        }

        void Check(Vintage wine, Cask active)
        {
            if (!Enum.IsDefined(wine.Recipe) || !Enum.IsDefined(wine.Wood))
            {
                throw new InvalidDataException("Unknown wine or wood.");
            }
            if (wine.Cold is { } cold && (active != Cask.None || state.Slice?.Master is not { Bath: > 0 } master
                || cold.Started < master.Bath || cold.Started < wine.Sealed || cold.Due > day))
            {
                throw new InvalidDataException("Invalid cold finish.");
            }
            if (wine.Batch is not { } batch)
            {
                if (active != Cask.None || wine != new Vintage(wine.Recipe, Cold: wine.Cold))
                {
                    throw new InvalidDataException("Unmarked bottle cannot have a barrel history.");
                }
                return;
            }
            var note = brewery.Log.FirstOrDefault(entry => entry.Batch.Number == batch.Number);
            if (!TinyFarmGrand.ValidOrigin(state, batch) || wine.Producer != TinyFarmIds.Player || !batches.Add(batch.Number)
                || batch.Number < 1 || batch.Number > brewery.Started
                || batch.Recipe != wine.Recipe || batch.Filled < 1 || !TinyFarmBrewing.ValidGrade(batch)
                || !TinyFarmMaster.ValidCraft(state, batch.Culture, batch.Craft, true, batch.Filled)
                || !TinyFarmCultures.Allowed(state, batch.Culture, batch.Style)
                || wine.Vat is < 0 or >= TinyFarmBrewing.Capacity
                || wine.Drawn < TinyFarmBrewing.Due(batch) || wine.Drawn > day
                || note is not null && (note.Batch != batch || note.Bottled != wine.Drawn)
                || active != Cask.None && (wine.Wood != active || wine.Sealed != 0)
                || active == Cask.None && (wine.Sealed < wine.Drawn || wine.Sealed > day)
                || wine.Wood == Cask.None && wine.Sealed != wine.Drawn)
            {
                throw new InvalidDataException("Invalid vintage provenance.");
            }
        }
    }

    public static bool IsDrink(ProductId product) => product == Blend || Recipes.ContainsKey(product);

    public static BottleStore Place(ActorId actor) =>
        actor == TinyFarmIds.Player ? BottleStore.Bag : BottleStore.Chest;

    // For bulk transfers, orders and vinegar, take the least valuable bottle first.
    // Explicit rack transfers use the player's selected label instead.
    public static IEnumerable<WineBottle> Stack(VaultProgress book, ActorId owner, ProductId product) =>
        book.Bottles.Where(bottle => bottle.Store == Place(owner) && bottle.Product == product)
            .OrderBy(bottle => bottle.Price).ThenBy(bottle => bottle.Lot);

    internal static void Remove(TinyFarmState state, ActorId owner, ProductId product, int count, ActorId? destination)
    {
        if (state.Slice?.Vault is not { } book || !IsDrink(product))
        {
            return;
        }
        var next = book.Bottles.ToList();
        foreach (var bottle in Stack(book, owner, product).Take(count))
        {
            next.Remove(bottle);
            if (destination is ActorId target)
            {
                next.Add(bottle with { Store = Place(target) });
            }
        }
        state.Slice = state.Slice with { Vault = book with { Bottles = next, Revision = book.Revision + 1 } };
    }
}
