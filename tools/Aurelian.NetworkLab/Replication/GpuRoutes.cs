using System.Runtime.InteropServices;
using Aurelian.Graphics.Plants;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.RouterResearch;
using Aurelian.Shaders.Compute;
using Copeland.TS.Gpu;
using Copeland.TS.Gpu.VdMir;

namespace Aurelian.NetworkLab;

internal sealed class GpuRoutes : IDisposable
{
    private readonly AurelianVulkanPlant plant;
    private readonly RouterGpu kernel;
    private readonly byte[] input;
    private readonly uint[] routes;
    private readonly bool verify;

    public GpuRoutes(Trial trial, bool verify)
    {
        this.verify = verify;
        string path = Path.Combine(AppContext.BaseDirectory, "Replication", "RouteStarts.v.ts");
        var module = GpuComputeBinder.Compile(new([new GpuSourceFile("RouteStarts.v.ts", File.ReadAllText(path))]));
        if (!module.Success)
            throw new InvalidOperationException(string.Join(Environment.NewLine, module.Diagnostics.Select(d => d.Message)));
        var compiled = VdMirComputeBackend.Compile(module);
        if (!compiled.SpirvValidated)
            throw new InvalidOperationException(compiled.DxcOutput + compiled.SpirvValidationOutput);

        var tables = new uint[12 + trial.Players];
        tables[0] = (uint)trial.Players;
        tables[1] = (uint)trial.Entities;
        tables[2] = 20;
        for (int i = 0; i < 9; i++) tables[3 + i] = (uint)(65 + ReplicaWorld.Neighbors[i]);
        for (int i = 0; i < trial.Players; i++) tables[12 + i] = ReplicaWorld.SampleHash(i);
        input = new byte[(trial.Players + ReplicaWorld.Buckets * 2 + trial.Entities) * 4];
        routes = new uint[trial.Players * 18];

        var init = VulkanPlantInitializer.CreatePlant(PlantId.Zero,
            new(EnableValidation: verify, ApplicationName: "Aurelian replication routes"));
        if (!init.Success)
            throw new InvalidOperationException(string.Join(Environment.NewLine, init.Diagnostics.Select(d => d.Message)));
        plant = init.Plant!;
        try
        {
            if (verify && !plant.Facts.EnabledValidationLayers.Contains("VK_LAYER_KHRONOS_validation"))
                throw new InvalidOperationException("Route verification requires Vulkan validation");
            kernel = new RouterGpu(plant, input, tables, routes.Length, 1, compiled.Spirv);
            Console.WriteLine($"GPU route readback: {kernel.ReadbackMemoryFlags}");
        }
        catch
        {
            plant.Dispose();
            throw;
        }
    }

    public long Prepare(ReplicaWorld world)
    {
        world.CopyRouteInput(MemoryMarshal.Cast<byte, int>(input.AsSpan()));
        double micros = kernel.Execute(true, routes, reuseReadback: true);
        world.UseRoutes(routes, verify);
        return (long)(micros * Stopwatch.Frequency / 1e6);
    }

    public void Dispose()
    {
        kernel.Dispose();
        plant.Dispose();
    }
}
