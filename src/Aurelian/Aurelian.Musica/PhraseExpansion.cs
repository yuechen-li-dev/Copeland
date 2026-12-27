using System.Collections.Immutable;

namespace Aurelian.Musica;

internal static class PhraseExpansion
{
    public static void ValidateSections(ScoreMir score)
    {
        if (score.Sections is not { } sections)
        {
            return;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        int covered = 0;
        foreach (Section section in sections)
        {
            if (string.IsNullOrWhiteSpace(section.Name) || !names.Add(section.Name)
                || section.Bars < 1 || section.Bars > score.Bars - covered)
            {
                throw new MusicDiagnosticException("MUS1200", "Invalid or duplicate section.", bar: section.FirstBar);
            }
            covered += section.Bars;
        }
        if (covered != score.Bars)
        {
            throw new MusicDiagnosticException("MUS1200", $"Sections cover {covered} of {score.Bars} bars.", bar: covered + 1);
        }
    }

    public static ImmutableArray<BarMir> Expand(ScoreMir score, PartMir part)
    {
        if (part.Phrases is null && part.Accompaniment is null)
        {
            return part.Bars;
        }

        var additions = new SortedDictionary<int, List<WrittenNote>>();
        AccompanimentPass.Expand(score, part, additions);
        var placements = part.Phrases ?? [];
        for (int index = 0; index < placements.Length; index++)
        {
            var placement = placements[index];
            try
            {
                ExpandPlacement(score, part.Name, placement, index, additions);
            }
            catch (OverflowException)
            {
                throw new MusicDiagnosticException("MUS1201", $"Arithmetic overflow in '{placement.Phrase.Theme}'.",
                    part.Name, placement.Section?.FirstBar ?? placement.Start.Bar);
            }
        }

        var bars = part.Bars.ToDictionary(bar => bar.Number);
        foreach (var (number, notes) in additions)
        {
            if (bars.TryGetValue(number, out BarMir? bar))
            {
                bars[number] = bar with { Notes = bar.Notes.AddRange(notes) };
            }
            else
            {
                bars[number] = new BarMir(number, null, [.. notes]);
            }
        }
        return [.. bars.Values.OrderBy(bar => bar.Number)];
    }

    private static void ExpandPlacement(ScoreMir score, string part, PhrasePlacement placement, int index,
        SortedDictionary<int, List<WrittenNote>> additions)
    {
        Phrase phrase = placement.Phrase;
        Section? section = placement.Section;
        int first = section?.FirstBar ?? 1;
        int count = section?.Bars ?? score.Bars;
        int bar = checked(first - 1 + placement.Start.Bar);
        Duration offset = placement.Start.Offset;
        Duration length = score.Meter.BarLength;

        void Error(string code, string message) =>
            throw new MusicDiagnosticException(code, $"Theme '{phrase.Theme}' {message}", part, bar);

        if (section is not null && score.Sections?.Any(item => ReferenceEquals(item, section)) != true)
        {
            Error("MUS1201", "belongs to a different score.");
        }
        if (placement.Start.Bar < 1 || placement.Start.Bar > count || offset >= length || placement.Repeat < 1)
        {
            Error("MUS1201", "has an invalid start or repeat count.");
        }
        if (string.IsNullOrWhiteSpace(phrase.Theme) || phrase.Steps.IsEmpty || phrase.Stretch == default
            || !float.IsFinite(phrase.Gain) || phrase.Gain <= 0 || !float.IsFinite(phrase.Pan)
            || phrase.Pan is < -1 or > 1 || phrase.Steps.Any(step => step.Value == default))
        {
            Error("MUS1202", "has invalid steps or variation settings.");
        }

        Duration available = length * (count - placement.Start.Bar + 1);
        if (offset + phrase.Length * placement.Repeat > available)
        {
            Error("MUS1201", $"exceeds the written length of '{section?.Name ?? score.Title}'.");
        }

        for (int repetition = 0; repetition < placement.Repeat; repetition++)
        {
            for (int i = 0; i < phrase.Steps.Length; i++)
            {
                int source = phrase.Retrograde ? phrase.Steps.Length - 1 - i : i;
                PhraseStep step = phrase.Steps[source];
                Duration value = step.Value * phrase.Stretch;
                if (step.Pitch is { } pitch)
                {
                    if (!additions.TryGetValue(bar, out var notes))
                    {
                        notes = [];
                        additions.Add(bar, notes);
                    }
                    var origin = new PhraseOrigin(index, repetition, phrase.FirstStep + source);
                    var transformed = Transform(score.Key, phrase, pitch, part, bar);
                    Duration gate = (step.Gate ?? step.Value) * phrase.Stretch;
                    notes.Add(new WrittenNote(offset, transformed, value, gate, step.Velocity * phrase.Gain,
                        phrase.Pan, null, origin));
                }
                // Crossing a bar line holds the same note. Only the next onset moves.
                offset += value;
                while (offset >= length)
                {
                    offset -= length;
                    bar++;
                }
            }
        }
    }

    private static NotePitch Transform(Key key, Phrase phrase, NotePitch pitch, string part, int bar)
    {
        var pivot = phrase.InvertAround;
        Pitch result;
        if (pitch is { Relative: { Number: > 0 } degree, Absolute: null }
            && (pivot is null || pivot is { Relative.Number: > 0, Absolute: null }))
        {
            long step = ScaleIndex(degree);
            if (pivot?.Relative is { } axis)
            {
                step = 2 * ScaleIndex(axis) - step;
            }
            step += phrase.DiatonicSteps;
            // Floor division keeps downward transpositions in the previous octave.
            int withinOctave = (int)((step % 7 + 7) % 7);
            var moved = new Degree(withinOctave + 1, checked((int)((step - withinOctave) / 7)));
            result = key.Resolve(moved);
        }
        else if (pitch is { Absolute: { } absolute, Relative: null } && phrase.DiatonicSteps == 0
            && (pivot is null || pivot is { Absolute: not null, Relative: null }))
        {
            result = absolute;
            if (pivot?.Absolute is { } axis)
            {
                result = new Pitch(checked((int)(2L * axis.Midi - absolute.Midi)));
            }
        }
        else
        {
            throw new MusicDiagnosticException("MUS1203",
                $"Invalid pitch or incompatible transformation in '{phrase.Theme}'. Use like pitches for inversion and degrees for diatonic steps.",
                part, bar);
        }
        return result + phrase.Transpose;
    }

    private static long ScaleIndex(Degree degree) => degree.Octave * 7L + degree.Number - 1;
}
