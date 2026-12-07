using Aurelian.Graphics.Vulkan.Commanding;
using Aurelian.Graphics.Vulkan.Commanding.Submit;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Graphics.Vulkan.Resources.Allocation;
using Aurelian.Graphics.Vulkan.Resources.Buffers;
using Aurelian.Graphics.Vulkan.Sync;
using Silk.NET.Vulkan;

namespace Aurelian.LowPrecisionRender;

internal sealed unsafe class GpuExperiment(AurelianVulkanPlant plant, uint width, uint height) : IDisposable
{
    private static readonly string[] PassNames = ["scene", "extract", "horizontal", "vertical", "resolve"];
    private const uint DispatchBytes = 4 * sizeof(uint);
    private readonly List<Pipeline> pipelines = [];
    private Vk Vk => plant.Vk;
    private Silk.NET.Vulkan.Device Device => plant.Device;
    private DescriptorSetLayout setLayout;
    private DescriptorPool setPool;
    private PipelineLayout layout;

    public void Initialize(int passCount)
    {
        DescriptorSetLayoutBinding* bindings = stackalloc DescriptorSetLayoutBinding[3];
        for (uint index = 0; index < 3; ++index)
        {
            bindings[index] = new(index, DescriptorType.StorageBuffer, 1, ShaderStageFlags.ComputeBit);
        }
        var setInfo = new DescriptorSetLayoutCreateInfo
        {
            SType = StructureType.DescriptorSetLayoutCreateInfo,
            BindingCount = 3,
            PBindings = bindings,
        };
        Check(Vk.CreateDescriptorSetLayout(Device, &setInfo, null, out setLayout));

        var range = new PushConstantRange(ShaderStageFlags.ComputeBit, 0, DispatchBytes);
        DescriptorSetLayout descriptorLayout = setLayout;
        var layoutInfo = new PipelineLayoutCreateInfo
        {
            SType = StructureType.PipelineLayoutCreateInfo,
            SetLayoutCount = 1,
            PSetLayouts = &descriptorLayout,
            PushConstantRangeCount = 1,
            PPushConstantRanges = &range,
        };
        Check(Vk.CreatePipelineLayout(Device, &layoutInfo, null, out layout));

        var size = new DescriptorPoolSize(DescriptorType.StorageBuffer, (uint)passCount * 3);
        var poolInfo = new DescriptorPoolCreateInfo
        {
            SType = StructureType.DescriptorPoolCreateInfo,
            MaxSets = (uint)passCount,
            PoolSizeCount = 1,
            PPoolSizes = &size,
        };
        Check(Vk.CreateDescriptorPool(Device, &poolInfo, null, out setPool));
    }

    public Pipeline CreatePipeline(byte[] spirv, bool tensor = false)
    {
        ShaderModule module;
        fixed (byte* code = spirv)
        {
            var shaderInfo = new ShaderModuleCreateInfo
            {
                SType = StructureType.ShaderModuleCreateInfo,
                CodeSize = (nuint)spirv.Length,
                PCode = (uint*)code,
            };
            Check(Vk.CreateShaderModule(Device, &shaderInfo, null, out module));
        }
        try
        {
            byte* entry = stackalloc byte[] { (byte)'m', (byte)'a', (byte)'i', (byte)'n', 0 };
            var pipelineInfo = new ComputePipelineCreateInfo
            {
                SType = StructureType.ComputePipelineCreateInfo,
                Layout = layout,
                Stage = new()
                {
                    SType = StructureType.PipelineShaderStageCreateInfo,
                    Stage = ShaderStageFlags.ComputeBit,
                    Flags = tensor ? PipelineShaderStageCreateFlags.RequireFullSubgroupsBit : 0,
                    Module = module,
                    PName = entry,
                },
            };
            Check(Vk.CreateComputePipelines(Device, default, 1, &pipelineInfo, null, out Pipeline pipeline));
            pipelines.Add(pipeline);
            return pipeline;
        }
        finally
        {
            Vk.DestroyShaderModule(Device, module, null);
        }
    }

    public Dispatch CreateDispatch(Pipeline pipeline, uint x, uint y, uint z, uint axis,
        AurelianVulkanBuffer source, AurelianVulkanBuffer destination, AurelianVulkanBuffer extra)
    {
        DescriptorSetLayout descriptorLayout = setLayout;
        var allocation = new DescriptorSetAllocateInfo
        {
            SType = StructureType.DescriptorSetAllocateInfo,
            DescriptorPool = setPool,
            DescriptorSetCount = 1,
            PSetLayouts = &descriptorLayout,
        };
        Check(Vk.AllocateDescriptorSets(Device, &allocation, out DescriptorSet set));
        DescriptorBufferInfo* infos = stackalloc DescriptorBufferInfo[]
        {
            new(source.NativeBuffer, 0, source.SizeBytes),
            new(destination.NativeBuffer, 0, destination.SizeBytes),
            new(extra.NativeBuffer, 0, extra.SizeBytes),
        };
        WriteDescriptorSet* writes = stackalloc WriteDescriptorSet[3];
        for (uint index = 0; index < 3; ++index)
        {
            writes[index] = new()
            {
                SType = StructureType.WriteDescriptorSet,
                DstSet = set,
                DstBinding = index,
                DescriptorCount = 1,
                DescriptorType = DescriptorType.StorageBuffer,
                PBufferInfo = &infos[index],
            };
        }
        Vk.UpdateDescriptorSets(Device, 3, writes, 0, null);
        return new(pipeline, set, x, y, z, axis);
    }

    public double[] Execute(VulkanCommandBufferPool commands, VulkanCommandSubmitter submitter,
        Vulkan3DGpuTimings timings, Dispatch[] dispatches, int sequence)
    {
        var lease = commands.Rent(submitter.LastKnownCompletedFenceValue);
        Require(lease.Begin().Success, "Command begin failed.");
        CommandBuffer command = lease.CommandBuffer;
        timings.Reset(lease);
        Barrier(command, PipelineStageFlags.HostBit, PipelineStageFlags.ComputeShaderBit,
            AccessFlags.HostWriteBit, AccessFlags.ShaderReadBit);
        timings.BeginFrame(lease, sequence);
        uint* push = stackalloc uint[] { width, height, 0, 0 };
        for (uint pass = 0; pass < dispatches.Length; ++pass)
        {
            Dispatch dispatch = dispatches[pass];
            DescriptorSet set = dispatch.Set;
            push[2] = dispatch.Axis;
            Vk.CmdBindPipeline(command, PipelineBindPoint.Compute, dispatch.Pipeline);
            Vk.CmdBindDescriptorSets(command, PipelineBindPoint.Compute, layout, 0, 1, &set, 0, null);
            Vk.CmdPushConstants(command, layout, ShaderStageFlags.ComputeBit, 0, DispatchBytes, push);
            // Use the compute stage for the start marker so prior pass barriers gate it.
            timings.Mark(lease, pass * 2, PipelineStageFlags.ComputeShaderBit);
            Vk.CmdDispatch(command, dispatch.X, dispatch.Y, dispatch.Z);
            timings.Mark(lease, pass * 2 + 1);
            Barrier(command, PipelineStageFlags.ComputeShaderBit, PipelineStageFlags.ComputeShaderBit,
                AccessFlags.ShaderWriteBit, AccessFlags.ShaderReadBit | AccessFlags.ShaderWriteBit);
        }
        timings.EndFrame(lease);
        Require(lease.End().Success, "Command end failed.");
        var result = submitter.Submit(new(lease, DebugName: "low-precision-render"));
        Require(result.Success, string.Join(Environment.NewLine, result.Diagnostics.Select(item => item.Message)));
        var frame = timings.ReadCompletedFrame() ?? throw new InvalidOperationException("Vulkan timestamps unavailable.");
        var times = timings.Read().Select(pass => pass.Milliseconds).ToList();
        times.Add(frame.ElapsedMilliseconds);
        return times.ToArray();
    }

    public static Vulkan3DGpuTimings CreateTimings(AurelianVulkanPlant plant) => new(plant, PassNames);

    private void Barrier(CommandBuffer command, PipelineStageFlags before, PipelineStageFlags after,
        AccessFlags source, AccessFlags destination)
    {
        var memory = new MemoryBarrier
        {
            SType = StructureType.MemoryBarrier,
            SrcAccessMask = source,
            DstAccessMask = destination,
        };
        Vk.CmdPipelineBarrier(command, before, after, 0, 1, &memory, 0, null, 0, null);
    }

    public void Dispose()
    {
        Vk.DeviceWaitIdle(Device);
        foreach (Pipeline pipeline in pipelines)
        {
            Vk.DestroyPipeline(Device, pipeline, null);
        }
        Vk.DestroyDescriptorPool(Device, setPool, null);
        Vk.DestroyPipelineLayout(Device, layout, null);
        Vk.DestroyDescriptorSetLayout(Device, setLayout, null);
    }

    private static void Check(Result result) => Require(result == Result.Success, $"Vulkan failed with {result}.");

    public static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    public readonly record struct Dispatch(Pipeline Pipeline, DescriptorSet Set, uint X, uint Y, uint Z, uint Axis);
}
