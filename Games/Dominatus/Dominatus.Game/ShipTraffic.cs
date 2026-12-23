using System.Numerics;

namespace Dominatus.Game;

// Captains provide unobstructed courses. Resolve them together, in stable ID
// order, before any ship moves. A detour belongs to the pilot, never the order.
internal sealed class ShipTraffic(Ship[] ships, Vector3 limits, ShipGrid grid)
{
    private const float Horizon = 2.35f;
    private const float Dt = 1f / Battle.Rate;
    private readonly record struct Pass(Vector3 Axis, float Level, int Until);
    private readonly Pass[] passes = new Pass[ships.Length];
    private readonly List<(int A, int B)> contacts = new(ships.Length * 8);
    private int tick;
    public long NeighborVisits { get; private set; }
    public Vector3[] Velocity { get; } = new Vector3[ships.Length];
    public float MinimumClearance { get; private set; } = float.PositiveInfinity;

    public void Resolve(Battle.Plan[] plans)
    {
        tick++;
        contacts.Clear();
        foreach (var ship in ships)
        {
            if (!ship.Alive) continue;
            // Two pilots can close by at most their summed speed times the
            // lookahead, even when scoring an alternate climb or sidestep.
            float reach = ship.Radius + grid.MaxRadius + 1 + Horizon * (ship.Spec.Speed * 3.5f + grid.MaxSpeed);
            var neighbors = grid.Query(ship, Math.Max(24, reach));
            NeighborVisits += neighbors.Length;
            foreach (int id in neighbors)
            {
                if (id > ship.Id && Vector3.DistanceSquared(ship.Position, ships[id].Position) <= 24 * 24)
                    contacts.Add((ship.Id, id));
            }
            var goal = Course(ship, plans, neighbors);
            Velocity[ship.Id] = ship.Velocity + Battle.Limit(goal - ship.Velocity, ship.Acceleration * Dt);
        }

        // Project closing speeds onto safe half-spaces. Multiple sweeps let a
        // correction against one neighbor propagate down a crowded line.
        // Very dense fronts can transmit a correction through more than
        // four neighbors. Extend the solve only while a pass remains unsafe.
        for (int sweep = 0; sweep < 16; sweep++)
        {
            bool corrected = false;
            foreach (var (i, j) in contacts)
            {
                var a = ships[i];
                var b = ships[j];
                var delta = a.Position - b.Position;
                float distance = delta.Length();
                var normal = distance < .0001f ? Vector3.UnitY : delta / distance;
                float gap = distance - a.Radius - b.Radius;
                float closing = Vector3.Dot(Velocity[j] - Velocity[a.Id], normal);
                float excess = closing - Math.Max(-4, (gap - .12f) * 4);
                if (excess <= .0001f) continue;
                float share = a.Spec.Speed / (a.Spec.Speed + b.Spec.Speed);
                Velocity[a.Id] += normal * (share * excess);
                Velocity[j] -= normal * ((1 - share) * excess);
                corrected = true;
            }
            if (corrected && sweep < 3) continue;

            // A pilot pinned against the arena wall cannot take its share
            // of a correction. Test the clamped trajectories so the next
            // pass transfers the remaining correction to its neighbors.
            bool clipped = false;
            foreach (var ship in ships)
            {
                if (!ship.Alive) continue;
                var low = (-limits - ship.Position) * Battle.Rate;
                var high = (limits - ship.Position) * Battle.Rate;
                var bounded = Vector3.Clamp(Velocity[ship.Id], low, high);
                clipped |= bounded != Velocity[ship.Id];
                Velocity[ship.Id] = bounded;
            }
            if ((!corrected && !clipped) || !AtRisk()) break;
        }

        float maxTravel = 0;
        foreach (var ship in ships)
        {
            if (!ship.Alive) continue;
            maxTravel = Math.Max(maxTravel, Velocity[ship.Id].Length() * Dt);
        }

        foreach (var (i, j) in contacts)
            Measure(ships[i], ships[j]);

        // A sparse scene can have its closest pass outside the contact list.
        // Bound the search using actual post-correction travel, never cruise speed.
        float reachForMinimum = MinimumClearance + 2 * (grid.MaxRadius + maxTravel);
        if (reachForMinimum > 24)
        {
            foreach (var ship in ships)
            {
                if (!ship.Alive) continue;
                foreach (int id in grid.Query(ship, reachForMinimum))
                    if (id > ship.Id)
                        Measure(ship, ships[id]);
                reachForMinimum = MinimumClearance + 2 * (grid.MaxRadius + maxTravel);
                if (reachForMinimum <= 24) break;
            }
        }
    }

    private bool AtRisk()
    {
        foreach (var (i, j) in contacts)
        {
            var delta = ships[i].Position - ships[j].Position;
            var relative = Velocity[i] - Velocity[j];
            float margin = ships[i].Radius + ships[j].Radius + .06f;
            if ((delta + relative * ClosestTime(delta, relative, Dt)).LengthSquared() < margin * margin)
                return true;
        }
        return false;
    }

    private void Measure(Ship a, Ship b)
    {
        var delta = a.Position - b.Position;
        var relative = Velocity[a.Id] - Velocity[b.Id];
        float time = ClosestTime(delta, relative, Dt);
        float gap = (delta + relative * time).Length() - a.Radius - b.Radius;
        MinimumClearance = Math.Min(MinimumClearance, gap);
    }

    private static float ClosestTime(Vector3 delta, Vector3 relative, float horizon)
    {
        float speedSquared = relative.LengthSquared();
        if (speedSquared < .00001f) return 0;
        return Math.Clamp(-Vector3.Dot(delta, relative) / speedSquared, 0, horizon);
    }

    private Vector3 Course(Ship ship, Battle.Plan[] plans, ReadOnlySpan<int> neighbors)
    {
        ref var pass = ref passes[ship.Id];
        var desired = plans[ship.Id].Velocity;
        if (desired.LengthSquared() < .01f || ship.Order.Kind == OrderKind.Hold)
        {
            pass = default;
            return desired;
        }

        // Test the direct route even during a detour. Don't turn back into
        // the next rank just because the current trajectory is clear.
        Ship? threat = null;
        float first = float.PositiveInfinity;
        float horizon = Horizon;
        if (ship.Order.Kind == OrderKind.Move)
            horizon = Math.Min(horizon, Vector3.Distance(ship.Position, ship.Order.Point) / desired.Length());
        foreach (int id in neighbors)
        {
            var other = ships[id];
            // A moving escort yields to a friendly ship on final approach.
            if (ship.Order.Kind == OrderKind.Move && other.Blue == ship.Blue &&
                other.Order.Kind == OrderKind.Auto && plans[other.Id].Velocity.LengthSquared() > 1 &&
                Vector3.DistanceSquared(ship.Order.Point, ship.Position) < 18 * 18)
                continue;
            var delta = ship.Position - other.Position;
            var relative = desired - plans[other.Id].Velocity;
            if (relative.LengthSquared() < 2.25f) continue;
            float time = ClosestTime(delta, relative, horizon);
            if (time <= 0 || time >= first) continue;
            float radius = ship.Radius + other.Radius + 1;
            if ((delta + relative * time).LengthSquared() >= radius * radius) continue;
            // The faster ship overtakes. Keep a slower leader predictable.
            if (Vector3.Dot(desired, delta) > 0 && Vector3.Dot(desired, plans[other.Id].Velocity) > 0)
                continue;
            threat = other;
            first = time;
        }

        if (threat != null)
        {
            if (pass.Until < tick)
                pass = ChoosePass(ship, threat, plans, neighbors);
            pass = pass with { Until = tick + 10 };
        }
        if (pass.Until < tick) return desired;
        if (pass.Axis == Vector3.Zero)
        {
            pass = default;
            return Vector3.Zero;
        }

        float remaining = pass.Level - Vector3.Dot(ship.Position, pass.Axis);
        float speed = ship.Spec.Speed * 3.5f;
        float lift = Math.Clamp(remaining * 1.9f, -speed * .74f, speed * .74f);
        var tangent = desired - pass.Axis * Vector3.Dot(desired, pass.Axis);
        return Battle.Limit(tangent + pass.Axis * lift, speed);
    }

    private Pass ChoosePass(Ship ship, Ship threat, Battle.Plan[] plans, ReadOnlySpan<int> neighbors)
    {
        var desired = plans[ship.Id].Velocity;
        var relative = desired - plans[threat.Id].Velocity;
        // Give a stream of oncoming ships a consistent passing side even
        // when the next pilot in the column has a different ID parity.
        int sign = ship.Id < threat.Id ? 1 : -1;
        if ((Math.Min(ship.Id, threat.Id) & 1) != 0) sign = -sign;
        float distance = ship.Radius + threat.Radius + 2;
        if (ship.Order.Kind == OrderKind.Move && threat.Order.Kind == OrderKind.Move &&
            Vector3.Dot(desired, plans[threat.Id].Velocity) < 0)
        {
            bool alongX = Math.Abs(relative.X) >= Math.Abs(relative.Z);
            float travel = alongX ? relative.X : relative.Z;
            var middle = (ship.Position + threat.Position) * .5f;
            float across = alongX ? middle.Z : middle.X;
            if (Math.Abs(travel) > .01f)
            {
                sign = Math.Sign(travel);
                if (((int)MathF.Round(across / distance) & 1) != 0)
                    sign = -sign;
            }
        }
        var up = Vector3.UnitY * sign;
        var side = Vector3.Cross(relative, Vector3.UnitY);
        if (side.LengthSquared() < .001f) side = Vector3.UnitX * sign;
        side = Vector3.Normalize(side);

        float speed = ship.Spec.Speed * 3.5f;
        float best = float.NegativeInfinity;
        Pass choice = default;
        // Prefer a lateral escape over taking the other pilot's reserved side.
        Span<Vector3> axes = [up, side, -side, -up];
        foreach (var axis in axes)
        {
            if (Math.Abs(Vector3.Dot(axis, Vector3.Normalize(desired))) > .85f) continue;
            var end = ship.Position + axis * distance;
            if (Vector3.Clamp(end, -limits, limits) != end) continue;
            var tangent = desired - axis * Vector3.Dot(desired, axis);
            var course = Battle.Limit(tangent + axis * (speed * .74f), speed);
            float duration = Math.Min(Horizon, distance / Vector3.Dot(course, axis));
            float clearance = 1;
            foreach (int id in neighbors)
            {
                var other = ships[id];
                var delta = ship.Position - other.Position;
                var velocity = course - plans[other.Id].Velocity;
                float time = ClosestTime(delta, velocity, duration);
                float gap = (delta + velocity * time).Length() - ship.Radius - other.Radius;
                clearance = Math.Min(clearance, gap);
            }
            if (clearance > best + .01f)
            {
                choice = new Pass(axis, Vector3.Dot(end, axis), 0);
                best = clearance;
            }
        }
        return choice;
    }
}
