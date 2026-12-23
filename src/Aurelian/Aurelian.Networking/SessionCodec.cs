using System.Buffers.Binary;

namespace Aurelian.Networking;

/// <summary>Optional matched payload format on both endpoints. Writers return
/// the exact length and must reject oversize values. Readers must return false
/// for malformed or trailing data. The session owns leases, revisions and tags.</summary>
public interface ISessionCodec<TView, TIntent>
{
    int WriteView(TView value, Span<byte> destination);
    int WriteIntent(TIntent value, Span<byte> destination);
    bool ReadView(ReadOnlySpan<byte> source, out TView value);
    bool ReadIntent(ReadOnlySpan<byte> source, out TIntent value);
}

internal static partial class SessionWire
{
    // The authenticated binding already identifies one exact seat and generation.
    // A packed packet contains revision, observed tick, optional sequence, payload.
    private const int ViewPrefix = 24;
    private const int IntentPrefix = 32;

    internal static byte[] View<TView, TIntent>(SeatInvitation ticket, IssuedView<TView> view,
        ISessionCodec<TView, TIntent>? codec)
    {
        if (codec == null) return Encode(ticket, PacketKind.View, view);
        Span<byte> data = stackalloc byte[Limit - Header - Tag];
        data.Clear();
        view.Revision.TryWriteBytes(data);
        BinaryPrimitives.WriteInt64LittleEndian(data[16..], view.Observation.Tick);
        int length = codec.WriteView(view.Observation.View, data[ViewPrefix..]);
        return Pack(ticket, PacketKind.PackedView, data, ViewPrefix, length);
    }

    internal static byte[] Intent<TView, TIntent>(SeatInvitation ticket, Submission<TIntent> submission,
        ISessionCodec<TView, TIntent>? codec)
    {
        if (codec == null) return Encode(ticket, PacketKind.Intent, submission);
        Span<byte> data = stackalloc byte[Limit - Header - Tag];
        data.Clear();
        submission.Revision.TryWriteBytes(data);
        BinaryPrimitives.WriteInt64LittleEndian(data[16..], submission.Request.ObservedTick);
        BinaryPrimitives.WriteInt64LittleEndian(data[24..], submission.Request.Sequence);
        int length = codec.WriteIntent(submission.Request.Intent, data[IntentPrefix..]);
        return Pack(ticket, PacketKind.PackedIntent, data, IntentPrefix, length);
    }

    private static byte[] Pack(SeatInvitation ticket, PacketKind kind, Span<byte> data, int prefix, int length)
    {
        if ((uint)length > data.Length - prefix)
            throw new InvalidDataException("Invalid session payload length.");
        return Sign(ticket, kind, data[..(prefix + length)]);
    }

    internal static bool ReadView<TView, TIntent>(SeatInvitation ticket, PacketKind kind, ReadOnlySpan<byte> packet,
        ISessionCodec<TView, TIntent>? codec, out IssuedView<TView> view)
    {
        view = default;
        if (codec == null) return kind == PacketKind.View && TryRead(packet, out view);
        if (kind != PacketKind.PackedView || packet.Length < Header + ViewPrefix + Tag) return false;
        var data = packet[Header..^Tag];
        if (!codec.ReadView(data[ViewPrefix..], out var payload)) return false;
        long tick = BinaryPrimitives.ReadInt64LittleEndian(data[16..]);
        view = new(new(ticket.Seat, tick, payload), new Guid(data[..16]));
        return true;
    }

    internal static bool ReadIntent<TView, TIntent>(SeatInvitation ticket, PacketKind kind, ReadOnlySpan<byte> packet,
        ISessionCodec<TView, TIntent>? codec, out Submission<TIntent> submission)
    {
        submission = default;
        if (codec == null) return kind == PacketKind.Intent && TryRead(packet, out submission);
        if (kind != PacketKind.PackedIntent || packet.Length < Header + IntentPrefix + Tag) return false;
        var data = packet[Header..^Tag];
        if (!codec.ReadIntent(data[IntentPrefix..], out var payload)) return false;
        long tick = BinaryPrimitives.ReadInt64LittleEndian(data[16..]);
        long sequence = BinaryPrimitives.ReadInt64LittleEndian(data[24..]);
        submission = new(new(ticket.Seat, tick, sequence, payload), new Guid(data[..16]));
        return true;
    }
}
