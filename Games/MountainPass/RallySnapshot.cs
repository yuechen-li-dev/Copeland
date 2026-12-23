using System.Numerics;
using Aurelian.Physics3D;

// The contact proxy holds the last resolved actuator command. Wheel spin
// is visual, and the raycast solver rebuilds suspension loads each step.
internal readonly record struct RivalDrive(Vector3 Angular, float Steering, int Gear, float ShiftTime, CarInput3D Command);

// Explicit little-endian fields keep a full correction inside the existing
// 1,200-byte session datagram even after JSON base64 encoding.
internal readonly record struct RallySnapshot(
    long Applied, int Countdown, int Reset, bool Finished,
    PhysicsPose3D Pose, PhysicsVelocity3D Velocity, CarState3D Car, RallyControls.State Controls,
    PhysicsPose3D Opponent, Vector3 OpponentVelocity, RivalDrive Rival)
{
    public bool WithinContactRange(bool active, float horizonSeconds)
    {
        float relativeSpeed = Vector3.Distance(Velocity.Linear, OpponentVelocity);
        float range = 6 + relativeSpeed * horizonSeconds;
        if (active) range += 2;
        return Vector3.DistanceSquared(Pose.Position, Opponent.Position) <= range * range;
    }

    public byte[] Encode()
    {
        using var stream = new MemoryStream(320);
        using var writer = new BinaryWriter(stream);
        writer.Write(Applied);
        writer.Write(Countdown);
        writer.Write(Reset);
        writer.Write(Finished);
        WritePose(Pose);
        WriteVector(Velocity.Linear);
        WriteVector(Velocity.Angular);
        writer.Write(Car.Speed);
        writer.Write(Car.Steering);
        writer.Write(Car.Gear);
        writer.Write(Car.Rpm);
        writer.Write(Car.ShiftTime);
        WriteWheel(Car.FrontLeft);
        WriteWheel(Car.FrontRight);
        WriteWheel(Car.RearLeft);
        WriteWheel(Car.RearRight);
        writer.Write(Controls.Wheel);
        writer.Write(Controls.Throttle);
        writer.Write(Controls.ReverseHold);
        WritePose(Opponent);
        WriteVector(OpponentVelocity);
        WriteVector(Rival.Angular);
        writer.Write(Rival.Steering);
        writer.Write(Rival.Gear);
        writer.Write(Rival.ShiftTime);
        writer.Write(Rival.Command.Throttle);
        writer.Write(Rival.Command.Steering);
        writer.Write(Rival.Command.Brake);
        writer.Write(Rival.Command.Handbrake);
        return stream.ToArray();

        void WriteVector(Vector3 value)
        {
            writer.Write(value.X);
            writer.Write(value.Y);
            writer.Write(value.Z);
        }

        void WritePose(PhysicsPose3D pose)
        {
            WriteVector(pose.Position);
            writer.Write(pose.Orientation.X);
            writer.Write(pose.Orientation.Y);
            writer.Write(pose.Orientation.Z);
            writer.Write(pose.Orientation.W);
        }

        void WriteWheel(CarWheel3D wheel)
        {
            WriteVector(wheel.Center);
            writer.Write(wheel.Steering);
            writer.Write(wheel.Spin);
            writer.Write(wheel.Grounded);
            writer.Write(wheel.Surface.Grip);
            writer.Write(wheel.Surface.RollingResistance);
            writer.Write(wheel.Surface.LateralResponse);
            writer.Write(wheel.LateralSpeed);
            writer.Write(wheel.Sliding);
        }
    }

    public static RallySnapshot Decode(byte[] packet)
    {
        using var stream = new MemoryStream(packet, writable: false);
        using var reader = new BinaryReader(stream);
        float Number() => reader.ReadSingle();
        Vector3 Vector() => new(Number(), Number(), Number());
        PhysicsPose3D PoseValue() => new(Vector(), new(Number(), Number(), Number(), Number()));
        CarWheel3D Wheel()
        {
            var center = Vector();
            float steering = Number();
            float spin = Number();
            bool grounded = reader.ReadBoolean();
            float grip = Number();
            float resistance = Number();
            float response = Number();
            return new(center, steering, spin, grounded)
            {
                Surface = grounded ? new(grip, resistance, response) : default,
                LateralSpeed = Number(),
                Sliding = reader.ReadBoolean(),
            };
        }

        RivalDrive ReadRival()
        {
            var angular = Vector();
            float steering = Number();
            int gear = reader.ReadInt32();
            float shift = Number();
            var command = new CarInput3D(Number(), Number(), Number(), reader.ReadBoolean());
            return new(angular, steering, gear, shift, command);
        }

        var state = new RallySnapshot(reader.ReadInt64(), reader.ReadInt32(), reader.ReadInt32(), reader.ReadBoolean(),
            PoseValue(), new(Vector(), Vector()),
            new(Number(), Number(), reader.ReadInt32(), Number(), Number(), Wheel(), Wheel(), Wheel(), Wheel()),
            new(Number(), Number(), Number()), PoseValue(), Vector(), ReadRival());
        if (stream.Position != stream.Length) throw new InvalidDataException("Unexpected rally snapshot data.");
        state.Pose.Validate();
        state.Velocity.Validate();
        state.Opponent.Validate();
        new PhysicsVelocity3D(state.OpponentVelocity, state.Rival.Angular).Validate();
        return state;
    }
}
