using System.Numerics;
using System.Collections.Immutable;
using Aurelian.Graphics.FramePlans;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Rendering.Contracts.Models;
using Xunit;

namespace Aurelian.Graphics.Tests;

public sealed class ClusterVisibilityTests
{
    [Fact]
    public void ClustersPreserveEveryTriangleAndBoundEveryReferencedVertex()
    {
        var vertices = Enumerable.Range(0, 513).Select(index => new NativeModel3DVertex(
            new(index % 17, index / 17, index % 3 * .1f), Vector3.UnitZ, Vector4.One, Vector2.Zero, new(1, 0, 0, 1))).ToArray();
        var mesh = new NativeMesh3D("partition", vertices, Enumerable.Range(0, vertices.Length).Select(index => (uint)index));
        var clusters = NativeMeshClusters3D.Build(mesh);
        Assert.Equal(2, clusters.Length);
        Assert.Equal(0u, clusters[0].FirstIndex);
        Assert.Equal(clusters[0].IndexCount, clusters[1].FirstIndex);
        Assert.Equal(mesh.Indices.Length, clusters.Sum(cluster => (int)cluster.IndexCount));
        foreach (var cluster in clusters)
        {
            Assert.InRange(cluster.IndexCount, 3u, 384u);
            Vector3 center = new(cluster.Sphere.X, cluster.Sphere.Y, cluster.Sphere.Z);
            foreach (uint index in mesh.Indices.Skip((int)cluster.FirstIndex).Take((int)cluster.IndexCount))
            {
                Assert.True(Vector3.Distance(mesh.Vertices[(int)index].Position, center) <= cluster.Sphere.W);
            }
        }
        Assert.Equal(clusters.ToArray(), NativeMeshClusters3D.Build(mesh).ToArray());
    }

    [Fact]
    public void ResidentAdmissionSnapshotsTheListAndRejectsInvalidStaticContracts()
    {
        var mesh = Triangle();
        var material = new ModelMaterial("opaque");
        var source = new[] { new SceneInstance3D("one", mesh, material, Matrix4x4.Identity) };
        var resident = new NativeInstanceSet3D(source);
        source[0] = source[0] with { Identity = "replaced" };
        Assert.Equal("one", resident[0].Identity);
        Assert.Throws<InvalidDataException>(() => new NativeInstanceSet3D([source[0], source[0]]));
        Assert.Throws<InvalidDataException>(() => new NativeInstanceSet3D([source[0] with { Transform = Matrix4x4.CreateScale(0) }]));
        Assert.Throws<NotSupportedException>(() => new NativeInstanceSet3D([source[0] with { PreviousTransform = Matrix4x4.Identity }]));
    }

    [Fact]
    public void StaticStreamPacksGroupedTransformsAndCandidateIndicesInIdenticalOrder()
    {
        var mesh = Triangle();
        var a = new ModelMaterial("oak");
        var b = new ModelMaterial("pine");
        var stream = new NativeStaticStream3D();
        var window = stream.Prepare([
            new("first", mesh, a, Matrix4x4.CreateTranslation(1, 0, 0)),
            new("other", mesh, b, Matrix4x4.CreateTranslation(2, 0, 0)),
            new("last", mesh, a, Matrix4x4.CreateScale(2) * Matrix4x4.CreateTranslation(3, 0, 0)),
        ]);
        var data = window.StreamData!;
        Assert.Same(stream, data.Owner);
        Assert.Equal(new[] { 1f, 3f, 2f }, new[] { data.Transforms[0].W, data.Transforms[9].W, data.Transforms[18].W });
        Assert.Equal(data.Transforms[9], data.Transforms[12]);
        Assert.Equal(.5f, data.Transforms[15].X);
        Assert.Equal(2, data.Candidates.Length);
        Assert.Equal(new uint[] { 0, 1 }, data.Candidates[0].Select(candidate => candidate.FirstInstance));
        Assert.Equal(2u, Assert.Single(data.Candidates[1]).FirstInstance);
        Assert.Equal(new[]
        {
            data.Candidates[0][0].InstanceSphere,
            data.Candidates[0][1].InstanceSphere,
            data.Candidates[1][0].InstanceSphere,
        }, data.InstanceBounds);
        Assert.False(window.HasMotion);
        Assert.Null(new NativeInstanceSet3D(window).StreamData);
    }

    [Fact]
    public void StreamedShadowRangePreservesGrazingCastersAndGroupOffsets()
    {
        var planes = VulkanClusterVisibility3D.Planes(Matrix4x4.Identity);
        Vector4[] bounds =
        [
            new(0, 0, .5f, .1f), // Previous group
            new(0, 0, -1, .1f),
            new(1.25f, 0, .5f, .25f), // Touches the edge
            new(0, -3, .5f, .1f), // Interior gap stays in the contiguous draw
            new(0, 0, 1.2f, .21f),
            new(0, 0, 2, .1f),
            new(0, 0, .5f, .1f), // Next group
        ];
        Assert.Equal((2u, 3u), NativeStaticStream3D.Prepared.ShadowRange(bounds, planes, 1, 5));
        Assert.Equal(0u, NativeStaticStream3D.Prepared.ShadowRange(bounds, planes, 5, 1).Count);
        Assert.Equal((0u, 7u), NativeStaticStream3D.Prepared.ShadowRange(bounds, planes, 0, 7));
    }

    [Fact]
    public void StreamedShadowCasterCanBendIntoTheCascade()
    {
        var mesh = Triangle();
        var calm = new ModelMaterial("still");
        var moving = new ModelMaterial("leaf") { WindFlexibility = 1, WindLimit = .2f };
        var transform = Matrix4x4.CreateTranslation(1.3f, 0, .5f);
        var stream = new NativeStaticStream3D();
        var window = stream.Prepare([
            new("still", mesh, calm, transform),
            new("leaf", mesh, moving, transform),
        ]);
        var planes = VulkanClusterVisibility3D.Planes(Matrix4x4.Identity);
        var bounds = window.StreamData!.InstanceBounds;
        Assert.Equal((1u, 1u), NativeStaticStream3D.Prepared.ShadowRange(bounds, planes, 0, 2));
    }

    [Fact]
    public void StaticStreamPreloadsFutureMaterialsWithoutAddingDraws()
    {
        var asphalt = new ModelMaterial("asphalt");
        var grass = new ModelMaterial("grass");
        var stream = new NativeStaticStream3D(asphalt, grass, grass);
        var window = stream.Prepare([new("road", Triangle(), asphalt, Matrix4x4.Identity)]);
        Assert.Single(window);
        Assert.Single(window.StreamData!.Candidates);
        Assert.Equal(new[] { asphalt, grass }, window.StreamData.RasterMaterials);
    }

    [Fact]
    public void StaticStreamRejectsInvalidInputsBeforePreparingGraphicsResources()
    {
        var stream = new NativeStaticStream3D();
        var tree = new SceneInstance3D("tree", Triangle(), new("bark"), Matrix4x4.Identity);
        Assert.Throws<InvalidDataException>(() => stream.Prepare([tree, tree]));
        Assert.Throws<InvalidDataException>(() => stream.Prepare([tree with { Transform = default }]));
        Assert.Throws<InvalidDataException>(() => stream.Prepare(Enumerable.Range(0, 129)
            .Select(i => tree with { Identity = $"tree{i}", Material = new($"bark{i}") })));
    }

    [Fact]
    public void ComputeToIndirectHazardIsRepresentedAndWrongQueueIsRejected()
    {
        var graph = new FrameGraphBuilder();
        var arguments = graph.Resource("arguments", "buffer", 16, 1);
        graph.Pass("cull", 0, FrameQueue.Compute).Write(arguments, FrameAccess.ComputeWrite);
        graph.Pass("draw", 1, sideEffect: true).Read(arguments, FrameAccess.Indirect);
        FramePlan plan = FramePlanCompiler.Compile(graph.Build());
        Assert.Contains(plan.Tape, instruction => instruction.Op == FrameTapeOp.Barrier
            && instruction.Before == FrameAccess.ComputeWrite && instruction.After == FrameAccess.Indirect);
        graph = new();
        arguments = graph.Resource("arguments", "buffer", 16, 1, FrameLifetime.Imported, initialized: true);
        graph.Pass("invalid", 0, FrameQueue.Compute, sideEffect: true).Read(arguments, FrameAccess.Indirect);
        Assert.Equal("AUR-PLAN-005", Assert.Throws<FramePlanException>(() => FramePlanCompiler.Compile(graph.Build())).Code);
    }

    [Fact]
    public void SphereTransformBoundsShearNonuniformScaleAndRotation()
    {
        Vector4 sphere = new(.2f, -.3f, .4f, 2);
        Matrix4x4 shear = new(1, .6f, -.2f, 0, -.3f, 1, .5f, 0, .2f, 0, 1, 0, 4, -7, 2, 1);
        foreach (Matrix4x4 transform in new[] { shear, Matrix4x4.CreateScale(.2f, 3, .7f) * Matrix4x4.CreateRotationY(.7f) })
        {
            Vector4 bound = NativeMeshClusters3D.TransformSphere(sphere, transform);
            Vector3 center = new(sphere.X, sphere.Y, sphere.Z);
            Vector3 transformedCenter = new(bound.X, bound.Y, bound.Z);
            for (int index = 0; index < 512; index++)
            {
                Vector3 direction = Vector3.Normalize(new(MathF.Sin(index * 1.7f), MathF.Cos(index * .9f), MathF.Sin(index * 2.3f)));
                Vector3 point = Vector3.Transform(center + direction * sphere.W, transform);
                Assert.True(Vector3.Distance(point, transformedCenter) <= bound.W);
            }
        }
    }

    [Fact]
    public void ConstantClipPlaneRemainsConservativelyVisible()
    {
        Matrix4x4 camera = Matrix4x4.Identity;
        camera.M14 = -1;
        Assert.True(Matrix4x4.Invert(camera, out _));
        Vector4[] planes = VulkanClusterVisibility3D.Planes(camera);
        Assert.Equal(new Vector4(0, 0, 0, 1), planes[0]);
        Assert.All(planes, plane => Assert.True(float.IsFinite(plane.X) && float.IsFinite(plane.Y)
            && float.IsFinite(plane.Z) && float.IsFinite(plane.W)));
    }

    [Fact]
    public void BindlessDescriptorCapacityIsRejectedBeforeGpuAdmission()
    {
        var mesh = Triangle();
        var pixels = ImmutableArray.Create<byte>(255, 255, 255, 255);
        var sampler = new ModelSampler();
        var instances = Enumerable.Range(0, 820).Select(index =>
        {
            ModelTextureBinding Channel(int channel) => new(new($"texture-{index}-{channel}", 1, 1, pixels), sampler);
            var material = new ModelMaterial("material-" + index)
            {
                BaseColorTexture = Channel(0), MetallicRoughnessTexture = Channel(1), NormalTexture = Channel(2),
                OcclusionTexture = Channel(3), EmissiveTexture = Channel(4),
            };
            return new SceneInstance3D("instance-" + index, mesh, material, Matrix4x4.Identity);
        });
        var resident = new NativeInstanceSet3D(instances);
        Assert.Contains("AUR-BINDLESS-002", Assert.Throws<InvalidDataException>(() =>
            VulkanBindlessMaterials3D.ValidateCapacity(resident)).Message);
    }

    private static NativeMesh3D Triangle() => new("triangle", [
        new(new(0, 0, 0), Vector3.UnitZ, Vector4.One, Vector2.Zero, new(1, 0, 0, 1)),
        new(new(1, 0, 0), Vector3.UnitZ, Vector4.One, Vector2.Zero, new(1, 0, 0, 1)),
        new(new(0, 1, 0), Vector3.UnitZ, Vector4.One, Vector2.Zero, new(1, 0, 0, 1)),
    ], [0, 1, 2]);
}
