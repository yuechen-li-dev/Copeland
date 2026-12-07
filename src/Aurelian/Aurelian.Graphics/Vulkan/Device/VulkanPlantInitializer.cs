using System.Runtime.InteropServices;
using Aurelian.Graphics.Plants;
using Aurelian.Graphics.Vulkan.Diagnostics;
using Silk.NET.Core;
using Silk.NET.Core.Contexts;
using Silk.NET.Core.Native;
using Silk.NET.Maths;
using Silk.NET.Vulkan;
using Silk.NET.Vulkan.Extensions.KHR;
using Silk.NET.Windowing;

namespace Aurelian.Graphics.Vulkan.Device;

public static unsafe partial class VulkanPlantInitializer
{
    private const string ValidationLayerName = "VK_LAYER_KHRONOS_validation";
    private const string DebugUtilsExtensionName = "VK_EXT_debug_utils";

    public static VulkanInitResult CreatePlant(
        PlantId plantId,
        VulkanPlantOptions? options = null)
    {
        options ??= new VulkanPlantOptions();
        List<VulkanInitDiagnostic> diagnostics = [];
        Vk? vk = null;
        Instance instance = default;
        Silk.NET.Vulkan.Device device = default;

        var observe = options.StartupPhaseCompleted;
        long phaseStart = observe is null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
        void RecordPhase(string name)
        {
            if (observe is null)
            {
                return;
            }
            observe(name, System.Diagnostics.Stopwatch.GetElapsedTime(phaseStart).TotalMilliseconds);
            phaseStart = System.Diagnostics.Stopwatch.GetTimestamp();
        }

        try
        {
            vk = Vk.GetApi();

            IReadOnlyList<string> availableLayers = EnumerateInstanceLayers(vk);
            IReadOnlyList<string> availableInstanceExtensions = EnumerateInstanceExtensions(vk);
            List<string> enabledLayers = [];
            List<string> enabledInstanceExtensions = [];

            if (options.EnablePresentation)
            {
                IReadOnlyList<string>? requiredSurfaceExtensions = options.RequiredPresentationInstanceExtensions;
                string? presentationExtensionError = null;
                if (requiredSurfaceExtensions is null || requiredSurfaceExtensions.Count == 0)
                {
                    requiredSurfaceExtensions = TryGetRequiredPresentationInstanceExtensions(out presentationExtensionError);
                }

                if (requiredSurfaceExtensions is null)
                {
                    vk.Dispose();
                    return ResultWith(
                        VulkanInitStatus.Unavailable,
                        diagnostics,
                        VulkanInitDiagnosticCodes.PresentationSurfaceExtensionsUnavailable,
                        VulkanInitDiagnosticSeverity.Error,
                        $"Vulkan presentation was requested, but Silk.NET.Windowing could not report required surface extensions: {presentationExtensionError}",
                        plantId);
                }

                foreach (string requiredExtension in requiredSurfaceExtensions.Distinct(StringComparer.Ordinal))
                {
                    if (!availableInstanceExtensions.Contains(requiredExtension, StringComparer.Ordinal))
                    {
                        vk.Dispose();
                        return ResultWith(
                            VulkanInitStatus.Rejected,
                            diagnostics,
                            VulkanInitDiagnosticCodes.RequiredExtensionMissing,
                            VulkanInitDiagnosticSeverity.Error,
                            $"Vulkan presentation requires instance extension '{requiredExtension}', but it is not available.",
                            plantId);
                    }

                    enabledInstanceExtensions.Add(requiredExtension);
                }
            }

            if (options.EnableValidation)
            {
                if (availableLayers.Contains(ValidationLayerName, StringComparer.Ordinal))
                {
                    enabledLayers.Add(ValidationLayerName);
                }
                else
                {
                    diagnostics.Add(new VulkanInitDiagnostic(
                        VulkanInitDiagnosticCodes.ValidationLayerUnavailable,
                        VulkanInitDiagnosticSeverity.Warning,
                        "Vulkan validation was requested, but VK_LAYER_KHRONOS_validation is not available.",
                        plantId));
                }

                if (availableInstanceExtensions.Contains(DebugUtilsExtensionName, StringComparer.Ordinal))
                {
                    enabledInstanceExtensions.Add(DebugUtilsExtensionName);
                }
                else
                {
                    diagnostics.Add(new VulkanInitDiagnostic(
                        VulkanInitDiagnosticCodes.DebugUtilsUnavailable,
                        VulkanInitDiagnosticSeverity.Warning,
                        "Vulkan debug utils extension is not available; no debug utils extension was enabled.",
                        plantId));
                }
            }

            RecordPhase("vulkan-loader-and-instance-discovery");
            Result instanceResult = CreateInstance(vk, options, enabledLayers, enabledInstanceExtensions, out instance);
            if (instanceResult != Result.Success)
            {
                vk.Dispose();
                return ResultWith(
                    VulkanInitStatus.Unavailable,
                    diagnostics,
                    VulkanInitDiagnosticCodes.InstanceCreationFailed,
                    VulkanInitDiagnosticSeverity.Error,
                    $"Vulkan instance creation failed with result {instanceResult}.",
                    plantId);
            }

            RecordPhase("vulkan-instance");
            var physicalDevices = EnumeratePhysicalDevices(vk, instance);
            if (physicalDevices.Count == 0)
            {
                vk.DestroyInstance(instance, (AllocationCallbacks*)null);
                vk.Dispose();
                return ResultWith(
                    VulkanInitStatus.Unavailable,
                    diagnostics,
                    VulkanInitDiagnosticCodes.NoPhysicalDevices,
                    VulkanInitDiagnosticSeverity.Error,
                    "No Vulkan physical devices were reported by the Vulkan runtime.",
                    plantId);
            }

            SelectedPhysicalDevice? selected = SelectPhysicalDevice(vk, physicalDevices, options.RequireTimelineSemaphores);
            if (selected is null)
            {
                vk.DestroyInstance(instance, (AllocationCallbacks*)null);
                vk.Dispose();
                return ResultWith(
                    VulkanInitStatus.Rejected,
                    diagnostics,
                    VulkanInitDiagnosticCodes.NoSuitableQueueFamily,
                    VulkanInitDiagnosticSeverity.Error,
                    "No Vulkan physical device has a queue family supporting graphics, compute, and transfer with the required features.",
                    plantId);
            }

            if (options.RequireTimelineSemaphores && !selected.TimelineSemaphores)
            {
                vk.DestroyInstance(instance, (AllocationCallbacks*)null);
                vk.Dispose();
                return ResultWith(
                    VulkanInitStatus.Rejected,
                    diagnostics,
                    VulkanInitDiagnosticCodes.TimelineSemaphoreUnsupported,
                    VulkanInitDiagnosticSeverity.Error,
                    "The selected Vulkan physical device does not support timeline semaphores.",
                    plantId);
            }

            List<string> enabledDeviceExtensions = [];
            if (options.EnableCalibratedTimestamps && IsDeviceExtensionAvailable(vk, selected.PhysicalDevice, "VK_EXT_calibrated_timestamps"))
            {
                enabledDeviceExtensions.Add("VK_EXT_calibrated_timestamps");
            }
            string cooperativeDiagnostic = "NotRequested";
            bool cooperativeEnabled = options.EnableCooperativeMatrices
                && QueryCooperativeMatrices(vk, instance, selected.PhysicalDevice, selected.ApiVersion, out cooperativeDiagnostic);
            if (cooperativeEnabled)
            {
                enabledDeviceExtensions.Add("VK_KHR_cooperative_matrix");
            }
            bool cooperativeVectorEnabled = options.EnableCooperativeVectorsNv
                && QueryCooperativeVectorsNv(vk, selected.PhysicalDevice, selected.ApiVersion);
            if (cooperativeVectorEnabled)
            {
                enabledDeviceExtensions.Add(CooperativeVectorExtension);
            }
            if (options.EnableRayQueries)
            {
                string[] required = ["VK_KHR_acceleration_structure", "VK_KHR_ray_query", "VK_KHR_deferred_host_operations"];
                if (selected.ApiVersion < Vk.Version13 || required.Any(extension =>
                    !IsDeviceExtensionAvailable(vk, selected.PhysicalDevice, extension)) || !QueryRayQueries(vk, selected.PhysicalDevice))
                {
                    vk.DestroyInstance(instance, (AllocationCallbacks*)null);
                    vk.Dispose();
                    return ResultWith(VulkanInitStatus.Unavailable, diagnostics,
                        VulkanInitDiagnosticCodes.RequiredExtensionMissing, VulkanInitDiagnosticSeverity.Error,
                        "Optional hardware ray queries require Vulkan 1.3, buffer device address, acceleration structure and ray query features.", plantId);
                }
                enabledDeviceExtensions.AddRange(required);
            }
            if (options.EnablePresentation)
            {
                if (!IsDeviceExtensionAvailable(vk, selected.PhysicalDevice, KhrSwapchain.ExtensionName))
                {
                    vk.DestroyInstance(instance, (AllocationCallbacks*)null);
                    vk.Dispose();
                    return ResultWith(
                        VulkanInitStatus.Rejected,
                        diagnostics,
                        VulkanInitDiagnosticCodes.RequiredExtensionMissing,
                        VulkanInitDiagnosticSeverity.Error,
                        $"Vulkan presentation requires device extension '{KhrSwapchain.ExtensionName}', but it is not available on the selected physical device.",
                        plantId);
                }

                enabledDeviceExtensions.Add(KhrSwapchain.ExtensionName);
            }

            uint createdQueueCount = Math.Min(2u, QueueCount(vk, selected));
            bool synchronization2 = QuerySynchronization2(vk, selected);
            RecordPhase("vulkan-device-selection-and-features");
            Result deviceResult = CreateLogicalDevice(vk, selected, options, enabledDeviceExtensions, cooperativeEnabled, cooperativeVectorEnabled,
                createdQueueCount, synchronization2, out device);
            if (deviceResult != Result.Success)
            {
                vk.DestroyInstance(instance, (AllocationCallbacks*)null);
                vk.Dispose();
                return ResultWith(
                    VulkanInitStatus.Rejected,
                    diagnostics,
                    VulkanInitDiagnosticCodes.DeviceCreationFailed,
                    VulkanInitDiagnosticSeverity.Error,
                    $"Vulkan logical device creation failed with result {deviceResult}.",
                    plantId);
            }

            RecordPhase("vulkan-logical-device");
            Queue queue = vk.GetDeviceQueue(device, selected.QueueFamilyIndex, queueIndex: 0);
            PlantContext context = new(
                plantId,
                PlantKind.Vulkan,
                GpuCapabilityTier.VulkanM0,
                selected.DeviceName,
                IsPresentationPlant: options.EnablePresentation);
            VulkanPlantFacts facts = new(
                plantId,
                selected.DeviceName,
                selected.DeviceType.ToString(),
                selected.ApiVersion,
                selected.DriverVersion,
                selected.VendorId,
                selected.DeviceId,
                selected.QueueFamilyIndex,
                selected.TimelineSemaphores,
                enabledInstanceExtensions.ToArray(),
                enabledDeviceExtensions.ToArray(),
                enabledLayers.ToArray())
            {
                CooperativeMatrixEnabled = cooperativeEnabled,
                CooperativeMatrixDiagnostic = cooperativeDiagnostic,
                Synchronization2Enabled = synchronization2,
                CreatedQueueCount = createdQueueCount,
                IndirectDrawingEnabled = QueryIndirectDrawing(vk, selected),
                BindlessMaterialsEnabled = QueryBindlessMaterials(vk, selected),
                VisibilityBufferEnabled = QueryVisibilityBuffer(vk, selected),
                HierarchicalZEnabled = QueryHierarchicalZ(vk, selected),
            };

            diagnostics.Add(new VulkanInitDiagnostic(
                VulkanInitDiagnosticCodes.DeviceSelected,
                VulkanInitDiagnosticSeverity.Info,
                $"Selected Vulkan physical device '{selected.DeviceName}' with queue family {selected.QueueFamilyIndex}.",
                plantId));

            var plant = new AurelianVulkanPlant(vk, instance, selected.PhysicalDevice, device, queue, selected.QueueFamilyIndex, context, facts)
            {
                ComputeQueue = createdQueueCount > 1 ? vk.GetDeviceQueue(device, selected.QueueFamilyIndex, 1) : null,
            };
            RecordPhase("vulkan-queue-and-capabilities");
            return new VulkanInitResult(VulkanInitStatus.Created, plant, facts, diagnostics);
        }
        catch (Exception ex) when (IsLoaderUnavailableException(ex))
        {
            device = DestroyDeviceIfNeeded(vk, device);
            DestroyInstanceIfNeeded(vk, instance);
            vk?.Dispose();
            return ResultWith(
                VulkanInitStatus.Unavailable,
                diagnostics,
                VulkanInitDiagnosticCodes.VulkanLoaderUnavailable,
                VulkanInitDiagnosticSeverity.Error,
                $"Vulkan loader or runtime is unavailable: {ex.GetType().Name}: {ex.Message}",
                plantId);
        }
        catch (Exception ex)
        {
            device = DestroyDeviceIfNeeded(vk, device);
            DestroyInstanceIfNeeded(vk, instance);
            vk?.Dispose();
            return ResultWith(
                VulkanInitStatus.Failed,
                diagnostics,
                VulkanInitDiagnosticCodes.DeviceCreationFailed,
                VulkanInitDiagnosticSeverity.Error,
                $"Unexpected Vulkan initialization failure: {ex.GetType().Name}: {ex.Message}",
                plantId);
        }
    }

    private static Result CreateInstance(
        Vk vk,
        VulkanPlantOptions options,
        IReadOnlyList<string> enabledLayers,
        IReadOnlyList<string> enabledExtensions,
        out Instance instance)
    {
        using var appName = SilkMarshal.StringToMemory(options.ApplicationName, NativeStringEncoding.UTF8);
        using var engineName = SilkMarshal.StringToMemory(options.EngineName, NativeStringEncoding.UTF8);
        using var layerNames = SilkMarshal.StringArrayToMemory(enabledLayers, NativeStringEncoding.UTF8);
        using var extensionNames = SilkMarshal.StringArrayToMemory(enabledExtensions, NativeStringEncoding.UTF8);

        ApplicationInfo applicationInfo = new()
        {
            SType = StructureType.ApplicationInfo,
            PApplicationName = (byte*)appName.Handle,
            ApplicationVersion = 1,
            PEngineName = (byte*)engineName.Handle,
            EngineVersion = 1,
            ApiVersion = GetRequestedApiVersion(vk),
        };

        InstanceCreateInfo createInfo = new()
        {
            SType = StructureType.InstanceCreateInfo,
            PApplicationInfo = &applicationInfo,
            EnabledLayerCount = (uint)enabledLayers.Count,
            PpEnabledLayerNames = (byte**)layerNames.Handle,
            EnabledExtensionCount = (uint)enabledExtensions.Count,
            PpEnabledExtensionNames = (byte**)extensionNames.Handle,
        };

        return vk.CreateInstance(&createInfo, null, out instance);
    }

    private static uint GetRequestedApiVersion(Vk vk)
    {
        try
        {
            uint supportedVersion = Vk.Version10;
            return vk.EnumerateInstanceVersion(ref supportedVersion) == Result.Success && supportedVersion < Vk.Version13
                ? supportedVersion
                : Vk.Version13;
        }
        catch (EntryPointNotFoundException)
        {
            return Vk.Version10;
        }
    }

    private static Result CreateLogicalDevice(
        Vk vk,
        SelectedPhysicalDevice selected,
        VulkanPlantOptions options,
        IReadOnlyList<string> enabledDeviceExtensions,
        bool cooperativeEnabled,
        bool cooperativeVectorEnabled,
        uint queueCount,
        bool synchronization2,
        out Silk.NET.Vulkan.Device device)
    {
        float* priorities = stackalloc float[2] { 1, 1 };
        DeviceQueueCreateInfo queueCreateInfo = new()
        {
            SType = StructureType.DeviceQueueCreateInfo,
            QueueFamilyIndex = selected.QueueFamilyIndex,
            QueueCount = queueCount,
            PQueuePriorities = priorities,
        };

        PhysicalDeviceTimelineSemaphoreFeatures timelineFeatures = new()
        {
            SType = StructureType.PhysicalDeviceTimelineSemaphoreFeatures,
            TimelineSemaphore = options.RequireTimelineSemaphores && selected.TimelineSemaphores,
        };
        PhysicalDeviceRayQueryFeaturesKHR rayFeatures = new()
        {
            SType = StructureType.PhysicalDeviceRayQueryFeaturesKhr,
            RayQuery = true,
        };
        PhysicalDeviceAccelerationStructureFeaturesKHR accelerationFeatures = new()
        {
            SType = StructureType.PhysicalDeviceAccelerationStructureFeaturesKhr,
            AccelerationStructure = true,
            PNext = &rayFeatures,
        };
        PhysicalDeviceCooperativeMatrixFeaturesKHR cooperativeFeatures = new()
        {
            SType = StructureType.PhysicalDeviceCooperativeMatrixFeaturesKhr,
            CooperativeMatrix = cooperativeEnabled,
        };
        PhysicalDeviceSubgroupSizeControlFeatures subgroupFeatures = new()
        {
            SType = StructureType.PhysicalDeviceSubgroupSizeControlFeatures,
            ComputeFullSubgroups = cooperativeEnabled,
        };
        var vectorFeatures = new PhysicalDeviceCooperativeVectorFeaturesNV
        {
            SType = CooperativeVectorFeaturesType,
            CooperativeVector = cooperativeVectorEnabled,
        };
        void* featureChain = options.EnableRayQueries ? &accelerationFeatures : null;
        PhysicalDeviceVulkan12Features supported12 = new() { SType = StructureType.PhysicalDeviceVulkan12Features };
        PhysicalDeviceVulkan11Features supported11 = new() { SType = StructureType.PhysicalDeviceVulkan11Features, PNext = &supported12 };
        PhysicalDeviceFeatures2 supported2 = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &supported11 };
        if (selected.ApiVersion >= Vk.Version12) vk.GetPhysicalDeviceFeatures2(selected.PhysicalDevice, &supported2);
        PhysicalDeviceVulkan12Features features12 = new()
        {
            SType = StructureType.PhysicalDeviceVulkan12Features,
            DrawIndirectCount = supported12.DrawIndirectCount,
            TimelineSemaphore = options.RequireTimelineSemaphores && selected.TimelineSemaphores,
            BufferDeviceAddress = options.EnableRayQueries,
            ShaderFloat16 = cooperativeEnabled || cooperativeVectorEnabled,
            VulkanMemoryModel = cooperativeEnabled || cooperativeVectorEnabled,
            ShaderSampledImageArrayNonUniformIndexing = supported12.ShaderSampledImageArrayNonUniformIndexing,
        };
        PhysicalDeviceSynchronization2Features syncFeatures = new()
        {
            SType = StructureType.PhysicalDeviceSynchronization2Features,
            Synchronization2 = synchronization2,
        };
        if (synchronization2)
        {
            syncFeatures.PNext = featureChain;
            featureChain = &syncFeatures;
        }
        if (cooperativeEnabled)
        {
            cooperativeFeatures.PNext = featureChain;
            subgroupFeatures.PNext = &cooperativeFeatures;
            featureChain = &subgroupFeatures;
        }
        if (cooperativeVectorEnabled)
        {
            vectorFeatures.PNext = featureChain;
            featureChain = &vectorFeatures;
        }
        if (selected.ApiVersion >= Vk.Version12)
        {
            features12.PNext = featureChain;
            featureChain = &features12;
        }
        else if (options.RequireTimelineSemaphores)
        {
            timelineFeatures.PNext = featureChain;
            featureChain = &timelineFeatures;
        }
        PhysicalDeviceVulkan11Features features11 = new()
        {
            SType = StructureType.PhysicalDeviceVulkan11Features,
            ShaderDrawParameters = supported11.ShaderDrawParameters,
            PNext = featureChain,
        };
        if (selected.ApiVersion >= Vk.Version12) featureChain = &features11;

        using var extensionNames = SilkMarshal.StringArrayToMemory(enabledDeviceExtensions, NativeStringEncoding.UTF8);
        vk.GetPhysicalDeviceFeatures(selected.PhysicalDevice, out PhysicalDeviceFeatures supportedFeatures);
        PhysicalDeviceFeatures enabledFeatures = new()
        {
            SamplerAnisotropy = supportedFeatures.SamplerAnisotropy,
            TextureCompressionBC = supportedFeatures.TextureCompressionBC,
            MultiDrawIndirect = supportedFeatures.MultiDrawIndirect,
            DrawIndirectFirstInstance = supportedFeatures.DrawIndirectFirstInstance,
            GeometryShader = supportedFeatures.GeometryShader,
        };
        DeviceCreateInfo createInfo = new()
        {
            SType = StructureType.DeviceCreateInfo,
            PEnabledFeatures = &enabledFeatures,
            PNext = featureChain,
            QueueCreateInfoCount = 1,
            PQueueCreateInfos = &queueCreateInfo,
            EnabledExtensionCount = (uint)enabledDeviceExtensions.Count,
            PpEnabledExtensionNames = enabledDeviceExtensions.Count == 0 ? null : (byte**)extensionNames.Handle,
        };

        return vk.CreateDevice(selected.PhysicalDevice, &createInfo, null, out device);
    }

    private static bool QueryHierarchicalZ(Vk vk, SelectedPhysicalDevice selected)
    {
        if (!QueryVisibilityBuffer(vk, selected) || !QueryIndirectDrawing(vk, selected)) return false;
        vk.GetPhysicalDeviceProperties(selected.PhysicalDevice, out PhysicalDeviceProperties properties);
        vk.GetPhysicalDeviceFormatProperties(selected.PhysicalDevice, Format.D32Sfloat, out FormatProperties format);
        return properties.Limits.MaxPerStageDescriptorStorageBuffers >= 8
            && properties.Limits.MaxDescriptorSetStorageBuffers >= 8
            && (format.OptimalTilingFeatures & FormatFeatureFlags.TransferSrcBit) != 0;
    }

    private static bool QueryVisibilityBuffer(Vk vk, SelectedPhysicalDevice selected)
    {
        if (!QueryBindlessMaterials(vk, selected)) return false;
        PhysicalDeviceVulkan11Features features11 = new() { SType = StructureType.PhysicalDeviceVulkan11Features };
        PhysicalDeviceFeatures2 features = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &features11 };
        vk.GetPhysicalDeviceFeatures2(selected.PhysicalDevice, &features);
        vk.GetPhysicalDeviceProperties(selected.PhysicalDevice, out PhysicalDeviceProperties properties);
        vk.GetPhysicalDeviceFormatProperties(selected.PhysicalDevice, Format.R32G32Uint, out FormatProperties format);
        const FormatFeatureFlags required = FormatFeatureFlags.ColorAttachmentBit | FormatFeatureFlags.SampledImageBit;
        return features11.ShaderDrawParameters && features.Features.GeometryShader
            && properties.Limits.MaxPerStageDescriptorSampledImages >= 4097
            && properties.Limits.MaxDescriptorSetSampledImages >= 4097
            && properties.Limits.MaxPerStageDescriptorStorageBuffers >= 6
            && properties.Limits.MaxDescriptorSetStorageBuffers >= 6
            && properties.Limits.MaxPerStageResources >= 4168
            && (format.OptimalTilingFeatures & required) == required;
    }

    private static bool QueryBindlessMaterials(Vk vk, SelectedPhysicalDevice selected)
    {
        if (selected.ApiVersion < Vk.Version12) return false;
        PhysicalDeviceVulkan12Features features12 = new() { SType = StructureType.PhysicalDeviceVulkan12Features };
        PhysicalDeviceFeatures2 features = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &features12 };
        vk.GetPhysicalDeviceFeatures2(selected.PhysicalDevice, &features);
        vk.GetPhysicalDeviceProperties(selected.PhysicalDevice, out PhysicalDeviceProperties properties);
        return features12.ShaderSampledImageArrayNonUniformIndexing
            && properties.Limits.MaxPerStageDescriptorSampledImages >= 4096
            && properties.Limits.MaxDescriptorSetSampledImages >= 4096
            && properties.Limits.MaxPerStageDescriptorSamplers >= 64
            && properties.Limits.MaxDescriptorSetSamplers >= 64
            && properties.Limits.MaxPerStageResources >= 4163;
    }

    private static bool QueryIndirectDrawing(Vk vk, SelectedPhysicalDevice selected)
    {
        if (selected.ApiVersion < Vk.Version12) return false;
        PhysicalDeviceVulkan12Features features12 = new() { SType = StructureType.PhysicalDeviceVulkan12Features };
        PhysicalDeviceFeatures2 features = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &features12 };
        vk.GetPhysicalDeviceFeatures2(selected.PhysicalDevice, &features);
        return features12.DrawIndirectCount && features.Features.MultiDrawIndirect && features.Features.DrawIndirectFirstInstance;
    }

    private static uint QueueCount(Vk vk, SelectedPhysicalDevice selected)
    {
        uint count = 0;
        vk.GetPhysicalDeviceQueueFamilyProperties(selected.PhysicalDevice, &count, null);
        var families = new QueueFamilyProperties[count];
        fixed (QueueFamilyProperties* pointer = families)
        {
            vk.GetPhysicalDeviceQueueFamilyProperties(selected.PhysicalDevice, &count, pointer);
        }
        return families[selected.QueueFamilyIndex].QueueCount;
    }

    private static bool QuerySynchronization2(Vk vk, SelectedPhysicalDevice selected)
    {
        if (selected.ApiVersion < Vk.Version13) return false;
        PhysicalDeviceSynchronization2Features sync = new() { SType = StructureType.PhysicalDeviceSynchronization2Features };
        PhysicalDeviceFeatures2 features = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &sync };
        vk.GetPhysicalDeviceFeatures2(selected.PhysicalDevice, &features);
        return sync.Synchronization2;
    }

    private static bool QueryRayQueries(Vk vk, PhysicalDevice physicalDevice)
    {
        PhysicalDeviceRayQueryFeaturesKHR ray = new() { SType = StructureType.PhysicalDeviceRayQueryFeaturesKhr };
        PhysicalDeviceAccelerationStructureFeaturesKHR acceleration = new()
        {
            SType = StructureType.PhysicalDeviceAccelerationStructureFeaturesKhr,
            PNext = &ray,
        };
        PhysicalDeviceBufferDeviceAddressFeatures address = new()
        {
            SType = StructureType.PhysicalDeviceBufferDeviceAddressFeatures,
            PNext = &acceleration,
        };
        PhysicalDeviceFeatures2 features = new() { SType = StructureType.PhysicalDeviceFeatures2, PNext = &address };
        vk.GetPhysicalDeviceFeatures2(physicalDevice, &features);
        return address.BufferDeviceAddress && acceleration.AccelerationStructure && ray.RayQuery;
    }


    private static IReadOnlyList<string>? TryGetRequiredPresentationInstanceExtensions(out string? error)
    {
        error = null;

        try
        {
            WindowOptions windowOptions = WindowOptions.DefaultVulkan;
            windowOptions.IsVisible = false;
            windowOptions.Size = new Vector2D<int>(64, 64);
            using IWindow window = Window.Create(windowOptions);
            IVkSurface? surface = window.VkSurface;
            if (surface is null)
            {
                error = "Silk.NET window did not expose a Vulkan surface source.";
                return null;
            }

            uint count = 0;
            byte** extensions = surface.GetRequiredExtensions(out count);
            List<string> names = [];
            for (int i = 0; i < count; i++)
            {
                string? name = SilkMarshal.PtrToString((nint)extensions[i], NativeStringEncoding.UTF8);
                if (!string.IsNullOrWhiteSpace(name) && !names.Contains(name, StringComparer.Ordinal))
                {
                    names.Add(name);
                }
            }

            return names;
        }
        catch (Exception ex) when (IsWindowingUnavailableException(ex))
        {
            error = $"{ex.GetType().Name}: {ex.Message}";
            return null;
        }
    }

    private static bool IsDeviceExtensionAvailable(Vk vk, PhysicalDevice physicalDevice, string extensionName)
    {
        uint count = 0;
        Result result = vk.EnumerateDeviceExtensionProperties(physicalDevice, (byte*)null, ref count, (ExtensionProperties*)null);
        if (result != Result.Success || count == 0)
        {
            return false;
        }

        ExtensionProperties[] properties = new ExtensionProperties[count];
        fixed (ExtensionProperties* propertiesPointer = properties)
        {
            result = vk.EnumerateDeviceExtensionProperties(physicalDevice, (byte*)null, ref count, propertiesPointer);
        }

        return result == Result.Success && properties.Any(property => string.Equals(FixedString(property.ExtensionName), extensionName, StringComparison.Ordinal));
    }

    private static bool IsWindowingUnavailableException(Exception ex)
        => ex is PlatformNotSupportedException
            or DllNotFoundException
            or FileNotFoundException
            or EntryPointNotFoundException
            or BadImageFormatException
            or InvalidOperationException;

    private static IReadOnlyList<string> EnumerateInstanceLayers(Vk vk)
    {
        uint count = 0;
        Result result = vk.EnumerateInstanceLayerProperties(ref count, (LayerProperties*)null);
        if (result != Result.Success || count == 0)
        {
            return [];
        }

        LayerProperties[] properties = new LayerProperties[count];
        fixed (LayerProperties* propertiesPointer = properties)
        {
            result = vk.EnumerateInstanceLayerProperties(ref count, propertiesPointer);
        }

        if (result != Result.Success)
        {
            return [];
        }

        List<string> names = [];
        foreach (LayerProperties property in properties)
        {
            string name = FixedString(property.LayerName);
            if (name.Length > 0)
            {
                names.Add(name);
            }
        }

        return names;
    }

    private static IReadOnlyList<string> EnumerateInstanceExtensions(Vk vk)
    {
        uint count = 0;
        Result result = vk.EnumerateInstanceExtensionProperties((byte*)null, ref count, (ExtensionProperties*)null);
        if (result != Result.Success || count == 0)
        {
            return [];
        }

        ExtensionProperties[] properties = new ExtensionProperties[count];
        fixed (ExtensionProperties* propertiesPointer = properties)
        {
            result = vk.EnumerateInstanceExtensionProperties((byte*)null, ref count, propertiesPointer);
        }

        if (result != Result.Success)
        {
            return [];
        }

        List<string> names = [];
        foreach (ExtensionProperties property in properties)
        {
            string name = FixedString(property.ExtensionName);
            if (name.Length > 0)
            {
                names.Add(name);
            }
        }

        return names;
    }

    private static IReadOnlyList<PhysicalDevice> EnumeratePhysicalDevices(Vk vk, Instance instance)
    {
        uint count = 0;
        Result result = vk.EnumeratePhysicalDevices(instance, ref count, (PhysicalDevice*)null);
        if (result != Result.Success || count == 0)
        {
            return [];
        }

        PhysicalDevice[] devices = new PhysicalDevice[count];
        fixed (PhysicalDevice* devicesPointer = devices)
        {
            result = vk.EnumeratePhysicalDevices(instance, ref count, devicesPointer);
        }

        return result == Result.Success ? devices : [];
    }

    private static SelectedPhysicalDevice? SelectPhysicalDevice(
        Vk vk,
        IReadOnlyList<PhysicalDevice> physicalDevices,
        bool requireTimelineSemaphores)
    {
        List<SelectedPhysicalDevice> candidates = [];
        for (int deviceIndex = 0; deviceIndex < physicalDevices.Count; deviceIndex++)
        {
            PhysicalDevice physicalDevice = physicalDevices[deviceIndex];
            PhysicalDeviceProperties properties = vk.GetPhysicalDeviceProperties(physicalDevice);
            uint? queueFamilyIndex = SelectQueueFamily(vk, physicalDevice);
            if (queueFamilyIndex is null)
            {
                continue;
            }

            bool timelineSemaphores = properties.ApiVersion >= Vk.Version12 && QueryTimelineSemaphores(vk, physicalDevice);
            if (requireTimelineSemaphores && !timelineSemaphores)
            {
                continue;
            }

            candidates.Add(new SelectedPhysicalDevice(
                physicalDevice,
                FixedString(properties.DeviceName),
                properties.DeviceType,
                properties.ApiVersion,
                properties.DriverVersion,
                properties.VendorID,
                properties.DeviceID,
                queueFamilyIndex.Value,
                timelineSemaphores,
                ScoreDeviceType(properties.DeviceType),
                deviceIndex));
        }

        return candidates
            .OrderByDescending(candidate => candidate.TypeScore)
            .ThenBy(candidate => candidate.DeviceName, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.OriginalIndex)
            .FirstOrDefault();
    }

    private static uint? SelectQueueFamily(Vk vk, PhysicalDevice physicalDevice)
    {
        uint count = 0;
        vk.GetPhysicalDeviceQueueFamilyProperties(physicalDevice, ref count, (QueueFamilyProperties*)null);
        if (count == 0)
        {
            return null;
        }

        QueueFamilyProperties[] properties = new QueueFamilyProperties[count];
        fixed (QueueFamilyProperties* propertiesPointer = properties)
        {
            vk.GetPhysicalDeviceQueueFamilyProperties(physicalDevice, ref count, propertiesPointer);
        }

        for (uint index = 0; index < properties.Length; index++)
        {
            QueueFamilyProperties family = properties[index];
            QueueFlags requiredFlags = QueueFlags.GraphicsBit | QueueFlags.ComputeBit | QueueFlags.TransferBit;
            if (family.QueueCount > 0 && (family.QueueFlags & requiredFlags) == requiredFlags)
            {
                return index;
            }
        }

        return null;
    }

    private static bool QueryTimelineSemaphores(Vk vk, PhysicalDevice physicalDevice)
    {
        PhysicalDeviceTimelineSemaphoreFeatures timelineFeatures = new()
        {
            SType = StructureType.PhysicalDeviceTimelineSemaphoreFeatures,
        };
        PhysicalDeviceFeatures2 features = new()
        {
            SType = StructureType.PhysicalDeviceFeatures2,
            PNext = &timelineFeatures,
        };

        vk.GetPhysicalDeviceFeatures2(physicalDevice, &features);
        return timelineFeatures.TimelineSemaphore;
    }

    private static int ScoreDeviceType(PhysicalDeviceType type)
        => type switch
        {
            PhysicalDeviceType.DiscreteGpu => 3,
            PhysicalDeviceType.IntegratedGpu => 2,
            _ => 1,
        };

    private static VulkanInitResult ResultWith(
        VulkanInitStatus status,
        List<VulkanInitDiagnostic> diagnostics,
        string code,
        VulkanInitDiagnosticSeverity severity,
        string message,
        PlantId plantId)
    {
        diagnostics.Add(new VulkanInitDiagnostic(code, severity, message, plantId));
        return new VulkanInitResult(status, null, null, diagnostics);
    }

    private static bool IsLoaderUnavailableException(Exception ex)
        => ex is DllNotFoundException
            or FileNotFoundException
            or EntryPointNotFoundException
            or BadImageFormatException
            or InvalidOperationException;

    private static Silk.NET.Vulkan.Device DestroyDeviceIfNeeded(Vk? vk, Silk.NET.Vulkan.Device device)
    {
        if (vk is not null && device.Handle != 0)
        {
            vk.DestroyDevice(device, (AllocationCallbacks*)null);
        }

        return default;
    }

    private static void DestroyInstanceIfNeeded(Vk? vk, Instance instance)
    {
        if (vk is not null && instance.Handle != 0)
        {
            vk.DestroyInstance(instance, (AllocationCallbacks*)null);
        }
    }

    private static string FixedString(byte* start)
        => SilkMarshal.PtrToString((nint)start, NativeStringEncoding.UTF8) ?? string.Empty;

    private sealed record SelectedPhysicalDevice(
        PhysicalDevice PhysicalDevice,
        string DeviceName,
        PhysicalDeviceType DeviceType,
        uint ApiVersion,
        uint DriverVersion,
        uint VendorId,
        uint DeviceId,
        uint QueueFamilyIndex,
        bool TimelineSemaphores,
        int TypeScore,
        int OriginalIndex);
}
