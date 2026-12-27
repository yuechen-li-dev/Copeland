namespace TinyFarm;

/// <summary>Short stereo room for the two guitars at 48 kHz. A linear send keeps the solo files additive.</summary>
internal static class DuetRoom
{
    public static IEnumerable<float[]> Process(IEnumerable<float[]> blocks)
    {
        int[] lengths = [1193, 1429, 1663, 1861, 2179, 2399, 2659, 2801];
        float[][] delays = lengths.Select(length => new float[length]).ToArray();
        int[] heads = new int[lengths.Length];
        float[] filtered = new float[lengths.Length];
        foreach (float[] source in blocks)
        {
            var output = new float[source.Length];
            for (int sample = 0; sample < source.Length; sample += 2)
            {
                float sum = 0;
                float wetLeft = 0;
                float wetRight = 0;
                for (int i = 0; i < delays.Length; i++)
                {
                    float tap = delays[i][heads[i]];
                    filtered[i] += .54f * (tap - filtered[i]);
                    sum += filtered[i];
                    wetLeft += (i & 2) == 0 ? tap : -tap;
                    wetRight += (i & 4) == 0 ? tap : -tap;
                }

                // Householder reflection mixes the eight unequal paths without increasing energy.
                for (int i = 0; i < delays.Length; i++)
                {
                    float input = source[sample + (i & 1)];
                    delays[i][heads[i]] = input + .81f * (filtered[i] - .25f * sum);
                    heads[i] = (heads[i] + 1) % lengths[i];
                }
                output[sample] = source[sample] + .075f * wetLeft;
                output[sample + 1] = source[sample + 1] + .075f * wetRight;
            }
            yield return output;
        }
    }
}
