using Aurelian.Runtime.Dominatus.Inspection;
using Dominatus.Core;
using Dominatus.Core.Decision;
using Dominatus.Core.Hfsm;
using Dominatus.Core.Nodes;
using Dominatus.Core.Nodes.Steps;

namespace Aurelian.Networking;

// Share only decisions whose entire input is an explicit, finite signal.
// An individual agent's clock, history, lease and world view never go into this table.
internal sealed class TickDecisions<T>(int size, Func<int, int, T> evaluate)
{
    private readonly T[] values = new T[size];
    private readonly int[] epochs = new int[size];
    public int Calls { get; private set; }

    public T Resolve(int signal, int tick)
    {
        if (epochs[signal] != tick + 1)
        {
            values[signal] = evaluate(signal, tick);
            epochs[signal] = tick + 1;
            Calls++;
        }
        return values[signal];
    }
}

[Flags]
public enum Signals { None = 0, Crowded = 1, Focus = 2, Limited = 4 }
public enum Priority { Explore, Crowd, Track, Conserve }
internal enum Scheduling { Direct, Individual, Grouped }

// History-independent utility. Strictly distinct scores and zero commitment are
// required for coalescing. Tests compare every signal transition with the direct rule.
internal sealed class PriorityBrain
{
    private readonly AurelianAgentRuntime runtime = new();
    private readonly HfsmInstance brain;
    private readonly Dictionary<StateId, Priority> labels = [];
    private readonly Decide choose;
    private Signals input;
    private int lastTick = -1;

    public PriorityBrain()
    {
        var graph = new HfsmGraph { Root = StateId.Of("Explore") };
        var options = new List<UtilityOption>();
        foreach (var priority in Enum.GetValues<Priority>())
        {
            StateId id = StateId.Of(priority.ToString());
            graph.Add(id, _ => Run());
            labels.Add(id, priority);
            options.Add(new UtilityOption(priority.ToString(), id, new((_, _) => Score(priority))));
        }
        choose = new Decide("replication.priority", options.ToArray(),
            new DecisionPolicy(Hysteresis: 0, MinCommitSeconds: 0));
        brain = new HfsmInstance(graph, new HfsmOptions { KeepRootFrame = false });
        runtime.Add("priority", brain);
    }

    private IEnumerator<AiStep> Run()
    {
        while (true) yield return choose;
    }

    private float Score(Priority priority) => priority switch
    {
        Priority.Conserve when input.HasFlag(Signals.Limited) => 1,
        Priority.Track when input.HasFlag(Signals.Focus) => .8f,
        Priority.Crowd when input.HasFlag(Signals.Crowded) => .6f,
        Priority.Explore => .4f,
        _ => 0,
    };

    public Priority Select(int signal, int tick)
    {
        input = (Signals)signal;
        runtime.Tick(TimeSpan.FromMilliseconds((tick - lastTick) * 50d));
        lastTick = tick;
        return labels[brain.GetActivePath()[^1]];
    }

    public static Priority Direct(Signals signals)
    {
        if (signals.HasFlag(Signals.Limited)) return Priority.Conserve;
        if (signals.HasFlag(Signals.Focus)) return Priority.Track;
        if (signals.HasFlag(Signals.Crowded)) return Priority.Crowd;
        return Priority.Explore;
    }
}

internal sealed class Priorities
{
    private readonly TickDecisions<Priority>? grouped;
    private readonly PriorityBrain[]? individual;
    private readonly Signals[] prior;
    private readonly Priority[] selected;

    public int Events { get; private set; }
    public int Calls => grouped?.Calls ?? Events;

    public Priorities(int count, Scheduling mode)
    {
        prior = new Signals[count];
        Array.Fill(prior, (Signals)(-1));
        selected = new Priority[count];
        if (mode == Scheduling.Grouped)
            grouped = new TickDecisions<Priority>(8, new PriorityBrain().Select);
        if (mode == Scheduling.Individual)
            individual = Enumerable.Range(0, count).Select(_ => new PriorityBrain()).ToArray();
    }

    public void Reset(int index) => prior[index] = (Signals)(-1);

    public Priority Update(int index, Signals input, int tick)
    {
        if ((uint)input >= 8) throw new ArgumentOutOfRangeException(nameof(input));
        if (prior[index] == input) return selected[index];
        Events++;
        prior[index] = input;
        if (grouped != null) selected[index] = grouped.Resolve((int)input, tick);
        else if (individual != null) selected[index] = individual[index].Select((int)input, tick);
        else selected[index] = PriorityBrain.Direct(input);
        return selected[index];
    }
}
