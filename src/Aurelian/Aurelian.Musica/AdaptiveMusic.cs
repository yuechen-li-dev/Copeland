using System.Collections.Immutable;
using Aurelian.Audio;
using Aurelian.Audio.Live;

namespace Aurelian.Musica;

public enum MusicBoundary { Immediate, Beat, Bar, Section }

/// <summary>Aligned stereo stems and a musical grid, prepared outside playback. Shareable across sessions.</summary>
public sealed class PreparedMovement
{
    private readonly ReadOnlyMemory<float>[] stems;
    private readonly int[] beats;
    private readonly int[] bars;
    private readonly int[] sections;

    public PreparedMovement(CompiledScore music, int sampleRate = 48000,
        Func<float[], float[]>? processStem = null, CancellationToken cancellationToken = default,
        IReadOnlyList<Recording>? recordings = null, CompiledScore? overlay = null)
    {
        ArgumentNullException.ThrowIfNull(music);
        Score = music.Score;
        SampleRate = sampleRate;
        recordings ??= [];
        if (overlay != null && (overlay.Score.Bars != Score.Bars || overlay.Score.Meter != Score.Meter ||
            overlay.Score.Key != Score.Key || overlay.Score.Bpm != Score.Bpm))
        {
            throw new ArgumentException("The overlay must share the movement's key, meter, tempo and bar count.", nameof(overlay));
        }
        var extras = overlay?.Score.Parts ?? [];
        TrackNames = [.. Score.Parts.Select(part => part.Name), .. extras.Select(part => part.Name),
            .. recordings.Select(take => take.Track)];
        if (TrackNames.Distinct(StringComparer.Ordinal).Count() != TrackNames.Length)
        {
            throw new MusicDiagnosticException("MUS1601", "Expected distinct track names.");
        }
        stems = new ReadOnlyMemory<float>[TrackNames.Length];
        if (Score.Parts.Length == 0)
        {
            throw new ArgumentException("A movement needs at least one part.", nameof(music));
        }
        int Frame(Duration time) => music.FrameAt(time, sampleRate);
        Frames = Frame(music.Length);
        for (int i = 0; i < Score.Parts.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string name = Score.Parts[i].Name;
            var dry = music.PreparePart(name, new AudioAssetId(name), sampleRate, cancellationToken);
            stems[i] = processStem == null ? dry.Samples : processStem(dry.Samples);
            if (stems[i].Length != 2 * Frames)
            {
                throw new ArgumentException($"Processing changed the length of '{name}'.", nameof(processStem));
            }
        }

        // Keep the overlay's instrumentation and MIDI channels independent. Its dry parts share
        // the same sample clock, so muted players can join without seeking or preparing new audio.
        if (overlay != null)
        {
            for (int i = 0; i < extras.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string name = extras[i].Name;
                var dry = overlay.PreparePart(name, new AudioAssetId(name), sampleRate, cancellationToken);
                stems[Score.Parts.Length + i] = dry.Samples;
            }
        }

        // Produced takes already include their room.
        for (int i = 0; i < recordings.Count; i++)
        {
            var take = recordings[i].Prepare(music, sampleRate, cancellationToken);
            stems[Score.Parts.Length + extras.Length + i] = take.Samples;
        }

        // Round each absolute boundary once, including the end sentinel. Repeatedly adding
        // a rounded bar duration would drift from the audio at non-integral tempi.
        Duration barLength = Score.Meter.BarLength;
        int pulses = Score.Meter.Count;
        if (Score.Meter.Unit == 8 && pulses >= 6 && pulses % 3 == 0)
        {
            pulses /= 3;
        }
        bars = Enumerable.Range(0, Score.Bars + 1).Select(i => Frame(barLength * i)).ToArray();
        beats = Enumerable.Range(0, Score.Bars * pulses + 1).Select(i => Frame(barLength * i / pulses)).ToArray();
        sections = (Score.Sections ?? []).Select(s => bars[s.FirstBar - 1]).Prepend(0).Distinct().Append(Frames).ToArray();
    }

    public ImmutableArray<string> TrackNames { get; }
    public ScoreMir Score { get; }
    public int SampleRate { get; }
    public int Frames { get; }
    public int BarStart(int oneBasedBar) => bars[oneBasedBar - 1];

    public int BarAt(int frame)
    {
        int index = Array.BinarySearch(bars, frame);
        return index >= 0 ? index + 1 : ~index;
    }

    internal int Wait(int cursor, MusicBoundary boundary)
    {
        if (boundary == MusicBoundary.Immediate)
        {
            return 0;
        }
        int[] grid = boundary switch
        {
            MusicBoundary.Beat => beats,
            MusicBoundary.Bar => bars,
            MusicBoundary.Section => sections,
            _ => throw new ArgumentOutOfRangeException(nameof(boundary))
        };
        int index = Array.BinarySearch(grid, cursor);
        return index >= 0 ? 0 : grid[~index] - cursor;
    }

    internal LiveMixer Start(MusicArrangement arrangement, int bar)
    {
        if (bar < 1 || bar > Score.Bars)
        {
            throw new ArgumentOutOfRangeException(nameof(bar));
        }
        var player = new LiveMixer(SampleRate, stems, capacity: 4, edgeFadeFrames: SampleRate / 250);
        player.TryLocate(BarStart(bar));
        player.TryMix(arrangement.Mix);
        player.TryPlay();
        return player;
    }
}

/// <summary>Resolved by part name once. Linear levels range from zero (mute) to unity.</summary>
public sealed class MusicArrangement
{
    internal TrackMix[] Mix { get; }
    public string Name { get; }
    public PreparedMovement Movement { get; }

    public MusicArrangement(string name, PreparedMovement movement, Func<string, float> level)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(movement);
        ArgumentNullException.ThrowIfNull(level);
        Name = name;
        Movement = movement;
        Mix = new TrackMix[movement.TrackNames.Length];
        for (int i = 0; i < Mix.Length; i++)
        {
            float gain = level(movement.TrackNames[i]);
            if (gain is not (>= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(level));
            }
            Mix[i] = gain == 0 ? new TrackMix(Muted: true) : new TrackMix(Math.Max(-120, 20 * MathF.Log10(gain)));
        }
    }
}

/// <summary>One music voice. Request and Render are serialized on the audio runtime's update thread.</summary>
public sealed class AdaptiveMusic : IMusicSource
{
    private LiveMixer player;
    private LiveMixer? incoming;
    private LiveMixer? outgoing;
    private int wait;
    private int ramp;
    private int overlap;
    private readonly int crossfade;

    public AdaptiveMusic(MusicArrangement initial, int firstBar = 1)
    {
        Current = initial;
        player = initial.Movement.Start(initial, firstBar);
        SourceFrame = initial.Movement.BarStart(firstBar);
        crossfade = SampleRateHz / 8;
    }

    public int SampleRateHz => Current.Movement.SampleRate;
    public MusicArrangement Current { get; private set; }
    public MusicArrangement? Pending { get; private set; }
    public int SourceFrame { get; private set; }
    public int Bar => Current.Movement.BarAt(SourceFrame);
    public long RenderedFrames { get; private set; }
    public long LastChangeFrame { get; private set; }
    public long Changes { get; private set; }

    /// <summary>Newest request wins. A different movement or explicit entry bar changes the playhead.</summary>
    public void Request(MusicArrangement next, MusicBoundary boundary = MusicBoundary.Bar,
        int? entryBar = null, Duration? fade = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (next.Movement.SampleRate != SampleRateHz)
        {
            throw new ArgumentException("Movements must share an output rate.", nameof(next));
        }
        int delay = Current.Movement.Wait(SourceFrame, boundary);
        int frames = checked((int)Math.Round((fade ?? Duration.Quarter).ToBeats() * 60 * SampleRateHz /
            Current.Movement.Score.Bpm));
        if (entryBar == null && next == Current)
        {
            Pending = null;
            incoming = null;
            return;
        }

        incoming = entryBar.HasValue || next.Movement != Current.Movement
            ? next.Movement.Start(next, entryBar ?? 1)
            : null;
        Pending = next;
        wait = delay;
        ramp = frames;
    }

    public void Render(Span<float> interleavedStereo)
    {
        if (interleavedStereo.Length % 2 != 0)
        {
            throw new ArgumentException("Expected complete stereo frames.", nameof(interleavedStereo));
        }
        while (!interleavedStereo.IsEmpty)
        {
            if (Pending is { } next && wait == 0)
            {
                if (incoming != null)
                {
                    outgoing = player;
                    player = incoming;
                    incoming = null;
                    overlap = crossfade;
                }
                else if (!player.TryMix(next.Mix, ramp))
                {
                    throw new InvalidOperationException("Unconsumed adaptive music controls.");
                }
                Current = next;
                Pending = null;
                Changes++;
                LastChangeFrame = RenderedFrames;
            }

            int count = interleavedStereo.Length / 2;
            if (Pending != null)
            {
                count = Math.Min(count, wait);
                wait -= count;
            }
            var block = interleavedStereo[..(count * 2)];
            player.Render(block);
            if (outgoing != null)
            {
                BlendTail(block);
            }
            SourceFrame = player.SourceFrame;
            RenderedFrames += count;
            interleavedStereo = interleavedStereo[block.Length..];
        }
    }

    private void BlendTail(Span<float> output)
    {
        Span<float> tail = stackalloc float[512];
        while (overlap > 0 && !output.IsEmpty)
        {
            int count = Math.Min(Math.Min(tail.Length, output.Length) / 2, overlap);
            outgoing!.Render(tail[..(2 * count)]);
            for (int i = 0; i < count * 2; i += 2)
            {
                float previous = overlap-- / (float)crossfade;
                output[i] = previous * tail[i] + (1 - previous) * output[i];
                output[i + 1] = previous * tail[i + 1] + (1 - previous) * output[i + 1];
            }
            output = output[(2 * count)..];
        }
        if (overlap == 0)
        {
            outgoing = null;
        }
    }
}
