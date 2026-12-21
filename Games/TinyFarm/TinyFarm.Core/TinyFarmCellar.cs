using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public enum Pickle { Turnip, Radish, Carrot, Cabbage, Beans, Peppers }
public enum CrockStage { Empty, Working, Young, Mature }
public enum CellarAction { Pack, Lift }

public sealed record CellarIntent(CellarAction Action, int Vessel, Pickle Recipe, int Day, int Batch,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] JarCulture Culture = JarCulture.House,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] CellarStyle Style = CellarStyle.Classic,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SaveBest = false) : GameIntent;
public sealed record CrockBatch(int Number, Pickle Recipe, int Packed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] JarCulture Culture = JarCulture.House,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] CellarStyle Style = CellarStyle.Classic,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ProduceGrade Grade = ProduceGrade.Standard,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BatchCraft? Craft = null);
public sealed record CellarProgress(int Started = 0, CrockBatch? West = null, CrockBatch? Middle = null,
    CrockBatch? East = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CellarBook? Book = null)
{
    public CrockBatch? Get(int vessel) => vessel switch
    {
        0 => West,
        1 => Middle,
        2 => East,
        _ => throw new ArgumentOutOfRangeException(nameof(vessel))
    };

    public CellarProgress Set(int vessel, CrockBatch? batch) => vessel switch
    {
        0 => this with { West = batch },
        1 => this with { Middle = batch },
        2 => this with { East = batch },
        _ => throw new ArgumentOutOfRangeException(nameof(vessel))
    };
}

public sealed record PickleRecipe(string Name, IReadOnlyList<CookingRecipeInput> Inputs,
    int YoungDay, ItemDefinition Young, int MatureDay, ItemDefinition Mature,
    string FirstTaste, string Finish);

public static class TinyFarmCellar
{
    public const string Prefix = "tinyfarm-beneath-the-farmhouse-c1;";
    public static readonly SceneId Room = new("cellar");
    public const int Capacity = 3;
    public const int Row = 7;
    public static int Column(int vessel) => 3 + 4 * vessel;

    // The order also indexes the six jar illustrations. The young radish and bean
    // jars use the same products as the kitchen and farmhouse preserves.
    public static readonly IReadOnlyList<PickleRecipe> Recipes =
    [
        new("Turnip", [new(TinyFarmIds.Turnip, 1)],
            1, Jar("crisp-turnip", "Crisp Turnips", 10, 2, 6),
            3, Jar("cellar-turnip", "Amber Turnips", 14, 4, 9),
            "Pale as milk, with a snap you can hear from the stairs.",
            "The edges turn honey gold. Mara likes a slice on warm bread."),
        new("Radish", [new(new("radish"), 1)],
            1, Jar("pickled-radish", "Pickled Radish", 14, 2, 8),
            4, Jar("rose-radish", "Rose Radishes", 20, 4, 12),
            "A clean bite. A narrow ribbon of pink clings to each slice.",
            "Ruby right through. Ada saves the last spoonful for her lunch."),
        new("Carrot", [new(new("carrot"), 1)],
            2, Jar("carrot-curls", "Carrot Curls", 21, 3, 10),
            5, Jar("sunset-carrot", "Sunset Carrots", 28, 6, 14),
            "Thin curls with a little sweetness left in the middle.",
            "Tangy orange ribbons. Nell brings a fork of her own."),
        new("Cabbage", [new(new("cabbage"), 1)],
            3, Jar("spring-slaw", "Spring Slaw", 29, 5, 12),
            7, Jar("sauerkraut", "Sauerkraut", 39, 8, 16),
            "The leaves still rustle as you pile them into the jar.",
            "Soft gold and deeply sour. Bram serves it beside the mill pies."),
        new("Beans", [new(new("beans"), 2)],
            1, Jar("pickled-beans", "Pickled beans", 23, 5, 9),
            5, Jar("jade-beans", "Jade Beans", 33, 7, 15),
            "Bright and sharp. Ember Bay orders these for summer lunches.",
            "A mellow, savoury crunch. Elias packs them for long river walks."),
        new("Two peppers", [new(new("chili"), 1), new(TinyFarmKitchen.Pepper, 1)],
            2, Jar("pepper-rings", "Pepper Rings", 25, 4, 12),
            6, Jar("ember-pickle", "Ember Pickles", 37, 7, 17),
            "Sweet at first. Then a tiny spark at the back of the tongue.",
            "Red and gold in every bite. Sela calls it sunshine with teeth.")
    ];

    private static ItemDefinition Jar(string id, string name, int price, int health, int spirit) =>
        new(new ProductId(id), name, 0, price, new TinyFarmFoodEffect(health, spirit));

    public static bool Enabled(TinyFarmState state) => TinyFarmCultures.Enabled(state)
        || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool IsJar(ProductId item) =>
        Recipes.Any(row => row.Young.Id == item || row.Mature.Id == item);

    public static CellarProgress Progress(TinyFarmState state) => state.Slice?.Cellar ?? new CellarProgress();

    public static CrockStage Stage(CrockBatch? batch, int day)
    {
        if (batch is null)
        {
            return CrockStage.Empty;
        }
        var recipe = Recipes[(int)batch.Recipe];
        int age = day - batch.Packed;
        if (age >= TinyFarmCultures.MatureDay(batch))
        {
            return CrockStage.Mature;
        }
        return age >= recipe.YoungDay ? CrockStage.Young : CrockStage.Working;
    }

    public static ItemDefinition? Ready(CrockBatch batch, int day)
    {
        var recipe = Recipes[(int)batch.Recipe];
        return Stage(batch, day) switch
        {
            CrockStage.Young => recipe.Young,
            CrockStage.Mature => recipe.Mature,
            _ => null
        };
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Cellar is not { } cellar)
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || cellar.Started <= 0 || cellar.Started > (long)day * Capacity)
        {
            throw new InvalidDataException("Invalid farmhouse cellar ledger.");
        }
        HashSet<int> seen = [];
        for (int i = 0; i < Capacity; i++)
        {
            if (cellar.Get(i) is not { } batch)
            {
                continue;
            }
            if (!Enum.IsDefined(batch.Recipe) || batch.Packed <= 0 || batch.Packed > day
                || !TinyFarmMaster.ValidCraft(state, batch.Culture, batch.Craft, false, batch.Packed)
                || !TinyFarmCultures.Allowed(state, batch.Culture, batch.Style) || !Enum.IsDefined(batch.Grade)
                || !TinyFarmCultures.Enabled(state) && batch.Grade != ProduceGrade.Standard
                || batch.Number <= 0 || batch.Number > cellar.Started || !seen.Add(batch.Number))
            {
                throw new InvalidDataException($"Invalid cellar batch in crock {i + 1}.");
            }
        }
        TinyFarmCultures.Validate(state, cellar, seen, day);
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveCellar(TinyFarmState state, ActorState actor, IntentEnvelope envelope, CellarIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        if (!actor.IsPlayer || definitions is null || !TinyFarmCellar.Enabled(state) || day != intent.Day
            || intent.Vessel is < 0 or >= TinyFarmCellar.Capacity || !Enum.IsDefined(intent.Recipe)
            || !TinyFarmCultures.Allowed(state, intent.Culture, intent.Style))
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        if (state.CurrentScene != TinyFarmCellar.Room)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        var cellar = TinyFarmCellar.Progress(state);
        var batch = cellar.Get(intent.Vessel);
        ProductId product;
        int amount;
        if (intent.Action == CellarAction.Pack && batch is null && intent.Batch == cellar.Started + 1)
        {
            var recipe = TinyFarmCellar.Recipes[(int)intent.Recipe];
            if (recipe.Inputs.Any(input => state.ProductCount(actor.Id, input.Product) < input.Count))
            {
                return Rejected(envelope, IntentReason.MissingIngredient);
            }
            var grade = ProduceCounts.Grade(state, recipe, !intent.SaveBest);
            foreach (var input in recipe.Inputs)
            {
                SetProductCount(state, actor.Id, input.Product, state.ProductCount(actor.Id, input.Product) - input.Count,
                    bestFirst: !intent.SaveBest);
            }
            batch = new CrockBatch(intent.Batch, intent.Recipe, day, intent.Culture, intent.Style, grade,
                TinyFarmMaster.Capture(state, intent.Culture, false));
            cellar = cellar.Set(intent.Vessel, batch) with { Started = batch.Number };
            product = recipe.Inputs[0].Product;
            amount = -recipe.Inputs[0].Count;
        }
        else if (intent.Action == CellarAction.Lift && batch?.Number == intent.Batch && batch.Recipe == intent.Recipe
            && TinyFarmCellar.Ready(batch, day) is { } jar)
        {
            if (!CraftOutputFits(state, actor.Id, [], jar.Id, 1))
            {
                return Rejected(envelope, IntentReason.InventoryFull);
            }
            if (TinyFarmCultures.Enabled(state))
            {
                var note = TinyFarmCultures.Taste(batch, day);
                var book = cellar.Book ?? new CellarBook(0, []);
                if (actor.Money > int.MaxValue - note.Tip || book.Experience > int.MaxValue - note.XP)
                {
                    return Rejected(envelope, IntentReason.CellarUnavailable);
                }
                var pages = book.Notes.Prepend(note).Take(TinyFarmCultures.Pages).ToArray();
                cellar = cellar with { Book = new CellarBook(book.Experience + note.XP, pages) };
                ReplaceActor(state, actor with { Money = actor.Money + note.Tip });
            }
            TinyFarmMaster.Complete(state, batch.Craft);
            product = jar.Id;
            amount = 1;
            SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + 1);
            cellar = cellar.Set(intent.Vessel, null);
            // A New World preserve also qualifies for Amaru's trial. Leave any
            // separate overnight batch upstairs exactly where the player put it.
            if (batch.Recipe is Pickle.Beans or Pickle.Peppers && TinyFarmGold.Wave(state) >= 2)
            {
                var log = TinyFarmGold.Progress(state);
                if (log.FirstJar == 0)
                {
                    state.Slice = state.Slice! with { Gold = log with { FirstJar = day } };
                }
            }
        }
        else
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        state.Slice = state.Slice! with { Cellar = cellar };
        return Accepted(envelope, new GameEvent(GameEventKind.CellarChanged, actor.Id,
            Product: product, Amount: amount, Day: day));
    }
}
