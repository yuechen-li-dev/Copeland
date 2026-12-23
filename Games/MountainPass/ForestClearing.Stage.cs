using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.NativeComposition;
using Aurelian.Physics3D;
using Aurelian.Rendering.Contracts.Models;
using Aurelian.Spatial3D;
using static System.MathF;

internal static partial class ForestClearing
{
    private sealed partial class StageForest
    {
        private const int SectionLength = 48;
        private const int Radius = 3;
        // The cheap bank mesh forms the skyline over open bends. Its silhouette can
        // remain visible well beyond the trees, and much farther than verge plants.
        private const int TreeRadius = 5;
        private const int BankRadius = 10;
        private sealed record Tree(string Name, Vector3 Root, float Scale, float Yaw);
        private sealed record Section(NativeMesh3D Mesh, List<Tree> Trees);
        private readonly RoadPath3D road;
        private readonly RoadCorridor3D corridor;
        private readonly NaturePatch3D plants;
        private readonly Dictionary<SurfaceKind, ModelMaterial> ground;
        private readonly NativeStaticStream3D stream;
        private readonly SceneInstance3D[] markers;
        private readonly List<Section> sections = [];
        private readonly List<SceneInstance3D[]> canopies = [];
        private readonly List<SceneInstance3D> banks = [];
        private sealed record Stretch(int Center, Dictionary<int, SceneInstance3D[]> Sections, Native3DScene Scene);
        private Stretch? active;
        private readonly Dictionary<int, Task<Stretch>> windows = [];
        private float Half => road.Width * .5f;
        public int Windows { get; private set; }
        public int PeakInstances { get; private set; }
        public int TrunkCount { get; }
        public string? Name => pack?.Name;

        private readonly RoutePack? pack;

        public StageForest(RoadPath3D road, IPhysicsWorld3D world, string directory, bool wind, string? surfaces, RoutePack? pack,
            Action<string>? progress = null)
        {
            this.pack = pack;
            this.road = road;
            progress?.Invoke("Loading trees and road surfaces");
            plants = LoadPlants(directory, wind, pack);
            runs = LoadRuns(surfaces, road.Length);
            ground = LoadSurfaces(directory);
            stream = new(ground.Values.ToArray());
            var gates = plants.Replant((_, _) => 0);
            Markers(gates);
            if (pack is not null) Landscape(gates, pack);
            markers = gates.Placements("markers").ToArray();
            var positive = new List<float> { .45f, .7f, .95f, 1.2f, 1.6f, 2, Half - .5f, Half };
            positive.AddRange([Half + .25f, Half + .5f, Half + .75f, Half + 1, Half + 1.5f,
                Half + 2, Half + 3, Half + 4, Half + 5, Half + 7, Half + 9, Half + 12, Half + 15, 23, 28, 32]);
            var offsets = positive.Select(x => -x).Reverse().Append(0).Concat(positive);
            corridor = new(road, offsets, Rise);
            var positions = new List<Vector3>();
            var indices = new List<int>();
            int trunks = 0;
            // One section before the start and at least one beyond the timing line.
            for (int start = -SectionLength; start < road.Length + SectionLength; start += SectionLength)
            {
                if (sections.Count % 10 == 0) progress?.Invoke($"Building terrain   /   {sections.Count} sections ready");
                var kind = Kind(start);
                var mesh = corridor.Mesh($"bank-{start}", start, SectionLength, 3.4f,
                    (station, offset) => Surface(kind, station, offset));
                int first = positions.Count;
                positions.AddRange(mesh.Vertices.Select(v => v.Position));
                indices.AddRange(mesh.Indices.Select(i => first + (int)i));
                var trees = Trees(mesh, start);
                var section = new Section(mesh, trees);
                banks.Add(new($"bank-{start}", mesh, ground[kind], Matrix4x4.Identity));
                canopies.Add(PlantTrees(section, sections.Count));
                sections.Add(section);
                foreach (var tree in trees)
                {
                    var center = tree.Root + Vector3.UnitY * 1.7f;
                    world.AddBody(new($"trunk-{trunks++}", new PhysicsShape3D.Capsule(.48f * tree.Scale, 4),
                        PhysicsPose3D.At(center)) { MotionType = PhysicsMotionType3D.Static, Layer = 4 });
                }
            }
            TrunkCount = trunks;
            progress?.Invoke("Preparing road and tree collisions");
            var collision = new CollisionMesh3D(positions, indices);
            world.AddBody(new("stage", new PhysicsShape3D.StaticMesh(collision), PhysicsPose3D.At(Vector3.Zero))
            {
                MotionType = PhysicsMotionType3D.Static, Layer = 1,
            });
            Console.WriteLine($"Stage {road.Length:F1} m, {sections.Count} sections, {trunks} trunks, {indices.Count / 3} triangles.");
        }

        private float Rise(float station, float offset)
        {
            float distance = Abs(offset);
            float edge = Max(0, distance - Half);
            float crown = -.018f * Min(distance, Half);
            float side = Sign(offset);
            float hillside = .32f + side * .39f * Sin(station * .026f) + .13f * Cos(station * .077f + side);
            float bank = edge * hillside * Clamp01((edge - .8f) / 5);
            float rim = Max(0, edge - 12) * .76f;
            if (pack is not null)
            {
                float opening = pack.Opening(station);
                float cut = Clamp01((edge - 3) / 12);
                bank *= 1 - opening;
                rim *= 1 - opening;
                bank -= opening * cut * edge * .16f;
            }
            float noise = .21f * Sin(.56f * station + offset) + .32f * Cos(.25f * station - .8f * offset);
            return crown + bank + rim + noise * Clamp01(edge * .23f) + Ruts(station, offset);
        }

        private Vector4 Surface(SurfaceKind kind, float station, float offset)
        {
            float distance = Abs(offset);
            float edge = Mixed ? Edge(kind, station, distance) : distance - Half + .14f * Sin(1.3f * station + offset);
            float blend = Clamp01(edge);
            float track = (distance - .82f - .095f * Sin(.17f * station)) / .36f;
            float wear = 1 - .29f * Exp(-track * track);
            if (Mixed) return RoadColor(kind, station, offset, blend, wear);
            var tint = Vector3.Lerp(new Vector3(.69f, .66f, .6f) * wear, new(.49f, .61f, .35f), blend);
            return new(tint, blend);
        }

        private List<Tree> Trees(NativeMesh3D mesh, int start)
        {
            var random = new Random(17311 + start + (pack?.Seed ?? 0));
            var sites = new List<Tree>();
            string[] evergreens = ["fir_far", "pine", "cedar", "fir_far"];
            for (int i = 0; i < 87; i++)
            {
                float local = 1 + random.NextSingle() * (SectionLength - 2);
                float station = start + local;
                if (pack is not null)
                {
                    float coverage = pack.Density * (1 - .84f * pack.Opening(station));
                    if (random.NextSingle() >= coverage) continue;
                }
                float distance = i < 56 ? Half + 2.1f + random.NextSingle() * 16 : 18 + random.NextSingle() * 10;
                var root = corridor.Point(mesh, local, i % 2 == 0 ? distance : -distance);
                if (sites.Any(tree => Vector3.DistanceSquared(tree.Root, root) < 10)) continue;
                float maple = .23f + .22f * Sin(station * .014f) - root.Y * .0016f;
                string name = random.NextSingle() < maple ? "maple" : evergreens[random.Next(evergreens.Length)];
                float scale = .41f + random.NextSingle() * .35f;
                if (pack is not null)
                {
                    name = pack.Trees[random.Next(pack.Trees.Length)];
                    if (i >= 56) root.Y -= .55f;
                }
                else if (i >= 56)
                {
                    // The steep upper slopes need deeper roots and a denser evergreen skyline.
                    name = i % 3 == 0 ? "cedar" : "fir_far";
                    root.Y -= .68f;
                    scale += .16f;
                }
                sites.Add(new(name, root, scale, random.NextSingle() * Tau));
            }
            return sites;
        }

        private SceneInstance3D[] PlantTrees(Section section, int index)
        {
            var patch = plants.Replant((_, _) => 0);
            foreach (var tree in section.Trees)
                patch.PlantAt(tree.Name, tree.Root - Vector3.UnitY * .28f, tree.Scale, tree.Yaw);
            return AlongRoad(patch, index, "trees");
        }

        private SceneInstance3D[] PlantVerge(int index)
        {
            int start = (index - 1) * SectionLength;
            var section = sections[index];
            var patch = plants.Replant((_, _) => 0);
            var random = new Random(24013 + start + (pack?.Seed ?? 0));
            void Verge(string[] species, int count, float reach, float min, float max, float margin = .32f)
            {
                for (int i = 0; i < count; i++)
                {
                    float local = random.NextSingle() * SectionLength;
                    float distance = Half + margin + random.NextSingle() * reach;
                    var root = corridor.Point(section.Mesh, local, i % 2 == 0 ? distance : -distance);
                    float scale = float.Lerp(min, max, random.NextSingle());
                    patch.PlantAt(species[random.Next(species.Length)], root, scale, random.NextSingle() * Tau);
                }
            }
            Verge(Variants("tuft", 4), pack is null ? 2140 : 1640, 3.6f, .64f, 1.55f);
            Verge(Variants("fern_02", 4), 176, 6, .9f, 2.3f, .85f);
            Verge(Variants("flower_empodium", 5), 185, 3, .9f, 2.15f);
            Verge(Variants("shrub_sorrel_01", 11), 241, 4, 1.8f, 4);
            Verge(Variants("rock_moss_set_01", 6), 14, 4, .5f, 1.65f, 2);
            if (pack is not null)
            {
                if (pack.RockScale > 0)
                {
                    for (int i = 0; i < 10; i++)
                    {
                        float local = random.NextSingle() * SectionLength;
                        float distance = Half + 7 + random.NextSingle() * 8;
                        var root = corridor.Point(section.Mesh, local, i % 2 == 0 ? distance : -distance);
                        float size = pack.RockScale * (.6f + .72f * random.NextSingle());
                        patch.PlantAt($"rock_moss_set_01.{random.Next(6)}", root - Vector3.UnitY * (.48f * size),
                            size, random.NextSingle() * Tau);
                    }
                    Verge(Variants("rock_moss_set_01", 6), 54, 1, .05f, .19f, .1f);
                }
                Verge(["tree_stump_01", "dead_tree_trunk"], 4, 4, .72f, 1.18f, 3);
            }
            if (Kind(start) == SurfaceKind.Grass)
            {
                for (int i = 0; i < 1250; i++)
                {
                    float offset = (random.NextSingle() * 2 - 1) * Half;
                    if (Abs(Abs(offset) - .82f) < .38f) continue;
                    var root = corridor.Point(section.Mesh, random.NextSingle() * SectionLength, offset);
                    patch.PlantAt($"tuft.{i % 4}", root, .26f + random.NextSingle() * .42f, random.NextSingle() * Tau);
                }
            }
            return AlongRoad(patch, index, "verge");
        }

        private SceneInstance3D[] AlongRoad(NaturePatch3D patch, int index, string layer)
        {
            int start = (index - 1) * SectionLength;
            // Keep adjacent casters together inside each mesh group so a light
            // covering part of this section can skip the rest in one draw.
            var direction = road.At(start + SectionLength * .5f).Forward;
            return patch.Placements($"{layer}-{index}")
                .OrderBy(instance => Vector3.Dot(instance.Transform.Translation, direction))
                .ToArray();
        }

        private Stretch Prepare(int center, Stretch? previous)
        {
            int first = Math.Max(0, center - Radius);
            int last = Math.Min(sections.Count - 1, center + Radius);
            var retained = new Dictionary<int, SceneInstance3D[]>();
            var instances = new List<SceneInstance3D>();
            int bankReach = pack is null ? Radius : BankRadius;
            int treeReach = pack is null ? Radius : TreeRadius;
            int end = Math.Min(sections.Count - 1, center + bankReach);
            for (int index = Math.Max(0, center - bankReach); index <= end; index++)
            {
                instances.Add(banks[index]);
                if (Math.Abs(index - center) <= treeReach) instances.AddRange(canopies[index]);
            }
            for (int index = first; index <= last; index++)
            {
                if (previous is null || !previous.Sections.TryGetValue(index, out var placements))
                    placements = PlantVerge(index);
                retained.Add(index, placements);
                instances.AddRange(placements);
            }
            instances.AddRange(markers);
            return new(center, retained, new([], []) { Instances = stream.Prepare(instances) });
        }

        public Native3DScene Window(float station)
        {
            // Leave a deadband so rocking back and forth over a seam doesn't thrash the resident set.
            if (active is not null)
            {
                float local = station - (active.Center - 1) * SectionLength;
                if (local >= -4 && local <= SectionLength + 4) return active.Scene;
            }
            int center = (int)(station / SectionLength) + 1;
            if (!windows.TryGetValue(center, out var pending))
            {
                // Cold start or an explicit jump outside the prefetched region.
                pending = Task.FromResult(Prepare(center, active));
                windows.Add(center, pending);
            }
            if (!pending.IsCompleted && active is not null)
            {
                // The road extends 144 m beyond each seam. Keep drawing the current
                // window while the 92 m camera still has at least 20 m of road to spare.
                float local = station - (active.Center - 1) * SectionLength;
                if (local >= -32 && local <= SectionLength + 32) return active.Scene;
            }
            var stretch = pending.GetAwaiter().GetResult();
            active = stretch;
            // Keep the previous window for immediate reversals. Crossing one seam
            // schedules just one new neighbour. Only the drawing thread owns Vulkan.
            foreach (int index in windows.Keys.ToArray())
            {
                if (Math.Abs(index - center) > 1) windows.Remove(index);
            }
            void Prefetch(int index)
            {
                if (index < 1 || (index - 1) * SectionLength > road.Length || windows.ContainsKey(index)) return;
                windows.Add(index, Task.Run(() => Prepare(index, stretch)));
            }
            Prefetch(center - 1);
            Prefetch(center + 1);
            Windows++;
            PeakInstances = Math.Max(PeakInstances, stretch.Scene.Instances.Count);
            return stretch.Scene;
        }
    }
}
