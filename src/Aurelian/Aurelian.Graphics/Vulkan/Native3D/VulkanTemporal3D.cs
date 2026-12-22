using System.Numerics;
using Aurelian.Graphics.Vulkan.Commanding;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.NativeForwardTextured;
using Aurelian.Graphics.Vulkan.Resources.Allocation;
using Aurelian.Graphics.Vulkan.Resources.Buffers;
using Aurelian.Graphics.Vulkan.Resources.Textures;
using Aurelian.Graphics.Vulkan.Resources.Uploads;
using Aurelian.Graphics.Vulkan.Sync;
using Aurelian.Rendering.Contracts.Shaders;
using Silk.NET.Vulkan;

namespace Aurelian.Graphics.Vulkan.Native3D;

/// <summary>GPU-only color/depth history. Every resolve reads the other image, never its own output.</summary>
internal sealed class VulkanTemporal3D : IDisposable
{
    private readonly AurelianVulkanTexture[] history = new AurelianVulkanTexture[2];
    private readonly VulkanPostProcess3D[] passes = new VulkanPostProcess3D[2];
    private readonly uint width;
    private readonly uint height;
    private readonly uint renderWidth;
    private readonly uint renderHeight;
    private bool Scaled => renderWidth != width || renderHeight != height;
    private int writeIndex;
    private uint frame;
    private bool valid;
    private Vector2 jitter;
    private Vector2 previousJitter;
    private bool rasterJitter;
    private Matrix4x4 lastCamera;
    private uint stationaryFrames;
    public bool SupportsReflectionMask { get; }

    public VulkanTemporal3D(AurelianVulkanPlant plant, RawVulkanMemoryAllocator allocator,
        VulkanCommandBufferPool commands, VulkanFenceBundle fences, CompiledGraphicsProgram program, uint width, uint height,
        VulkanFrameInFlightSet? frames = null, uint? renderWidth = null, uint? renderHeight = null)
    {
        this.width = width;
        this.height = height;
        this.renderWidth = renderWidth ?? width;
        this.renderHeight = renderHeight ?? height;
        SupportsReflectionMask = program.Resources.Any(resource => resource.Binding == 7);
        try
        {
            using var uploader = new VulkanTextureUploader(plant, allocator, commands, fences);
            for (int index = 0; index < 2; index++)
            {
                history[index] = VulkanNativeForwardTexturedRenderer.CreateTexture(plant, allocator, width, height,
                    VulkanTextureUsage.ColorAttachment | VulkanTextureUsage.ShaderResource | VulkanTextureUsage.TransferDestination,
                    VulkanMemoryUsage.GpuOnly, "temporal.history", VulkanTextureFormat.Rgba32Float);
                // Even a rejected first-frame sample must reference a defined image layout.
                var upload = uploader.Upload(new(history[index], new byte[checked((int)(width * height * 16))], "temporal.initialize"));
                if (!upload.Success) throw new InvalidOperationException(string.Join("; ", upload.Diagnostics.Select(item => item.Message)));
                passes[index] = new(plant, allocator, program, history[index], SupportsReflectionMask ? 4 : 3, Filter.Nearest, frames: frames);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Reset()
    {
        valid = false;
        frame = 0;
        stationaryFrames = 0;
    }

    public Matrix4x4 Begin(Matrix4x4 logicalCamera, bool jitterEnabled = true)
    {
        stationaryFrames = valid && logicalCamera == lastCamera ? stationaryFrames + 1 : 0;
        lastCamera = logicalCamera;
        previousJitter = jitter;
        uint sample = frame % (Scaled ? 32u : 8u) + 1;
        rasterJitter = jitterEnabled;
        jitter = rasterJitter ? new(Halton(sample, 2) - .5f, Halton(sample, 3) - .5f) : Vector2.Zero;
        return Jitter(logicalCamera, jitter, renderWidth, renderHeight);
    }

    public AurelianVulkanTexture Resolve(VulkanCommandBufferLease command, AurelianVulkanBuffer triangle,
        AurelianVulkanTexture current, AurelianVulkanTexture motion, float historyWeight,
        AurelianVulkanTexture? reflection = null, bool accumulate = true, bool staticCoverage = false,
        bool animated = false)
    {
        var pass = passes[writeIndex];
        Vector2 sampleJitter = accumulate ? jitter : Vector2.Zero;
        Vector2 delta = accumulate ? previousJitter - jitter : Vector2.Zero;
        // Native TAA, jittered temporal upscale, spatial upscale, unjittered temporal upscale.
        float mode = 0;
        if (Scaled)
        {
            mode = rasterJitter ? 1 : 3;
            if (!accumulate) mode = 2;
        }
        else if (staticCoverage)
        {
            // With a fixed camera and wind (-3) the shader can still integrate
            // unchanged regions, but must reproject moving leaves and blades.
            mode = -1;
            if (stationaryFrames > 0)
            {
                mode = animated ? -3 : -2;
                historyWeight = Math.Min(historyWeight, stationaryFrames / (stationaryFrames + 1f));
            }
        }
        pass.Configure([1f / renderWidth, 1f / renderHeight, valid && accumulate ? 1 : 0, Math.Min(frame / (frame + 1f), historyWeight),
            delta.X / renderWidth, delta.Y / renderHeight, 1f / width, 1f / height,
            sampleJitter.X / renderWidth, sampleJitter.Y / renderHeight, reflection is null ? 0 : 1, mode],
            [current, motion, history[1 - writeIndex], .. SupportsReflectionMask ? new[] { reflection ?? motion } : []]);
        pass.Record(command, triangle);
        var result = history[writeIndex];
        writeIndex = 1 - writeIndex;
        valid = accumulate;
        frame = accumulate ? frame + 1 : 0;
        return result;
    }

    internal static Matrix4x4 Jitter(Matrix4x4 camera, Vector2 pixels, uint width, uint height, VulkanFrameInFlightSet? frames = null)
    {
        // Row-vector System.Numerics: add jitter * clip.w to clip.x and clip.y.
        float x = 2 * pixels.X / width;
        float y = 2 * pixels.Y / height;
        camera.M11 += x * camera.M14;
        camera.M21 += x * camera.M24;
        camera.M31 += x * camera.M34;
        camera.M41 += x * camera.M44;
        camera.M12 += y * camera.M14;
        camera.M22 += y * camera.M24;
        camera.M32 += y * camera.M34;
        camera.M42 += y * camera.M44;
        return camera;
    }

    private static float Halton(uint index, uint radix)
    {
        float value = 0;
        float fraction = 1;
        for (uint remaining = index; remaining > 0; remaining /= radix)
        {
            fraction /= radix;
            value += fraction * (remaining % radix);
        }
        return value;
    }

    public void Dispose()
    {
        foreach (var pass in passes) pass?.Dispose();
        foreach (var texture in history) texture?.Dispose();
    }
}
