using System.Runtime.InteropServices;

namespace Aurelian.NetworkLab;

// One immutable read phase per tick. Quantized XZ, actor ID, heading and status.
// The local binary fixture is little endian. No engine state or pointer crosses the wire.
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal readonly record struct Entity(int Id, ushort X, ushort Z, ushort Heading, ushort Status);

internal sealed class ReplicaWorld
{
    private const int Side = 64;
    private const int Cells = Side * Side;
    internal const int Buckets = Cells * 2;
    internal static ReadOnlySpan<int> Neighbors =>
        [0, -Side, 1, Side, -1, -Side - 1, -Side + 1, Side + 1, Side - 1];
    private uint[]? routes;
    private readonly Entity[] entities;
    private readonly int[] counts = new int[Buckets];
    private readonly int[] starts = new int[Buckets];
    private readonly int[] members;
    private readonly int players;
    private readonly bool dense;

    public ReplicaWorld(int count, int players, bool dense)
    {
        this.players = players;
        this.dense = dense;
        entities = new Entity[count];
        members = new int[count];
        var random = new Random(211);
        for (int i = 0; i < count; i++)
        {
            ushort x = (ushort)random.Next(65536);
            ushort z = (ushort)random.Next(65536);
            if (dense && i < count / 2)
            {
                x = (ushort)(32768 + x % 3072);
                z = (ushort)(32768 + z % 3072);
            }
            entities[i] = new(i, x, z, (ushort)random.Next(65536), (ushort)(i % 100));
        }
    }

    public Entity At(int index) => entities[index];

    private static int Cell(Entity e) => (e.Z >> 10) * Side + (e.X >> 10);
    private int Bucket(Entity e) => Cell(e) + (e.Id < players ? 0 : Cells);

    public void Advance(int tick)
    {
        routes = null;
        Array.Clear(counts);
        for (int i = 0; i < entities.Length; i++)
        {
            ref Entity e = ref entities[i];
            if (i < players || i % 5 == 0)
            {
                ushort x = unchecked((ushort)(e.X + 1 + (i & 7)));
                ushort z = unchecked((ushort)(e.Z + (i % 7) - 3));
                if (dense && i < entities.Length / 2)
                {
                    x = (ushort)(32768 + (x - 32768) % 3072);
                    z = (ushort)(32768 + (z - 32768 + 3072) % 3072);
                }
                e = e with { X = x, Z = z, Heading = (ushort)(e.Heading + 1) };
            }
            if ((i + tick) % 101 == 0) e = e with { Status = (ushort)((e.Status + 1) % 100) };
            counts[Bucket(e)]++;
        }

        int offset = 0;
        for (int i = 0; i < counts.Length; i++)
        {
            starts[i] = offset;
            offset += counts[i];
            counts[i] = 0;
        }
        // Stable ID ordering inside a cell, including after boundary crossings.
        foreach (Entity e in entities)
        {
            int bucket = Bucket(e);
            members[starts[bucket] + counts[bucket]++] = e.Id;
        }
    }

    public Signals Observe(int observer, int tick)
    {
        int cell = Cell(entities[observer]);
        Signals flags = Signals.None;
        if (counts[cell] >= 100) flags |= Signals.Crowded;
        // Scripted interest and bandwidth events, independent of transport speed.
        int phase = (tick + observer * 17) % 160;
        if (phase < 40) flags |= Signals.Focus;
        if (phase is >= 30 and < 50) flags |= Signals.Limited;
        return flags;
    }

    public static int Slots(Priority priority) => priority switch
    {
        Priority.Conserve => 16,
        Priority.Crowd => 32,
        Priority.Track => 48,
        _ => 64,
    };

    // Every fourth world object is private to one of four teams. Players
    // remain public. Check access even if the last key included this slot.
    private bool Visible(int observer, int id) =>
        id < players || (id & 3) != 0 || ((id >> 2) & 3) == (observer & 3);

    internal static uint SampleHash(int observer) => unchecked((uint)observer * 2654435761u);

    private int SampleStart(int observer, int bucket, bool actors)
    {
        uint hash = SampleHash(observer);
        int length = counts[bucket];
        if (length <= 16) return (int)(hash % length);

        // Anchor to a stable ID. Hashing modulo a changing population used
        // to replace a whole slice whenever a single actor crossed a boundary.
        int first = actors ? 0 : players;
        int range = actors ? players : entities.Length - players;
        int anchor = first + (int)(hash % range);
        int index = Array.BinarySearch(members, starts[bucket], length, anchor);
        if (index < 0) index = ~index;
        int offset = index - starts[bucket];
        return offset == length ? 0 : offset;
    }

    internal void CopyRouteInput(Span<int> input)
    {
        for (int i = 0; i < players; i++) input[i] = Cell(entities[i]);
        counts.CopyTo(input[players..]);
        starts.CopyTo(input[(players + Buckets)..]);
        members.CopyTo(input[(players + 2 * Buckets)..]);
    }

    internal void UseRoutes(uint[] result, bool verify)
    {
        if (result.Length != players * 18) throw new ArgumentException("Invalid route count");
        if (verify)
        {
            for (int index = 0; index < result.Length; index++)
            {
                int observer = index / 18;
                int cell = Cell(entities[observer]);
                int neighbor = cell + Neighbors[index % 9];
                bool actors = index % 18 < 9;
                int bucket = neighbor + (actors ? 0 : Cells);
                int expected = 0;
                if ((uint)neighbor < Cells && Math.Abs(neighbor % Side - cell % Side) <= 1 && counts[bucket] > 0)
                    expected = SampleStart(observer, bucket, actors);
                if (result[index] != expected)
                    throw new InvalidDataException($"Route {index} expected {expected}, got {result[index]}");
            }
        }
        routes = result;
    }

    public int Select(int observer, Priority priority, Span<Entity> view, out int inspected)
    {
        int cell = Cell(entities[observer]);
        int limit = Slots(priority);
        view[0] = entities[observer];
        int used = 1;
        inspected = 0;
        // Local players first during a chase or crowd. Exploration first reserves
        // room for world objects. Sampling bounds work even when thousands share a cell.
        ReadOnlySpan<int> offsets = Neighbors;
        for (int pass = 0; pass < 2 && used < limit; pass++)
        {
            bool actors = priority == Priority.Explore ? pass == 1 : pass == 0;
            int passLimit = priority == Priority.Explore && pass == 0 ? limit - 12 : limit;
            int route = observer * 18 + (actors ? 0 : 9);
            for (int slot = 0; slot < offsets.Length; slot++)
            {
                int delta = offsets[slot];
                int neighbor = cell + delta;
                if ((uint)neighbor >= Cells || Math.Abs(neighbor % Side - cell % Side) > 1) continue;
                int bucket = neighbor + (actors ? 0 : Cells);
                int length = counts[bucket];
                if (length == 0) continue;
                int start = routes == null ? SampleStart(observer, bucket, actors) : (int)routes[route + slot];
                int take = Math.Min(length, delta == 0 ? 16 : 8);
                take = Math.Min(take, passLimit - used);
                for (int j = 0; j < take; j++)
                {
                    int id = members[starts[bucket] + (start + j) % length];
                    inspected++;
                    if (id == observer || !Visible(observer, id)) continue;
                    view[used++] = entities[id];
                    if (used == limit) return used;
                }
                if (used >= passLimit) break;
            }
        }
        return used;
    }
}
