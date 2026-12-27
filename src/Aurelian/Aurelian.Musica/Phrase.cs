using System.Collections.Immutable;

namespace Aurelian.Musica;

/// <summary>A written note or rest. A separate gate lets the sound overlap or end early.</summary>
public readonly record struct PhraseStep(NotePitch? Pitch, Duration Value, float Velocity = 1, Duration? Gate = null)
{
    public static PhraseStep Note(int degree, Duration value, float velocity = 1, Duration? gate = null, int octave = 4) =>
        new(new Degree(degree, octave), value, velocity, gate);

    public static PhraseStep Rest(Duration value) => new(null, value);
}

/// <summary>Use 'with' for variations. The source steps stay immutable and in their original order.</summary>
public sealed record Phrase
{
    public Phrase(string theme, params PhraseStep[] steps)
    {
        Theme = theme;
        Steps = [.. steps];
    }

    public string Theme { get; }
    public ImmutableArray<PhraseStep> Steps { get; private init; }
    public int FirstStep { get; private init; }
    public string? Variation { get; init; }
    public bool Retrograde { get; init; }
    public NotePitch? InvertAround { get; init; }
    public int DiatonicSteps { get; init; }
    public Interval Transpose { get; init; }
    public Duration Stretch { get; init; } = 1;
    public float Gain { get; init; } = 1;
    public float Pan { get; init; }

    public Duration Length
    {
        get
        {
            Duration length = default;
            foreach (PhraseStep step in Steps)
            {
                length += step.Value * Stretch;
            }
            return length;
        }
    }

    /// <summary>Take a zero-based slice of the written motif, counting rests, before variation.</summary>
    public Phrase Fragment(int start, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return this with { Steps = Steps.Slice(start, count), FirstStep = FirstStep + start };
    }
}

public sealed record Section(string Name, int FirstBar, int Bars);
public sealed record PhrasePlacement(Section? Section, Position Start, Phrase Phrase, int Repeat);

/// <summary>Placement indexes PartMir.Phrases. Step is the index in the unsliced original theme.</summary>
public sealed record PhraseOrigin(int Placement, int Repetition, int Step);
