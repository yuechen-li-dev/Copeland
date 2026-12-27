namespace Aurelian.Audio;

/// <summary>Offline sample playback on the same stereo loop and absolute frame grid as the synthetic voices.</summary>
internal static class SamplePlayback
{
    public static void Render(float[] stereo, int start, int length, int rate, MusicNote note,
        SampleVoice voice, double left, double right, CancellationToken cancellationToken)
    {
        SampleRegion region = voice.Region;
        AudioClipResource source = voice.Source;
        double semitones = note.Pitch - region.Root + region.TuneCents / 100d;
        double step = source.SampleRateHz * Math.Pow(2, semitones / 12) / rate;
        double attack = Math.Max(1, voice.AttackMs * rate / 1000);
        double release = Math.Max(1, Math.Min(length * .45, voice.ReleaseMs * rate / 1000));
        double gain = note.Velocity * voice.Gain;
        double position = 0;
        int loopEnd = region.LoopEnd ?? region.Frames;
        int loopLength = loopEnd - (region.LoopStart ?? loopEnd);
        bool repeated = false;

        // The recording already contains the pick transient and pitch settling. The player's
        // finger pressure and legato still affect playback of that particular recording.
        SteelStringTouch touch = note.Touch ?? default;
        attack += rate * .009 * touch.Legato;
        double cutoff = 15500 * Math.Pow(.24, touch.Warmth + touch.Legato);
        double smoothing = note.Touch.HasValue ? 1 - Math.Exp(-Math.Tau * cutoff / rate) : 1;
        double levelLeft = 0;
        double levelRight = 0;
        if (touch.Shift > 0)
        {
            uint seed = unchecked(1729u + (uint)start * 16777619u);
            SteelStringVoice.MoveHand(stereo, start, rate, left, right, touch.Shift, ref seed);
        }

        for (int i = 0; i < length; i++)
        {
            if ((i & 4095) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            if (position >= loopEnd)
            {
                if (loopLength == 0)
                {
                    break;
                }
                position = loopEnd - loopLength + (position - loopEnd) % loopLength;
                repeated = true;
            }
            double remaining = length - 1 - i;
            if (loopLength == 0)
            {
                remaining = Math.Min(remaining, (region.Frames - position) / step);
            }
            double envelope = Math.Min(1, i / attack) * Math.Min(1, remaining / release);
            double a = Read(0);
            double b = source.Channels == 1 ? a : Read(1);
            levelLeft += smoothing * (a - levelLeft);
            levelRight += smoothing * (b - levelRight);
            int output = (start + i) * 2 % stereo.Length;
            stereo[output] += (float)(levelLeft * gain * envelope * left);
            stereo[output + 1] += (float)(levelRight * gain * envelope * right);

            double seconds = (double)i / rate;
            double pressure = 0;
            if (touch.VibratoCents > 0 && seconds > .19)
            {
                double oscillation = .5 - .5 * Math.Cos(Math.Tau * 5.1 * (seconds - .19));
                pressure = touch.VibratoCents * Math.Min(1, (seconds - .19) * 3.6) * oscillation;
            }
            position += step * (1 + pressure * Math.Log(2) / 1200);
        }

        double Read(int channel)
        {
            int frame = (int)position;
            double t = position - frame;
            // Cubic interpolation preserves the attack at fractional positions.
            double p = At(frame - 1, channel);
            double q = At(frame, channel);
            double r = At(frame + 1, channel);
            double s = At(frame + 2, channel);
            double slope = r - p;
            double curve = 2 * p - 5 * q + 4 * r - s;
            double cubic = 3 * (q - r) + s - p;
            return q + .5 * t * (slope + t * (curve + t * cubic));
        }

        double At(int frame, int channel)
        {
            if (loopLength > 0 && frame >= loopEnd)
            {
                frame = loopEnd - loopLength + (frame - loopEnd) % loopLength;
            }
            else if (repeated && frame < loopEnd - loopLength)
            {
                frame += loopLength;
            }
            frame = Math.Clamp(frame, 0, region.Frames - 1);
            return source.Samples[(region.Start + frame) * source.Channels + channel];
        }
    }
}
