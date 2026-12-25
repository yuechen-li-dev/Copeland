using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public enum DairyCulture { Hearth, Brook }
public enum DairyRecipe { Yogurt, Butter, Curd }
public enum DairyAction { Set, Collect, Press, Cut }

public sealed record MilkOrigin(string Name, DairyKind Kind, int Produced, string Diet, bool Rich);
public sealed record MilkChoice(MilkOrigin? Source, int Count);
public sealed record DairyIntent(DairyAction Action, int Day, int Revision, int Slot,
    DairyRecipe Recipe = DairyRecipe.Yogurt, DairyCulture Culture = DairyCulture.Hearth, MilkOrigin? Source = null) : GameIntent;

public sealed record DairyBatch(int Number, DairyRecipe Recipe, DairyCulture Culture, int Generation,
    MilkOrigin? Source, int Started, int Pressed = 0)
{
    [JsonIgnore]
    public int Due => Started + TinyFarmDairy.Duration(Recipe, Culture, Generation);

    public int Age(int day) => Pressed == 0 ? 0 : day - Pressed;

    public ProductId Product(int day)
    {
        if (Pressed > 0)
        {
            return TinyFarmDairy.Wheel(Age(day)).Id;
        }
        return Recipe switch
        {
            DairyRecipe.Butter => new("butter"),
            DairyRecipe.Curd => new("cheese"),
            _ => TinyFarmDairy.Yogurt.Id
        };
    }

    public string Tasting(int day)
    {
        if (Pressed > 0)
        {
            return Age(day) switch
            {
                >= 112 => "It breaks into amber flakes. A little salt, then toasted hazelnuts.",
                >= 28 => "A thin russet rind. The paste smells of warm bread and walnuts.",
                >= 7 => "A springy slice with a mild, buttery finish.",
                _ => "The curds knit under the screw. Give the rind a week to form."
            };
        }
        return (Recipe, Culture) switch
        {
            (DairyRecipe.Yogurt, DairyCulture.Hearth) => "The spoon stands straight up. A soft tang under a cap of cream.",
            (DairyRecipe.Yogurt, _) => "A cool, sharp spoonful. Especially good with orchard fruit.",
            (DairyRecipe.Butter, DairyCulture.Brook) => "A clean snap under the knife, with a scent of sweet hay.",
            (DairyRecipe.Butter, _) => "Golden curls melt into the first slice of hot bread.",
            (DairyRecipe.Curd, DairyCulture.Brook) => "A bright, crumbly curd. Try it warm with a few thyme leaves.",
            _ => "Silky curds, soft enough to spread on the heel of a loaf."
        };
    }
}

public sealed record DairyNote(DairyBatch Batch, int Finished)
{
    [JsonIgnore]
    public ProductId Product => Batch.Product(Finished);
    [JsonIgnore]
    public int Bonus => Batch.Source?.Rich == true ? 2 : 0;
}

// Labels are attached to real stack units. Purchased and pre-C9 milk occupies
// the unlabelled remainder. A note stays in the journal after its food is gone.
public sealed record DairyLabel(ActorId Owner, MilkOrigin? Milk, DairyNote? Note = null)
{
    [JsonIgnore]
    public ProductId Product => Note?.Product ?? TinyFarmBarn.Milk;
}

public sealed record DairyProgress(int Revision, int Started, int Hearth, int Brook,
    IReadOnlyList<DairyLabel> Labels, IReadOnlyList<DairyNote> Journal,
    DairyBatch? Left = null, DairyBatch? Right = null, DairyBatch? Upper = null, DairyBatch? Lower = null)
{
    public DairyBatch? Pot(int slot) => slot == 0 ? Left : Right;
    public DairyBatch? Shelf(int slot) => slot == 0 ? Upper : Lower;

    public DairyProgress SetPot(int slot, DairyBatch? batch) =>
        slot == 0 ? this with { Left = batch } : this with { Right = batch };

    public DairyProgress SetShelf(int slot, DairyBatch? batch) =>
        slot == 0 ? this with { Upper = batch } : this with { Lower = batch };

    public int Generation(DairyCulture culture) => 1 + (culture == DairyCulture.Hearth ? Hearth : Brook);
    [JsonIgnore]
    public int Experience => 2 * (Hearth + Brook);
}

public static partial class TinyFarmDairy
{
    public const string Prefix = "tinyfarm-milk-and-rennet-c9;";
    public const int Pages = 12;
    public static readonly ItemDefinition Yogurt = new(new("yogurt"), "Yogurt", 0, 7, new(5, 9));
    public static readonly ItemDefinition Young = new(new("young-wheel"), "Young wheel", 0, 21, new(9, 16));
    public static readonly ItemDefinition Aged = new(new("aged-wheel"), "Autumn gold", 0, 38, new(14, 24));
    public static readonly ItemDefinition Reserve = new(new("reserve-wheel"), "Yearling reserve", 0, 74, new(20, 36));

    public static bool Enabled(TinyFarmState state) => TinyFarmWool.Enabled(state) || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool Tracks(ProductId product) => product.Value is
        "milk" or "yogurt" or "butter" or "cheese" or "young-wheel" or "aged-wheel" or "reserve-wheel";

    public static DairyProgress Progress(TinyFarmState state) => state.Slice?.Dairy ?? new(0, 0, 0, 0, [], []);

    public static string Stamp(int day)
    {
        var date = TinyFarmCalendar.Date(day);
        return $"{date} Y{date.Year}";
    }

    public static ItemDefinition Wheel(int age) => age switch
    {
        >= TinyFarmCalendar.YearLength => Reserve,
        >= TinyFarmCalendar.SeasonLength => Aged,
        _ => Young
    };

    public static int Duration(DairyRecipe recipe, DairyCulture culture, int generation) => recipe switch
    {
        DairyRecipe.Yogurt when culture == DairyCulture.Hearth => 1,
        DairyRecipe.Butter when culture == DairyCulture.Brook => 1,
        DairyRecipe.Curd when generation >= 3 => 1,
        _ => 2
    };

    public static int Bottles(DairyRecipe recipe) => recipe == DairyRecipe.Curd ? 2 : 1;

    public static MilkChoice[] Choices(TinyFarmState state)
    {
        var bottles = Progress(state).Labels.Where(row => row.Owner == TinyFarmIds.Player && row.Milk is not null);
        var result = bottles.GroupBy(row => row.Milk)
            .Select(group => new MilkChoice(group.Key, group.Count()))
            .OrderByDescending(choice => choice.Source!.Produced).ToList();
        int plain = state.ProductCount(TinyFarmIds.Player, TinyFarmBarn.Milk) - result.Sum(row => row.Count);
        if (plain > 0)
        {
            result.Add(new MilkChoice(null, plain));
        }
        return result.ToArray();
    }

    public static string? Blocked(TinyFarmState state, DairyIntent intent)
    {
        var book = Progress(state);
        if (!Enabled(state) || intent.Day != TinyFarmCommerce.Today(state) || intent.Revision != book.Revision
            || intent.Slot is < 0 or > 1 || !Enum.IsDefined(intent.Recipe) || !Enum.IsDefined(intent.Culture))
        {
            return "Check the dairy book again.";
        }
        if (state.CurrentScene != TinyFarmCellar.Room)
        {
            return "Read only. Use the hatch on the right of the farmhouse to work in the cellar.";
        }
        var pot = book.Pot(intent.Slot);
        if (intent.Action == DairyAction.Set && pot is null)
        {
            int count = Choices(state).FirstOrDefault(choice => choice.Source == intent.Source)?.Count ?? 0;
            if (count < Bottles(intent.Recipe))
            {
                return intent.Recipe == DairyRecipe.Curd
                    ? "Use two bottles from one milking. Brush a goat before milking for a pair."
                    : "Bring milk from the barn or buy a bottle from Hilda.";
            }
            return null;
        }
        if (intent.Action == DairyAction.Cut && book.Shelf(intent.Slot) is { } wheel)
        {
            return wheel.Age(intent.Day) < 7 ? $"First cut on {Stamp(wheel.Pressed + 7)}." : null;
        }
        if (pot is not null && intent.Action is DairyAction.Collect or DairyAction.Press)
        {
            if (intent.Day < pot.Due)
            {
                return $"Still setting. Ready on {Stamp(pot.Due)}.";
            }
            if (intent.Action == DairyAction.Collect)
            {
                return null;
            }
            if (pot.Recipe != DairyRecipe.Curd)
            {
                return "Only rennet curds go into the press.";
            }
            if (book.Upper?.Pressed == intent.Day || book.Lower?.Pressed == intent.Day)
            {
                return "The press is occupied until dawn.";
            }
            return book.Upper is not null && book.Lower is not null ? "Cut a wheel to free a shelf." : null;
        }
        return "That station is empty or already in use.";
    }
}
