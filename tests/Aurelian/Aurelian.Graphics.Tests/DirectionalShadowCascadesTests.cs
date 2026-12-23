using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Rendering.Contracts.Models;
using Xunit;

namespace Aurelian.Graphics.Tests;

public sealed class DirectionalShadowCascadesTests
{
    [Fact]
    public void SpeedZoomKeepsShadowTexelsOnTheSameWorldGrid()
    {
        var eye = new Vector3(487, 91, -316);
        var view = Matrix4x4.CreateLookAt(eye, eye + new Vector3(.48f, -.22f, -.86f), Vector3.UnitY);
        var settings = Graphics3DSettings.Default with { ShadowDistance = 53, ShadowFitVerticalFov = 1.025f };
        DirectionalShadowCascades3D Fit(float fov)
        {
            var lens = Matrix4x4.CreatePerspectiveFieldOfView(fov, 16f / 9, .75f, 3200);
            lens.M22 *= -1;
            return DirectionalShadowCascades3D.Create(settings, view * lens, eye);
        }

        var cruise = Fit(.94f);
        foreach (float lens in new[] { .975f, 1f, 1.00008f, 1.025f })
        {
            var zoom = Fit(lens);
            for (int i = 0; i < 3; i++)
            {
                var a = Vector3.Transform(eye, cruise.Cameras[i]);
                var b = Vector3.Transform(eye, zoom.Cameras[i]);
                Assert.Equal(a.X, b.X, 5);
                Assert.Equal(a.Y, b.Y, 5);
                Assert.Equal(cruise.Cameras[i].M11, zoom.Cameras[i].M11, 6);
            }
        }
        // A wider lens must still grow the fit instead of clipping its edges.
        Assert.True(MathF.Abs(Fit(1.15f).Cameras[2].M11) < MathF.Abs(cruise.Cameras[2].M11));
    }

    [Fact]
    public void LongAndInfiniteProjectionsDoNotImposeAnArtificialOneKilometreCap()
    {
        var settings = Graphics3DSettings.Default with { ShadowDistance = 5000 };
        foreach (float far in new[] { 10000f, float.PositiveInfinity })
        {
            Matrix4x4 camera = Matrix4x4.CreatePerspectiveFieldOfView(1, 1.5f, .1f, far);
            camera.M22 *= -1;
            var cascades = DirectionalShadowCascades3D.Create(settings, camera, Vector3.Zero);
            Assert.Equal(5000, cascades.Ends.Z, 2);
        }
    }

    [Fact]
    public void CoverageStopsAtTheActualFiniteCameraFarPlane()
    {
        Matrix4x4 camera = Matrix4x4.CreatePerspectiveFieldOfView(1, 1.5f, .1f, 20);
        camera.M22 *= -1;
        var cascades = DirectionalShadowCascades3D.Create(Graphics3DSettings.Default, camera, Vector3.Zero);
        Assert.InRange(cascades.Ends.Z, 19.99f, 20.01f);
    }

    [Fact]
    public void PracticalSplitsConcentrateResolutionNearTheCamera()
    {
        Matrix4x4 camera = Matrix4x4.CreatePerspectiveFieldOfView(1, 1.5f, .1f, 500);
        camera.M22 *= -1;
        var cascades = DirectionalShadowCascades3D.Create(Graphics3DSettings.Default, camera, Vector3.Zero);
        // The default 100 m distance used to put the first split at 16 m; the log/uniform blend puts it near 9 m.
        Assert.InRange(cascades.Ends.X, 8.5f, 9.5f);
        Assert.True(cascades.Ends.X < cascades.Ends.Y && cascades.Ends.Y < cascades.Ends.Z);
        Assert.Equal(100, cascades.Ends.Z, 2);
    }

    [Theory]
    [InlineData(.1f, 100f)]
    [InlineData(.5f, 40f)]
    [InlineData(5f, 6f)]
    [InlineData(50f, 20f)]
    public void PracticalSplitsIncreaseAndEndAtTheShadowDistance(float near, float far)
    {
        float previous = 0;
        for (int index = 1; index <= 3; index++)
        {
            float split = DirectionalShadowCascades3D.PracticalSplit(near, far, index);
            Assert.True(float.IsFinite(split) && split > previous && split <= far + .001f);
            previous = split;
        }
        Assert.Equal(far, DirectionalShadowCascades3D.PracticalSplit(near, far, 3), 3);
    }
}
