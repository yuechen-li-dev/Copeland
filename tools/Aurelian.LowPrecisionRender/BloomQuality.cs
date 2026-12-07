namespace Aurelian.LowPrecisionRender;

using Aurelian.Graphics.Vulkan.Device;
using Silk.NET.Vulkan;

internal static class BloomQuality
{
    public static float[] GaussianTaps()
    {
        const float sigma = 4;
        float[] taps = new float[17];
        for (int tap = 0; tap < taps.Length; ++tap)
        {
            float distance = tap - 8;
            taps[tap] = MathF.Exp(-0.5f * distance * distance / (sigma * sigma));
        }
        float sum = taps.Sum();
        for (int tap = 0; tap < taps.Length; ++tap)
        {
            taps[tap] /= sum;
        }
        return taps;
    }

    public static uint[] BuildKernel(float[] taps)
    {
        const int matrixOffset = 32;
        uint[] data = new uint[matrixOffset + 32 * 16 / 2];
        for (int tap = 0; tap < taps.Length; ++tap)
        {
            data[tap] = BitConverter.SingleToUInt32Bits(taps[tap]);
        }
        for (int sample = 0; sample < 32; ++sample)
        {
            for (int destination = 0; destination < 16; ++destination)
            {
                int tap = sample - destination;
                if (tap >= 0 && tap < taps.Length)
                {
                    int index = sample * 16 + destination;
                    uint fp16 = BitConverter.HalfToUInt16Bits((Half)taps[tap]);
                    data[matrixOffset + index / 2] |= fp16 << ((index % 2) * 16);
                }
            }
        }
        return data;
    }

    public static unsafe byte[] BuildVectorKernel(AurelianVulkanPlant plant, float[] taps, int bits)
    {
        ushort[] rowMajor = new ushort[16 * 32];
        float weightScale = bits == 8 ? 16 : 1;
        for (int destination = 0; destination < 16; ++destination)
        {
            for (int tap = 0; tap < taps.Length; ++tap)
            {
                rowMajor[destination * 32 + destination + tap] = BitConverter.HalfToUInt16Bits((Half)(taps[tap] * weightScale));
            }
        }
        var convert = (delegate* unmanaged<Silk.NET.Vulkan.Device, ConvertCooperativeVectorMatrixInfoNV*, Result>)
            (nint)plant.Vk.GetDeviceProcAddr(plant.Device, "vkConvertCooperativeVectorMatrixNV");
        GpuExperiment.Require(convert != null, "Cooperative vector layout conversion unavailable.");
        nuint size = 0;
        var request = new ConvertCooperativeVectorMatrixInfoNV
        {
            SType = (StructureType)1000491004,
            SrcSize = 16 * 32 * sizeof(ushort),
            PDstSize = &size,
            SrcComponentType = (ComponentTypeKHR)0,
            DstComponentType = (ComponentTypeKHR)(bits == 8 ? 1000491002 : 0),
            NumRows = 16,
            NumColumns = 32,
            SrcLayout = (CooperativeVectorMatrixLayoutNV)0,
            SrcStride = 32 * sizeof(ushort),
            DstLayout = (CooperativeVectorMatrixLayoutNV)2,
        };
        Result result = convert(plant.Device, &request);
        GpuExperiment.Require(result == Result.Success && size > 0, $"Cooperative vector kernel sizing failed: {result}.");
        byte[] bytes = new byte[size];
        fixed (ushort* source = rowMajor)
        fixed (byte* destination = bytes)
        {
            request.SrcData.HostAddress = source;
            request.DstData.HostAddress = destination;
            result = convert(plant.Device, &request);
            GpuExperiment.Require(result == Result.Success, $"Cooperative vector kernel conversion failed: {result}.");
        }
        return bytes;
    }

    public static double CheckReference(float[] hdr, float[] reference, float[] taps, int width, int height)
    {
        float[] horizontal = new float[hdr.Length];
        int plane = width * height;
        float peak = 0;
        float peakBrightPass = 0;
        for (int channel = 0; channel < 3; ++channel)
        {
            int channelBase = channel * plane;
            for (int y = 0; y < height; ++y)
            {
                int row = channelBase + y * width;
                for (int x = 0; x < width; ++x)
                {
                    float sum = 0;
                    peakBrightPass = Math.Max(peakBrightPass, hdr[row + x] - 0.5f);
                    for (int tap = 0; tap < taps.Length; ++tap)
                    {
                        float value = Math.Max(0, hdr[row + Math.Clamp(x + tap - 8, 0, width - 1)] - 0.5f);
                        sum = MathF.FusedMultiplyAdd(value, taps[tap], sum);
                    }
                    horizontal[row + x] = sum;
                }
            }
            for (int y = 0; y < height; ++y)
            {
                for (int x = 0; x < width; ++x)
                {
                    float sum = 0;
                    for (int tap = 0; tap < taps.Length; ++tap)
                    {
                        int row = Math.Clamp(y + tap - 8, 0, height - 1);
                        sum = MathF.FusedMultiplyAdd(horizontal[channelBase + row * width + x], taps[tap], sum);
                    }
                    peak = Math.Max(peak, Math.Abs(sum - reference[channelBase + y * width + x]));
                }
            }
        }
        GpuExperiment.Require(peak <= 0.00001f, $"FP32 bloom CPU/GPU mismatch: {peak}.");
        GpuExperiment.Require(peakBrightPass is > 1 and <= 12,
            $"The scene's brightest bloom input ({peakBrightPass}) falls outside the witness range.");
        return peak;
    }

    public static Metrics Measure(float[] reference, float[] candidate, byte[] referenceImage, byte[] image)
    {
        double energy = 0;
        double error = 0;
        double peak = 0;
        int[] histogram = new int[256];
        int activePixels = 0;
        int plane = reference.Length / 3;
        int peakCode = 0;
        for (int pixel = 0; pixel < plane; ++pixel)
        {
            double strength = 0;
            int codeError = 0;
            for (int channel = 0; channel < 3; ++channel)
            {
                int index = channel * plane + pixel;
                double r = reference[index];
                double difference = (double)candidate[index] - r;
                energy += r * r;
                error += difference * difference;
                peak = Math.Max(peak, Math.Abs(difference));
                strength = Math.Max(strength, r);
                codeError = Math.Max(codeError, Math.Abs(image[4 * pixel + channel] - referenceImage[4 * pixel + channel]));
            }
            peakCode = Math.Max(peakCode, codeError);
            if (strength >= 0.02)
            {
                ++histogram[codeError];
                ++activePixels;
            }
        }
        GpuExperiment.Require(double.IsFinite(peak) && activePixels > 0, "The bloom result is invalid.");
        int cumulative = 0;
        int p95 = 0;
        while (cumulative + histogram[p95] < Math.Ceiling(activePixels * 0.95))
        {
            cumulative += histogram[p95];
            ++p95;
        }
        return new(Math.Sqrt(error / energy), peak, activePixels, p95, peakCode);
    }

    public sealed record Metrics(double RelativeHdrRmse, double MaxHdrError,
        int BloomActivePixels, int P95ActiveSrgbCodeError, int MaxSrgbCodeError);
}
