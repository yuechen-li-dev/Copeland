using Aurelian.Runtime.Dominatus.Inspection;
using Dominatus.Core;
using Dominatus.Core.Decision;
using Dominatus.Core.Hfsm;
using Dominatus.Core.Nodes;
using Dominatus.Core.Nodes.Steps;
using static System.MathF;

internal enum DrivingIntent { Accelerate, Lift, Brake, Stabilize, Stop }

// All speeds in m/s. Steering is normalized against the available wheel lock.
// The brain sees a snapshot, never a mutable car, physics world or route.
internal readonly record struct DriverObservation(float Speed, float TargetSpeed, float Steering,
    float RearSlip, float LaneUse, bool Finished);

internal readonly record struct DriverDecision(DrivingIntent Intent, float Steering, float Gas, float Brake)
{
    public RallyInput Input(bool analog)
    {
        if (analog)
        {
            if (Intent == DrivingIntent.Stop) return RallyInput.Pad(0, -1, -1, true, false);
            float stick = Math.Clamp(Steering * 1.22f, -1, 1);
            return RallyInput.Pad(stick, 2 * Brake - 1, 2 * Gas - 1, false, false);
        }
        return RallyInput.Keys(Steering < -.1f, Steering > .1f, Gas > 0, false, Brake > 0, false);
    }
}

/// <summary>One independent Dominatus policy per driver. The chosen HFSM state owns the pedals.</summary>
internal sealed class PiperDriver
{
    public const int DecisionsPerSecond = 8;
    private static readonly TimeSpan Period = TimeSpan.FromSeconds(1d / DecisionsPerSecond);
    private readonly AurelianAgentRuntime runtime = new();
    private readonly HfsmInstance brain;
    private readonly Dictionary<StateId, DrivingIntent> intents = [];
    private readonly Decide choose;
    private DriverObservation observation;
    private DrivingIntent previous;

    public DrivingIntent Intent { get; private set; }
    public DriverObservation Observation => observation;

    public PiperDriver()
    {
        var graph = new HfsmGraph { Root = State(DrivingIntent.Accelerate) };
        var options = new List<UtilityOption>();
        foreach (var intent in Enum.GetValues<DrivingIntent>())
        {
            graph.Add(State(intent), _ => Run());
            intents.Add(State(intent), intent);
            options.Add(new UtilityOption(intent.ToString(), State(intent), new((_, _) => Score(intent))));
        }
        choose = new Decide("piper.pedals", options.ToArray(),
            new DecisionPolicy(Hysteresis: .035f, MinCommitSeconds: 0));
        brain = new(graph, new HfsmOptions { KeepRootFrame = false });
        runtime.Add("piper", brain);
    }

    private static StateId State(DrivingIntent intent) => StateId.Of("piper." + intent);

    private IEnumerator<AiStep> Run()
    {
        while (true) yield return choose;
    }

    public float Score(DrivingIntent intent)
    {
        if (observation.Finished) return intent == DrivingIntent.Stop ? 1 : 0;
        float excess = observation.Speed - observation.TargetSpeed;
        float slide = (Abs(observation.RearSlip) - .9f) * .62f;
        // Let a slow car accelerate back onto the line instead of coasting to a standstill.
        float edge = (observation.LaneUse - .52f) * 2 * Math.Clamp((observation.Speed - 4) / 6, 0, 1);
        // Change pedals through a coast interval near the target speed. Large
        // errors can still demand immediate braking or acceleration.
        float gas = .58f - excess * .42f;
        float brake = .15f + excess * .43f;
        if (previous == DrivingIntent.Brake) gas -= .54f;
        if (previous == DrivingIntent.Accelerate) brake -= .29f;
        return intent switch
        {
            DrivingIntent.Accelerate => Math.Clamp(gas, 0, .8f),
            DrivingIntent.Lift => .46f,
            DrivingIntent.Brake => Math.Clamp(brake, 0, .94f),
            DrivingIntent.Stabilize => Math.Clamp(Max(slide, edge), 0, 1),
            _ => 0,
        };
    }

    public DriverDecision Think(DriverObservation sensors)
    {
        observation = sensors;
        previous = Intent;
        runtime.Tick(Period);
        // Dominatus commits the transition now. The new state's iterator
        // starts on the next tick, too late to control this pedal interval.
        Intent = intents[brain.GetActivePath()[^1]];
        float error = sensors.TargetSpeed - sensors.Speed;
        float turn = Math.Clamp(sensors.Steering, -1, 1);
        return Intent switch
        {
            DrivingIntent.Accelerate => new(Intent, turn, Math.Clamp(.46f + .42f * error, .2f, 1), 0),
            DrivingIntent.Lift => new(Intent, turn, 0, 0),
            DrivingIntent.Brake => new(Intent, turn, 0, Math.Clamp(-.4f * error, .2f, 1)),
            DrivingIntent.Stabilize => new(Intent, .76f * turn, 0, 0),
            DrivingIntent.Stop => new(Intent, 0, 0, 1),
            _ => throw new InvalidOperationException("Unknown driving intent."),
        };
    }
}
