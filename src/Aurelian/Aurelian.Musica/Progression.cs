using System.Collections.Immutable;

namespace Aurelian.Musica;

public enum ChordQuality
{
    Diatonic, Major, Minor, Diminished, Augmented, Sus2, Sus4, Major7, Minor7, Dominant7
}

/// <summary>One-based scale degree. An omitted duration occupies one bar. Inversion zero means root in bass.</summary>
public readonly record struct Change(int Degree, Duration? Length = null, ChordQuality Quality = ChordQuality.Diatonic,
    int? Inversion = null, int Alteration = 0)
{
    public static implicit operator Change(int degree) => new(degree);
}

/// <summary>Pitch classes are in chord spelling order, independent of the realized bass.</summary>
public sealed record HarmonicSlot(int Index, Position Position, Duration Start, Duration Length,
    Change Symbol, ImmutableArray<int> PitchClasses);

internal static class Progression
{
    public static ImmutableArray<HarmonicSlot> Resolve(Key key, Meter meter, int bars, Change[] changes)
    {
        if (!meter.IsValid || bars < 1 || !Enum.IsDefined(key.Tonic) || !Enum.IsDefined(key.Mode))
        {
            throw new MusicDiagnosticException("MUS1000", "Invalid header for progression.");
        }
        var slots = ImmutableArray.CreateBuilder<HarmonicSlot>();
        Duration total = meter.BarLength * bars;
        Duration start = default;
        int bar = 1;
        Duration offset = default;
        foreach (Change change in changes)
        {
            Duration length = change.Length ?? meter.BarLength;
            if (length == default || length > total - start)
            {
                throw new MusicDiagnosticException("MUS1300", "Change is empty or exceeds the score.", bar: bar);
            }
            if (change.Degree is < 1 or > 7 || change.Alteration is < -1 or > 1 || !Enum.IsDefined(change.Quality))
            {
                throw new MusicDiagnosticException("MUS1301", "Expected a scale degree 1..7, quality and optional sharp or flat.", bar: bar);
            }

            Chord triad = key.Triad(change.Degree);
            int root = triad.Root.Midi + change.Alteration;
            int[] intervals = change.Quality switch
            {
                ChordQuality.Diatonic => [0, (triad.Third - triad.Root).Semitones, (triad.Fifth - triad.Root).Semitones],
                ChordQuality.Major => [0, 4, 7],
                ChordQuality.Minor => [0, 3, 7],
                ChordQuality.Diminished => [0, 3, 6],
                ChordQuality.Augmented => [0, 4, 8],
                ChordQuality.Sus2 => [0, 2, 7],
                ChordQuality.Sus4 => [0, 5, 7],
                ChordQuality.Major7 => [0, 4, 7, 11],
                ChordQuality.Minor7 => [0, 3, 7, 10],
                ChordQuality.Dominant7 => [0, 4, 7, 10],
                _ => throw new ArgumentOutOfRangeException(nameof(changes))
            };
            if (change.Inversion is < 0 || change.Inversion >= intervals.Length)
            {
                throw new MusicDiagnosticException("MUS1301", "Inversion is outside this chord.", bar: bar);
            }
            slots.Add(new HarmonicSlot(slots.Count, new Position(bar, offset), start, length, change,
                [.. intervals.Select(interval => (root + interval) % 12)]));
            start += length;
            offset += length;
            while (offset >= meter.BarLength)
            {
                bar++;
                offset -= meter.BarLength;
            }
        }
        if (start != total)
        {
            throw new MusicDiagnosticException("MUS1300", $"Progression covers {start} of {total} quarter beats.", bar: bar);
        }
        return slots.ToImmutable();
    }
}
