using System.Net;
using System.Net.Sockets;
using System.Numerics;
using Aurelian.Physics3D;

internal static class SeatPresentation
{
    // The number of unacknowledged inputs changes when packets cross in
    // flight. Render both replay bodies at the same stable time, without
    // changing the state used for the next suspension solve.
    public static float TimeAdjustment(int nominalLead, long replayLead, float dt)
    {
        return Math.Clamp(nominalLead - replayLead, -6, 6) * dt;
    }

    public static Vector3 Position(PhysicsBodyState3D body, float seconds)
    {
        return body.Pose.Position + body.Velocity.Linear * seconds;
    }

    public static Vector3 Advance(Vector3 offset, Vector3 velocity, int leadTicks, float dt)
    {
        var target = velocity * (leadTicks * dt);
        var change = target - offset;
        float limit = Math.Max(2, velocity.Length() * .5f) * dt;
        if (change.LengthSquared() <= limit * limit) return target;
        return offset + Vector3.Normalize(change) * limit;
    }
}

// The relay sees only datagrams. The normal session authenticates, admits and
// expires input. Delivery time is measured in simulation ticks, even in proofs.
internal sealed record PredictionOptions(int RoundTripMs, int JitterMs, int LossPercent, bool Study)
{
    public int OneWayTicks => (int)Math.Round(RoundTripMs * .06);

    // A fresh lease has no acknowledged input to anchor its replay. The host
    // holds the released-seat brake until the first sample reaches it.
    public int BrakeSteps(RallySnapshot state, long age, int pending)
    {
        if (state.Applied != 0 || state.Countdown > 0 || state.Finished) return 0;
        return (int)Math.Clamp(age + OneWayTicks - pending, 0, HistoryCapacity - pending);
    }

    public const int HistoryCapacity = 48;

    public static PredictionOptions? Parse(string[] args)
    {
        bool study = args.Contains("--prediction-study");
        if (!study && !args.Contains("--prediction")) return null;
        if (!args.Contains("--race") || args.Contains("--contact-check") ||
            (!study && !args.Contains("--play")))
            throw new ArgumentException("Use --race --prediction to play or --race --prediction-study for a test.");

        int Read(string flag, int fallback, int maximum)
        {
            int index = Array.IndexOf(args, flag);
            if (index < 0) return fallback;
            if (index + 1 >= args.Length || !int.TryParse(args[index + 1], out int value) || value < 0 || value > maximum)
                throw new ArgumentException($"{flag} requires an integer from 0 to {maximum}.");
            return value;
        }

        return new(Read("--rtt-ms", 80, 200), Read("--jitter-ms", 0, 25), Read("--loss-percent", 0, 20), study);
    }
}

internal sealed class PredictionLink : IDisposable
{
    private readonly Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private readonly PredictionOptions settings;
    private readonly IPEndPoint host;
    private readonly Random random = new(501);
    private readonly PriorityQueue<(byte[] Bytes, EndPoint Target), (int Tick, long Serial)> queue = new();
    private EndPoint? client;
    private long serial;

    public IPEndPoint Address => (IPEndPoint)socket.LocalEndPoint!;
    public int Dropped { get; private set; }
    public int PeakBytes { get; private set; }

    public PredictionLink(IPEndPoint host, PredictionOptions settings)
    {
        this.host = host;
        this.settings = settings;
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        socket.Blocking = false;
    }

    public void Pump(int tick)
    {
        Span<byte> buffer = stackalloc byte[1201];
        EndPoint from = new IPEndPoint(IPAddress.Loopback, 0);
        for (int i = 0; i < 64 && socket.Available > 0; i++)
        {
            int size = socket.ReceiveFrom(buffer, ref from);
            bool inbound = host.Equals(from);
            if (!inbound) client ??= from;
            if (client == null || !inbound && !client.Equals(from)) continue;
            PeakBytes = Math.Max(PeakBytes, size);
            if (queue.Count >= 128 || random.Next(100) < settings.LossPercent)
            {
                Dropped++;
                continue;
            }
            double jitter = settings.JitterMs * (random.NextDouble() * 2 - 1);
            int delay = (int)Math.Round((settings.RoundTripMs / 2d + jitter) * .12);
            queue.Enqueue((buffer[..size].ToArray(), inbound ? client : host), (tick + Math.Max(0, delay), ++serial));
        }

        while (queue.TryPeek(out var packet, out var due) && due.Tick <= tick)
        {
            queue.Dequeue();
            socket.SendTo(packet.Bytes, packet.Target);
        }
    }

    public void Dispose() => socket.Dispose();
}
