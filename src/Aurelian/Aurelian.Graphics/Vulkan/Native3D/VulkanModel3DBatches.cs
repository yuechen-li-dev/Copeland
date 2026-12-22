using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using Aurelian.Graphics.Vulkan.Commanding;
using Aurelian.Graphics.Vulkan.Commanding.Draw;
using Aurelian.Graphics.Vulkan.Commanding.RenderPasses;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.NativeForwardTextured;
using Aurelian.Graphics.Vulkan.Pipelines.Framebuffers;
using Aurelian.Graphics.Vulkan.Pipelines.Graphics;
using Aurelian.Graphics.Vulkan.Pipelines.RenderPasses;
using Aurelian.Graphics.Vulkan.Resources.Allocation;
using Aurelian.Graphics.Vulkan.Resources.Buffers;
using Aurelian.Graphics.Vulkan.Resources.Textures;
using Aurelian.Graphics.Vulkan.Resources.Uploads;
using Aurelian.Graphics.Vulkan.Sync;
using Aurelian.Rendering.Contracts.Models;
using Aurelian.Rendering.Contracts.Shaders;
using Silk.NET.Vulkan;

namespace Aurelian.Graphics.Vulkan.Native3D;

/// <summary>Material draws inside the solid renderer's existing color/depth pass. Resources persist between frames.</summary>
internal sealed unsafe class VulkanModel3DBatches : IDisposable
{
    private readonly AurelianVulkanPlant plant;
    private readonly RawVulkanMemoryAllocator allocator;
    private readonly VulkanTextureUploader uploader;
    private readonly VulkanCommandBufferPool commands;
    private readonly VulkanFenceBundle fences;
    private readonly DescriptorSetLayout layout;
    private readonly AurelianVulkanGraphicsPipeline pipeline;
    private readonly Dictionary<(ModelTexture Texture, bool Srgb), AurelianVulkanTexture> textures = [];
    private readonly Dictionary<ModelSampler, Sampler> samplers = [];
    private readonly Dictionary<ModelMaterial, Surface> surfaces = [];
    private readonly VulkanFrameInFlightSet? frames;
    private readonly AurelianVulkanBuffer?[] vertexFrames = new AurelianVulkanBuffer?[VulkanFrameInFlightSet.Count];
    private readonly AurelianVulkanBuffer?[] previousVertexFrames = new AurelianVulkanBuffer?[VulkanFrameInFlightSet.Count];
    private AurelianVulkanBuffer? vertices
    {
        get => vertexFrames[frames?.Slot ?? 0];
        set => vertexFrames[frames?.Slot ?? 0] = value;
    }
    private AurelianVulkanBuffer? previousVertices
    {
        get => previousVertexFrames[frames?.Slot ?? 0];
        set => previousVertexFrames[frames?.Slot ?? 0] = value;
    }
    private NativeModel3DVertex[] packed = [];
    private string[] previousIdentities = [];
    private readonly bool temporal;
    private readonly int uniformBytes;
    private readonly bool surfaceOnly;
    private readonly bool transparent;
    private readonly bool refractive;
    private readonly int resourceCount;
    private AurelianVulkanTexture[] additionalInputs = [];
    private AurelianVulkanTexture? oceanAtlas;
    private float[] additionalUniforms = [];
    private readonly AurelianVulkanTexture shadowMap;
    private readonly Sampler shadowSampler;
    private readonly Sampler? environmentSampler;
    private bool disposed;
    private IReadOnlyList<ModelMaterial>? retainedTableMaterials;
    private static readonly ModelSampler DefaultSampler = new();
    private static readonly ModelTexture White = new("builtin-white", 1, 1, ImmutableArray.Create<byte>(255, 255, 255, 255));
    private static readonly ModelTexture FlatNormal = new("builtin-flat-normal", 1, 1, ImmutableArray.Create<byte>(128, 128, 255, 255));

    private sealed record Surface(Vulkan3DFrameBindings Bindings)
    {
        public AurelianVulkanBuffer Uniform => Bindings.Uniform;
        public DescriptorSet Set => Bindings.Set;
    }

    public VulkanModel3DBatches(AurelianVulkanPlant plant, RawVulkanMemoryAllocator allocator,
        VulkanCommandBufferPool pool, VulkanFenceBundle fences, AurelianVulkanRenderPass pass, CompiledGraphicsProgram program,
        AurelianVulkanTexture shadowMap, Sampler shadowSampler, bool weightedTransparency = false, bool refraction = false, VulkanFrameInFlightSet? frames = null)
    {
        this.frames = frames;
        Validate(program, weightedTransparency, refraction);
        temporal = program.VertexInputs.Count == 6;
        surfaceOnly = program.PixelTargets.Count == 7;
        refractive = refraction;
        transparent = weightedTransparency;
        resourceCount = program.Resources.Count;
        uniformBytes = program.Material!.Size;
        this.plant = plant;
        this.allocator = allocator;
        this.shadowMap = shadowMap;
        this.shadowSampler = shadowSampler;
        uploader = new(plant, allocator, pool, fences);
        commands = pool;
        this.fences = fences;
        try
        {
            if (transparent || refractive)
                environmentSampler = Vulkan3DPass.CreateSampler(plant, Filter.Linear);
            layout = VulkanNativeForwardTexturedRenderer.CreateDescriptorSetLayout(plant, program);
            var descriptor = VulkanCompiledGraphicsPipelineDescriptorFactory.CreateDescriptor(program.Shaders,
                temporal ? [new(0, 64), new(1, 64)] : [new VulkanVertexBufferLayoutDescriptor(0, 64)],
                [new(0, 0, VulkanVertexAttributeFormat.Float3, 0), new(1, 0, VulkanVertexAttributeFormat.Float3, 12),
                    new(2, 0, VulkanVertexAttributeFormat.Float4, 24), new(3, 0, VulkanVertexAttributeFormat.Float2, 40),
                    new(4, 0, VulkanVertexAttributeFormat.Float4, 48),
                    .. temporal ? new VulkanVertexAttributeDescriptor[] { new(5, 1, VulkanVertexAttributeFormat.Float3, 0) } : []], enableDepthTest: !transparent, enableDepthWrite: !transparent);
            Require(descriptor.Success, "Static model pipeline descriptor rejected.");
            var result = VulkanGraphicsPipelineFactory.Create(plant, pass, descriptor.Descriptor! with { EnableAdditiveBlend = transparent }, [layout]);
            Require(result.Success, string.Join("; ", result.Diagnostics.Select(item => item.Message)));
            pipeline = result.Pipeline!;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void ConfigureTransparency(float[] values, AurelianVulkanTexture[] inputs, AurelianVulkanTexture? ocean = null)
    {
        if (!transparent && !refractive || values.Length != (refractive ? 224 : 108)
            || inputs.Length != (refractive ? 11 : 9) || refractive && ocean is null)
            throw new ArgumentException("Transparent frame uniforms must match the shared surface lighting ABI.");
        additionalUniforms = values;
        additionalInputs = inputs;
        oceanAtlas = ocean;
    }

    public void Prepare(StaticModel model)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        foreach (ModelMaterial material in model.Occurrences.Select(item => item.Primitive.Material).Distinct())
        {
            if (surfaceOnly && (material.AlphaBlend || material.Transmission > 0)
                || transparent && !material.AlphaBlend || refractive && material.Transmission <= 0)
                continue;
            GetSurface(material);
        }
    }

    public void Upload(IReadOnlyList<NativeModel3DBatch> batches, Matrix4x4 clip, Vector3 eye, float[] lighting,
        Matrix4x4 previousClip, bool resetHistory, IReadOnlyList<ModelMaterial>? retainedMaterials = null,
        bool bindlessRetained = false, FoliageWind3D wind = default, FoliageWind3D previousWind = default)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        retainedMaterials ??= [];
        if (bindlessRetained && batches.Count == 0)
        {
            if (!ReferenceEquals(retainedTableMaterials, retainedMaterials))
            {
                TrimResources(retainedMaterials);
                retainedTableMaterials = retainedMaterials;
            }
            return;
        }
        retainedTableMaterials = null;
        int count = batches.Sum(item => item.Vertices.Length);
        if (count == 0 && retainedMaterials.Count == 0)
        {
            TrimResources([]);
            return;
        }
        if (count > 1_000_000 || batches.Any(item => item.Vertices.Length == 0 || item.Vertices.Length % 3 != 0))
            throw new InvalidDataException("Model draws need complete triangles, within the one-million vertex frame budget.");
        foreach (NativeModel3DBatch batch in batches)
        {
            foreach (NativeModel3DVertex vertex in batch.Vertices)
            {
                if (!Finite(vertex.Position) || !Finite(vertex.Normal) || !Finite(vertex.Color) || !Finite(vertex.Tangent)
                    || !float.IsFinite(vertex.Uv.X) || !float.IsFinite(vertex.Uv.Y))
                    throw new InvalidDataException("Model draw vertices must be finite.");
            }
        }
        ModelMaterial[] materials = batches.Select(batch => batch.Material).Concat(bindlessRetained ? [] : retainedMaterials).Distinct().ToArray();
        foreach (ModelMaterial material in materials)
        {
            Surface surface = GetSurface(material);
            ModelMaterial m = material;
            Vector4 sheen = surfaceOnly ? PackSheen(m) : default;
            Vector4 anisotropy = surfaceOnly ? AnisotropyAlbedo3D.Pack(m.SpecularAnisotropy) : default;
            float[] data = [clip.M11, clip.M21, clip.M31, clip.M41, clip.M12, clip.M22, clip.M32, clip.M42,
                clip.M13, clip.M23, clip.M33, clip.M43, clip.M14, clip.M24, clip.M34, clip.M44,
                eye.X, eye.Y, eye.Z, 1, m.BaseColor.X, m.BaseColor.Y, m.BaseColor.Z, m.BaseColor.W,
                m.Metallic, m.Roughness, m.NormalTexture is null ? 0 : m.NormalScale, m.OcclusionStrength,
                m.Emissive.X, m.Emissive.Y, m.Emissive.Z, m.AlphaCutoff,
                m.Unlit ? 1 : 0, m.AlphaMask ? 1 : 0, m.DoubleSided ? 1 : 0, m.PackedSurfaceFlags, .. lighting,
                .. temporal ? Lighting3DUniforms.Rows(previousClip) : [],
                .. refractive ? additionalUniforms[..108] : additionalUniforms,
                .. refractive ? new float[] { m.Transmission, m.IndexOfRefraction, m.Thickness, 0,
                    m.AttenuationColor.X, m.AttenuationColor.Y, m.AttenuationColor.Z, m.AttenuationDistance } : [],
                .. refractive ? additionalUniforms[108..124] : [],
                .. refractive ? Water3DUniforms.Profile(m.Water) : [],
                .. refractive ? additionalUniforms[124..160] : [],
                .. refractive ? Water3DUniforms.Waves(m.Water) : [],
                .. refractive ? additionalUniforms[160..] : [],
                .. surfaceOnly ? new float[] { sheen.X, sheen.Y, sheen.Z, sheen.W,
                    anisotropy.X, anisotropy.Y, anisotropy.Z, anisotropy.W } : []];
            if (surfaceOnly)
            {
                // Deferred lighting runs later. Use the three forward lighting
                // rows for the instanced surface and its previous-frame pose.
                wind.Pack(data.AsSpan(36), m);
                previousWind.Pack(data.AsSpan(40), m);
                data[44] = m.WindLimit;
                data[45] = m.TerrainBlend ? 1 : 0;
                // SurfaceModel has an explicit profile in the same packed slot
                // that forward-only shaders use for ground ambient radiance.
                var profile = PackSurfaceProfile(m);
                data[48] = profile.X;
                data[49] = profile.Y;
                data[50] = profile.Z;
                data[51] = profile.W;
            }
            if (!surfaceOnly && !transparent && !refractive
                && (m.AlphaBlend || m.SubsurfaceStrength > 0 || m.Transmission > 0
                    || m.Clearcoat is { Active: true } || m.Sheen is { Active: true } || m.SpecularAnisotropy is { Active: true }))
                throw new InvalidOperationException("Blend, subsurface and layered materials require the shared surface renderer.");
            if (transparent || refractive)
            {
                for (int index = 0; index < additionalInputs.Length; index++)
                    Vulkan3DPass.WriteImage(plant, surface.Set, (uint)(11 + index * 2), additionalInputs[index], index is 1 or 8 or 9 or 10 ? environmentSampler!.Value : shadowSampler);
                if (refractive)
                    Vulkan3DPass.WriteImage(plant, surface.Set, 33, oceanAtlas!, null);
            }
            if (data.Any(value => !float.IsFinite(value))) throw new InvalidDataException("Model camera and factors must be finite.");
            Require(surface.Uniform.Write(MemoryMarshal.AsBytes(data.AsSpan())).Success, "Model uniform upload failed.");
        }
        TrimResources(materials.Concat(retainedMaterials));
        if (count == 0)
        {
            return;
        }
        ulong bytes = (ulong)count * 64;
        if (vertices is null || vertices.SizeBytes < bytes)
        {
            var candidate = VulkanNativeForwardTexturedRenderer.CreateMappedBuffer(plant, allocator,
                bytes, VulkanBufferUsage.Vertex, VulkanMemoryUsage.CpuToGpu, "static-model.vertices");
            vertices?.Dispose();
            vertices = candidate;
        }
        // Upload the last pose to this slot before overwriting the CPU staging
        // array. Mapped writes copy immediately, so the GPU never reads this array.
        bool correspondence = false;
        if (temporal)
        {
            if (previousVertices is null || previousVertices.SizeBytes < bytes)
            {
                previousVertices?.Dispose();
                previousVertices = VulkanNativeForwardTexturedRenderer.CreateMappedBuffer(plant, allocator,
                    bytes, VulkanBufferUsage.Vertex, VulkanMemoryUsage.CpuToGpu, "static-model.previous");
            }
            string[] identities = batches.Select(batch => batch.TemporalIdentity ?? (batch.Material.Slot + ":" + batch.Vertices.Length)).ToArray();
            correspondence = !resetHistory && packed.Length == count && identities.SequenceEqual(previousIdentities);
            if (correspondence)
            {
                Require(previousVertices.Write(MemoryMarshal.AsBytes(packed.AsSpan())).Success, "Previous model upload failed.");
            }
            previousIdentities = identities;
        }
        if (packed.Length != count) packed = GC.AllocateUninitializedArray<NativeModel3DVertex>(count);
        int offset = 0;
        foreach (var batch in batches)
        {
            batch.Vertices.CopyTo(packed, offset);
            offset += batch.Vertices.Length;
        }
        var current = MemoryMarshal.AsBytes(packed.AsSpan());
        Require(vertices.Write(current).Success, "Model vertex upload failed.");
        if (temporal && !correspondence)
        {
            Require(previousVertices!.Write(current).Success, "Previous model upload failed.");
        }
    }

    public void Draw(VulkanCommandBufferLease command, VulkanRenderPassScope scope,
        AurelianVulkanFramebuffer framebuffer, IReadOnlyList<NativeModel3DBatch> batches)
    {
        uint first = 0;
        foreach (NativeModel3DBatch batch in batches)
        {
            if (refractive ? batch.Material.Transmission <= 0
                : batch.Material.AlphaBlend != transparent || batch.Material.Transmission > 0)
            {
                first += (uint)batch.Vertices.Length;
                continue;
            }
            DescriptorSet set = surfaces[batch.Material].Set;
            plant.Vk.CmdBindDescriptorSets(command.CommandBuffer, PipelineBindPoint.Graphics,
                pipeline.NativePipelineLayout, 0, 1, &set, 0, null);
            var result = new VulkanDrawCommandEncoder().DrawVertices(plant, command, scope,
                new(pipeline, vertices!, (uint)batch.Vertices.Length, first, VulkanViewportScissor.FromFramebuffer(framebuffer))
                { PreviousVertexBuffer = temporal ? previousVertices : null });
            Require(result.Success, string.Join("; ", result.Diagnostics.Select(item => item.Message)));
            first += (uint)batch.Vertices.Length;
        }
    }

    public void DrawShadows(VulkanCommandBufferLease command, VulkanRenderPassScope scope,
        Vulkan3DPass pass, IReadOnlyList<NativeModel3DBatch> batches)
    {
        uint first = 0;
        foreach (NativeModel3DBatch batch in batches)
        {
            // Cutout silhouettes need a material-aware shadow shader; do not cast an incorrect solid shadow.
            if (!batch.Material.AlphaMask && !batch.Material.AlphaBlend && batch.Material.Transmission == 0)
            {
                pass.Draw(command, scope, vertices!, (uint)batch.Vertices.Length, model: true, first: first);
            }
            first += (uint)batch.Vertices.Length;
        }
    }

    internal DescriptorSetLayout DescriptorLayout => layout;

    internal void BindMaterial(VulkanCommandBufferLease command, AurelianVulkanGraphicsPipeline selected,
        ModelMaterial material)
    {
        DescriptorSet set = surfaces[material].Set;
        plant.Vk.CmdBindDescriptorSets(command.CommandBuffer, PipelineBindPoint.Graphics,
            selected.NativePipelineLayout, 0, 1, &set, 0, null);
    }

    private Surface GetSurface(ModelMaterial material)
    {
        if (surfaces.TryGetValue(material, out Surface? found)) return found;
        material.Validate();
        if (!surfaceOnly && !transparent && !refractive && (material.AlphaBlend || material.SubsurfaceStrength > 0 || material.Transmission > 0))
            throw new NotSupportedException("Blend and subsurface materials require the shared surface renderer.");
        var (images, filters) = GetChannels(material);
        var bindings = new Vulkan3DFrameBindings(plant, allocator, layout, uniformBytes,
            (uint)(resourceCount / 2), frames);
        try
        {
            foreach (DescriptorSet set in bindings.Sets)
            {
                for (uint index = 0; index < images.Length; index++)
                {
                    Vulkan3DPass.WriteImage(plant, set, 1 + index * 2, images[index], filters[index]);
                }
                if (!surfaceOnly && !transparent)
                {
                    Vulkan3DPass.WriteImage(plant, set, 11, shadowMap, shadowSampler);
                }
            }
            var surface = new Surface(bindings);
            surfaces.Add(material, surface);
            return surface;
        }
        catch
        {
            bindings.Dispose();
            throw;
        }
    }

    internal (AurelianVulkanTexture[] Images, Sampler[] Samplers) GetChannels(ModelMaterial material)
    {
        material.Validate();
        ModelTextureBinding?[] channels = material.Textures().ToArray();
        var images = new AurelianVulkanTexture[5];
        var filters = new Sampler[5];
        for (int index = 0; index < channels.Length; index++)
        {
            ModelTextureBinding? binding = channels[index];
            ModelTexture image = binding?.Texture ?? (index == 2 ? FlatNormal : White);
            bool srgb = index is 0 or 4;
            if (!textures.TryGetValue((image, srgb), out AurelianVulkanTexture? texture))
            {
                texture = VulkanNativeForwardTexturedRenderer.CreateTexture(plant, allocator, (uint)image.Width, (uint)image.Height,
                    VulkanTextureUsage.ShaderResource | VulkanTextureUsage.TransferDestination | VulkanTextureUsage.TransferSource, VulkanMemoryUsage.GpuOnly,
                    "static-model.texture", srgb ? VulkanTextureFormat.Rgba8Srgb : VulkanTextureFormat.Rgba8Unorm,
                    (uint)(1 + System.Numerics.BitOperations.Log2((uint)Math.Max(image.Width, image.Height))));
                var upload = uploader.Upload(new(texture, image.Rgba.ToArray(), "static-model.upload"));
                if (!upload.Success)
                {
                    texture.Dispose();
                    throw new InvalidOperationException(string.Join("; ", upload.Diagnostics.Select(item => item.Message)));
                }
                try
                {
                    VulkanTextureMipGenerator.Generate(plant, commands, fences, texture);
                    textures.Add((image, srgb), texture);
                }
                catch
                {
                    texture.Dispose();
                    throw;
                }
            }
            images[index] = texture;
            filters[index] = GetSampler(binding?.Sampler ?? DefaultSampler);
        }
        return (images, filters);
    }

    private Sampler GetSampler(ModelSampler definition)
    {
        if (samplers.TryGetValue(definition, out Sampler sampler)) return sampler;
        plant.Vk.GetPhysicalDeviceFeatures(plant.PhysicalDevice, out PhysicalDeviceFeatures features);
        plant.Vk.GetPhysicalDeviceProperties(plant.PhysicalDevice, out PhysicalDeviceProperties properties);
        bool anisotropic = features.SamplerAnisotropy && definition.LinearMin && definition.LinearMag;
        SamplerCreateInfo info = new()
        {
            SType = StructureType.SamplerCreateInfo,
            MinFilter = definition.LinearMin ? Filter.Linear : Filter.Nearest,
            MagFilter = definition.LinearMag ? Filter.Linear : Filter.Nearest,
            MipmapMode = definition.LinearMin ? SamplerMipmapMode.Linear : SamplerMipmapMode.Nearest,
            AddressModeU = Address(definition.WrapU),
            AddressModeV = Address(definition.WrapV),
            AddressModeW = SamplerAddressMode.Repeat,
            MaxLod = 13,
            AnisotropyEnable = anisotropic,
            MaxAnisotropy = anisotropic ? Math.Min(properties.Limits.MaxSamplerAnisotropy, 8) : 1,
        };
        Require(plant.Vk.CreateSampler(plant.Device, &info, null, out sampler) == Result.Success, "Model sampler creation failed.");
        samplers.Add(definition, sampler);
        return sampler;
    }

    private void TrimResources(IEnumerable<ModelMaterial> active)
    {
        var materials = active.ToHashSet();
        foreach (ModelMaterial key in surfaces.Keys.Where(key => !materials.Contains(key)).ToArray())
        {
            Surface surface = surfaces[key];
            if (frames is null)
            {
                surface.Bindings.Dispose();
            }
            else
            {
                frames.Retire(surface.Bindings);
            }
            surfaces.Remove(key);
        }
        var images = new HashSet<(ModelTexture Texture, bool Srgb)>();
        var filters = new HashSet<ModelSampler>();
        foreach (ModelMaterial material in materials)
        {
            ModelTextureBinding?[] channels = material.Textures().ToArray();
            for (int index = 0; index < channels.Length; index++)
            {
                ModelTextureBinding? binding = channels[index];
                images.Add((binding?.Texture ?? (index == 2 ? FlatNormal : White), index is 0 or 4));
                filters.Add(binding?.Sampler ?? DefaultSampler);
            }
        }
        foreach (var key in textures.Keys.Where(key => !images.Contains(key)).ToArray())
        {
            if (frames is null)
            {
                textures[key].Dispose();
            }
            else
            {
                frames.Retire(textures[key]);
            }
            textures.Remove(key);
        }
        foreach (ModelSampler key in samplers.Keys.Where(key => !filters.Contains(key)).ToArray())
        {
            Sampler stale = samplers[key];
            if (frames is null)
            {
                plant.Vk.DestroySampler(plant.Device, stale, null);
            }
            else
            {
                frames.Retire(() => plant.Vk.DestroySampler(plant.Device, stale, null));
            }
            samplers.Remove(key);
        }
    }

    private static SamplerAddressMode Address(TextureWrap wrap) => wrap switch
    {
        TextureWrap.Clamp => SamplerAddressMode.ClampToEdge,
        TextureWrap.Mirror => SamplerAddressMode.MirroredRepeat,
        _ => SamplerAddressMode.Repeat,
    };

    private static void Validate(CompiledGraphicsProgram program, bool transparent, bool refractive)
    {
        string[] fields = ["clipX", "clipY", "clipZ", "clipW", "eye", "baseColor", "factors", "emissiveAlpha", "flags", "light", "sun", "sky", "ground",
            "shadowX", "shadowY", "shadowZ", "shadowW", "shadowParameters"];
        if (program.PixelTargets.Count == 7)
        {
            fields[9] = "wind";
            fields[10] = "previousWind";
            fields[11] = "landscape";
            fields[12] = "subsurfaceProfile";
        }
        string[] inputs = ["float3", "float3", "float4", "float2", "float4"];
        bool temporal = program.VertexInputs.Count == 6;
        if (temporal)
        {
            fields = [.. fields, "previousX", "previousY", "previousZ", "previousW"];
            inputs = [.. inputs, "float3"];
        }
        if (program.PixelTargets.Count == 7) fields = [.. fields, "sheen", "anisotropy"];
        if (transparent || refractive)
        {
            fields = [.. fields, "cascadeMidX", "cascadeMidY", "cascadeMidZ", "cascadeMidW",
                "cascadeFarX", "cascadeFarY", "cascadeFarZ", "cascadeFarW", "cascadeEnds", "cascadeForward", "cascadeBias",
                "environmentParameters", "probePosition", "probeBounds", "fogParameters", "fogColor", "surfaceTexels",
                "spotAX", "spotAY", "spotAZ", "spotAW", "spotBX", "spotBY", "spotBZ", "spotBW", "volumeGrid", "volumeDepth"];
            if (refractive)
                fields = [.. fields, "refraction", "absorption", "inverseX", "inverseY", "inverseZ", "inverseW",
                    "waterProfile", "waterFoam", "waterDeep", "waterTime",
                    "waterPreviousX", "waterPreviousY", "waterPreviousZ", "waterPreviousW",
                    "waterReflectionX", "waterReflectionY", "waterReflectionZ", "waterReflectionW",
                    .. Enumerable.Range(0, 4).SelectMany(index => new[] { $"wave{index}", $"wave{index}Behavior" }),
                    .. Enumerable.Range(0, 8).SelectMany(index => new[] { $"impulse{index}", $"impulse{index}Behavior" })];
        }
        bool valid = program.Material is { Binding: 0, Set: 0 } material && material.Size == fields.Length * 16
            && (refractive ? program.PixelTargets.Count == 3 : transparent ? program.PixelTargets.Count == 2 : program.PixelTargets.Count is 1 or 2 or 7)
            && material.Fields.Select(item => item.Name).SequenceEqual(fields)
            && material.Fields.All(item => item.PhysicalType == "float4")
            && material.Fields.Select(item => item.Offset).SequenceEqual(Enumerable.Range(0, fields.Length).Select(index => index * 16))
            && program.VertexInputs.OrderBy(item => item.Location).Select(item => item.PhysicalType).SequenceEqual(inputs)
            && program.VertexInputs.Select(item => item.Location).Order().SequenceEqual(Enumerable.Range(0, inputs.Length))
            && program.Resources.Count == (refractive ? 34 : transparent ? 29 : program.PixelTargets.Count == 7 ? 11 : 13);
        foreach (CompiledGraphicsResource resource in program.Resources)
        {
            CompiledGraphicsResourceKind kind = CompiledGraphicsResourceKind.Sampler;
            if (resource.Binding == 0)
                kind = CompiledGraphicsResourceKind.UniformBuffer;
            else if (resource.Binding % 2 == 1)
                kind = CompiledGraphicsResourceKind.Texture2D;
            valid &= resource.Set == 0 && resource.Binding >= 0 && resource.Binding < program.Resources.Count && resource.Kind == kind;
            CompiledGraphicsStage[] visibility = resource.Binding is 0 or 33
                ? [CompiledGraphicsStage.Vertex, CompiledGraphicsStage.Fragment] : [CompiledGraphicsStage.Fragment];
            valid &= resource.Visibility.Order().SequenceEqual(visibility.Order());
        }
        valid &= program.Resources.Select(item => item.Binding).Order().SequenceEqual(Enumerable.Range(0, program.Resources.Count));
        if (!valid)
        {
            string actualFields = string.Join(", ", program.Material?.Fields.Select(field => field.Name) ?? []);
            string actualResources = string.Join(", ", program.Resources.Select(resource =>
                $"{resource.Binding}:{resource.Kind}:{string.Join('/', resource.Visibility)}"));
            string actualInputs = string.Join(", ", program.VertexInputs.Select(input => $"{input.Location}:{input.PhysicalType}"));
            throw new ArgumentException($"Model shader ABI mismatch: {program.Material?.Size} bytes; fields [{actualFields}]; "
                + $"inputs [{actualInputs}]; resources [{actualResources}]. Expected packed material uniforms and contiguous bindings.", nameof(program));
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        pipeline?.Dispose();
        if (environmentSampler.HasValue) plant.Vk.DestroySampler(plant.Device, environmentSampler.Value, null);
        foreach (Surface surface in surfaces.Values)
        {
            surface.Bindings.Dispose();
        }
        foreach (Sampler sampler in samplers.Values)
        {
            plant.Vk.DestroySampler(plant.Device, sampler, null);
        }
        foreach (AurelianVulkanTexture texture in textures.Values)
        {
            texture.Dispose();
        }
        foreach (var buffer in previousVertexFrames) buffer?.Dispose();
        foreach (var buffer in vertexFrames) buffer?.Dispose();
        if (layout.Handle != 0) plant.Vk.DestroyDescriptorSetLayout(plant.Device, layout, null);
        uploader.Dispose();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    internal static Vector4 PackSurfaceProfile(ModelMaterial material)
    {
        // A negative tag selects outer layers. Positive W carries the diffusion radius.
        float sheenWeight = material.Sheen?.Weight ?? 0;
        if (material.Clearcoat is { Active: true } coat)
        {
            return new(coat.Weight, coat.Roughness, sheenWeight, -coat.IndexOfRefraction);
        }
        if (sheenWeight > 0)
        {
            return new(0, 0, sheenWeight, -4);
        }
        return new(material.SubsurfaceColor * material.SubsurfaceStrength,
            material.SubsurfaceStrength > 0 ? material.SubsurfaceRadius : 0);
    }

    internal static Vector4 PackSheen(ModelMaterial material)
        => material.Sheen is { Active: true } sheen ? new(sheen.Color, sheen.Roughness) : Vector4.Zero;

    private static bool Finite(Vector4 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W);
}
