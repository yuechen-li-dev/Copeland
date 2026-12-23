using Aurelian.Runtime.Dominatus.Inspection;
using Dominatus.Core;
using Dominatus.Core.Decision;
using Dominatus.Core.Hfsm;
using Dominatus.Core.Nodes;
using Dominatus.Core.Nodes.Steps;

namespace Dominatus.Game;

internal enum Maneuver { Approach, Engage, Reposition, Guard, Withdraw }

internal readonly record struct Contact(OrderKind Directive, float Hull, bool InRange, bool Threatened, bool Withdrawing, bool Tasked = false);

// Captains, group leaders and admirals all use the same Dominatus HFSM
// and utility selection. Each tier advances on its own decision cadence.
internal sealed class CommandBrain<T> where T : struct, Enum
{
    private readonly AurelianAgentRuntime runtime = new();
    private readonly HfsmInstance brain;
    private readonly Decide choose;
    private readonly Dictionary<StateId, T> states = [];
    public CommandBrain(string name, Func<T, float> score)
    {
        var graph = new HfsmGraph { Root = StateId.Of(default(T).ToString()) };
        var choices = new List<UtilityOption>();
        foreach (var action in Enum.GetValues<T>())
        {
            var state = StateId.Of(action.ToString());
            states.Add(state, action);
            graph.Add(state, _ => Run());
            choices.Add(new UtilityOption(action.ToString(), state, new((_, _) => score(action))));
        }
        choose = new Decide(name, choices.ToArray(), new DecisionPolicy(Hysteresis: .04f, MinCommitSeconds: 0));
        brain = new HfsmInstance(graph, new HfsmOptions { KeepRootFrame = false });
        runtime.Add(name, brain);
    }

    private IEnumerator<AiStep> Run()
    {
        while (true)
            yield return choose;
    }

    public T Select(int ticks)
    {
        runtime.Tick(TimeSpan.FromSeconds((double)ticks / Battle.Rate));
        return states[brain.GetActivePath()[^1]];
    }
}

internal sealed class Captain
{
    private readonly CommandBrain<Maneuver> brain;
    private Contact contact;

    public Captain()
    {
        brain = new CommandBrain<Maneuver>("captain", Score);
    }

    private float Score(Maneuver action)
    {
        return action switch
        {
            Maneuver.Reposition when contact.Directive == OrderKind.Move => 1,
            Maneuver.Guard when contact.Directive == OrderKind.Hold => 1,
            Maneuver.Withdraw when contact.Directive == OrderKind.Auto && contact.Threatened
                && (contact.Withdrawing || contact.Hull < .24f) => .95f,
            Maneuver.Reposition when contact.Tasked => .89f,
            Maneuver.Engage when contact.InRange => .8f,
            Maneuver.Approach => .45f,
            _ => 0
        };
    }

    public Maneuver Decide(Contact observation)
    {
        contact = observation;
        return brain.Select(1);
    }
}
