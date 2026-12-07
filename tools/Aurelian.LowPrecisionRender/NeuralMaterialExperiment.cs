using System.Text.Json;
using Aurelian.Graphics.Plants;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.Qualification;
using Aurelian.LowPrecisionRender;
using Aurelian.Shaders.Library;

internal static partial class RenderingNeuralTextureProof
{
    private const string MaterialFit = "splitfit2";
    private const string NeuralEntry = "TextureNeuralSampleMain";
    private const string BcEntry = "TextureBcnSampleMain";
    private const uint SweepWidth = 480;
    private const uint SweepHeight = 270;
    private const int SweepFrames = 24;

    private sealed record WeightExperimentLane(string Name, int WeightBytes, ulong InputAllocationBytes,
        Quality TexelQuality, double ShadedPsnr, Timing Dense, Timing Sparse, Timing Shaded);
    private sealed record CapturedLane(WeightExperimentLane Metrics, uint[] Dense, uint[] Shaded);
    private sealed record SweepFrame(int Frame, int AzimuthDegrees, double BcPsnr, double Fp16Psnr,
        double Fp8Psnr, double Fp8VsFp16Psnr);
    private sealed record SweepMetrics(double MinFp8VsFp16Psnr, double MaxPsnrLossFromFp16,
        double MaxFrameToFrameResidualRmsCodes, SweepFrame[] Frames);

    public static void RunLowPrecision(string output, string fixtures, string? material)
    {
        string[] names = material is null ? ["brick_wall_001", "wood_planks_dirt"] : [material];
        Directory.CreateDirectory(output);
        string evidence = Path.Combine(output, "evidence.json");
        File.WriteAllText(evidence, "{\"Completed\":false}");
        var init = VulkanPlantInitializer.CreatePlant(PlantId.Zero,
            new(EnableValidation: true, EnableCooperativeMatrices: true, ApplicationName: "Aurelian neural material precision"));
        using var plant = init.Plant ?? throw new InvalidOperationException(string.Join(Environment.NewLine,
            init.Diagnostics.Select(diagnostic => diagnostic.Message)));
        using var validation = new RenderingR0Validation(plant);
        Require(plant.Facts.CooperativeMatrixEnabled, plant.Facts.CooperativeMatrixDiagnostic);

        var shaders = new BuiltinComputeShaderCache();
        byte[] bc = shaders.Get("TextureBcnSample.v.ts");
        byte[] fp16 = shaders.Get("TextureNeuralSample.v.ts");
        byte[] fp8 = shaders.Get("TextureNeuralSample.E4M3");
        File.WriteAllBytes(Path.Combine(output, "bc7-bc5.spv"), bc);
        File.WriteAllBytes(Path.Combine(output, "fp16.spv"), fp16);
        File.WriteAllBytes(Path.Combine(output, "fp8-weights.spv"), fp8);

        var results = new List<object>();
        foreach (string name in names)
        {
            results.Add(CompareWeightPrecision(plant, Path.Combine(fixtures, name),
                Path.Combine(output, name), name, bc, fp16, fp8));
        }
        validation.RequireClean();
        File.WriteAllText(evidence, JsonSerializer.Serialize(new
        {
            Completed = true,
            Device = plant.Facts.PhysicalDeviceName,
            plant.Facts.CooperativeMatrixDiagnostic,
            Fit = MaterialFit,
            Fp8Arithmetic = "Two FP16-input cooperative matrix multiplies with FP32 accumulation. E4M3 is weight storage.",
            Timing = "Medians of 31 batches of 16 synchronized dispatches after eight warmup batches. Vulkan timestamps cover sampling, decoding, shading when enabled and output writes.",
            Motion = "24 azimuths around a 0.6-radius directional light circle at 480x270, with common UVs, camera, light elevation and exposure.",
            Materials = results,
        }, Json));
        Console.WriteLine("AURELIAN_NEURAL_MATERIAL_PRECISION_COMPLETED");
    }

    private static object CompareWeightPrecision(AurelianVulkanPlant plant, string fixture, string output, string name,
        byte[] bcShader, byte[] halfShader, byte[] packedShader)
    {
        Directory.CreateDirectory(output);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixture, "offline.json")));
        uint width = manifest.RootElement.GetProperty("Width").GetUInt32();
        uint height = manifest.RootElement.GetProperty("Height").GetUInt32();
        Require(manifest.RootElement.GetProperty("Candidates").TryGetProperty(MaterialFit, out _),
            $"{name} does not have the {MaterialFit} fitted material.");
        byte[] reference = File.ReadAllBytes(Path.Combine(fixture, "reference.raw"));
        var (referenceColor, referenceNormal) = ReferenceTextures(reference, width, height);
        var bcColor = ReadDds(fixture, "color-bc7");
        var normals = ReadDds(fixture, "normal-bc5");
        var scalar = ReadDds(fixture, MaterialFit + "-scalar");
        var coarse = ReadDds(fixture, MaterialFit + "-coarse");
        byte[] halfWeights = File.ReadAllBytes(Path.Combine(fixture, MaterialFit + "-weights.bin"));
        var weights = ScaledE4M3Weights.Quantize(halfWeights);
        File.WriteAllBytes(Path.Combine(output, "weights-e4m3.bin"), weights.Packed);
        int capacity = Math.Max(checked((int)(width * height)), (int)(ViewWidth * ViewHeight));

        using var sourceProbe = new VulkanTextureCodecProbe(plant, bcShader, BcEntry, capacity, referenceColor, referenceNormal);
        using var bcProbe = new VulkanTextureCodecProbe(plant, bcShader, BcEntry, capacity, bcColor, normals);
        using var halfProbe = new VulkanTextureCodecProbe(plant, halfShader, NeuralEntry, capacity, normals, scalar, halfWeights, coarse);
        using var expandedProbe = new VulkanTextureCodecProbe(plant, halfShader, NeuralEntry, capacity, normals, scalar, weights.ExpandedHalf, coarse);
        using var packedProbe = new VulkanTextureCodecProbe(plant, packedShader, NeuralEntry, capacity, normals, scalar, weights.Packed, coarse);

        uint[] referenceView = sourceProbe.Run(ViewWidth, ViewHeight, oblique: true, shade: true, capture: true).Samples!;
        Save(output, "reference", referenceView);
        CapturedLane bc = Measure(bcProbe, "bc7-bc5", 0);
        CapturedLane half = Measure(halfProbe, "fp16", halfWeights.Length);
        CapturedLane expanded = Measure(expandedProbe, "fp8-expanded", weights.ExpandedHalf.Length);
        CapturedLane packed = Measure(packedProbe, "fp8-weights", weights.Packed.Length);

        Require(SameMaterialChannels(expanded.Dense, packed.Dense) && expanded.Shaded.AsSpan().SequenceEqual(packed.Shaded),
            $"{name} packed E4M3 did not match the same weights pre-expanded to FP16.");
        Quality change = TextureQuality(MaterialChannels(half.Dense), packed.Dense);
        double shadedChange = ShadedQuality(half.Shaded, packed.Shaded);
        SweepMetrics motion = MeasureMovingLight(output, sourceProbe, bcProbe, halfProbe, packedProbe);
        Console.WriteLine($"{name}: shaded GPU BC {bc.Metrics.Shaded.MedianGpuMilliseconds:F3} ms, "
            + $"FP16 {half.Metrics.Shaded.MedianGpuMilliseconds:F3} ms, "
            + $"FP8 expanded {expanded.Metrics.Shaded.MedianGpuMilliseconds:F3} ms, "
            + $"FP8 packed {packed.Metrics.Shaded.MedianGpuMilliseconds:F3} ms; "
            + $"FP8 vs FP16 {shadedChange:F2} dB, max sweep loss vs reference {motion.MaxPsnrLossFromFp16:F2} dB");
        return new
        {
            Name = name,
            Width = width,
            Height = height,
            weights.Scales,
            weights.NonzeroHalfWeights,
            weights.RoundedToZero,
            weights.WeightRmse,
            weights.MaxWeightError,
            PackedMatchesExpandedExactly = true,
            Fp8VsFp16Texels = change,
            Fp8VsFp16ShadedPsnr = shadedChange,
            MovingLight = motion,
            Lanes = new[] { bc.Metrics, half.Metrics, expanded.Metrics, packed.Metrics },
        };

        CapturedLane Measure(VulkanTextureCodecProbe probe, string label, int weightBytes)
        {
            var dense = probe.Run(width, height, oblique: false, shade: false, capture: true, trials: Trials);
            var sparse = probe.Run(256, 144, oblique: true, shade: false, capture: false, trials: Trials);
            var shaded = probe.Run(ViewWidth, ViewHeight, oblique: true, shade: true, capture: true, trials: Trials);
            Save(output, label, shaded.Samples!);
            return new(new(label, weightBytes, probe.ResidentInputBytes, TextureQuality(reference, dense.Samples!),
                ShadedQuality(referenceView, shaded.Samples!), Timed(dense), Timed(sparse), Timed(shaded)),
                dense.Samples!, shaded.Samples!);
        }
    }

    private static SweepMetrics MeasureMovingLight(string output, VulkanTextureCodecProbe reference,
        VulkanTextureCodecProbe bc, VulkanTextureCodecProbe fp16, VulkanTextureCodecProbe fp8)
    {
        string sweep = Path.Combine(output, "moving-light");
        string bcPath = Directory.CreateDirectory(Path.Combine(sweep, "bc7-bc5")).FullName;
        string fp16Path = Directory.CreateDirectory(Path.Combine(sweep, "fp16")).FullName;
        string fp8Path = Directory.CreateDirectory(Path.Combine(sweep, "fp8-weights")).FullName;
        var frames = new SweepFrame[SweepFrames];
        int[] firstError = new int[SweepWidth * SweepHeight * 3];
        int[] previousError = new int[firstError.Length];
        int[] currentError = new int[firstError.Length];
        double maxChange = 0;
        for (int frame = 0; frame < frames.Length; frame++)
        {
            float angle = frame * (MathF.Tau / frames.Length);
            uint[] source = Capture(reference, angle);
            uint[] hardware = Capture(bc, angle);
            uint[] half = Capture(fp16, angle);
            uint[] packed = Capture(fp8, angle);
            string frameName = frame.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
            Save(bcPath, frameName, hardware, SweepWidth, SweepHeight);
            Save(fp16Path, frameName, half, SweepWidth, SweepHeight);
            Save(fp8Path, frameName, packed, SweepWidth, SweepHeight);
            frames[frame] = new(frame, frame * 360 / frames.Length, ShadedQuality(source, hardware),
                ShadedQuality(source, half), ShadedQuality(source, packed), ShadedQuality(half, packed));

            for (int index = 0; index < currentError.Length; index += 3)
            {
                for (int channel = 0; channel < 3; channel++)
                {
                    currentError[index + channel] = Channel(packed[index + 2], channel) - Channel(half[index + 2], channel);
                }
            }
            if (frame == 0)
            {
                currentError.CopyTo(firstError, 0);
            }
            else
            {
                maxChange = Math.Max(maxChange, ResidualChange(previousError, currentError));
            }
            (previousError, currentError) = (currentError, previousError);
        }
        maxChange = Math.Max(maxChange, ResidualChange(previousError, firstError));
        return new(frames.Min(frame => frame.Fp8VsFp16Psnr), frames.Max(frame => frame.Fp16Psnr - frame.Fp8Psnr),
            maxChange, frames);

        static uint[] Capture(VulkanTextureCodecProbe probe, float angle) =>
            probe.Run(SweepWidth, SweepHeight, oblique: true, shade: true, capture: true, trials: 1, lightAzimuth: angle).Samples!;
    }

    private static double ResidualChange(int[] a, int[] b)
    {
        double error = 0;
        for (int index = 0; index < a.Length; index++)
        {
            error += Squared(a[index] - b[index]);
        }
        return Math.Sqrt(error / a.Length);
    }

    private static byte[] MaterialChannels(uint[] samples)
    {
        byte[] bytes = new byte[samples.Length * 2];
        for (int index = 0; index < samples.Length; index += 3)
        {
            int output = index * 2;
            bytes[output] = (byte)Channel(samples[index], 0);
            bytes[output + 1] = (byte)Channel(samples[index], 1);
            bytes[output + 2] = (byte)Channel(samples[index], 2);
            bytes[output + 3] = (byte)Channel(samples[index + 1], 0);
            bytes[output + 4] = (byte)Channel(samples[index + 1], 1);
            bytes[output + 5] = (byte)Channel(samples[index], 3);
        }
        return bytes;
    }

    private static bool SameMaterialChannels(uint[] a, uint[] b)
    {
        for (int index = 0; index < a.Length; index += 3)
        {
            if (a[index] != b[index] || a[index + 1] != b[index + 1])
            {
                return false;
            }
        }
        return true;
    }
}
