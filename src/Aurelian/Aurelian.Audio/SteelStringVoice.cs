using System.Buffers;

namespace Aurelian.Audio;

/// <summary>Offline plucked string. Each partial has its own tuning, pickup amplitude and decay.</summary>
internal static class SteelStringVoice
{
    public static void Render(float[] stereo, int start, int length, int rate, double frequency,
        float velocity, double left, double right, CancellationToken cancellationToken)
    {
        float[] buffer = ArrayPool<float>.Shared.Rent(length);
        try
        {
            Span<float> sound = buffer.AsSpan(0, length);
            sound.Clear();
            uint seed = unchecked(0x9747b28cu + (uint)start * 2654435761u + (uint)(frequency * 100));
            double contact = .128 + .034 * Noise(ref seed);
            double fundamental = frequency * (1 + .0012 * Noise(ref seed));
            double stiffness = .000023 + .00000014 * frequency;
            double brightness = .4 + .85 * velocity;
            int partials = Math.Clamp((int)(11400 / fundamental), 1, 60);
            for (int n = 1; n <= partials; n++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                double hz = fundamental * n * Math.Sqrt(1 + stiffness * (n * n - 1));
                if (hz >= rate * .5)
                {
                    break;
                }

                // A pick near the bridge excites short wavelengths. The top plate radiates
                // fundamentals below its air resonance weakly, particularly on the low D.
                double shape = Math.Sin(Math.PI * n * contact) / Math.Pow(n, 1.04);
                double body = .45 + .52 * Peak(hz, 102, 22) + .68 * Peak(hz, 197, 32)
                    + .39 * Peak(hz, 285, 28) + .35 * Peak(hz, 440, 66) + .27 * Peak(hz, 940, 370);
                double amplitude = shape * body * Math.Exp(-hz / (6100 * brightness));
                double damping = 1.12 + .0014 * frequency + .00062 * hz + .00000032 * hz * hz;
                double phase = 1.15 * Noise(ref seed);
                AddMode(sound, rate, hz, amplitude, damping, phase);
                if (n <= 4)
                {
                    // A second string polarization beats against the first on held notes.
                    AddMode(sound, rate, hz * 1.0018, .27 * amplitude, damping * .83, phase + 1.1);
                }
            }

            AddMode(sound, rate, 101, .055, 29, 0);
            AddMode(sound, rate, 194, .067, 39, .8);
            AddMode(sound, rate, 379, .038, 54, .4);
            double last = 0;
            double pick = 0;
            double gain = velocity * .34;
            for (int i = 0; i < length; i++)
            {
                if ((i & 4095) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }
                double value = sound[i];
                if (i < rate * .035)
                {
                    double noise = Noise(ref seed);
                    pick = .67 * pick + noise - last;
                    last = noise;
                    value += .20 * brightness * pick * Math.Exp(-i * 210d / rate);
                }
                double attack = Math.Min(1, i / (rate * .0015));
                double release = Math.Min(1, (length - i - 1) / (rate * .075));
                value *= gain * attack * release;
                int index = (start + i) * 2 % stereo.Length;
                stereo[index] += (float)(value * left);
                stereo[index + 1] += (float)(value * right);
            }
        }
        finally
        {
            ArrayPool<float>.Shared.Return(buffer);
        }
    }

    private static double Noise(ref uint seed)
    {
        seed = unchecked(1664525u * seed + 1013904223u);
        return (seed >> 8) / 8388608d - 1;
    }

    private static double Peak(double hz, double center, double width)
    {
        double distance = (hz - center) / width;
        return 1 / (1 + distance * distance);
    }

    private static void AddMode(Span<float> sound, int rate, double hz, double amplitude, double damping, double phase)
    {
        if (hz >= rate * .5)
        {
            return;
        }
        // Recurrence for a damped sinusoid. Stop once the mode has lost about 87 dB.
        int count = Math.Min(sound.Length, (int)(10 * rate / damping));
        double step = Math.Tau * hz / rate;
        double decay = Math.Exp(-damping / rate);
        double a = 2 * Math.Cos(step) * decay;
        double b = decay * decay;
        double current = amplitude * Math.Sin(phase);
        double previous = amplitude * Math.Sin(phase - step) / decay;
        for (int i = 0; i < count; i++)
        {
            sound[i] += (float)current;
            double next = a * current - b * previous;
            previous = current;
            current = next;
        }
    }
}
