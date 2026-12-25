namespace TinyFarm.Core;

public enum Brew { Wheat, Brown, Maize, Mead, Grape, Cider, Pear, Pineapple }
public enum BrewAction { Fill, Bottle }
public enum VatStage { Empty, Brewing, Ready }

public sealed record BrewIntent(BrewAction Action, int Vat, Brew Recipe, int Day, int Number,
    JarCulture Culture = JarCulture.House, CellarStyle Style = CellarStyle.Classic) : GameIntent;

public sealed record BrewRecipe(ItemDefinition Drink, IReadOnlyList<CookingRecipeInput> Inputs,
    int Dawns, Flavour Basis, Flavour Goal, TradeAction? Order, int Price, string Source, string Request);

public sealed record VatBatch(int Number, Brew Recipe, int Filled, JarCulture Culture, CellarStyle Style, ProduceGrade Grade,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    BatchCraft? Craft = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    VintageOrigin? Origin = null);
public sealed record BrewNote(VatBatch Batch, int Bottled);

public sealed record BreweryProgress(int Started, int Experience, IReadOnlyList<BrewNote> Log,
    VatBatch? West = null, VatBatch? Middle = null, VatBatch? East = null,
    int MillDay = 0, int TavernDay = 0, int MillOrders = 0, int TavernOrders = 0)
{
    public VatBatch? Get(int index) => index switch
    {
        0 => West,
        1 => Middle,
        2 => East,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    public BreweryProgress Set(int index, VatBatch? batch) => index switch
    {
        0 => this with { West = batch },
        1 => this with { Middle = batch },
        2 => this with { East = batch },
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };
}

public static class TinyFarmBrewing
{
    public const string Prefix = "tinyfarm-grain-and-honey-c3;";
    public static readonly SceneId Room = new("brewhouse");
    public const int Pages = 12;
    public const int Capacity = 3;

    public static readonly IReadOnlyList<BrewRecipe> Recipes =
    [
        new(new(new("wheat-ale"), "Wheat Ale", 0, 12), [new(TinyFarmCommerce.Wheat, 1)],
            4, new(2, 2, 2, 2), new(0, 0, 3, 4), TradeAction.MillBrew, 17,
            "Sela sells wheat sacks for 5c each.",
            "The new wheel turns so quietly. Let's hear the cork pop when we finish the shift."),
        new(new(new("brown-ale"), "Brown Ale", 0, 17), [new(TinyFarmCommerce.Wheat, 1), new(TinyFarmCommerce.Flour, 1)],
            4, new(2, 1, 4, 2), new(3, 0, 4, 0), TradeAction.TavernBrew, 23,
            "Mill wheat with Ada for flour.",
            "A brown ale for the hearth table. A little of the same grain goes into the loaf."),
        new(new(new("maize-beer"), "Maize Beer", 0, 24), [new(new("maize"), 1), new(TinyFarmProcessing.Meal, 1)],
            5, new(3, 2, 2, 2), new(0, 3, 0, 3), TradeAction.MillBrew, 31,
            "Mill one ear. Save a second ear.",
            "Bring the gold beer back to the stones. I want Amaru to try what his seed became."),
        new(new(new("blossom-mead"), "Blossom Mead", 0, 27), [new(TinyFarmHarbour.Honey, 1)],
            6, new(4, 1, 2, 3), new(5, 0, 0, 4), TradeAction.TavernBrew, 35,
            "Trade cornmeal for honey with Lale.",
            "Lale says a whole orchard fits in a spoon. Save one bottle for her next visit."),
        Wine(Brew.Grape, "grape-wine", "Grape Wine", 26, 7, new(2, 2, 3, 2), new(0, 0, 4, 3)),
        Wine(Brew.Cider, "apple-cider", "Apple Cider", 18, 4, new(3, 2, 2, 2), new(0, 3, 0, 3)),
        Wine(Brew.Pear, "pear-wine", "Pear Wine", 25, 7, new(3, 1, 2, 3), new(4, 0, 0, 4)),
        Wine(Brew.Pineapple, "pineapple-wine", "Pineapple Wine", 41, 7, new(4, 3, 2, 3), new(5, 0, 0, 4))
    ];

    private static BrewRecipe Wine(Brew brew, string id, string name, int price, int days, Flavour basis, Flavour goal)
    {
        var fruit = TinyFarmVine.Fruits.Single(row => row.Brew == brew);
        return new BrewRecipe(new ItemDefinition(new ProductId(id), name, 0, price), [new(fruit.Juice.Id, 1)],
            days, basis, goal, null, 0, "Use the press in the brewhouse.", "");
    }

    public static bool Enabled(TinyFarmState state) => TinyFarmVine.Enabled(state)
        || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static BreweryProgress Progress(TinyFarmState state) => state.Slice?.Brewery ?? new(0, 0, []);

    public static VatBatch Plan(TinyFarmState state, Brew recipe, JarCulture culture, CellarStyle style)
    {
        var grade = ProduceGrade.Standard;
        if (recipe == Brew.Maize || recipe >= Brew.Grape)
        {
            // Fresh maize and pressed juice carry the harvest grade.
            var gradedInput = Recipes[(int)recipe].Inputs[0].Product;
            var stack = state.InventoryStacks.FirstOrDefault(row => row.Actor == TinyFarmIds.Player && row.Product == gradedInput);
            if (stack?.Prime > 0)
            {
                grade = ProduceGrade.Prime;
            }
            else if (stack?.Choice > 0)
            {
                grade = ProduceGrade.Choice;
            }
        }
        return new VatBatch(Progress(state).Started + 1, recipe, TinyFarmCommerce.Today(state), culture, style, grade,
            TinyFarmMaster.Capture(state, culture, true), TinyFarmGrand.Capture(state));
    }

    public static int Due(VatBatch batch)
    {
        int days = Recipes[(int)batch.Recipe].Dawns + TinyFarmCultures.DayAdjustment(batch.Culture, batch.Style);
        if (batch.Craft?.Improved == true)
        {
            days--;
        }
        return batch.Filled + Math.Max(2, days);
    }

    public static int Tip(VatBatch batch)
    {
        int bonus = batch.Craft?.Specialist == true ? 2 : 0;
        return bonus + (Matches(batch) ? TinyFarmCultures.Reward : 0);
    }

    public static VatStage Stage(VatBatch? batch, int day)
    {
        if (batch is null)
        {
            return VatStage.Empty;
        }
        return day >= Due(batch) ? VatStage.Ready : VatStage.Brewing;
    }

    public static Flavour Profile(VatBatch batch) => TinyFarmCultures.Blend(Recipes[(int)batch.Recipe].Basis,
        batch.Culture, batch.Style, batch.Grade, mature: false, craft: batch.Craft, vat: true);

    public static bool Matches(VatBatch batch) => Profile(batch).Meets(Recipes[(int)batch.Recipe].Goal);

    internal static bool ValidGrade(VatBatch batch) => batch.Recipe switch
    {
        Brew.Maize => Enum.IsDefined(batch.Grade),
        Brew.Grape or Brew.Cider or Brew.Pear => batch.Grade is ProduceGrade.Standard or ProduceGrade.Choice,
        _ => batch.Grade == ProduceGrade.Standard
    };

    public static int Award(VatBatch batch) => Matches(batch) ? 4 : 3;

    public static void AddOrders(List<TradeOffer> offers, TinyFarmState state, TradePage page)
    {
        if (state.Slice?.Brewery is not { } book || page is not (TradePage.Mill or TradePage.Tavern))
        {
            return;
        }
        bool mill = page == TradePage.Mill;
        int day = TinyFarmCommerce.Today(state);
        bool filled = (mill ? book.MillDay : book.TavernDay) == day;
        string keeper = mill ? "Ada" : "Bram";
        foreach (var row in Recipes)
        {
            if (row.Order is not TradeAction order || TinyFarmCommerce.Page(order) != page)
            {
                continue;
            }
            var intent = new TradeIntent(order, day, row.Drink.Id);
            offers.Add(new TradeOffer(intent, $"{keeper} / {row.Drink.Name}", row.Request + " One order per day.",
                row.Price, "Deliver bottle", [new(row.Drink.Id, 1)], Unavailable: filled ? "Delivered today. Return tomorrow." : null));
        }
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Brewery is not { } book)
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || book.Started < 1 || book.Started > (long)day * Capacity
            || book.Log is null || book.Log.Count > Pages || book.Experience < 0
            || book.MillDay > day || book.TavernDay > day || book.MillOrders < 0 || book.TavernOrders < 0
            || book.MillOrders > book.MillDay || book.TavernOrders > book.TavernDay
            || (book.MillOrders == 0) != (book.MillDay == 0) || (book.TavernOrders == 0) != (book.TavernDay == 0))
        {
            throw new InvalidDataException("Invalid brewhouse ledger.");
        }
        HashSet<int> seen = [];
        for (int i = 0; i < Capacity; i++)
        {
            if (book.Get(i) is { } batch)
            {
                Check(batch);
            }
        }
        int bottles = book.Started - seen.Count;
        if (book.Log.Count != Math.Min(bottles, Pages) || (long)book.MillOrders + book.TavernOrders > bottles)
        {
            throw new InvalidDataException("Invalid bottle count.");
        }
        int remaining = book.Experience;
        foreach (var note in book.Log)
        {
            if (note?.Batch is not { } batch || note.Bottled > day)
            {
                throw new InvalidDataException("Invalid brewing date.");
            }
            Check(batch);
            remaining -= Award(batch);
            int priorXP = remaining + (state.Slice?.Cellar?.Book?.Experience ?? 0)
                + (state.Slice?.Dairy?.Experience ?? 0);
            if (note.Bottled < Due(batch) || (int)batch.Style >= TinyFarmCultures.Level(priorXP))
            {
                throw new InvalidDataException("Impossible brewing history.");
            }
            day = note.Bottled;
        }
        int archived = bottles - book.Log.Count;
        if (remaining < 3L * archived || remaining > 4L * archived)
        {
            throw new InvalidDataException("Invalid brewing experience.");
        }

        void Check(VatBatch batch)
        {
            if (!TinyFarmGrand.ValidOrigin(state, batch) || !seen.Add(batch.Number) || batch.Number < 1 || batch.Number > book.Started
                || batch.Filled < 1 || batch.Filled > day || !Enum.IsDefined(batch.Recipe)
                || batch.Recipe >= Brew.Grape && !TinyFarmVine.Enabled(state)
                || !TinyFarmMaster.ValidCraft(state, batch.Culture, batch.Craft, true, batch.Filled)
                || !ValidGrade(batch)
                || !TinyFarmCultures.Allowed(state, batch.Culture, batch.Style))
            {
                throw new InvalidDataException("Invalid brew batch.");
            }
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveBrew(TinyFarmState state, ActorState actor, IntentEnvelope envelope, BrewIntent intent, Cask wood = Cask.None)
    {
        if (!actor.IsPlayer || definitions is null || !TinyFarmBrewing.Enabled(state)
            || intent.Day != TinyFarmCommerce.Today(state) || intent.Vat is < 0 or >= TinyFarmBrewing.Capacity
            || !Enum.IsDefined(intent.Recipe) || intent.Recipe >= Brew.Grape && !TinyFarmVine.Enabled(state)
            || !TinyFarmCultures.Allowed(state, intent.Culture, intent.Style))
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        if (state.CurrentScene != (wood == Cask.None ? TinyFarmBrewing.Room : TinyFarmVault.Room))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        var book = TinyFarmBrewing.Progress(state);
        var batch = book.Get(intent.Vat);
        var row = TinyFarmBrewing.Recipes[(int)intent.Recipe];
        ProductId product;
        int amount;
        if (intent.Action == BrewAction.Fill && batch is null && intent.Number == book.Started + 1)
        {
            if (row.Inputs.Any(input => state.ProductCount(actor.Id, input.Product) < input.Count))
            {
                return Rejected(envelope, IntentReason.MissingIngredient);
            }
            batch = TinyFarmBrewing.Plan(state, intent.Recipe, intent.Culture, intent.Style);
            foreach (var input in row.Inputs)
            {
                SetProductCount(state, actor.Id, input.Product, state.ProductCount(actor.Id, input.Product) - input.Count,
                    bestFirst: true);
            }
            book = book.Set(intent.Vat, batch) with { Started = batch.Number };
            product = row.Inputs[0].Product;
            amount = -1;
        }
        else if (intent.Action == BrewAction.Bottle && batch?.Number == intent.Number && batch.Recipe == intent.Recipe
            && TinyFarmBrewing.Stage(batch, intent.Day) == VatStage.Ready)
        {
            product = row.Drink.Id;
            amount = wood == Cask.None ? 1 : 0;
            if (wood == Cask.None && !CraftOutputFits(state, actor.Id, [], product, 1))
            {
                return Rejected(envelope, IntentReason.InventoryFull);
            }
            int tip = TinyFarmBrewing.Tip(batch);
            if (actor.Money > int.MaxValue - tip)
            {
                return Rejected(envelope, IntentReason.CellarUnavailable);
            }
            TinyFarmMaster.Complete(state, batch.Craft);
            var note = new BrewNote(batch, intent.Day);
            book = book.Set(intent.Vat, null) with
            {
                Experience = book.Experience + TinyFarmBrewing.Award(batch),
                Log = book.Log.Prepend(note).Take(TinyFarmBrewing.Pages).ToArray()
            };
            ReplaceActor(state, actor with { Money = actor.Money + tip });
            if (TinyFarmVault.Enabled(state))
            {
                var vault = TinyFarmVault.Progress(state);
                var wine = new Vintage(batch.Recipe, batch, intent.Vat, wood, intent.Day, Producer: actor.Id);
                if (wood == Cask.None)
                {
                    var bottle = new WineBottle(vault.Serial + 1, wine with { Sealed = intent.Day });
                    vault = vault with { Serial = bottle.Lot, Bottles = vault.Bottles.Append(bottle).ToArray() };
                }
                else
                {
                    vault = vault.Set(wood, wine);
                }
                state.Slice = state.Slice! with { Vault = vault with { Revision = vault.Revision + 1 } };
            }
            if (wood == Cask.None)
            {
                SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + 1);
            }
        }
        else
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        state.Slice = state.Slice! with { Brewery = book };
        return Accepted(envelope, new GameEvent(GameEventKind.CellarChanged, actor.Id,
            Product: product, Amount: amount, Day: intent.Day));
    }
}
