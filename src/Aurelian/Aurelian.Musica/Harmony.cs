namespace Aurelian.Musica;

public enum PitchClass { C, CSharp, D, EFlat, E, F, FSharp, G, AFlat, A, BFlat, B }
public enum Mode { Major, NaturalMinor }

public readonly record struct Interval(int Semitones)
{
    public static Interval MinorThird => new(3);
    public static Interval MajorThird => new(4);
    public static Interval PerfectFifth => new(7);
    public static Interval Octave => new(12);
}

/// <summary>Middle C is C4, MIDI 60. Keep out-of-range transpositions for contextual diagnostics.</summary>
public readonly record struct Pitch(int Midi)
{
    public Pitch(PitchClass name, int octave) : this(checked((octave + 1) * 12 + (int)name))
    {
        if (!Enum.IsDefined(name))
        {
            throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    public static Pitch operator +(Pitch pitch, Interval interval) => new(checked(pitch.Midi + interval.Semitones));
    public static Pitch operator -(Pitch pitch, Interval interval) => new(checked(pitch.Midi - interval.Semitones));
    public static Interval operator -(Pitch end, Pitch start) => new(checked(end.Midi - start.Midi));
}

/// <summary>One-based scale degree relative to the tonic in the given octave. Eight is the next tonic.</summary>
public readonly record struct Degree(int Number, int Octave = 4);

public readonly record struct Chord(Pitch Root, Pitch Third, Pitch Fifth)
{
    public static Chord Major(Pitch root) => new(root, root + Interval.MajorThird, root + Interval.PerfectFifth);
    public static Chord Minor(Pitch root) => new(root, root + Interval.MinorThird, root + Interval.PerfectFifth);
}

public readonly record struct Key(PitchClass Tonic, Mode Mode)
{
    public static Key DMajor => new(PitchClass.D, Mode.Major);

    // Canonical enharmonic spelling, with a preference for the smaller key signature.
    internal int Fifths
    {
        get
        {
            ReadOnlySpan<int> major = [0, -5, 2, -3, 4, -1, 6, 1, -4, 3, -2, 5];
            int relativeMajor = Mode == Mode.Major ? (int)Tonic : ((int)Tonic + 3) % 12;
            return major[relativeMajor];
        }
    }

    public Pitch Resolve(Degree degree)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(degree.Number);
        ReadOnlySpan<int> scale = Mode switch
        {
            Mode.Major => [0, 2, 4, 5, 7, 9, 11],
            Mode.NaturalMinor => [0, 2, 3, 5, 7, 8, 10],
            _ => throw new ArgumentOutOfRangeException(nameof(Mode))
        };
        int index = degree.Number - 1;
        int semitones = checked(index / 7 * 12 + scale[index % 7]);
        return new Pitch(Tonic, degree.Octave) + new Interval(semitones);
    }

    public Chord Triad(int degree, int octave = 4) => new(
        Resolve(new Degree(degree, octave)),
        Resolve(new Degree(checked(degree + 2), octave)),
        Resolve(new Degree(checked(degree + 4), octave)));
}
