using System.Numerics;
using System.Runtime.InteropServices;

namespace Aurelian.NetworkLab;

// A delta always refers to a complete, acknowledged key. Losing a delta cannot
// poison its successor. A missing key ACK forces another full snapshot.
internal sealed class SnapshotWriter
{
    private readonly Entity[] baseline = new Entity[64];
    private int key = -1;
    private int acknowledged = -1;

    public void Acknowledge(int tick)
    {
        if (tick == key) acknowledged = tick;
    }

    public int Write(int observer, int tick, ReadOnlySpan<Entity> view, Span<byte> packet,
        bool deltas, out bool full, out uint digest)
    {
        if (view.Length is < 1 or > 64 || view[0].Id != observer) throw new InvalidDataException("Invalid view");
        full = !deltas || key < 0 || acknowledged != key || (tick + observer) % 20 == 0;
        digest = SnapshotReader.Digest(view);
        BinaryPrimitives.WriteInt32LittleEndian(packet, observer);
        BinaryPrimitives.WriteInt32LittleEndian(packet[4..], tick);
        BinaryPrimitives.WriteInt32LittleEndian(packet[8..], full ? tick : key);
        BinaryPrimitives.WriteUInt32LittleEndian(packet[12..], digest);
        packet[16] = (byte)view.Length;
        if (full)
        {
            key = tick;
            view.CopyTo(baseline);
            baseline.AsSpan(view.Length).Clear();
            var bytes = MemoryMarshal.AsBytes(view);
            bytes.CopyTo(packet[17..]);
            return 17 + bytes.Length;
        }

        ulong changed = 0;
        ulong compact = 0;
        int offset = 33;
        for (int i = 0; i < view.Length; i++)
        {
            Entity e = view[i];
            Entity b = baseline[i];
            if (e == b) continue;
            changed |= 1UL << i;
            int dx = e.X - b.X;
            int dz = e.Z - b.Z;
            int turn = e.Heading - b.Heading;
            int status = e.Status - b.Status;
            if (e.Id == b.Id && Fits(dx) && Fits(dz) && Fits(turn) && Fits(status))
            {
                compact |= 1UL << i;
                packet[offset++] = (byte)dx;
                packet[offset++] = (byte)dz;
                packet[offset++] = (byte)turn;
                packet[offset++] = (byte)status;
            }
            else
            {
                MemoryMarshal.Write(packet[offset..], in e);
                offset += 12;
            }
        }
        BinaryPrimitives.WriteUInt64LittleEndian(packet[17..], changed);
        BinaryPrimitives.WriteUInt64LittleEndian(packet[25..], compact);
        return offset;
    }

    private static bool Fits(int number) => number is >= -128 and <= 127;
}

internal sealed class SnapshotReader(int observer)
{
    private readonly Entity[] baseline = new Entity[64];
    private int key = -1;
    public int LastTick { get; private set; } = -1;
    public int Received { get; private set; }
    public int Stale { get; private set; }
    public int MissingKey { get; private set; }
    public uint LastDigest { get; private set; }

    // Diagnostic checksum for comparing reconstructed slot order and all fields.
    public static uint Digest(ReadOnlySpan<Entity> view)
    {
        uint value = 2166136261;
        foreach (uint word in MemoryMarshal.Cast<Entity, uint>(view))
            value = unchecked((value ^ word) * 16777619);
        return value;
    }

    // Return the key tick to acknowledge, or -1 for no reply.
    public int Apply(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 17 || BinaryPrimitives.ReadInt32LittleEndian(packet) != observer)
            throw new InvalidDataException("Snapshot routed to the wrong observer");
        int tick = BinaryPrimitives.ReadInt32LittleEndian(packet[4..]);
        int basis = BinaryPrimitives.ReadInt32LittleEndian(packet[8..]);
        uint digest = BinaryPrimitives.ReadUInt32LittleEndian(packet[12..]);
        int count = packet[16];
        if (count is < 1 or > 64 || basis < 0 || basis > tick) throw new InvalidDataException("Invalid snapshot header");
        if (tick <= LastTick)
        {
            Stale++;
            return -1;
        }

        Span<Entity> view = stackalloc Entity[count];
        if (basis == tick)
        {
            if (packet.Length != 17 + 12 * count) throw new InvalidDataException("Invalid key size");
            MemoryMarshal.Cast<byte, Entity>(packet[17..]).CopyTo(view);
        }
        else
        {
            if (basis != key)
            {
                MissingKey++;
                return -1;
            }
            if (packet.Length < 33) throw new InvalidDataException("Truncated delta");
            ulong changed = BinaryPrimitives.ReadUInt64LittleEndian(packet[17..]);
            ulong compact = BinaryPrimitives.ReadUInt64LittleEndian(packet[25..]);
            if ((compact & ~changed) != 0 || (count < 64 && (changed >> count) != 0))
                throw new InvalidDataException("Invalid delta mask");
            int length = 33 + BitOperations.PopCount(changed) * 12 - BitOperations.PopCount(compact) * 8;
            if (packet.Length != length) throw new InvalidDataException("Invalid delta size");
            baseline.AsSpan(0, count).CopyTo(view);
            int offset = 33;
            while (changed != 0)
            {
                int i = BitOperations.TrailingZeroCount(changed);
                changed &= changed - 1;
                if ((compact & (1UL << i)) == 0)
                {
                    view[i] = MemoryMarshal.Read<Entity>(packet[offset..]);
                    offset += 12;
                    continue;
                }
                Entity b = view[i];
                view[i] = new Entity(b.Id,
                    (ushort)(b.X + (sbyte)packet[offset++]), (ushort)(b.Z + (sbyte)packet[offset++]),
                    (ushort)(b.Heading + (sbyte)packet[offset++]), (ushort)(b.Status + (sbyte)packet[offset++]));
            }
        }
        if (view[0].Id != observer || Digest(view) != digest)
            throw new InvalidDataException("Replica differs from the authoritative view");
        if (basis == tick)
        {
            key = tick;
            view.CopyTo(baseline);
            baseline.AsSpan(count).Clear();
        }
        LastDigest = digest;
        LastTick = tick;
        Received++;
        return basis == tick ? tick : -1;
    }
}
