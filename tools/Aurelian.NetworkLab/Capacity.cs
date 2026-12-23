using Aurelian.World.Agents;
using System.Text.Json;

namespace Aurelian.NetworkLab;

// A residency and identity check. All clients are live together before the first
// command. A sequential sweep makes the result independent of the machine's burst buffer size.
internal static class Capacity
{
    public static void Run(string protocol, int count, string path)
    {
        if (count is < 1 or > 10000) throw new ArgumentOutOfRangeException(nameof(count));
        if (protocol is not ("tcp" or "udp")) throw new ArgumentException("Expected tcp or udp");
        bool tcp = protocol == "tcp";
        using var process = Process.GetCurrentProcess();
        using var host = Create(tcp);
        host.Bind(Transport.Local());
        if (tcp) host.Listen();
        var address = (IPEndPoint)host.LocalEndPoint!;
        var clients = new List<Socket>();
        var servers = new List<Socket>();
        var seats = new Dictionary<IPEndPoint, AgentSeat>();
        var leases = new List<SeatLease>();
        try
        {
            long baseline = GC.GetTotalMemory(true);
            process.Refresh();
            long resident = process.WorkingSet64;
            var clock = Stopwatch.StartNew();
            for (int i = 0; i < count; i++)
            {
                var client = Create(tcp);
                clients.Add(client);
                client.Connect(address);
                if (tcp)
                {
                    var server = host.Accept();
                    servers.Add(server);
                    server.ReceiveTimeout = 3000;
                    server.NoDelay = true;
                }
                var seat = new AgentSeat($"actor.{i}");
                var kind = (ControllerKind)(i % 4);
                leases.Add(seat.Assign($"participant.{i}", kind));
                seats.Add((IPEndPoint)client.LocalEndPoint!, seat);
            }
            double openMs = clock.Elapsed.TotalMilliseconds;
            long managed = GC.GetTotalMemory(true) - baseline;
            process.Refresh();
            long working = process.WorkingSet64 - resident;

            var message = new byte[32];
            var buffer = new byte[32];
            clock.Restart();
            for (int i = 0; i < count; i++)
            {
                var client = clients[i];
                var server = tcp ? servers[i] : host;
                BinaryPrimitives.WriteInt32LittleEndian(message, i);
                BinaryPrimitives.WriteInt64LittleEndian(message.AsSpan(4), leases[i].Generation);
                Send(client, message);
                EndPoint source = Transport.Local();
                if (tcp)
                {
                    ReadStream(server, buffer);
                    source = server.RemoteEndPoint!;
                }
                else if (server.ReceiveFrom(buffer, ref source) != buffer.Length)
                    throw new IOException("Short datagram");

                var seat = seats[(IPEndPoint)source];
                int id = BinaryPrimitives.ReadInt32LittleEndian(buffer);
                long generation = BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(4));
                var request = new AgentRequest<int>(new($"actor.{id}", generation), 1, 1, id);
                // The server maps the endpoint to its participant. The payload cannot choose the owner.
                var admission = seat.Admit(seat.Owner!, request, IntentDelivery.OrderedCommand, 1, 1);
                if (id != i || admission != Admission.Admitted) throw new InvalidDataException("Misrouted seat");
                if (tcp) Send(server, buffer);
                else if (server.SendTo(buffer, source) != buffer.Length) throw new IOException("Short echo");
                if (tcp) ReadStream(client, buffer);
                else if (client.Receive(buffer) != buffer.Length) throw new IOException("Short reply");
                if (!message.AsSpan().SequenceEqual(buffer)) throw new InvalidDataException("Incorrect echo");
            }
            var result = new
            {
                Protocol = protocol, Peers = seats.Count, Verified = count,
                OpenMs = openMs, SweepMs = clock.Elapsed.TotalMilliseconds,
                ManagedDelta = managed, WorkingSetDelta = working,
            };
            string json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json + "\n");
            Console.WriteLine(json);
        }
        finally
        {
            foreach (var client in clients) client.Dispose();
            foreach (var server in servers) server.Dispose();
        }
    }

    private static Socket Create(bool tcp)
    {
        var socket = tcp
            ? new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true }
            : new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.ReceiveTimeout = 3000;
        socket.SendTimeout = 3000;
        return socket;
    }

    private static void Send(Socket socket, byte[] bytes)
    {
        if (socket.Send(bytes) != bytes.Length) throw new IOException("Short send");
    }

    private static void ReadStream(Socket socket, Span<byte> message)
    {
        while (!message.IsEmpty)
        {
            int read = socket.Receive(message);
            if (read == 0) throw new EndOfStreamException();
            message = message[read..];
        }
    }
}
