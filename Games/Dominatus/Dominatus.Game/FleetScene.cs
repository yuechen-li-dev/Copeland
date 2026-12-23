using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Strategy;
using Aurelian.Rendering.Contracts.Models;
using Dominatus.RTSBenchmark.Simulation;
using static System.MathF;

namespace Dominatus.Game;

internal sealed class FleetScene
{
    private Vector3 viewNormal;
    private readonly Dictionary<ShipClass, NativeMesh3D> meshes = [];
    private readonly ModelMaterial armor = new("fleet") { Metallic = .15f, Roughness = .64f };
    private SceneInstance3D[] instances = [];
    private readonly List<SceneInstance3D> visible = new(1000);
    private Battle? prepared;
    private readonly Lazy<VesperSky> sky = new(() => new VesperSky());
    private readonly List<Native3DVertex> vertices = new(32768);
    private Native3DVertex[] geometry = [];
    private readonly Vector3 cyan = new(.08f, 1.35f, 2.4f);
    private readonly Vector3 amber = new(3.2f, .36f, .035f);
    private readonly Vector3 mint = new(.06f, 1.7f, .93f);

    public void Prepare() => _ = sky.Value;

    public Native3DScene Draw(Battle battle, TacticalCamera camera, EntitySelection<int> selection,
        int hover, float aspect, Vector3? destination, float lag, bool showOrders = true)
    {
        if (battle.LargeFleet && battle != prepared)
            PrepareInstances(battle);
        vertices.Clear();
        visible.Clear();
        viewNormal = -camera.Direction;
        float stroke = camera.Distance * .00165f;
        var grid = new Vector3(.012f, .032f, .058f);
        for (int x = -100; x <= 100; x += 20)
        {
            for (int z = -60; z <= 60; z += 20)
            {
                var p = new Vector3(x, -2, z);
                Line(p - Vector3.UnitX, p + Vector3.UnitX, stroke * 1.5f, grid);
                Line(p - Vector3.UnitZ, p + Vector3.UnitZ, stroke * 1.5f, grid);
            }
        }
        Ring(Vector3.UnitY * -2, 29, stroke * 1.65f, grid, 96);
        Ring(Vector3.UnitY * -2, 61, stroke * 1.65f, grid, 128);

        if (showOrders && battle.Staff != null && battle.Outcome == Result.Fighting)
        {
            DrawOrders(battle.Staff.Blue, cyan, stroke);
            DrawOrders(battle.Staff.Red, amber, stroke);
        }

        bool compact = battle.LargeFleet && selection.Snapshot().Count > 64;
        foreach (var ship in battle.Ships)
        {
            if (!ship.Alive) continue;
            Vector3 p = ship.DisplayPosition(lag);
            var heading = Vector3.Normalize(Vector3.Lerp(ship.Facing, ship.PreviousFacing, lag));
            if (battle.LargeFleet)
            {
                var instance = instances[ship.Id];
                visible.Add(instance with { Transform = Pose(ship, p, heading) });
            }
            else
                Hull(ship, p, heading);
            if ((battle.Exercise || battle.LiveFleet) && ship.Velocity.LengthSquared() > 1)
            {
                var stern = p - heading * (ship.Blue ? 3.3f : 2f) * ship.Scale;
                float trail = battle.LiveFleet ? .55f : .9f;
                Line(stern, stern - ship.Velocity * trail, Min(.36f, stroke * 1.35f), (ship.Blue ? cyan : amber) * .55f);
            }
            // Hundreds of complete order rings would obscure the hulls
            // and exceed the transient solid vertex budget. Retain the
            // selection diamond on each ship and detail on hover.
            if (compact && selection.Contains(ship.Id) && hover != ship.Id)
            {
                Ring(p - Vector3.UnitY, 4.8f * ship.Scale, stroke, mint, 4);
                continue;
            }
            if (hover == ship.Id || selection.Contains(ship.Id))
                Height(p, stroke, ship.Blue ? cyan : amber);
            if (selection.Contains(ship.Id))
            {
                Ring(p - Vector3.UnitY, 4.8f * ship.Scale, stroke * 1.4f, mint, 16);
                if (ship.Order.Kind == OrderKind.Move)
                {
                    Vector3 point = ship.Order.Point;
                    Line(p, point, stroke, mint * .32f);
                    Ring(point, 1.2f, stroke, mint, 8);
                    Height(point, stroke, mint);
                }
                if (ship.Order.Kind == OrderKind.Focus)
                    Line(p, battle.Ships[ship.Order.Target].DisplayPosition(lag), stroke, amber * .6f);
            }
            if (hover == ship.Id)
                Ring(p, 5.3f * ship.Scale, stroke * 1.6f, ship.Blue ? cyan : amber, 28);
        }
        if (destination is { } marker)
        {
            Height(marker, stroke * 2, mint);
            Ring(marker, 2.2f, stroke * 2, mint, 24);
        }
        foreach (var shot in battle.Shots)
        {
            float power = 1 - (battle.Tick - shot.Tick) / 5f;
            var color = shot.Blue ? cyan : amber;
            float beam = battle.LiveFleet ? Min(stroke * 1.25f, .54f) : stroke * 1.6f;
            Line(shot.From, shot.To, beam, color * power * 2);
            if (battle.LiveFleet)
            {
                var flash = Vector3.UnitY * (power * 1.7f);
                Line(shot.To - flash, shot.To + flash, beam * 2, new Vector3(3, 2.3f, 1) * power);
            }
        }
        foreach (var wreck in battle.Wrecks)
        {
            if (battle.Outcome != Result.Fighting) break;
            float age = (battle.Tick - wreck.Tick + 1) / 21f;
            var p = wreck.Position;
            int rays = battle.LiveFleet ? Math.Clamp(4000 / battle.Wrecks.Count, 4, 12) : 12;
            for (int i = 0; i < rays; i++)
            {
                float angle = wreck.Id + i * 2.4f;
                var vector = new Vector3(Cos(angle), .3f * Sin(3 * angle), Sin(angle));
                float radius = (i % 5 + 4) * age;
                Line(p + vector * radius * .55f, p + vector * radius, .35f, amber * (1 - age) * 3);
            }
        }
        // The renderer uploads the span synchronously and copies previous
        // geometry itself. Reuse the upload array while topology is stable.
        if (geometry.Length != vertices.Count)
            geometry = new Native3DVertex[vertices.Count];
        vertices.CopyTo(geometry);
        return new Native3DScene(geometry, [sky.Value.Draw(camera, aspect)])
        {
            Instances = visible
        };
    }

    private void DrawOrders(Admiral? fleet, Vector3 color, float stroke)
    {
        if (fleet == null) return;
        foreach (var group in fleet.Groups)
        {
            if (!group.Fast || !group.Steering || group.Count == 0) continue;
            var delta = group.Goal - group.Center;
            float length = delta.Length();
            if (length < 30) continue;
            var direction = delta / length;
            var side = Vector3.Cross(direction, viewNormal);
            if (side.LengthSquared() < .02f) continue;
            side = Vector3.Normalize(side);
            float size = Math.Clamp(stroke * 13, 3, 9);
            var tint = group.Task == Mission.Reinforce ? mint : color;
            for (float distance = size; distance < length - size; distance += 1.5f * size)
            {
                var start = group.Center + direction * distance;
                Line(start, start + direction * size * .85f, stroke * 1.7f, tint * .55f);
            }
            var tail = group.Goal - direction * size;
            Line(tail + side * size * .52f, group.Goal, stroke * 2.8f, tint);
            Line(tail - side * size * .52f, group.Goal, stroke * 2.8f, tint);
        }
    }

    private void PrepareInstances(Battle battle)
    {
        prepared = battle;
        instances = new SceneInstance3D[battle.Ships.Length];
        foreach (var ship in battle.Ships)
        {
            if (!meshes.TryGetValue(ship.Spec.Class, out var mesh))
            {
                // Bake the same faceted hull once in local space. Scale is
                // already present in the geometry. Trails remain dynamic.
                vertices.Clear();
                Hull(ship, Vector3.Zero, Vector3.UnitX, rest: true);
                var model = vertices.Select(ModelVertex);
                var indices = Enumerable.Range(0, vertices.Count).Select(i => (uint)i);
                mesh = new NativeMesh3D($"hull-{ship.Spec.Class}", model, indices);
                meshes.Add(ship.Spec.Class, mesh);
            }
            instances[ship.Id] = new SceneInstance3D($"ship-{ship.Id}", mesh, armor, Matrix4x4.Identity);
        }

        static NativeModel3DVertex ModelVertex(Native3DVertex vertex)
        {
            var reference = Abs(vertex.Normal.Y) > .99f ? Vector3.UnitZ : Vector3.UnitY;
            var tangent = Vector3.Normalize(Vector3.Cross(vertex.Normal, reference));
            return new(vertex.Position, vertex.Normal, vertex.Color, Vector2.Zero, new Vector4(tangent, 1));
        }
    }

    private static Matrix4x4 Pose(Ship ship, Vector3 p, Vector3 heading)
    {
        var reference = Abs(heading.Y) > .999f ? Vector3.UnitZ : Vector3.UnitY;
        var right = Vector3.Normalize(Vector3.Cross(heading, reference));
        var roll = Quaternion.CreateFromAxisAngle(heading, ship.Bank);
        var starboard = Vector3.Transform(right, roll);
        var up = Vector3.Cross(starboard, heading);
        return new Matrix4x4(
            heading.X, heading.Y, heading.Z, 0,
            up.X, up.Y, up.Z, 0,
            starboard.X, starboard.Y, starboard.Z, 0,
            p.X, p.Y, p.Z, 1);
    }

    private void Height(Vector3 position, float stroke, Vector3 color)
    {
        if (Abs(position.Y) < .15f) return;
        var foot = position with { Y = 0 };
        Line(foot, position, stroke, color * .55f);
        Ring(foot, 1.5f, stroke, color * .65f, 8);
    }

    private void Line(Vector3 a, Vector3 b, float width, Vector3 color)
    {
        var side = Vector3.Cross(b - a, viewNormal);
        if (side.LengthSquared() < .00001f) return;
        side = Vector3.Normalize(side) * (width * .5f);
        Quad(a + side, b + side, b - side, a - side, color);
    }

    private void Ring(Vector3 center, float radius, float width, Vector3 color, int sides)
    {
        Vector3 previous = center + radius * Vector3.UnitX;
        for (int i = 1; i <= sides; i++)
        {
            float angle = Tau * i / sides;
            var next = center + radius * new Vector3(Cos(angle), 0, Sin(angle));
            Line(previous, next, width, color);
            previous = next;
        }
    }

    private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 color)
    {
        var normal = Vector3.Normalize(Vector3.Cross(b - a, c - a));
        var tint = new Vector4(color, 1);
        vertices.Add(new(a, normal, tint));
        vertices.Add(new(b, normal, tint));
        vertices.Add(new(c, normal, tint));
        vertices.Add(new(a, normal, tint));
        vertices.Add(new(c, normal, tint));
        vertices.Add(new(d, normal, tint));
    }

    // Each hull is built from tapered six-sided sections in ship-local space.
    // Dominion uses split nacelles and stepped bridges. Collective spines sweep
    // forward to form a claw around the hot central core.
    private void Hull(Ship ship, Vector3 center, Vector3 heading, bool rest = false)
    {
        var pose = rest ? Matrix4x4.Identity : Pose(ship, center, heading);
        Vector3 forward = heading * ship.Scale;
        Vector3 starboard = new Vector3(pose.M31, pose.M32, pose.M33) * ship.Scale;
        Vector3 up = new Vector3(pose.M21, pose.M22, pose.M23) * ship.Scale;
        Vector3 At(float x, float y, float z) => center + forward * x + up * y + starboard * z;

        void Section(Vector3 a, Vector3 b, float w1, float w2, float height, Vector3 color)
        {
            Span<Vector3> back = stackalloc Vector3[6];
            Span<Vector3> front = stackalloc Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float angle = Tau * i / 6;
                float y = Sin(angle) * height;
                back[i] = a + starboard * (Cos(angle) * w1) + up * y;
                front[i] = b + starboard * (Cos(angle) * w2) + up * (y * .72f);
            }
            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                Quad(back[i], front[i], front[next], back[next], color);
            }
            Quad(back[0], back[1], back[2], back[3], color);
            Quad(back[3], back[4], back[5], back[0], color);
            Quad(front[3], front[2], front[1], front[0], color);
            Quad(front[0], front[5], front[4], front[3], color);
        }

        var steel = new Vector3(.19f, .28f, .46f);
        var ceramic = new Vector3(.52f, .77f, 1);
        var cobalt = new Vector3(.025f, .19f, .78f);
        var shell = new Vector3(.52f, .047f, .022f);
        var copper = new Vector3(1, .28f, .076f);
        bool capital = ship.Spec.CommandRadius > 0 && ship.Spec.Hull >= 220;
        bool hangar = ship.Spec.Class is ShipClass.Carrier or ShipClass.HiveArk;
        float length = ship.Spec.Class == ShipClass.RailgunDestroyer ? 4.8f : 3.5f;
        float beam = hangar ? 1.9f : 1.25f;
        float exhaust = rest ? 1.5f : .45f + ship.Velocity.Length() * .18f;
        if (ship.Blue)
        {
            Section(At(-3, 0, 0), At(1, 0, 0), beam, beam * .85f, .9f, steel);
            Section(At(1, 0, 0), At(length, .1f, 0), beam * .85f, .28f, .65f, ceramic);
            Section(At(-2, .67f, 0), At(.8f, .58f, 0), .77f, .56f, .43f, cobalt);
            Section(At(-1.3f, 1, 0), At(.3f, .94f, 0), .42f, .24f, .2f, cyan);
            if (capital)
                Section(At(-2, 1.2f, 0), At(-1.4f, 1.2f, 0), 1.2f, 1, .36f, ceramic);
        }
        else
        {
            Section(At(-3.2f, 0, 0), At(-.3f, .3f, 0), .24f, beam * 1.25f, 1.2f, shell);
            Section(At(-.3f, .3f, 0), At(2.1f, 0, 0), beam * 1.25f, .22f, .88f, copper);
            Section(At(-1.6f, 1.1f, 0), At(.9f, .89f, 0), .48f, .16f, .36f, amber);
            if (capital)
                Section(At(-2.5f, .7f, 0), At(-1.2f, 2.1f, 0), .72f, .19f, .65f, copper);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float wing = side * (beam + .4f);
            if (ship.Blue)
            {
                float end = hangar ? 3.4f : 1.1f;
                Section(At(-3.3f, 0, wing), At(end, 0, wing * .7f), .65f, .32f, .55f, cobalt);
                Section(At(-2.8f, .44f, wing), At(end - .4f, .32f, wing * .75f), .4f, .21f, .23f, ceramic);
                Section(At(-3.3f - exhaust, 0, wing), At(-3.3f, 0, wing), .04f, .41f, .26f, cyan * 2);
            }
            else
            {
                float reach = hangar ? 4.1f : 3.3f;
                Section(At(-2, 0, 0), At(.6f, 0, wing * 1.5f), .7f, .52f, .72f, shell);
                Section(At(.6f, 0, wing * 1.5f), At(reach, .15f, wing), .52f, .06f, .51f, copper);
                Section(At(-2 - exhaust, 0, side * .44f), At(-2, 0, side * .44f), .07f, .3f, .3f, amber);
            }
        }
        if (ship.Spec.RepairAmount > 0)
            Section(At(-.6f, 1.32f, 0), At(-.1f, 1.32f, 0), 1.2f, 1.2f, .16f, mint);
    }
}
