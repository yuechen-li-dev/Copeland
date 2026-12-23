using LiteNetLib;

namespace Aurelian.NetworkLab;

// A worker owns one server socket and a contiguous group of independent loopback
// clients. Pump both sides on the worker, with no per-client threads or timers.
internal abstract class ViewChannel(int start, int count) : IDisposable
{
    public readonly SnapshotReader[] Readers = Enumerable.Range(start, count)
        .Select(id => new SnapshotReader(id)).ToArray();
    public readonly SnapshotWriter[] Writers = Enumerable.Range(0, count)
        .Select(_ => new SnapshotWriter()).ToArray();

    public virtual void Open() { }
    public abstract void Send(int index, ReadOnlySpan<byte> packet);
    public virtual void Pump(float milliseconds) { }
    public virtual void Dispose() { }
}

internal sealed class MemoryViews(int start, int count) : ViewChannel(start, count)
{
    public override void Send(int index, ReadOnlySpan<byte> packet)
    {
        int ack = Readers[index].Apply(packet);
        if (ack >= 0) Writers[index].Acknowledge(ack);
    }
}

// One complete view fits the N1.1 motion packet budget. Author directly into
// its reusable payload, with no command queue or fragmentation on this lane.
internal sealed class SocketViews(int start, int count) : ViewChannel(start, count)
{
    private readonly Socket server = Transport.Datagram();
    private readonly Socket[] clients = new Socket[count];
    private readonly SocketAddress[] peers = new SocketAddress[count];
    private readonly SocketAddress source = new(AddressFamily.InterNetwork);

    public override void Open()
    {
        var host = server.LocalEndPoint!;
        for (int i = 0; i < clients.Length; i++)
        {
            var client = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            clients[i] = client;
            client.Connect(host);
            client.Blocking = false;
            peers[i] = client.LocalEndPoint!.Serialize();
        }
    }

    public override void Send(int index, ReadOnlySpan<byte> packet)
    {
        if (!SessionWire.Send(server, packet, peers[index]))
            throw new IOException("Short view datagram");
    }

    public override void Pump(float milliseconds)
    {
        ReceiveRange(0, clients.Length);
        DrainAcks();
    }

    public void ReceiveRange(int first, int end)
    {
        Span<byte> buffer = stackalloc byte[1200];
        Span<byte> ack = stackalloc byte[8];
        for (int i = first; i < end; i++)
        {
            Socket client = clients[i];
            // One budgeted view per tick. Avoid querying Available twice per
            // player on the fast path, and never wait on a slow receiver.
            int size = client.Receive(buffer, SocketFlags.None, out var error);
            if (error == SocketError.WouldBlock) continue;
            if (error != SocketError.Success) throw new SocketException((int)error);
            int key = Readers[i].Apply(buffer[..size]);
            if (key < 0) continue;
            BinaryPrimitives.WriteInt32LittleEndian(ack, i);
            BinaryPrimitives.WriteInt32LittleEndian(ack[4..], key);
            if (client.Send(ack) != ack.Length) throw new IOException("Short key ACK");
        }
    }

    public void DrainAcks()
    {
        Span<byte> buffer = stackalloc byte[1200];
        while (server.Available > 0)
        {
            if (server.ReceiveFrom(buffer, SocketFlags.None, source) != 8) throw new InvalidDataException("ACK length");
            int index = BinaryPrimitives.ReadInt32LittleEndian(buffer);
            if ((uint)index >= clients.Length || !peers[index].Equals(source))
                throw new InvalidDataException("ACK endpoint mismatch");
            Writers[index].Acknowledge(BinaryPrimitives.ReadInt32LittleEndian(buffer[4..]));
        }
    }

    public override void Dispose()
    {
        foreach (var client in clients) client?.Dispose();
        server.Dispose();
    }
}

internal sealed class LiteViews : ViewChannel
{
    private readonly NetManager server;
    private readonly NetManager[] clients;
    private readonly NetPeer[] peers;
    private readonly EventBasedNetListener incoming = new();
    private readonly EventBasedNetListener outgoing = new();
    private readonly Dictionary<int, int> byPort = [];
    private Exception? receiveError;

    public LiteViews(int start, int count) : base(start, count)
    {
        clients = new NetManager[count];
        peers = new NetPeer[count];
        incoming.ConnectionRequestEvent += request => request.AcceptIfKey("views");
        incoming.PeerConnectedEvent += peer =>
        {
            int index = byPort[peer.Port];
            peer.Tag = index;
            peers[index] = peer;
        };
        incoming.NetworkReceiveEvent += OnAck;
        outgoing.NetworkReceiveEvent += OnView;
        server = Bind(incoming);
    }

    private static NetManager Bind(EventBasedNetListener listener)
    {
        var manager = new NetManager(listener)
        {
            IPv6Enabled = false,
            AutoRecycle = true,
            UnsyncedEvents = true,
            MaxPacketPerManualReceive = 0,
            PingInterval = 60000,
            DisconnectTimeout = 120000,
        };
        if (!manager.StartInManualMode(IPAddress.Loopback, IPAddress.IPv6Loopback, 0))
            throw new IOException("LiteNetLib loopback bind failed");
        return manager;
    }

    public override void Open()
    {
        var endpoint = Transport.Local(server.LocalPort);
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < clients.Length; i++)
        {
            var client = Bind(outgoing);
            client.MaxPacketPerManualReceive = 1;
            clients[i] = client;
            byPort.Add(client.LocalPort, i);
            var remote = client.Connect(endpoint, "views");
            remote.Tag = i;
            while (peers[i] == null || remote.ConnectionState != ConnectionState.Connected)
            {
                server.PollEvents();
                client.PollEvents();
                if (timer.Elapsed.TotalSeconds > 45)
                    throw new TimeoutException($"LiteNetLib handshake stalled at {i}/{clients.Length}");
            }
        }
    }

    private void OnView(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        // Library receive loops catch callback exceptions. Surface any failed
        // validation explicitly after pumping, including the original cause.
        try
        {
            int index = (int)peer.Tag;
            int key = Readers[index].Apply(reader.GetRemainingBytesSpan());
            if (key < 0) return;
            Span<byte> ack = stackalloc byte[8];
            BinaryPrimitives.WriteInt32LittleEndian(ack, index);
            BinaryPrimitives.WriteInt32LittleEndian(ack[4..], key);
            peer.Send(ack, DeliveryMethod.Unreliable);
        }
        catch (Exception error)
        {
            receiveError ??= error;
        }
    }

    private void OnAck(NetPeer peer, NetPacketReader reader, byte channel, DeliveryMethod method)
    {
        var bytes = reader.GetRemainingBytesSpan();
        if (bytes.Length != 8 || BinaryPrimitives.ReadInt32LittleEndian(bytes) != (int)peer.Tag)
        {
            receiveError ??= new InvalidDataException("LiteNetLib ACK endpoint mismatch");
            return;
        }
        Writers[(int)peer.Tag].Acknowledge(BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]));
    }

    public override void Send(int index, ReadOnlySpan<byte> packet) =>
        peers[index].Send(packet, DeliveryMethod.Unreliable);

    public override void Pump(float milliseconds)
    {
        server.ManualUpdate(milliseconds);
        foreach (var client in clients)
        {
            client.PollEvents();
            client.ManualUpdate(milliseconds);
        }
        server.PollEvents();
        if (receiveError != null) throw new InvalidDataException("LiteNetLib receive failed", receiveError);
    }

    public override void Dispose()
    {
        foreach (var client in clients) client?.Stop(false);
        server.Stop(false);
    }
}
