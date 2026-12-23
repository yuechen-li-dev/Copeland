using Aurelian.Runtime.Dominatus.Inspection;
using Dominatus.Core;
using Dominatus.Core.Decision;
using Dominatus.Core.Hfsm;
using Dominatus.Core.Nodes;
using Dominatus.Core.Nodes.Steps;

namespace Aurelian.NetworkLab;

internal enum PolicyMode { Direct, Frame, Tick, Event, Grouped }
internal enum Health { Stable, Delayed, Recovering }

internal readonly record struct Feedback(bool HighRtt, bool RecentTimeout);

// The HFSM and the imperative control see identical threshold crossings.
// Neither owns the packet window, sample estimator or individual retry deadlines.
internal sealed class RetryPolicy
{
    private readonly PolicyMode mode;
    private readonly AurelianAgentRuntime? runtime;
    private readonly HfsmInstance? brain;
    private readonly Dictionary<StateId, Health> states = [];
    private readonly Decide? choose;
    private Feedback previous;
    private int previousTick;
    private bool initialized;

    public Health State { get; private set; }
    public int Calls { get; private set; }
    public int Transitions { get; private set; }

    public RetryPolicy(PolicyMode mode)
    {
        this.mode = mode;
        if (mode == PolicyMode.Direct) return;
        runtime = new();
        var graph = new HfsmGraph { Root = StateId.Of("Stable") };
        var options = new List<UtilityOption>();
        foreach (var state in Enum.GetValues<Health>())
        {
            var id = StateId.Of(state.ToString());
            states.Add(id, state);
            graph.Add(id, _ => Run());
            options.Add(new UtilityOption(state.ToString(), id, new((_, _) => Score(state))));
        }
        choose = new Decide("network.retry", options.ToArray(),
            new DecisionPolicy(Hysteresis: 0, MinCommitSeconds: 0));
        brain = new HfsmInstance(graph, new HfsmOptions { KeepRootFrame = false });
        runtime.Add("link", brain);
    }

    private IEnumerator<AiStep> Run()
    {
        while (true) yield return choose!;
    }

    private float Score(Health candidate) => candidate switch
    {
        Health.Recovering when previous.RecentTimeout => 1,
        Health.Delayed when previous.HighRtt => .75f,
        Health.Stable => .5f,
        _ => 0,
    };

    public void Evaluate(Feedback feedback, int tick)
    {
        if (mode == PolicyMode.Event && initialized && feedback == previous) return;
        var before = State;
        previous = feedback;
        Calls++;
        if (mode == PolicyMode.Direct)
        {
            if (feedback.RecentTimeout) State = Health.Recovering;
            else if (feedback.HighRtt) State = Health.Delayed;
            else State = Health.Stable;
        }
        else
        {
            int elapsed = initialized ? tick - previousTick : 1;
            runtime!.Tick(TimeSpan.FromSeconds(elapsed / (double)Workload.TickHz));
            State = states[brain!.GetActivePath()[^1]];
        }
        previousTick = tick;
        initialized = true;
        if (before != State) Transitions++;
    }

    public double TimeoutMs(double smoothed, double deviation) => TimeoutMs(State, smoothed, deviation);

    public static double TimeoutMs(Health state, double smoothed, double deviation)
    {
        double estimate = smoothed + 4 * deviation;
        return state switch
        {
            Health.Stable => Math.Clamp(estimate, 35, 350),
            Health.Delayed => Math.Clamp(estimate, 120, 450),
            _ => Math.Clamp(estimate * 1.5, 70, 500),
        };
    }
}
