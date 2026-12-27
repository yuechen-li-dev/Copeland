using System.Collections.Immutable;
using Aurelian.Audio;

namespace Aurelian.Musica;

/// <summary>Ordinary C# builds a score. Compilation takes an immutable snapshot.</summary>
public sealed class Score(string title, Key key, Meter meter, int bpm, int bars)
{
    private readonly List<Part> parts = [];
    private readonly List<Section> sections = [];
    private int nextBar = 1;

    public Key Key => key;
    public Meter Meter => meter;
    public int Bpm => bpm;

    public ImmutableArray<HarmonicSlot> Harmony { get; private set; } = [];

    public void SetHarmony(params Change[] changes)
    {
        Harmony = Progression.Resolve(Key, Meter, bars, changes);
    }

    /// <summary>Append a named span. When used, sections must cover the score exactly.</summary>
    public Section Section(string name, int bars)
    {
        var section = new Section(name, nextBar, bars);
        nextBar = checked(nextBar + bars);
        sections.Add(section);
        return section;
    }

    public Part Part(string name, MusicTone tone)
    {
        var part = new Part(name, tone);
        parts.Add(part);
        return part;
    }

    internal ScoreMir Snapshot() => new(title, Key, Meter, Bpm, bars,
        [.. parts.Select(part => part.Snapshot())], sections.Count == 0 ? null : [.. sections],
        Harmony.IsEmpty ? null : Harmony);
}

public sealed class Part(string name, MusicTone tone)
{
    private readonly SortedDictionary<int, Bar> bars = [];
    private readonly List<PhrasePlacement> phrases = [];

    private Accompaniment? accompaniment;

    public void Accompany(Accompaniment settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        accompaniment = settings;
    }

    public void Play(Section section, Phrase phrase, int bar = 1, int repeat = 1, Duration offset = default)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(phrase);
        phrases.Add(new PhrasePlacement(section, new Position(bar, offset), phrase, repeat));
    }

    public void Play(int bar, Phrase phrase, int repeat = 1, Duration offset = default)
    {
        ArgumentNullException.ThrowIfNull(phrase);
        phrases.Add(new PhrasePlacement(null, new Position(bar, offset), phrase, repeat));
    }

    public Bar Bar(int number)
    {
        if (!bars.TryGetValue(number, out Bar? bar))
        {
            bar = new Bar();
            bars.Add(number, bar);
        }
        return bar;
    }

    internal PartMir Snapshot() => new(name, tone,
        [.. bars.Select(item => item.Value.Snapshot(item.Key))], phrases.Count == 0 ? null : [.. phrases], accompaniment);
}

public sealed class Bar
{
    private readonly List<WrittenNote> notes = [];
    private Duration? cursor;

    /// <summary>Advance by the written value. The optional sounding length can overlap the next note.</summary>
    public void Play(NotePitch pitch, Duration value, float velocity = 1, float pan = 0, Duration? gate = null)
    {
        Duration offset = cursor ?? default;
        notes.Add(new WrittenNote(offset, pitch, value, gate ?? value, velocity, pan, null));
        cursor = offset + value;
    }

    public void Rest(Duration value)
    {
        cursor = (cursor ?? default) + value;
    }

    /// <summary>Place a free attack without advancing the written rhythm. Useful for chords and pickups.</summary>
    public void At(Duration offset, NotePitch pitch, Duration gate, float velocity = 1, float pan = 0,
        MusicTone? tone = null)
    {
        notes.Add(new WrittenNote(offset, pitch, null, gate, velocity, pan, tone));
    }

    internal BarMir Snapshot(int number) => new(number, cursor, [.. notes]);
}

public readonly record struct NotePitch(Pitch? Absolute, Degree? Relative)
{
    public static implicit operator NotePitch(Pitch pitch) => new(pitch, null);
    public static implicit operator NotePitch(Degree degree) => new(null, degree);
}

public sealed record WrittenNote(Duration Offset, NotePitch Pitch, Duration? Value, Duration Gate,
    float Velocity, float Pan, MusicTone? Tone, PhraseOrigin? Origin = null, HarmonyOrigin? Harmony = null);

public sealed record BarMir(int Number, Duration? WrittenLength, ImmutableArray<WrittenNote> Notes);
public sealed record PartMir(string Name, MusicTone Tone, ImmutableArray<BarMir> Bars,
    ImmutableArray<PhrasePlacement>? Phrases = null, Accompaniment? Accompaniment = null,
    ImmutableArray<VoicedChord>? Voicings = null);
public sealed record ScoreMir(string Title, Key Key, Meter Meter, int Bpm, int Bars, ImmutableArray<PartMir> Parts,
    ImmutableArray<Section>? Sections = null, ImmutableArray<HarmonicSlot>? Harmony = null);
