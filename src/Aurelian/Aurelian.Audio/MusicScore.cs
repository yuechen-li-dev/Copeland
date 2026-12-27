using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Aurelian.Audio;

public enum MusicTone
{
    Pluck,
    Bass,
    Mallet,
    Pipe,
    SteelString,
    Percussion
}

/// <summary>Optional physical controls for one steel-string attack. All except vibrato are unit values.</summary>
public readonly record struct SteelStringTouch(float Warmth, float VibratoCents, float Legato, float Shift)
{
    internal bool IsValid => Warmth is >= 0 and <= 1 && VibratoCents is >= 0 and <= 30
        && Legato is >= 0 and <= 1 && Shift is >= 0 and <= 1;
}

/// <summary>Quarter-note beats from loop start, MIDI pitch (69 = A440), unit velocity and signed stereo pan.</summary>
public readonly record struct MusicNote(
    double Beat,
    double Beats,
    int Pitch,
    MusicTone Tone,
    float Velocity = 1,
    float Pan = 0)
{
    public SampleVoice? Instrument { get; init; }
    public SteelStringTouch? Touch { get; init; }
}

/// <summary>
/// Render a short polyphonic loop at load time. Each part uses the same absolute beat grid as
/// the full score so it can share a LayeredMusic cursor with other parts or a recorded loop.
/// </summary>
public sealed record MusicScore(double BeatsPerMinute, double Beats, int SampleRateHz = 48_000)
{
    public AudioClipResource Prepare(AudioAssetId id, IReadOnlyList<MusicNote> notes,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id.Value);
        ArgumentNullException.ThrowIfNull(notes);
        if (!double.IsFinite(BeatsPerMinute) || BeatsPerMinute <= 0 || !double.IsFinite(Beats) || Beats <= 0
            || SampleRateHz is < 8_000 or > 96_000 || Beats * 60d / BeatsPerMinute > 120
            || Beats * 60d / BeatsPerMinute * SampleRateHz < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(MusicScore));
        }

        cancellationToken.ThrowIfCancellationRequested();
        int frames = FrameAt(Beats);
        var samples = new float[frames * 2];
        foreach (MusicNote note in notes)
        {
            if (!double.IsFinite(note.Beat) || note.Beat < 0 || note.Beat >= Beats
                || !double.IsFinite(note.Beats) || note.Beats <= 0 || note.Beats > Beats
                || note.Pitch is < 0 or > 127 || !Enum.IsDefined(note.Tone)
                || !float.IsFinite(note.Velocity) || note.Velocity is < 0 or > 1
                || note.Touch is { } touch && (note.Tone != MusicTone.SteelString || !touch.IsValid)
                || !float.IsFinite(note.Pan) || note.Pan is < -1 or > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(notes), note, "Invalid score note.");
            }
            Render(samples, frames, note, cancellationToken);
        }

        // Same PCM identity regardless of asset name, with explicit rate and channel layout.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> buffer = stackalloc byte[4096];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, SampleRateHz);
        BinaryPrimitives.WriteInt32LittleEndian(buffer[4..], 2);
        hash.AppendData(buffer[..8]);
        for (int start = 0; start < samples.Length; start += buffer.Length / sizeof(float))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(samples.Length - start, buffer.Length / sizeof(float));
            for (int i = 0; i < count; i++)
            {
                BinaryPrimitives.WriteSingleLittleEndian(buffer[(i * sizeof(float))..], samples[start + i]);
            }
            hash.AppendData(buffer[..(count * sizeof(float))]);
        }
        string identity = Convert.ToHexStringLower(hash.GetHashAndReset());
        return new(id, identity, SampleRateHz, 2, frames, samples, LoopByDefault: true);
    }

    private int FrameAt(double beat) => (int)Math.Round(beat * 60 * SampleRateHz / BeatsPerMinute);

    private void Render(float[] samples, int frames, MusicNote note, CancellationToken cancellationToken)
    {
        double frequency = 440 * Math.Pow(2, (note.Pitch - 69) / 12d);
        int start = FrameAt(note.Beat);
        int length = FrameAt(note.Beat + note.Beats) - start;
        if (frequency >= SampleRateHz * .5 || length < 3 || start >= frames)
        {
            throw new ArgumentOutOfRangeException(nameof(note), "Note cannot be represented on this sample grid.");
        }

        double left = Math.Sqrt((1 - note.Pan) * .5);
        double right = Math.Sqrt((1 + note.Pan) * .5);
        if (note.Instrument is { } voice)
        {
            SamplePlayback.Render(samples, start, length, SampleRateHz, note, voice, left, right, cancellationToken);
            return;
        }
        if (note.Tone == MusicTone.SteelString)
        {
            SteelStringVoice.Render(samples, start, length, SampleRateHz, frequency,
                note.Velocity, left, right, note.Touch, cancellationToken);
            return;
        }
        double attack = note.Tone == MusicTone.Pipe ? .045 : .004;
        double release = note.Tone == MusicTone.Pipe ? .095 : .035;
        double harmonics = SampleRateHz * .5 / frequency;
        for (int i = 0; i < length; i++)
        {
            if ((i & 4095) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
            double time = (double)i / SampleRateHz;
            double phase = Math.Tau * frequency * time;
            double envelope = Math.Min(1, time / attack)
                * Math.Min(1, (length - i - 1) / (release * SampleRateHz));
            double value = Tone(note.Tone, time, phase, harmonics) * envelope * note.Velocity * .22;
            // Continue the end of a held note through beat zero instead of cutting off its release.
            int index = (start + i) % frames * 2;
            samples[index] += (float)(value * left);
            samples[index + 1] += (float)(value * right);
        }
    }

    private static double Tone(MusicTone tone, double time, double phase, double harmonics)
    {
        if (tone == MusicTone.Percussion)
        {
            // A short pitch drop and a noisy attack for unbound kit sketches.
            double body = Math.Sin(phase + 5 * (1 - Math.Exp(-time * 60)));
            double grain = Math.Sin(phase * 31.7 + 13 * Math.Sin(phase * 12.3));
            return (body + .42 * grain * Math.Exp(-time * 65)) * Math.Exp(-time * 24);
        }
        if (tone == MusicTone.Pipe)
        {
            phase += .23 * Math.Sin(Math.Tau * 5.1 * time) * Math.Min(1, time * 3);
            double overtone = harmonics > 3 ? .1 * Math.Sin(3 * phase) : 0;
            return (Math.Sin(phase) + overtone) * .68;
        }
        if (tone == MusicTone.Mallet)
        {
            double strike = harmonics > 4.01 ? .38 * Math.Sin(4.01 * phase) * Math.Exp(-15 * time) : 0;
            return (Math.Sin(phase) + strike) * Math.Exp(-3.6 * time);
        }
        double second = harmonics > 2 ? Math.Sin(2 * phase) : 0;
        if (tone == MusicTone.Bass)
        {
            return (Math.Sin(phase) + .26 * second) * Math.Exp(-2.3 * time);
        }
        double third = harmonics > 3 ? Math.Sin(3 * phase) : 0;
        return (Math.Sin(phase) + (.43 * second + .21 * third) * Math.Exp(-8 * time)) * Math.Exp(-4 * time);
    }
}
