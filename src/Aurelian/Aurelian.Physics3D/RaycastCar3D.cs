using System.Numerics;
using Aurelian.Spatial3D;

namespace Aurelian.Physics3D;

/// <summary>Signed throttle and steering (positive right), brake in [0,1]. Forward is local -Z.</summary>
public readonly record struct CarInput3D(float Throttle, float Steering, float Brake = 0, bool Handbrake = false);
public readonly record struct CarState3D(float Speed, float Steering, int Gear, float Rpm, float ShiftTime,
    CarWheel3D FrontLeft, CarWheel3D FrontRight, CarWheel3D RearLeft, CarWheel3D RearRight);
public readonly record struct CarWheel3D(Vector3 Center, float Steering, float Spin, bool Grounded)
{
    public TireSurface3D Surface { get; init; }
    public float LateralSpeed { get; init; }
    public bool Sliding { get; init; }
}

/// <summary>Four driven wheels on independent spring/damper rays. Apply once before each fixed physics step.</summary>
public sealed class RaycastCar3D
{
    private readonly IPhysicsWorld3D world;
    private readonly string chassis;
    private readonly float quarterMass;
    private readonly RallyDrive3D drive = new();
    private readonly QueryFilter3D filter;
    private readonly CarWheel3D[] wheels = new CarWheel3D[4];
    public IReadOnlyList<CarWheel3D> Wheels => wheels;
    public float WheelBase { get; }
    public float Track { get; }
    public float Radius { get; }
    public float RideHeight { get; }
    public float Steering { get; private set; }
    public float Speed { get; private set; }
    public int Gear => drive.Gear;
    public float Rpm => drive.Rpm;
    public const float MaxSteer = .56f;

    public RaycastCar3D(IPhysicsWorld3D world, string chassis, QueryFilter3D groundFilter,
        float wheelBase = 2.5f, float track = 1.54f, float radius = .315f, float rideHeight = .56f)
    {
        var body = world.GetBodyDescription(chassis);
        if (body.MotionType != PhysicsMotionType3D.Dynamic || groundFilter.Matches(body.Layer, body.Mask))
            throw new ArgumentException("The suspension needs a dynamic chassis excluded from its own ground rays.");
        if (!(wheelBase > 0 && track > 0 && radius > 0 && rideHeight > radius)
            || !float.IsFinite(wheelBase + track + radius + rideHeight))
            throw new ArgumentException("Invalid car dimensions.");
        this.world = world;
        this.chassis = chassis;
        quarterMass = body.Mass / 4;
        filter = groundFilter;
        WheelBase = wheelBase;
        Track = track;
        Radius = radius;
        RideHeight = rideHeight;
        Reset();
    }

    private Vector3 Hub(int i) => new((i % 2 == 0 ? -1 : 1) * Track * .5f, 0,
        (i < 2 ? -1 : 1) * WheelBase * .5f);

    public void Reset()
    {
        Steering = 0;
        drive.Reset();
        Speed = 0;
        for (int i = 0; i < wheels.Length; i++)
            wheels[i] = new(Hub(i) + Vector3.UnitY * (Radius - RideHeight), 0, 0, false);
    }

    public void Apply(CarInput3D input, Func<Vector3, float> grip)
        => Step(input, grip, null);

    /// <summary>Pair with the chassis pose and velocity when replaying a fixed step.</summary>
    public CarState3D Capture() => new(Speed, Steering, Gear, Rpm, drive.ShiftTime,
        wheels[0], wheels[1], wheels[2], wheels[3]);

    public void Restore(CarState3D state)
    {
        if (!float.IsFinite(state.Speed + state.Steering) || Math.Abs(state.Steering) > MaxSteer)
            throw new ArgumentException("Invalid vehicle state.", nameof(state));
        drive.Restore(state.Gear, state.Rpm, state.ShiftTime);
        Speed = state.Speed;
        Steering = state.Steering;
        wheels[0] = state.FrontLeft;
        wheels[1] = state.FrontRight;
        wheels[2] = state.RearLeft;
        wheels[3] = state.RearRight;
    }

    /// <summary>Use the automatic drivetrain and resolve each contact on its own surface.</summary>
    public void Drive(CarInput3D input, Func<Vector3, TireSurface3D> surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        Step(input, null, surface);
    }

    private void Step(CarInput3D input, Func<Vector3, float>? grip, Func<Vector3, TireSurface3D>? surface)
    {
        if (!float.IsFinite(input.Throttle) || !float.IsFinite(input.Steering) || !float.IsFinite(input.Brake))
            throw new ArgumentOutOfRangeException(nameof(input));
        var body = world.GetBody(chassis);
        var rotation = body.Pose.Orientation;
        var up = Vector3.Transform(Vector3.UnitY, rotation);
        var forward = Vector3.Transform(-Vector3.UnitZ, rotation);
        Speed = Vector3.Dot(body.Velocity.Linear, forward);
        float dt = world.Options.FixedDeltaSeconds;
        float target = Math.Clamp(input.Steering, -1, 1) * MaxSteer;
        Steering += Math.Clamp(target - Steering, -2.8f * dt, 2.8f * dt);
        float throttle = Math.Clamp(input.Throttle, -1, 1);
        float brake = Math.Clamp(input.Brake, 0, 1);
        float acceleration = surface is null ? throttle * 5.8f
            : drive.Acceleration(Speed, throttle, Radius, 4 * quarterMass, dt);
        const float droop = .11f;
        float rest = RideHeight + droop;
        float spring = world.Options.Gravity.Length() / droop;
        float damping = 1.45f * MathF.Sqrt(spring);
        for (int i = 0; i < wheels.Length; i++)
        {
            var hub = Hub(i);
            var offset = Vector3.Transform(hub, rotation);
            float yaw = i < 2 ? -Steering : 0;
            var wheelForward = Vector3.Transform(forward, Quaternion.CreateFromAxisAngle(up, yaw));
            var ray = new Ray3D(body.Pose.Position + offset, -up, rest);
            var hit = world.Raycast(ray, filter);
            float travel = Math.Clamp(hit?.Distance ?? rest, RideHeight - .15f, rest);
            var center = hub + Vector3.UnitY * (Radius - travel);
            float spin = wheels[i].Spin;
            if (hit is { } ground && Vector3.Dot(ground.Normal, up) > .3f)
            {
                var arm = ground.Point - body.Pose.Position;
                var velocity = body.Velocity.Linear + Vector3.Cross(body.Velocity.Angular, arm);
                var side = Vector3.Normalize(Vector3.Cross(wheelForward, ground.Normal));
                var rolling = Vector3.Cross(ground.Normal, side);
                float longitudinal = Vector3.Dot(velocity, rolling);
                float lateral = Vector3.Dot(velocity, side);
                float load = MathF.Max(0, spring * (rest - travel) - damping * Vector3.Dot(velocity, ground.Normal));
                var tireSurface = surface is null ? new TireSurface3D(Math.Max(0, grip!(ground.Point)), 0, 1)
                    : surface(ground.Point);
                bool locked = input.Handbrake && i >= 2;
                float resistance = longitudinal * (.1f + .012f * MathF.Abs(longitudinal));
                if (surface is not null)
                {
                    resistance = longitudinal * (.032f + .0034f * MathF.Abs(longitudinal))
                        + load * tireSurface.RollingResistance * Math.Clamp(longitudinal * 3, -1, 1);
                }
                float stopping = (locked ? 1 : brake) * Math.Clamp(longitudinal * 24, -11, 11);
                // Combined tire demand is bounded by the available normal load.
                float cornering = -lateral * Math.Min(32, 235 / Math.Max(1, Math.Abs(longitudinal)));
                cornering *= locked ? .12f : tireSurface.LateralResponse;
                float propulsion = locked ? 0 : acceleration * (1 - brake);
                var tire = rolling * (propulsion - resistance - stopping) + side * cornering;
                float limit = load * tireSurface.Grip;
                bool sliding = tire.LengthSquared() > limit * limit;
                if (sliding) tire = Vector3.Normalize(tire) * limit;
                var impulse = (ground.Normal * load + tire) * (quarterMass * dt);
                world.ApplyImpulse(chassis, impulse, arm);
                if (!locked) spin = MathF.IEEERemainder(spin - longitudinal * dt / Radius, MathF.Tau);
                wheels[i] = new(center, yaw, spin, true)
                {
                    Surface = tireSurface, LateralSpeed = lateral, Sliding = sliding || locked,
                };
            }
            else
            {
                wheels[i] = new(center, yaw, spin, false);
            }
        }
    }
}
