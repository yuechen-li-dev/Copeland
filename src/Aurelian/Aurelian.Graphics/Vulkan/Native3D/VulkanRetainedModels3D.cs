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
using Aurelian.Graphics.Vulkan.Sync;
using Aurelian.Rendering.Contracts.Models;
using Aurelian.Rendering.Contracts.Shaders;
using Silk.NET.Vulkan;

namespace Aurelian.Graphics.Vulkan.Native3D;

public sealed record RetainedModel3DPrograms(CompiledGraphicsProgram Vertex, CompiledGraphicsProgram Shadow)
{
    public CompiledGraphicsProgram? CutoutShadow { get; init; }
    public ClusterVisibilityPrograms? Visibility { get; init; }
    public CompiledGraphicsProgram? Bindless { get; init; }
    public VisibilityBufferPrograms? VisibilityBuffer { get; init; }
    public HierarchicalZPrograms? HierarchicalZ { get; init; }
}

/// <summary>Indexed instanced geometry with the existing material fragment stage and shadow semantics.</summary>
internal sealed unsafe partial class VulkanRetainedModels3D : IDisposable
{
    private const int InstanceBytes = 144;
    private const int MaximumInstances = 65_536;
    private const ulong MaximumMeshBytes = 256 * 1024 * 1024;
    private readonly AurelianVulkanPlant plant;
    private readonly RawVulkanMemoryAllocator allocator;
    private readonly VulkanCommandBufferPool commands;
    private readonly VulkanFenceBundle fences;
    private readonly VulkanFrameInFlightSet frames;
    private readonly VulkanModel3DBatches materials;
    private readonly RetainedModel3DPrograms programs;
    private readonly AurelianVulkanGraphicsPipeline pipeline;
    private readonly Dictionary<NativeMesh3D, GpuMesh3D> meshes = new();
    private readonly Dictionary<Vulkan3DPass, AurelianVulkanGraphicsPipeline> shadows = new();
    private readonly Dictionary<Vulkan3DPass, AurelianVulkanGraphicsPipeline> cutoutPipelines = new();
    private readonly Dictionary<(Vulkan3DPass Pass, ModelMaterial Material), Vulkan3DFrameBindings> cutoutBindings = new();
    private DescriptorSetLayout cutoutLayout;
    private readonly AurelianVulkanBuffer?[] instances = new AurelianVulkanBuffer?[VulkanFrameInFlightSet.Count];
    private Dictionary<string, (NativeMesh3D Mesh, Matrix4x4 Transform)> previous = new(StringComparer.Ordinal);
    private readonly List<DrawGroup> groups = [];
    private Vector4[] words = [];
    private ulong residentBytes;
    private int uploadedMeshes;
    private long uploadedBytes;
    private NativeInstanceSet3D? resident;
    private int topologyAdmissions;
    private int motionReuses;
    private readonly bool[] residentSlots = new bool[VulkanFrameInFlightSet.Count];
    private readonly List<VulkanClusterVisibility3D> visibility = [];
    private VulkanClusterVisibility3D.Kernels? cullingKernels;
    private VulkanClusterVisibility3D.Kernels? hzbKernels;
    public bool HasVisibility => visibility.Count > 0;
    public bool SupportsWindShadows => programs.CutoutShadow is not null;
    public FoliageWind3D Wind { get; set; }

    private sealed record DrawGroup(GpuMesh3D Mesh, ModelMaterial Material, uint First, uint Count);

    public Native3DRetainedStatistics Statistics { get; private set; } = new(0, 0, 0, 0, 0, 0);
    public int TriangleCount { get; private set; }

    public VulkanRetainedModels3D(AurelianVulkanPlant plant, RawVulkanMemoryAllocator allocator,
        VulkanCommandBufferPool commands, VulkanFenceBundle fences, VulkanFrameInFlightSet frames,
        VulkanModel3DBatches materials, AurelianVulkanRenderPass pass,
        CompiledGraphicsProgram modelProgram, RetainedModel3DPrograms programs, uint width, uint height)
    {
        this.plant = plant;
        this.allocator = allocator;
        this.commands = commands;
        this.fences = fences;
        this.frames = frames;
        this.materials = materials;
        this.programs = programs;
        geometryPass = pass;
        visibilityWidth = width;
        visibilityHeight = height;
        if (modelProgram.PixelTargets.Count != 7 || modelProgram.Material?.Size != programs.Vertex.Material?.Size)
        {
            throw new ArgumentException("AUR-MESH-005: Retained models require the shared surface material ABI.");
        }
        var linked = new CompiledShaderProgram(CompiledShaderProgram.CurrentFormatVersion,
            [programs.Vertex.Shaders.Stages.Single(stage => stage.Stage == CompiledShaderStageKind.Vertex),
                modelProgram.Shaders.Stages.Single(stage => stage.Stage == CompiledShaderStageKind.Fragment)]);
        pipeline = CreatePipeline(pass, linked, materials.DescriptorLayout, shadow: false);
    }

    public void Prepare(NativeMesh3D mesh, bool streamed = false)
    {
        if (meshes.ContainsKey(mesh))
        {
            return;
        }
        ulong bytes = (ulong)mesh.Vertices.Length * 64 + (ulong)mesh.PackedIndices.Length * 4;
        if (bytes > MaximumMeshBytes - residentBytes)
        {
            throw new InvalidOperationException("AUR-MESH-006: Retained mesh residency exceeds the declared 256 MiB budget.");
        }
        var gpu = new GpuMesh3D(plant, allocator, commands, fences, mesh, mapped: streamed && bytes <= 256 * 1024);
        meshes.Add(mesh, gpu);
        residentBytes += bytes;
        uploadedMeshes++;
        uploadedBytes += (long)bytes;
    }

    public void Upload(IReadOnlyList<SceneInstance3D> source, bool resetHistory, bool useBindless = false,
        bool useVisibilityBuffer = false, bool useHierarchicalZ = false,
        NativeRasterAdmissionMode3D admissionMode = NativeRasterAdmissionMode3D.Automatic)
    {
        if (source.Count > MaximumInstances)
        {
            throw new InvalidOperationException("AUR-MESH-007: Retained draws exceed the declared 65536-instance frame budget.");
        }
        if (!Enum.IsDefined(admissionMode))
        {
            throw new ArgumentOutOfRangeException(nameof(admissionMode));
        }
        var nextResident = source as NativeInstanceSet3D;
        if (nextResident?.StreamData is not null && !useBindless && !useVisibilityBuffer
            && admissionMode == NativeRasterAdmissionMode3D.Automatic && programs.Visibility is not null
            && (streaming || CanCull()))
        {
            UploadStream(nextResident);
            return;
        }
        bool leavingStream = streaming;
        streaming = false;
        bool continuing = !leavingStream && admissionMode == NativeRasterAdmissionMode3D.Automatic
            && nextResident?.Continues(resident) == true
            && useBindless == BindlessActive && useVisibilityBuffer == VisibilityBufferActive;
        if (continuing)
        {
            resident = nextResident;
            Array.Clear(residentSlots);
            motionReuses++;
        }
        HierarchicalZActive = useHierarchicalZ;
        if (leavingStream || !ReferenceEquals(resident, source) || useBindless != BindlessActive || useVisibilityBuffer != VisibilityBufferActive)
        {
            topologyAdmissions++;
            RetireTopology();
            resident = source as NativeInstanceSet3D;
            Array.Clear(residentSlots);
            BindlessActive = useBindless;
            VisibilityBufferActive = useVisibilityBuffer;
            HierarchicalZActive = useHierarchicalZ;
        }
        if (resident is not null && residentSlots[frames.Slot])
        {
            Statistics = new(source.Count, BindlessActive ? bindlessRuns.Count : groups.Count, 0, 0, 0, residentBytes)
            {
                CpuVisitedInstances = 0,
                TopologyAdmissions = topologyAdmissions,
                MotionReuses = motionReuses,
                IndirectGroups = visibility.Count,
            };
            return;
        }
        // A replacement resident set is a static scene revision, not a continuing transform stream.
        if (resident is not null && !resident.HasMotion) resetHistory = true;
        groups.Clear();
        TriangleCount = 0;
        TrimMeshes(source.Select(instance => instance.Mesh).ToHashSet());
        if (words.Length < source.Count * 9)
        {
            words = new Vector4[source.Count * 9];
        }
        var next = new Dictionary<string, (NativeMesh3D, Matrix4x4)>(source.Count, StringComparer.Ordinal);
        int first = 0;
        foreach (var group in source.GroupBy(instance => (instance.Mesh, instance.Material)))
        {
            Prepare(group.Key.Mesh);
            int start = first;
            foreach (SceneInstance3D instance in group)
            {
                if (string.IsNullOrWhiteSpace(instance.Identity) || !next.TryAdd(instance.Identity, (instance.Mesh, instance.Transform)))
                {
                    throw new InvalidDataException("AUR-MESH-008: Instance identities must be nonempty and unique within a frame.");
                }
                Matrix4x4 world = instance.Transform;
                bool analytic = instance.Mesh.PrimitiveKind != AnalyticPrimitiveKind3D.Triangles;
                ValidateTransform(world, analytic);
                Matrix4x4 prior = world;
                if (!resetHistory)
                {
                    if (instance.PreviousTransform is { } authored)
                    {
                        ValidateTransform(authored, analytic);
                        prior = authored;
                    }
                    else if (previous.TryGetValue(instance.Identity, out var old) && ReferenceEquals(old.Mesh, instance.Mesh))
                    {
                        prior = old.Transform;
                    }
                }
                Matrix4x4.Invert(world, out var inverse);
                Store(words, first * 9, world);
                Store(words, first * 9 + 3, prior);
                Store(words, first * 9 + 6, Matrix4x4.Transpose(inverse));
                first++;
            }
            var gpu = meshes[group.Key.Mesh];
            groups.Add(new(gpu, group.Key.Material, (uint)start, (uint)(first - start)));
            TriangleCount = checked(TriangleCount + (int)gpu.IndexCount / 3 * (first - start));
        }
        TrimCutoutBindings();
        WriteTransforms(words, source.Count);
        previous = next;
        Statistics = new(source.Count, groups.Count, uploadedMeshes, uploadedBytes,
            (long)source.Count * InstanceBytes, residentBytes)
        {
            CpuVisitedInstances = source.Count,
            TopologyAdmissions = topologyAdmissions,
            MotionReuses = motionReuses,
        };
        uploadedMeshes = 0;
        uploadedBytes = 0;
        if (resident is not null)
        {
            if (continuing)
            {
                int packed = 0;
                for (int index = 0; index < bindlessRuns.Count; index++)
                {
                    var run = bindlessRuns[index];
                    bindlessRuns[index] = run with { Source = resident.PackedInstances.Slice(packed, (int)run.Draw.Count) };
                    packed += (int)run.Draw.Count;
                }
                var sources = BindlessActive ? bindlessRuns.Select(run => run.Source).ToArray() : resident.Groups.ToArray();
                for (int index = 0; index < visibility.Count; index++)
                {
                    visibility[index].UpdateInstances(sources[index]);
                }
            }
            if (BindlessActive && bindlessTable is null) PrepareBindless(resident);
            if (visibility.Count == 0 && programs.Visibility is not null && CanCull())
            {
                if (!BindlessActive && resident.Groups.Length > 128)
                    throw new InvalidDataException("AUR-VIS-003: Grouped GPU culling is limited to 128 groups; use bindless or direct resident drawing for larger material sets.");
                long candidates = resident.Groups.Sum(group => (long)group.Length
                    * (group[0].Mesh.LodRanges.Length > 1 ? 1 : (group[0].Mesh.Indices.Length + 383) / 384));
                if (candidates > 1_048_576)
                {
                    throw new InvalidDataException("AUR-VIS-003: Resident cluster candidates exceed the aggregate 1048576-command budget.");
                }
                var created = new List<VulkanClusterVisibility3D>();
                try
                {
                    uint firstInstance = 0;
                    var kernels = HierarchicalZPrepared
                        ? hzbKernels ??= new(plant, programs.Visibility, programs.HierarchicalZ!.Cull)
                        : cullingKernels ??= new(plant, programs.Visibility, null);
                    var cullingGroups = BindlessActive ? bindlessRuns.Select(run => run.Source) : resident.Groups;
                    foreach (var group in cullingGroups)
                    {
                        created.Add(new(plant, allocator, commands, fences, frames, kernels, group, firstInstance));
                        firstInstance += (uint)group.Length;
                    }
                    visibility.AddRange(created);
                }
                catch
                {
                    foreach (var group in created) group.Dispose();
                    throw;
                }
            }
            if (VisibilityBufferActive && visibilityBuffer is null) PrepareVisibilityBuffer();
            visibilityBuffer?.UpdateTransforms(words);
            residentSlots[frames.Slot] = true;
            Statistics = Statistics with { IndirectGroups = visibility.Count };
        }
    }

    public void RecordVisibility(VulkanCommandBufferLease command, Matrix4x4 clip, Vector3 eye, ClusterVisibilityMode mode,
        float lodPixelError)
    {
        foreach (var group in visibility)
        {
            group.ConfigureLod(visibilityWidth, visibilityHeight, lodPixelError);
            if (HierarchicalZActive) group.RecordHzb(command, clip, eye, mode, seed: true);
            else group.Record(command, clip, eye, mode);
        }
    }

    private bool CanCull()
    {
        plant.Vk.GetPhysicalDeviceProperties(plant.PhysicalDevice, out PhysicalDeviceProperties properties);
        return plant.Facts.IndirectDrawingEnabled && properties.Limits.MaxPerStageDescriptorStorageBuffers >= 8
            && properties.Limits.MaxDescriptorSetStorageBuffers >= 8;
    }

    public IReadOnlyList<ClusterVisibilityReadback> ReadVisibilityForQualification()
        => visibility.Select(group => group.ReadForQualification()).ToArray();

    public void Draw(VulkanCommandBufferLease command, VulkanRenderPassScope scope, AurelianVulkanFramebuffer framebuffer)
    {
        if (BindlessActive)
        {
            DrawBindless(command, scope, framebuffer);
            return;
        }
        for (int index = 0; index < groups.Count; index++)
        {
            DrawGroup group = groups[index];
            materials.BindMaterial(command, pipeline, group.Material);
            DrawGroupIndexed(command, scope, framebuffer, pipeline, group, HasVisibility ? visibility[index] : null);
        }
        Statistics = Statistics with { MaterialDescriptorBinds = groups.Count };
    }

    public void DrawShadows(VulkanCommandBufferLease command, VulkanRenderPassScope scope, Vulkan3DPass pass,
        Matrix4x4 camera)
    {
        if (groups.Count == 0)
        {
            return;
        }
        if (!shadows.TryGetValue(pass, out var shadow))
        {
            shadow = CreatePipeline(pass.Pass, programs.Shadow.Shaders, pass.DescriptorLayout, shadow: true);
            shadows.Add(pass, shadow);
        }
        DescriptorSet set = pass.Descriptor;
        plant.Vk.CmdBindDescriptorSets(command.CommandBuffer, PipelineBindPoint.Graphics,
            shadow.NativePipelineLayout, 0, 1, &set, 0, null);
        // Off-camera trees still cast onto the road. Test each light's own
        // frustum, never the camera's visible-instance list.
        ReadOnlySpan<Vector4> planes = streaming ? VulkanClusterVisibility3D.Planes(camera) : default;
        foreach (DrawGroup group in groups)
        {
            if (!group.Material.AlphaMask && group.Material.WindFlexibility == 0)
            {
                DrawGroupIndexed(command, scope, pass.Framebuffer, shadow, group, shadowPlanes: planes);
            }
        }
        if (programs.CutoutShadow is { } program)
        {
            DrawCutouts(command, scope, pass, camera, program, planes);
        }
    }

    private void DrawCutouts(VulkanCommandBufferLease command, VulkanRenderPassScope scope, Vulkan3DPass pass,
        Matrix4x4 camera, CompiledGraphicsProgram program, ReadOnlySpan<Vector4> planes)
    {
        // Each cascade and spot has a different clip transform in the same command buffer.
        Span<float> data = stackalloc float[24];
        Lighting3DUniforms.Rows(camera).CopyTo(data);
        foreach (var group in groups)
        {
            var material = group.Material;
            if (!material.AlphaMask && material.WindFlexibility == 0) continue;
            if (!cutoutPipelines.TryGetValue(pass, out var selected))
            {
                if (cutoutLayout.Handle == 0)
                {
                    cutoutLayout = VulkanNativeForwardTexturedRenderer.CreateDescriptorSetLayout(plant, program);
                }
                selected = CreatePipeline(pass.Pass, program.Shaders, cutoutLayout, shadow: true, cutout: true);
                cutoutPipelines.Add(pass, selected);
            }
            var key = (pass, material);
            if (!cutoutBindings.TryGetValue(key, out var bindings))
            {
                var (images, samplers) = materials.GetChannels(material);
                bindings = new Vulkan3DFrameBindings(plant, allocator, cutoutLayout, 96, 1, frames);
                cutoutBindings.Add(key, bindings);
                foreach (var descriptor in bindings.Sets)
                {
                    Vulkan3DPass.WriteImage(plant, descriptor, 1, images[0], samplers[0]);
                }
            }
            data[16] = material.BaseColor.W;
            data[17] = material.AlphaMask ? material.AlphaCutoff : 0;
            data[18] = material.DoubleSided ? 1 : 0;
            data[19] = material.WindLimit;
            Wind.Pack(data[20..], material);
            if (!bindings.Uniform.Write(MemoryMarshal.AsBytes(data)).Success)
            {
                throw new InvalidOperationException("Cutout shadow uniform upload failed.");
            }
            var set = bindings.Set;
            plant.Vk.CmdBindDescriptorSets(command.CommandBuffer, PipelineBindPoint.Graphics,
                selected.NativePipelineLayout, 0, 1, &set, 0, null);
            DrawGroupIndexed(command, scope, pass.Framebuffer, selected, group, shadowPlanes: planes);
        }
    }

    private void DrawGroupIndexed(VulkanCommandBufferLease command, VulkanRenderPassScope scope,
        AurelianVulkanFramebuffer framebuffer, AurelianVulkanGraphicsPipeline selected, DrawGroup group,
        VulkanClusterVisibility3D? indirect = null, ReadOnlySpan<Vector4> shadowPlanes = default)
    {
        uint first = group.First;
        uint count = group.Count;
        if (!shadowPlanes.IsEmpty)
        {
            (first, count) = NativeStaticStream3D.Prepared.ShadowRange(
                resident!.StreamData!.InstanceBounds, shadowPlanes, first, count);
            if (count == 0) return;
        }
        var result = new VulkanDrawCommandEncoder().DrawVertices(plant, command, scope,
            new(selected, group.Mesh.Vertices, group.Mesh.VertexCount, 0, VulkanViewportScissor.FromFramebuffer(framebuffer))
            {
                IndexBuffer = group.Mesh.Indices,
                IndexCount = group.Mesh.IndexCount,
                InstanceBuffer = instances[frames.Slot],
                InstanceCount = count,
                FirstInstance = first,
                IndirectArguments = indirect?.Arguments,
                IndirectCount = indirect?.Count,
                MaximumIndirectDraws = indirect?.MaximumDrawCount ?? 0,
            });
        if (!result.Success)
        {
            throw new InvalidOperationException(string.Join("; ", result.Diagnostics.Select(item => item.Message)));
        }
    }

    private AurelianVulkanGraphicsPipeline CreatePipeline(AurelianVulkanRenderPass pass, CompiledShaderProgram shader,
        DescriptorSetLayout layout, bool shadow, bool cutout = false)
    {
        var attributes = new List<VulkanVertexAttributeDescriptor> { new(0, 0, VulkanVertexAttributeFormat.Float3, 0) };
        if (cutout)
        {
            attributes.Add(new(2, 0, VulkanVertexAttributeFormat.Float4, 24));
            attributes.Add(new(3, 0, VulkanVertexAttributeFormat.Float2, 40));
        }
        else if (!shadow)
        {
            attributes.AddRange([new(1, 0, VulkanVertexAttributeFormat.Float3, 12),
                new(2, 0, VulkanVertexAttributeFormat.Float4, 24), new(3, 0, VulkanVertexAttributeFormat.Float2, 40),
                new(4, 0, VulkanVertexAttributeFormat.Float4, 48)]);
        }
        for (uint index = 0; index < (shadow ? 3 : 9); index++)
        {
            attributes.Add(new(5 + index, 1, VulkanVertexAttributeFormat.Float4, index * 16));
        }
        var descriptor = VulkanCompiledGraphicsPipelineDescriptorFactory.CreateDescriptor(shader,
            [new(0, 64), new(1, InstanceBytes) { PerInstance = true }], attributes,
            enableDepthTest: true, enableDepthWrite: true);
        if (!descriptor.Success)
        {
            throw new InvalidOperationException("AUR-MESH-010: Instanced pipeline declaration rejected.");
        }
        var created = VulkanGraphicsPipelineFactory.Create(plant, pass, descriptor.Descriptor!, [layout]);
        if (!created.Success)
        {
            throw new InvalidOperationException(string.Join("; ", created.Diagnostics.Select(item => item.Message)));
        }
        return created.Pipeline!;
    }

    private void RetireTopology()
    {
        foreach (var item in visibility) frames.Retire(item);
        visibility.Clear();
        if (visibilityBuffer is not null) frames.Retire(visibilityBuffer);
        visibilityBuffer = null;
        if (bindlessTable is not null) frames.Retire(bindlessTable);
        bindlessTable = null;
        bindlessRuns.Clear();
    }

    private void TrimMeshes(HashSet<NativeMesh3D> active)
    {
        foreach (var mesh in meshes.Keys.Where(mesh => !active.Contains(mesh)).ToArray())
        {
            GpuMesh3D gpu = meshes[mesh];
            residentBytes -= gpu.Bytes;
            meshes.Remove(mesh);
            frames.Retire(gpu);
        }
    }

    private void TrimCutoutBindings()
    {
        if (cutoutBindings.Count > 0)
        {
            var active = groups.Select(group => group.Material).ToHashSet();
            foreach (var key in cutoutBindings.Keys.Where(key => !active.Contains(key.Material)).ToArray())
            {
                frames.Retire(cutoutBindings[key]);
                cutoutBindings.Remove(key);
            }
        }
    }

    private void WriteTransforms(ReadOnlySpan<Vector4> packed, int count)
    {
        if (count > 0)
        {
            ulong bytes = (ulong)count * InstanceBytes;
            if (instances[frames.Slot] is not { } buffer || buffer.SizeBytes < bytes)
            {
                if (streaming)
                {
                    uint reserve = Math.Min((uint)(count + count / 2), MaximumInstances);
                    bytes = (ulong)BitOperations.RoundUpToPowerOf2(reserve) * InstanceBytes;
                }
                instances[frames.Slot]?.Dispose();
                instances[frames.Slot] = VulkanNativeForwardTexturedRenderer.CreateMappedBuffer(plant, allocator,
                    bytes, VulkanBufferUsage.Vertex, VulkanMemoryUsage.CpuToGpu, "retained.instances");
            }
            if (!instances[frames.Slot]!.Write(MemoryMarshal.AsBytes(packed[..(count * 9)])).Success)
            {
                throw new InvalidOperationException("AUR-MESH-009: Instance upload failed.");
            }
        }
    }

    internal static void Store(Span<Vector4> words, int offset, Matrix4x4 matrix)
    {
        words[offset] = new(matrix.M11, matrix.M21, matrix.M31, matrix.M41);
        words[offset + 1] = new(matrix.M12, matrix.M22, matrix.M32, matrix.M42);
        words[offset + 2] = new(matrix.M13, matrix.M23, matrix.M33, matrix.M43);
    }

    internal static void ValidateTransform(Matrix4x4 matrix, bool allowReflection = false)
    {
        // Validate in place. Packing a temporary float array per plant causes avoidable GC pressure.
        var values = MemoryMarshal.Cast<Matrix4x4, float>(MemoryMarshal.CreateReadOnlySpan(in matrix, 1));
        foreach (float value in values)
        {
            if (!float.IsFinite(value))
                throw new InvalidDataException("AUR-MESH-011: Instance transform contains a non-finite value.");
        }
        float determinant = matrix.GetDeterminant();
        if (matrix.M14 != 0 || matrix.M24 != 0
            || matrix.M34 != 0 || matrix.M44 != 1 || !Matrix4x4.Invert(matrix, out _)
            || !float.IsFinite(determinant) || determinant == 0 || !allowReflection && determinant < 0)
        {
            throw new InvalidDataException("AUR-MESH-011: Instances require finite invertible affine transforms; triangle transforms must preserve orientation.");
        }
    }

    public void Dispose()
    {
        visibilityBuffer?.Dispose();
        bindlessPipeline?.Dispose();
        bindlessTable?.Dispose();
        foreach (var item in visibility) item.Dispose();
        cullingKernels?.Dispose();
        hzbKernels?.Dispose();
        foreach (var item in shadows.Values) item.Dispose();
        foreach (var item in cutoutBindings.Values) item.Dispose();
        foreach (var item in cutoutPipelines.Values) item.Dispose();
        if (cutoutLayout.Handle != 0)
        {
            plant.Vk.DestroyDescriptorSetLayout(plant.Device, cutoutLayout, null);
        }
        foreach (var item in instances) item?.Dispose();
        foreach (var item in meshes.Values) item.Dispose();
        pipeline.Dispose();
    }
}
