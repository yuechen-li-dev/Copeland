using Aurelian.World.Agents;

namespace Aurelian.Networking;

/// <summary>The game supplies the delivery class and observation age, in authority ticks.</summary>
public readonly record struct IntentRule(IntentDelivery Delivery, int MaximumAge);

public interface ISessionGame<TView, TIntent, TResult>
{
    // This is a pure schema check. Leave mutable gameplay rules to Resolve.
    // Return null for invalid values, including invalid enum members and out-of-range axes.
    IntentRule? Describe(TIntent intent);
    Signals Interest(string actorId);
    TView Project(string actorId, Priority priority);
    TResult Resolve(string actorId, TIntent intent);
    void ClearInput(string actorId);
    void Step(long tick);
}

public readonly record struct CommandReceipt<TResult>(long Sequence, Admission Admission, TResult? Result);

public readonly record struct Resolution<TIntent, TResult>(
    long Tick, AgentRequest<TIntent> Request, IntentDelivery Delivery, Admission Admission, TResult? Result);

internal readonly record struct IssuedView<T>(AgentObservation<T> Observation, Guid Revision);
internal readonly record struct Submission<T>(AgentRequest<T> Request, Guid Revision);

/// <summary>
/// A controller sees the same interface on either side of the socket. Submit a complete input
/// or a single ordered command against the observation actually used to make the decision.
/// </summary>
public sealed class AgentChannel<TView, TIntent, TResult>
{
    private readonly Func<TIntent, IntentRule?> describe;
    private readonly Action<Submission<TIntent>, IntentDelivery> submit;
    private long inputSequence;
    private long commandSequence;
    private Guid revision;
    private CommandReceipt<TResult>? receipt;

    internal AgentChannel(SeatLease seat, Func<TIntent, IntentRule?> describe,
        Action<Submission<TIntent>, IntentDelivery> submit)
    {
        Seat = seat;
        this.describe = describe;
        this.submit = submit;
    }

    public SeatLease Seat { get; }
    public AgentObservation<TView>? Latest { get; private set; }
    public bool CommandPending { get; private set; }

    /// <summary>Sequence of the last full input submitted on this lease. Commands have an independent counter.</summary>
    public long LastInputSequence => inputSequence;

    public bool TrySubmit(AgentObservation<TView> observed, TIntent intent)
    {
        if (Latest is not { } current || current.Tick != observed.Tick || observed.Seat != Seat ||
            intent is null || describe(intent) is not { } rule || rule.MaximumAge < 0 ||
            !Enum.IsDefined(rule.Delivery)) return false;
        bool ordered = rule.Delivery == IntentDelivery.OrderedCommand;
        if (ordered && (receipt.HasValue || CommandPending)) return false;
        long sequence = checked((ordered ? commandSequence : inputSequence) + 1);
        var request = new AgentRequest<TIntent>(Seat, current.Tick, sequence, intent);
        submit(new(request, revision), rule.Delivery);
        if (ordered)
        {
            commandSequence = sequence;
            CommandPending = true;
        }
        else
        {
            inputSequence = sequence;
        }
        return true;
    }

    public bool TryTakeReceipt(out CommandReceipt<TResult> result)
    {
        result = receipt.GetValueOrDefault();
        if (receipt == null) return false;
        receipt = null;
        return true;
    }

    internal void Observe(IssuedView<TView> issued)
    {
        var view = issued.Observation;
        if (view.Seat != Seat || view.Tick < 0 || view.View is null || issued.Revision == Guid.Empty) return;
        if (Latest is { } prior && view.Tick <= prior.Tick) return;
        Latest = view;
        revision = issued.Revision;
    }

    internal void Complete(CommandReceipt<TResult> result)
    {
        if (!CommandPending || result.Sequence != commandSequence) return;
        CommandPending = false;
        receipt = result;
    }

    internal void Close()
    {
        Latest = null;
        receipt = null;
        CommandPending = false;
    }
}
