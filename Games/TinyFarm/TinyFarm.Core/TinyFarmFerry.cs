namespace TinyFarm.Core;

public enum FerryAction { Inspect, Timber, Salvage, Provision, Ring, Exchange }
public enum LandingStage { Ruins, Crew, Beam, Framing, Supper, Decking, Bell, Open }
public enum RiverVisitor { Tavi, Zora }

public sealed record FerryIntent(FerryAction Action, int Day) : GameIntent;
public sealed record FerryProgress(int Found, bool Call = false, bool Chart = false,
    int Frame = 0, int Supper = 0, int Opened = 0, int Exchanged = 0, bool ToldNell = false);
public sealed record FerryOrder(ProductId Product, int Coins, int Salt);

public static class TinyFarmFerry
{
    public const string Prefix = "tinyfarm-last-ferry-e1;";
    public static readonly SceneId Landing = new("willow-landing");
    public static readonly ProductId Salt = new("rock-salt");
    public const int SalvagePrice = 6;
    public const int Wages = 8;
    public const int Interval = 3;
    public const int Arrival = 9 * 60;
    public const int Departure = 17 * 60;

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmExchange.Enabled(state)
        || state.Slice?.Fair is not null && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool AtPier(TinyFarmState state)
    {
        if (state.CurrentScene != Landing)
        {
            return false;
        }
        var tile = state.ActorScene(TinyFarmIds.Player).Position;
        return tile.X is >= 6 and <= 10 && tile.Y <= 7;
    }

    public static LandingStage Stage(TinyFarmState state)
    {
        var log = state.Slice?.Ferry;
        int today = TinyFarmCommerce.Today(state);
        if (log is null)
        {
            return LandingStage.Ruins;
        }
        if (!log.Call || !log.Chart)
        {
            return LandingStage.Crew;
        }
        if (log.Frame == 0)
        {
            return LandingStage.Beam;
        }
        if (log.Supper == 0)
        {
            return log.Frame == today ? LandingStage.Framing : LandingStage.Supper;
        }
        if (log.Opened == 0)
        {
            return log.Supper == today ? LandingStage.Decking : LandingStage.Bell;
        }
        return LandingStage.Open;
    }

    internal static void AskCrew(TinyFarmState state, ActorId speaker)
    {
        if (state.Slice?.Ferry is not FerryProgress log)
        {
            return;
        }
        if (speaker == TinyFarmFestival.Nell && log.Opened > 0 && !log.ToldNell)
        {
            state.Slice = state.Slice with { Ferry = log with { ToldNell = true } };
            return;
        }
        if (speaker == TinyFarmFestival.Nell && !log.Call)
        {
            state.Slice = state.Slice with { Ferry = log with { Call = true } };
        }
        if (speaker == TinyFarmIds.Elias && !log.Chart)
        {
            state.Slice = state.Slice with { Ferry = log with { Chart = true } };
        }
    }

    public static bool Daylight(TinyFarmState state) => state.Minute % 1440 is >= Arrival and < Departure;

    // Anchor the timetable to the first successful call. Missed visits never pause the rotation.
    public static int NextVisit(TinyFarmState state)
    {
        if (state.Slice?.Ferry is not { Opened: > 0 } log)
        {
            return 0;
        }
        int day = TinyFarmCommerce.Today(state);
        if (state.Minute % 1440 >= Departure)
        {
            day++;
        }
        int visits = (day - log.Opened + Interval - 1) / Interval;
        return log.Opened + visits * Interval;
    }

    public static RiverVisitor Passenger(int opened, int day) =>
        (day - opened) / Interval % 2 == 0 ? RiverVisitor.Tavi : RiverVisitor.Zora;

    public static RiverVisitor? Visitor(TinyFarmState state)
    {
        int day = TinyFarmCommerce.Today(state);
        if (NextVisit(state) != day || !Daylight(state))
        {
            return null;
        }
        return Passenger(state.Slice!.Ferry!.Opened, day);
    }

    public static FerryOrder Order(RiverVisitor visitor) => visitor == RiverVisitor.Tavi
        ? new FerryOrder(TinyFarmIds.Turnip, 8, 0)
        : new FerryOrder(TinyFarmCommerce.Flour, 7, 2);

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Ferry is not FerryProgress log)
        {
            return;
        }
        int today = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || log.Found < 1 || log.Found > today
            || log.Frame != 0 && (!log.Call || !log.Chart || log.Frame < log.Found || log.Frame > today)
            || log.Supper != 0 && (log.Frame == 0 || log.Supper <= log.Frame || log.Supper > today)
            || log.Opened != 0 && (log.Supper == 0 || log.Opened <= log.Supper || log.Opened > today)
            || log.ToldNell && log.Opened == 0
            || log.Exchanged != 0 && (log.Opened == 0 || log.Exchanged < log.Opened || log.Exchanged > today
                || (log.Exchanged - log.Opened) % Interval != 0))
        {
            throw new InvalidDataException("Invalid Willow Landing timeline.");
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveFerry(TinyFarmState state, ActorState actor, IntentEnvelope envelope, FerryIntent intent)
    {
        if (!actor.IsPlayer || !TinyFarmFerry.Enabled(state) || !TinyFarmFerry.AtPier(state))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        int day = TinyFarmCommerce.Today(state);
        if (intent.Day != day)
        {
            return Rejected(envelope, IntentReason.FerryUnavailable);
        }

        var log = state.Slice!.Ferry;
        ProductId? supply = null;
        int count = 1;
        int coins = 0;
        int salt = 0;
        var kind = GameEventKind.LandingChanged;
        switch (TinyFarmFerry.Stage(state), intent.Action)
        {
            case (LandingStage.Ruins, FerryAction.Inspect):
                log = new FerryProgress(day);
                break;
            case (LandingStage.Beam, FerryAction.Timber):
                supply = TinyFarmIds.Wood;
                log = log! with { Frame = day };
                break;
            case (LandingStage.Beam, FerryAction.Salvage):
                coins = -TinyFarmFerry.SalvagePrice;
                log = log! with { Frame = day };
                break;
            case (LandingStage.Supper, FerryAction.Provision):
                supply = TinyFarmIds.Turnip;
                count = 2;
                coins = -TinyFarmFerry.Wages;
                log = log! with { Supper = day };
                break;
            case (LandingStage.Bell, FerryAction.Ring) when TinyFarmFerry.Daylight(state):
                kind = GameEventKind.FerryCalled;
                log = log! with { Opened = day };
                break;
            case (LandingStage.Open, FerryAction.Exchange)
                when TinyFarmFerry.Visitor(state) is RiverVisitor visitor && log!.Exchanged != day:
                var order = TinyFarmFerry.Order(visitor);
                supply = order.Product;
                coins = order.Coins;
                salt = order.Salt;
                kind = GameEventKind.CargoExchanged;
                log = log with { Exchanged = day };
                break;
            default:
                return Rejected(envelope, IntentReason.FerryUnavailable);
        }

        if (actor.Money + (long)coins < 0)
        {
            return Rejected(envelope, IntentReason.InsufficientFunds);
        }
        if ((long)actor.Money + coins > int.MaxValue
            || salt > 0 && !CanAddProduct(state, actor.Id, TinyFarmFerry.Salt, salt))
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }
        if (supply is ProductId product)
        {
            int held = state.ProductCount(actor.Id, product);
            if (held < count)
            {
                return Rejected(envelope, IntentReason.MissingIngredient);
            }
            SetProductCount(state, actor.Id, product, held - count);
        }
        if (salt > 0)
        {
            int held = state.ProductCount(actor.Id, TinyFarmFerry.Salt);
            SetProductCount(state, actor.Id, TinyFarmFerry.Salt, held + salt);
        }
        ReplaceActor(state, actor with { Money = actor.Money + coins });
        state.Slice = state.Slice with { Ferry = log };
        return Accepted(envelope, new GameEvent(kind, actor.Id, Amount: coins, Product: supply, Day: day));
    }
}
