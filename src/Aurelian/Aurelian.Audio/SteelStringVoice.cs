using System.Buffers;

namespace Aurelian.Audio;

/// <summary>Offline plucked string. Each partial has its own tuning, pickup amplitude and decay.</summary>
internal static class SteelStringVoice
{
    public static void Render(float[] stereo, int start, int length, int rate, double frequency,
        float velocity, double left, double right, SteelStringTouch? touch, CancellationToken cancellationToken)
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
            double legato = touch?.Legato ?? 0;
            if (touch is { } hand)
            {
                // Picking farther from the bridge suppresses upper partials. A hammer-on
                // excites less pick noise and has a slower, rounder attack.
                contact += .065 * hand.Warmth;
                brightness *= 1.08 - .43 * hand.Warmth - .30 * legato;
            }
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
                if (touch is { } style)
                {
                    damping *= .93 - .13 * style.Warmth;
                }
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
            if (touch is { } expression)
            {
                Inflect(sound, rate, expression, velocity, ref seed);
                if (expression.Shift > 0)
                {
                    MoveHand(stereo, start, rate, left, right, expression.Shift, ref seed);
                }
            }
            double last = 0;
            double pick = 0;
            double gain = velocity * .34 * (1 - .12 * legato);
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
                    value += .20 * (1 - .93 * legato) * brightness * pick * Math.Exp(-i * 210d / rate);
                }
                double attack = Math.Min(1, i / (rate * (.0015 + .007 * legato)));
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

    private static readonly double CentsPerNaturalLog = 1200 / Math.Log(2);

    // Integrate a small pitch excursion into a shared fractional delay for all string modes.
    // The string starts sharp under tension, then the fretting hand introduces vibrato.
    private static void Inflect(Span<float> sound, int rate, SteelStringTouch touch, float velocity, ref uint seed)
    {
        double speed = 4.9 + .53 * Noise(ref seed);
        double depth = touch.VibratoCents * (.87 + .13 * Noise(ref seed));
        double tension = (3 + 8 * velocity) / CentsPerNaturalLog;
        double decay = Math.Exp(-22.0 / rate);
        // Bias the vibrato upward as on a fretted string. Reading ahead permits in-place resampling.
        double position = 0;
        for (int i = 0; i < sound.Length; i++)
        {
            int index = (int)position;
            if (index + 1 >= sound.Length)
            {
                sound[i..].Clear();
                break;
            }
            double fraction = position - index;
            double value = sound[index] + fraction * (sound[index + 1] - sound[index]);
            double tail = Math.Min(1, (sound.Length - 1 - position) / (rate * .005));
            sound[i] = (float)(value * tail);
            double time = (double)i / rate;
            double pressure = Math.Clamp((time - .19) * 3.6, 0, 1);
            double oscillation = .5 - .5 * Math.Cos(Math.Tau * speed * (time - .19));
            position += 1 + tension + depth / CentsPerNaturalLog * pressure * oscillation;
            tension *= decay;
        }
    }

    // A short, quiet sweep across a wound string in the gap before a position change.
    internal static void MoveHand(float[] stereo, int start, int rate, double left, double right,
        float amount, ref uint seed)
    {
        int count = Math.Min(start, (int)(rate * (.085 + .032 * Noise(ref seed))));
        double center = 1280 + 420 * Noise(ref seed);
        double slope = 690 * Noise(ref seed);
        double strength = .0065 * amount * (1 + .38 * Noise(ref seed));
        double phase = 0;
        double last = 0;
        for (int i = 0; i < count; i++)
        {
            double u = (double)i / count;
            double envelope = Math.Sin(Math.PI * u);
            double grain = Noise(ref seed);
            phase += Math.Tau * (center + slope * u + 810 * grain) / rate;
            double friction = .7 * (grain - last) + .3 * Math.Sin(phase);
            double value = strength * envelope * envelope * friction;
            int index = 2 * (start - count + i);
            stereo[index] += (float)(left * value);
            stereo[index + 1] += (float)(right * value);
            last = grain;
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
