using System.Numerics;
using Aurelian.NativeComposition;
using Xunit;

namespace Aurelian.Physics3D.Bepu.Tests;

public sealed class DrivingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndexedRoadMatchesFullScanAtCrossingsKnotsAndDistantPoints(bool closed)
    {
        var random = new Random(345);
        var knots = new Vector3[80];
        for (int i = 0; i < knots.Length; i++)
            knots[i] = new(random.Next(-100, 101), i, random.Next(-100, 101));
        knots[57] = knots[8] with { Y = 57 };
        var road = new RoadPath3D(knots, 6, subdivisions: 2, closed: closed);

        // At t=1/2 the uniform Catmull-Rom weights are (-1,9,9,-1)/16.
        // Integer knots keep all sampled points exactly representable.
        var points = new List<Vector3>();
        int count = closed ? knots.Length : knots.Length - 1;
        for (int i = 0; i < count; i++)
        {
            var b = knots[i];
            var c = knots[(i + 1) % knots.Length];
            var a = !closed && i == 0 ? 2 * b - c : knots[(i + knots.Length - 1) % knots.Length];
            var d = !closed && i == count - 1 ? 2 * c - b : knots[(i + 2) % knots.Length];
            points.Add(b);
            points.Add((9 * (b + c) - a - d) / 16);
        }
        points.Add(closed ? knots[0] : knots[^1]);
        static Vector2 Xz(Vector3 point) => new(point.X, point.Z);

        RoadSample3D Scan(Vector2 query)
        {
            float station = 0;
            float bestSquared = float.PositiveInfinity;
            RoadSample3D match = default;
            for (int i = 0; i + 1 < points.Count; i++)
            {
                var a = Xz(points[i]);
                var span = Xz(points[i + 1]) - a;
                float end = station + span.Length();
                float t = Math.Clamp(Vector2.Dot(query - a, span) / span.LengthSquared(), 0, 1);
                float distance = Vector2.DistanceSquared(query, a + span * t);
                if (distance < bestSquared)
                {
                    bestSquared = distance;
                    match = new(Vector3.Lerp(points[i], points[i + 1], t),
                        Vector3.Normalize(points[i + 1] - points[i]), float.Lerp(station, end, t), MathF.Sqrt(distance));
                }
                station = end;
            }
            return match;
        }

        foreach (var point in points)
            Assert.Equal(Scan(Xz(point)), road.Nearest(point.X, point.Z));
        for (int i = 0; i < 2000; i++)
        {
            float x = random.NextSingle() * 500 - 250;
            float z = random.NextSingle() * 500 - 250;
            Assert.Equal(Scan(new(x, z)), road.Nearest(x, z));
        }
    }

    [Fact]
    public void OpenRoadClampsAtTimingLinesAndExtendsThroughRunout()
    {
        var road = new RoadPath3D([new(0, 0, 0), new(0, 1, -10), new(0, 2, -20), new(0, 3, -30)], 6);
        Assert.Equal(road.At(0), road.At(-1));
        Assert.Equal(road.At(30), road.At(100));
        Assert.Equal(30, road.Nearest(0, -40).Station, 4);
        Assert.Equal(0, road.Nearest(0, 4).Station);
        var corridor = new RoadCorridor3D(road, [-4, 0, 4], (_, x) => -.02f * Math.Abs(x));
        var mesh = corridor.Mesh("line", 28, 6, 3, (_, _) => Vector4.One);
        Assert.Equal(new Vector3(0, 3, -30), corridor.Point(mesh, 2, 0));
        var runout = corridor.Point(mesh, 4.75f, 2);
        Assert.Equal(2, runout.X, 4);
        Assert.Equal(3.235f, runout.Y, 4);
        Assert.Equal(-32.75f, runout.Z, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => corridor.Point(mesh, 7, 0));
    }

    [Fact]
    public void CorridorSharesEveryVertexAcrossSectionBoundariesAndPlantsOnBothTriangles()
    {
        var road = new RoadPath3D([new(0, 0, 0), new(4, 2, -40), new(-8, 6, -80), new(6, 3, -120)], 6);
        var corridor = new RoadCorridor3D(road, [-5, 0, 5], (s, x) => .005f * s * x);
        var first = corridor.Mesh("a", 0, 48, 3, (s, x) => new(s, x, 0, 1));
        var second = corridor.Mesh("b", 48, 48, 3, (s, x) => new(s, x, 0, 1));
        Assert.Equal(first.Vertices.TakeLast(3), second.Vertices.Take(3));
        Assert.All(first.Vertices, vertex => Assert.True(vertex.Normal.Y > .8f));
        foreach (float t in new[] { .25f, .75f })
        {
            var point = corridor.Point(second, t, -5 + 5 * t);
            int index = t < .5f ? 0 : 3;
            Vector3 Corner(int i) => second.Vertices[(int)second.Indices[index + i]].Position;
            var normal = Vector3.Normalize(Vector3.Cross(Corner(1) - Corner(0), Corner(2) - Corner(0)));
            Assert.True(normal.Y > .8f);
            Assert.InRange(Math.Abs(Vector3.Dot(normal, point - Corner(0))), 0, .00001f);
        }
    }

    [Fact]
    public void RoadWrapsAndGradesTheSameCrossSectionOnEitherSideOfTheSeam()
    {
        var road = new RoadLoop3D([new(0, 2, 0), new(10, 3, 0), new(10, 4, 10), new(0, 3, 10)], 6);
        Assert.Equal(road.At(0), road.At(road.Length));
        Assert.Equal(road.At(road.Length - 1).Center, road.At(-1).Center);
        var cut = road.At(road.Length * .4f);
        var nearest = road.Nearest(cut.Center.X, cut.Center.Z);
        Assert.InRange(nearest.Distance, 0, .0001f);
        Assert.Equal(cut.Station, nearest.Station, 4);
        var original = new TerrainSample3D(10, 1, 1);
        var center = road.Grade(original, road.At(0));
        Assert.Equal(new TerrainSample3D(2, 0, 0), center);
        var shoulder = road.Grade(original, road.At(0) with { Distance = 3.5f });
        Assert.Equal(.5f, shoulder.Blend, 5);
        Assert.Equal(.5f, shoulder.Density, 5);
        Assert.Equal(original, road.Grade(original, road.At(0) with { Distance = 8 }));
        Assert.Throws<ArgumentException>(() => new RoadLoop3D([new(), new(), new(), new()], 6));
    }

    [Fact]
    public void SuspensionCarriesTheCarAndGripControlsAccelerationSteeringBrakingAndReverse()
    {
        using var world = new BepuPhysicsWorld3D(new() { FixedDeltaSeconds = 1f / 120 });
        world.AddBody(new("road", new PhysicsShape3D.Box(new(100, 1, 100)), PhysicsPose3D.At(new(0, -.5f, 0)))
        {
            MotionType = PhysicsMotionType3D.Static,
        });
        world.AddBody(new("car", new PhysicsShape3D.Box(new(1.77f, .69f, 3.91f)), PhysicsPose3D.At(new(0, .63f, 0)))
        {
            Layer = 2, Mass = 1120,
        });
        var car = new RaycastCar3D(world, "car", new(1, 2));
        void Drive(int steps, CarInput3D input, float grip = 1)
        {
            for (int i = 0; i < steps; i++)
            {
                car.Apply(input, _ => grip);
                Assert.Empty(world.Step(new(world.Tick + 1)).Contacts);
            }
        }

        Drive(180, new(1, 0), grip: 0);
        Assert.InRange(world.GetBody("car").Pose.Position.Y, .55f, .57f);
        Assert.InRange(MathF.Abs(car.Speed), 0, .01f);
        Assert.All(car.Wheels, wheel => Assert.True(wheel.Grounded));
        Drive(150, new(1, 0));
        Assert.True(car.Speed > 5);
        Assert.True(world.GetBody("car").Pose.Position.Z < -3);
        Drive(110, new(.2f, .6f));
        Assert.True(world.GetBody("car").Pose.Position.X > .5f);
        Assert.True(car.Wheels[0].Steering < 0);
        Assert.Equal(0, car.Wheels[2].Steering);
        Drive(200, new(0, 0, 1));
        Assert.True(world.GetBody("car").Velocity.Linear.Length() < .1f);
        Drive(90, new(-.5f, 0));
        Assert.True(car.Speed < -1);
    }
}
