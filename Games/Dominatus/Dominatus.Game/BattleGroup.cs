using System.Numerics;

namespace Dominatus.Game;

internal sealed class BattleGroup
{
    private readonly Ship[] members;
    private readonly Vector3[] slots;
    private readonly CommandBrain<Mission> brain;
    private FleetPlan plan;
    private Vector3 enemy;
    private bool relieving;
    private bool attacking;
    public int Pressure { get; private set; }
    public bool Steering { get; private set; }
    private bool formed;
    public int Sector { get; }
    public bool Fast { get; }
    public int Count { get; private set; }
    public Vector3 Center { get; private set; }
    public Vector3 Goal { get; private set; }
    public Mission Task { get; private set; }
    public float Distance { get; private set; }
    public bool Staged => formed && Vector3.Distance(Center, Goal) < 24;
    public int Changes { get; private set; }

    public BattleGroup(int sector, bool fast, Ship[] members)
    {
        Sector = sector;
        Fast = fast;
        this.members = members;
        var origin = members.Aggregate(Vector3.Zero, (p, s) => p + s.Position) / members.Length;
        slots = members.Select(s => (s.Position - origin) * .8f).ToArray();
        brain = new CommandBrain<Mission>("group", Score);
    }

    public void Observe(Ship[] ships)
    {
        Count = 0;
        var sum = Vector3.Zero;
        foreach (var ship in members)
        {
            if (!ship.Alive || ship.Order.Kind != OrderKind.Auto) continue;
            sum += ship.Position;
            Count++;
        }
        if (Count == 0) return;
        Center = sum / Count;

        // Estimate the local front from the closest enemy and its neighbors.
        float nearest = float.PositiveInfinity;
        Vector3 first = default;
        foreach (var other in ships)
        {
            if (!other.Alive) continue;
            if (other.Blue == members[0].Blue) continue;
            float gap = Vector3.DistanceSquared(other.Position, Center);
            if (gap >= nearest) continue;
            nearest = gap;
            first = other.Position;
        }
        Distance = MathF.Sqrt(nearest);
        // Compare strength across the whole approach lane, including
        // attackers moving above or below the screen and the rear ranks.
        Pressure = 0;
        int nearby = 0;
        enemy = Vector3.Zero;
        foreach (var other in ships)
        {
            if (!other.Alive) continue;
            bool ally = other.Blue == members[0].Blue;
            if (Distance < 105 && Math.Abs(other.Position.Z - Center.Z) < 48 &&
                Math.Abs(other.Position.X - Center.X) < 155)
                Pressure += ally ? -1 : 1;
            if (ally) continue;
            if (Vector3.DistanceSquared(first, other.Position) > 35 * 35) continue;
            enemy += other.Position;
            nearby++;
        }
        if (nearby > 0) enemy /= nearby;
    }

    private float Score(Mission mission) => mission switch
    {
        Mission.Hunt when plan == FleetPlan.Pursue => 1,
        Mission.Reinforce when relieving => .97f,
        Mission.Dive when Fast && attacking => .9f,
        Mission.Intercept when Fast && plan == FleetPlan.Counter => .87f,
        Mission.Sweep when Fast && (plan == FleetPlan.Concentrate || Math.Abs(Sector) == 2) => .79f,
        Mission.Mass when plan == FleetPlan.Concentrate => .7f,
        Mission.Cover when plan == FleetPlan.Screen => .68f,
        Mission.Advance => .5f,
        _ => 0
    };

    public void Direct(Admiral admiral, Vector3 enemyCenter, Assignment[] orders)
    {
        if (Count == 0) return;
        plan = admiral.Plan;
        relieving = admiral.Reserve == this;
        attacking |= plan == FleetPlan.Assault || Distance < 26 ||
            (plan == FleetPlan.Counter && Distance < 53);
        var next = brain.Select(CommandStaff.Interval);
        if (formed && Task != next) Changes++;
        Task = next;
        formed = true;

        float wing = Sector % 2 == 0 ? 1 : -1;
        float axis = members[0].Blue ? 1 : -1;
        float side = admiral.Flank;
        // Each group retains internal spacing on the approach. At contact
        // release individual pilots to seek firing positions around the hulls.
        Goal = Task switch
        {
            Mission.Sweep when members[0].Blue =>
                new(enemyCenter.X + 35, wing * 44, Math.Sign(Sector) * 192),
            Mission.Sweep =>
                new(92, wing * 42, side * 118 + Sector * 28),
            Mission.Mass =>
                new(53, 0, side * 85 + Sector * 49),
            Mission.Cover =>
                new(enemyCenter.X - 98, 0, Sector * 66),
            Mission.Reinforce => admiral.Distress!.Center + Vector3.UnitY * wing * 16,
            Mission.Intercept => enemy + new Vector3(0, wing * 24, 0),
            Mission.Dive => enemy + Vector3.UnitX * axis * 12,
            _ => enemy
        };
        Goal = Vector3.Clamp(Goal, new(-170, -46, -194), new(170, 46, 194));

        // The Collective drives through the first rank toward its support.
        // The Dominion intercepts at the edge of contact.
        bool forming = Task is Mission.Sweep or Mission.Mass or Mission.Cover;
        bool penetrating = Task == Mission.Dive && !members[0].Blue && Distance > 12;
        Steering = forming || penetrating || Task == Mission.Reinforce ||
            (Task is Mission.Dive or Mission.Intercept && Distance > 38);
        for (int i = 0; i < members.Length; i++)
        {
            var ship = members[i];
            if (!ship.Alive || ship.Order.Kind != OrderKind.Auto) continue;
            Vector3? destination = null;
            if (forming)
                destination = Goal + slots[i];
            else if (Steering)
                destination = Goal + slots[i] * .45f;
            if (destination.HasValue)
                destination = Vector3.Clamp(destination.Value, new(-198, -58, -213), new(198, 58, 213));
            orders[ship.Id] = new Assignment(destination, Task is Mission.Hunt or Mission.Advance or Mission.Dive);
        }
    }
}
