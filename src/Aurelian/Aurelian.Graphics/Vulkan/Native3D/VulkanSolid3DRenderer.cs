using Aurelian.Graphics.FramePlans;
using System.Diagnostics;
using System.Numerics;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Aurelian.Graphics.Vulkan.Commanding;
using Aurelian.Graphics.Vulkan.Commanding.Draw;
using Aurelian.Graphics.Vulkan.Commanding.RenderPasses;
using Aurelian.Graphics.Vulkan.Commanding.Submit;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.Graphics.Vulkan.NativeForwardTextured;
using Aurelian.Graphics.Vulkan.Pipelines.Framebuffers;
using Aurelian.Graphics.Vulkan.Pipelines.Graphics;
using Aurelian.Graphics.Vulkan.Pipelines.RenderPasses;
using Aurelian.Graphics.Vulkan.Resources.Allocation;
using Aurelian.Graphics.Vulkan.Resources.Barriers;
using Aurelian.Graphics.Vulkan.Resources.Buffers;
using Aurelian.Graphics.Vulkan.Resources.Textures;
using Aurelian.Graphics.Vulkan.Sync;
using Aurelian.Rendering.Contracts.Shaders;
using Aurelian.Rendering.Contracts.Models;
using Aurelian.Rendering.Contracts.Lighting;
using Silk.NET.Vulkan;

namespace Aurelian.Graphics.Vulkan.Native3D;

/// <summary>
/// Bounded triangle renderer with opaque depth, shared surface lighting and optional presentation passes.
/// Uses the shared native color target, draw encoder, allocator, and submission path.
/// </summary>
public sealed unsafe partial class VulkanSolid3DRenderer : IDisposable
{
    private const int VertexStride = 40;
    private readonly int cameraBytes;
    private readonly bool motionOutput;
    private readonly bool surfaceOnly;
    private readonly bool preserveColor;
    private readonly VulkanSurfaceLighting3D? surfaceLighting;
    private readonly VulkanTransparency3D? transparency;
    private VulkanRefraction3D? refraction;
    private readonly Func<VulkanRefraction3D>? refractionFactory;
    private readonly Func<PlanarWaterReflection3D, VulkanPlanarWaterReflection>? waterReflectionFactory;
    private VulkanPlanarWaterReflection? waterReflection;
    private float previousWaterTime;
    private OceanSpectrum3D? previousOcean;
    private bool previousWaterReflection;
    private ImmutableArray<WaterImpulse3D> previousWaterImpulses = [];
    private ImmutableArray<SurfaceDecal3D> previousDecals = [];
    internal AurelianVulkanTexture UnfoggedReflectionOutput => surfaceLighting!.UnfoggedOutput!;
    private const int MaximumVertices = 65_536;
    private readonly AurelianVulkanPlant plant;
    private readonly VulkanNativeFrameTarget target;
    private readonly RawVulkanMemoryAllocator allocator;
    private readonly VulkanFenceBundle fences;
    private readonly VulkanCommandBufferPool commandPool;
    private readonly VulkanCommandSubmitter submitter;
    private readonly VulkanFrameInFlightSet frames;
    private readonly AurelianVulkanTexture depth;
    private readonly AurelianVulkanRenderPass renderPass;
    private readonly AurelianVulkanFramebuffer framebuffer;
    private readonly AurelianVulkanGraphicsPipeline pipeline;
    private readonly AurelianVulkanBuffer[] vertexFrames = new AurelianVulkanBuffer[VulkanFrameInFlightSet.Count];
    private readonly AurelianVulkanBuffer[] previousVertexFrames = new AurelianVulkanBuffer[VulkanFrameInFlightSet.Count];
    private AurelianVulkanBuffer vertices => vertexFrames[frames.Slot];
    private AurelianVulkanBuffer? previousVertices => previousVertexFrames[frames.Slot];
    private AurelianVulkanBuffer camera => cameraBindings.Uniform;
    private readonly Vulkan3DFrameBindings cameraBindings;
    private readonly DescriptorSetLayout setLayout;
    private DescriptorSet descriptorSet => cameraBindings.Set;
    private readonly VulkanModel3DBatches? modelRenderer;
    private readonly VulkanRetainedModels3D? retainedModels;
    private (string Identity, NativeMesh3D Mesh, ModelMaterial Material)[] previousInstances = [];
    private NativeInstanceSet3D? previousResidentSet;
    private FoliageWind3D previousWind;
    public FoliageWind3D Wind { get; set; }
    private readonly AurelianVulkanTexture? hdr;
    private readonly AurelianVulkanTexture? motion;
    private readonly VulkanTemporal3D? temporal;
    private readonly VulkanBloom3D? bloom;
    private readonly VulkanOcularGlare3D? ocularGlare;
    private AurelianVulkanTexture? lastOpticalColor;
    private AurelianVulkanTexture? lastBloomColor;
    private AurelianVulkanBuffer? previousGpu;
    private AurelianVulkanBuffer? lastGpuSource;
    private Native3DVertex[] previousGeometry = [];
    private Matrix4x4 previousClip;
    private Graphics3DSettings? previousSettings;
    private string? previousLightingRevision;
    private float previousStaticEmissionIntensity;
    private string? previousRevision;
    private bool resetHistory = true;
    private (string? Identity, int Count, ModelMaterial Material)[] previousModels = [];
    private readonly bool outputHasBloom;
    private readonly AurelianVulkanTexture shadowMap;
    private readonly Sampler shadowSampler;
    private readonly Vulkan3DPass? shadowPass;
    private readonly Vulkan3DPass? outputPass;
    private readonly Vulkan3DPass? eyeOutputPass;
    private readonly VulkanEyeExposure3D? eyeMeter;
    private readonly VulkanEyeExposureState3D? eyeState;
    private readonly AurelianVulkanBuffer? outputVertices;
    private readonly Vulkan3DGpuTimings? gpuTimings;
    private bool disposed;
    private long frameSequence;
    private readonly bool supportsDiffuseData;
    private AurelianVulkanTexture? diffuseData;
    private StaticDiffuseLighting? diffuseAsset;
    private bool diffusePublished;
    public float StaticEmissionIntensity { get; set; } = 1;
    public string? StaticDiffuseFallbackReason { get; private set; } = "NoPublishedLightingAsset";

    public EnvironmentLighting? Environment { get; set; }
    /// <summary>Immutable source radiance for visibility-aware dynamic diffuse transport.</summary>
    public EnvironmentRadiance3D? EnvironmentSource { get; set; }
    public ReflectionProbe3D? ReflectionProbe { get; set; }
    public IReadOnlyList<LocalLight3D> LocalLights { get; set; } = [];

    /// <summary>Caller-owned pool; its lifetime must enclose renderer use.</summary>
    public VulkanParticles3D? ParticleSystem { get; set; }
    public IReadOnlyList<ParticleEmitter3D> ParticleEmitters { get; set; } = [];

    public Native3DFrameMode FrameMode { get; set; } = Native3DFrameMode.Capture;
    public bool ReplayOutputCommands { get; set; }
    public bool MeasureOutputRecording { get; set; }
    /// <summary>Read per-pass timestamps from the completed frame slot without draining interactive rendering.</summary>
    public bool ProfileCompletedPasses { get; set; }
    public double OutputRecordingMilliseconds { get; private set; }
    public long ReplayedOutputDraws { get; private set; }

    public Graphics3DSettings Settings { get; set; } = Graphics3DSettings.Default;
    public float EyeExposureElapsedSeconds { get; set; } = 1f / 60;

    public uint RenderWidth { get; }
    public uint RenderHeight { get; }
    private bool ScaledOutput => RenderWidth != target.Width || RenderHeight != target.Height;

    public VulkanSolid3DRenderer(
        AurelianVulkanPlant plant,
        CompiledGraphicsProgram program,
        VulkanNativeFrameTarget target,
        bool enableDepth = true,
        CompiledGraphicsProgram? modelProgram = null,
        CompiledGraphicsProgram? shadowProgram = null,
        CompiledGraphicsProgram? outputProgram = null,
        CompiledGraphicsProgram? temporalProgram = null,
        CompiledGraphicsProgram? bloomProgram = null,
        SurfaceLightingPrograms? surfacePrograms = null, RetainedModel3DPrograms? retainedPrograms = null, FramePlanOptions? framePlans = null,
        bool preserveColor = false, RenderScale3D renderScale = RenderScale3D.Native,
        EyeExposurePrograms? eyeExposurePrograms = null, CompiledGraphicsProgram? ocularGlareProgram = null)
    {
        ArgumentNullException.ThrowIfNull(plant);
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(target);
        RenderWidth = ScaleExtent(target.Width, renderScale);
        RenderHeight = ScaleExtent(target.Height, renderScale);
        if (renderScale != RenderScale3D.Native && (temporalProgram is null || !enableDepth))
            throw new ArgumentException("Scaled rendering requires motion, depth and the HDR reconstruction pipeline.", nameof(renderScale));
        target.ValidateExternalPass(plant);
        ValidateProgram(program);
        if (preserveColor && (outputProgram is not null || surfacePrograms is not null))
        {
            throw new ArgumentException("Color-preserving foreground passes draw directly to an initialized display target, without HDR output passes.");
        }
        this.preserveColor = preserveColor;
        surfaceOnly = program.PixelTargets.Count == 7;
        if (surfaceOnly != (surfacePrograms is not null) || (surfaceOnly && (outputProgram is null || !enableDepth
            || modelProgram is not null && modelProgram.PixelTargets.Count != 7)))
        {
            throw new ArgumentException("Surface lighting requires matching seven-target geometry, depth and HDR output programs.");
        }
        supportsDiffuseData = surfaceOnly || program.Resources.Count == 5;
        motionOutput = program.VertexInputs.Count == 4;
        cameraBytes = program.Material!.Size;
        outputHasBloom = outputProgram?.Resources.Count == 5;
        if (eyeExposurePrograms is not null && !outputHasBloom)
        {
            throw new ArgumentException("Eye exposure requires the bloom-aware HDR output contract.", nameof(eyeExposurePrograms));
        }
        if (ocularGlareProgram is not null && outputProgram is null)
        {
            throw new ArgumentException("Ocular glare requires HDR world output.", nameof(ocularGlareProgram));
        }
        if (temporalProgram is not null && (!motionOutput || outputProgram is null || modelProgram?.VertexInputs.Count == 5))
            throw new ArgumentException("Temporal resolve requires HDR output and motion-capable geometry shaders.");
        Settings = Graphics3DSettings.Default with
        {
            AntiAliasing = temporalProgram is null ? AntiAliasing3D.None : AntiAliasing3D.Temporal,
            BloomIntensity = bloomProgram is null ? 0 : Graphics3DSettings.Default.BloomIntensity,
        };
        if ((shadowProgram is null) != (outputProgram is null))
        {
            throw new ArgumentException("The modern 3D path requires both shadow and output shaders.");
        }
        this.plant = plant;
        this.target = target;
        planOptions = framePlans ?? new();
        allocator = new RawVulkanMemoryAllocator(plant);
        fences = VulkanFenceBundle.Create(plant);
        commandPool = VulkanCommandBufferPool.Create(plant);
        submitter = new VulkanCommandSubmitter(plant, commandPool, fences);
        frames = new(fences.CommandListFence);
        try
        {
            if (outputProgram is not null)
            {
                ValidateModernFormats();
                gpuTimings = new(plant, ["directional-shadow", "linear-lighting", "temporal-resolve", "bloom", "tone-map-output",
                    .. surfaceOnly ? new[] { "ambient-occlusion", "local-light-culling", "surface-lighting", "local-shadows", "subsurface-diffusion", "atmosphere", "transparency", "refraction", "particles-update", "visibility-cull", "visibility-raster",
                        "hzb-seed-depth", "hzb-seed-pyramid", "hzb-final-cull", "hzb-history-pyramid", "sharp-reflections",
                        "glossy-reflection-reconstruction" } : [],
                    .. eyeExposurePrograms is null ? Array.Empty<string>() : ["eye-exposure"],
                    .. ocularGlareProgram is null ? Array.Empty<string>() : ["ocular-glare"]], frames);
                hdr = VulkanNativeForwardTexturedRenderer.CreateTexture(plant, allocator, RenderWidth, RenderHeight,
                    VulkanTextureUsage.ColorAttachment | VulkanTextureUsage.ShaderResource | VulkanTextureUsage.TransferSource,
                    VulkanMemoryUsage.GpuOnly, "solid3d.hdr", VulkanTextureFormat.Rgba16Float);
                shadowMap = VulkanNativeForwardTexturedRenderer.CreateTexture(plant, allocator, Lighting3DUniforms.ShadowSize, Lighting3DUniforms.ShadowSize,
                    VulkanTextureUsage.ColorAttachment | VulkanTextureUsage.ShaderResource | VulkanTextureUsage.TransferSource,
                    VulkanMemoryUsage.GpuOnly, "solid3d.shadow", VulkanTextureFormat.R32Float);
                shadowPass = new(plant, allocator, shadowProgram!, shadowMap, Lighting3DUniforms.ShadowSize, Lighting3DUniforms.ShadowSize, true, frames: frames);
                outputPass = new(plant, allocator, outputProgram, target.Texture, target.Width, target.Height, false, hdr, frames);
                if (eyeExposurePrograms is not null)
                {
                    eyeState = eyeExposurePrograms.State;
                    eyeMeter = new(plant, allocator, frames, eyeExposurePrograms);
                    eyeOutputPass = new(plant, allocator, eyeExposurePrograms.Output, target.Texture, target.Width, target.Height,
                        false, hdr, frames, exposure: eyeState.Buffer);
                }
                outputVertices = VulkanNativeForwardTexturedRenderer.CreateMappedBuffer(plant, allocator, 24,
                    VulkanBufferUsage.Vertex, VulkanMemoryUsage.CpuToGpu, "solid3d.output-triangle");
                float[] triangle = [-1, -1, 3, -1, -1, 3];
                Require(outputVertices.Write(MemoryMarshal.AsBytes(triangle.AsSpan())).Success, "Output triangle upload failed.");
            }
            else
            {
                Settings = Graphics3DSettings.Basic;
                shadowMap = VulkanNativeForwardTexturedRenderer.CreateTexture(plant, allocator, 1, 1,
                    VulkanTextureUsage.ShaderResource | VulkanTextureUsage.TransferDestination, VulkanMemoryUsage.GpuOnly,
                    "solid3d.no-shadow");
                using var uploader = new Aurelian.Graphics.Vulkan.Resources.Uploads.VulkanTextureUploader(plant, allocator, commandPool, fences);
                Require(uploader.Upload(new(shadowMap, new byte[] { 255, 255, 255, 255 }, "solid3d.no-shadow")).Success,
                    "Fallback shadow texture upload failed.");
            }
            if (motionOutput)
            {
                motion = VulkanNativeForwardTexturedRenderer.CreateTexture(plant, allocator, RenderWidth, RenderHeight,
                    VulkanTextureUsage.ColorAttachment | VulkanTextureUsage.ShaderResource | VulkanTextureUsage.TransferSource, VulkanMemoryUsage.GpuOnly,
                    "solid3d.motion", VulkanTextureFormat.Rgba32Float);
                for (int index = 0; index < VulkanFrameInFlightSet.Count; index++)
                {
                    previousVertexFrames[index] = VulkanNativeForwardTexturedRenderer.CreateMappedBuffer(plant, allocator,
                        MaximumVertices * VertexStride, VulkanBufferUsage.Vertex, VulkanMemoryUsage.CpuToGpu, "solid3d.previous");
                }
            }
            if (temporalProgram is not null)
                temporal = new(plant, allocator, commandPool, fences, temporalProgram, target.Width, target.Height, frames,
                    RenderWidth, RenderHeight);
            if (bloomProgram is not null)
            {
                if (!outputHasBloom || hdr is null) throw new ArgumentException("Bloom requires the HDR bloom-aware output shader.");
                bloom = new(plant, allocator, bloomProgram, target.Width, target.Height, frames);
            }
            if (ocularGlareProgram is not null)
            {
                ocularGlare = new(plant, allocator, ocularGlareProgram, target.Width, target.Height, frames);
            }
            if (surfacePrograms is not null)
            {
                surfaceLighting = new(plant, allocator, commandPool, fences, surfacePrograms, shadowProgram!, RenderWidth, RenderHeight, frames, planOptions.AliasTransientTextures);
            }
            shadowSampler = Vulkan3DPass.CreateSampler(plant, Filter.Nearest);
            depth = VulkanNativeForwardTexturedRenderer.CreateTexture(
                plant, allocator, RenderWidth, RenderHeight,
                VulkanTextureUsage.DepthAttachment, VulkanMemoryUsage.GpuOnly, "solid3d.depth", VulkanTextureFormat.D32Float);
            var passResult = VulkanRenderPassFactory.Create(plant, new VulkanRenderPassDescriptor(
                [new VulkanRenderPassAttachmentDescriptor(
                    "solid3d.color", hdr?.Format ?? target.TextureFormat,
                    preserveColor ? VulkanAttachmentLoadOp.Load : VulkanAttachmentLoadOp.Clear,
                    VulkanAttachmentStoreOp.Store, preserveColor ? VulkanResourceLayout.TransferSource : VulkanResourceLayout.Undefined,
                    hdr is null ? VulkanResourceLayout.TransferSource : VulkanResourceLayout.ShaderResourceFragment),
                    .. motion is null ? Array.Empty<VulkanRenderPassAttachmentDescriptor>() : [new VulkanRenderPassAttachmentDescriptor(
                        "solid3d.motion", motion.Format, VulkanAttachmentLoadOp.Clear, VulkanAttachmentStoreOp.Store,
                        VulkanResourceLayout.Undefined, VulkanResourceLayout.ShaderResourceFragment)],
                    .. surfaceLighting is null ? Array.Empty<VulkanRenderPassAttachmentDescriptor>() : new[] {
                        new VulkanRenderPassAttachmentDescriptor("surface.normal", surfaceLighting.Normal.Format,
                            VulkanAttachmentLoadOp.Clear, VulkanAttachmentStoreOp.Store,
                            VulkanResourceLayout.Undefined, VulkanResourceLayout.ShaderResourceFragment),
                        new VulkanRenderPassAttachmentDescriptor("surface.emission", surfaceLighting.Emission.Format,
                            VulkanAttachmentLoadOp.Clear, VulkanAttachmentStoreOp.Store,
                            VulkanResourceLayout.Undefined, VulkanResourceLayout.ShaderResourceFragment),
                        new VulkanRenderPassAttachmentDescriptor("surface.subsurface", surfaceLighting.Subsurface.Format,
                            VulkanAttachmentLoadOp.Clear, VulkanAttachmentStoreOp.Store,
                            VulkanResourceLayout.Undefined, VulkanResourceLayout.ShaderResourceFragment),
                        new VulkanRenderPassAttachmentDescriptor("surface.sheen", surfaceLighting.Sheen.Format,
                            VulkanAttachmentLoadOp.Clear, VulkanAttachmentStoreOp.Store,
                            VulkanResourceLayout.Undefined, VulkanResourceLayout.ShaderResourceFragment),
                        new VulkanRenderPassAttachmentDescriptor("surface.anisotropy", surfaceLighting.Anisotropy.Format,
                            VulkanAttachmentLoadOp.Clear, VulkanAttachmentStoreOp.Store,
                            VulkanResourceLayout.Undefined, VulkanResourceLayout.ShaderResourceFragment) }],
                new VulkanRenderPassAttachmentDescriptor(
                    "solid3d.depth", VulkanTextureFormat.D32Float, VulkanAttachmentLoadOp.Clear,
                    VulkanAttachmentStoreOp.DontCare, VulkanResourceLayout.Undefined, VulkanResourceLayout.DepthStencilAttachment)));
            Require(passResult.Success, string.Join("; ", passResult.Diagnostics.Select(item => item.Message)));
            renderPass = passResult.RenderPass!;
            var framebufferResult = VulkanFramebufferFactory.Create(plant, renderPass,
                new VulkanFramebufferDescriptor(RenderWidth, RenderHeight, [hdr ?? target.Texture, .. motion is null ? Array.Empty<AurelianVulkanTexture>() : [motion],
                    .. surfaceLighting is null ? Array.Empty<AurelianVulkanTexture>() : [surfaceLighting.Normal, surfaceLighting.Emission,
                        surfaceLighting.Subsurface, surfaceLighting.Sheen, surfaceLighting.Anisotropy]], depth));
            Require(framebufferResult.Success, string.Join("; ", framebufferResult.Diagnostics.Select(item => item.Message)));
            framebuffer = framebufferResult.Framebuffer!;
            setLayout = VulkanNativeForwardTexturedRenderer.CreateDescriptorSetLayout(plant, program);
            var descriptorResult = VulkanCompiledGraphicsPipelineDescriptorFactory.CreateDescriptor(
                program.Shaders,
                motionOutput ? [new(0, VertexStride), new(1, VertexStride)] : [new VulkanVertexBufferLayoutDescriptor(0, VertexStride)],
                [
                    new VulkanVertexAttributeDescriptor(0, 0, VulkanVertexAttributeFormat.Float3, 0),
                    new VulkanVertexAttributeDescriptor(1, 0, VulkanVertexAttributeFormat.Float3, 12),
                    new VulkanVertexAttributeDescriptor(2, 0, VulkanVertexAttributeFormat.Float4, 24),
                    .. motionOutput ? new VulkanVertexAttributeDescriptor[] { new(3, 1, VulkanVertexAttributeFormat.Float3, 0) } : [],
                ],
                enableDepthTest: enableDepth,
                enableDepthWrite: enableDepth);
            Require(descriptorResult.Success, string.Join("; ", descriptorResult.Diagnostics.Select(item => item.Message)));
            var pipelineResult = VulkanGraphicsPipelineFactory.Create(plant, renderPass, descriptorResult.Descriptor!, [setLayout]);
            Require(pipelineResult.Success, string.Join("; ", pipelineResult.Diagnostics.Select(item => item.Message)));
            pipeline = pipelineResult.Pipeline!;
            for (int index = 0; index < VulkanFrameInFlightSet.Count; index++)
            {
                vertexFrames[index] = VulkanNativeForwardTexturedRenderer.CreateMappedBuffer(plant, allocator,
                    MaximumVertices * VertexStride, VulkanBufferUsage.Vertex, VulkanMemoryUsage.CpuToGpu, "solid3d.vertices");
            }
            cameraBindings = new(plant, allocator, setLayout, cameraBytes,
                surfaceOnly ? 0u : supportsDiffuseData ? 2u : 1u, frames);
            InitializeCameraDescriptors();
            if (modelProgram is not null)
                modelRenderer = new(plant, allocator, commandPool, fences, renderPass, modelProgram, shadowMap, shadowSampler, frames: frames);
            if (retainedPrograms is not null)
            {
                if (modelRenderer is null || modelProgram is null)
                {
                    throw new ArgumentException("Retained geometry requires the model material program.");
                }
                retainedModels = new(plant, allocator, commandPool, fences, frames,
                    modelRenderer, renderPass, modelProgram, retainedPrograms, RenderWidth, RenderHeight);
            }
            if (surfacePrograms?.TransparentModel is not null && surfacePrograms.TransparencyResolve is not null)
                transparency = new(plant, allocator, commandPool, fences, surfacePrograms,
                    RenderWidth, RenderHeight, shadowMap, shadowSampler, frames, markEmissiveReactive: ScaledOutput);
            if (surfacePrograms?.RefractiveModel is not null && surfacePrograms.RefractionResolve is not null)
                refractionFactory = () => new(plant, allocator, commandPool, fences, surfacePrograms,
                    RenderWidth, RenderHeight, shadowMap, shadowSampler, frames);
            if (surfaceOnly && surfacePrograms is not null && modelProgram is not null)
            {
                waterReflectionFactory = configuration => new(plant, RenderWidth, RenderHeight,
                    configuration, program, modelProgram, shadowProgram, outputProgram, surfacePrograms);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private static uint ScaleExtent(uint size, RenderScale3D scale) => scale switch
    {
        RenderScale3D.Native => size,
        RenderScale3D.TwoThirds => (uint)Math.Max((2UL * size + 1) / 3, 1),
        RenderScale3D.Half => (uint)Math.Max(((ulong)size + 1) / 2, 1),
        _ => throw new ArgumentOutOfRangeException(nameof(scale)),
    };

    public void Prepare(StaticModel model)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (modelRenderer is null) throw new InvalidOperationException("StaticModel3D shader was not configured.");
        if (model.Occurrences.Any(item => item.Primitive.Material.AlphaBlend) && transparency is null)
            throw new NotSupportedException("Blend materials require the transparent model and resolve programs.");
        if (model.Occurrences.Any(item => item.Primitive.Material.Transmission > 0))
            EnsureRefraction();
        surfaceLighting?.ValidatePresentation(Settings, model.Occurrences.Any(item => item.Primitive.Material.SubsurfaceStrength > 0));
        modelRenderer.Prepare(model);
        transparency?.Prepare(model);
        refraction?.Prepare(model);
    }

    public Native3DFrameResult Render(Native3DScene scene, Matrix4x4 worldToClip, Vector3 eye,
        NativeFrameClearColor clearColor, bool capture = false, NativeGpuGeometry3D? gpuGeometry = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(scene);
        if (scene.Geometry.Length % 3 != 0 || scene.Models.Any(batch => batch.Vertices.Length == 0 || batch.Vertices.Length % 3 != 0))
        {
            throw new ArgumentException("Scene batches must contain complete triangles.", nameof(scene));
        }
        if (scene.Instances.Count > 0 && retainedModels is null)
        {
            throw new InvalidOperationException("AUR-MESH-012: Retained instance shaders were not configured.");
        }
        if (scene.Instances is not NativeInstanceSet3D
            && scene.Instances.Any(instance => instance.Material.AlphaBlend || instance.Material.Transmission > 0))
        {
            throw new NotSupportedException("AUR-MESH-013: Blended and refractive instances use the existing material batch adapter.");
        }
        scene.WaterFrame.Validate();
        scene.WaterReflection?.Validate();
        var waterBatches = scene.Models.Where(batch => batch.Material.Water is not null).ToArray();
        ValidateWater(waterBatches, eye);
        if (scene.WaterReflection is { } configuration)
        {
            if (gpuGeometry is not null || waterBatches.Length == 0 || waterBatches.Any(batch =>
                Math.Abs(batch.Vertices[0].Position.Y - configuration.Height) > .0001f))
            {
                throw new NotSupportedException("AUR-WATER-010: One planar reflection supports coplanar water patches and CPU-authored scene batches.");
            }
            if (waterReflectionFactory is null)
            {
                throw new NotSupportedException("Planar water reflection requires the shared surface renderer.");
            }
            if (waterReflection?.Configuration != configuration)
            {
                frames.Drain();
                waterReflection?.Dispose();
                waterReflection = null;
                waterReflection = waterReflectionFactory(configuration);
                InvalidateSurfaceHistory();
            }
            waterReflection.Render(scene.Instances.Count == 0 ? scene : scene with
            {
                Models = [.. scene.Models, .. scene.Instances.Select(instance => instance.Expand())],
                Instances = [],
                Decals = [],
            }, worldToClip, eye, clearColor, Settings, Environment, ReflectionProbe, LocalLights);
        }
        return RenderFrame(scene.Geometry, worldToClip, clearColor, capture, scene.Models, eye, gpuGeometry,
            temporalRevision: scene.TemporalRevision, lightingRevision: scene.LightingRevision,
            waterFrame: scene.WaterFrame, useWaterReflection: scene.WaterReflection is not null,
            sourceInstances: scene.Instances, decals: scene.Decals);
    }

    private static void ValidateWater(IReadOnlyList<NativeModel3DBatch> batches, Vector3 eye)
    {
        foreach (var batch in batches)
        {
            if (batch.Material.Water is null)
            {
                continue;
            }
            batch.Material.Validate();
            if (batch.Vertices.Length == 0 || batch.Vertices.Length % 3 != 0)
            {
                throw new InvalidDataException("AUR-WATER-008: Water requires complete base triangles.");
            }
            if (batch.Vertices.Any(vertex => vertex.Normal.Y < .999f)
                || batch.Vertices.Any(vertex => Math.Abs(vertex.Position.Y - batch.Vertices[0].Position.Y) > .0001f))
            {
                throw new InvalidDataException("AUR-WATER-008: Water needs a horizontal tessellated base patch with upward normals.");
            }
            if (eye.Y <= batch.Vertices[0].Position.Y)
            {
                throw new NotSupportedException("AUR-WATER-009: This water profile requires the camera above water.");
            }
        }
    }

    public Native3DFrameResult Render(ReadOnlySpan<Native3DVertex> geometry, Matrix4x4 worldToClip,
        NativeFrameClearColor clearColor, bool capture = false, IReadOnlyList<NativeModel3DBatch>? models = null,
        Vector3 eye = default, NativeGpuGeometry3D? gpuGeometry = null, Vector3? lightDirection = null,
        string? temporalRevision = null, string? lightingRevision = null, WaterFrame3D? waterFrame = null)
    {
        return RenderFrame(geometry, worldToClip, clearColor, capture, models, eye, gpuGeometry,
            lightDirection, temporalRevision, lightingRevision, waterFrame);
    }

    private Native3DFrameResult RenderFrame(
        ReadOnlySpan<Native3DVertex> geometry,
        Matrix4x4 worldToClip,
        NativeFrameClearColor clearColor,
        bool capture = false,
        IReadOnlyList<NativeModel3DBatch>? models = null,
        Vector3 eye = default,
        NativeGpuGeometry3D? gpuGeometry = null,
        Vector3? lightDirection = null,
        string? temporalRevision = null,
        string? lightingRevision = null,
        WaterFrame3D? waterFrame = null,
        bool useWaterReflection = false,
        IReadOnlyList<SceneInstance3D>? sourceInstances = null,
        ImmutableArray<SurfaceDecal3D> decals = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (decals.IsDefault) decals = [];
        target.ValidateExternalPass(plant);
        long frameStarted = Stopwatch.GetTimestamp();
        int frameSlot = frames.Slot;
        frames.Begin();
        long frameReady = Stopwatch.GetTimestamp();
        Native3DCompletedGpuFrame? completedGpuFrame = gpuTimings?.ReadCompletedFrame();
        if (ProfileCompletedPasses && completedGpuFrame is not null && FrameMode == Native3DFrameMode.Interactive && !capture)
        {
            completedGpuFrame = completedGpuFrame with { PassTimes = gpuTimings!.Read() };
        }
        ReadQueueEvidence();
        FrameState state = PrepareFrame(geometry, worldToClip, clearColor, capture, models, eye, gpuGeometry,
            lightDirection, temporalRevision, lightingRevision, waterFrame, useWaterReflection, sourceInstances, decals);
        FramePlan plan = GetFramePlan(state);
        var execution = ExecutePlan(plan, state, capture);
        lastOpticalColor = state.Resolved;
        lastBloomColor = state.Glow;
        if (state.Settings.EyeExposure is not null) eyeState!.RecordStep();
        long recordedAt = execution.RecordedAt;
        long submittedAt = execution.SubmittedAt;
        var cpuTimings = new Native3DFrameCpuTimings(frameSequence++, frameSlot,
            Stopwatch.GetElapsedTime(frameStarted, frameReady).TotalMilliseconds,
            Stopwatch.GetElapsedTime(frameReady, recordedAt).TotalMilliseconds,
            Stopwatch.GetElapsedTime(recordedAt, submittedAt).TotalMilliseconds);
        if (capture || FrameMode == Native3DFrameMode.Capture)
        {
            completedGpuFrame = gpuTimings?.ReadCompletedFrame();
            ReadQueueEvidence();
        }
        models = state.Models;
        worldToClip = state.WorldToClip;
        waterFrame = state.WaterFrame;
        var modelKeys = state.ModelKeys;
        var instanceKeys = state.InstanceKeys;
        var settings = state.Settings;
        bool hasParticles = state.HasParticles;
        if (motionOutput)
        {
            if (previousGeometry.Length != geometry.Length) previousGeometry = new Native3DVertex[geometry.Length];
            geometry.CopyTo(previousGeometry);
        }
        previousModels = modelKeys;
        previousInstances = instanceKeys;
        previousResidentSet = state.Instances as NativeInstanceSet3D;
        previousWind = Wind;
        previousClip = worldToClip;
        previousWaterTime = waterFrame.Time;
        previousOcean = state.Ocean;
        previousWaterReflection = useWaterReflection;
        previousWaterImpulses = waterFrame.Impulses;
        previousDecals = decals;
        previousSettings = settings;
        previousStaticEmissionIntensity = StaticEmissionIntensity;
        previousRevision = temporalRevision;
        previousLightingRevision = lightingRevision;
        lastGpuSource = gpuGeometry?.Buffer;
        resetHistory = false;
        IReadOnlyList<Native3DGpuPassTime> times = capture || FrameMode == Native3DFrameMode.Capture
            ? gpuTimings?.Read() ?? [] : [];
        if (computeRecorded[frames.Slot] && times.Count > 0)
        {
            times = times.Select(time => time.Pass == "particles-update"
                ? computeTimings!.Read()[0] : time).ToArray();
        }
        frames.Submitted(execution.Fence);
        if (useWaterReflection)
        {
            times = [.. times, new("water-reflection", waterReflection!.GpuMilliseconds)];
        }
        int triangleCount = (geometry.Length + models.Sum(item => item.Vertices.Length) + (int)(gpuGeometry?.VertexCount ?? 0)) / 3;
        triangleCount = checked(triangleCount + (retainedModels?.TriangleCount ?? 0));
        if (hasParticles)
        {
            triangleCount += (int)ParticleSystem!.VertexCount / 3;
        }
        if (capture)
        {
            var readback = target.Capture();
            return new Native3DFrameResult(triangleCount, readback.Pixels, readback.Hash) { GpuPassTimes = times, Retained = retainedModels?.Statistics,
                CpuTimings = cpuTimings, CompletedGpuFrame = completedGpuFrame };
        }
        return new Native3DFrameResult(triangleCount, null, null) { GpuPassTimes = times, Retained = retainedModels?.Statistics,
                CpuTimings = cpuTimings, CompletedGpuFrame = completedGpuFrame };
    }

    private FrameState PrepareFrame(
        ReadOnlySpan<Native3DVertex> geometry,
        Matrix4x4 worldToClip,
        NativeFrameClearColor clearColor,
        bool capture = false,
        IReadOnlyList<NativeModel3DBatch>? models = null,
        Vector3 eye = default,
        NativeGpuGeometry3D? gpuGeometry = null,
        Vector3? lightDirection = null,
        string? temporalRevision = null,
        string? lightingRevision = null,
        WaterFrame3D? waterFrame = null,
        bool useWaterReflection = false,
        IReadOnlyList<SceneInstance3D>? sourceInstances = null,
        ImmutableArray<SurfaceDecal3D> decals = default)
    {
        models ??= [];
        sourceInstances ??= [];
        waterFrame ??= new();
        waterFrame.Validate();
        ValidateWater(models, eye);
        OceanSpectrum3D? ocean = null;
        foreach (var batch in models)
        {
            if (batch.Material.Water?.Ocean is not { } spectrum)
                continue;
            if (ocean is not null && ocean != spectrum)
                throw new NotSupportedException("AUR-WATER-013: Water patches in a frame must share one ocean spectrum.");
            ocean = spectrum;
        }
        bool changedPastImpulses = previousWaterImpulses.Any(impulse =>
            impulse.StartedAt < previousWaterTime && previousWaterTime < impulse.StartedAt + impulse.Lifetime
            && !waterFrame.Impulses.Contains(impulse))
            || waterFrame.Impulses.Any(impulse => impulse.StartedAt < previousWaterTime && !previousWaterImpulses.Contains(impulse));
        if (waterFrame.Time < previousWaterTime || useWaterReflection != previousWaterReflection || changedPastImpulses
            || ocean != previousOcean)
        {
            InvalidateSurfaceHistory();
        }
        if ((geometry.IsEmpty && models.Count == 0 && sourceInstances.Count == 0 && gpuGeometry is null) || geometry.Length % 3 != 0 || geometry.Length > MaximumVertices)
        {
            throw new ArgumentException("Geometry must contain 1..65536 vertices in complete triangles.", nameof(geometry));
        }
        gpuGeometry?.Validate(plant);
        Graphics3DSettings settings = Settings ?? throw new InvalidOperationException("3D settings are required.");
        if (lightDirection is not null)
        {
            settings = settings with { SunDirection = lightDirection.Value };
        }
        settings.Validate();
        if (settings.SurfaceDebugView != SurfaceDebugView3D.Shaded)
        {
            // Display AO visibility itself, without exposure, bloom or retained
            // lighting history changing what the inspection view measures.
            settings = settings with
            {
                ToneMapping = false,
                Exposure = 1,
                EyeExposure = null,
                BloomIntensity = 0,
                OcularGlare = null,
                AntiAliasing = AntiAliasing3D.None,
            };
        }
        if (settings.EyeExposure is not null && (eyeMeter is null || !float.IsFinite(EyeExposureElapsedSeconds) || EyeExposureElapsedSeconds < 0))
        {
            throw new InvalidOperationException("Adaptive eye exposure requires its programs and a finite, nonnegative elapsed time.");
        }
        if (settings.EyeExposure is null) eyeState?.Reset();
        bool useTemporal = settings.AntiAliasing == AntiAliasing3D.Temporal;
        if (useTemporal && temporal is null) throw new InvalidOperationException("Temporal AA requires TemporalResolve3D at renderer creation.");
        if (useTemporal && gpuGeometry is not null && (gpuGeometry.Buffer.Usage & VulkanBufferUsage.TransferSource) == 0)
            throw new InvalidOperationException("Temporal GPU geometry requires TransferSource usage to retain previous positions without readback.");
        if (settings.OcularGlare is null && settings.BloomIntensity > 0 && bloom is null)
            throw new InvalidOperationException("Bloom requires Bloom3D at renderer creation.");
        if (settings.OcularGlare is { Strength: > 0 } && ocularGlare is null)
            throw new InvalidOperationException("Ocular glare requires OcularGlare3D at renderer creation.");
        var modelKeys = models.Select(model => (model.TemporalIdentity, model.Vertices.Length, model.Material)).ToArray();
        var resident = sourceInstances as NativeInstanceSet3D;
        Wind.Validate();
        if (resident?.RequiresGroupedSurface == true && (!surfaceOnly || EnableRayShadows))
        {
            throw new NotSupportedException("Wind and terrain layers require retained raster surfaces with raster shadows.");
        }
        if (resident?.HasWind == true && settings.Shadows && retainedModels?.SupportsWindShadows != true)
        {
            throw new NotSupportedException("Wind requires the instanced cutout shadow program when shadows are enabled.");
        }
        bool useBindless = retainedModels?.CanUseBindless(sourceInstances, EnableBindlessMaterials) == true;
        if (!decals.IsEmpty && !useBindless)
            throw new NotSupportedException("AUR-DECAL-005: Surface projectors require bindless NativeInstanceSet3D receivers.");
        bool decalsChanged = !decals.AsSpan().SequenceEqual(previousDecals.AsSpan());
        bool hasAnalytic = resident?.HasAnalytic ?? sourceInstances.Any(instance => instance.Mesh.PrimitiveKind != AnalyticPrimitiveKind3D.Triangles);
        if (hasAnalytic && (resident is null || !EnableVisibilityBuffer || retainedModels?.CanUseHybrid != true
            || settings.Shadows || !EnableRayShadows && LocalLights.Any(light => light.CastShadows)))
            throw new NotSupportedException("AUR-HYBRID-001: Analytic instances require resident hybrid visibility programs and Shadows=false; proxy geometry is never a forward/shadow fallback.");
        var instanceKeys = resident?.Keys ?? sourceInstances.Select(instance => (instance.Identity, instance.Mesh, instance.Material)).ToArray();
        if (resident?.HasMotion == true && ReferenceEquals(resident, previousResidentSet))
            throw new InvalidOperationException("AUR-MOTION-002: A motion snapshot represents one frame. Advance it from the previous snapshot or publish a new static set.");
        bool sameStream = resident?.StreamData is { } prepared
            && ReferenceEquals(prepared.Owner, previousResidentSet?.StreamData?.Owner);
        bool sameSnapshot = ReferenceEquals(resident, previousResidentSet) || resident?.Continues(previousResidentSet) == true;
        bool instancesChanged = !sameStream && (!sameSnapshot
            || !(ReferenceEquals(instanceKeys, previousInstances) || instanceKeys.SequenceEqual(previousInstances)));
        bool correspondenceChanged = instancesChanged
            || !modelKeys.SequenceEqual(previousModels) || previousGeometry.Length != geometry.Length || previousRevision != temporalRevision
            || previousSettings != settings || previousStaticEmissionIntensity != StaticEmissionIntensity
            || lastGpuSource != gpuGeometry?.Buffer || decalsChanged;
        if ((settings.Volumetrics.Enabled || settings.StabilizeStaticCoverage) && previousLightingRevision != lightingRevision)
            correspondenceChanged = true;
        if (!float.IsFinite(StaticEmissionIntensity) || StaticEmissionIntensity < 0)
            throw new ArgumentOutOfRangeException(nameof(StaticEmissionIntensity));
        bool useDiffuse = diffusePublished && diffuseAsset is not null && settings.SolidPbr
            && settings.SolidMetallic == 0
            && Vector3.Distance(Vector3.Normalize(settings.SunDirection), diffuseAsset.SunDirection) < .00001f;
        if (useDiffuse)
        {
            if (settings.DirectDiffuseModel != DirectDiffuseModel3D.Lambert)
            {
                throw new NotSupportedException("AUR-DIFFUSE-001: Published static diffuse lighting requires Lambert. Disable the compiled-lighting asset for direct-diffuse experiments.");
            }
            StaticDiffuseFallbackReason = null;
        }
        else if (diffusePublished)
        {
            StaticDiffuseFallbackReason = "UnsupportedMaterialOrChangedSunDirection";
        }
        else
        {
            StaticDiffuseFallbackReason = "NoPublishedLightingAsset";
        }
        if (outputPass is null && (settings.Shadows || settings.ToneMapping || settings.Exposure != 1))
        {
            throw new InvalidOperationException("Shadows, tone mapping and exposure require the Shadow3D and ToneMap3D shaders at renderer creation.");
        }
        if (!Finite(eye))
        {
            throw new ArgumentException("Camera eye must be finite.", nameof(eye));
        }
        Vector3 light = Vector3.Normalize(settings.SunDirection);
        if (!Finite(light) || light.LengthSquared() < .000001f || light.LengthSquared() > 1.0001f)
        {
            throw new ArgumentException("Light direction must be finite, nonzero and have length at most one.", nameof(lightDirection));
        }
        foreach (Native3DVertex vertex in geometry)
        {
            if (!Finite(vertex.Position) || !Finite(vertex.Normal) || !Finite(vertex.Color))
            {
                throw new ArgumentException("3D vertices must be finite.", nameof(geometry));
            }
        }
        float[] channels = [clearColor.Red, clearColor.Green, clearColor.Blue, clearColor.Alpha];
        if (channels.Any(value => !float.IsFinite(value) || value < 0 || value > 1))
        {
            throw new ArgumentOutOfRangeException(nameof(clearColor));
        }
        if (Lighting3DUniforms.Rows(worldToClip).Any(value => !float.IsFinite(value)))
            throw new ArgumentException("Camera transform must be finite.", nameof(worldToClip));
        bool orthographic = worldToClip.M14 == 0 && worldToClip.M24 == 0 && worldToClip.M34 == 0;
        if (orthographic && (settings.Volumetrics.Enabled || models.Any(batch => batch.Material.Transmission > 0)))
            throw new NotSupportedException("AUR-TRANSPORT-002: Froxel lighting and refraction currently require a perspective camera.");
        if (models.Count > 0 && modelRenderer is null)
            throw new InvalidOperationException("StaticModel3D shader was not configured.");
        if (surfaceLighting is null && (Environment is not null || ReflectionProbe is not null || LocalLights.Count > 0
            || settings.AmbientOcclusionStrength > 0 || settings.SurfaceDebugView != SurfaceDebugView3D.Shaded))
        {
            throw new InvalidOperationException("Environment, local lights and AO require the surface lighting programs.");
        }
        DynamicDiffuse.Validate();
        if (DynamicDiffuse.Mode != DynamicDiffuseMode3D.Off && (surfaceLighting is null || !EnableRayShadows
            || settings.SkyAmbient != Vector3.Zero || settings.GroundAmbient != Vector3.Zero
            || diffusePublished || !settings.SolidPbr))
            throw new NotSupportedException("AUR-GI-001: Dynamic diffuse requires surface PBR, shared ray queries, and no unshadowed hemisphere or legacy floor-field lighting.");
        if (DynamicDiffuse.Mode != DynamicDiffuseMode3D.Off && Environment is not null
            && (EnvironmentSource is null || Environment.SourceKey != EnvironmentSource.ContentKey))
            throw new NotSupportedException("AUR-GI-007: Dynamic environment lighting requires source radiance matching the compiled environment's SourceKey.");
        bool reflections = (settings.SharpReflections || settings.GlossyReflections != GlossyReflectionMode3D.Off)
            && settings.SurfaceDebugView == SurfaceDebugView3D.Shaded;
        // Forward alpha blends and screen-space refraction consume opaque lighting.
        // Only immediate opaque batches would be missing from the shared ray scene.
        bool hasRayIncompatibleBatches = models.Any(batch => !batch.Material.AlphaBlend && batch.Material.Transmission <= 0);
        if (reflections && (surfaceLighting is null || !settings.SolidPbr || !EnableVisibilityBuffer
            || !EnableBindlessMaterials || diffusePublished || resident is null || !geometry.IsEmpty || hasRayIncompatibleBatches || gpuGeometry is not null
            || !plant.Facts.EnabledDeviceExtensions.Contains("VK_KHR_ray_query", StringComparer.Ordinal)))
            throw new NotSupportedException("AUR-REFLECT-001: Ray-traced reflections require opaque retained visibility-buffer PBR on a ray-query device.");
        if (reflections && useTemporal && temporal?.SupportsReflectionMask != true)
            throw new NotSupportedException("AUR-REFLECT-002: Temporal AA with ray-traced reflections requires a reflection-aware temporal resolve program.");
        if (surfaceLighting?.Prepare(Environment, ReflectionProbe, LocalLights, settings.LocalShadowBudget,
            EnableRayShadows, DynamicDiffuse, EnvironmentSource, reflections) == true)
            correspondenceChanged = true;
        if ((DynamicDiffuse.Mode != DynamicDiffuseMode3D.Off || EnableRayShadows && LocalLights.Any(light => light.CastShadows || light.Kind == LocalLightKind.Sphere))
            && (resident is null || !geometry.IsEmpty || hasRayIncompatibleBatches || gpuGeometry is not null))
            throw new NotSupportedException("AUR-RAY-SHADOW-002: Ray shadows require one opaque NativeInstanceSet3D snapshot; mixed immediate or GPU-generated geometry has no shared acceleration authority yet.");
        if (correspondenceChanged) InvalidateSurfaceHistory();
        Matrix4x4 logicalCamera = worldToClip;
        bool hasParticles = ParticleEmitters.Count > 0;
        bool hasTransparency = hasParticles || models.Any(batch => batch.Material.AlphaBlend);
        bool hasRefraction = models.Any(batch => batch.Material.Transmission > 0);
        // These secondary contributions lack complete motion correspondence.
        // Keep their current raster stable so the spatial resolve preserves them.
        bool jitterRaster = !ScaledOutput || !(hasTransparency || hasRefraction || reflections);
        if (useTemporal) worldToClip = temporal!.Begin(logicalCamera, jitterRaster);
        if (surfaceOnly && !Matrix4x4.Invert(worldToClip, out _))
        {
            throw new ArgumentException("Surface lighting requires an invertible camera.", nameof(worldToClip));
        }
        if (resetHistory) previousClip = worldToClip;
        DirectionalShadowCascades3D? cascades = surfaceOnly ? DirectionalShadowCascades3D.Create(settings, logicalCamera, eye) : null;
        Matrix4x4 shadowCamera = cascades?.Cameras[0] ?? Lighting3DUniforms.ShadowCamera(settings, eye);
        float[] lighting = Lighting3DUniforms.Scene(settings, shadowCamera, shadowPass is not null);
        float[] cameraRows =
        [
            .. Lighting3DUniforms.Rows(worldToClip),
            .. lighting[..4],
            eye.X, eye.Y, eye.Z, 1,
            .. lighting[4..16],
            settings.SolidRoughness, settings.SolidMetallic, settings.SolidPbr ? 1 : 0, useDiffuse ? 1 : 0,
            .. lighting[16..],
            .. motionOutput ? Lighting3DUniforms.Rows(previousClip) : [],
        ];
        cameraRows[31] = StaticEmissionIntensity;
        if (cameraRows.Any(value => !float.IsFinite(value)))
        {
            throw new ArgumentException("Camera transform must be finite.", nameof(worldToClip));
        }
        if (!geometry.IsEmpty)
        {
            Require(vertices.Write(MemoryMarshal.AsBytes(geometry)).Success, "Vertex upload failed.");
            if (motionOutput)
            {
                ReadOnlySpan<Native3DVertex> prior = resetHistory ? geometry : previousGeometry;
                Require(previousVertices!.Write(MemoryMarshal.AsBytes(prior)).Success, "Previous vertex upload failed.");
            }
        }
        if (useTemporal && gpuGeometry is not null)
        {
            ulong bytes = (ulong)gpuGeometry.VertexCount * VertexStride;
            if (previousGpu is null || previousGpu.SizeBytes != bytes)
            {
                frames.Drain();
                previousGpu?.Dispose();
                var created = VulkanBufferFactory.Create(plant, allocator, new(plant.Context.Id, bytes,
                    VulkanBufferUsage.Vertex | VulkanBufferUsage.TransferDestination, VulkanMemoryUsage.GpuOnly,
                    "solid3d.previous-gpu"));
                Require(created.Success, "Previous GPU geometry allocation failed.");
                previousGpu = created.Buffer!;
                InvalidateSurfaceHistory();
            }
        }
        Require(camera.Write(MemoryMarshal.AsBytes(cameraRows.AsSpan())).Success, "Camera upload failed.");
        if (models.Count > 0)
        {
            if (modelRenderer is null) throw new InvalidOperationException("StaticModel3D shader was not configured.");
        }
        if (EnableHierarchicalZ && (!EnableVisibilityBuffer || retainedModels?.CanUseHierarchicalZ != true))
            throw new NotSupportedException("AUR-HZB-004: Two-phase HZB requires visibility-buffer mode, culling/reduction programs and an admitted device.");
        if (EnableVisibilityBuffer && (!useBindless || retainedModels?.CanUseVisibilityBuffer != true
            || !geometry.IsEmpty || models.Any(batch => !batch.Material.AlphaBlend && batch.Material.Transmission <= 0)
            || gpuGeometry is not null || !surfaceOnly))
        {
            throw new NotSupportedException("AUR-VBUFFER-006: Visibility-buffer opaque/MASK geometry must be resident. "
                + "Forward transparent/refractive batches may follow its resolved surface on an admitted device.");
        }
        modelRenderer?.Upload(models, worldToClip, eye, lighting, previousClip, resetHistory,
            resident?.StreamData?.RasterMaterials ?? resident?.Materials ?? sourceInstances.Select(instance => instance.Material).ToArray(),
            bindlessRetained: useBindless,
            wind: Wind, previousWind: resetHistory ? Wind : previousWind);
        if (retainedModels is not null) retainedModels.Wind = Wind;
        retainedModels?.Upload(sourceInstances, resetHistory, useBindless, EnableVisibilityBuffer, EnableHierarchicalZ, RasterAdmissionMode);
        retainedModels?.UpdateBindlessFrame(worldToClip, eye, lighting, previousClip, decals);
        if (surfaceLighting is not null && (surfaceLighting.RayShadowsActive || surfaceLighting.ReflectionsActive))
        {
            Matrix4x4.Invert(worldToClip, out Matrix4x4 rayInverse);
            surfaceLighting.PrepareRayLighting(resident!, rayInverse, LocalLightSampling, RaySceneUpdateMode, StaticEmissionIntensity,
                retainedModels?.SecondaryMaterialTable, retainedModels?.VisibilityIdentity, settings, EnvironmentSource, decalsChanged);
        }
        if (hasParticles)
        {
            if (ParticleSystem is null || transparency is null || surfaceLighting is null)
            {
                throw new InvalidOperationException("AUR-VFX-008: Emitters require a particle pool and surface transparency programs.");
            }
        }
        if (ParticleSystem is not null)
        {
            ParticleSystem.ValidatePlant(plant);
            ParticleSystem.Configure(ParticleEmitters, worldToClip, frames.Slot);
        }
        if (hasRefraction)
            EnsureRefraction();
        bool hasSubsurface = models.Any(batch => batch.Material.SubsurfaceStrength > 0)
            || (resident?.HasSubsurface ?? sourceInstances.Any(instance => instance.Material.SubsurfaceStrength > 0));
        if (surfaceLighting?.SupportsClearcoat != true && (models.Any(batch => batch.Material.Clearcoat is { Active: true })
            || sourceInstances.Any(instance => instance.Material.Clearcoat is { Active: true })))
        {
            throw new NotSupportedException("AUR-COAT-004: Clearcoat requires the shared opaque surface resolve with its directional albedo.");
        }
        if (surfaceLighting?.SupportsSheen != true && (models.Any(batch => batch.Material.Sheen is { Active: true })
            || sourceInstances.Any(instance => instance.Material.Sheen is { Active: true })))
        {
            throw new NotSupportedException("AUR-SHEEN-004: Sheen requires the shared opaque surface resolve with its sheen profile.");
        }
        if (surfaceLighting?.SupportsAnisotropy != true
            && (models.Any(batch => batch.Material.SpecularAnisotropy is { Active: true })
            || sourceInstances.Any(instance => instance.Material.SpecularAnisotropy is { Active: true })))
        {
            throw new NotSupportedException("AUR-ANISO-005: Anisotropy requires the opaque surface resolve with its direction and directional albedo.");
        }
        if (surfaceLighting is null && (settings.Fog.Density > 0 || settings.Volumetrics.Enabled))
            throw new NotSupportedException("Atmosphere rendering requires the shared surface renderer.");
        surfaceLighting?.ValidatePresentation(settings, hasSubsurface);
        if (hasTransparency)
        {
            if (transparency is null || surfaceLighting is null)
                throw new InvalidOperationException("Blend materials require the transparent model and resolve programs.");
            transparency.Prepare(models, worldToClip, eye, lighting, previousClip,
                surfaceLighting.TransparentUniforms(cascades!, settings, RenderWidth, RenderHeight),
                surfaceLighting.TransparentInputs(shadowMap, motion!));
            transparency.PrepareParticles(hasParticles ? ParticleSystem : null, worldToClip, eye, settings,
                motion!, surfaceLighting.VolumeTexture, surfaceLighting.VolumeParameters(settings));
        }
        if (surfaceLighting is not null)
        {
            Matrix4x4.Invert(worldToClip, out var inverse);
            float[] surfaceUniforms = (float[])lighting.Clone();
            surfaceUniforms[11] = StaticEmissionIntensity;
            surfaceLighting.SetClear(new(NativeSrgbTransfer.Decode(clearColor.Red), NativeSrgbTransfer.Decode(clearColor.Green),
                NativeSrgbTransfer.Decode(clearColor.Blue), clearColor.Alpha));
            surfaceLighting.BeginFrame(hdr!, motion!, shadowMap, diffuseData, worldToClip, inverse, eye, settings,
                surfaceUniforms, useDiffuse, cascades!, hasSubsurface,
                !planOptions.OptimizeInactivePasses || settings.AmbientOcclusionStrength > 0,
                !planOptions.OptimizeInactivePasses || settings.LocalLightCulling && LocalLights.Count > 0);
        }
        return new FrameState
        {
            VertexCount = geometry.Length,
            Models = models,
            Instances = sourceInstances,
            WorldToClip = worldToClip,
            LogicalCamera = logicalCamera,
            ShadowCamera = shadowCamera,
            Eye = eye,
            Clear = clearColor,
            Settings = settings,
            GpuGeometry = gpuGeometry,
            Cascades = cascades,
            Lighting = lighting,
            UseTemporal = useTemporal,
            UseDiffuse = useDiffuse,
            HasParticles = hasParticles,
            HasTransparency = hasTransparency,
            HasRefraction = hasRefraction,
            HasSubsurface = hasSubsurface,
            WaterFrame = waterFrame,
            Ocean = ocean,
            UseWaterReflection = useWaterReflection,
            ModelKeys = modelKeys,
            InstanceKeys = instanceKeys,
            Resolved = hdr,
        };
    }

    /// <summary>Call for camera cuts, teleports, or replacement of raw vertex correspondence.</summary>
    public void ResetTemporalHistory() => ResetTemporalHistory(resetEyeExposure: true);

    public void ResetTemporalHistory(bool resetEyeExposure)
    {
        if (resetEyeExposure) eyeState?.Reset();
        surfaceLighting?.ResetLightSampling();
        InvalidateSurfaceHistory();
    }

    public EyeExposureMeasurement ReadEyeExposureForQualification()
    {
        if (eyeState is not { Valid: true }) throw new InvalidOperationException("No adaptive exposure frame has been recorded.");
        float[] exposure = Vulkan3DQualificationReadback.ReadBuffer(plant, frames, eyeState.Buffer);
        return new(exposure[0], exposure[1], exposure[2], exposure[3]) { AdaptedLogLuminance = exposure[4] };
    }

    /// <summary>Read transfer-readable RGBA16F output after optical scattering, plus the separate legacy bloom texture when present.</summary>
    public (ReferenceImage3D Color, ReferenceImage3D? Bloom) ReadOpticalOutputForQualification()
    {
        if (lastOpticalColor is null)
            throw new InvalidOperationException("No HDR optical output has been rendered.");
        if ((lastOpticalColor.Usage & VulkanTextureUsage.TransferSource) == 0)
            throw new NotSupportedException("The active optical output does not support qualification readback.");
        var color = Vulkan3DQualificationReadback.ReadTexture(plant, frames, lastOpticalColor);
        var glow = lastBloomColor is not null && !ReferenceEquals(lastBloomColor, lastOpticalColor)
            ? Vulkan3DQualificationReadback.ReadTexture(plant, frames, lastBloomColor)
            : null;
        return (color, glow);
    }

    private void InvalidateSurfaceHistory()
    {
        surfaceLighting?.ResetSurfaceHistory();
        temporal?.Reset();
        resetHistory = true;
    }

    private void EnsureRefraction()
    {
        if (surfaceLighting is null || refractionFactory is null)
            throw new NotSupportedException("Refractive materials require the shared surface renderer and refractive model/resolve programs.");
        refraction ??= refractionFactory();
    }

    private void CopyPreviousGpu(VulkanCommandBufferLease command, NativeGpuGeometry3D geometry)
    {
        MemoryBarrier before = new()
        {
            SType = StructureType.MemoryBarrier,
            SrcAccessMask = AccessFlags.ShaderWriteBit | AccessFlags.VertexAttributeReadBit,
            DstAccessMask = AccessFlags.TransferReadBit | AccessFlags.TransferWriteBit,
        };
        plant.Vk.CmdPipelineBarrier(command.CommandBuffer, PipelineStageFlags.ComputeShaderBit | PipelineStageFlags.VertexInputBit,
            PipelineStageFlags.TransferBit, 0, 1, &before, 0, null, 0, null);
        BufferCopy copy = new(0, 0, (ulong)geometry.VertexCount * VertexStride);
        plant.Vk.CmdCopyBuffer(command.CommandBuffer, geometry.Buffer.NativeBuffer, previousGpu!.NativeBuffer, 1, &copy);
        MemoryBarrier after = new()
        {
            SType = StructureType.MemoryBarrier,
            SrcAccessMask = AccessFlags.TransferWriteBit,
            DstAccessMask = AccessFlags.VertexAttributeReadBit,
        };
        plant.Vk.CmdPipelineBarrier(command.CommandBuffer, PipelineStageFlags.TransferBit, PipelineStageFlags.VertexInputBit,
            0, 1, &after, 0, null, 0, null);
    }

    public void WaitForPendingFrames() => frames.Drain();

    public void Prepare(NativeMesh3D mesh)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (retainedModels is null)
        {
            throw new InvalidOperationException("AUR-MESH-012: Retained instance shaders were not configured.");
        }
        retainedModels.Prepare(mesh);
    }

    private void InitializeCameraDescriptors()
    {
        if (surfaceOnly)
        {
            return;
        }
        foreach (DescriptorSet set in cameraBindings.Sets)
        {
            Vulkan3DPass.WriteImage(plant, set, 1, shadowMap, shadowSampler);
            if (supportsDiffuseData)
            {
                Vulkan3DPass.WriteImage(plant, set, 3, shadowMap, shadowSampler);
            }
        }
    }

    /// <summary>Upload completes before returning. Publication remains the controller's decision.</summary>
    public ulong UploadStaticDiffuseLighting(StaticDiffuseLighting asset)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        frames.Drain();
        if (!supportsDiffuseData) throw new NotSupportedException("Solid shader has no compiled diffuse resource bindings.");
        plant.Vk.GetPhysicalDeviceFormatProperties(plant.PhysicalDevice, Format.R32G32B32A32Sfloat, out var properties);
        if ((properties.OptimalTilingFeatures & FormatFeatureFlags.SampledImageBit) == 0)
            throw new NotSupportedException("Device cannot sample RGBA32F lighting data.");
        float[] data = asset.TextureData();
        var replacement = VulkanNativeForwardTexturedRenderer.CreateTexture(plant, allocator, 32, (uint)(data.Length / 128),
            VulkanTextureUsage.ShaderResource | VulkanTextureUsage.TransferDestination, VulkanMemoryUsage.GpuOnly,
            "solid3d.compiled-diffuse", VulkanTextureFormat.Rgba32Float);
        try
        {
            using var uploader = new Aurelian.Graphics.Vulkan.Resources.Uploads.VulkanTextureUploader(plant, allocator, commandPool, fences);
            var uploaded = uploader.Upload(new(replacement, MemoryMarshal.AsBytes(data.AsSpan()).ToArray(), "compiled-diffuse"));
            Require(uploaded.Success, string.Join("; ", uploaded.Diagnostics.Select(item => item.Message)));
            // Render and uploader wait for their submissions. No previous draw can retain this descriptor/image.
            if (!surfaceOnly)
            {
                foreach (DescriptorSet set in cameraBindings.Sets)
                {
                    Vulkan3DPass.WriteImage(plant, set, 3, replacement, shadowSampler);
                }
            }
            diffuseData?.Dispose();
            diffuseData = replacement;
            diffuseAsset = asset;
            diffusePublished = false;
            InvalidateSurfaceHistory();
            return uploaded.SignalFenceValue!.Value;
        }
        catch
        {
            replacement.Dispose();
            throw;
        }
    }

    public void PublishStaticDiffuseLighting(bool published)
    {
        bool next = published && diffuseAsset is not null;
        if (next != diffusePublished) InvalidateSurfaceHistory();
        diffusePublished = next;
    }

    private void ValidateModernFormats()
    {
        plant.Vk.GetPhysicalDeviceProperties(plant.PhysicalDevice, out PhysicalDeviceProperties properties);
        if (surfaceOnly && properties.Limits.MaxColorAttachments < 7)
            throw new NotSupportedException("The surface renderer requires seven color attachments for explicit material profiles.");
        var required = new (Format Format, FormatFeatureFlags Features)[]
        {
            (Format.R16G16B16A16Sfloat, FormatFeatureFlags.ColorAttachmentBit | FormatFeatureFlags.SampledImageBit | FormatFeatureFlags.SampledImageFilterLinearBit),
            (Format.R32Sfloat, FormatFeatureFlags.ColorAttachmentBit | FormatFeatureFlags.SampledImageBit),
            (Format.R32Uint, surfaceOnly ? FormatFeatureFlags.ColorAttachmentBit | FormatFeatureFlags.SampledImageBit : 0),
            (Format.R32G32B32A32Sfloat, FormatFeatureFlags.ColorAttachmentBit | FormatFeatureFlags.SampledImageBit
                | FormatFeatureFlags.SampledImageFilterLinearBit | (surfaceOnly ? FormatFeatureFlags.ColorAttachmentBlendBit : 0)),
        };
        foreach (var format in required)
        {
            plant.Vk.GetPhysicalDeviceFormatProperties(plant.PhysicalDevice, format.Format, out FormatProperties formatProperties);
            if ((formatProperties.OptimalTilingFeatures & format.Features) != format.Features)
            {
                throw new NotSupportedException($"Modern 3D rendering requires {format.Features} for {format.Format} on {plant.Facts.PhysicalDeviceName}.");
            }
        }
    }

    private static void ValidateProgram(CompiledGraphicsProgram program)
    {
        CompiledVertexInput[] inputs = program.VertexInputs.OrderBy(input => input.Location).ToArray();
        string[] expectedFields = ["clipX", "clipY", "clipZ", "clipW", "light", "eye", "sun", "sky", "ground", "surface",
            "shadowX", "shadowY", "shadowZ", "shadowW", "shadowParameters"];
        bool motionOutput = inputs.Length == 4;
        if (motionOutput) expectedFields = [.. expectedFields, "previousX", "previousY", "previousZ", "previousW"];
        bool valid = inputs.Length is 3 or 4
            && (!motionOutput || (inputs[3].Location == 3 && inputs[3].PhysicalType == "float3"))
            && inputs[0].Location == 0 && inputs[0].PhysicalType == "float3"
            && inputs[1].Location == 1 && inputs[1].PhysicalType == "float3"
            && inputs[2].Location == 2 && inputs[2].PhysicalType == "float4"
            && (program.Resources.Count is 3 or 5 || program.PixelTargets.Count == 7 && program.Resources.Count == 1)
            && program.Resources[0].Set == 0 && program.Resources[0].Binding == 0
            && program.Resources[0].Kind == CompiledGraphicsResourceKind.UniformBuffer
            && program.Resources[0].Visibility.Order().SequenceEqual(new[] { CompiledGraphicsStage.Vertex, CompiledGraphicsStage.Fragment }.Order())
            && program.Material is { } material && material.Size == expectedFields.Length * 16
            && material.Fields.Count == expectedFields.Length
            && material.Fields.Select(field => field.Name).SequenceEqual(expectedFields)
            && material.Fields.All(field => field.PhysicalType == "float4")
            && material.Fields.Select(field => field.Offset).SequenceEqual(Enumerable.Range(0, expectedFields.Length).Select(index => index * 16));
        if (!valid)
        {
            throw new ArgumentException("Solid3D requires position/normal/color and packed scene uniforms (240 bytes, or 304 with previous positions), with shadow texture/sampler.", nameof(program));
        }
        if (program.PixelTargets.Count == 7) return;
        CompiledGraphicsResource[] sampled = program.Resources.Where(item => item.Binding != 0).OrderBy(item => item.Binding).ToArray();
        if (sampled[0].Binding != 1 || sampled[0].Set != 0 || sampled[0].Kind != CompiledGraphicsResourceKind.Texture2D
            || sampled[1].Binding != 2 || sampled[1].Set != 0 || sampled[1].Kind != CompiledGraphicsResourceKind.Sampler
            || sampled.Any(item => !item.Visibility.SequenceEqual([CompiledGraphicsStage.Fragment])))
        {
            throw new ArgumentException("Solid3D shadow texture/sampler must be fragment-visible bindings 1 and 2.", nameof(program));
        }
        if (sampled.Length == 4 && (sampled[2].Binding != 3 || sampled[2].Set != 0 || sampled[2].Kind != CompiledGraphicsResourceKind.Texture2D
            || sampled[3].Binding != 4 || sampled[3].Set != 0 || sampled[3].Kind != CompiledGraphicsResourceKind.Sampler))
            throw new ArgumentException("Compiled diffuse texture/sampler require bindings 3 and 4.", nameof(program));
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        _ = plant.Vk.DeviceWaitIdle(plant.Device);
        frames.Drain();
        surfaceLighting?.Dispose();
        temporal?.Dispose();
        bloom?.Dispose();
        ocularGlare?.Dispose();
        foreach (var buffer in previousVertexFrames) buffer?.Dispose();
        previousGpu?.Dispose();
        motion?.Dispose();
        gpuTimings?.Dispose();
        transparency?.Dispose();
        refraction?.Dispose();
        waterReflection?.Dispose();
        retainedModels?.Dispose();
        modelRenderer?.Dispose();
        outputPass?.Dispose();
        eyeOutputPass?.Dispose();
        eyeMeter?.Dispose();
        shadowPass?.Dispose();
        outputVertices?.Dispose();
        pipeline?.Dispose();
        cameraBindings?.Dispose();
        if (setLayout.Handle != 0)
        {
            plant.Vk.DestroyDescriptorSetLayout(plant.Device, setLayout, null);
        }
        foreach (var buffer in vertexFrames) buffer?.Dispose();
        framebuffer?.Dispose();
        renderPass?.Dispose();
        depth?.Dispose();
        hdr?.Dispose();
        diffuseData?.Dispose();
        shadowMap?.Dispose();
        if (shadowSampler.Handle != 0)
        {
            plant.Vk.DestroySampler(plant.Device, shadowSampler, null);
        }
        computeTimings?.Dispose();
        computeSubmitter?.Dispose();
        computeCommands?.Dispose();
        computeFences?.Dispose();
        submitter.Dispose();
        commandPool.Dispose();
        fences.Dispose();
        allocator.Dispose();
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static bool Finite(Vector4 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
