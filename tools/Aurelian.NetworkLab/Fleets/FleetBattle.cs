using Aurelian.World.Agents;
using Dominatus.RTSBenchmark.Simulation;

namespace Aurelian.NetworkLab;

internal readonly record struct FleetOrder(ShipActionType Action, int Target);

// ShipState stays authoritative. Commanders own a column of the original
// faction roster, so a fleet draws from multiple ship classes.
internal sealed class FleetBattle : ISessionGame<byte[], FleetOrder, bool>
{
    private readonly record struct Maneuver(float Dx, float Dy, int Target, float Damage);

    // One projection owner per seat. A second publication on the same tick
    // must reproduce the same slice, including during connection retries.
    private struct ContactWindow
    {
        public int Tick;
        public int Start;
        public int Next;
    }

    private readonly ContactWindow[] windows;
    private readonly ShipState[] ships;
    private readonly ShipClassDefinition[] definitions;
    private readonly FleetOrder[] orders;
    private readonly Maneuver[] actions;
    private readonly float[] hits;
    private readonly int[] alive;
    private readonly int[] systemHull;
    private readonly int perFaction;
    private readonly int depth;
    private readonly int systems;
    private readonly int opponents;
    private int tick;

    public bool[] Limited { get; }
    public int[] Accepted { get; }
    public int[] LastOrder { get; }
    public long Shots { get; private set; }
    public long Losses { get; private set; }
    public long Reinforcements { get; private set; }
    public int Population => ships.Length;
    public int Players => orders.Length;
    public int ShipsPerSystem => ships.Length / systems;
    public int FleetSize => depth;

    public FleetBattle(int players, int size, int systems)
    {
        if (players is < 2 or > 10000 || players % 2 != 0 || size is < 1 or > 10 ||
            systems <= 0 || players / 2 % systems != 0)
            throw new ArgumentException("Use two equal factions, 1–10 ships per fleet and equally populated systems.");
        perFaction = players / 2;
        this.systems = systems;
        opponents = perFaction / systems;
        depth = size;
        windows = new ContactWindow[players];
        for (int i = 0; i < players; i++)
        {
            windows[i].Tick = -1;
            windows[i].Next = (int)(ReplicaWorld.SampleHash(i) % (opponents * depth));
        }
        orders = new FleetOrder[players];
        Accepted = new int[players];
        Limited = new bool[players];
        LastOrder = new int[players];
        Array.Fill(LastOrder, -1);
        ships = FleetFactory.CreateFleets(players * size).ToArray();
        definitions = ships.Select(ship => ShipClassDefinition.Get(ship.Class)).ToArray();
        actions = new Maneuver[ships.Length];
        hits = new float[ships.Length];
        alive = new int[2 * systems];
        systemHull = new int[2 * systems];
        for (int i = 0; i < ships.Length; i++)
            Deploy(i);
        Census();
    }

    public static string Actor(int player) => $"fleet.{player:D5}";
    private static int Player(string actor) => int.Parse(actor.AsSpan(6));
    private int Side(int player) => player / perFaction;
    private int SystemOf(int player) => player % systems;
    private int Sector(int player) => Side(player) * systems + SystemOf(player);
    internal int Captain(int index) => index / (perFaction * depth) * perFaction + index % perFaction;
    internal int Ship(int player, int rank) => Side(player) * perFaction * depth + rank * perFaction + player % perFaction;
    private int Enemy(int player, int slot) =>
        (1 - Side(player)) * perFaction + SystemOf(player) + slot % opponents * systems;

    private void Deploy(int index)
    {
        var ship = ships[index];
        var spec = definitions[index];
        float direction = ship.Faction == Faction.Dominion ? -1 : 1;
        ship.X = direction * (6 + index % 11 * .4f);
        ship.Y = (index * 31 % 101 - 50) * .10f;
        ship.Alive = true;
        ship.Hull = spec.Hull;
        ship.ShieldOrCarapace = spec.ShieldOrCarapace;
        ship.CooldownRemaining = index % (spec.CooldownTicks + 1);
    }

    public IntentRule? Describe(FleetOrder order)
    {
        if (order.Target < 0 || order.Target >= Players) return null;
        return order.Action is ShipActionType.FocusFire or ShipActionType.Advance or ShipActionType.Retreat
            ? new IntentRule(IntentDelivery.LatestInput, 8)
            : null;
    }

    public bool Resolve(string actorId, FleetOrder order)
    {
        int player = Player(actorId);
        if (Describe(order) == null || Side(player) == Side(order.Target) ||
            SystemOf(player) != SystemOf(order.Target)) return false;
        orders[player] = order;
        LastOrder[player] = tick;
        Accepted[player]++;
        return true;
    }

    public void ClearInput(string actorId) => orders[Player(actorId)] = default;

    // Each socket worker stages disjoint orders. No ship mutates until the join.
    public void Step(long expected)
    {
        if (expected != tick) throw new InvalidOperationException("Fleet tick mismatch.");
        Array.Clear(hits);
        for (int i = 0; i < ships.Length; i++)
        {
            var ship = ships[i];
            if (!ship.Alive) continue;
            int player = Captain(i);
            var order = orders[player];
            int rank = i / perFaction % depth;
            int targetPlayer = order.Action == ShipActionType.FocusFire
                ? order.Target
                : Enemy(player, player / systems + tick / 8);
            int target = Ship(targetPlayer, rank);
            var enemy = ships[target];
            var spec = definitions[i];
            float dx = enemy.X - ship.X;
            float dy = enemy.Y - ship.Y;
            bool inRange = dx * dx + dy * dy <= spec.Range * spec.Range;
            float damage = 0;
            if (order.Action == ShipActionType.FocusFire && ship.CooldownRemaining == 0 && enemy.Alive && inRange)
                damage = spec.Damage;
            float side = ship.Faction == Faction.Dominion ? -1 : 1;
            float line = order.Action == ShipActionType.Retreat ? 12 : 5;
            float speed = spec.Speed * .1f;
            float lane = (i % 13 - 6) + ((tick / 16 + player) % 5 - 2);
            actions[i] = new(Math.Clamp(side * line - ship.X, -speed, speed),
                Math.Clamp(lane - ship.Y, -speed, speed), target, damage);
        }

        // Slots are already ordered by ship ID. Apply all fire from the same
        // read phase, including shots from ships destroyed on this tick.
        for (int i = 0; i < ships.Length; i++)
        {
            var action = actions[i];
            var ship = ships[i];
            if (!ship.Alive) continue;
            ship.X += action.Dx;
            ship.Y += action.Dy;
            if (ship.CooldownRemaining > 0) ship.CooldownRemaining--;
            if (action.Damage == 0) continue;
            hits[action.Target] += action.Damage;
            ship.CooldownRemaining = definitions[i].CooldownTicks;
            Shots++;
        }
        for (int i = 0; i < ships.Length; i++)
        {
            var ship = ships[i];
            if (!ship.Alive)
            {
                if (--ship.CooldownRemaining == 0)
                {
                    Deploy(i);
                    Reinforcements++;
                }
                continue;
            }
            float absorbed = Math.Min(hits[i], ship.ShieldOrCarapace);
            ship.ShieldOrCarapace -= absorbed;
            ship.Hull = Math.Max(0, ship.Hull - (hits[i] - absorbed));
            if (ship.Hull > 0) continue;
            ship.Alive = false;
            ship.CooldownRemaining = 8;
            Losses++;
        }
        tick++;
        Census();
    }

    private void Census()
    {
        Array.Clear(alive);
        Array.Clear(systemHull);
        for (int i = 0; i < ships.Length; i++)
        {
            if (!ships[i].Alive) continue;
            int sector = Sector(Captain(i));
            alive[sector]++;
            systemHull[sector] += (int)ships[i].Hull;
        }
    }

    public Signals Interest(string actorId)
    {
        int player = Player(actorId);
        Signals flags = ShipsPerSystem > 1000 ? Signals.Crowded : Signals.None;
        if (orders[player].Action == ShipActionType.FocusFire) flags |= Signals.Focus;
        if (Limited[player]) flags |= Signals.Limited;
        return flags;
    }

    internal const int Header = 24;
    internal const int Record = 10;

    // Sector summaries plus own fleet, focus contact and a rotating sample.
    // All ships in the same system are public, including destroyed slots.
    public byte[] Project(string actorId, Priority priority)
    {
        int player = Player(actorId);
        int sector = Sector(player);
        int enemySector = Sector(Enemy(player, 0));
        int pool = opponents * depth;
        int contacts = Math.Min(pool, ReplicaWorld.Slots(priority) - depth);
        var bytes = new byte[Header + Record * (depth + contacts)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, player);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), alive[sector]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), alive[enemySector]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), systemHull[sector]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), systemHull[enemySector]);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(20), LastOrder[player]);
        for (int i = 0; i < depth; i++)
            Write(bytes, i, Ship(player, i));

        int focus = orders[player].Action == ShipActionType.FocusFire
            ? orders[player].Target
            : Enemy(player, player / systems + tick / 8);
        // Resume where the last slice ended. Multiplying tick by the current
        // slice width skips contacts whenever Track switches to Crowd.
        ref var window = ref windows[player];
        if (window.Tick != tick)
        {
            window.Start = window.Next;
            window.Tick = tick;
        }
        int cursor = window.Start;
        int pinned = Ship(focus, 0);
        Write(bytes, depth, pinned);
        for (int n = 1; n < contacts; n++)
        {
            int index;
            do
            {
                index = Ship(Enemy(player, cursor), cursor / opponents);
                cursor = (cursor + 1) % pool;
            }
            while (index == pinned);
            Write(bytes, depth + n, index);
        }
        window.Next = cursor;
        return bytes;
    }

    private void Write(byte[] bytes, int slot, int index)
    {
        var ship = ships[index];
        var record = bytes.AsSpan(Header + Record * slot, Record);
        BinaryPrimitives.WriteInt32LittleEndian(record, index);
        BinaryPrimitives.WriteInt16LittleEndian(record[4..], (short)(ship.X * 100));
        BinaryPrimitives.WriteInt16LittleEndian(record[6..], (short)(ship.Y * 100));
        record[8] = (byte)ship.Class;
        record[9] = (byte)MathF.Ceiling(255 * ship.Hull / definitions[index].Hull);
    }
}
