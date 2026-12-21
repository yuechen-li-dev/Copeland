namespace TinyFarm.Core;

public enum LaneProject { Glasshouse, Market, Wheel, Post }

public sealed record RestoreCottageIntent(LaneProject Project, int Day) : GameIntent;
public sealed record CollectPacketIntent(int Day) : GameIntent;
public sealed record Restoration(LaneProject Project, int Started)
{
    public int Opens => Started + TinyFarmLane.BuildDays;
}

public sealed record LaneProgress(Restoration? Orchard = null, Restoration? Harbour = null, int PacketDay = 0);
public sealed record LaneHouse(ActorId Resident, string Name, string Role, SceneId Home, string Title,
    int Price, ProductId Supply, int Quantity, LaneProject First, LaneProject Second);

public static class TinyFarmLane
{
    public const string Prefix = "tinyfarm-east-lane-v6;";
    public const int BuildDays = 2;
    public static readonly LaneHouse Orchard = new(new("iona"), "Iona", "Seed keeper", new("orchard-cottage"),
        "Orchard Cottage", 10, TinyFarmIds.Turnip, 2, LaneProject.Glasshouse, LaneProject.Market);
    public static readonly LaneHouse Harbour = new(new("corin"), "Corin", "Shipwright", new("harbour-cottage"),
        "Harbour Cottage", 22, TinyFarmCommerce.Flour, 1, LaneProject.Wheel, LaneProject.Post);
    public static readonly IReadOnlyList<LaneHouse> Houses = [Orchard, Harbour];

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmFerry.Enabled(state)
        || state.Slice?.Fair is not null && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static LaneHouse House(LaneProject project) => project switch
    {
        LaneProject.Glasshouse or LaneProject.Market => Orchard,
        LaneProject.Wheel or LaneProject.Post => Harbour,
        _ => throw new ArgumentOutOfRangeException(nameof(project))
    };

    public static Restoration? Work(TinyFarmState state, LaneHouse house) =>
        house == Orchard ? state.Slice?.Lane?.Orchard : state.Slice?.Lane?.Harbour;

    public static bool Built(TinyFarmState state, LaneProject project, int? asOf = null)
    {
        var work = Work(state, House(project));
        return work?.Project == project && work.Opens <= (asOf ?? TinyFarmCommerce.Today(state));
    }

    public static bool MovedIn(TinyFarmState state, LaneHouse house) =>
        Work(state, house)?.Opens <= TinyFarmCommerce.Today(state);

    public static ProductId Packet(TinyFarmState state, TinyFarmDefinitions definitions)
    {
        var crops = TinyFarmExchange.LocalCrops(definitions);
        return crops[(TinyFarmCommerce.Today(state) - 1) % crops.Length].SeedItemId;
    }

    public static string Title(LaneProject project) => project switch
    {
        LaneProject.Glasshouse => "Seed glasshouse",
        LaneProject.Market => "Growers' stall",
        LaneProject.Wheel => "Second wheel",
        LaneProject.Post => "Village post",
        _ => throw new ArgumentOutOfRangeException(nameof(project))
    };

    public static string Benefit(LaneProject project) => project switch
    {
        LaneProject.Glasshouse => "Collect one free seed packet here each day. The variety changes at dawn.",
        LaneProject.Market => "Sela pays full base price in cash for all six crops. Shipping keeps the weekly premium.",
        LaneProject.Wheel => "Ada mills a sack in 30 minutes for 1c. You still get two bags of flour.",
        LaneProject.Post => "New commissions pay 3c extra. Accepted jobs keep the agreed price.",
        _ => throw new ArgumentOutOfRangeException(nameof(project))
    };

    public static void Validate(TinyFarmState state)
    {
        var lane = state.Slice?.Lane;
        if (lane is null && !Enabled(state))
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        if (!Enabled(state) || lane is not null && (lane.Orchard is null && lane.Harbour is null
            || lane.PacketDay < 0 || lane.PacketDay > day
            || lane.PacketDay != 0 && !Built(state, LaneProject.Glasshouse, lane.PacketDay)))
        {
            throw new InvalidDataException("Invalid East Lane project record.");
        }
        foreach (var house in Houses)
        {
            var work = Work(state, house);
            if (work is not null && (work.Started < 1 || work.Started > day
                || work.Project != house.First && work.Project != house.Second))
            {
                throw new InvalidDataException($"Invalid restoration at {house.Title}.");
            }
            bool arrived = MovedIn(state, house);
            var actor = state.Actors.SingleOrDefault(row => row.Id == house.Resident);
            if (arrived != (actor is not null) || actor is not null && actor.Agent?.Control != TinyFarmAgentControl.Schedule
                || !arrived && state.ActorScenes.Any(row => row.Scene == house.Home))
            {
                throw new InvalidDataException($"Household does not match the restoration at {house.Title}.");
            }
        }
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult RestoreCottage(TinyFarmState state, ActorState actor, IntentEnvelope envelope, RestoreCottageIntent intent)
    {
        if (!actor.IsPlayer || !TinyFarmLane.Enabled(state) || state.CurrentScene != TinyFarmSceneIds.Town)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        if (!Enum.IsDefined(intent.Project) || intent.Day != TinyFarmCommerce.Today(state))
        {
            return Rejected(envelope, IntentReason.ProjectUnavailable);
        }
        var house = TinyFarmLane.House(intent.Project);
        if (TinyFarmLane.Work(state, house) is not null)
        {
            return Rejected(envelope, IntentReason.ProjectUnavailable);
        }
        if (actor.Money < house.Price)
        {
            return Rejected(envelope, IntentReason.InsufficientFunds);
        }
        int count = state.ProductCount(actor.Id, house.Supply);
        if (count < house.Quantity)
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }

        var lane = state.Slice!.Lane ?? new LaneProgress();
        var work = new Restoration(intent.Project, intent.Day);
        lane = house == TinyFarmLane.Orchard ? lane with { Orchard = work } : lane with { Harbour = work };
        SetProductCount(state, actor.Id, house.Supply, count - house.Quantity);
        ReplaceActor(state, actor with { Money = actor.Money - house.Price });
        state.Slice = state.Slice with { Lane = lane };
        return Accepted(envelope, new GameEvent(GameEventKind.RestorationStarted, actor.Id, Amount: -house.Price,
            Product: house.Supply, Day: intent.Day));
    }

    private IntentResult CollectPacket(TinyFarmState state, ActorState actor, IntentEnvelope envelope, CollectPacketIntent intent)
    {
        if (!actor.IsPlayer || !TinyFarmLane.Enabled(state) || state.CurrentScene != TinyFarmSceneIds.Town)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        if (intent.Day != TinyFarmCommerce.Today(state) || !TinyFarmLane.Built(state, LaneProject.Glasshouse)
            || state.Slice!.Lane!.PacketDay == intent.Day)
        {
            return Rejected(envelope, IntentReason.ProjectUnavailable);
        }
        var packet = TinyFarmLane.Packet(state, definitions!);
        if (!CanAddProduct(state, actor.Id, packet, 1))
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }
        SetProductCount(state, actor.Id, packet, state.ProductCount(actor.Id, packet) + 1);
        state.Slice = state.Slice with { Lane = state.Slice.Lane with { PacketDay = intent.Day } };
        return Accepted(envelope, new GameEvent(GameEventKind.PacketCollected, actor.Id, Product: packet, Day: intent.Day));
    }

    private void WelcomeNeighbours(TinyFarmState state, int day, List<GameEvent> events)
    {
        if (state.Slice?.Lane is null)
        {
            return;
        }
        foreach (var house in TinyFarmLane.Houses)
        {
            if (TinyFarmLane.Work(state, house)?.Opens != day)
            {
                continue;
            }
            string station = TinyFarmCalendar.Date(day).Day == TinyFarmFair.ShowDay ? "fair" : "home";
            var stop = Scenes.GetAnchor(new SceneAnchorId($"{house.Resident.Value}.{station}"));
            var agent = new TinyFarmAgentState(house.Role.ToLowerInvariant().Replace(' ', '-'),
                TinyFarmAgentKind.Character, TinyFarmAgentControl.Schedule, new TinyFarmAgentHealth(12, 12),
                1, [], new TinyFarmEquipment(null, null), null, new TinyFarmAgentAppearance(TinyFarmAgentSprite.Gardener));
            var resident = new ActorState(house.Resident, house.Name, TinyFarmScenes.LocationForScene(stop.Scene),
                0, [], false, agent, TinyFarmRpgProfile.Starter(false));
            state.AddResident(resident, new ActorSceneState(resident.Id, stop.Scene, stop.Position, stop.Facing ?? ActorFacing.Down));
            events.Add(new GameEvent(GameEventKind.HouseholdArrived, resident.Id, Day: day));
        }
    }
}
