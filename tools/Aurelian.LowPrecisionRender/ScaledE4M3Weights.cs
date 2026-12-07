using System.Buffers.Binary;
using Aurelian.Graphics.Vulkan.Qualification;

namespace Aurelian.LowPrecisionRender;

internal sealed record ScaledE4M3Weights(byte[] Packed, byte[] ExpandedHalf, float[] Scales,
    int NonzeroHalfWeights, int RoundedToZero, double WeightRmse, float MaxWeightError)
{
    private const int TileElements = 256;
    private const int TileBytes = sizeof(float) + TileElements;
    private static readonly float[] Magnitudes = Enumerable.Range(0, 127).Select(DecodeMagnitude).ToArray();

    public static ScaledE4M3Weights Quantize(byte[] half)
    {
        GpuExperiment.Require(half.Length == VulkanTextureCodecProbe.HalfWeightBytes,
            "Expected two row-major 16 × 16 binary16 weight tiles.");
        byte[] packed = new byte[VulkanTextureCodecProbe.ScaledE4M3WeightBytes];
        byte[] expanded = new byte[half.Length];
        float[] scales = new float[2];
        float[] values = new float[TileElements];
        int nonzero = 0;
        int roundedToZero = 0;
        double error = 0;
        float peakError = 0;
        for (int tile = 0; tile < scales.Length; tile++)
        {
            float peak = 0;
            int halfStart = tile * TileElements * sizeof(ushort);
            for (int index = 0; index < TileElements; index++)
            {
                ushort bits = BinaryPrimitives.ReadUInt16LittleEndian(half.AsSpan(halfStart + index * sizeof(ushort)));
                float value = (float)BitConverter.UInt16BitsToHalf(bits);
                GpuExperiment.Require(float.IsFinite(value), "Neural texture weights must be finite.");
                values[index] = value;
                peak = Math.Max(peak, Math.Abs(value));
            }

            float scale = peak == 0f ? 1f : MathF.ScaleB(1, MathF.ILogB(peak / Magnitudes[^1]));
            if (peak > Magnitudes[^1] * scale)
            {
                scale *= 2;
            }
            scales[tile] = scale;
            int tileStart = tile * TileBytes;
            BinaryPrimitives.WriteSingleLittleEndian(packed.AsSpan(tileStart), scale);
            for (int index = 0; index < TileElements; index++)
            {
                float value = values[index];
                int magnitude = ClosestMagnitude(Math.Abs(value) / scale);
                bool negative = float.IsNegative(value);
                byte code = (byte)(magnitude | (negative ? 0x80 : 0));
                Half decoded = (Half)(Magnitudes[magnitude] * (negative ? -scale : scale));
                GpuExperiment.Require(Half.IsFinite(decoded), "An E4M3 weight expanded outside the binary16 range.");
                packed[tileStart + sizeof(float) + index] = code;
                BinaryPrimitives.WriteUInt16LittleEndian(expanded.AsSpan(halfStart + index * sizeof(ushort)),
                    BitConverter.HalfToUInt16Bits(decoded));
                if (value != 0)
                {
                    nonzero++;
                    if (decoded == (Half)0)
                    {
                        roundedToZero++;
                    }
                }
                float difference = (float)decoded - value;
                error += (double)difference * difference;
                peakError = Math.Max(peakError, Math.Abs(difference));
            }
        }
        return new(packed, expanded, scales, nonzero, roundedToZero,
            Math.Sqrt(error / (2 * TileElements)), peakError);
    }

    private static float DecodeMagnitude(int code)
    {
        int exponent = code >> 3;
        int significand = (code & 7) + (exponent > 0 ? 8 : 0);
        return MathF.ScaleB(significand, Math.Max(exponent, 1) - 10);
    }

    private static int ClosestMagnitude(float value)
    {
        int exact = Array.BinarySearch(Magnitudes, value);
        if (exact >= 0)
        {
            return exact;
        }
        int high = ~exact;
        if (high == Magnitudes.Length)
        {
            return high - 1;
        }
        int low = high - 1;
        float lowerError = value - Magnitudes[low];
        float upperError = Magnitudes[high] - value;
        return lowerError < upperError || (lowerError == upperError && (low & 1) == 0) ? low : high;
    }
}
