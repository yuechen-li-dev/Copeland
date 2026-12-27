using Aurelian.Audio;
using Xunit;

namespace Aurelian.Musica.Tests;

public sealed class AccompanimentTests
{
    private static Score Chart(int bars) => new("Chart", new Key(PitchClass.C, Mode.Major), Meter.FourFour, 90, bars);

    [Fact]
    public void CommonTonesStayInTheirVoicesAndPinsPropagateBackwards()
    {
        Score score = Chart(2);
        score.SetHarmony(1, 6);
        var range = new Voicing(48, 81);
        var low = VoiceLeading.Plan(score.Harmony, range.Pin(1, 48, 52, 57));
        var high = VoiceLeading.Plan(score.Harmony, range.Pin(1, 60, 64, 69));
        Assert.Equal([48, 52, 55], low[0].Pitches.ToArray());
        Assert.Equal([60, 64, 67], high[0].Pitches.ToArray());
        Assert.Equal([60, 64, 69], high[1].Pitches.ToArray());
    }

    [Fact]
    public void SeventhInversionsAndBorrowedChordsRetainTheirSpelling()
    {
        Score score = Chart(2);
        score.SetHarmony(new Change(2, Quality: ChordQuality.Major7, Inversion: 2, Alteration: -1),
            new Change(5, Quality: ChordQuality.Dominant7, Inversion: 3));
        Assert.Equal([1, 5, 8, 0], score.Harmony[0].PitchClasses.ToArray());
        var part = score.Part("Keys", MusicTone.Mallet);
        part.Accompany(new(Pattern.Block, new Voicing(45, 79, 4)));
        var music = MusicCompiler.Compile(score);
        Assert.Equal(8, music.Performance.Length);
        Assert.Equal(8, music.Performance[0].Pitch.Midi % 12);
        Assert.Equal(5, music.Performance[4].Pitch.Midi % 12);
        Assert.Contains("\"Voicings\"", music.Inspect());
        Assert.Equal(music.ToMidi(), MusicCompiler.Compile(score).ToMidi());
    }

    [Fact]
    public void PartialAndTiedChangesMergeWithPhrasesAndDirectNotes()
    {
        Score score = Chart(3);
        var opening = score.Section("Begin", 2);
        score.Section("End", 1);
        score.SetHarmony(new Change(1, 2), new Change(5, 6), new Change(1, Inversion: 1));
        var part = score.Part("Harp", MusicTone.Pluck);
        part.Accompany(new Accompaniment(Pattern.Bass, new Voicing(48, 72)).During(opening, Pattern.Alberti));
        part.Play(1, new Phrase("Answer", PhraseStep.Note(7, 1)));
        part.Bar(2).At(0, new Pitch(81), 1);
        var music = MusicCompiler.Compile(score);
        var notes = music.Performance.Where(note => note.Harmony != null).ToArray();
        Assert.Equal(12, music.Performance.Length);
        Assert.Equal(new Position(2, 1), notes[6].Position);
        Assert.Equal(new Duration(3, 2), notes[6].Gate);
        Assert.Equal(new HarmonyOrigin(1, 2, 1), notes[6].Harmony);
        Assert.Equal(0, notes[8].Pitch.Midi % 12);
        Assert.Equal(7, notes[9].Pitch.Midi % 12);
        Assert.Single(music.Performance, note => note.Origin != null);
    }

    [Fact]
    public void InvalidChartAndImpossiblePlansAreDiagnosed()
    {
        Score score = Chart(2);
        var part = score.Part("Quiet", MusicTone.Pluck);
        var settings = new Accompaniment(Pattern.Waltz, new Voicing(48, 72));
        part.Accompany(settings);
        Assert.Equal("MUS1300", Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score)).Code);
        Assert.Equal("MUS1300", Assert.Throws<MusicDiagnosticException>(() => score.SetHarmony(1)).Code);
        Assert.Equal("MUS1301", Assert.Throws<MusicDiagnosticException>(() => score.SetHarmony(1, new Change(5, Inversion: 3))).Code);
        score.SetHarmony(1, 5);
        part.Accompany(settings with { Voicing = new Voicing(50, 49) });
        Assert.Equal("MUS1302", Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score)).Code);
        part.Accompany(settings with { Voicing = settings.Voicing.Pin(1, 55, 62, 59) });
        var error = Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score));
        Assert.Equal("MUS1303", error.Code);
        Assert.Equal(2, error.Bar);
        part.Accompany(settings with { Pattern = new Pattern("Oops", 3, [new Hit(3, 0, 1)]) });
        Assert.Equal("MUS1304", Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score)).Code);
    }
}
