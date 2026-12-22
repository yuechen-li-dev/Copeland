using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Rendering.Contracts.Models;

namespace Aurelian.NativeComposition;

/// <summary>Static, seeded placements in metres on a Y-up height field. Geometry is shared by every placement.</summary>
public sealed class NaturePatch3D(Func<float, float, float> height)
{
    private readonly List<SceneInstance3D> instances = [];
    private readonly Dictionary<string, SceneInstance3D[]> prototypes = new(StringComparer.Ordinal);

    /// <summary>Start a fresh placement pass without reimporting immutable mesh and material prototypes.</summary>
    public NaturePatch3D Replant(Func<float, float, float> sampleHeight)
    {
        var patch = new NaturePatch3D(sampleHeight);
        foreach (var pair in prototypes)
        {
            patch.prototypes.Add(pair.Key, pair.Value);
        }
        return patch;
    }

    public void Register(string name, NativeMesh3D mesh, ModelMaterial material)
    {
        prototypes.Add(name, [new(name, mesh, material, Matrix4x4.Identity)]);
    }

    /// <summary>Preserve the whole model, or separate a scan collection into individual rooted specimens.</summary>
    public void Register(string name, StaticModel model, bool separate = false,
        Func<ModelPrimitive, ModelPrimitive>? prepare = null)
    {
        var parts = model.Occurrences.Select(occurrence =>
        {
            var primitive = prepare?.Invoke(occurrence.Primitive) ?? occurrence.Primitive;
            var mesh = NativeMesh3D.FromPrimitive(primitive with { Id = $"{name}/{primitive.Id}" });
            return new SceneInstance3D(occurrence.Id, mesh, primitive.Material, occurrence.Transform);
        }).ToArray();
        if (!separate)
        {
            prototypes.Add(name, parts);
            return;
        }

        // A single glTF node may have several material primitives. Keep them together.
        int variant = 0;
        foreach (var node in parts.GroupBy(part => part.Identity.Split('/')[0]))
        {
            prototypes.Add($"{name}.{variant++}", node.Select(part => part with
            {
                Transform = part.Transform with { Translation = Vector3.Zero },
            }).ToArray());
        }
    }

    public void Plant(string name, float x, float z, float scale = 1, float yaw = 0, float sink = 0,
        float roll = 0)
    {
        PlantAt(name, new(x, height(x, z) - sink, z), scale, yaw, roll);
    }

    public void PlantAt(string name, Vector3 position, float scale = 1, float yaw = 0, float roll = 0)
    {
        if (!(scale > 0) || !float.IsFinite(scale)) throw new ArgumentOutOfRangeException(nameof(scale));
        var transform = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationZ(roll)
            * Matrix4x4.CreateRotationY(yaw)
            * Matrix4x4.CreateTranslation(position);
        foreach (var part in prototypes[name])
        {
            instances.Add(part with
            {
                Identity = $"{name}/{instances.Count}",
                Transform = part.Transform * transform,
            });
        }
    }

    /// <summary>Fixed number of candidate sites. Density is an acceptance probability, so masks leave gaps.</summary>
    public void Scatter(IReadOnlyList<string> species, int seed, int candidates, Vector2 min, Vector2 max,
        float minScale, float maxScale, Func<float, float, float> density, float sink = 0)
    {
        if (species.Count == 0 || candidates < 0 || minScale <= 0 || maxScale < minScale
            || min.X > max.X || min.Y > max.Y)
        {
            throw new ArgumentException("Scatter requires species, ordered bounds, positive scales and a candidate count.");
        }
        var random = new Random(seed);
        for (int i = 0; i < candidates; i++)
        {
            float x = float.Lerp(min.X, max.X, random.NextSingle());
            float z = float.Lerp(min.Y, max.Y, random.NextSingle());
            string name = species[random.Next(species.Count)];
            float scale = float.Lerp(minScale, maxScale, random.NextSingle());
            float yaw = random.NextSingle() * MathF.Tau;
            if (random.NextSingle() < density(x, z))
            {
                Plant(name, x, z, scale, yaw, sink);
            }
        }
    }

    public NativeInstanceSet3D Build() => new(instances);

    public IEnumerable<SceneInstance3D> Placements(string prefix)
    {
        foreach (var instance in instances)
            yield return instance with { Identity = $"{prefix}/{instance.Identity}" };
    }

    /// <summary>Arched blades with shaded roots and sunlit tips. Use a double-sided material.</summary>
    public static NativeMesh3D GrassClump(string name, int seed, int blades, float radius, float height,
        bool prepareLods = false)
    {
        if (blades < 1 || radius <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(blades));
        var random = new Random(seed);
        var vertices = new List<NativeModel3DVertex>();
        var indices = new List<uint>();
        var medium = new List<int>();
        var far = new List<int>();
        for (int i = 0; i < blades; i++)
        {
            float angle = random.NextSingle() * MathF.Tau;
            Vector3 radial = new(MathF.Cos(angle), 0, MathF.Sin(angle));
            var root = radial * (MathF.Sqrt(random.NextSingle()) * radius) - Vector3.UnitY * (.12f * height);
            var tangent = Vector3.Cross(Vector3.UnitY, radial);
            float length = height * (.5f + .65f * random.NextSingle());
            var bend = radial * (length * (.12f + .7f * random.NextSingle()));
            var width = tangent * (height * (.016f + .026f * random.NextSingle()));
            float straw = MathF.Pow(random.NextSingle(), 4);
            var tint = Vector3.Lerp(new(.19f, .33f, .042f), new(.6f, .44f, .13f), straw);
            var middle = root + Vector3.UnitY * (.59f * length) + bend * .23f;
            var tip = root + Vector3.UnitY * length + bend;
            uint start = (uint)vertices.Count;
            void Add(Vector3 position, float light)
            {
                var normal = Vector3.Normalize(Vector3.UnitY + radial * (.9f - light));
                vertices.Add(new(position, normal, new(tint * light, 1), Vector2.Zero, new(tangent, 1)));
            }
            Add(root - width, .09f);
            Add(root + width, .09f);
            Add(middle - width * .7f, .62f);
            Add(middle + width * .7f, .62f);
            Add(tip, 1.22f);
            indices.AddRange([start, start + 1, start + 2, start + 2, start + 1, start + 3,
                start + 2, start + 3, start + 4]);
            if (prepareLods)
            {
                // Keep the same tips and roots. Widen the straight blades to
                // compensate for losing the arched profile and then half the stems.
                void Straight(List<int> level, float widthScale)
                {
                    int edge = vertices.Count;
                    Add(root - width * widthScale, .12f);
                    Add(root + width * widthScale, .12f);
                    level.AddRange([edge, edge + 1, (int)start + 4]);
                }
                Straight(medium, 1.28f);
                if (i % 2 == 0 && blades > 1) Straight(far, 2.2f);
            }
        }
        var levels = new List<ModelLod>();
        if (medium.Count > 0) levels.Add(new([.. medium], height * .066f));
        if (far.Count > 0) levels.Add(new([.. far], height * .155f));
        return new(name, vertices, indices, levels);
    }
}
