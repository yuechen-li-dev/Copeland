namespace TinyFarm.Core;

public enum JarCulture { House, Orchard, Mountain, Ember, Strait, Fern, Abbey, Farm }
public enum CellarStyle { Classic, Quick, Slow }

public readonly record struct Flavour(int Sweetness, int Acidity, int Body, int Aroma)
{
    public int[] Scores() => [Sweetness, Acidity, Body, Aroma];

    public bool Meets(Flavour goal) => Sweetness >= goal.Sweetness && Acidity >= goal.Acidity
        && Body >= goal.Body && Aroma >= goal.Aroma;
}

public sealed record Starter(string Name, string Keeper, string Letter, string Hint, int Days, Flavour Change);
public sealed record Tasting(CrockBatch Batch, int Lifted, Flavour Profile, int XP, int Tip);
public sealed record CellarBook(int Experience, IReadOnlyList<Tasting> Notes);

public static class TinyFarmCultures
{
    public const string Prefix = "tinyfarm-living-jar-c2;";
    public const int Pages = 24;
    public const int QuickAt = 4;
    public const int SlowAt = 10;
    public const int Reward = 3;

    public static bool Enabled(TinyFarmState state) => TinyFarmBrewing.Enabled(state)
        || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static readonly IReadOnlyList<Starter> Starters =
    [
        new("Willowmere House", "Bram", "I kept this one under the bar for years. You can taste the field in it.",
            "A welcome gift from Bram.", 0, default),
        new("Orchard Bloom", "Iona", "A petal fell into my mother's first jar. She swears it was a pear blossom.",
            "Restore Orchard Cottage for Iona.", 0, new(1, -1, 0, 2)),
        new("Mountain Hearth", "Amaru", "We ate these on the high road. One slice would carry you to the next bend.",
            "Exchange potato seeds with Amaru.", 1, new(1, 0, 2, 0)),
        new("Ember Bay", "Lale", "I take a sweet slice before the first bell. After that the cooks get the lot.",
            "Trade with Ember Bay or sign its charter.", 0, new(2, 0, -1, 1)),
        new("Blue Strait", "Oren", "The tide waits for nobody. This little bottle keeps pace.",
            "Trade with Blue Strait or sign its charter.", -1, new(0, 2, -1, 1)),
        new("Fern Isle", "Nima", "Open it by a window. For a minute the whole room smells of our green hills.",
            "Trade with Fern Isle or sign its charter.", 0, new(0, 1, 0, 2)),
        new("Abbey Reserve", "Nell", "I found the old sisters' jar in the wall. Leave it another dawn for the scent.",
            "Lift your first jar. Nell will send a bottle.", 1, new(-1, 0, 1, 2)),
        new("Farm culture", "Hearth House", "", "Found your line at the ice door.", 0, default)
    ];

    // Each row follows the recipe order. Zero means Bram has no preference on that axis.
    private static readonly (Flavour Young, Flavour Goal)[] Palates =
    [
        (new(2, 1, 2, 2), new(0, 0, 4, 4)),
        (new(2, 2, 1, 2), new(0, 3, 0, 3)),
        (new(3, 1, 2, 2), new(4, 0, 3, 0)),
        (new(1, 3, 2, 2), new(0, 5, 0, 3)),
        (new(2, 2, 3, 1), new(3, 0, 4, 0)),
        (new(3, 2, 1, 3), new(3, 0, 0, 5))
    ];

    public static Flavour Goal(Pickle recipe) => Palates[(int)recipe].Goal;

    public static int Experience(TinyFarmState state) =>
        (state.Slice?.Cellar?.Book?.Experience ?? 0) + (state.Slice?.Brewery?.Experience ?? 0)
        + (state.Slice?.Dairy?.Experience ?? 0);

    public static int Level(int xp) => xp switch
    {
        >= SlowAt => 3,
        >= QuickAt => 2,
        _ => 1
    };

    public static int Count(TinyFarmState state) => state.Slice?.Master?.Line is null ? Starters.Count - 1 : Starters.Count;

    public static bool Known(TinyFarmState state, JarCulture culture)
    {
        if (culture == JarCulture.House)
        {
            return true;
        }
        if (!Enabled(state))
        {
            return false;
        }
        var ports = TinyFarmFeast.Visitors(TinyFarmFeast.Invitations(state));
        return culture switch
        {
            JarCulture.Farm => state.Slice?.Master?.Line is not null,
            JarCulture.Orchard => TinyFarmLane.MovedIn(state, TinyFarmLane.Orchard),
            JarCulture.Mountain => TinyFarmExchange.Known(state, TinyFarmExchange.Potato),
            JarCulture.Ember => ports.Contains(HarbourRoute.Cooks),
            JarCulture.Strait => ports.Contains(HarbourRoute.Merchants),
            JarCulture.Fern => ports.Contains(HarbourRoute.Growers),
            JarCulture.Abbey => state.Slice?.Cellar?.Book?.Experience > 0,
            _ => false
        };
    }

    public static int MatureDay(CrockBatch batch)
    {
        var recipe = TinyFarmCellar.Recipes[(int)batch.Recipe];
        int days = recipe.MatureDay + DayAdjustment(batch.Culture, batch.Style);
        if (batch.Craft?.Specialist == true)
        {
            days--;
        }
        return Math.Max(recipe.YoungDay + 1, days);
    }

    public static int DayAdjustment(JarCulture culture, CellarStyle style)
    {
        int days = Starters[(int)culture].Days;
        if (style == CellarStyle.Quick)
        {
            days--;
        }
        if (style == CellarStyle.Slow)
        {
            days++;
        }
        return days;
    }

    public static Tasting Taste(CrockBatch batch, int day)
    {
        bool mature = TinyFarmCellar.Stage(batch, day) == CrockStage.Mature;
        var basis = Palates[(int)batch.Recipe].Young;
        var profile = Blend(basis, batch.Culture, batch.Style, batch.Grade, mature, batch.Craft);
        bool match = profile.Meets(Goal(batch.Recipe));
        int xp = mature ? 3 : 2;
        if (batch.Grade != ProduceGrade.Standard)
        {
            xp++;
        }
        if (match)
        {
            xp++;
        }
        int bonus = mature && batch.Craft?.Specialist == true ? 2 : 0;
        return new Tasting(batch, day, profile, xp, bonus + (match ? Reward : 0));
    }

    public static Flavour Blend(Flavour basis, JarCulture culture, CellarStyle style, ProduceGrade grade,
        bool mature, BatchCraft? craft = null, bool vat = false)
    {
        var starter = TinyFarmMaster.StarterFor(culture, craft).Change;
        int sweetness = basis.Sweetness + starter.Sweetness;
        int acidity = basis.Acidity + starter.Acidity;
        int body = basis.Body + starter.Body;
        int aroma = basis.Aroma + starter.Aroma;
        if (craft is not null && (vat ? craft.Specialist : craft.Improved))
        {
            body++;
        }
        if (mature)
        {
            sweetness--;
            acidity++;
            body++;
        }
        if (grade >= ProduceGrade.Choice)
        {
            aroma++;
        }
        if (grade == ProduceGrade.Prime)
        {
            sweetness++;
        }
        if (style == CellarStyle.Quick)
        {
            acidity++;
            body--;
        }
        if (style == CellarStyle.Slow)
        {
            sweetness++;
            aroma++;
        }

        return new Flavour(Math.Clamp(sweetness, 1, 5), Math.Clamp(acidity, 1, 5),
            Math.Clamp(body, 1, 5), Math.Clamp(aroma, 1, 5));
    }

    internal static bool Allowed(TinyFarmState state, JarCulture culture, CellarStyle style) =>
        Known(state, culture) && Enum.IsDefined(style) && (int)style < Level(Experience(state));

    internal static void Validate(TinyFarmState state, CellarProgress cellar, HashSet<int> seen, int day)
    {
        if (cellar.Book is not { } book)
        {
            return;
        }
        if (!Enabled(state) || book.Notes is null || book.Notes.Count is < 1 or > Pages
            || book.Experience <= 0 || book.Experience > 5L * (cellar.Started - seen.Count))
        {
            throw new InvalidDataException("Invalid cellar tasting journal.");
        }
        int remaining = book.Experience;
        foreach (var note in book.Notes)
        {
            if (note?.Batch is not { } batch || batch.Number < 1 || batch.Number > cellar.Started
                || !seen.Add(batch.Number) || batch.Packed <= 0 || note.Lifted > day
                || !Enum.IsDefined(batch.Recipe) || !Enum.IsDefined(batch.Grade)
                || !TinyFarmMaster.ValidCraft(state, batch.Culture, batch.Craft, false, batch.Packed)
                || !Allowed(state, batch.Culture, batch.Style)
                || TinyFarmCellar.Ready(batch, note.Lifted) is null || note != Taste(batch, note.Lifted))
            {
                throw new InvalidDataException("Invalid cellar tasting.");
            }
            remaining -= note.XP;
            day = note.Lifted;
            if (remaining < 0 || (int)batch.Style >= Level(remaining + (state.Slice?.Brewery?.Experience ?? 0)
                    + (state.Slice?.Dairy?.Experience ?? 0))
                || batch.Culture == JarCulture.Abbey && remaining == 0)
            {
                throw new InvalidDataException("Invalid cellar skill history.");
            }
        }
        if ((remaining != 0 && book.Notes.Count < Pages) || remaining > 5L * (cellar.Started - seen.Count))
        {
            throw new InvalidDataException("Invalid cellar experience.");
        }
    }
}
