namespace Aurelian.NetworkLab;

// Experimental loopback control. Only 64-byte commands get a sequence suffix,
// a 4-byte ACK, a bounded reorder window and up to five retries. No flow or congestion control.
internal sealed class AckLink : ILink
{
    private const int CommandBytes = 64;
    private const int Window = 256;
    private readonly Socket server = Transport.Datagram();
    private readonly Socket client = Transport.Datagram();
    private readonly CancellationTokenSource stop = new();
    private readonly Dictionary<int, Pending> pending = [];
    private readonly Dictionary<int, byte[]> buffered = [];
    private int nextSend;
    private int nextReceive;
    private Task[] workers = [];

    private sealed class Pending(byte[] packet)
    {
        public byte[] Packet => packet;
        public long Last = Stopwatch.GetTimestamp();
        public int Retries;
    }

    public Task Open(Receive receive, Func<int, int> route)
    {
        int port = route(Transport.Port(server));
        client.Connect(Transport.Local(port));
        server.Connect(Transport.Local(port == Transport.Port(server) ? Transport.Port(client) : port));
        workers = [Read(receive), ReadAcks(), Retry()];
        return Task.CompletedTask;
    }

    public ValueTask Send(byte[] frame, Traffic traffic)
    {
        if (traffic != Traffic.Command)
        {
            client.Send(frame);
            return ValueTask.CompletedTask;
        }
        if (frame.Length != CommandBytes) throw new InvalidDataException("Unexpected command length");
        var packet = new byte[CommandBytes + sizeof(int)];
        frame.CopyTo(packet, 0);
        int sequence = nextSend++;
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(CommandBytes), sequence);
        lock (pending)
        {
            if (pending.Count >= Window) throw new IOException("Command window exhausted");
            pending.Add(sequence, new Pending(packet));
        }
        client.Send(packet);
        return ValueTask.CompletedTask;
    }

    private async Task Read(Receive receive)
    {
        var packet = new byte[2048];
        while (true)
        {
            int length = await server.ReceiveAsync(packet, SocketFlags.None, stop.Token);
            if (length != CommandBytes + sizeof(int))
            {
                receive(packet.AsSpan(0, length));
                continue;
            }
            int number = BinaryPrimitives.ReadInt32LittleEndian(packet.AsSpan(CommandBytes));
            if (number >= nextReceive + Window) continue;
            server.Send(packet.AsSpan(CommandBytes, sizeof(int)));
            if (number < nextReceive) continue;
            if (number > nextReceive)
            {
                buffered.TryAdd(number, packet[..CommandBytes]);
                continue;
            }
            receive(packet.AsSpan(0, CommandBytes));
            nextReceive++;
            while (buffered.Remove(nextReceive, out var command))
            {
                receive(command);
                nextReceive++;
            }
        }
    }

    private async Task ReadAcks()
    {
        var bytes = new byte[16];
        while (true)
        {
            int length = await client.ReceiveAsync(bytes, SocketFlags.None, stop.Token);
            if (length != sizeof(int)) continue;
            lock (pending) pending.Remove(BinaryPrimitives.ReadInt32LittleEndian(bytes));
        }
    }

    private async Task Retry()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        while (await timer.WaitForNextTickAsync(stop.Token))
        {
            lock (pending)
            {
                foreach (var entry in pending.Values)
                {
                    if (Stopwatch.GetElapsedTime(entry.Last).TotalMilliseconds < 200) continue;
                    if (entry.Retries >= 5) throw new IOException("Command retry budget exhausted");
                    entry.Retries++;
                    entry.Last = Stopwatch.GetTimestamp();
                    client.Send(entry.Packet);
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        stop.Cancel();
        try { await Task.WhenAll(workers); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        client.Dispose();
        server.Dispose();
        stop.Dispose();
    }
}
