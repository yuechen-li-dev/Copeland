using System.Numerics;
using Aurelian.NativeComposition;
using Aurelian.Rendering.Contracts.Models;
using Xunit;

namespace Aurelian.Physics3D.Bepu.Tests;

public sealed class TerrainFieldTests
{
    [Fact]
    public void HeightAndMasksFollowTheRenderedDiagonalEvenInASaddle()
    {
        var field = new TerrainField3D(new(-1, -1), 1, 1, 2,
            (x, z) => new(x * z, (x + 1) / 2, (z + 1) / 2));
        Assert.Equal(-1, field.Height(0, 0));
        Assert.Equal(new TerrainSample3D(0, .25f, .25f), field.Sample(-.5f, -.5f));
        Assert.Equal(new TerrainSample3D(.25f, .875f, .75f), field.Sample(.75f, .5f));
        Assert.Equal(new TerrainSample3D(-1, 0, 1), field.Sample(-8, 4));
        var mesh = field.Mesh("saddle", 2);
        Assert.Equal(new uint[] { 0, 2, 1, 2, 3, 1 }, mesh.Indices.ToArray());
        foreach (var vertex in mesh.Vertices)
        {
            Assert.True(vertex.Normal.Y > 0);
            Assert.Equal(1, vertex.Normal.Length(), 5);
            Assert.Equal(0, Vector3.Dot(vertex.Normal, new(vertex.Tangent.X, vertex.Tangent.Y, vertex.Tangent.Z)), 5);
            Assert.Equal(field.Sample(vertex.Position.X, vertex.Position.Z).Blend, vertex.Color.W);
        }
    }

    [Fact]
    public void LocalStampsModifyPlantingAndKeepIndependentChannels()
    {
        var field = new TerrainField3D(new(-3), 6, 6, 1, (_, _) => new(2));
        field.Stamp(new(0, 0, 2, Raise: 2, Blend: 1, Hardness: 0));
        Assert.Equal(new TerrainSample3D(4, 1, 1), field.Sample(0, 0));
        Assert.Equal(new TerrainSample3D(3, .5f, 1), field.Sample(1, 0));
        field.Stamp(new(0, 0, 1, Grade: 0, Density: 0, Strength: .5f));
        Assert.Equal(new TerrainSample3D(2, 1, .5f), field.Sample(0, 0));
        Assert.Equal(new TerrainSample3D(2, 0, 1), field.Sample(2, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => field.Stamp(new(0, 0, 1, Density: float.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() => field.Stamp(new(0, 0, 0)));

        var patch = new NaturePatch3D(field.Height);
        patch.Register("grass", NaturePatch3D.GrassClump("grass", 1, 6, .1f, .2f), new("grass"));
        patch.Plant("grass", .5f, .5f);
        Assert.Equal(field.Height(.5f, .5f), patch.Build()[0].Transform.Translation.Y);
    }

    [Fact]
    public void TerrainPackingPreservesBothLinearAoRoughnessPairs()
    {
        var a = new ModelTexture("a", 1, 1, [23, 41, 0, 255]);
        var b = new ModelTexture("b", 1, 1, [103, 198, 0, 255]);
        var material = TerrainMaterial3D.Blend("floor", new(a, b, a), new(b, a, b));
        material.Validate();
        Assert.Same(a, material.BaseColorTexture!.Texture);
        Assert.Same(b, material.EmissiveTexture!.Texture);
        Assert.Equal(new byte[] { 23, 41, 103, 198 }, material.MetallicRoughnessTexture!.Texture.Rgba.ToArray());
        Assert.Throws<InvalidDataException>(() => (material with { VertexWetness = true }).Validate());
        Assert.Throws<InvalidDataException>(() => (material with { WindFlexibility = .1f }).Validate());
    }

    [Fact]
    public void GrassLevelsShareTipsAndPreserveFullDetailGeometry()
    {
        var original = NaturePatch3D.GrassClump("grass", 55, 26, .16f, .24f);
        var mesh = NaturePatch3D.GrassClump("grass", 55, 26, .16f, .24f, prepareLods: true);
        var full = mesh.Indices.Select(index => mesh.Vertices[(int)index]);
        Assert.Equal(original.Indices.Select(index => original.Vertices[(int)index]), full);
        Assert.Equal(new uint[] { 78, 26, 13 }, mesh.LodRanges.Select(level => level.IndexCount / 3));
        foreach (var level in mesh.LodRanges.Skip(1))
        {
            for (uint i = 2; i < level.IndexCount; i += 3)
            {
                uint tip = mesh.PackedIndices[(int)(level.FirstIndex + i)];
                Assert.Contains(tip, mesh.Indices);
            }
        }
    }
}
