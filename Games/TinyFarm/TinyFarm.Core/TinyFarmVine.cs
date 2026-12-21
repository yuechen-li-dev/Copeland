namespace TinyFarm.Core;

public enum Fruit { Grape, Apple, Pear, Pineapple }
public enum FruitStage { Empty, Young, Bloom, Ripe, Regrowing }
public enum FruitAction { Plant, Tend, Pick, Press, Sour, Decant }

public sealed record FruitIntent(FruitAction Action, Fruit Fruit, int Day, int Revision) : GameIntent;
public sealed record FruitPlant(int Planted, int Cycle, int Picks = 0, int Tended = 0);
public sealed record VinegarJar(Fruit Source, int Started);
public sealed record OrchardProgress(int Revision = 0, FruitPlant? Grape = null, FruitPlant? Apple = null,
    FruitPlant? Pear = null, VinegarJar? Jar = null)
{
    public FruitPlant? Get(Fruit fruit) => fruit switch
    {
        Fruit.Grape => Grape,
        Fruit.Apple => Apple,
        Fruit.Pear => Pear,
        _ => null
    };

    public OrchardProgress Set(Fruit fruit, FruitPlant plant) => fruit switch
    {
        Fruit.Grape => this with { Grape = plant },
        Fruit.Apple => this with { Apple = plant },
        Fruit.Pear => this with { Pear = plant },
        _ => throw new ArgumentOutOfRangeException(nameof(fruit))
    };
}

public sealed record FruitRow(ItemDefinition Raw, ItemDefinition Juice, Brew Brew, int First, int Repeat,
    FarmSeason Best, string Advice);

public static class TinyFarmVine
{
    public const string Prefix = "tinyfarm-fruit-of-the-vine-c4;";
    public static readonly SceneId Room = new("orchard");
    public static readonly ProductId Vinegar = new("fruit-vinegar");
    public static readonly CookingRecipeId Slaw = new("orchard-slaw");
    public const int Price = 4;
    public const int Care = 2;
    public const int SourDays = 3;
    public const int Sites = 3;
    public const int Row = 8;
    public static int Column(int i) => 3 + 5 * i;

    public static readonly IReadOnlyList<FruitRow> Fruits =
    [
        new(new(new("grapes"), "Grapes", 0, 5), new(new("grape-juice"), "Grape juice", 0, 7),
            Brew.Grape, 6, 4, FarmSeason.Summer, "Tie the shoots to the trellis as the little green bunches form."),
        new(new(new("apple"), "Apple", 0, 4), new(new("apple-juice"), "Apple juice", 0, 6),
            Brew.Cider, 8, 5, FarmSeason.Autumn, "Brush pollen between the pink blossoms. Save an apple for slaw."),
        new(new(new("pear"), "Pear", 0, 5), new(new("pear-juice"), "Pear juice", 0, 7),
            Brew.Pear, 9, 6, FarmSeason.Spring, "Prop up the heavy flowering branches with a forked stick."),
        new(new(new("pineapple"), "Pineapple", 0, 14), new(new("pineapple-juice"), "Pineapple juice", 0, 17),
            Brew.Pineapple, 0, 0, FarmSeason.Summer, "Bring a fresh pineapple from the Glass Gardens. Dried rings stay in the pantry.")
    ];

    public static bool Enabled(TinyFarmState state) => TinyFarmVault.Enabled(state)
        || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static OrchardProgress Progress(TinyFarmState state) => state.Slice?.Orchard ?? new OrchardProgress();

    public static bool Graded(ProductId product) =>
        Fruits.Take(Sites).Any(row => row.Raw.Id == product || row.Juice.Id == product);

    public static ItemDefinition Bottle(Fruit fruit) => TinyFarmBrewing.Recipes[(int)Fruits[(int)fruit].Brew].Drink;

    // Evaluate each dawn, including a change of season partway through a cycle.
    public static int Due(Fruit fruit, FruitPlant plant, bool bloom = false)
    {
        var row = Fruits[(int)fruit];
        int days = plant.Picks == 0 ? row.First : row.Repeat;
        int remaining = days * TinyFarmCalendar.UnitsPerDay;
        if (bloom)
        {
            remaining /= 2;
        }
        var seasons = new CropSeasons(row.Best, FarmSeason.Winter, 0);
        int day = plant.Cycle;
        while (remaining > 0)
        {
            day++;
            remaining -= seasons.DailyUnits(TinyFarmCalendar.Date(day).Season);
        }
        return day;
    }

    public static FruitStage Stage(Fruit fruit, FruitPlant? plant, int day)
    {
        if (plant is null)
        {
            return FruitStage.Empty;
        }
        if (day >= Due(fruit, plant))
        {
            return FruitStage.Ripe;
        }
        if (day >= Due(fruit, plant, bloom: true))
        {
            return FruitStage.Bloom;
        }
        return plant.Picks > 0 ? FruitStage.Regrowing : FruitStage.Young;
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Orchard is not { } book)
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || book.Revision < 1 || book.Revision == int.MaxValue
            || book.Jar is { } jar && (!Enum.IsDefined(jar.Source) || jar.Started < 1 || jar.Started > day))
        {
            throw new InvalidDataException("Invalid fruit ledger or vinegar date.");
        }
        for (int i = 0; i < Sites; i++)
        {
            var fruit = (Fruit)i;
            if (book.Get(fruit) is not { } plant)
            {
                continue;
            }
            // Even in its best season a planting needs at least this many dawns between picks.
            int shortestRepeat = (Fruits[i].Repeat * 2 + 2) / 3;
            if (plant.Planted < 1 || plant.Cycle < plant.Planted || plant.Cycle > day
                || plant.Picks < 0 || plant.Picks > plant.Cycle - plant.Planted
                || plant.Picks == 0 && plant.Cycle != plant.Planted
                || plant.Picks > 0 && plant.Cycle - (plant.Picks - 1L) * shortestRepeat
                    < Due(fruit, new FruitPlant(plant.Planted, plant.Planted))
                || plant.Tended != 0 && (plant.Tended > day || Stage(fruit, plant, plant.Tended) != FruitStage.Bloom))
            {
                throw new InvalidDataException($"Invalid {fruit} orchard cycle.");
            }
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveFruit(TinyFarmState state, ActorState actor, IntentEnvelope envelope, FruitIntent intent)
    {
        var book = TinyFarmVine.Progress(state);
        int day = TinyFarmCommerce.Today(state);
        if (!actor.IsPlayer || definitions is null || !TinyFarmVine.Enabled(state)
            || !Enum.IsDefined(intent.Fruit) || !Enum.IsDefined(intent.Action)
            || day != intent.Day || book.Revision != intent.Revision || book.Revision >= int.MaxValue - 1)
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        bool outside = intent.Action is FruitAction.Plant or FruitAction.Tend or FruitAction.Pick;
        if (state.CurrentScene != (outside ? TinyFarmVine.Room : TinyFarmBrewing.Room))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }

        var fruit = intent.Fruit;
        var row = TinyFarmVine.Fruits[(int)fruit];
        var plant = book.Get(fruit);
        var stage = TinyFarmVine.Stage(fruit, plant, day);
        ProductId product = row.Raw.Id;
        int amount = 0;
        switch (intent.Action)
        {
            case FruitAction.Plant when fruit != Fruit.Pineapple && plant is null:
                if (actor.Money < TinyFarmVine.Price)
                {
                    return Rejected(envelope, IntentReason.InsufficientFunds);
                }
                book = book.Set(fruit, new FruitPlant(day, day));
                ReplaceActor(state, actor with { Money = actor.Money - TinyFarmVine.Price });
                break;
            case FruitAction.Tend when stage == FruitStage.Bloom && plant!.Tended == 0:
                if (actor.Rpg is not { } profile || profile.SpiritCurrent < TinyFarmVine.Care)
                {
                    return Rejected(envelope, IntentReason.InsufficientSpirit);
                }
                book = book.Set(fruit, plant with { Tended = day });
                ReplaceActor(state, actor with { Rpg = profile with { SpiritCurrent = profile.SpiritCurrent - TinyFarmVine.Care } });
                break;
            case FruitAction.Pick when stage == FruitStage.Ripe:
                amount = 2;
                if (!CraftOutputFits(state, actor.Id, [], product, amount))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                var grades = plant!.Tended > 0 ? new ProduceCounts(amount, 0) : default;
                SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + amount, grades);
                book = book.Set(fruit, plant with { Cycle = day, Picks = plant.Picks + 1, Tended = 0 });
                break;
            case FruitAction.Press:
                var raw = row.Raw.Id;
                var stack = state.InventoryStacks.FirstOrDefault(entry => entry.Actor == actor.Id && entry.Product == raw);
                if (stack is null)
                {
                    return Rejected(envelope, IntentReason.MissingIngredient);
                }
                product = row.Juice.Id;
                amount = 1;
                if (!CraftOutputFits(state, actor.Id, [new(raw, 1)], product, amount))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                var pressed = ProduceCounts.Select(stack, 1, bestFirst: true);
                SetProductCount(state, actor.Id, raw, stack.Count - 1, bestFirst: true);
                SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + 1, pressed);
                break;
            case FruitAction.Sour when book.Jar is null:
                product = TinyFarmVine.Bottle(fruit).Id;
                int stock = state.ProductCount(actor.Id, product);
                if (stock < 1)
                {
                    return Rejected(envelope, IntentReason.MissingIngredient);
                }
                amount = -1;
                SetProductCount(state, actor.Id, product, stock - 1);
                book = book with { Jar = new VinegarJar(fruit, day) };
                break;
            case FruitAction.Decant when book.Jar?.Source == fruit && day >= book.Jar.Started + TinyFarmVine.SourDays:
                product = TinyFarmVine.Vinegar;
                amount = 2;
                if (!CraftOutputFits(state, actor.Id, [], product, amount))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + amount);
                book = book with { Jar = null };
                ReplaceActor(state, actor with { Rpg = LearnRecipe(actor.Rpg!, TinyFarmVine.Slaw, "First fruit vinegar") });
                break;
            default:
                return Rejected(envelope, IntentReason.CellarUnavailable);
        }

        state.Slice = state.Slice! with { Orchard = book with { Revision = book.Revision + 1 } };
        return Accepted(envelope, new GameEvent(GameEventKind.CellarChanged, actor.Id,
            Product: product, Amount: amount, Day: day));
    }
}
