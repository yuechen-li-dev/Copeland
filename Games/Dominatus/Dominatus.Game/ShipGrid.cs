using System.Numerics;

namespace Dominatus.Game;

// A snapshot is valid from the first captain decision through the last
// clearance measurement. Commit changes positions only after those reads.
internal sealed class ShipGrid
{
    private const int Size = 24;
    private readonly Ship[] ships;
    private readonly int[] heads;
    private readonly int[] next;
    private readonly int[] nearby;
    private readonly ulong[] members;
    private readonly Vector3 origin;
    private readonly int width;
    private readonly int height;
    private readonly int depth;
    private readonly bool exhaustive;
    private readonly List<int> dominion = [];
    private readonly List<int> collective = [];
    private readonly int[] factionHeads;
    private readonly int[] nextFriendly;
    private readonly Vector3[] minimum;
    private readonly Vector3[] maximum;

    public float MaxRadius { get; }
    public float MaxSpeed { get; }

    public ShipGrid(Ship[] ships, Vector3 limits, bool exhaustive)
    {
        this.ships = ships;
        this.exhaustive = exhaustive;
        origin = -limits;
        width = (int)(2 * limits.X / Size) + 1;
        height = (int)(2 * limits.Y / Size) + 1;
        depth = (int)(2 * limits.Z / Size) + 1;
        heads = new int[width * height * depth];
        factionHeads = new int[heads.Length * 2];
        minimum = new Vector3[factionHeads.Length];
        maximum = new Vector3[factionHeads.Length];
        nextFriendly = new int[ships.Length];
        next = new int[ships.Length];
        nearby = new int[ships.Length];
        members = new ulong[(ships.Length + 63) / 64];
        foreach (var ship in ships)
        {
            MaxRadius = Math.Max(MaxRadius, ship.Radius);
            MaxSpeed = Math.Max(MaxSpeed, ship.Spec.Speed * 3.5f);
        }
    }

    public void Rebuild()
    {
        Array.Fill(heads, -1);
        Array.Fill(factionHeads, -1);
        dominion.Clear();
        collective.Clear();
        foreach (var ship in ships)
        {
            if (!ship.Alive) continue;
            var p = (ship.Position - origin) / Size;
            int x = Math.Clamp((int)p.X, 0, width - 1);
            int y = Math.Clamp((int)p.Y, 0, height - 1);
            int z = Math.Clamp((int)p.Z, 0, depth - 1);
            int cell = (z * height + y) * width + x;
            next[ship.Id] = heads[cell];
            heads[cell] = ship.Id;

            int bucket = ship.Blue ? cell : cell + heads.Length;
            nextFriendly[ship.Id] = factionHeads[bucket];
            if (factionHeads[bucket] < 0)
            {
                (ship.Blue ? dominion : collective).Add(bucket);
                minimum[bucket] = maximum[bucket] = ship.Position;
            }
            else
            {
                minimum[bucket] = Vector3.Min(minimum[bucket], ship.Position);
                maximum[bucket] = Vector3.Max(maximum[bucket], ship.Position);
            }
            factionHeads[bucket] = ship.Id;
        }
    }

    // During approach a radius extending to the last enemy can include
    // hundreds of allies. Prune occupied enemy cells by their tight bounds.
    public Ship? NearestEnemy(Ship ship, Ship? previous, out float distance)
    {
        Ship? nearest = null;
        float best = float.PositiveInfinity;
        if (exhaustive)
        {
            foreach (var other in ships)
                if (other.Alive && other.Blue != ship.Blue)
                    Consider(other);
        }
        else
        {
            if (previous is { Alive: true }) Consider(previous);
            foreach (int cell in ship.Blue ? collective : dominion)
            {
                var closest = Vector3.Clamp(ship.Position, minimum[cell], maximum[cell]);
                if (Vector3.Distance(ship.Position, closest) > best) continue;
                for (int id = factionHeads[cell]; id >= 0; id = nextFriendly[id])
                    Consider(ships[id]);
            }
        }
        distance = best;
        return nearest;

        void Consider(Ship other)
        {
            float gap = Vector3.Distance(ship.Position, other.Position);
            if (gap < best || (gap == best && nearest != null && other.Id < nearest.Id))
            {
                best = gap;
                nearest = other;
            }
        }
    }

    // Results occupy shared scratch until the next query. The bit set restores
    // stable ID order across cell boundaries, including tied threats.
    public ReadOnlySpan<int> Query(Ship ship, float radius)
    {
        int count = 0;
        if (exhaustive || float.IsPositiveInfinity(radius))
        {
            foreach (var other in ships)
                if (other.Alive && other != ship)
                    nearby[count++] = other.Id;
            return nearby.AsSpan(0, count);
        }

        var center = ship.Position - origin;
        var extent = new Vector3(radius + .001f);
        var lo = Vector3.Max((center - extent) / Size, Vector3.Zero);
        var hi = Vector3.Min((center + extent) / Size, new Vector3(width - 1, height - 1, depth - 1));
        float squared = extent.X * extent.X;
        Array.Clear(members);
        for (int z = (int)lo.Z; z <= (int)hi.Z; z++)
        for (int y = (int)lo.Y; y <= (int)hi.Y; y++)
        {
            int row = (z * height + y) * width;
            for (int x = (int)lo.X; x <= (int)hi.X; x++)
            {
                for (int id = heads[row + x]; id >= 0; id = next[id])
                {
                    if (id != ship.Id && Vector3.DistanceSquared(ship.Position, ships[id].Position) <= squared)
                        members[id >> 6] |= 1UL << (id & 63);
                }
            }
        }
        for (int word = 0; word < members.Length; word++)
        {
            ulong bits = members[word];
            while (bits != 0)
            {
                nearby[count++] = word * 64 + BitOperations.TrailingZeroCount(bits);
                bits &= bits - 1;
            }
        }
        return nearby.AsSpan(0, count);
    }
}
