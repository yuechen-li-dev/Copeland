using System.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace Aurelian.Physics3D.Bepu.Tests;

public sealed class RallyDriveTests(ITestOutputHelper output) : IDisposable
{
    private readonly BepuPhysicsWorld3D world = new(new() { FixedDeltaSeconds = 1f / 120, EnableSleeping = false });

    private RaycastCar3D Start(float speed)
    {
        world.AddBody(new("road", new PhysicsShape3D.Box(new(100, 1, 1000)), PhysicsPose3D.At(new(0, -.5f, 0)))
        {
            MotionType = PhysicsMotionType3D.Static,
        });
        world.AddBody(new("car", new PhysicsShape3D.Box(new(1.77f, .69f, 3.91f)), PhysicsPose3D.At(new(0, .56f, 0)))
        {
            Layer = 2,
            Mass = 1120,
            Velocity = new(new(0, 0, -speed), Vector3.Zero),
        });
        return new RaycastCar3D(world, "car", new(1, 2));
    }

    private void Step(RaycastCar3D car, CarInput3D input, TireSurface3D surface)
    {
        car.Drive(input, _ => surface);
        Assert.Empty(world.Step(new(world.Tick + 1)).Contacts);
    }

    [Fact]
    public void BrakingFromFiftyKmhAndCoastingReflectTheTireSurface()
    {
        const float speed = 50 / 3.6f;
        var car = Start(speed);
        float lastCoast = speed;
        (TireSurface3D Surface, float MinStop, float MaxStop)[] cases =
        [
            (TireSurface3D.Asphalt, 9, 11),
            (TireSurface3D.Gravel, 12, 13),
            (TireSurface3D.Dirt, 14, 17),
            (TireSurface3D.Grass, 20, 23),
        ];
        foreach (var (surface, minStop, maxStop) in cases)
        {
            Reset();
            for (int i = 0; i < 120; i++) Step(car, default, surface);
            float coast = car.Speed;
            Assert.True(coast < lastCoast);
            lastCoast = coast;
            Reset();
            for (int i = 0; i < 600; i++)
            {
                Step(car, new(0, 0, 1), surface);
                if (world.GetBody("car").Velocity.Linear.Length() < .2f) break;
            }
            var stopped = world.GetBody("car");
            Assert.True(stopped.Velocity.Linear.Length() < .2f);
            float distance = -stopped.Pose.Position.Z;
            output.WriteLine($"Grip {surface.Grip:F2}, coast {coast:F2} m/s, stop {distance:F2} m");
            Assert.InRange(distance, minStop, maxStop);
        }

        void Reset()
        {
            world.SetMotion("car", PhysicsPose3D.At(new(0, .56f, 0)), new(new(0, 0, -speed), Vector3.Zero));
            car.Reset();
        }
    }

    [Fact]
    public void IndependentContactsAndRearLockSurviveASurfaceChange()
    {
        var car = Start(10);
        Step(car, default, TireSurface3D.Asphalt);
        float front = car.Wheels[0].Spin;
        float rear = car.Wheels[2].Spin;
        car.Drive(new(0, .5f, Handbrake: true), point =>
            point.Z < -1 ? TireSurface3D.Grass : TireSurface3D.Asphalt);
        Assert.All(car.Wheels.Take(2), wheel =>
        {
            Assert.Equal(TireSurface3D.Grass, wheel.Surface);
            Assert.NotEqual(front, wheel.Spin);
            Assert.True(wheel.Steering < 0);
        });
        Assert.All(car.Wheels.Skip(2), wheel =>
        {
            Assert.Equal(TireSurface3D.Asphalt, wheel.Surface);
            Assert.Equal(rear, wheel.Spin, 5);
            Assert.True(wheel.Sliding);
        });
    }

    [Fact]
    public void AutomaticShiftsBrakesReversesAndResets()
    {
        var car = Start(0);
        for (int i = 0; i < 720; i++) Step(car, new(1, 0), TireSurface3D.Asphalt);
        Assert.True(car.Gear >= 3);
        Assert.InRange(car.Rpm, 2900, 6900);
        for (int i = 0; i < 480; i++) Step(car, new(0, 0, 1), TireSurface3D.Asphalt);
        Assert.Equal(1, car.Gear);
        Assert.True(Math.Abs(car.Speed) < .2f);
        for (int i = 0; i < 120; i++) Step(car, new(-1, 0), TireSurface3D.Asphalt);
        Assert.Equal(-1, car.Gear);
        Assert.True(car.Speed < -2);
        car.Reset();
        Assert.Equal(1, car.Gear);
        Assert.Equal(950, car.Rpm);
    }

    [Fact]
    public void ShoulderBlendingClampsAndRejectsInvalidCoefficients()
    {
        var road = TireSurface3D.Asphalt;
        var verge = TireSurface3D.Grass;
        Assert.Equal(road, TireSurface3D.Blend(road, verge, -1));
        Assert.Equal(verge, TireSurface3D.Blend(road, verge, 2));
        var edge = TireSurface3D.Blend(road, verge, .5f);
        Assert.Equal((road.Grip + verge.Grip) / 2, edge.Grip, 5);
        Assert.Throws<ArgumentException>(() => new TireSurface3D(-1, 0, 0));
        Assert.Throws<ArgumentException>(() => new TireSurface3D(1, float.NaN, 1));
    }

    public void Dispose() => world.Dispose();
}
