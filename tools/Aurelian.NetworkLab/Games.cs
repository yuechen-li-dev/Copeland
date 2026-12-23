using LiteNetLib;
using Valve.Sockets;
using ConnectionState = Valve.Sockets.ConnectionState;

namespace Aurelian.NetworkLab;

internal sealed class LiteLink : ILink
{
    private readonly NetManager server;
    private readonly NetManager client;
    private readonly TaskCompletionSource connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly EventBasedNetListener listener = new();
    private NetPeer? peer;

    private readonly bool wakeOnce;

    public LiteLink(bool wakeOnce = false)
    {
        this.wakeOnce = wakeOnce;
        listener.ConnectionRequestEvent += request => request.AcceptIfKey("loopback");
        var outbound = new EventBasedNetListener();
        outbound.PeerConnectedEvent += _ => connected.TrySetResult();
        client = Manager(outbound);
        server = Manager(listener);
    }

    private static NetManager Manager(EventBasedNetListener events) => new(events)
    {
        UnsyncedEvents = true,
        AutoRecycle = true,
        IPv6Enabled = false,
        UpdateTime = 1,
    };

    public async Task Open(Receive receive, Func<int, int> route)
    {
        listener.NetworkReceiveEvent += (_, reader, _, _) => receive(reader.GetRemainingBytesSpan());
        if (!server.Start(IPAddress.Loopback, IPAddress.IPv6Loopback, 0) ||
            !client.Start(IPAddress.Loopback, IPAddress.IPv6Loopback, 0))
            throw new IOException("LiteNetLib bind failed");
        peer = client.Connect(Transport.Local(route(server.LocalPort)), "loopback");
        await connected.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    public ValueTask Send(byte[] frame, Traffic traffic)
    {
        var method = traffic == Traffic.Command ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Unreliable;
        peer!.Send(frame, method);
        if (!wakeOnce) client.TriggerUpdate();
        return ValueTask.CompletedTask;
    }

    public void EndTick(int tick)
    {
        if (wakeOnce) client.TriggerUpdate();
    }

    public ValueTask DisposeAsync()
    {
        client.Stop();
        server.Stop();
        return ValueTask.CompletedTask;
    }
}

internal sealed class ValveLink : ILink
{
    private readonly NetworkingSockets api;
    private readonly NetworkingUtils utils;
    private readonly MessageCallback onMessage;
    private readonly StatusCallback onStatus;
    private Receive receive = null!;
    private uint listener;
    private uint client;
    private uint server;
    private bool connected;
    private volatile bool stopping;
    private readonly bool spin;
    private readonly int rate;
    private readonly ValveProbe? probe;
    private readonly bool caller;
    private readonly bool flush;
    private Task? poll;

    public static ValveLink Probe(string name)
    {
        if (name.Split('-') is not ["valve", var budget, var mode] ||
            mode is not ("spin" or "sleep" or "caller" or "callerSpin" or "flush" or "flushSpin") ||
            !int.TryParse(budget, out int rate) || rate is not (4 or 8 or 16 or 64))
            throw new ArgumentException($"Invalid Valve trial {name}");
        bool spin = mode.EndsWith("spin", StringComparison.OrdinalIgnoreCase);
        return new ValveLink(spin, rate, new ValveProbe(), mode.StartsWith("caller", StringComparison.Ordinal),
            mode.StartsWith("flush", StringComparison.Ordinal));
    }

    public ValveLink(bool spin = false, int rate = 0, ValveProbe? probe = null,
        bool caller = false, bool flush = false)
    {
        this.spin = spin;
        this.rate = rate * 1_000_000;
        this.probe = probe;
        this.caller = caller;
        this.flush = flush;
        if (!Library.Initialize(out var error)) throw new IOException(error);
        api = new NetworkingSockets();
        utils = new NetworkingUtils();
        onStatus = Status;
        onMessage = (in NetworkingMessage message) => receive(message.AsSpan());
        if (!utils.SetStatusCallback(onStatus)) throw new IOException("GNS status callback failed");
    }

    private void Status(ref StatusInfo change)
    {
        ConnectionInfo info = default;
        if (!api.GetConnectionInfo(change.connection, ref info)) return;
        if (info.listenSocket == listener && info.state == ConnectionState.Connecting)
        {
            server = change.connection;
            api.AcceptConnection(server);
        }
        if (change.connection == client && info.state == ConnectionState.Connected) connected = true;
    }

    public Task Open(Receive sink, Func<int, int> route)
    {
        receive = sink;
        Address address = default;
        // GNS requires an explicit port. Retry if another bind wins the race.
        for (int attempt = 0; attempt < 5 && listener == 0; attempt++)
        {
            using (var probe = Transport.Datagram())
                address.SetAddress("127.0.0.1", (ushort)Transport.Port(probe));
            listener = api.CreateListenSocket(ref address);
        }
        if (listener == 0 || !api.GetListenSocketAddress(listener, ref address))
            throw new IOException("GNS bind failed");
        address.SetAddress("127.0.0.1", checked((ushort)route(address.port)));
        client = api.Connect(ref address);
        // Explicitly opt into a high send budget on clean loopback only.
        if (rate != 0 && (!utils.SetConnectionConfigValueInt32(client, ConfigurationValue.SendRateMax, rate)
            || !utils.SetConnectionConfigValueInt32(client, ConfigurationValue.SendRateMin, rate)))
            throw new IOException("GNS send budget rejected");
        var timeout = Stopwatch.StartNew();
        while (!connected || server == 0)
        {
            if (timeout.Elapsed.TotalSeconds > 5) throw new TimeoutException("GNS connect");
            api.RunCallbacks();
            Thread.Sleep(1);
        }
        poll = Task.Factory.StartNew(Pump, TaskCreationOptions.LongRunning);
        return Task.CompletedTask;
    }

    private void Pump()
    {
        using var timer = new Pacer();
        while (!stopping)
        {
            probe?.Poll();
            api.RunCallbacks();
            api.ReceiveMessagesOnConnection(server, onMessage, 256);
            if (spin) Thread.SpinWait(64);
            else timer.WaitUntil(Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4000);
        }
    }

    public void BeginMeasurement() => probe?.Start();

    public void EndTick(int tick)
    {
        if (flush && api.FlushMessagesOnConnection(client) != Result.OK)
            throw new IOException("GNS flush failed");
        probe?.Sample(api, client, rate);
    }

    public object? Diagnostics() => probe?.Report();

    public ValueTask Send(byte[] frame, Traffic traffic)
    {
        var flags = traffic == Traffic.Command ? SendFlags.Reliable : SendFlags.Unreliable;
        if (!flush) flags |= SendFlags.NoNagle;
        if (caller) flags |= SendFlags.UseCurrentThread;
        var status = api.SendMessageToConnection(client, frame, flags);
        if (status != Result.OK) throw new IOException($"GNS send: {status}");
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        stopping = true;
        if (poll != null) await poll;
        if (client != 0) api.CloseConnection(client);
        if (server != 0) api.CloseConnection(server);
        if (listener != 0) api.CloseListenSocket(listener);
        utils.Dispose();
        Library.Deinitialize();
        GC.KeepAlive(onStatus);
    }
}
