namespace TinyFarm.Core;

public enum RootSite { Log, Oak, Birch }
public enum WoodlandFind { Chanterelle, Black, Ivory }
public sealed record DigIntent(RootSite Site, int Day, int Revision) : GameIntent;
public sealed record HuntLog(int Day, RootSite Site, WoodlandFind Find, int Trips, int Black, int Ivory);

public static class TinyFarmWoodland
{
    public const string Prefix = "tinyfarm-woodland-forager-l7;";
    public static readonly SceneId Wood = new("whisper-wood");
    public static readonly IReadOnlyList<ItemDefinition> Finds =
    [
        new(new("chanterelle"), "Chanterelle", 0, 5),
        new(new("black-truffle"), "Black truffle", 0, 13),
        new(new("ivory-truffle"), "Ivory truffle", 0, 37)
    ];

    public static bool Introduced(TinyFarmState state) => TinyFarmExchange.Known(state, TinyFarmExchange.Potato);

    public static string? Closed(TinyFarmState state)
    {
        var book = TinyFarmWool.Progress(state);
        if (book.Find(FibreKind.Pig) is not { Adult: true } pig)
        {
            return "Raise a piglet for three fed mornings, then bring your hog to the basket.";
        }
        if (book.Hunt?.Day == TinyFarmCommerce.Today(state))
        {
            return $"{pig.Name} has dug once today. Let the roots rest until tomorrow.";
        }
        if (pig.Meal is null)
        {
            return $"Fill the rack. {pig.Name} needs breakfast before an outing.";
        }
        if (state.Minute % 1440 >= 18 * 60)
        {
            return "The trail closes at 18:00. Come back after breakfast.";
        }
        return null;
    }

    public static GridPosition Position(RootSite site) => site switch
    {
        RootSite.Log => new(3, 6),
        RootSite.Oak => new(8, 4),
        RootSite.Birch => new(12, 6),
        _ => throw new ArgumentOutOfRangeException(nameof(site))
    };

    public static RootSite? Nearby(TinyFarmState state)
    {
        if (state.CurrentScene != Wood)
        {
            return null;
        }
        var player = state.ActorScene(TinyFarmIds.Player).WorldPosition;
        const int reach = ScenePosition.UnitsPerTile * 3 / 2;
        foreach (var site in Enum.GetValues<RootSite>())
        {
            if (player.SquaredDistance(ScenePosition.FromGrid(Position(site))) <= reach * reach)
            {
                return site;
            }
        }
        return null;
    }

    // A fixed scent map for the date. Going back through the gate or loading
    // a save must never reroll the patch or the weather window.
    public static RootSite Trail(int day) => (RootSite)((day + day / 4 + day / 9) % 3);

    public static bool Bloom(int day) =>
        day > 1 && TinyFarmCalendar.Rains(day - 1) && !TinyFarmCalendar.Rains(day);

    private static RootSite IvorySite(int day) =>
        (RootSite)(((int)Trail(day) + 1 + day % 2) % 3);

    public static WoodlandFind FindAt(WoolProgress book, int day, RootSite site)
    {
        if (site == Trail(day))
        {
            return WoodlandFind.Black;
        }
        var pig = book.Find(FibreKind.Pig)!;
        if (Bloom(day) && book.Brush && pig.Trust >= 5 && pig.Tended == day)
        {
            if (IvorySite(day) == site)
            {
                return WoodlandFind.Ivory;
            }
        }
        return WoodlandFind.Chanterelle;
    }

    public static string Clue(WoolProgress book, int day, RootSite site)
    {
        string name = book.Find(FibreKind.Pig)!.Name;
        return FindAt(book, day, site) switch
        {
            WoodlandFind.Black => $"{name} paws the soil. A deep, earthy scent.",
            WoodlandFind.Ivory => $"{name} whistles twice. Pale veins glint under the leaves!",
            _ => "Apricot scent. Golden frills peek out from the moss."
        };
    }

    public static void Validate(TinyFarmState state, WoolProgress book, int day)
    {
        var pig = book.Find(FibreKind.Pig);
        var elders = TinyFarmNursery.Book(state).Retired.Where(row => row.Animal.Home == AnimalHome.Pig).ToArray();
        if (book.Find(FibreKind.Alpaca) is not null && !Introduced(state)
            || book.Brush && pig is not { Gathered: > 0 } && !elders.Any(row => row.Animal.Output > 0)
            || state.CurrentScene == Wood && !TinyFarmWild.OnFoot(state) && pig is not { Adult: true, Meal: not null })
        {
            throw new InvalidDataException("Missing introduction, bristles or woodland companion.");
        }
        if (book.Hunt is not { } hunt)
        {
            return;
        }
        var previous = elders.FirstOrDefault(row => hunt.Day <= row.Moved);
        if (pig is null || previous is null && !pig.Adult || !Enum.IsDefined(hunt.Site) || !Enum.IsDefined(hunt.Find)
            || hunt.Day > day || hunt.Trips < 1 || hunt.Trips > hunt.Day - (long)(elders.FirstOrDefault()?.Animal.HomeDay ?? pig.HomeDay) - pig.Profile.Maturity + 1
            || hunt.Day < (previous?.Animal.HomeDay ?? pig.HomeDay) + pig.Profile.Maturity
            || hunt.Ivory < 0 || hunt.Black < 0 || (long)hunt.Ivory + hunt.Black > hunt.Trips
            || hunt.Ivory > 0 && (!book.Brush || pig.Trust < 5 && !elders.Any(row => row.Animal.Trust >= 5))
            || (hunt.Find == WoodlandFind.Black) != (hunt.Site == Trail(hunt.Day))
            || hunt.Find == WoodlandFind.Black && hunt.Black == 0
            || hunt.Find == WoodlandFind.Chanterelle && hunt.Ivory + hunt.Black == hunt.Trips
            || hunt.Find == WoodlandFind.Ivory && (hunt.Ivory == 0 || !Bloom(hunt.Day)
                || IvorySite(hunt.Day) != hunt.Site))
        {
            throw new InvalidDataException("Invalid woodland outing.");
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveDig(TinyFarmState state, ActorState actor, IntentEnvelope envelope, DigIntent intent)
    {
        if (!actor.IsPlayer || TinyFarmWild.OnFoot(state) || TinyFarmWoodland.Nearby(state) != intent.Site)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        var book = TinyFarmWool.Progress(state);
        if (!TinyFarmWool.Enabled(state) || intent.Day != TinyFarmCommerce.Today(state)
            || intent.Revision != book.Revision || TinyFarmWoodland.Closed(state) is not null)
        {
            return Rejected(envelope, IntentReason.WoolUnavailable);
        }
        var find = TinyFarmWoodland.FindAt(book, intent.Day, intent.Site);
        var product = TinyFarmWoodland.Finds[(int)find].Id;
        if (!CanAddProduct(state, actor.Id, product, 1))
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }
        var previous = book.Hunt;
        var log = new HuntLog(intent.Day, intent.Site, find, (previous?.Trips ?? 0) + 1,
            (previous?.Black ?? 0) + (find == WoodlandFind.Black ? 1 : 0),
            (previous?.Ivory ?? 0) + (find == WoodlandFind.Ivory ? 1 : 0));
        SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + 1);
        state.Slice = state.Slice! with { Wool = book with { Hunt = log, Revision = book.Revision + 1 } };
        Practice(state, actor.Id, 3);
        return Accepted(envelope, new GameEvent(GameEventKind.WoolChanged, actor.Id,
            Day: intent.Day, Product: product, Amount: 1));
    }
}
