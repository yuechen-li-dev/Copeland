using System.Collections.Immutable;

namespace Aurelian.Musica;

/// <summary>Zero-based time and low-to-high voice. Gate is measured in pattern steps.</summary>
public readonly record struct Hit(int Step, int Voice, Duration Gate, float Velocity = 1)
{
    public const int All = -1;
    public const int Root = -2;
    public const int Fifth = -3;
}

/// <summary>One cycle stretches to each change, including partial bars.</summary>
public sealed record Pattern(string Name, int Steps, ImmutableArray<Hit> Hits)
{
    public static Pattern Rest { get; } = new("Rest", 1, []);
    public static Pattern Block { get; } = new("Block", 1, [new(0, Hit.All, 1)]);
    public static Pattern Bass { get; } = new("Root and fifth", 2, [new(0, Hit.Root, 1), new(1, Hit.Fifth, 1, .76f)]);
    public static Pattern Waltz { get; } = new("Waltz", 3,
        [new(0, 0, 2), new(1, 1, 1, .75f), new(1, 2, 1, .7f), new(2, 1, 1, .6f), new(2, 2, 1, .6f)]);
    public static Pattern Alberti { get; } = new("Alberti", 4,
        [new(0, 0, 1), new(1, 2, 1, .7f), new(2, 1, 1, .85f), new(3, 2, 1, .7f)]);
    public static Pattern Arpeggio { get; } = new("Arpeggio", 4,
        [new(0, 0, 4), new(1, 1, 2, .8f), new(2, 2, 2, .9f), new(3, 1, 1, .7f)]);
}

public sealed record PatternOverride(Section Section, Pattern Pattern);
public sealed record HarmonyOrigin(int Slot, int Hit, int Voice);

public sealed record Accompaniment(Pattern Pattern, Voicing Voicing, float Gain = 1, float Pan = 0)
{
    public ImmutableArray<PatternOverride> Overrides { get; init; } = [];

    public Accompaniment During(Section section, Pattern pattern) =>
        this with { Overrides = Overrides.Add(new PatternOverride(section, pattern)) };
}

internal static class AccompanimentPass
{
    public static ScoreMir Plan(ScoreMir score)
    {
        if (score.Parts.All(part => part.Accompaniment is null))
        {
            return score;
        }
        if (score.Harmony is not { } harmony)
        {
            throw new MusicDiagnosticException("MUS1300", "Set harmony before compiling accompaniment.");
        }
        var parts = score.Parts.ToBuilder();
        for (int i = 0; i < parts.Count; i++)
        {
            PartMir part = parts[i];
            if (part.Accompaniment is not { } settings)
            {
                continue;
            }
            Validate(settings.Pattern, settings, part.Name);
            var seen = new HashSet<Section>();
            foreach (var item in settings.Overrides)
            {
                if (score.Sections?.Any(section => ReferenceEquals(section, item.Section)) != true
                    || !seen.Add(item.Section))
                {
                    throw new MusicDiagnosticException("MUS1304", "Unknown or repeated pattern section.", part.Name);
                }
                Validate(item.Pattern, settings, part.Name);
            }
            parts[i] = part with { Voicings = VoiceLeading.Plan(harmony, settings.Voicing, part.Name) };
        }
        return score with { Parts = parts.ToImmutable() };
    }

    private static void Validate(Pattern pattern, Accompaniment settings, string part)
    {
        if (string.IsNullOrWhiteSpace(pattern.Name) || pattern.Steps < 1 || pattern.Hits.IsDefault
            || !float.IsFinite(settings.Gain) || settings.Gain <= 0
            || !float.IsFinite(settings.Pan) || Math.Abs(settings.Pan) > 1
            || pattern.Hits.Any(hit => hit.Step < 0 || hit.Step >= pattern.Steps || hit.Gate == default
                || hit.Voice < Hit.Fifth || hit.Voice >= settings.Voicing.Voices
                || !float.IsFinite(hit.Velocity) || hit.Velocity is <= 0 or > 1 || hit.Velocity * settings.Gain > 1))
        {
            throw new MusicDiagnosticException("MUS1304", $"Invalid pattern or mix settings for '{pattern.Name}'.", part);
        }
    }

    public static void Expand(ScoreMir score, PartMir part, SortedDictionary<int, List<WrittenNote>> additions)
    {
        if (part.Accompaniment is not { } settings || score.Harmony is not { } chart || part.Voicings is not { } plan)
        {
            return;
        }
        foreach (var slot in chart)
        {
            int first = slot.Position.Bar;
            var change = settings.Overrides.FirstOrDefault(item =>
                first >= item.Section.FirstBar && first < item.Section.FirstBar + item.Section.Bars);
            Pattern pattern = change?.Pattern ?? settings.Pattern;
            var pitches = plan[slot.Index].Pitches;
            Duration step = slot.Length / pattern.Steps;
            for (int i = 0; i < pattern.Hits.Length; i++)
            {
                Hit hit = pattern.Hits[i];
                int bar = first;
                Duration offset = slot.Position.Offset + step * hit.Step;
                while (offset >= score.Meter.BarLength)
                {
                    offset -= score.Meter.BarLength;
                    bar++;
                }
                int selected = hit.Voice switch
                {
                    Hit.Root => FirstMember(pitches, slot.PitchClasses[0]),
                    Hit.Fifth => FirstMember(pitches, slot.PitchClasses[2]),
                    _ => hit.Voice
                };
                if (!additions.TryGetValue(bar, out var notes))
                {
                    notes = [];
                    additions.Add(bar, notes);
                }
                for (int voice = 0; voice < pitches.Length; voice++)
                {
                    if (selected == Hit.All || selected == voice)
                    {
                        var origin = new HarmonyOrigin(slot.Index, i, voice);
                        notes.Add(new WrittenNote(offset, new Pitch(pitches[voice]), null, step * hit.Gate,
                            settings.Gain * hit.Velocity, settings.Pan, null, Harmony: origin));
                    }
                }
            }
        }
    }

    private static int FirstMember(ImmutableArray<int> pitches, int pitchClass)
    {
        for (int i = 0; i < pitches.Length; i++)
        {
            if (pitches[i] % 12 == pitchClass)
            {
                return i;
            }
        }
        throw new InvalidOperationException("Incomplete voicing.");
    }
}
