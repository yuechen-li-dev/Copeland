using System.Numerics;
using Aurelian.NativeComposition;
using Aurelian.Rendering.Contracts.Models;
using Aurelian.Spatial3D;
using Xunit;

namespace Aurelian.Physics3D.Bepu.Tests;

public sealed class OutdoorSceneTests
{
    [Fact]
    public void PlantingRespectsTerrainAndKeepsTheSameSitesOutsideAMask()
    {
        static float Slope(float x, float z) => .1f * x - .03f * z;
        var grass = NaturePatch3D.GrassClump("grass", 12, 14, .1f, .15f);
        var material = new ModelMaterial("grass") { DoubleSided = true, Metallic = 0 };
        Matrix4x4[] Scatter(float radius)
        {
            var patch = new NaturePatch3D(Slope);
            patch.Register("grass", grass, material);
            patch.Scatter(["grass"], 82, 120, new(-4), new(4), .6f, 1.3f,
                (x, z) => MathF.Abs(x) < radius ? 0 : 1);
            var set = patch.Build();
            foreach (var instance in set)
            {
                Assert.Same(grass, instance.Mesh);
                var site = instance.Transform.Translation;
                Assert.Equal(Slope(site.X, site.Z), site.Y);
                Assert.True(instance.Transform.GetDeterminant() > 0);
            }
            return set.Select(instance => instance.Transform).ToArray();
        }

        var all = Scatter(0);
        var verge = Scatter(1);
        Assert.InRange(verge.Length, 1, all.Length - 1);
        Assert.Equal(all.Where(matrix => MathF.Abs(matrix.Translation.X) >= 1), verge);
        Assert.Equal(verge, Scatter(1));
    }

    [Fact]
    public void FourSuspensionRaysCanSupportAChassisOnAnIndexedGrade()
    {
        // M0 feasibility probe. No steering, tire friction or drivetrain is implied.
        var slope = new CollisionMesh3D(
            [new(-6, -.3f, -6), new(-6, .3f, 6), new(6, .3f, 6), new(6, -.3f, -6)],
            [0, 1, 2, 0, 2, 3]);
        using var world = new BepuPhysicsWorld3D();
        world.AddBody(new("grade", new PhysicsShape3D.StaticMesh(slope), PhysicsPose3D.At(Vector3.Zero))
        {
            MotionType = PhysicsMotionType3D.Static,
            Layer = 1,
        });
        world.AddBody(new("chassis", new PhysicsShape3D.Box(new(1.7f, .4f, 3.5f)), PhysicsPose3D.At(new(0, .84f, 0)))
        {
            Mass = 1000,
            Layer = 2,
        });

        Vector3[] hubs = [new(-.7f, 0, -1.3f), new(.7f, 0, -1.3f), new(-.7f, 0, 1.3f), new(.7f, 0, 1.3f)];
        for (int tick = 1; tick <= 180; tick++)
        {
            var body = world.GetBody("chassis");
            foreach (var hub in hubs)
            {
                var arm = Vector3.Transform(hub, body.Pose.Orientation);
                var origin = body.Pose.Position + arm;
                var hit = world.Raycast(new(origin, -Vector3.UnitY, 1.2f), new(1, 1));
                Assert.True(hit.HasValue);
                Assert.Equal("grade", hit.Value.BodyId);
                Assert.Equal(.05f * origin.Z, hit.Value.Point.Y, 4);
                var velocity = body.Velocity.Linear + Vector3.Cross(body.Velocity.Angular, arm);
                float force = MathF.Max(0, 25000 * (.72f - hit.Value.Distance) - 3500 * velocity.Y);
                world.ApplyImpulse("chassis", Vector3.UnitY * (force * world.Options.FixedDeltaSeconds), arm);
            }
            Assert.Empty(world.Step(new(tick)).Contacts);
        }
        var settled = world.GetBody("chassis");
        Assert.InRange(settled.Pose.Position.Y, .61f, .63f);
        Assert.InRange(Vector3.Transform(Vector3.UnitZ, settled.Pose.Orientation).Y, .048f, .052f);
        Assert.InRange(settled.Velocity.Linear.Length(), 0, .01f);
    }
}
