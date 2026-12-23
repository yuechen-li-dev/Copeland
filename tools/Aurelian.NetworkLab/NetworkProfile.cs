namespace Aurelian.NetworkLab;

internal sealed record NetworkProfile(string Name, int RttMs, int JitterMs, int LossPercent,
    int BurstEvery = 0, int BytesPerSecond = 0)
{
    public static NetworkProfile Parse(string name) => name switch
    {
        "direct" => new(name, 0, 0, 0),
        "relay" => new(name, 0, 0, 0),
        "near" => new(name, 30, 2, 1),
        "wan" => new(name, 80, 8, 3),
        "far" => new(name, 150, 12, 5),
        "burst" => new(name, 80, 4, 0, BurstEvery: 100, BytesPerSecond: 32000),
        _ => throw new ArgumentException($"Unknown network profile {name}"),
    };
}

// Single peer, real UDP packets including transport ACKs. No host network settings change.
// Handshake and warm-up pass through the relay without impairment.
internal sealed class PacketRelay(NetworkProfile profile, int seed) : IDisposable
{
    private readonly PriorityQueue<(byte[] Bytes, IPEndPoint Destination), long> pending = new();
    private readonly Random random = new(seed);
    private readonly long[] available = new long[2];
    private readonly int[] packets = new int[2];
    private volatile bool running;
    private volatile bool active;
    private Socket? socket;
    private Thread? receiver;
    private Thread? sender;
    public int Dropped { get; private set; }
    public long Bytes { get; private set; }
    public int Packets => packets.Sum();

    public int Route(int port)
    {
        if (profile.Name == "direct") return port;
        socket = Transport.Datagram();
        running = true;
        receiver = new Thread(() => Read(socket, Transport.Local(port))) { IsBackground = true };
        sender = new Thread(() => Write(socket)) { IsBackground = true };
        receiver.Start();
        sender.Start();
        return Transport.Port(socket);
    }

    public void Start() => active = true;
    public void Stop() => active = false;

    private void Read(Socket link, IPEndPoint server)
    {
        var buffer = new byte[65536];
        IPEndPoint? client = null;
        EndPoint source = Transport.Local();
        try
        {
            while (running)
            {
                int length = link.ReceiveFrom(buffer, ref source);
                bool reply = server.Equals(source);
                if (!reply) client ??= (IPEndPoint)source;
                var destination = reply ? client! : server;
                if (!active)
                {
                    link.SendTo(buffer.AsSpan(0, length), destination);
                    continue;
                }
                int direction = reply ? 1 : 0;
                int index = ++packets[direction];
                Bytes += length;
                bool burst = profile.BurstEvery > 0 && index % profile.BurstEvery >= profile.BurstEvery - 5;
                if (burst || random.Next(100) < profile.LossPercent)
                {
                    Dropped++;
                    continue;
                }
                long due = Stopwatch.GetTimestamp();
                if (profile.BytesPerSecond > 0)
                {
                    due = Math.Max(available[direction], due) + length * Stopwatch.Frequency / profile.BytesPerSecond;
                    available[direction] = due;
                }
                int jitter = random.Next(-profile.JitterMs, profile.JitterMs + 1);
                due += (profile.RttMs / 2 + jitter) * Stopwatch.Frequency / 1000;
                lock (pending)
                {
                    if (pending.Count >= 8192) Dropped++;
                    else pending.Enqueue((buffer.AsSpan(0, length).ToArray(), destination), due);
                }
            }
        }
        catch (Exception ex) when (!running && ex is SocketException or ObjectDisposedException) { }
    }

    private void Write(Socket link)
    {
        using var timer = new Pacer();
        while (running)
        {
            long now = Stopwatch.GetTimestamp();
            (byte[] Bytes, IPEndPoint Destination) next = default;
            long wake = now + Stopwatch.Frequency / 2000;
            lock (pending)
            {
                if (pending.TryPeek(out _, out long due))
                {
                    if (due <= now) next = pending.Dequeue();
                    else wake = Math.Min(wake, due);
                }
            }
            if (next.Bytes != null) link.SendTo(next.Bytes, next.Destination!);
            else timer.WaitUntil(wake);
        }
    }

    public void Dispose()
    {
        running = false;
        sender?.Join();
        socket?.Dispose();
        receiver?.Join();
    }
}
