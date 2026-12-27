using System.Text.Json.Serialization;

namespace TinyFarm.Core;

public sealed record FieldEntry(ProductId Product, int First, int Last, int Gathered,
    ProduceGrade Best, ProduceGrade LastGrade = ProduceGrade.Standard, int Verified = 0, bool Legacy = false)
{
    [JsonIgnore]
    public bool Known => Verified > 0 || Legacy;
}

public sealed record FieldBook(int Met, IReadOnlyList<FieldEntry> Entries)
{
    [JsonIgnore]
    public int Identified => Entries.Count(e => e.Known && e.Gathered > 0);
    [JsonIgnore]
    public int Rank => Identified switch
    {
        12 => 4,
        >= 8 => 3,
        >= 4 => 2,
        >= 2 => 1,
        _ => 0
    };

    public FieldEntry? Find(ProductId id) => Entries.FirstOrDefault(e => e.Product == id);

    internal FieldBook Update(FieldEntry entry) => this with
    {
        Entries = Entries.Where(e => e.Product != entry.Product).Append(entry)
            .OrderBy(e => e.Product.Value, StringComparer.Ordinal).ToArray()
    };
}

public enum StudyAction { Meet, AskRowan, FirstMark, SecondMark }
public sealed record StudyIntent(StudyAction Action, ProductId? Specimen = null) : GameIntent;

public sealed record FieldNote(string Alias, string First, string Second, StudyAction Match, string Note);

public static class TinyFarmNaturalist
{
    public static readonly GridPosition Camp = new(7, 4);
    private static readonly FieldBook Empty = new(0, []);

    public static FieldBook Book(TinyFarmState state) => state.Slice?.Guide ?? Empty;

    public static bool NearRowan(TinyFarmState state)
    {
        if (state.CurrentScene != TinyFarmWild.Glade || !TinyFarmWild.Enabled(state))
        {
            return false;
        }
        const int reach = ScenePosition.UnitsPerTile * 3 / 2;
        return state.ActorScene(TinyFarmIds.Player).WorldPosition.SquaredDistance(
            ScenePosition.FromGrid(Camp)) <= reach * reach;
    }

    public static bool Wild(ProductId id) => TinyFarmWild.Patches.Any(p => p.Item.Id == id);

    public static bool Unknown(TinyFarmState state, ProductId id) =>
        TinyFarmWild.Enabled(state) && Wild(id) && Book(state).Find(id)?.Known != true;

    public static string Name(TinyFarmState state, ItemDefinition item) =>
        Unknown(state, item.Id) ? Notes(item.Id).Alias : item.Name;

    public static FieldNote Notes(ProductId id) => id.Value switch
    {
        "watercress" => new("River sprig", "Round leaflets", "Single blade", StudyAction.FirstMark,
            "I used to draw the whole river. Now I start with one round leaf and work outwards."),
        "wild-garlic" => new("Bank bloom", "Pink bells", "White stars", StudyAction.SecondMark,
            "Each little star has a stem of its own. Nell calls the whole bouquet a pocketful of bells."),
        "sorrel" => new("Bank leaf", "Arrow leaves", "Round leaves", StudyAction.FirstMark,
            "See the two points at the base? I used to put these on my maps wherever the river turned."),
        "fiddlehead" => new("Fern shoot", "Open fan", "Tight spiral", StudyAction.SecondMark,
            "A fiddle curled up in its case. Give it a week and the whole tune comes tumbling out."),
        "wild-strawberry" => new("Low berry", "Purple beads", "Red fruit", StudyAction.SecondMark,
            "Mara once marked this clearing with a red thread. By June the fruit had tied a hundred more."),
        "blackberry" => new("Briar fruit", "Dark clusters", "Smooth fruit", StudyAction.FirstMark,
            "Little beads of ink. I wrote my first map in their juice. By winter I had a blank page."),
        "elderflower" => new("Pale spray", "Cream clusters", "Purple spikes", StudyAction.FirstMark,
            "Hold the spray up against the sky. There is a whole summer constellation in there."),
        "wild-thyme" => new("Glade herb", "Large bells", "Tiny violet blooms", StudyAction.SecondMark,
            "The sun warms the low stems first. Bram says the scent follows me all the way to his kitchen."),
        "porcini" => new("Oak cap", "Pitted cone", "Broad brown dome", StudyAction.SecondMark,
            "Look at that great stout stem. In summer I sketch these in the rain before the heat returns."),
        "oyster-mushroom" => new("Log fungus", "Layered fans", "Round button", StudyAction.FirstMark,
            "A flight of little stairs on a fallen log. Once I followed them up to a sleeping wren."),
        "morel" => new("Spring cap", "Smooth dome", "Honeycomb pits", StudyAction.SecondMark,
            "I tried counting those little windows once. The spring shower ended before I did."),
        "hazelnut" => new("Husked seed", "Fringed husk", "Bare cone", StudyAction.FirstMark,
            "Even in the thaw a nut keeps its frilled collar. The squirrels leave us precious few to draw."),
        _ => throw new ArgumentOutOfRangeException(nameof(id))
    };

    public static ProduceGrade Quality(FieldBook book, WildGrowth growth)
    {
        if (growth.Pressure > 0 || growth.Yield == 0 || book.Rank == 0)
        {
            return ProduceGrade.Standard;
        }
        if (book.Rank == 4 || book.Rank >= 3 && growth.Stage == WildStage.Flush)
        {
            return ProduceGrade.Prime;
        }
        return ProduceGrade.Choice;
    }

    internal static ProduceCounts Record(TinyFarmState state, WildPatch patch, WildGrowth growth)
    {
        var book = Book(state);
        int day = TinyFarmCalendar.FarmDay(state.Minute);
        var grade = Quality(book, growth);
        var id = patch.Item.Id;
        var old = book.Find(id) ?? new FieldEntry(id, day, day, 0, grade);
        var entry = old with
        {
            First = old.First == 0 ? day : old.First,
            Last = day,
            LastGrade = grade,
            Gathered = old.Gathered + growth.Yield,
            Best = grade > old.Best ? grade : old.Best
        };
        state.Slice = state.Slice! with { Guide = book.Update(entry) };
        return grade switch
        {
            ProduceGrade.Prime => new ProduceCounts(0, growth.Yield),
            ProduceGrade.Choice => new ProduceCounts(growth.Yield, 0),
            _ => default
        };
    }

    public static void CarryForward(TinyFarmState state)
    {
        if (!TinyFarmWild.Enabled(state) || state.Slice is null)
        {
            return;
        }
        var entries = state.InventoryStacks.Select(stack => stack.Product).Where(Wild).Distinct()
            .OrderBy(id => id.Value, StringComparer.Ordinal)
            .Select(id => new FieldEntry(id, 0, 0, 0, ProduceGrade.Standard, Legacy: true)).ToArray();
        if (entries.Length > 0)
        {
            state.Slice = state.Slice with { Guide = new FieldBook(0, entries) };
        }
    }

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Guide is not { } book)
        {
            return;
        }
        int day = TinyFarmCalendar.FarmDay(state.Minute);
        if (!TinyFarmWild.Enabled(state) || book.Met < 0 || book.Met > day
            || book.Entries is null || book.Entries.Any(e => e is null)
            || book.Entries.DistinctBy(e => e.Product).Count() != book.Entries.Count)
        {
            throw new InvalidDataException("Invalid field guide.");
        }
        foreach (var entry in book.Entries)
        {
            if (!Wild(entry.Product) || !Enum.IsDefined(entry.Best) || !Enum.IsDefined(entry.LastGrade)
                || entry.LastGrade > entry.Best || entry.First == entry.Last && entry.LastGrade != entry.Best
                || entry.Last > day || entry.First < 0 || entry.Last < entry.First
                || entry.Gathered < 0 || entry.Gathered > (entry.Last - entry.First + 1) * 2
                || entry.Gathered == 0 && (!entry.Legacy || entry.Last != 0 || entry.Best != ProduceGrade.Standard)
                || entry.Gathered > 0 && entry.First == 0
                || entry.Verified < 0 || entry.Verified > day
                || entry.Verified > 0 && (entry.Legacy || book.Met == 0 || entry.Verified < Math.Max(entry.First, book.Met)))
            {
                throw new InvalidDataException("Invalid specimen record.");
            }
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveStudy(TinyFarmState state, ActorState actor, IntentEnvelope envelope, StudyIntent intent)
    {
        if (!actor.IsPlayer || !TinyFarmWild.Enabled(state) || state.Slice is null
            || !Enum.IsDefined(intent.Action) || !TinyFarmSupper.IsRequested(state))
        {
            return Rejected(envelope, IntentReason.StudyUnavailable);
        }
        var book = TinyFarmNaturalist.Book(state);
        int day = TinyFarmCalendar.FarmDay(state.Minute);
        if ((intent.Action is StudyAction.Meet or StudyAction.AskRowan) && !TinyFarmNaturalist.NearRowan(state))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        if (intent.Action == StudyAction.Meet)
        {
            if (book.Met != 0 || intent.Specimen is not null)
            {
                return Rejected(envelope, IntentReason.StudyUnavailable);
            }
            book = book with { Met = day };
        }
        else
        {
            if (book.Met == 0 || intent.Specimen is not ProductId id
                || book.Find(id) is not { Known: false } entry)
            {
                return Rejected(envelope, IntentReason.StudyUnavailable);
            }
            if (intent.Action != StudyAction.AskRowan)
            {
                if (book.Rank < 2)
                {
                    return Rejected(envelope, IntentReason.StudyUnavailable);
                }
                if (intent.Action != TinyFarmNaturalist.Notes(id).Match)
                {
                    return Rejected(envelope, IntentReason.MarkMismatch);
                }
            }
            book = book.Update(entry with { Verified = day });
        }
        state.Slice = state.Slice with { Guide = book };
        return Accepted(envelope, new GameEvent(GameEventKind.FieldGuideChanged, actor.Id,
            Day: day, Product: intent.Specimen, Amount: book.Identified));
    }
}
