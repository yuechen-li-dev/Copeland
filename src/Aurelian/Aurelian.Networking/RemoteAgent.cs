using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Aurelian.World.Agents;

namespace Aurelian.Networking;

/// <summary>Single-threaded client. Pump independently of the controller's decision rate.</summary>
public sealed class RemoteAgent<TView, TIntent, TResult> : IDisposable
{
    private readonly Socket socket;
    private readonly SeatInvitation ticket;
    private readonly ISessionCodec<TView, TIntent>? codec;
    private byte[]? command;
    private long lastSend;
    private long lastHello;
    private long hello;
    private bool disposed;

    public RemoteAgent(IPEndPoint server, SeatInvitation ticket, Func<TIntent, IntentRule?> describe,
        ISessionCodec<TView, TIntent>? codec = null)
    {
        ArgumentNullException.ThrowIfNull(describe);
        if (ticket.Binding == Guid.Empty || ticket.Secret is not { Length: 32 })
            throw new ArgumentException("Invalid seat invitation.", nameof(ticket));
        this.ticket = ticket with { Secret = ticket.Secret.ToArray() };
        this.codec = codec;
        Channel = new(ticket.Seat, describe, Submit);
        socket = new Socket(server.AddressFamily, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
        try
        {
            socket.Connect(server);
            Pump();
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public AgentChannel<TView, TIntent, TResult> Channel { get; }
    public long Retries { get; private set; }

    private void Send(byte[] packet)
    {
        socket.Send(packet, SocketFlags.None, out SocketError error);
        if (error != SocketError.Success && !SessionWire.Transient(error))
            throw new SocketException((int)error);
    }

    private void Submit(Submission<TIntent> intent, IntentDelivery delivery)
    {
        byte[] packet = SessionWire.Intent(ticket, intent, codec);
        Send(packet);
        if (delivery == IntentDelivery.OrderedCommand)
        {
            command = packet;
            lastSend = Stopwatch.GetTimestamp();
        }
    }

    public void Pump()
    {
        Span<byte> buffer = stackalloc byte[SessionWire.Limit + 1];
        for (int i = 0; i < 64; i++)
        {
            int size = socket.Receive(buffer, SocketFlags.None, out var error);
            if (error == SocketError.MessageSize) continue;
            if (SessionWire.Transient(error)) break;
            if (error != SocketError.Success) throw new SocketException((int)error);
            var packet = buffer[..size];
            if (!SessionWire.Authenticate(ticket, packet, out var kind)) continue;
            if (SessionWire.ReadView(ticket, kind, packet, codec, out var view))
                Channel.Observe(view);
            if (kind == PacketKind.Receipt && SessionWire.TryRead(packet, out CommandReceipt<TResult> receipt))
            {
                Channel.Complete(receipt);
                if (!Channel.CommandPending) command = null;
            }
        }

        long now = Stopwatch.GetTimestamp();
        if (hello == 0 || Stopwatch.GetElapsedTime(lastHello, now).TotalMilliseconds >= 100)
        {
            Send(SessionWire.Encode(ticket, PacketKind.Hello, ++hello));
            lastHello = now;
        }
        if (command != null && Stopwatch.GetElapsedTime(lastSend, now).TotalMilliseconds >= 50)
        {
            Send(command);
            Retries++;
            lastSend = now;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            // A lost leave is covered by the authority's heartbeat timeout.
            Send(SessionWire.Encode(ticket, PacketKind.Leave, ++hello));
        }
        finally
        {
            Channel.Close();
            socket.Dispose();
        }
    }
}
