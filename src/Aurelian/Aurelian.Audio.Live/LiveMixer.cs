using System.Numerics;
using System.Runtime.InteropServices;

namespace Aurelian.Audio.Live;

/// <summary>Balance is -1 (left) through +1 (right). The default is unity. Mute wins over solo.</summary>
public readonly record struct TrackMix(float GainDb = 0, float Balance = 0, bool Muted = false, bool Solo = false)
{
    internal Vector2 Gains(bool anySolo)
    {
        if (!float.IsFinite(GainDb) || GainDb is < -120 or > 24 ||
            !float.IsFinite(Balance) || Balance is < -1 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(TrackMix));
        }
        if (Muted || (anySolo && !Solo))
        {
            return Vector2.Zero;
        }
        float gain = MathF.Pow(10, GainDb / 20f);
        return new Vector2(gain * MathF.Sqrt(1 - Balance), gain * MathF.Sqrt(1 + Balance));
    }
}

/// <summary>
/// One producer posts controls in output-frame order. One consumer calls Render.
/// Prepared interleaved stereo sources share a rate and length and must stay immutable.
/// Commands posted during a callback become visible on the following callback.
/// </summary>
public sealed class LiveMixer
{
    private enum Operation { Play, Pause, Locate, Mix }

    private sealed class Slot(int tracks)
    {
        public readonly Vector2[] Gains = new Vector2[tracks];
        public Operation Operation;
        public long? At;
        public int Cursor;
        public int First;
        public int End;
        public int Ramp;
    }

    private readonly ReadOnlyMemory<float>[] sources;
    private readonly Vector2[] gains;
    private readonly Vector2[] target;
    private readonly Vector2[] origin;
    private readonly Slot[] queue;
    private readonly int edgeFade;
    private long posted;
    private long applied;
    private long rendered;
    private long late;
    private int cursor;
    private int first;
    private int end;
    private int ramp;
    private int duration;
    private bool playing;

    public LiveMixer(int sampleRate, ReadOnlySpan<ReadOnlyMemory<float>> stems,
        int capacity = 128, int edgeFadeFrames = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ArgumentOutOfRangeException.ThrowIfNegative(edgeFadeFrames);
        if (stems.IsEmpty || stems[0].IsEmpty || stems[0].Length % 2 != 0)
        {
            throw new ArgumentException("Expected at least one complete stereo frame.", nameof(stems));
        }
        foreach (var stem in stems)
        {
            if (stem.Length != stems[0].Length)
            {
                throw new ArgumentException("All stems must have equal lengths.", nameof(stems));
            }
        }

        SampleRate = sampleRate;
        sources = stems.ToArray();
        SourceFrames = end = stems[0].Length / 2;
        edgeFade = edgeFadeFrames;
        gains = new Vector2[stems.Length];
        Array.Fill(gains, Vector2.One);
        target = new Vector2[stems.Length];
        origin = new Vector2[stems.Length];
        queue = new Slot[capacity];
        for (int i = 0; i < capacity; i++)
        {
            queue[i] = new Slot(stems.Length);
        }
    }

    public int SampleRate { get; }
    public int SourceFrames { get; }
    public int SourceFrame => Volatile.Read(ref cursor);
    public long RenderedFrames => Volatile.Read(ref rendered);
    public long LateCommands => Volatile.Read(ref late);
    public long Posted => Volatile.Read(ref posted);
    public long Applied => Volatile.Read(ref applied);

    /// <summary>Pause freezes the source cursor and any gain ramp. Output time keeps running.</summary>
    public bool TryPlay(bool play = true, long? atFrame = null)
    {
        var slot = Reserve(play ? Operation.Play : Operation.Pause, atFrame);
        if (slot == null)
        {
            return false;
        }
        Publish();
        return true;
    }

    /// <summary>Seek and set a half-open loop in source frames as one operation.</summary>
    public bool TryLocate(int position, int start = 0, int? endExclusive = null, long? atFrame = null)
    {
        int limit = endExclusive ?? SourceFrames;
        if (start < 0 || position < start || position >= limit || limit > SourceFrames)
        {
            throw new ArgumentOutOfRangeException(nameof(position), "Expected 0 <= start <= position < end <= length.");
        }
        var slot = Reserve(Operation.Locate, atFrame);
        if (slot == null)
        {
            return false;
        }
        slot.Cursor = position;
        slot.First = start;
        slot.End = limit;
        Publish();
        return true;
    }

    /// <summary>Publish a complete mix. The caller can immediately reuse the input span.</summary>
    public bool TryMix(ReadOnlySpan<TrackMix> tracks, int rampFrames = 0, long? atFrame = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rampFrames);
        if (tracks.Length != sources.Length)
        {
            throw new ArgumentException("Expected one setting per stem.", nameof(tracks));
        }
        var slot = Reserve(Operation.Mix, atFrame);
        if (slot == null)
        {
            return false;
        }
        bool solo = false;
        foreach (var track in tracks)
        {
            solo |= track.Solo;
        }
        for (int i = 0; i < tracks.Length; i++)
        {
            slot.Gains[i] = tracks[i].Gains(solo);
        }
        slot.Ramp = rampFrames;
        Publish();
        return true;
    }

    // The producer owns each slot until publication. Only the consumer releases slots.
    private Slot? Reserve(Operation operation, long? atFrame)
    {
        if (atFrame < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(atFrame));
        }
        long read = Applied;
        if (posted - read == queue.Length)
        {
            return null;
        }
        if (posted > read && queue[(posted - 1) % queue.Length].At is long previous
            && previous > (atFrame ?? RenderedFrames))
        {
            throw new ArgumentException("Commands must follow output time order.", nameof(atFrame));
        }
        var slot = queue[posted % queue.Length];
        slot.Operation = operation;
        slot.At = atFrame;
        return slot;
    }

    private void Publish() => Volatile.Write(ref posted, posted + 1);

    /// <summary>Fill a device buffer. Supply complete stereo frames, separate from the source memory.</summary>
    public void Render(Span<float> interleaved)
    {
        if (interleaved.Length % 2 != 0)
        {
            throw new ArgumentException("Incomplete stereo frame.", nameof(interleaved));
        }
        Span<Vector2> output = MemoryMarshal.Cast<float, Vector2>(interleaved);
        output.Clear();
        long limit = Posted;
        long clock = rendered;
        while (!output.IsEmpty)
        {
            int count = output.Length;
            if (applied < limit)
            {
                var slot = queue[applied % queue.Length];
                long due = slot.At ?? clock;
                if (due <= clock)
                {
                    if (due < clock)
                    {
                        Volatile.Write(ref late, late + 1);
                    }
                    Apply(slot);
                    Volatile.Write(ref applied, applied + 1);
                    continue;
                }
                count = (int)Math.Min(count, due - clock);
            }
            if (playing)
            {
                count = Math.Min(count, end - cursor);
                if (ramp > 0)
                {
                    count = Math.Min(count, ramp);
                }
                Mix(output[..count]);
                int next = cursor + count;
                Volatile.Write(ref cursor, next == end ? first : next);
            }
            output = output[count..];
            clock += count;
        }
        Volatile.Write(ref rendered, clock);
    }

    private void Apply(Slot slot)
    {
        switch (slot.Operation)
        {
            case Operation.Play:
            case Operation.Pause:
                playing = slot.Operation == Operation.Play;
                break;
            case Operation.Locate:
                first = slot.First;
                end = slot.End;
                Volatile.Write(ref cursor, slot.Cursor);
                break;
            case Operation.Mix:
                duration = slot.Ramp;
                ramp = slot.Ramp;
                for (int i = 0; i < gains.Length; i++)
                {
                    target[i] = slot.Gains[i];
                    if (ramp == 0)
                    {
                        gains[i] = target[i];
                    }
                    else
                    {
                        origin[i] = gains[i];
                    }
                }
                break;
        }
    }

    private void Mix(Span<Vector2> output)
    {
        for (int i = 0; i < sources.Length; i++)
        {
            var source = MemoryMarshal.Cast<float, Vector2>(sources[i].Span).Slice(cursor, output.Length);
            Vector2 gain = gains[i];
            if (ramp == 0)
            {
                if (gain == Vector2.Zero)
                {
                    continue;
                }
                for (int j = 0; j < output.Length; j++)
                {
                    output[j] += source[j] * gain;
                }
                continue;
            }
            for (int j = 0; j < output.Length; j++)
            {
                // Absolute progress avoids accumulating error during long fades.
                float progress = (duration - ramp + j + 1) / (float)duration;
                gain = Vector2.Lerp(origin[i], target[i], progress);
                output[j] += source[j] * gain;
            }
            gains[i] = gain;
        }
        if (ramp > 0)
        {
            ramp -= output.Length;
        }

        int fade = Math.Min(edgeFade, (end - first - 1) / 2);
        for (int j = 0; j < output.Length; j++)
        {
            int distance = Math.Min(cursor + j - first, end - 1 - cursor - j);
            if (distance < fade)
            {
                output[j] *= distance / (float)fade;
            }
            output[j] = Vector2.Clamp(output[j], -Vector2.One, Vector2.One);
        }
    }
}
