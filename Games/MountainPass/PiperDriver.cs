using Dominatus.Core.Decision;
using Dominatus.Core.Nodes;
using Dominatus.OptFlow;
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

// One persistent policy per car. Goal is the previous pedal choice while scoring.
internal sealed partial class PiperBrain : DominatusAgent<DriverObservation, DrivingIntent>
{
    [DominatusState("piper.pedals", Root = true)]
    private IEnumerator<AiStep> Choose()
    {
        yield return Decide(
            new DecisionPolicy(Hysteresis: .035f, MinCommitSeconds: 0),
            Option(DrivingIntent.Accelerate, Accelerate),
            Option(DrivingIntent.Lift, obs => obs.Finished ? 0f : .46f),
            Option(DrivingIntent.Brake, Brake),
            Option(DrivingIntent.Stabilize, Stabilize),
            Option(DrivingIntent.Stop, obs => obs.Finished ? 1f : 0f));
    }

    // Bias toward coasting between acceleration and braking near target speed.
    private float Accelerate()
    {
        if (Observation.Finished)
        {
            return 0;
        }
        float excess = Observation.Speed - Observation.TargetSpeed;
        float gas = .58f - excess * .42f;
        if (Goal == DrivingIntent.Brake)
        {
            gas -= .54f;
        }
        return Math.Clamp(gas, 0, .8f);
    }

    private float Brake()
    {
        if (Observation.Finished)
        {
            return 0;
        }
        float excess = Observation.Speed - Observation.TargetSpeed;
        float brake = .15f + excess * .43f;
        if (Goal == DrivingIntent.Accelerate)
        {
            brake -= .29f;
        }
        return Math.Clamp(brake, 0, .94f);
    }

    private static float Stabilize(DriverObservation observation)
    {
        if (observation.Finished)
        {
            return 0;
        }
        float slide = (Abs(observation.RearSlip) - .9f) * .62f;
        // Allow a slow car to accelerate back onto the line.
        float edge = (observation.LaneUse - .52f) * 2 * Math.Clamp((observation.Speed - 4) / 6, 0, 1);
        return Math.Clamp(Max(slide, edge), 0, 1);
    }
}

internal sealed class PiperDriver
{
    public const int DecisionsPerSecond = 8;
    private readonly PiperBrain brain = new();

    public DrivingIntent Intent => brain.Goal;
    public DriverObservation Observation { get; private set; }
    public float Score(DrivingIntent intent) => brain.Score(intent);

    public DriverDecision Think(DriverObservation sensors)
    {
        Observation = sensors;
        var intent = brain.Think(sensors, 1f / DecisionsPerSecond);
        float error = sensors.TargetSpeed - sensors.Speed;
        float turn = Math.Clamp(sensors.Steering, -1, 1);
        return intent switch
        {
            DrivingIntent.Accelerate => new(intent, turn, Math.Clamp(.46f + .42f * error, .2f, 1), 0),
            DrivingIntent.Lift => new(intent, turn, 0, 0),
            DrivingIntent.Brake => new(intent, turn, 0, Math.Clamp(-.4f * error, .2f, 1)),
            DrivingIntent.Stabilize => new(intent, .76f * turn, 0, 0),
            DrivingIntent.Stop => new(intent, 0, 0, 1),
            _ => throw new InvalidOperationException("Unknown driving intent."),
        };
    }
}
