using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aurelian.Assets.Models;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.NativeComposition;
using Aurelian.Rendering.Contracts.Models;
using SkiaSharp;
using static System.MathF;

internal static partial class ForestClearing
{
    private static float Trail(float z) => 1.42f * Sin(z * .47f) - .48f;

    private static float Height(float x, float z)
    {
        float distance = Sqrt(x * x + z * z);
        float rim = Max(0, distance - 5);
        float ridge = Max(0, distance - 21) * (.56f + .24f * Sin(x * .36f));
        return ridge + .09f * Sin(x * .7f + z * .8f) + .12f * Cos(z * .54f) + .045f * Sin(x * 2 + z)
            + rim * (.14f + .086f * Cos(x * .26f) + .088f * Sin(z * .35f))
            + 1.35f * Exp(-.083f * ((x + 5) * (x + 5) + (z + 2) * (z + 2)));
    }

    private static NaturePatch3D LoadPlants(string directory, bool wind, RoutePack? pack = null)
    {
        var catalog = ModelAssetCatalog.Load(Path.Combine(directory, "assets.toml"));
        var patch = new NaturePatch3D(Height);
        var treeCatalog = pack?.TreeCatalog is string file ? ModelAssetCatalog.Load(file) : catalog;
        string[] trees = pack?.Trees ?? ["fir", "fir_far", "cedar", "maple", "pine"];
        foreach (var name in trees.Distinct())
        {
            patch.Register(name, treeCatalog.Model(name).Current, prepare: part =>
            {
                // Only our Midori exports guarantee the fan topology used by TreePart.
                // Flattening a domed fan shifts the needle atlas across the entire canopy.
                // A moving stage camera keeps the authored boughs. Grass still uses GPU LOD.
                if (pack is { TreeCatalog: null } && !part.Material.AlphaMask)
                    return PrepareBranches(part);
                var prepared = TreePart(name, part, wind, flatten: pack is null);
                if (pack is null || !prepared.Material.AlphaMask) return prepared;
                var tint = new Vector4(new Vector3(pack.LeafColor), 1);
                return prepared with
                {
                    Material = prepared.Material with { AlphaCutoff = name == "maple" ? .46f : .27f },
                    Vertices = [.. prepared.Vertices.Select(vertex => vertex with { Color = vertex.Color * tint })],
                };
            });
        }
        foreach (var name in new[] { "tree_stump_01", "dead_tree_trunk" })
        {
            patch.Register(name, catalog.Model(name).Current, prepare: part => TreePart(name, part, wind));
        }
        foreach (var name in new[] { "rock_moss_set_01", "fern_02", "flower_empodium", "shrub_sorrel_01" })
        {
            patch.Register(name, catalog.Model(name).Current, separate: true, prepare: part =>
            {
                if (!wind || name == "rock_moss_set_01") return part;
                return part with { Material = part.Material with { WindFlexibility = .085f, WindLimit = .045f } };
            });
        }
        var grass = new ModelMaterial("meadow")
        {
            DoubleSided = true, Metallic = 0, Roughness = .91f,
            WindFlexibility = wind ? .29f : 0, WindLimit = .075f,
        };
        string[] grasses = Variants("tuft", 4);
        if (pack is not null)
            grass = grass with { BaseColor = Vector4.Min(Vector4.One, new Vector4(new Vector3(pack.GrassColor), 1)) };
        for (int i = 0; i < grasses.Length; i++)
        {
            string name = grasses[i];
            patch.Register(name, NaturePatch3D.GrassClump(name, i + 8, 26, .16f, .24f, prepareLods: true), grass);
        }
        return patch;
    }

    private static Native3DScene Compose(NaturePatch3D plants, ModelMaterial ground, TerrainField3D field)
    {
        var patch = plants.Replant(field.Height);
        float Meadow(float x, float z) => field.Sample(x, z).Density;
        float Understory(float x, float z)
        {
            if (Vector2.Distance(new(x, z), new(-2.81f, .48f)) < 1.46f) return 0;
            if (Vector2.Distance(new(x, z), new(3.74f, -.86f)) < 1.1f) return 0;
            return Meadow(x, z);
        }
        var floor = field.Mesh("floor", 2.65f, (sample, normal) =>
            Vector3.Lerp(new(.73f, .71f, .65f), new(.49f, .63f, .36f), sample.Blend) * (.8f + .2f * normal.Y));
        patch.Register("floor", floor, ground);
        patch.Plant("floor", 0, 0, sink: field.Height(0, 0));

        // Frame the path between old trunks. The eastern break admits the morning sun.
        patch.Plant("fir", -3.73f, 2.28f, .66f, .3f, .29f);
        patch.Plant("fir", 4.33f, 1.94f, .74f, 2.2f, .26f);
        patch.Plant("maple", -6.9f, -3.9f, .52f, 1.3f);
        patch.Plant("pine", 7.9f, -3.3f, .52f, 1.5f);
        patch.Plant("fir", -3.9f, -8.2f, .69f, 1.7f);
        patch.Plant("fir", .14f, -11.6f, .57f, 3.5f);
        patch.Plant("maple", 8, 5, .65f);
        patch.Plant("fir_far", 9.7f, -16.3f, .71f, 1.14f, .21f);
        patch.Plant("fir", 11.7f, -9.2f, .47f, 3.7f, .19f);
        patch.Plant("fir_far", 3.7f, -12.4f, .43f, 2.1f, .21f);
        patch.Plant("maple", 13, -18, .89f, 2.5f, .22f);
        patch.Plant("maple", 15, -27, .86f, 2.1f, .24f);
        patch.Plant("fir_far", 12, -23, .87f, .55f, .21f);
        patch.Plant("cedar", 10, -28, .85f, 1.36f, .38f);
        patch.Plant("fern_02.0", -1.55f, 4.3f, 1.55f, .4f);
        patch.Plant("fern_02.1", 2.7f, 3.8f, 1.64f, 2.4f);
        patch.Plant("fern_02.2", 1.32f, 3.15f, 1.19f, .92f);
        patch.Scatter(["fir_far", "fir_far", "maple", "cedar", "maple"], 173, 313, new(-33, -38), new(33, 17),
            .29f, .61f, (x, z) =>
            {
                float radius = Sqrt(x * x + z * z);
                if (radius < 10 || radius > 37) return 0;
                if (Abs(x + z * .65f) < 5.7f && z < 0 && z > -27) return 0;
                return .52f;
            }, .16f);

        patch.Plant("rock_moss_set_01.1", -2.81f, .48f, .84f, .8f);
        patch.Plant("rock_moss_set_01.3", 3.74f, -.86f, .82f, 2.6f);
        patch.Plant("rock_moss_set_01.4", 2.08f, 3.4f, .46f, .74f);
        patch.Plant("dead_tree_trunk", -2.6f, -2, 1.45f, .51f, .103f, -.257f);
        patch.Plant("tree_stump_01", 1.85f, -.52f, 1.58f, .43f);
        string[] rocks = Variants("rock_moss_set_01", 6);
        patch.Scatter(rocks, 210, 72, new(-15, -15), new(15, 9), .34f, 1.52f,
            (x, z) => x * x + z * z > 37 ? 1 : 0);

        patch.Scatter(rocks, 318, 120, new(-2.5f, -3), new(2.6f, 6), .012f, .070f,
            (x, z) => MathF.Abs(MathF.Abs(x - Trail(z)) - .72f) < .42f ? 1 : .13f);

        patch.Scatter(Variants("tuft", 4), 5, 17500, new(-11, -11), new(11, 8), .35f, 1.08f, Meadow);
        patch.Scatter(Variants("fern_02", 4), 774, 620, new(-13, -14), new(13, 9), .76f, 2.12f,
            (x, z) => Understory(x, z) * (.68f + .3f * Cos(z * 2)));
        patch.Scatter(Variants("shrub_sorrel_01", 11), 49, 1750, new(-6, -6), new(6, 7),
            1.8f, 4.4f, Meadow);
        patch.Scatter(Variants("flower_empodium", 5), 177, 1520, new(-6, -6), new(6, 6), .84f, 1.7f,
            (x, z) => Meadow(x, z) * Max(0, Sin(x * 2.4f + z) * Cos(z * 2) + .03f));
        patch.Scatter(Variants("flower_empodium", 5), 23, 125, new(-1.85f, .6f), new(-.48f, 3.9f),
            .97f, 1.92f, Meadow);
        patch.Scatter(Variants("flower_empodium", 5), 38, 110, new(1.4f, -2.6f), new(3.7f, 1.43f),
            .8f, 1.6f, Meadow);
        return new([], []) { Instances = patch.Build() };
    }

    private static string[] Variants(string name, int count) =>
        Enumerable.Range(0, count).Select(i => $"{name}.{i}").ToArray();

    private static float Clamp01(float value) => Math.Clamp(value, 0, 1);

    private static List<TerrainBrush3D> LoadBrushes(string recipe)
    {
        return JsonSerializer.Deserialize<List<TerrainBrush3D>>(File.ReadAllText(recipe),
            new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
            ?? throw new InvalidDataException("Expected a terrain brush list.");
    }

    private static TerrainField3D AuthorTerrain(IEnumerable<TerrainBrush3D> brushes)
    {
        var field = new TerrainField3D(new(-40), 400, 400, .2f, (x, z) =>
        {
            float trail = Clamp01((Abs(x - Trail(z)) - .54f + .12f * Cos(z * 5)) * 1.7f);
            float patch = .69f + .27f * Sin(z * 2.7f + x) + .19f * Cos(x * 3.8f - z * 1.9f);
            float leaves = trail * Clamp01(.68f + .26f * Sin(x * 1.9f - z) + .16f * Cos(x + z * 2.3f));
            return new(Height(x, z), leaves, Clamp01(trail * patch));
        });
        foreach (var brush in brushes)
        {
            field.Stamp(brush);
        }
        return field;
    }

    private static TerrainLayer3D GroundLayer(string directory, string prefix)
    {
        ModelTexture Map(string name)
        {
            string path = Path.Combine(directory, name + ".jpg");
            using var bitmap = SKBitmap.Decode(path, new SKImageInfo(2048, 2048, SKColorType.Rgba8888, SKAlphaType.Opaque));
            var bytes = new byte[bitmap.ByteCount];
            Marshal.Copy(bitmap.GetPixels(), bytes, 0, bytes.Length);
            if (name == "gravel_arm")
            {
                // Keep dry, compacted gravel rough at grazing sun angles.
                for (int i = 1; i < bytes.Length; i += 4)
                {
                    bytes[i] = Math.Max(bytes[i], (byte)190);
                }
            }
            return new(path, bitmap.Width, bitmap.Height, [.. bytes]);
        }

        return new(Map(prefix + "Diffuse"), Map(prefix + "nor_gl"), Map(prefix + "arm"));
    }

    private static ModelMaterial Ground(string directory, bool gravel = false)
    {
        TerrainLayer3D Layer(string prefix) => GroundLayer(directory, prefix);
        if (gravel)
        {
            return TerrainMaterial3D.Blend("forest.road", Layer("gravel_"), Layer("leaves_")) with { NormalScale = .65f };
        }
        return TerrainMaterial3D.Blend("forest.floor", Layer(""), Layer("leaves_"));
    }

    // Midori writes disconnected bark strips in vertex order. A cut is safe only
    // when all remaining indices lie above every vertex referenced so far.
    // Drop whole fine twigs by surface area, never individual faces of the trunk.
    internal static ModelPrimitive PrepareBranches(ModelPrimitive part)
    {
        var indices = part.Indices;
        var minimum = new int[indices.Length / 3 + 1];
        minimum[^1] = int.MaxValue;
        for (int i = indices.Length - 3; i >= 0; i -= 3)
        {
            int first = Math.Min(indices[i], Math.Min(indices[i + 1], indices[i + 2]));
            minimum[i / 3] = Math.Min(first, minimum[i / 3 + 1]);
        }

        var medium = new List<int>();
        var far = new List<int>();
        int maximum = -1;
        int start = 0;
        float area = 0;
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = part.Vertices[indices[i]].Position;
            var b = part.Vertices[indices[i + 1]].Position;
            var c = part.Vertices[indices[i + 2]].Position;
            area += Vector3.Cross(b - a, c - a).Length() * .5f;
            int last = Math.Max(indices[i], Math.Max(indices[i + 1], indices[i + 2]));
            maximum = Math.Max(maximum, last);
            if (maximum >= minimum[i / 3 + 1]) continue;

            var strip = indices.AsSpan(start, i + 3 - start);
            if (area >= .1f) medium.AddRange(strip);
            if (area >= .36f) far.AddRange(strip);
            area = 0;
            start = i + 3;
        }

        // Estimated feature sizes in metres for the existing projected-error selector.
        var levels = new List<ModelLod>();
        if (medium.Count > 0 && medium.Count < indices.Length)
            levels.Add(new([.. medium], .12f));
        if (far.Count > 0 && far.Count < medium.Count)
            levels.Add(new([.. far], .26f));
        return part with { Lods = [.. levels] };
    }

    private static ModelPrimitive TreePart(string species, ModelPrimitive part, bool wind, bool flatten = true)
    {
        if (!part.Material.AlphaMask) return part;
        if (wind)
        {
            part = part with { Material = part.Material with { WindFlexibility = .012f, WindLimit = .135f } };
        }
        if (!flatten || species is not ("fir" or "maple")) return part;

        // Midori level-zero boughs are hexagonal fans. Retain their full
        // perimeter and UVs while flattening the central dome at distance.
        var indices = part.Indices;
        var flat = new List<int>();
        if (indices.Length % 18 != 0) throw new InvalidDataException("Expected six triangles per bough.");
        for (int i = 0; i < indices.Length; i += 18)
        {
            for (int side = 0; side < 6; side++)
            {
                int start = i + 3 * side;
                if (indices[start] != indices[i] || indices[start + 2] != indices[i + 3 * ((side + 1) % 6) + 1])
                {
                    throw new InvalidDataException($"Unexpected {species} leaf fan at {i}.");
                }
            }
            for (int side = 1; side < 5; side++)
            {
                flat.AddRange([indices[i + 1], indices[i + 3 * side + 1], indices[i + 3 * side + 4]]);
            }
        }
        return part with { Lods = [new([.. flat], .045f)] };
    }
}
