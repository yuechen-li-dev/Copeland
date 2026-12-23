using System.Numerics;

namespace Dominatus.Game;

internal readonly record struct Assignment(Vector3? Destination, bool Close, Ship? FireAt = null, bool FireControlled = false);

internal enum FleetPlan { Concentrate, Screen, Assault, Counter, Pursue }
internal enum Mission { Mass, Sweep, Cover, Dive, Intercept, Reinforce, Advance, Hunt }

// Tactical intentions are separate from the player's orders. The whole staff
// reads the pre-move snapshot, then captains decide whether to follow it.
internal sealed class CommandStaff
{
    public const int Interval = Battle.Rate / 2;
    public Assignment[] Assignments { get; }
    public Admiral? Blue { get; }
    public Admiral? Red { get; }
    private readonly bool coordinateFire;
    private readonly bool maneuver;
    private readonly float[] committed;

    public CommandStaff(Ship[] ships, bool dominion, bool collective, bool coordinateFire, bool maneuver)
    {
        this.maneuver = maneuver;
        Assignments = new Assignment[ships.Length];
        committed = new float[ships.Length];
        this.coordinateFire = coordinateFire;
        if (dominion) Blue = new Admiral(ships, true);
        if (collective) Red = new Admiral(ships, false);
    }

    public void Plan(int tick, Ship[] ships, ShipGrid grid)
    {
        if (maneuver && (tick - 1) % Interval == 0)
        {
            Array.Clear(Assignments);
            Blue?.Update(tick, ships, Assignments);
            Red?.Update(tick, ships, Assignments);
        }
        if (!coordinateFire) return;

        // Assign simultaneous fire in stable ship order. Reservations are
        // predictions only. Battle still checks range and commits all damage.
        Array.Clear(committed);
        foreach (var ship in ships)
        {
            if (!ship.Alive || ship.Order.Kind != OrderKind.Auto || tick < ship.ReadyAt) continue;
            if ((ship.Blue ? Blue : Red) == null) continue;
            Ship? aim = null;
            float priority = float.NegativeInfinity;
            foreach (int id in grid.Query(ship, ship.Range))
            {
                var target = ships[id];
                if (target.Blue == ship.Blue ||
                    Vector3.DistanceSquared(ship.Position, target.Position) > ship.Range * ship.Range)
                    continue;
                float remaining = target.Hull + target.Shield - committed[id];
                if (remaining <= 0) continue;
                float threat = target.Spec.Damage / target.Spec.CooldownTicks;
                float score = threat / Math.Max(remaining, ship.Spec.Damage);
                if (remaining <= ship.Spec.Damage) score += 1;
                if (score <= priority) continue;
                priority = score;
                aim = target;
            }
            Assignments[ship.Id] = Assignments[ship.Id] with { FireAt = aim, FireControlled = true };
            if (aim != null) committed[aim.Id] += ship.Spec.Damage;
        }
    }
}

internal sealed class Admiral
{
    private readonly bool blue;
    private readonly CommandBrain<FleetPlan> brain;
    private bool committed;
    private bool breached;
    private bool winning;
    public int Flank { get; private set; }
    public FleetPlan Plan { get; private set; }
    public BattleGroup? Reserve { get; private set; }
    public BattleGroup? Distress { get; private set; }
    public int Ready { get; private set; }
    public BattleGroup[] Groups { get; }
    public List<(int Tick, FleetPlan Plan)> History { get; } = [];

    public Admiral(Ship[] ships, bool blue)
    {
        this.blue = blue;
        brain = new CommandBrain<FleetPlan>("fleet", Score);
        // Split each deployment sector into a mobile wing and a heavy line.
        Groups = ships.Where(s => s.Blue == blue)
            .GroupBy(s => (Sector: (int)MathF.Round(s.Position.Z / 75), Fast: s.Spec.Speed >= 2.4f))
            .OrderBy(group => group.Key.Sector)
            .ThenBy(group => group.Key.Fast)
            .Select(group => new BattleGroup(group.Key.Sector, group.Key.Fast, group.ToArray()))
            .ToArray();
    }

    public void Update(int tick, Ship[] ships, Assignment[] orders)
    {
        int friends = 0;
        int enemies = 0;
        float north = 0;
        float south = 0;
        var center = Vector3.Zero;
        var home = Vector3.Zero;
        foreach (var ship in ships)
        {
            if (!ship.Alive) continue;
            if (ship.Blue == blue)
            {
                friends++;
                home += ship.Position;
                continue;
            }
            enemies++;
            center += ship.Position;
            float power = (ship.Hull + ship.Shield) * ship.Range;
            if (ship.Position.Z < -60) north += power;
            if (ship.Position.Z > 60) south += power;
        }
        if (friends == 0 || enemies == 0) return;
        center /= enemies;
        home /= friends;
        // Choose the less defended end of the line once. Do not flip the
        // whole attack just because a few defenders cross the centerline.
        if (Flank == 0) Flank = north < south ? -1 : 1;

        Ready = 0;
        int mobile = 0;
        int contact = 0;
        foreach (var group in Groups)
        {
            group.Observe(ships);
            if (group.Count == 0) continue;
            if (group.Distance < 48) contact++;
            if (!group.Fast) continue;
            mobile++;
            if (group.Staged || group.Distance < 36) Ready++;
        }
        // A quorum releases the attack. A premature enemy push can force it.
        committed |= Ready * 3 >= mobile * 2 || contact >= 6;
        breached |= contact >= 2 || Math.Abs(center.Z - home.Z) > 35;
        winning = enemies * 2 < friends || enemies <= 60;
        Plan = brain.Select(CommandStaff.Interval);
        if (blue && Plan != FleetPlan.Pursue)
            DispatchReserve();
        else
            Reserve = Distress = null;
        if (History.Count == 0 || History[^1].Plan != Plan)
            History.Add((tick, Plan));
        foreach (var group in Groups)
            group.Direct(this, center, orders);
    }

    private void DispatchReserve()
    {
        // Keep a relief order until help arrives, the line collapses or
        // local odds recover. Otherwise the reserve can turn every half second.
        if (Reserve != null && Distress != null && Reserve.Count > 0 && Distress.Count > 0 &&
            Distress.Pressure > 0 && Vector3.DistanceSquared(Reserve.Center, Distress.Center) > 32 * 32)
            return;

        Reserve = Distress = null;
        int worst = 5;
        foreach (var group in Groups)
        {
            if (group.Fast || group.Count == 0 || group.Pressure <= worst) continue;
            worst = group.Pressure;
            Distress = group;
        }
        if (Distress == null) return;
        float best = float.NegativeInfinity;
        foreach (var group in Groups)
        {
            if (!group.Fast || group.Count < 5 || group.Distance < 32) continue;
            float travel = Vector3.Distance(group.Center, Distress.Center);
            if (travel < 45 || group.Pressure > 0) continue;
            float score = group.Count - travel * .25f;
            if (score <= best) continue;
            best = score;
            Reserve = group;
        }
    }

    private float Score(FleetPlan candidate) => candidate switch
    {
        FleetPlan.Pursue when winning => 1,
        FleetPlan.Counter when blue && breached => .88f,
        FleetPlan.Assault when !blue && committed => .88f,
        FleetPlan.Screen when blue => .6f,
        FleetPlan.Concentrate when !blue => .6f,
        _ => 0
    };
}
