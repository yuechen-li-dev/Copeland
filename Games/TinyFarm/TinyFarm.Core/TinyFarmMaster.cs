using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public enum CellarTrade { None, Pickler, Brewer, Vintner }
public enum CellarTool { Weights, Coil, Bath }
public enum CultureTrait { None, Sweetness, Acidity, Body, Aroma }
public enum MasterAction { Found, Train, Install, Specialize, Chill, Collect }

public sealed record MasterIntent(MasterAction Action, int Day, int Revision, int Choice = 0,
    int VaultRevision = 0) : GameIntent;

public sealed record HouseLine(int Root, CultureTrait First = CultureTrait.None,
    CultureTrait Second = CultureTrait.None, CultureTrait Third = CultureTrait.None)
{
    [JsonIgnore]
    public int Generation => Traits().Count(trait => trait != CultureTrait.None);

    public CultureTrait[] Traits() => [First, Second, Third];

    public HouseLine Train(CultureTrait trait) => Generation switch
    {
        0 => this with { First = trait },
        1 => this with { Second = trait },
        2 => this with { Third = trait },
        _ => throw new InvalidOperationException("Fully developed house culture.")
    };

    public Flavour Change()
    {
        var basis = TinyFarmMaster.Roots[Root].Change;
        return new Flavour(basis.Sweetness + Bonus(CultureTrait.Sweetness),
            basis.Acidity + Bonus(CultureTrait.Acidity), basis.Body + Bonus(CultureTrait.Body),
            basis.Aroma + Bonus(CultureTrait.Aroma));

        int Bonus(CultureTrait trait) => Traits().Contains(trait) ? 1 : 0;
    }
}

// Sealed batches carry a snapshot. Learning a trait or changing trades
// never moves an old due date or rewrites the tasting log.
public sealed record BatchCraft(HouseLine? Line, bool Improved, bool Specialist);
public sealed record ColdFinish(int Started, bool Specialist)
{
    [JsonIgnore]
    public int Due => Started + (Specialist ? 3 : 6);
    [JsonIgnore]
    public int Premium => Specialist ? 10 : 7;
}

public sealed record MasterProgress(int Revision = 0, HouseLine? Line = null, int Batches = 0,
    int Weights = 0, int Coil = 0, int Bath = 0, CellarTrade Trade = CellarTrade.None, int Chosen = 0,
    ColdFinish? Cooling = null)
{
    public int Installed(CellarTool tool) => tool switch
    {
        CellarTool.Weights => Weights,
        CellarTool.Coil => Coil,
        CellarTool.Bath => Bath,
        _ => throw new ArgumentOutOfRangeException(nameof(tool))
    };
}

public sealed record MasterOption(string Name, string Detail, int Fee, int Experience);

public static class TinyFarmMaster
{
    public const string Prefix = "tinyfarm-cellarmaster-c6;";
    public static readonly SceneId Room = new("cool-chamber");
    public const int FoundXP = 2;
    public const int TradeXP = 10;
    public const int ReviewDays = 7;
    public const int Retrain = 8;
    public static readonly int[] Thresholds = [2, 5, 9];

    public static readonly IReadOnlyList<Starter> Roots =
    [
        new("Goldfinch", "Hearth House", "A kernel of wheat beneath the knot. Sweetness +1.", "", 0, new(1, 0, 0, 0)),
        new("Briar Rose", "Hearth House", "The scent of the orchard after rain. Aroma +1.", "", 0, new(0, 0, 0, 1)),
        new("Green Glass", "Hearth House", "Sharp as the first apple of autumn. Acidity +1.", "", 0, new(0, 1, 0, 0))
    ];

    public static readonly IReadOnlyList<MasterOption> Tools =
    [
        new("Stone weights", "Keep vegetables under brine. New crocks gain one body.", 10, 2),
        new("Copper coil", "Steady the kettle. New vats finish one dawn sooner, with a minimum of two.", 18, 4),
        new("Ice bath", "Finish one single bottle at a time. Six dawns give +1 aroma and +7c.", 30, 10)
    ];

    public static readonly IReadOnlyList<string> Trades =
    [
        "Choose a trade.",
        "New crocks mature one dawn sooner. Earn 2c per mature jar. The young stage always remains.",
        "New vats gain one body. Earn 2c on finishing a vat, including transfers to wood.",
        "Finish a bottle on ice in three dawns for +1 aroma and +10c. Requires the ice bath."
    ];

    public static bool Enabled(TinyFarmState state) => TinyFarmCircle.Enabled(state)
        || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static MasterProgress Progress(TinyFarmState state) => state.Slice?.Master ?? new MasterProgress();

    public static JarCulture DefaultStarter(TinyFarmState state) =>
        state.Slice?.Master?.Line is null ? JarCulture.House : JarCulture.Farm;

    public static BatchCraft? Capture(TinyFarmState state, JarCulture culture, bool vat)
    {
        var book = Progress(state);
        var line = culture == JarCulture.Farm ? book.Line : null;
        bool upgraded = (vat ? book.Coil : book.Weights) > 0;
        bool specialist = book.Trade == (vat ? CellarTrade.Brewer : CellarTrade.Pickler);
        if (line is null && !upgraded && !specialist)
        {
            return null;
        }
        return new BatchCraft(line, upgraded, specialist);
    }

    public static Starter StarterFor(JarCulture culture, BatchCraft? craft)
    {
        if (craft?.Line is not { } line)
        {
            return TinyFarmCultures.Starters[(int)culture];
        }
        var root = Roots[line.Root];
        return root with { Name = $"{root.Name} G{line.Generation + 1}", Change = line.Change() };
    }

    public static int Next(HouseLine line) => line.Generation == Thresholds.Length ? 0 : Thresholds[line.Generation];

    internal static void Complete(TinyFarmState state, BatchCraft? craft)
    {
        if (craft?.Line is null)
        {
            return;
        }
        var book = Progress(state);
        state.Slice = state.Slice! with { Master = book with { Batches = book.Batches + 1, Revision = book.Revision + 1 } };
    }

    public static bool CanTrain(MasterProgress book, CultureTrait trait) =>
        book.Line is { } line && Next(line) > 0 && book.Batches >= Next(line)
        && trait != CultureTrait.None && Enum.IsDefined(trait) && !line.Traits().Contains(trait);

    public static bool CanChoose(MasterProgress book, CellarTrade trade, int day) =>
        trade != CellarTrade.None && Enum.IsDefined(trade) && book.Trade != trade
        && (trade != CellarTrade.Vintner || book.Bath > 0)
        && (book.Chosen == 0 || day >= book.Chosen + ReviewDays);

    public static bool Eligible(WineBottle bottle) => bottle.Store == BottleStore.Bag
        && bottle.Second is null && bottle.First.Cold is null;

    public static void Validate(TinyFarmState state)
    {
        int day = TinyFarmCommerce.Today(state);
        int xp = TinyFarmCultures.Experience(state);
        int cold = state.Slice?.Vault?.Count(BottleStore.Cold) ?? 0;
        if (state.Slice?.Master is not { } book)
        {
            if (cold > 0)
            {
                throw new InvalidDataException("Missing cool chamber ledger.");
            }
            return;
        }
        var cellar = TinyFarmCellar.Progress(state);
        var brewery = TinyFarmBrewing.Progress(state);
        int completed = cellar.Started + brewery.Started
            - Enumerable.Range(0, TinyFarmCellar.Capacity).Count(i => cellar.Get(i) is not null)
            - Enumerable.Range(0, TinyFarmBrewing.Capacity).Count(i => brewery.Get(i) is not null);
        var tastings = cellar.Book?.Notes ?? [];
        int recent = tastings.Count(note => note.Batch.Culture == JarCulture.Farm)
            + brewery.Log.Count(note => note.Batch.Culture == JarCulture.Farm);
        int unrecorded = completed - tastings.Count - brewery.Log.Count;
        if (!Enabled(state) || book.Revision is < 1 or int.MaxValue
            || book.Batches < recent || book.Batches > recent + unrecorded || book.Batches > xp / 2
            || book.Line is null && book.Batches != 0 || !Enum.IsDefined(book.Trade)
            || book.Chosen < 0 || book.Chosen > day || (book.Chosen == 0) != (book.Trade == CellarTrade.None)
            || book.Chosen > 0 && xp < TradeXP
            || book.Trade == CellarTrade.Vintner && (book.Bath == 0 || book.Chosen < book.Bath)
            || cold != (book.Cooling is null ? 0 : 1))
        {
            throw new InvalidDataException("Invalid cellar workshop.");
        }
        if (book.Line is { } line)
        {
            var learned = new HouseLine(line.Root);
            if (line.Root < 0 || line.Root >= Roots.Count || xp < FoundXP)
            {
                throw new InvalidDataException("Invalid house starter.");
            }
            foreach (var trait in line.Traits())
            {
                if (trait != CultureTrait.None)
                {
                    if (!CanTrain(book with { Line = learned }, trait))
                    {
                        throw new InvalidDataException("Invalid house trait.");
                    }
                    learned = learned.Train(trait);
                }
            }
            if (learned != line)
            {
                throw new InvalidDataException("House traits out of sequence.");
            }
        }
        foreach (var tool in Enum.GetValues<CellarTool>())
        {
            int installed = book.Installed(tool);
            if (installed < 0 || installed > day || installed != 0 && xp < Tools[(int)tool].Experience)
            {
                throw new InvalidDataException("Invalid cellar equipment.");
            }
        }
    }

    public static bool ValidCraft(TinyFarmState state, JarCulture culture, BatchCraft? craft, bool vat, int day)
    {
        if (craft is null)
        {
            return culture != JarCulture.Farm;
        }
        var book = Progress(state);
        int installed = vat ? book.Coil : book.Weights;
        if (!Enabled(state) || (craft.Line is not null) != (culture == JarCulture.Farm)
            || craft.Improved && (installed == 0 || installed > day)
            || craft.Specialist && book.Chosen == 0)
        {
            return false;
        }
        if (craft.Line is not { } line)
        {
            return true;
        }
        if (book.Line is not { } current || line.Root != current.Root || line.Root < 0 || line.Root >= Roots.Count)
        {
            return false;
        }
        var past = new HouseLine(current.Root);
        foreach (var trait in current.Traits().Take(line.Generation))
        {
            past = past.Train(trait);
        }
        return past == line;
    }
}
