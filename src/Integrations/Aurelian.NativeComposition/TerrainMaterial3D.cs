using Aurelian.Rendering.Contracts.Models;

namespace Aurelian.NativeComposition;

/// <summary>Tileable sRGB albedo, tangent-space +Y normals and linear AO/roughness/metallic.</summary>
public sealed record TerrainLayer3D(ModelTexture Color, ModelTexture Normal, ModelTexture Arm);

public static class TerrainMaterial3D
{
    /// <summary>Preserve full texture resolution and generated mip chains for both terrain layers.</summary>
    public static ModelMaterial Blend(string slot, TerrainLayer3D ground, TerrainLayer3D cover)
    {
        var a = ground.Arm;
        var b = cover.Arm;
        if (a.Width != b.Width || a.Height != b.Height || a.Width <= 0 || a.Height <= 0
            || a.Rgba.Length != checked(a.Width * a.Height * 4) || a.Rgba.Length != b.Rgba.Length)
        {
            throw new ArgumentException("The two ARM maps must have the same RGBA dimensions.");
        }
        var packed = new byte[a.Rgba.Length];
        for (int i = 0; i < packed.Length; i += 4)
        {
            packed[i] = a.Rgba[i];
            packed[i + 1] = a.Rgba[i + 1];
            packed[i + 2] = b.Rgba[i];
            packed[i + 3] = b.Rgba[i + 1];
        }
        // The shared surface layout has two sRGB channels (base, emission)
        // and three linear channels (ARM pairs, ground normal, cover normal).
        var pairs = new ModelTexture($"{slot}/ao-roughness", a.Width, a.Height, [.. packed]);
        var sampler = new ModelSampler();
        return new(slot)
        {
            TerrainBlend = true,
            Metallic = 0,
            SpecularAntiAliasing = true,
            BaseColorTexture = new(ground.Color, sampler),
            EmissiveTexture = new(cover.Color, sampler),
            MetallicRoughnessTexture = new(pairs, sampler),
            NormalTexture = new(ground.Normal, sampler),
            OcclusionTexture = new(cover.Normal, sampler),
        };
    }
}
