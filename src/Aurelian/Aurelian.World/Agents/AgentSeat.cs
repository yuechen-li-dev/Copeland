namespace Aurelian.World.Agents;

public enum ControllerKind { Human, Dominatus, LanguageModel, Replay }

public enum IntentDelivery { LatestInput, OrderedCommand }

public enum Admission { Admitted, WrongOwner, WrongSeat, StaleObservation, Duplicate, Gap, Invalid }

public readonly record struct SeatLease(string ActorId, long Generation);
public readonly record struct AgentObservation<T>(SeatLease Seat, long Tick, T View);
public readonly record struct AgentRequest<T>(SeatLease Seat, long ObservedTick, long Sequence, T Intent);

/// <summary>
/// Single-writer gate at the simulation boundary. The host authenticates the caller and supplies
/// the delivery class and freshness budget from the game's action schema. Only the game resolves intents.
/// Keep one seat for the lifetime of an actor ID within a world session, including disconnects.
/// </summary>
public sealed class AgentSeat
{
    private long generation;
    private long lastInput;
    private long lastCommand;

    public AgentSeat(string actorId)
    {
        AgentAuthoring.ValidateIdentity(actorId, "seat actor");
        ActorId = actorId;
    }

    public string ActorId { get; }
    public string? Owner { get; private set; }
    public ControllerKind? Controller { get; private set; }
    private SeatLease Lease => new(ActorId, generation);

    public SeatLease Assign(string participant, ControllerKind controller)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(participant);
        if (!Enum.IsDefined(controller)) throw new ArgumentOutOfRangeException(nameof(controller));
        generation = checked(generation + 1);
        Owner = participant;
        Controller = controller;
        lastInput = 0;
        lastCommand = 0;
        return Lease;
    }

    public bool Release(SeatLease lease)
    {
        if (Owner is null || lease != Lease) return false;
        Owner = null;
        Controller = null;
        return true;
    }

    public AgentObservation<T> Observe<T>(string participant, long tick, Func<string, T> project)
    {
        if (Owner is null || Owner != participant) throw new UnauthorizedAccessException();
        if (tick < 0) throw new ArgumentOutOfRangeException(nameof(tick));
        return new(Lease, tick, project(ActorId));
    }

    public Admission Admit<T>(string participant, AgentRequest<T> request, IntentDelivery delivery,
        long tick, long maximumAge)
    {
        if (Owner is null || Owner != participant) return Admission.WrongOwner;
        if (request.Seat != Lease) return Admission.WrongSeat;
        if (request.Sequence <= 0 || request.ObservedTick < 0 || request.ObservedTick > tick ||
            maximumAge < 0 || request.Intent is null || !Enum.IsDefined(delivery))
            return Admission.Invalid;

        if (delivery == IntentDelivery.OrderedCommand)
        {
            if (request.Sequence <= lastCommand) return Admission.Duplicate;
            if (request.Sequence != lastCommand + 1) return Admission.Gap;
            // Expired commands receive a terminal rejection, so the next command can proceed.
            lastCommand = request.Sequence;
        }
        else
        {
            if (request.Sequence <= lastInput) return Admission.Duplicate;
            lastInput = request.Sequence;
        }
        if (tick - request.ObservedTick > maximumAge) return Admission.StaleObservation;
        return Admission.Admitted;
    }
}
