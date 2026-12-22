using Copeland.TS.Gpu;
using Copeland.TS.Gpu.VdMir;

namespace Aurelian.Shaders.Library;

public enum ShaderFamily
{
    Ui2D,
    Effects2D,
    Effects3D,
    ComputeMath,
    Surfaces,
    Lighting,
    Shadows,
    IndirectLighting,
    Atmosphere,
    Transparency,
    PostProcessing,
    Deformation,
    Queries,
}

public enum ShaderSourceKind
{
    Graphics,
    Compute,
    Module,
}

/// <summary>Name is the stable compiler module ID. SourcePath is the repository authoring location.</summary>
public sealed record BuiltinShaderSource(string Name, ShaderFamily Family, ShaderSourceKind Kind)
{
    public string SourcePath => $"Assets/{Family}/{Name}";
}

/// <summary>Engine-owned Visual TypeScript sources. Repository folders group authoring files;
/// imports and compiled snapshots retain their existing flat module IDs and source bytes.</summary>
public static class BuiltinShaderLibrary
{
    public static IReadOnlyList<BuiltinShaderSource> Sources { get; } = Array.AsReadOnly<BuiltinShaderSource>(
    [
        new("AnalyticShape2D.v.ts", ShaderFamily.Ui2D, ShaderSourceKind.Graphics),
        new("MsdfText.v.ts", ShaderFamily.Ui2D, ShaderSourceKind.Graphics),
        new("ProfileMsdf.v.ts", ShaderFamily.Ui2D, ShaderSourceKind.Graphics),

        new("ReactiveFluid2D.v.ts", ShaderFamily.Effects2D, ShaderSourceKind.Graphics),
        new("SemanticFog.v.ts", ShaderFamily.Effects2D, ShaderSourceKind.Graphics),
        new("SoftShockwave.v.ts", ShaderFamily.Effects2D, ShaderSourceKind.Graphics),

        new("Particles3D.v.ts", ShaderFamily.Effects3D, ShaderSourceKind.Compute),
        new("ParticleBillboard3D.v.ts", ShaderFamily.Effects3D, ShaderSourceKind.Graphics),

        new("Solid3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("StaticModel3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("SurfaceSolid3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("SurfaceModel3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("InstancedModel3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("FoliageWind3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("BindlessModel3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("VisibilityRaster3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("VisibilityResolve3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("AnalyticRaster3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("HybridResolve3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("AnalyticGeometry3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("AnalyticIntersections3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("VisibilityGeometry3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("ResidentMaterial3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("ResidentGeometry3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("SurfaceMaterial3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("SurfaceDecals3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("VisibilityTypes.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("HzbTypes.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("HzbCull3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("HzbReduce3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("VisibilityCull3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("VisibilityScan3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("VisibilityScatter3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("LocalTailTemporal3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Graphics),
        new("LocalTailSpatial3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Graphics),
        new("LocalTailCompose3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Graphics),
        new("LocalEmitter3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Module),
        new("SurfaceResolve3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("OpenPbrCoat3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("OpenPbrSheen3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("OpenPbrAnisotropy3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("SurfaceLighting.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Module),
        new("SubsurfaceDiffuse3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("SubsurfaceMerge3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),

        new("Lighting3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Module),
        new("LightTiles3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Graphics),
        new("EnvironmentCompile3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Graphics),
        new("EnvironmentCoordinates3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Module),
        new("AmbientOcclusion3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Graphics),
        new("AmbientDenoise3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Graphics),

        new("Shadow3D.v.ts", ShaderFamily.Shadows, ShaderSourceKind.Graphics),
        new("InstancedShadow3D.v.ts", ShaderFamily.Shadows, ShaderSourceKind.Graphics),
        new("InstancedCutoutShadow3D.v.ts", ShaderFamily.Shadows, ShaderSourceKind.Graphics),
        new("ShadowDistanceField.v.ts", ShaderFamily.Shadows, ShaderSourceKind.Module),

        new("CompiledDiffuseLighting.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Module),
        new("DiffuseCache3D.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Graphics),
        new("DiffuseProbeConnections3D.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Graphics),
        new("DiffuseProbeLighting.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Module),
        new("DiffuseProbeQuery3D.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Graphics),
        new("DiffuseProbes3D.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Graphics),
        new("DiffuseProbeView3D.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Graphics),
        new("DiffuseRayHit.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Module),
        new("DiffuseRefitQuery3D.v.ts", ShaderFamily.IndirectLighting, ShaderSourceKind.Graphics),

        new("HeightFog.v.ts", ShaderFamily.Atmosphere, ShaderSourceKind.Module),
        new("HeightFog3D.v.ts", ShaderFamily.Atmosphere, ShaderSourceKind.Graphics),
        new("VolumeInject3D.v.ts", ShaderFamily.Atmosphere, ShaderSourceKind.Graphics),
        new("VolumeIntegrate3D.v.ts", ShaderFamily.Atmosphere, ShaderSourceKind.Graphics),
        new("VolumeLighting.v.ts", ShaderFamily.Atmosphere, ShaderSourceKind.Module),
        new("VolumeResolve3D.v.ts", ShaderFamily.Atmosphere, ShaderSourceKind.Graphics),

        new("TransparentModel3D.v.ts", ShaderFamily.Transparency, ShaderSourceKind.Graphics),
        new("TransparencyResolve3D.v.ts", ShaderFamily.Transparency, ShaderSourceKind.Graphics),
        new("RefractiveModel3D.v.ts", ShaderFamily.Transparency, ShaderSourceKind.Graphics),
        new("RefractionResolve3D.v.ts", ShaderFamily.Transparency, ShaderSourceKind.Graphics),
        new("WaterGeometry.v.ts", ShaderFamily.Transparency, ShaderSourceKind.Module),
        new("OceanFft3D.v.ts", ShaderFamily.Transparency, ShaderSourceKind.Compute),
        new("OceanFoam3D.v.ts", ShaderFamily.Transparency, ShaderSourceKind.Compute),

        new("Bloom3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Graphics),
        new("OcularGlare3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Graphics),
        new("TemporalGeometry.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Module),
        new("TemporalPolicy.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Module),
        new("TemporalResolve3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Graphics),
        new("ToneMap3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Graphics),
        new("ToneMapColor3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Module),
        new("RodCone3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Module),
        new("EyeToneMap3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Graphics),
        new("EyeHistogram3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Compute),
        new("EyeAdapt3D.v.ts", ShaderFamily.PostProcessing, ShaderSourceKind.Compute),

        new("HumanoidSkinning.v.ts", ShaderFamily.Deformation, ShaderSourceKind.Compute),
        new("Cloth3D.v.ts", ShaderFamily.Deformation, ShaderSourceKind.Compute),
        new("RayQuery.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("AffineAnalyticQuery3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("SecondarySurface3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("DynamicDiffuse3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("SharpReflection3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("ScreenReflection3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("GlossyReflection3D.v.ts", ShaderFamily.Lighting, ShaderSourceKind.Module),
        new("GlossyReflectionResolve3D.v.ts", ShaderFamily.Surfaces, ShaderSourceKind.Graphics),
        new("RestirSpatial3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("LocalLightProposal3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("SampledLocalLights3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("LocalLightSamplingMath3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("LightReservoir3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("LocalShadows3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("AffineRayQuery3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("ReferenceIntegrator3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("EnvironmentSampling3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("ReferenceEnvironment3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Module),
        new("ReferenceFurnace3D.v.ts", ShaderFamily.Queries, ShaderSourceKind.Compute),
        new("KernelMath.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("NeuralTextureMaterial.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("TextureBcnSample.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("TextureNeuralSample.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("TextureNeuralWeightFormat.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("TextureNeuralWeightE4M3.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("QuantizedLinear.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("QuantizedGemv.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("QuantizedGemv4.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("QuantizedQ4GateUp.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("QuantizedQ4Tiled.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("MergeProjectionPartials.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("GemvLanes32.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("GemvLanes16.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("GemvLanes8.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("AttentionStripe32.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("AttentionStripe16.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("PackQ4WeightsHalf.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("PackedQ4Address.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("Q4Rows1.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("Q4Rows8HalfScale.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("QuantizedQ6K.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("QuantizedQ6KWord.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("Q6Rows1.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("Q6Rows8.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("ArgMax.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("BFloat16Lookup.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("FusedGroupedAttention.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("AttentionSplitDecode.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("MergeAttentionPartials.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("DecoderNormalize.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("DecoderNormalizeBounded.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("DecoderNormalize1536.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("NormalizeSingleProjection.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("NormalizeSplitProjection.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("DecoderRope.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("NormalizeRotateCacheKey.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("NormalizeRopeKey.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("NormalizeRopeQuery.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("DecoderScale.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("DecoderPointwiseFp32.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("GroupedAttention.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("CrossAttentionScores.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("CrossAttentionValues.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("DecodeQkv.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("PrefillDown.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("DenseGemv.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("BFloat16.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("AttentionLayout.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("CausalAttentionLayout.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("AttentionOperand.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("PackedAttentionOperand.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("Float16.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("VolumeMap.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("CoordinateRope.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("SparseColumns.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("SparseChannelToSpatial.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("TensorMap.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("GatherPackedHalf.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("HeadNormalize.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("Sgemm.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("ResidentSgemm.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("BiasSilu.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("StreamingLinear.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("WideCooperativeAttention64.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("CooperativeAttention64.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("CooperativeProjection.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("CooperativeSgemm.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("PackMatrixHalf.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("LinearEpilogue.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("RowReduction.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("KeyTile32.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("KeyTile64.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("NormWidth384.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("NormWidth768.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Module),
        new("LayerNorm768.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("FusedAttention64.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("Normalization.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("ProjectionEpilogue.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("Activation.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("Rope.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("FftBitReverse.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("FftButterfly.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("Im2Col.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
        new("AttentionMask.v.ts", ShaderFamily.ComputeMath, ShaderSourceKind.Compute),
    ]);

    private static readonly IReadOnlyDictionary<string, BuiltinShaderSource> ByName =
        Sources.ToDictionary(source => source.Name, StringComparer.Ordinal);

    public static BuiltinShaderSource Get(string name)
    {
        if (!ByName.TryGetValue(name, out var source))
        {
            throw new FileNotFoundException($"AUR-SHADER-LIBRARY-001: Unknown built-in shader module '{name}'.", name);
        }
        return source;
    }

    public static string Read(string name)
    {
        Get(name);
        return TryRead(name) ?? throw new FileNotFoundException(
            $"AUR-SHADER-LIBRARY-002: Built-in shader '{name}' is missing from Aurelian.Shaders.Builtins.", name);
    }

    /// <summary>Reader for GpuSourceLoader and optional adapter composition. Unknown modules return null.</summary>
    public static string? TryRead(string modulePath)
    {
        if (!ByName.ContainsKey(modulePath))
        {
            return null;
        }
        using Stream? stream = typeof(BuiltinShaderLibrary).Assembly.GetManifestResourceStream(
            "Aurelian.Shaders.Sources." + modulePath);
        if (stream is null)
        {
            throw new FileNotFoundException($"AUR-SHADER-LIBRARY-002: Embedded shader '{modulePath}' is unavailable.", modulePath);
        }
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static IReadOnlyList<GpuSourceFile> LoadSources(string name)
    {
        Get(name);
        return GpuSourceLoader.Load(name, TryRead);
    }

    public static void RequireKind(string name, ShaderSourceKind kind)
    {
        var source = Get(name);
        if (source.Kind != kind)
        {
            throw new ArgumentException($"AUR-SHADER-LIBRARY-003: '{name}' is {source.Kind}; requested {kind}.", nameof(name));
        }
    }
}
