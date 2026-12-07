using System.Runtime.InteropServices;
using Aurelian.Graphics.Vulkan.Device;
using Silk.NET.Vulkan;

namespace Aurelian.LowPrecisionRender;

internal sealed record PrecisionCapabilities(
    bool ShaderFloat8Ext,
    bool CooperativeMatrixFp8Tuple,
    bool CooperativeVectorNv,
    bool CooperativeVectorNvFp8Tuple,
    bool CooperativeVectorExt)
{
    public static unsafe PrecisionCapabilities Query(AurelianVulkanPlant plant)
    {
        uint count = 0;
        Check(plant.Vk.EnumerateDeviceExtensionProperties(plant.PhysicalDevice, (byte*)null, &count, null));
        var properties = new ExtensionProperties[count];
        var extensions = new HashSet<string>(StringComparer.Ordinal);
        fixed (ExtensionProperties* entries = properties)
        {
            Check(plant.Vk.EnumerateDeviceExtensionProperties(plant.PhysicalDevice, (byte*)null, &count, entries));
            for (int index = 0; index < count; ++index)
            {
                extensions.Add(Marshal.PtrToStringUTF8((nint)entries[index].ExtensionName)!);
            }
        }
        bool nvVector = extensions.Contains("VK_NV_cooperative_vector");
        return new(
            extensions.Contains("VK_EXT_shader_float8"),
            extensions.Contains("VK_KHR_cooperative_matrix") && MatrixHasFp8(plant),
            nvVector,
            nvVector && VectorHasFp8(plant),
            extensions.Contains("VK_EXT_cooperative_vector"));
    }

    private static unsafe bool MatrixHasFp8(AurelianVulkanPlant plant)
    {
        var query = (delegate* unmanaged<PhysicalDevice, uint*, CooperativeMatrixPropertiesKHR*, Result>)
            (nint)plant.Vk.GetInstanceProcAddr(plant.Instance, "vkGetPhysicalDeviceCooperativeMatrixPropertiesKHR");
        GpuExperiment.Require(query != null, "Cooperative matrix property query unavailable.");
        uint count = 0;
        Check(query(plant.PhysicalDevice, &count, null));
        var entries = new CooperativeMatrixPropertiesKHR[count];
        for (int index = 0; index < entries.Length; ++index)
        {
            entries[index].SType = StructureType.CooperativeMatrixPropertiesKhr;
        }
        fixed (CooperativeMatrixPropertiesKHR* data = entries)
        {
            Check(query(plant.PhysicalDevice, &count, data));
        }
        return entries.Take((int)count).Any(tuple => IsFp8(tuple.AType) && IsFp8(tuple.BType));
    }

    private static unsafe bool VectorHasFp8(AurelianVulkanPlant plant)
    {
        var query = (delegate* unmanaged<PhysicalDevice, uint*, CooperativeVectorPropertiesNV*, Result>)
            (nint)plant.Vk.GetInstanceProcAddr(plant.Instance, "vkGetPhysicalDeviceCooperativeVectorPropertiesNV");
        GpuExperiment.Require(query != null, "Cooperative vector property query unavailable.");
        uint count = 0;
        Check(query(plant.PhysicalDevice, &count, null));
        var entries = new CooperativeVectorPropertiesNV[count];
        for (int index = 0; index < entries.Length; ++index)
        {
            // VK_STRUCTURE_TYPE_COOPERATIVE_VECTOR_PROPERTIES_NV.
            entries[index].SType = (StructureType)1000491002;
        }
        fixed (CooperativeVectorPropertiesNV* data = entries)
        {
            Check(query(plant.PhysicalDevice, &count, data));
        }
        return entries.Take((int)count).Any(tuple =>
            (int)tuple.InputType == 0 && (int)tuple.ResultType == 0 &&
            (int)tuple.InputInterpretation == 1000491002 && (int)tuple.MatrixInterpretation == 1000491002);
    }

    // VK_COMPONENT_TYPE_FLOAT8_E4M3_EXT and VK_COMPONENT_TYPE_FLOAT8_E5M2_EXT.
    private static bool IsFp8(ComponentTypeKHR type) => (int)type is 1000491002 or 1000491003;

    private static void Check(Result result) =>
        GpuExperiment.Require(result == Result.Success, $"Vulkan capability inspection failed: {result}.");
}
