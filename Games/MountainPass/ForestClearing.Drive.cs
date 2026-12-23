using System.Numerics;
using System.Text.Json;
using Aurelian.Assets.Models;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.NativeComposition;
using Aurelian.Physics3D;
using Aurelian.Physics3D.Bepu;
using Aurelian.Spatial3D;
using static System.MathF;

internal static partial class ForestClearing
{
    internal static PhysicsBody3D Chassis(string id = "car") =>
        new(id, new PhysicsShape3D.Box(new(1.77f, .69f, 3.91f)), PhysicsPose3D.At(Vector3.Zero))
        {
            Mass = 1120, Layer = 2, Continuity = PhysicsContinuity3D.Continuous,
        };

    private sealed partial class ForestDrive : IDisposable
    {
        private sealed record Knot(float X, float Y, float Z);
        private sealed record Route(float Width, Knot[] Knots);
        private const float Dt = 1f / 120;
        private readonly BepuPhysicsWorld3D world = new(new() { FixedDeltaSeconds = Dt, EnableSleeping = false });
        private readonly RoadPath3D road;
        private readonly TerrainField3D? terrain;
        private readonly StageForest? stage;
        private int stageTicks;
        private bool finished;
        private readonly List<float> splits = [];
        private readonly RaycastCar3D car;
        private readonly RallyModel model;
        private RallySound? audio;
        private CarInput3D command;
        private PhysicsBodyState3D body;
        private RoadSample3D location;
        private float progress;
        public Native3DScene Scene { get; private set; }

        private readonly RoutePack? pack;
        public bool ChangeRoute { get; private set; }

        public ForestDrive(string directory, string recipe, string roadPath, bool wind, bool open, string? surfaces,
            RoutePack? pack, bool race = false, Action<string>? progress = null)
        {
            this.pack = pack;
            var route = JsonSerializer.Deserialize<Route>(File.ReadAllText(roadPath))
                ?? throw new InvalidDataException("Missing road definition.");
            var knots = route.Knots.Select(p => new Vector3(p.X, p.Y, p.Z)).ToArray();
            if (open)
            {
                road = new RoadPath3D(knots, route.Width, subdivisions: 10);
                stage = new StageForest(road, world, directory, wind, surfaces, pack, progress);
                progress?.Invoke("Preparing the forest");
                Scene = stage.Window(0);
            }
            else
            {
                road = new RoadLoop3D(knots, route.Width);
                terrain = LoopTerrain(recipe);
                Scene = PlantRoad(directory, wind, terrain);
            }
            var source = ModelAssetCatalog.Load(Path.Combine(directory, "drive.toml")).Model("rally").Current;
            model = new(source);
            world.AddBody(Chassis());
            car = new(world, "car", new(1, 2));
            body = world.GetBody("car");
            Reset(0);
            if (race) duel = new Duel(this, new RallyModel(source, rival: true));
        }

        private void WarmChassisCollision()
        {
            // Wheel raycasts alone never exercise BEPU's box/triangle tester or
            // continuous sweep. Compile both on a throwaway patch of road.
            using var scratch = new BepuPhysicsWorld3D(new() { FixedDeltaSeconds = Dt });
            var grid = new TerrainField3D(new(-6, -6), 13, 13, 1,
                (x, z) => new(-.018f * Abs(x) + .04f * Sin(z), 0, 0));
            var mesh = grid.Mesh("floor", 1);
            var floor = new CollisionMesh3D(mesh.Vertices.Select(vertex => vertex.Position),
                mesh.Indices.Select(index => (int)index));
            scratch.AddBody(new("floor", new PhysicsShape3D.StaticMesh(floor), PhysicsPose3D.At(Vector3.Zero))
            {
                MotionType = PhysicsMotionType3D.Static, Layer = 1,
            });
            scratch.AddBody(Chassis());
            // A level landing alone only exercises the four-point manifold.
            // Rock the box over the triangulation to include edge and corner contacts.
            for (int i = 0; i < 12; i++)
            {
                var orientation = Quaternion.CreateFromYawPitchRoll(i * .3f, .2f * Sin(i), .18f * Cos(i));
                var velocity = new Vector3(2, i % 2 == 0 ? -20 : -3, 0);
                scratch.SetMotion("car", new(new(0, 1, 0), orientation), new(velocity, Vector3.Zero));
                for (int tick = 0; tick < 60; tick++) scratch.Step(new(scratch.Tick + 1));
            }
            if (duel == null) return;

            // The road never exercises dynamic box pairs. Run a sideswipe above
            // the mesh so BEPU's sweep and contact solver are hot before the race.
            scratch.AddBody(Chassis("rival"));
            for (int i = 0; i < 4; i++)
            {
                var rotation = Quaternion.CreateFromYawPitchRoll(.08f * i, .03f * i, -.02f * i);
                scratch.SetMotion("car", new(new(-2.3f, 10, 1), rotation), new(new(6, 0, -10), Vector3.Zero));
                scratch.SetMotion("rival", PhysicsPose3D.At(new(0, 10, 0)), default);
                for (int tick = 0; tick < 30; tick++) scratch.Step(new(scratch.Tick + 1));
            }
        }

        private TerrainField3D LoopTerrain(string recipe)
        {
            for (float station = 0; station < road.Length; station += .25f)
            {
                var center = road.At(station).Center;
                if (Max(Abs(center.X), Abs(center.Z)) + road.Width * .5f + 1.1f >= 38)
                    throw new InvalidDataException("Road and shoulders must fit within the ±38 m drive area.");
            }
            var original = AuthorTerrain(LoadBrushes(recipe));
            return new(original.Origin, original.Columns, original.Rows, original.Spacing, (x, z) =>
            {
                var sample = original.Sample(x, z);
                // Keep the distant rim above the cut without burying the outer bends.
                float elevation = sample.Height * .45f;
                var cover = new TerrainSample3D(elevation, 1, .25f + .75f * sample.Density);
                return road.Grade(cover, road.Nearest(x, z), shoulder: 1.1f, earthwork: 5);
            });
        }

        private Native3DScene PlantRoad(string directory, bool wind, TerrainField3D terrain)
        {
            var patch = LoadPlants(directory, wind).Replant(terrain.Height);
            float half = road.Width * .5f;
            float WheelTracks(Vector2 position)
            {
                var sample = road.Nearest(position.X, position.Y);
                if (sample.Distance > half) return 1;
                float wander = .12f * Sin(sample.Station * Tau * 7 / road.Length);
                float offset = (sample.Distance - .81f - wander) / .36f;
                return 1 - .28f * Exp(-offset * offset);
            }
            var floor = terrain.Mesh("gravel", 3.4f, (sample, _) =>
                Vector3.Lerp(new(.69f, .66f, .6f), new(.53f, .63f, .38f), sample.Blend), WheelTracks);
            patch.Register("floor", floor, Ground(directory, gravel: true));
            patch.Plant("floor", 0, 0, sink: terrain.Height(0, 0));
            var collision = new CollisionMesh3D(floor.Vertices.Select(v => v.Position), floor.Indices.Select(i => (int)i));
            world.AddBody(new("ground", new PhysicsShape3D.StaticMesh(collision), PhysicsPose3D.At(Vector3.Zero))
            {
                MotionType = PhysicsMotionType3D.Static, Layer = 1,
            });

            // Keep the cut clear. Trunk proxies share the same sites as the tree meshes.
            var random = new Random(704);
            var trees = new[] { "fir_far", "cedar", "maple", "fir_far", "pine" };
            var sites = new List<Vector2>();
            for (int i = 0; i < 340; i++)
            {
                float x = -17 + random.NextSingle() * 56;
                float z = -36 + random.NextSingle() * 73;
                float gap = road.Nearest(x, z).Distance - half;
                if (gap < 1.7f || gap > 14 || sites.Any(p => Vector2.DistanceSquared(p, new(x, z)) < 6)) continue;
                sites.Add(new(x, z));
                float scale = .36f + random.NextSingle() * .34f;
                string tree = trees[random.Next(trees.Length)];
                patch.Plant(tree, x, z, scale, random.NextSingle() * Tau, .22f);
                var center = new Vector3(x, terrain.Height(x, z) + 1.7f, z);
                world.AddBody(new($"tree-{i}", new PhysicsShape3D.Capsule(.48f * scale, 4), PhysicsPose3D.At(center))
                {
                    MotionType = PhysicsMotionType3D.Static, Layer = 4,
                });
            }

            // Scatter within a fixed-width band along both sides of the entire loop.
            void Border(string[] species, int count, float reach, float min, float max)
            {
                for (int i = 0; i < count; i++)
                {
                    var site = road.At(random.NextSingle() * road.Length);
                    var side = Vector3.Normalize(Vector3.Cross(site.Forward, Vector3.UnitY));
                    float distance = half + random.NextSingle() * reach;
                    var point = site.Center + side * (i % 2 == 0 ? distance : -distance);
                    var sample = terrain.Sample(point.X, point.Z);
                    if (random.NextSingle() >= sample.Density || sample.Blend < .25f) continue;
                    patch.Plant(species[random.Next(species.Length)], point.X, point.Z,
                        float.Lerp(min, max, random.NextSingle()), random.NextSingle() * Tau);
                }
            }
            Border(Variants("tuft", 4), 20500, 4, .6f, 1.5f);
            Border(Variants("fern_02", 4), 820, 6, .86f, 2.15f);
            Border(Variants("flower_empodium", 5), 1300, 3, .9f, 2.1f);
            Border(Variants("shrub_sorrel_01", 11), 1300, 4, 1.8f, 4);
            Console.WriteLine($"Road {road.Length:F1} m, width {road.Width:F1} m, {sites.Count} solid trunks.");
            return new([], []) { Instances = patch.Build() };
        }

        private void Reset(float station, bool recover = false)
        {
            location = road.At(station);
            float yaw = Atan2(-location.Forward.X, -location.Forward.Z);
            var pose = new PhysicsPose3D(location.Center + Vector3.UnitY * car.RideHeight,
                Quaternion.CreateFromYawPitchRoll(yaw, stage is null ? 0 : Asin(location.Forward.Y), 0));
            world.SetMotion("car", pose, default);
            body = world.GetBody("car");
            car.Reset();
            controls.Reset();
            ResetPiper();
            command = default;
            if (stage is not null) Scene = stage.Window(station);
            if (recover) return;
            progress = 0;
            stageTicks = 0;
            finished = false;
            splits.Clear();
        }

        private float Grip(Vector3 point)
        {
            float blend = terrain?.Sample(point.X, point.Z).Blend
                ?? Clamp01(road.Nearest(point.X, point.Z).Distance - road.Width * .5f);
            return float.Lerp(1.06f, .55f, blend);
        }

        private bool Step(CarInput3D input) => Step(input, out _);

        private bool Step(CarInput3D input, out PhysicsStepResult3D result)
        {
            if (stage is not null && !finished && (stageTicks > 0 || input.Throttle != 0)) stageTicks++;
            if (finished) input = new(0, 0, 1);
            command = input;
            if (stage is { Mixed: true }) car.Drive(input, stage.Contact);
            else car.Apply(input, Grip);
            result = world.Step(new(world.Tick + 1));
            bool localContact = false;
            foreach (var contact in result.Contacts)
                localContact |= contact.BodyA == "car" || contact.BodyB == "car";
            audio?.Tick(car, input, localContact, hood);
            body = world.GetBody("car");
            var position = body.Pose.Position;
            var next = road.Nearest(position.X, position.Z);
            if (stage is null)
            {
                progress += IEEERemainder(next.Station - location.Station, road.Length);
            }
            else
            {
                Scene = stage.Window(next.Station);
                progress = next.Station;
                if (progress >= (splits.Count + 1) * 1000) splits.Add(stageTicks * Dt);
                if (progress >= road.Length && next.Distance <= road.Width * .5f) finished = true;
            }
            location = next;
            return result.Contacts.Length != 0;
        }

        // Pure pursuit supplies only pedal and steering commands. Physics alone moves the chassis.
        private CarInput3D TestDriver()
        {
            float lookAhead = stage is null ? 4.8f : 8;
            if (stage is { Mixed: true }) lookAhead = Math.Clamp(4 + .31f * car.Speed, 6, 12);
            if (Driver is Pilot.Keyboard or Pilot.Variable)
                lookAhead = Math.Clamp(5 + .54f * car.Speed, 7, 19);
            var target = road.At(location.Station + lookAhead);
            if (stage is not null && target.Station >= road.Length)
                target = target with { Center = target.Center + target.Forward * (location.Station + lookAhead - road.Length) };
            var relative = Vector3.Transform(target.Center - body.Pose.Position, Quaternion.Conjugate(body.Pose.Orientation));
            float steering = Atan2(2 * car.WheelBase * relative.X, relative.X * relative.X + relative.Z * relative.Z);
            float bend = 1 - Vector3.Dot(location.Forward, road.At(location.Station + 8).Forward);
            float targetSpeed = 9.8f - 3.6f * Clamp01(bend * 2.4f);
            if (stage is { Mixed: true })
            {
                targetSpeed = RallySpeed(stage);
                float demand = targetSpeed - car.Speed;
                return new(Clamp01(.42f + demand * .43f), steering / RaycastCar3D.MaxSteer, Clamp01(-demand * .35f));
            }
            if (stage is not null)
            {
                float curve = 1 - Vector3.Dot(location.Forward, road.At(location.Station + 22).Forward);
                targetSpeed = 18 - 5 * Clamp01(curve * 8);
            }
            float error = targetSpeed - car.Speed;
            return new(Math.Clamp(.33f + error * .65f, 0, 1), steering / RaycastCar3D.MaxSteer,
                Clamp01(-error * .55f));
        }

        private float RallySpeed(StageForest forest)
        {
            // Brake before a lower-grip section. Each sample allows enough approach
            // speed to slow to its limit at 4 m/s² before reaching it.
            float target = 27;
            for (int ahead = 0; ahead <= 96; ahead += 6)
            {
                float station = location.Station + ahead;
                var kind = forest.Kind(station);
                float limit = kind switch
                {
                    SurfaceKind.Asphalt => 26,
                    SurfaceKind.Gravel => 18,
                    SurfaceKind.Grass => 11,
                    _ => 12.5f,
                };
                var tangent = road.At(station).Forward;
                float curvature = (tangent - road.At(station + 16).Forward).Length() / 16;
                float cornering = kind == SurfaceKind.Asphalt ? 6 : 3.8f;
                float turnLimit = Sqrt(cornering / Max(curvature, .001f));
                limit = Min(limit, turnLimit);
                target = Min(target, Sqrt(limit * limit + 8 * ahead));
            }
            return target;
        }

        public void VerifyLap(string output, Action<int>? draw = null)
        {
            Reset(0);
            if (UsesPiper) decisions = [];
            float maximumError = 0;
            float peak = 0;
            int contacts = 0;
            int airborne = 0;
            int ticks = 0;
            var distances = new Dictionary<string, float>();
            float suspensionTravel = 0;
            int topGear = 1;
            int splitContacts = 0;
            int timeout = stage is null ? 120 * 50 : (int)(road.Length / (5 * Dt));
            draw?.Invoke(0);
            while (progress < road.Length && ticks < timeout)
            {
                float previous = progress;
                if (Step(PlaytestCommand(ticks))) contacts++;
                if (Driver != Pilot.Auto && location.Distance > road.Width) break;
                if (stage is { Mixed: true })
                {
                    string surface = stage.Kind(location.Station).ToString();
                    distances[surface] = distances.GetValueOrDefault(surface) + (progress - previous);
                    topGear = Math.Max(topGear, car.Gear);
                    var front = car.Wheels[0];
                    var rear = car.Wheels[2];
                    if (front.Grounded && rear.Grounded && front.Surface != rear.Surface) splitContacts++;
                    foreach (var wheel in car.Wheels)
                        suspensionTravel = Max(suspensionTravel, Abs(wheel.Center.Y - (car.Radius - car.RideHeight)));
                }
                ticks++;
                if (car.Wheels.All(wheel => !wheel.Grounded)) airborne++;
                maximumError = Max(maximumError, location.Distance);
                peak = Max(peak, car.Speed);
                draw?.Invoke(ticks);
            }
            float lapDistance = progress;
            bool completed = stage is null || finished;
            int stopTicks = stage is null ? 240 : 360;
            if (stage is { Mixed: true }) stopTicks = 480;
            for (int i = 0; i < stopTicks; i++)
            {
                if (UsesPiper && completed)
                {
                    Step(PiperCommand(Driver == Pilot.PiperPad));
                }
                else
                {
                    var brake = new RallyInput(0, 0, 0, true, false, Driver == Pilot.Gamepad);
                    Step(Driver == Pilot.Auto ? new(0, 0, 1) : controls.Update(brake, car.Speed, Dt));
                }
                if (stage is not null) draw?.Invoke(ticks + i + 1);
            }
            float stopped = body.Velocity.Linear.Length();
            finished = false;
            for (int i = 0; i < 96; i++)
            {
                var back = new RallyInput(0, 0, 1, false, false, Driver is Pilot.Gamepad or Pilot.PiperPad);
                Step(Driver == Pilot.Auto ? new(-.6f, 0) : controls.Update(back, car.Speed, Dt));
            }
            float reverse = car.Speed;
            Directory.CreateDirectory(output);
            if (decisions is not null) WriteDecisions(output);
            var elevation = stage is null ? null : StageProfile.Write(road, output, ticks * Dt, splits, stage);
            var report = new { Stage = pack?.Name, Length = road.Length, lapDistance, Seconds = ticks * Dt, maximumError,
                PeakKmh = peak * 3.6f, contacts, airborne, stopped, reverse, completed,
                SplitsSeconds = splits, Windows = stage?.Windows, PeakInstances = stage?.PeakInstances, elevation,
                SurfaceMetres = distances, topGear, suspensionTravel, splitContacts };
            string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(Path.Combine(output, "lap.json"), json);
            Console.WriteLine(json);
            if (!completed || lapDistance < road.Length || maximumError > road.Width * .5f - 1 || peak < 5 || contacts != 0
                || airborne != 0 || stopped > .25f || reverse > -1)
                throw new InvalidOperationException("Road lap, grip, brake or reverse check failed.");
        }

        public void Dispose()
        {
            duel?.Dispose();
            world.Dispose();
        }
    }
}
