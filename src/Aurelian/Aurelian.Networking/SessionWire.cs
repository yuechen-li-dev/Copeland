using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aurelian.World.Agents;

namespace Aurelian.Networking;

/// <summary>Deliver over a trusted channel. The secret grants control of this one assignment.</summary>
public sealed record SeatInvitation(SeatLease Seat, Guid Binding, byte[] Secret)
{
    public override string ToString() => $"Seat invitation for {Seat.ActorId} generation {Seat.Generation}";
}

internal enum PacketKind : byte { Hello = 1, View, Intent, Receipt, Leave, PackedView, PackedIntent }

internal static partial class SessionWire
{
    public const int Limit = 1200;
    private const int Header = 21;
    private const int Tag = 32;
    private static readonly JsonSerializerOptions Json = new()
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16,
    };

    public static byte[] Encode<T>(SeatInvitation ticket, PacketKind kind, T value)
    {
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        return Sign(ticket, kind, payload);
    }

    private static byte[] Sign(SeatInvitation ticket, PacketKind kind, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > Limit - Header - Tag)
            throw new InvalidDataException("Session message exceeds the 1,200-byte datagram budget.");
        var result = new byte[Header + payload.Length + Tag];
        "AUN3"u8.CopyTo(result);
        result[4] = (byte)kind;
        ticket.Binding.TryWriteBytes(result.AsSpan(5));
        payload.CopyTo(result.AsSpan(Header));
        HMACSHA256.HashData(ticket.Secret, result.AsSpan(0, result.Length - Tag), result.AsSpan(result.Length - Tag));
        return result;
    }

    public static Guid Binding(ReadOnlySpan<byte> packet)
    {
        if (packet.Length is <= Header + Tag or > Limit || !packet[..4].SequenceEqual("AUN3"u8))
            return Guid.Empty;
        return new Guid(packet.Slice(5, 16));
    }

    public static bool Authenticate(SeatInvitation ticket, ReadOnlySpan<byte> packet, out PacketKind kind)
    {
        kind = default;
        if (Binding(packet) != ticket.Binding || ticket.Binding == Guid.Empty) return false;
        Span<byte> tag = stackalloc byte[Tag];
        HMACSHA256.HashData(ticket.Secret, packet[..^Tag], tag);
        if (!CryptographicOperations.FixedTimeEquals(tag, packet[^Tag..])) return false;
        kind = (PacketKind)packet[4];
        return true;
    }

    public static bool TryRead<T>(ReadOnlySpan<byte> packet, out T result) where T : struct
    {
        try
        {
            result = JsonSerializer.Deserialize<T>(packet[Header..^Tag], Json);
            return true;
        }
        catch (JsonException)
        {
            result = default;
            return false;
        }
    }

    internal static Socket Open(IPEndPoint address)
    {
        var socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Blocking = false;
            socket.ReceiveBufferSize = 1 << 20;
            socket.Bind(address);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    // A full send queue drops replaceable views. Commands are retried by their sender.
    internal static bool Send(Socket socket, ReadOnlySpan<byte> packet, SocketAddress destination)
    {
        try
        {
            return socket.SendTo(packet, SocketFlags.None, destination) == packet.Length;
        }
        catch (SocketException e) when (Transient(e.SocketErrorCode))
        {
            return false;
        }
    }

    internal static bool Transient(SocketError error) =>
        error is SocketError.WouldBlock or SocketError.NoBufferSpaceAvailable or
            SocketError.ConnectionReset or SocketError.ConnectionRefused;
}
