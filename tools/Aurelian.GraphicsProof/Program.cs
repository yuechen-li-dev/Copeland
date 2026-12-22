using System.Collections.Immutable;
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Aetheris.Humanoid;
using Aurelian.Assets.Models;
using Aurelian.Games;
using Aurelian.GameHost.Silk;
using Aurelian.Graphics.Plants;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Graphics.Vulkan.Resources.Textures;
using Aurelian.Humanoid;
using Aurelian.NativeComposition;
using Aurelian.Rendering.Contracts.Models;
using Aurelian.Runtime;
using Aurelian.World.Scenes;
using Silk.NET.Maths;
using Silk.NET.Input;
using Silk.NET.Windowing;

if (args.Contains("--forest", StringComparer.Ordinal))
{
    MountainPassDemo.Run(Path.GetFullPath(Option("--assets") ?? "artifacts/local/forest/assets"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/forest/captures"), args,
        Option("--terrain") ?? "tools/aurelian-forest/clearing.json",
        Option("--road") ?? (args.Contains("--stage") ? "tools/aurelian-forest/stage.json" : "tools/aurelian-forest/road.json"),
        args.Contains("--mixed") ? Option("--surfaces") ?? "tools/aurelian-forest/mixed.json" : null);
    return;
}

if (Option("--forest-pack") is { } sourceDirectory)
{
    ForestTexturePack.Pack(sourceDirectory);
    return;
}

if (args.Contains("--bistro", StringComparer.Ordinal))
{
    BistroDemo.Run(Path.GetFullPath(Option("--assets") ?? "artifacts/local/bistro/assets/assets.toml"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/bistro/captures"),
        args.Contains("--play", StringComparer.Ordinal), args.Contains("--bistro-raster", StringComparer.Ordinal),
        args.Contains("--bistro-scaled", StringComparer.Ordinal));
    return;
}

if (args.Contains("--music-layers", StringComparer.Ordinal))
{
    MusicLayersProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/music-layers"));
    return;
}

if (args.Contains("--viewmodel", StringComparer.Ordinal))
{
    ViewmodelDepthProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/viewmodel-depth"));
    return;
}

if (args.Contains("--rendering-composition", StringComparer.Ordinal))
{
    RenderingR3Proof.RunComposition(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-composition"));
    return;
}

if (args.Contains("--rendering-r7-glare", StringComparer.Ordinal))
{
    RenderingR3Proof.RunOcularGlare(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r7-glare"));
    return;
}

if (args.Contains("--rendering-r7-eye", StringComparer.Ordinal))
{
    RenderingR3Proof.RunEyeExposure(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r7-eye"));
    return;
}

if (args.Contains("--rendering-r7-low-light", StringComparer.Ordinal))
{
    RenderingR3Proof.RunLowLightVision(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r7-low-light"));
    return;
}

if (args.Contains("--rendering-r8-coat", StringComparer.Ordinal))
{
    RenderingClearcoatProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r8-coat"));
    return;
}

if (args.Contains("--rendering-r8-sheen", StringComparer.Ordinal))
{
    RenderingClearcoatProof.RunSheen(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r8-sheen"));
    return;
}

if (args.Contains("--rendering-r8-anisotropy", StringComparer.Ordinal))
{
    RenderingClearcoatProof.RunAnisotropy(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r8-anisotropy"));
    return;
}

if (args.Contains("--rendering-r8-decals", StringComparer.Ordinal))
{
    RenderingR3Proof.RunDecals(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r8-decals"));
    return;
}

if (args.Contains("--rendering-neural-textures", StringComparer.Ordinal))
{
    RenderingNeuralTextureProof.Run(
        Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r8-neural-textures/qualified"),
        Path.GetFullPath(Option("--codec-fixtures") ?? "artifacts/local/rendering-r8-neural-textures/fitted"),
        Option("--codec-material"));
    return;
}

if (args.Contains("--rendering-r6", StringComparer.Ordinal))
{
    RenderingR3Proof.RunResolutionScaling(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r6"));
    return;
}

if (args.Contains("--rendering-r6-dynamic", StringComparer.Ordinal))
{
    RenderingR3Proof.RunDynamicResolution(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r6-dynamic"));
    return;
}

if (args.Contains("--rendering-r5d", StringComparer.Ordinal))
{
    RenderingR3Proof.RunScreenReflections(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r5d"));
    return;
}

if (args.Contains("--rendering-r5c", StringComparer.Ordinal))
{
    RenderingR3Proof.RunProbeReflections(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r5c"));
    return;
}

if (args.Contains("--rendering-r5b", StringComparer.Ordinal))
{
    RenderingR3Proof.RunGlossyReflections(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r5b"));
    return;
}

if (args.Contains("--rendering-r5a", StringComparer.Ordinal))
{
    RenderingR3Proof.RunSharpReflections(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r5a"));
    return;
}

if (args.Contains("--rendering-beacon", StringComparer.Ordinal))
{
    RenderingR3Proof.RunBeaconGi(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-beacon"));
    return;
}

if (args.Contains("--rendering-regional", StringComparer.Ordinal))
{
    RenderingR3Proof.RunRegional(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-regional"));
    return;
}

if (args.Contains("--rendering-sky", StringComparer.Ordinal))
{
    RenderingR3Proof.RunSky(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-sky"));
    return;
}
if (args.Contains("--rendering-secondary", StringComparer.Ordinal))
{
    RenderingR3Proof.RunSecondary(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-secondary"));
    return;
}
if (args.Contains("--rendering-gi", StringComparer.Ordinal))
{
    RenderingR3Proof.RunGi(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-gi"));
    return;
}
if (args.Contains("--rendering-area", StringComparer.Ordinal))
{
    RenderingR3Proof.RunArea(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-area"));
    return;
}
if (args.Contains("--rendering-light-denoising", StringComparer.Ordinal))
{
    RenderingR3Proof.RunLightDenoising(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-light-denoising"));
    return;
}
if (args.Contains("--rendering-raster-motion", StringComparer.Ordinal))
{
    RenderingR3Proof.RunRasterMotion(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-raster-motion"));
    return;
}
if (args.Contains("--rendering-tlas", StringComparer.Ordinal))
{
    RenderingR3Proof.RunTlas(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-tlas"));
    return;
}
if (args.Contains("--rendering-restir-history", StringComparer.Ordinal))
{
    RenderingR3Proof.RunReservoirStorage(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-restir-history"));
    return;
}

if (args.Contains("--rendering-restir", StringComparer.Ordinal))
{
    RenderingR3Proof.RunRestir(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-restir"));
    return;
}
if (args.Contains("--rendering-light-sampling", StringComparer.Ordinal))
{
    RenderingR3Proof.RunSampling(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-light-sampling"));
    return;
}
if (args.Contains("--rendering-r3", StringComparer.Ordinal))
{
    RenderingR3Proof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r3"));
    return;
}

string defaultOutput = "artifacts/local/graphics-starter";
if (args.Contains("--rendering-reference-lighting", StringComparer.Ordinal))
{
    RenderingReferenceLightingProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-reference-lighting"),
        Path.GetFullPath(Option("--reference-lighting") ?? "artifacts/local/beacon-compiled-lighting"));
    return;
}
if (args.Contains("--rendering-affine", StringComparer.Ordinal))
{
    RenderingHybridProof.RunAffineQueries(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-affine"));
    return;
}
if (args.Contains("--rendering-reference", StringComparer.Ordinal))
{
    RenderingReferenceProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-reference"),
        Path.GetFullPath(Option("--reference-lighting") ?? "artifacts/local/beacon-compiled-lighting"));
    return;
}

if (args.Contains("--rendering-hybrid", StringComparer.Ordinal))
{
    RenderingHybridProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-hybrid"));
    return;
}

if (args.Contains("--rendering-policy", StringComparer.Ordinal))
{
    RenderingPolicyProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-policy"));
    return;
}

if (args.Contains("--rendering-lod", StringComparer.Ordinal))
{
    RenderingLodProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-lod"));
    return;
}

if (args.Contains("--rendering-hzb", StringComparer.Ordinal))
{
    RenderingHzbProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-hzb"));
    return;
}

if (args.Contains("--rendering-visibility", StringComparer.Ordinal))
{
    RenderingVisibilityProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-visibility"));
    return;
}

if (args.Contains("--rendering-bindless", StringComparer.Ordinal))
{
    RenderingBindlessProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-bindless"));
    return;
}
if (args.Contains("--rendering-r2", StringComparer.Ordinal))
{
    RenderingR2Proof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r2"));
    return;
}
if (args.Contains("--rendering-r1", StringComparer.Ordinal))
{
    RenderingR1Proof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r1"));
    return;
}
if (args.Contains("--rendering-r0", StringComparer.Ordinal))
{
    RenderingR0Proof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rendering-r0"));
    return;
}
if (args.Contains("--look-calibration", StringComparer.Ordinal))
{
    SemanticLookCalibration.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/look-calibration"),
        args.Contains("--fit", StringComparer.Ordinal), args.Contains("--admit", StringComparer.Ordinal),
        args.Contains("--verify-occlusion", StringComparer.Ordinal));
    return;
}
if (args.Contains("--look-refinement", StringComparer.Ordinal))
{
    ImageGuidedLookRefinement.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/look-refinement"),
        args.Contains("--fit", StringComparer.Ordinal));
    return;
}
if (args.Contains("--look-research", StringComparer.Ordinal))
{
    ImageGuidedLookResearch.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/image-guided-look"),
        args.Contains("--fit", StringComparer.Ordinal));
    return;
}
if (args.Contains("--diffuse-lab", StringComparer.Ordinal))
{
    GameApp.Run(new DiffuseLabGame(), args);
    return;
}
if (args.Contains("--diffuse-proof", StringComparer.Ordinal))
{
    DiffuseGraphicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/diffuse-comparison"));
    return;
}
if (args.Contains("--surface-maps", StringComparer.Ordinal))
{
    RainNightDemo.BakeMaps(Path.GetFullPath(Option("--output") ?? "artifacts/local/surface-maps"));
    return;
}
if (args.Contains("--rain-night", StringComparer.Ordinal))
{
    RainNightDemo.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/rain-night"),
        args.Contains("--view", StringComparer.Ordinal), args.Contains("--launch-smoke", StringComparer.Ordinal));
    return;
}
if (args.Contains("--ocean-graphics", StringComparer.Ordinal))
{
    OceanGraphicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/ocean-graphics"));
    return;
}

if (args.Contains("--water-graphics", StringComparer.Ordinal))
{
    WaterGraphicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/water-graphics"));
    return;
}
if (args.Contains("--trellis2-finalize", StringComparer.Ordinal))
{
    string weightsDirectory = Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/shape/weights");
    string shapeDirectory = Path.GetFullPath(Option("--sample-dir") ?? "artifacts/local/trellis2/shape/sampled");
    string featuresDirectory = Path.GetFullPath(Option("--features-dir") ?? "artifacts/local/trellis2/occupancy/dinov3");
    string outputDirectory = Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/completed");
    await Trellis2MaterialWeights.Fetch(weightsDirectory);
    string meshDirectory = Path.Combine(outputDirectory, "mesh");
    string materialSampleDirectory = Path.Combine(outputDirectory, "material-sampled");
    Trellis2MeshDecoderProof.Run(weightsDirectory, shapeDirectory, meshDirectory);
    Trellis2MaterialSamplingProof.Run(weightsDirectory, featuresDirectory, shapeDirectory, materialSampleDirectory);
    Trellis2MaterialDecoderProof.Run(weightsDirectory, materialSampleDirectory, meshDirectory, Path.Combine(outputDirectory, "asset"));
    return;
}
if (args.Contains("--trellis2-decode-material", StringComparer.Ordinal))
{
    Trellis2MaterialDecoderProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/shape/weights"),
        Path.GetFullPath(Option("--sample-dir") ?? "artifacts/local/trellis2/material/sampled"),
        Path.GetFullPath(Option("--mesh-dir") ?? "artifacts/local/trellis2/shape/decoded-mesh"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/material/decoded"));
    return;
}
if (args.Contains("--trellis2-sample-material", StringComparer.Ordinal))
{
    Trellis2MaterialSamplingProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/shape/weights"),
        Path.GetFullPath(Option("--features-dir") ?? "artifacts/local/trellis2/occupancy/dinov3"),
        Path.GetFullPath(Option("--sample-dir") ?? "artifacts/local/trellis2/shape/sampled"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/material/sampled"));
    return;
}
if (args.Contains("--trellis2-fetch-material", StringComparer.Ordinal))
{
    await Trellis2MaterialWeights.Fetch(Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/weights"));
    return;
}
if (args.Contains("--trellis2-decode-mesh", StringComparer.Ordinal))
{
    Trellis2MeshDecoderProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/shape/weights"),
        Path.GetFullPath(Option("--sample-dir") ?? "artifacts/local/trellis2/shape/sampled"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/decoded-mesh"));
    return;
}
if (args.Contains("--trellis2-stream-kernels", StringComparer.Ordinal))
{
    Trellis2StreamProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/stream-kernels"));
    return;
}
if (args.Contains("--trellis2-throughput", StringComparer.Ordinal))
{
    Trellis2ThroughputProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/shape/weights"),
        Path.GetFullPath(Option("--features-dir") ?? "artifacts/local/trellis2/occupancy/dinov3"),
        Path.GetFullPath(Option("--sample-dir") ?? "artifacts/local/trellis2/shape/sampled"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/throughput"),
        args.Contains("--cooperative", StringComparer.Ordinal),
        args.Contains("--compare-attention-tiles", StringComparer.Ordinal));
    return;
}
if (args.Contains("--trellis2-shape-flow-probe", StringComparer.Ordinal))
{
    Trellis2ShapeFlowProbe.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/shape/weights"),
        Path.GetFullPath(Option("--features-dir") ?? "artifacts/local/trellis2/occupancy/dinov3"),
        Path.GetFullPath(Option("--sample-dir") ?? "artifacts/local/trellis2/shape/sampled"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/flow-diagnostic"),
        args.Contains("--negative", StringComparer.Ordinal),
        args.Contains("--staged", StringComparer.Ordinal),
        args.Contains("--cooperative", StringComparer.Ordinal));
    return;
}
if (args.Contains("--trellis2-shape-decoder-stage", StringComparer.Ordinal))
{
    Trellis2ShapeDecoderProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/shape/weights"),
        Path.GetFullPath(Option("--sample-dir") ?? "artifacts/local/trellis2/shape/sampled"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/decoded-stage"),
        Option("--probe-latent"));
    return;
}
if (args.Contains("--trellis2-sparse-kernels", StringComparer.Ordinal))
{
    Trellis2SparseProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/kernels"),
        args.Contains("--staged", StringComparer.Ordinal));
    return;
}
if (args.Contains("--trellis2-sample-shape", StringComparer.Ordinal))
{
    Trellis2ShapeSamplingProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/shape/weights"),
        Path.GetFullPath(Option("--features-dir") ?? "artifacts/local/trellis2/occupancy/dinov3"),
        Path.GetFullPath(Option("--occupancy-dir") ?? "artifacts/local/trellis2/occupancy/decoded"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/sampled"),
        args.Contains("--cooperative", StringComparer.Ordinal));
    return;
}
if (args.Contains("--trellis2-fetch-shape", StringComparer.Ordinal))
{
    await Trellis2ShapeWeights.Fetch(Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/shape/weights"));
    return;
}
if (args.Contains("--trellis2-occupancy", StringComparer.Ordinal))
{
    string occupancyOutput = Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/occupancy/end-to-end");
    string occupancyWeights = Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/occupancy/weights");
    string encoderWeights = Path.GetFullPath(Option("--encoder-weights-dir")
        ?? throw new ArgumentException("--trellis2-occupancy requires --encoder-weights-dir containing DINOv3's three files."));
    string image = Path.GetFullPath(Option("--image")
        ?? throw new ArgumentException("--trellis2-occupancy requires a transparent --image."));
    string featuresOutput = Path.Combine(occupancyOutput, "dinov3");
    string sampleOutput = Path.Combine(occupancyOutput, "sampled");
    Trellis2SamplerProof.Run(Path.Combine(occupancyOutput, "sampler-math"));
    DinoV3EncoderProof.Run(encoderWeights, image, featuresOutput);
    Trellis2SamplingProof.Run(occupancyWeights, featuresOutput, sampleOutput);
    Trellis2DecoderProof.Run(occupancyWeights, sampleOutput, Path.Combine(occupancyOutput, "decoded"));
    return;
}
if (args.Contains("--trellis2-sampler-math", StringComparer.Ordinal))
{
    Trellis2SamplerProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/occupancy/sampler-math"));
    return;
}
if (args.Contains("--trellis2-decode-structure", StringComparer.Ordinal))
{
    Trellis2DecoderProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/occupancy/weights"),
        Path.GetFullPath(Option("--sample-dir") ?? "artifacts/local/trellis2/occupancy/sampled"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/occupancy/decoded"),
        Option("--probe-latent"));
    return;
}
if (args.Contains("--trellis2-volume-kernels", StringComparer.Ordinal))
{
    Trellis2VolumeProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/occupancy/volume-kernels"));
    return;
}
if (args.Contains("--trellis2-sample-structure", StringComparer.Ordinal))
{
    Trellis2SamplingProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/occupancy/weights"),
        Path.GetFullPath(Option("--features-dir") ?? "artifacts/local/trellis2/occupancy/dinov3"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/occupancy/sampled"),
        args.Contains("--cooperative", StringComparer.Ordinal));
    return;
}
if (args.Contains("--trellis2-fetch-occupancy", StringComparer.Ordinal))
{
    await Trellis2OccupancyWeights.Fetch(Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/occupancy/weights"));
    return;
}
if (args.Contains("--trellis2-block-scale", StringComparer.Ordinal))
{
    Trellis2BlockScaleProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/block/input"),
        Path.GetFullPath(Option("--features-dir") ?? throw new ArgumentException("--trellis2-block-scale requires --features-dir.")),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/occupancy/block-scale"));
    return;
}
if (args.Contains("--dinov3-encode", StringComparer.Ordinal))
{
    DinoV3EncoderProof.Run(Path.GetFullPath(Option("--weights-dir")
        ?? throw new ArgumentException("--dinov3-encode requires --weights-dir containing the three DINOv3 files.")),
        Path.GetFullPath(Option("--image") ?? throw new ArgumentException("--dinov3-encode requires a transparent --image.")),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/dinov3/encoder"));
    return;
}
if (args.Contains("--dinov3-patch", StringComparer.Ordinal))
{
    DinoV3PatchProof.Run(Path.GetFullPath(Option("--weights-dir")
        ?? throw new ArgumentException("--dinov3-patch requires --weights-dir containing all three DINOv3 files.")),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/dinov3/qualification"));
    return;
}
if (args.Contains("--trellis2-block", StringComparer.Ordinal))
{
    Trellis2BlockProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/block/input"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/block/qualification"),
        int.Parse(Option("--tokens") ?? "16", System.Globalization.CultureInfo.InvariantCulture),
        float.Parse(Option("--timestep") ?? "500", System.Globalization.CultureInfo.InvariantCulture));
    return;
}
if (args.Contains("--trellis2-fetch-block", StringComparer.Ordinal))
{
    await Trellis2BlockWeights.Fetch(Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/block/input"));
    return;
}
if (args.Contains("--trellis2-timestep", StringComparer.Ordinal))
{
    Trellis2TimestepProof.Run(Path.GetFullPath(Option("--weights-dir") ?? "artifacts/local/trellis2/input"),
        Path.GetFullPath(Option("--output") ?? "artifacts/local/trellis2/qualification"));
    return;
}
if (args.Contains("--compute-math", StringComparer.Ordinal))
{
    ComputeMathProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/compute-math"),
        cooperative: !args.Contains("--disable-cooperative", StringComparer.Ordinal));
    return;
}
if (args.Contains("--particles-graphics", StringComparer.Ordinal))
{
    ParticlesGraphicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/gpu-vfx"));
    return;
}
if (args.Contains("--compute-refactor", StringComparer.Ordinal))
{
    ComputeRefactorProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/vts-compute-values/qualification"),
        Path.GetFullPath(Option("--baseline-dir") ?? "artifacts/local/vts-compute-values"));
    return;
}
if (args.Contains("--cloth-systems", StringComparer.Ordinal))
{
    ClothSystemsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/cloth-systems"),
        Option("--garment"));
    return;
}
if (args.Contains("--cloth-research", StringComparer.Ordinal))
{
    ClothResearchProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/cloth-research-probes"));
    return;
}
if (args.Contains("--flow-proof", StringComparer.Ordinal))
{
    FlowExecutionProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/vts-flow"),
        args.Contains("--flow-nested-experiment", StringComparer.Ordinal));
    return;
}
if (args.Contains("--cloth-foundation", StringComparer.Ordinal))
{
    ClothFoundationProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/cloth-foundation"));
    return;
}
if (args.Contains("--physics-composition", StringComparer.Ordinal))
{
    PhysicsCompositionProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/physics-composition"));
    return;
}
if (args.Contains("--physics-lab", StringComparer.Ordinal))
{
    PhysicsQualificationLab.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/physics-lab"),
        Option("--case"), args.Contains("--headless", StringComparer.Ordinal));
    return;
}
if (args.Contains("--physics", StringComparer.Ordinal))
{
    PhysicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/physics"));
    return;
}
if (args.Contains("--transmission-graphics", StringComparer.Ordinal))
{
    TransmissionGraphicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/transmission-graphics"));
    return;
}
if (args.Contains("--live-diffuse", StringComparer.Ordinal))
{
    LiveDiffuseExperiment.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/live-diffuse"));
    return;
}
if (args.Contains("--presentation-graphics", StringComparer.Ordinal))
{
    PresentationGraphicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/presentation-graphics"));
    return;
}
if (args.Contains("--compile-environment", StringComparer.Ordinal))
{
    string hdr = Option("--hdr") ?? throw new ArgumentException("--compile-environment requires --hdr <source.hdr>.");
    string artifact = Path.GetFullPath(Option("--output") ?? "artifacts/local/environment.aenv");
    Directory.CreateDirectory(Path.GetDirectoryName(artifact)!);
    var initialization = VulkanPlantInitializer.CreatePlant(PlantId.Zero,
        new VulkanPlantOptions(EnableValidation: true, ApplicationName: "Aurelian environment authoring"));
    Require(initialization.Success, string.Join("; ", initialization.Diagnostics.Select(item => item.Message)));
    using var authoringPlant = initialization.Plant!;
    var environment = new GameAssets().CompileEnvironment(authoringPlant, hdr, artifact);
    Console.WriteLine($"AURELIAN_ENVIRONMENT_COMPILED {environment.ContentKey} {artifact}");
    return;
}
if (args.Contains("--surface-graphics", StringComparer.Ordinal))
{
    SurfaceGraphicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/surface-graphics"), Option("--hdr"));
    return;
}
if (args.Contains("--shadow-experiment", StringComparer.Ordinal))
{
    defaultOutput = "artifacts/aurelian-shadow-distance";
}
if (args.Contains("--field-lighting", StringComparer.Ordinal))
{
    defaultOutput = "artifacts/local/aetheris-field-lighting";
}
string output = Path.GetFullPath(Option("--output") ?? defaultOutput);
if (args.Contains("--lighting-experts", StringComparer.Ordinal) || args.Contains("--local-lighting-experts", StringComparer.Ordinal)
    || args.Contains("--constrained-lighting-experts", StringComparer.Ordinal)
    || args.Contains("--continuous-lighting-experts", StringComparer.Ordinal)
    || args.Contains("--adaptive-lighting-experts", StringComparer.Ordinal))
{
    bool adaptiveExperts = args.Contains("--adaptive-lighting-experts", StringComparer.Ordinal);
    bool continuousExperts = adaptiveExperts || args.Contains("--continuous-lighting-experts", StringComparer.Ordinal);
    bool constrainedExperts = continuousExperts || args.Contains("--constrained-lighting-experts", StringComparer.Ordinal);
    bool localExperts = constrainedExperts || args.Contains("--local-lighting-experts", StringComparer.Ordinal);
    string expertOutput = localExperts ? "artifacts/local/local-lighting-experts" : "artifacts/local/lighting-experts";
    output = Path.GetFullPath(Option("--output") ?? expertOutput);
    LightingExpertExperiment.Run(output, Option("--blender"), args.Contains("--reuse-reference", StringComparer.Ordinal),
        localExperts, constrainedExperts, continuousExperts, adaptiveExperts);
    return;
}
if (args.Contains("--lighting-compilation", StringComparer.Ordinal))
{
    output = Path.GetFullPath(Option("--output") ?? "artifacts/local/lighting-compilation");
    LightingCompilationExperiment.Run(output);
    return;
}
if (args.Contains("--field-lighting", StringComparer.Ordinal))
{
    FieldLightingExperiment.Run(output);
    return;
}
if (args.Contains("--shadow-experiment", StringComparer.Ordinal))
{
    ShadowDistanceExperiment.Run(output);
    return;
}
if (args.Contains("--language-proof", StringComparer.Ordinal) || args.Contains("--shape-proof", StringComparer.Ordinal)
    || args.Contains("--generic-proof", StringComparer.Ordinal))
{
    LanguagePortProof.Run(output, args.Contains("--shape-proof", StringComparer.Ordinal), args.Contains("--generic-proof", StringComparer.Ordinal));
    return;
}
if (args.Contains("--temporal-graphics", StringComparer.Ordinal))
{
    TemporalGraphicsProof.Run(Path.GetFullPath(Option("--output") ?? "artifacts/local/temporal-graphics"));
    return;
}
string assetDirectory = Path.GetFullPath(Option("--assets") ?? "Games/Starter/Aurelian.Starter/Assets");
Directory.CreateDirectory(output);
var assets = new GameAssets();
var catalog = ModelAssetCatalog.Load(Path.Combine(assetDirectory, "assets.toml"));
var crate = catalog.Model("starter.crate");
SceneGroup gallery = Scene.World("graphics-gallery",
[
    Scene.Box("floor", new(16, .2f, 16), new(.38f, .42f, .46f, 1), at: new(0, -.1f, 0)),
    Scene.Box("back-wall", new(16, 4, .36f), new(.6f, .55f, .47f, 1), at: new(0, 2, -5)),
    Scene.Box("left-wall", new(.36f, 4, 10), new(.3f, .38f, .44f, 1), at: new(-6, 2, 0)),
    Scene.Box("pillar-left", new(.44f, 3.8f, .44f), new(.66f, .62f, .54f, 1), at: new(-2.6f, 1.9f, -1.8f)),
    Scene.Box("pillar-right", new(.44f, 3.8f, .44f), new(.66f, .62f, .54f, 1), at: new(2.6f, 1.9f, -1.8f)),
    Scene.Box("beam", new(5.64f, .4f, .64f), new(.66f, .62f, .54f, 1), at: new(0, 3.6f, -1.8f)),
    Scene.Box("red-block", new(1.3f, 1.3f, 1.3f), new(.64f, .10f, .065f, 1), at: new(2.7f, .65f, 1.7f)),
    Scene.Model("textured-crate", crate, new(-2.4f, 0, 1.6f)),
    Scene.Box("warm-strip", new(.055f, 2.5f, .055f), Vector4.One, at: new(-2.32f, 1.9f, -1.42f)) with
    {
        Material = new("warm-strip") { BaseColor = new(.01f, .01f, .01f, 1), Metallic = 0, Emissive = new(9, 3.5f, .7f) },
    },
    Scene.Box("cool-strip", new(.055f, 2.5f, .055f), Vector4.One, at: new(2.32f, 1.9f, -1.42f)) with
    {
        Material = new("cool-strip") { BaseColor = new(.01f, .01f, .01f, 1), Metallic = 0, Emissive = new(.4f, 5, 10) },
    },
]);
using var mounted = SceneCompiler.Compile(gallery).Mount();
Native3DScene scene = SceneGeometry3D.BuildScene(mounted.Project());
// Ordinary material overrides exercise the same textured path as game assets.
ModelMaterial bronze = new("bronze") { BaseColor = new(.68f, .32f, .09f, 1), Metallic = 1, Roughness = .22f };
ModelMaterial paint = new("paint") { BaseColor = new(.045f, .25f, .44f, 1), Metallic = 0, Roughness = .3f };
ModelMaterial lamp = new("lamp") { BaseColor = new(.04f, .04f, .04f, 1), Metallic = 0, Emissive = new(10, 5, 1.2f) };
var batches = scene.Models.ToList();
batches.Add(Sphere(new(-1.35f, .8f, -2.7f), .8f, bronze));
batches.Add(Sphere(new(1.35f, .8f, -2.7f), .8f, paint));
batches.Add(Sphere(new(0, 3.2f, -2.4f), .12f, lamp));
scene = scene with { Models = batches };
Vector3 eye = new(5.2f, 3.1f, 7.5f);
Matrix4x4 camera = Camera3D.Matrix(eye, Vector3.Normalize(new Vector3(0, 1.3f, -.5f) - eye), 1.6f);
NativeFrameClearColor clear = new(.18f, .27f, .38f, 1);
HumanoidPlayerOptions? body = Option("--body") is { } bodyPath ? HumanoidPlayerOptions.Load(bodyPath) : null;
SolvedHumanoidPose? pose = null;
if (body is not null)
{
    if (Option("--locomotion") is { } bankPath)
    {
        var bank = HumanoidLocomotionBank.Load(bankPath, body.Body);
        var clip = bank.Clip(HumanoidGait.Walk);
        var sample = clip.Sample(clip.Duration * .22);
        var solved = HumanoidKinematicSolver.SolveAuthored(body.Body.Skeleton,
            new("graphics-walk", body.Body.Skeleton.SkeletonId, body.Body.Skeleton.RestPoseId, sample.Rotations, sample.OffsetMm));
        if (!solved.IsSolved)
        {
            throw new InvalidDataException("Gallery walking pose could not be solved.");
        }
        pose = solved.Pose!;
    }
    else
    {
        pose = body.Body.Solve("graphics-rest", []).Pose!;
    }
}

if (args.Contains("--view", StringComparer.Ordinal) || args.Contains("--launch-smoke", StringComparer.Ordinal))
{
    View();
    return;
}
File.WriteAllText(Path.Combine(output, "evidence.json"), "{\"accepted\":false}");
var initialized = VulkanPlantInitializer.CreatePlant(PlantId.Zero,
    new VulkanPlantOptions(EnableValidation: true, ApplicationName: "Aurelian Graphics Starter Proof"));
Require(initialized.Success, string.Join("; ", initialized.Diagnostics.Select(item => item.Message)));
using var plant = initialized.Plant!;
using var target = new VulkanNativeFrameTarget(plant, 1280, 800, VulkanTextureFormat.Rgba8Srgb);
using var renderer = new VulkanSolid3DRenderer(plant, assets.Shader("Solid3D.v.ts"), target,
    modelProgram: assets.Shader("StaticModel3D.v.ts"), shadowProgram: assets.Shader("Shadow3D.v.ts"), outputProgram: assets.Shader("ToneMap3D.v.ts"),
    temporalProgram: assets.Shader("TemporalResolve3D.v.ts"), bloomProgram: assets.Shader("Bloom3D.v.ts"));
using var gpu = CreateBody(plant);
var captures = new List<object>();
var basic = Capture("basic", Graphics3DSettings.Basic);
var modern = Capture("modern", (Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0 }));
var repeat = Capture("repeat", (Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0 }));
var noShadow = Capture("no-shadows", Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0, Shadows = false });
var exposure = Capture("low-exposure", Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0, Exposure = .35f });
var opposite = Capture("opposite-sun", Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0, SunDirection = new(-.6f, .6f, -.5f) });
Require(modern.PixelSha256 == repeat.PixelSha256, "Identical scene settings did not reproduce identical pixels.");
int shadowPixels = Changed(modern.Pixels!, noShadow.Pixels!);
int exposurePixels = Changed(modern.Pixels!, exposure.Pixels!);
Require(Changed(basic.Pixels!, modern.Pixels!) > 10_000, "Modern lighting did not materially change the scene.");
Require(shadowPixels > 1_000, "Shadow toggle did not affect enough visible pixels.");
Require(exposurePixels > 10_000, "HDR exposure did not affect the scene.");
Require(Changed(modern.Pixels!, opposite.Pixels!) > 10_000, "Scene sun direction was not configurable.");
renderer.Settings = (Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0 });
var receiverVertices = new List<Native3DVertex>();
PrimitiveGeometry3D.AddBox(receiverVertices, new(0, -.1f, 0), new(8, .1f, 8), new(.38f, .42f, .46f, 1));
var receiverOnly = new Native3DScene(receiverVertices.ToArray(), []);
var receiverShadow = renderer.Render(receiverOnly, camera, eye, clear, capture: true);
renderer.Settings = Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0, Shadows = false };
var receiverNoShadow = renderer.Render(receiverOnly, camera, eye, clear, capture: true);
int receiverAcne = Changed(receiverShadow.Pixels!, receiverNoShadow.Pixels!);
NativeGameGraphics.WritePng(Path.Combine(output, "receiver-only.png"), 1280, 800, receiverShadow.Pixels!);
Require(receiverAcne < 100, "Receiver-only floor self-shadowed " + receiverAcne + " pixels.");
captures.Add(new { Name = "receiver-only", SelfShadowPixels = receiverAcne });
renderer.Settings = (Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0 });
var withoutBody = renderer.Render(scene, camera, eye, clear, capture: true);
if (gpu is not null)
{
    Require(Changed(withoutBody.Pixels!, modern.Pixels!) > 500, "GPU-skinned body was not visible.");
    renderer.Settings = Graphics3DSettings.Default with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0, Shadows = false };
    var withoutBodyOrShadows = renderer.Render(scene, camera, eye, clear, capture: true);
    int bodyShadowPixels = ChangedOutsideBody(modern.Pixels!, noShadow.Pixels!, withoutBody.Pixels!, withoutBodyOrShadows.Pixels!);
    Require(bodyShadowPixels > 50, "GPU-skinned geometry did not cast a visible shadow outside its silhouette.");
    captures.Add(new { Name = "gpu-body-shadow", ChangedPixels = bodyShadowPixels });
}
// Both target encodings must display the same image; UNORM requires explicit shader encoding.
using (var unormTarget = new VulkanNativeFrameTarget(plant, 1280, 800))
using (var unormRenderer = new VulkanSolid3DRenderer(plant, assets.Shader("Solid3D.v.ts"), unormTarget,
    modelProgram: assets.Shader("StaticModel3D.v.ts"), shadowProgram: assets.Shader("Shadow3D.v.ts"), outputProgram: assets.Shader("ToneMap3D.v.ts")))
{
    var unorm = unormRenderer.Render(scene, camera, eye, clear, capture: true, gpuGeometry: gpu?.Geometry);
    int maximumError = modern.Pixels!.Zip(unorm.Pixels!, (a, b) => Math.Abs(a - b)).Max();
    Require(maximumError <= 2, "sRGB and UNORM outputs disagree: " + maximumError);
    captures.Add(new { Name = "output-color-space", MaximumByteError = maximumError });
}
renderer.Settings = Graphics3DSettings.Default;
for (int frame = 0; frame < 24; frame++) renderer.Render(scene, camera, eye, clear, gpuGeometry: gpu?.Geometry);
var pack = Capture("taa-bloom", Graphics3DSettings.Default);
renderer.Settings = Graphics3DSettings.Default with { BloomIntensity = 0 };
for (int frame = 0; frame < 24; frame++) renderer.Render(scene, camera, eye, clear, gpuGeometry: gpu?.Geometry);
var noBloom = Capture("taa-no-bloom", Graphics3DSettings.Default with { BloomIntensity = 0 });
int bloomPixels = Changed(pack.Pixels!, noBloom.Pixels!);
Require(bloomPixels > 100, "HDR bloom did not produce a visible halo.");
captures.Add(new { Name = "bloom", ChangedPixels = bloomPixels });
File.WriteAllText(Path.Combine(output, "evidence.json"), JsonSerializer.Serialize(new
{
    Accepted = true,
    Device = plant.Facts.PhysicalDeviceName,
    TriangleCount = modern.TriangleCount,
    ShadowPixels = shadowPixels,
    ExposurePixels = exposurePixels,
    GpuSkinnedBody = gpu is not null,
    HdrFormat = "R16G16B16A16_SFLOAT",
    ShadowFormat = "R32_SFLOAT",
    Captures = captures,
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine("AURELIAN_GRAPHICS_STARTER_PROOF_PASSED " + plant.Facts.PhysicalDeviceName);

Native3DFrameResult Capture(string name, Graphics3DSettings settings)
{
    renderer.Settings = settings;
    var watch = Stopwatch.StartNew();
    var result = renderer.Render(scene, camera, eye, clear, capture: true, gpuGeometry: gpu?.Geometry);
    watch.Stop();
    NativeGameGraphics.WritePng(Path.Combine(output, name + ".png"), 1280, 800, result.Pixels!);
    captures.Add(new { Name = name, result.PixelSha256, result.GpuPassTimes, SubmitAndReadbackMilliseconds = watch.Elapsed.TotalMilliseconds });
    return result;
}

HumanoidGpuBody? CreateBody(AurelianVulkanPlant device)
{
    if (body is null)
    {
        return null;
    }
    var result = new HumanoidGpuBody(device, assets.ComputeShader("HumanoidSkinning.v.ts"), body.Body);
    result.Present(pose!, Matrix4x4.Identity);
    return result;
}

void View()
{
    var options = WindowOptions.DefaultVulkan;
    options.Size = new Vector2D<int>(1280, 800);
    options.Title = "Aurelian Graphics Gallery — V compares basic/modern, Esc closes";
    bool smoke = args.Contains("--launch-smoke", StringComparer.Ordinal);
    options.IsVisible = !smoke;
    using var window = Window.Create(options);
    window.Initialize();
    using var input = window.CreateInput();
    using var controls = new GameControls();
    using var captured = new CapturedGameInput(window, input, controls.Adapter, manageFocus: !smoke);
    using var graphics = new NativeGameGraphics(window, options.Title, !smoke, assets);
    using var character = CreateBody(graphics.Plant);
    bool modern = true;
    ulong frame = 0;
    var hashes = new List<string>();
    while (!window.IsClosing)
    {
        window.DoEvents();
        var commands = controls.Tick(1f / 60);
        if (commands.Pause)
        {
            window.Close();
        }
        if (commands.SwitchView)
        {
            modern = !modern;
            window.Title = "Aurelian Graphics Gallery — " + (modern ? "modern" : "basic") + " — V compares, Esc closes";
        }
        graphics.Settings = modern ? Graphics3DSettings.Default : Graphics3DSettings.Basic;
        if (smoke && modern)
            graphics.Settings = graphics.Settings with { AntiAliasing = AntiAliasing3D.None, BloomIntensity = 0 };
        graphics.Clear = clear;
        var rendered = graphics.Render(scene, camera, eye, capture: smoke, gpuGeometry: character?.Geometry);
        graphics.Presenter.Present(++frame);
        if (smoke)
        {
            hashes.Add(rendered.PixelSha256!);
            if (frame == 1 || frame == 3)
            {
                controls.Adapter.RecordButton(InputMan.Core.Controls.Key(InputMan.Core.KeyboardKey.V), true);
            }
            else if (frame == 2)
            {
                controls.Adapter.RecordButton(InputMan.Core.Controls.Key(InputMan.Core.KeyboardKey.V), false);
            }
            else if (frame == 4)
            {
                Require(hashes[0] == hashes[3] && hashes[0] != hashes[1], "Native gallery did not switch and restore graphics through InputMan.");
                Console.WriteLine("AURELIAN_GRAPHICS_GALLERY_NATIVE_SMOKE_PASSED frames=4");
                window.Close();
            }
        }
    }
}

static NativeModel3DBatch Sphere(Vector3 center, float radius, ModelMaterial material)
{
    var vertices = new List<NativeModel3DVertex>();
    const int rows = 24;
    const int columns = 48;
    NativeModel3DVertex Vertex(int row, int column)
    {
        float latitude = MathF.PI * row / rows;
        float longitude = MathF.Tau * column / columns;
        Vector3 normal = new(MathF.Sin(latitude) * MathF.Cos(longitude), MathF.Cos(latitude), MathF.Sin(latitude) * MathF.Sin(longitude));
        Vector3 tangent = new(-MathF.Sin(longitude), 0, MathF.Cos(longitude));
        return new(center + normal * radius, normal, Vector4.One, new((float)column / columns, (float)row / rows), new(tangent, 1));
    }
    for (int row = 0; row < rows; row++)
    {
        for (int column = 0; column < columns; column++)
        {
            var a = Vertex(row, column);
            var b = Vertex(row + 1, column);
            var c = Vertex(row + 1, column + 1);
            var d = Vertex(row, column + 1);
            vertices.AddRange([a, d, c, a, c, b]);
        }
    }
    return new(vertices.ToArray(), material with { DoubleSided = true });
}

static int Changed(byte[] left, byte[] right)
{
    int count = 0;
    for (int index = 0; index < left.Length; index += 4)
    {
        if (Math.Abs(left[index] - right[index]) + Math.Abs(left[index + 1] - right[index + 1])
            + Math.Abs(left[index + 2] - right[index + 2]) > 8)
        {
            count++;
        }
    }
    return count;
}

static int ChangedOutsideBody(byte[] bodyShadow, byte[] bodyNoShadow, byte[] noBodyShadow, byte[] noBodyNoShadow)
{
    int count = 0;
    for (int index = 0; index < bodyShadow.Length; index += 4)
    {
        // Visible body pixels change without shadows too. Exclude those to isolate its cast shadow on the scene.
        int silhouette = 0;
        int shadow = 0;
        for (int channel = 0; channel < 3; channel++)
        {
            silhouette += Math.Abs(bodyNoShadow[index + channel] - noBodyNoShadow[index + channel]);
            shadow += Math.Abs(bodyShadow[index + channel] - noBodyShadow[index + channel]);
        }
        if (silhouette <= 2 && shadow > 8)
        {
            count++;
        }
    }
    return count;
}

string? Option(string name)
{
    int index = Array.IndexOf(args, name);
    if (index < 0)
    {
        return null;
    }
    if (index + 1 >= args.Length)
    {
        throw new ArgumentException("Missing value for " + name);
    }
    return args[index + 1];
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
