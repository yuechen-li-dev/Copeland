global using System.Diagnostics;
global using System.Net;
global using System.Net.Sockets;
global using System.Buffers.Binary;

namespace Aurelian.NetworkLab;

internal enum Traffic : byte { Input, Snapshot, Command }

internal delegate void Receive(ReadOnlySpan<byte> frame);

// One real loopback connection. Both ends use the same monotonic clock.
internal interface ILink : IAsyncDisposable
{
    Task Open(Receive receive, Func<int, int> route);
    ValueTask Send(byte[] frame, Traffic traffic);
    void BeginMeasurement() { }
    void EndTick(int tick) { }
    void Drain() { }
    object? Diagnostics() => null;
}

internal static class Transport
{
    public static ILink Create(string name) => name switch
    {
        "udp" => new UdpLink(),
        "udp-ack" => new AckLink(),
        "tcp" => new TcpLink(),
        "quic" when OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()
            => new QuicLink(),
        "signalr" => new SignalLink(),
        "lite" => new LiteLink(),
        "lite-tick" => new LiteLink(wakeOnce: true),
        "packed" => new PackedLink(PolicyMode.Direct),
        "packed-frame" => new PackedLink(PolicyMode.Frame),
        "packed-tick" => new PackedLink(PolicyMode.Tick),
        "packed-event" => new PackedLink(PolicyMode.Event),
        "valve" => new ValveLink(),
        "valve-fast" => new ValveLink(rate: 4),
        "valve-spin" => new ValveLink(spin: true),
        _ when name.StartsWith("valve-", StringComparison.Ordinal) => ValveLink.Probe(name),
        _ => throw new ArgumentException($"Unknown link {name}"),
    };

    public static IPEndPoint Local(int port = 0) => new(IPAddress.Loopback, port);

    public static Socket Datagram()
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.ReceiveBufferSize = 1 << 20;
        socket.Bind(Local());
        return socket;
    }

    public static int Port(Socket socket) => ((IPEndPoint)socket.LocalEndPoint!).Port;
}
