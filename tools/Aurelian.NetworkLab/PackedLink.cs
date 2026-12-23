using System.Buffers;

namespace Aurelian.NetworkLab;

// Loopback prototype. A single connected peer on each end, with one reader
// for the server socket. The sending thread owns all outgoing and retry state.
internal sealed class PackedLink(PolicyMode mode) : ILink
{
    private const int Mtu = 1200;
    private const int Header = sizeof(int);
    private const int Window = 64;
    private readonly Socket client = Transport.Datagram();
    private readonly Socket server = Transport.Datagram();
    private readonly RetryPolicy policy = new(mode);
    private readonly byte[] motion = new byte[Mtu];
    private readonly byte[] commands = new byte[Mtu];
    private readonly Packet[] pending = new Packet[Window];
    private readonly Packet[] buffered = new Packet[Window];
    private int motionLength = Header;
    private int commandLength = Header;
    private int oldest = 1;
    private int sequence = 1;
    private int expected = 1;
    private int tick;
    private bool begin = true;
    private double smoothedMs = 20;
    private double deviationMs = 5;
    private double backoffFloor;
    private int recoveryUntil;
    private int retries;
    private int packets;
    private int callsAtStart;
    private int transitionsAtStart;
    private Feedback feedback;
    private Task? reader;
    private volatile bool stopping;

    private struct Packet
    {
        public byte[]? Data;
        public int Length;
        public int Attempts;
        public long Sent;
        public long Due;

        public void Store(ReadOnlySpan<byte> source)
        {
            Data = ArrayPool<byte>.Shared.Rent(Mtu);
            Length = source.Length;
            source.CopyTo(Data);
        }

        public void Clear()
        {
            if (Data != null) ArrayPool<byte>.Shared.Return(Data);
            this = default;
        }
    }

    public Task Open(Receive receive, Func<int, int> route)
    {
        int port = route(Transport.Port(server));
        client.Connect(Transport.Local(port));
        server.Connect(Transport.Local(port == Transport.Port(server) ? Transport.Port(client) : port));
        reader = Task.Factory.StartNew(() => Read(receive), TaskCreationOptions.LongRunning);
        return Task.CompletedTask;
    }

    public void BeginMeasurement()
    {
        callsAtStart = policy.Calls;
        transitionsAtStart = policy.Transitions;
        packets = 0;
        retries = 0;
    }

    public ValueTask Send(byte[] frame, Traffic traffic)
    {
        if (begin)
        {
            begin = false;
            Service();
        }
        else if (mode == PolicyMode.Frame) policy.Evaluate(feedback, tick);
        if (frame.Length + Header > Mtu) throw new InvalidDataException("Frame exceeds packet budget");
        if (traffic == Traffic.Command)
        {
            if (commandLength + frame.Length > Mtu) FlushCommands();
            frame.CopyTo(commands, commandLength);
            commandLength += frame.Length;
        }
        else
        {
            if (motionLength + frame.Length > Mtu) FlushMotion();
            frame.CopyTo(motion, motionLength);
            motionLength += frame.Length;
        }
        return ValueTask.CompletedTask;
    }

    public void EndTick(int simulationTick)
    {
        FlushMotion();
        FlushCommands();
        begin = true;
        tick++;
    }

    public void Drain()
    {
        if (oldest == sequence) return;
        Service();
        tick++;
    }

    private void FlushMotion()
    {
        if (motionLength == Header) return;
        client.Send(motion.AsSpan(0, motionLength));
        packets++;
        motionLength = Header;
    }

    private void FlushCommands()
    {
        if (commandLength == Header) return;
        if (sequence - oldest >= Window) throw new IOException("Unacknowledged command window full");
        BinaryPrimitives.WriteInt32LittleEndian(commands, sequence);
        ref var packet = ref pending[sequence % Window];
        packet.Store(commands.AsSpan(0, commandLength));
        Transmit(ref packet);
        sequence++;
        commandLength = Header;
    }

    private void Transmit(ref Packet packet)
    {
        if (packet.Attempts >= 6) throw new IOException("Command retry budget exhausted");
        double timeout = Math.Max(backoffFloor, policy.TimeoutMs(smoothedMs, deviationMs));
        timeout = Math.Min(500, timeout * (1 << packet.Attempts));
        packet.Sent = Stopwatch.GetTimestamp();
        packet.Due = packet.Sent + (long)(timeout * Stopwatch.Frequency / 1000);
        client.Send(packet.Data.AsSpan(0, packet.Length));
        packets++;
        packet.Attempts++;
    }

    private void Service()
    {
        ReadAcks();
        long now = Stopwatch.GetTimestamp();
        for (int id = oldest; id < sequence; id++)
        {
            ref var packet = ref pending[id % Window];
            if (packet.Data != null && packet.Due <= now)
            {
                recoveryUntil = tick + 24;
                // After a path change, all initial samples may be ambiguous.
                // Raise the floor for new packets until a clean ACK re-establishes the RTT.
                double expiredMs = (packet.Due - packet.Sent) * 1000d / Stopwatch.Frequency;
                backoffFloor = Math.Max(backoffFloor, Math.Min(500, expiredMs * 2));
                break;
            }
        }
        feedback = new Feedback(smoothedMs >= 60, tick < recoveryUntil);
        policy.Evaluate(feedback, tick);
        if (!feedback.RecentTimeout) return;
        for (int id = oldest; id < sequence; id++)
        {
            ref var packet = ref pending[id % Window];
            if (packet.Data == null || packet.Due > now) continue;
            retries++;
            Transmit(ref packet);
        }
    }

    private void ReadAcks()
    {
        Span<byte> ack = stackalloc byte[Header];
        while (oldest < sequence && client.Available > 0)
        {
            if (client.Receive(ack) != Header) throw new InvalidDataException("Invalid ACK");
            int id = BinaryPrimitives.ReadInt32LittleEndian(ack);
            if (id < oldest || id >= sequence) continue;
            ref var packet = ref pending[id % Window];
            if (packet.Data == null) continue;
            // Only an original transmission yields an unambiguous round-trip sample.
            if (packet.Attempts == 1)
            {
                double sample = Stopwatch.GetElapsedTime(packet.Sent).TotalMilliseconds;
                double error = sample - smoothedMs;
                smoothedMs += error / 8;
                deviationMs += (Math.Abs(error) - deviationMs) / 4;
                backoffFloor *= .75;
            }
            packet.Clear();
            while (oldest < sequence && pending[oldest % Window].Data == null) oldest++;
        }
    }

    private void Read(Receive receive)
    {
        var buffer = new byte[Mtu];
        try
        {
            while (!stopping)
            {
                int length = server.Receive(buffer);
                if (stopping) return;
                var bytes = buffer.AsSpan(0, length);
                int id = BinaryPrimitives.ReadInt32LittleEndian(bytes);
                if (id == 0)
                {
                    Unpack(bytes[Header..], receive);
                    continue;
                }
                if (id >= expected + Window) continue;
                server.Send(bytes[..Header]);
                if (id < expected) continue;
                if (id > expected)
                {
                    ref var slot = ref buffered[id % Window];
                    if (slot.Data == null) slot.Store(bytes[Header..]);
                    continue;
                }
                Unpack(bytes[Header..], receive);
                expected++;
                while (buffered[expected % Window].Data != null)
                {
                    ref var slot = ref buffered[expected % Window];
                    Unpack(slot.Data.AsSpan(0, slot.Length), receive);
                    slot.Clear();
                    expected++;
                }
            }
        }
        catch (Exception ex) when (stopping && ex is SocketException or ObjectDisposedException) { }
    }

    internal static void Unpack(ReadOnlySpan<byte> payload, Receive receive)
    {
        while (!payload.IsEmpty)
        {
            if (payload.Length < Header) throw new InvalidDataException("Missing frame header");
            int length = BinaryPrimitives.ReadInt32LittleEndian(payload);
            if (length < 12 || length > payload.Length) throw new InvalidDataException("Bad merged length");
            receive(payload[..length]);
            payload = payload[length..];
        }
    }

    public object Diagnostics() => new
    {
        Packets = packets, Retries = retries, Mode = mode.ToString(),
        Calls = policy.Calls - callsAtStart, Transitions = policy.Transitions - transitionsAtStart,
        State = policy.State.ToString(), EstimatedRttMs = smoothedMs,
    };

    public async ValueTask DisposeAsync()
    {
        stopping = true;
        server.Dispose();
        client.Dispose();
        try
        {
            if (reader != null) await reader;
        }
        finally
        {
            for (int slot = 0; slot < Window; slot++)
            {
                pending[slot].Clear();
                buffered[slot].Clear();
            }
        }
    }
}
