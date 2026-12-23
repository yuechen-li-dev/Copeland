using System.Numerics;
using Dominatus.RTSBenchmark.Simulation;

namespace Dominatus.Game;

internal enum OrderKind { Auto, Move, Focus, Hold }
internal enum Result { Fighting, Victory, Defeat, Draw }
internal readonly record struct Order(OrderKind Kind, Vector3 Point = default, int Target = -1);
internal readonly record struct Spawn(int Id, ShipClass Class, Vector3 Position, float? RangeOverride = null);
internal readonly record struct Salvo(Vector3 From, Vector3 To, bool Blue, int Tick);
internal readonly record struct Wreck(Vector3 Position, int Tick, int Id);

internal sealed class Ship(Spawn spawn)
{
    public int Id => spawn.Id;
    public ShipClassDefinition Spec { get; } = ShipClassDefinition.Get(spawn.Class);
    public bool Blue => Spec.Faction == Faction.Dominion;
    public bool Alive => Hull > 0;
    public float Hull = ShipClassDefinition.Get(spawn.Class).Hull;
    public float Shield = ShipClassDefinition.Get(spawn.Class).ShieldOrCarapace;
    public float Range => spawn.RangeOverride ?? Spec.Range * .72f;
    public float Scale => .72f + Spec.Hull / 410;
    // Enclose the solid hull and nacelles, excluding engine light.
    public float Radius { get; } = HullRadius(spawn.Class);

    private static float HullRadius(ShipClass type)
    {
        float radius = type switch
        {
            ShipClass.RailgunDestroyer => 4.9f,
            ShipClass.Carrier => 4.45f,
            ShipClass.HiveArk => 4.8f,
            _ => 4.1f
        };
        return radius * (.72f + ShipClassDefinition.Get(type).Hull / 410);
    }
    public float Acceleration => 12 + Spec.Speed * 5;
    public float Bank;
    public Vector3 Position = spawn.Position;
    public Vector3 Velocity;
    public Vector3 PreviousFacing = ShipClassDefinition.Get(spawn.Class).Faction == Faction.Dominion ? Vector3.UnitX : -Vector3.UnitX;
    public Vector3 Facing = ShipClassDefinition.Get(spawn.Class).Faction == Faction.Dominion ? Vector3.UnitX : -Vector3.UnitX;
    public Order Order;
    public readonly Captain Captain = new();
    public Maneuver Action;
    public int ReadyAt;
    public int RetreatUntil;
    public bool Retreated;
    public int LastShot = -1;

    // The most recent fixed step moved by exactly Velocity / Rate, including
    // contact corrections. Never extrapolate beyond the resolved segment.
    public Vector3 DisplayPosition(float lag) => Position - Velocity * (lag / Battle.Rate);
}

internal sealed class Battle
{
    public const int Rate = 30;
    public static readonly Vector3 Strait = new(118, 36, 75);
    public Vector3 Limits { get; }
    public bool LargeFleet => Ships.Length == 1000;
    public bool MassTransit => Exercise && LargeFleet;
    public bool ArmedCrossing { get; private init; }
    public bool LiveFleet => !Exercise && LargeFleet;
    public bool WithdrawalEnabled { get; init; } = true;
    public bool DominionRegroups { get; init; } = true;
    public bool CollectiveRegroups { get; init; } = true;
    public CommandStaff? Staff { get; private set; }

    public void Commission(bool dominion, bool collective, bool coordinateFire = true, bool maneuver = true)
    {
        if (Tick != 0 || !LiveFleet || ArmedCrossing)
            throw new InvalidOperationException("Commission the mixed fleets before deployment.");
        Staff = new CommandStaff(Ships, dominion, collective, coordinateFire, maneuver);
    }

    public BattleReport? Report { get; set; }
    public int Volleys { get; private set; }
    internal readonly record struct Plan(Vector3 Velocity, Vector3 Facing, Ship? FireAt, Maneuver Action);
    private readonly Plan[] plans;
    private readonly ShipTraffic traffic;
    private readonly ShipGrid grid;
    private readonly Ship?[] lastEnemy;
    public long NeighborVisits => traffic.NeighborVisits;
    public bool Exercise { get; private init; }
    public float MinimumClearance => traffic.MinimumClearance;
    public float PeakAltitude { get; private set; }
    private readonly float[] hits;

    public Ship[] Ships { get; }
    public List<Salvo> Shots { get; } = [];
    public List<Wreck> Wrecks { get; } = [];
    public int Tick { get; private set; }
    public int Dominion => Ships.Count(s => s.Blue && s.Alive);
    public int Collective => Ships.Count(s => !s.Blue && s.Alive);
    public Result Outcome { get; private set; }

    public Battle(IEnumerable<Spawn>? fleet = null, Vector3? limits = null, bool exhaustive = false)
    {
        Limits = limits ?? Strait;
        Ships = (fleet ?? Opening()).OrderBy(s => s.Id).Select(s => new Ship(s)).ToArray();
        for (int i = 0; i < Ships.Length; i++)
        {
            if (Ships[i].Id != i)
                throw new ArgumentException("The roster requires one slot per stable ship ID.");
        }
        plans = new Plan[Ships.Length];
        hits = new float[Ships.Length];
        grid = new ShipGrid(Ships, Limits, exhaustive);
        lastEnemy = new Ship?[Ships.Length];
        traffic = new ShipTraffic(Ships, Limits, grid);
    }

    public static Battle Crossing(bool large = false, bool exhaustive = false, bool armed = false)
    {
        int ranks = large ? 20 : 5;
        int files = large ? 25 : 8;
        float travelDistance = large ? 300 : 104;
        var roster = new List<Spawn>();
        foreach (int direction in new[] { 1, -1 })
        {
            for (int rank = 0; rank < ranks; rank++)
            {
                for (int file = 0; file < files; file++)
                {
                    float z = (file - (files - 1) * .5f) * 12;
                    float x = 22 + rank * 12 + Math.Abs(z) * .22f;
                    var type = direction > 0 ? ShipClass.MissileCorvette : ShipClass.SporeFrigate;
                    roster.Add(new Spawn(roster.Count, type, new(-direction * x, 0, z)));
                }
            }
        }
        var battle = new Battle(roster, large ? new Vector3(320, 36, 190) : Strait, exhaustive)
        {
            Exercise = !armed,
            ArmedCrossing = armed
        };
        foreach (var ship in battle.Ships)
        {
            var travel = Vector3.UnitX * (ship.Blue ? travelDistance : -travelDistance);
            ship.Order = new Order(OrderKind.Move, ship.Position + travel);
        }
        return battle;
    }

    private static IEnumerable<Spawn> Opening()
    {
        // Same 22 / 28 class mix as the old showcase. Put screens forward,
        // heavy hulls behind them and alternate port and starboard slots.
        int[] counts = [3, 6, 5, 3, 2, 3, 10, 5, 5, 2, 3, 3];
        // The Collective leads with its long-range cruisers. Distribute
        // the short-range drones on the wings under their covering fire.
        int[] collectiveSlots =
        [
            5, 6, 10, 11, 12, 13, 17, 18, 19, 20,
            7, 8, 9, 26, 27,
            0, 1, 2, 3, 4,
            24, 25,
            14, 15, 16,
            21, 22, 23
        ];
        int id = 0;
        foreach (var type in Enum.GetValues<ShipClass>())
        {
            bool blue = ShipClassDefinition.Get(type).Faction == Faction.Dominion;
            for (int j = 0; j < counts[(int)type]; j++)
            {
                int index = blue ? id : collectiveSlots[id - 22];
                int column = index / 7;
                int row = index % 7;
                int wing = (row + 1) / 2;
                int side = row % 2 == 0 ? 1 : -1;
                float pitch = column switch { 0 => 11, 1 => 12, 2 => 13, _ => 14.5f };
                float x = (blue ? -1 : 1) * (41 + column * 12.5f + wing * 2);
                float z = side * wing * pitch + (column % 2 == 0 ? -2 : 2);
                yield return new Spawn(id++, type, new Vector3(x, 0, z));
            }
        }
    }

    public bool Friendly(int id) => (uint)id < Ships.Length && Ships[id].Alive && Ships[id].Blue;
    public bool Hostile(int id) => (uint)id < Ships.Length && Ships[id].Alive && !Ships[id].Blue;

    public bool Command(IReadOnlyList<int> selection, Order order)
    {
        if (Outcome != Result.Fighting || selection.Count == 0 || !selection.All(Friendly) ||
            !Enum.IsDefined(order.Kind) || order.Kind == OrderKind.Focus && !Hostile(order.Target) ||
            !float.IsFinite(order.Point.X) || !float.IsFinite(order.Point.Y) || !float.IsFinite(order.Point.Z))
            return false;

        int width = (int)MathF.Ceiling(MathF.Sqrt(selection.Count));
        int rows = (selection.Count + width - 1) / width;
        float spacing = Math.Max(12, 2 * selection.Max(id => Ships[id].Radius) + .5f);
        var span = new Vector3(width - 1, 0, rows - 1) * (spacing * .5f);
        var center = Vector3.Clamp(order.Point, -Limits + span, Limits - span);
        int slot = 0;
        foreach (int id in selection.Order())
        {
            Ship ship = Ships[id];
            var offset = new Vector3(slot % width, 0, slot / width) * spacing - span;
            ship.Order = order.Kind switch
            {
                OrderKind.Move => order with { Point = center + offset },
                OrderKind.Hold => order with { Point = ship.Position },
                _ => order
            };
            slot++;
        }
        return true;
    }

    // All captains read the same frame. Staging may visit the slots in either
    // direction. Neither an earlier move nor a lethal shot changes a later read.
    public void Step(bool reverseDecisions = false)
    {
        if (Outcome != Result.Fighting) return;
        Tick++;
        Shots.RemoveAll(s => Tick - s.Tick >= 5);
        Wrecks.RemoveAll(w => Tick - w.Tick >= 20);
        Array.Clear(hits);
        grid.Rebuild();
        Staff?.Plan(Tick, Ships, grid);
        for (int i = 0; i < Ships.Length; i++)
        {
            var ship = Ships[reverseDecisions ? Ships.Length - 1 - i : i];
            if (ship.Alive)
                plans[ship.Id] = Decide(ship);
        }

        traffic.Resolve(plans);
        foreach (var ship in Ships)
        {
            if (!ship.Alive) continue;
            var plan = plans[ship.Id];
            if (plan.FireAt is not { } target) continue;
            Volleys++;
            Report?.Fire(ship, target, Tick);
            hits[target.Id] += ship.Spec.Damage;
            ship.ReadyAt = Tick + ship.Spec.CooldownTicks * 10;
            ship.LastShot = Tick;
            Shots.Add(new Salvo(ship.Position, target.Position, ship.Blue, Tick));
        }
        foreach (var ship in Ships)
        {
            if (!ship.Alive) continue;
            float incoming = hits[ship.Id];
            Report?.Resolve(ship, incoming);
            Commit(ship, plans[ship.Id], incoming);
        }

        foreach (var ship in Ships)
        {
            if (ship.Order.Kind == OrderKind.Focus && !Hostile(ship.Order.Target))
                ship.Order = default;
        }
        Outcome = (Dominion, Collective) switch
        {
            (0, 0) => Result.Draw,
            (0, _) => Result.Defeat,
            (_, 0) => Result.Victory,
            _ => Result.Fighting
        };
        if (Outcome != Result.Fighting)
        {
            foreach (var ship in Ships)
            {
                ship.Velocity = Vector3.Zero;
                ship.Order = default;
            }
            Shots.Clear();
        }
    }

    private Plan Decide(Ship ship)
    {
        // Weapons-safe Move and Hold need no targeting. They still go through
        // the same captain, course generation and collision resolution.
        float best = float.PositiveInfinity;
        Ship? nearest = null;
        if (!Exercise || ship.Order.Kind is OrderKind.Auto or OrderKind.Focus)
        {
            nearest = grid.NearestEnemy(ship, lastEnemy[ship.Id], out best);
            lastEnemy[ship.Id] = nearest;
        }
        var task = default(Assignment);
        if (ship.Order.Kind == OrderKind.Auto && Staff != null)
            task = Staff.Assignments[ship.Id];
        Ship? target = ship.Order.Kind == OrderKind.Focus ? Ships[ship.Order.Target] : nearest;
        var toTarget = (target?.Position ?? ship.Position) - ship.Position;
        bool inRange = target != null && toTarget.LengthSquared() <= ship.Range * ship.Range;
        bool threatened = WithdrawalEnabled && best < ship.Range * 1.15f && (!ship.Retreated || Tick < ship.RetreatUntil);
        var action = ship.Captain.Decide(new Contact(ship.Order.Kind, ship.Hull / ship.Spec.Hull,
            inRange, threatened, Tick < ship.RetreatUntil, task.Destination.HasValue));
        var desired = action switch
        {
            Maneuver.Reposition => (task.Destination ?? ship.Order.Point) - ship.Position,
            Maneuver.Guard => ship.Order.Point - ship.Position,
            Maneuver.Withdraw when nearest != null => ship.Position - nearest.Position,
            Maneuver.Approach => toTarget,
            _ => Vector3.Zero
        };
        float speed = ship.Spec.Speed * 3.5f;
        bool regroup = ship.Blue ? DominionRegroups : CollectiveRegroups;
        if (regroup && !task.Close && ship.Order.Kind == OrderKind.Auto && action == Maneuver.Approach && best > 38)
        {
            // Close as a fleet before releasing the screens to pursue.
            speed = Math.Min(4, speed);
            desired = new Vector3(toTarget.X, toTarget.Y, toTarget.Z * .25f);
        }
        var velocity = Limit(desired * 2.5f, speed);
        var heading = velocity.LengthSquared() > .5f ? velocity : toTarget;
        Vector3 facing = heading.LengthSquared() > .001f ? Vector3.Normalize(heading) : ship.Facing;
        Ship? fire = null;
        if (!Exercise && inRange && Tick >= ship.ReadyAt)
            fire = task.FireControlled ? task.FireAt : target;
        return new(velocity, facing, fire, action);
    }

    internal static Vector3 Limit(Vector3 value, float limit)
    {
        if (value.LengthSquared() <= limit * limit) return value;
        return Vector3.Normalize(value) * limit;
    }

    private void Commit(Ship ship, Plan plan, float damage)
    {
        ship.Action = plan.Action;
        if (plan.Action == Maneuver.Withdraw && !ship.Retreated)
        {
            ship.RetreatUntil = Tick + 2 * Rate;
            ship.Retreated = true;
        }
        ship.Velocity = traffic.Velocity[ship.Id];
        ship.Position += ship.Velocity / Rate;
        PeakAltitude = Math.Max(PeakAltitude, Math.Abs(ship.Position.Y));
        var heading = plan.Facing;
        if (ship.Velocity.LengthSquared() > .25f)
            heading = Vector3.Normalize(ship.Velocity);
        else if (plan.Action is Maneuver.Guard or Maneuver.Reposition)
            heading = ship.Facing;

        // Rotate about the shortest arc. An exact about-face needs a stable axis.
        ship.PreviousFacing = ship.Facing;
        float angle = MathF.Acos(Math.Clamp(Vector3.Dot(ship.Facing, heading), -1, 1));
        float turn = (1.5f + ship.Spec.Speed) / Rate;
        var axis = Vector3.Cross(ship.Facing, heading);
        ship.Bank += (Math.Clamp(axis.Y * 1.6f, -.55f, .55f) - ship.Bank) * .14f;
        if (angle <= turn)
            ship.Facing = heading;
        else
        {
            if (axis.LengthSquared() < .000001f)
                axis = Vector3.Cross(ship.Facing, Math.Abs(ship.Facing.Z) < .9f ? Vector3.UnitZ : Vector3.UnitX);
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), turn);
            ship.Facing = Vector3.Normalize(Vector3.Transform(ship.Facing, rotation));
        }

        float tolerance = .65f;
        if (ship.Order.Kind == OrderKind.Move &&
            Vector3.DistanceSquared(ship.Position, ship.Order.Point) <= tolerance * tolerance)
            ship.Order = ship.Order with { Kind = OrderKind.Hold };

        float absorbed = Math.Min(damage, ship.Shield);
        ship.Shield -= absorbed;
        ship.Hull = Math.Max(0, ship.Hull - (damage - absorbed));
        if (!ship.Alive)
            Wrecks.Add(new Wreck(ship.Position, Tick, ship.Id));
    }
}
