using Aurelian.Audio;
using NAudio.Midi;
using Xunit;
using static Aurelian.Musica.Duration;
using static Aurelian.Musica.PhraseStep;

namespace Aurelian.Musica.Tests;

public sealed class PhraseTests
{
    [Fact]
    public void VariationsShareSourceButKeepIndependentRhythmPitchAndLineage()
    {
        var theme = new Phrase("Call", Note(1, 1, .8f), Rest(Eighth), Note(3, Eighth, .6f, Quarter));
        var reply = theme with
        {
            Variation = "Answer",
            InvertAround = new Degree(1),
            Retrograde = true,
            Stretch = new Duration(1, 2),
            Gain = .5f,
            Pan = .25f
        };
        var score = new Score("Echo", Key.DMajor, Meter.FourFour, 120, 1);
        Part pipe = score.Part("Pipe", MusicTone.Pipe);
        pipe.Play(1, theme);
        pipe.Play(1, reply, repeat: 2, offset: 2);
        var compiled = MusicCompiler.Compile(score);
        Assert.Equal(theme.Steps, reply.Steps);
        Assert.Equal(2, theme.Length.ToBeats());
        Assert.Equal(Quarter, reply.Length);
        Assert.Equal([62, 66, 59, 62, 59, 62], compiled.Performance.Select(note => note.Pitch.Midi));
        var firstReply = compiled.Performance[2];
        Assert.Equal(Eighth, firstReply.Gate);
        Assert.Equal(.3f, firstReply.Velocity);
        Assert.Equal(.25f, firstReply.Pan);
        Assert.Equal(new Duration(5, 2), compiled.Performance[3].Start);
        Assert.Equal(new PhraseOrigin(1, 1, 2), compiled.Performance[4].Origin);
        Assert.Equal(new PhraseOrigin(0, 0, 0), compiled.Performance[0].Origin);
        Assert.Contains("Answer", compiled.Inspect());
    }

    [Fact]
    public void FragmentsAndTripletsCrossBarLinesWithoutRetriggeringHeldNotes()
    {
        var source = new Phrase("Steps", Rest(1), Note(1, Eighth.Triplet()), Note(2, Eighth.Triplet()), Rest(1));
        var motif = source.Fragment(1, 2) with { Stretch = new Duration(3, 2), DiatonicSteps = -1 };
        var score = new Score("Bridge", Key.DMajor, new Meter(3, 8), 100, 2);
        Part mallet = score.Part("Mallet", MusicTone.Mallet);
        mallet.Play(1, motif, offset: new Duration(5, 4));
        mallet.Bar(2).At(1, new Pitch(67), Quarter);
        var music = MusicCompiler.Compile(score);
        Assert.Equal(3, music.Performance.Length);
        var leading = Assert.Single(music.Performance, note => note.Pitch.Midi == 61);
        Assert.Equal(Eighth, leading.Gate);
        Assert.Equal(new PhraseOrigin(0, 0, 1), leading.Origin);
        var tonic = Assert.Single(music.Performance, note => note.Pitch.Midi == 62);
        Assert.Equal(new Position(2, Sixteenth), tonic.Position);
        Assert.Equal(new PhraseOrigin(0, 0, 2), tonic.Origin);
    }

    [Fact]
    public void AbsoluteInversionAndChromaticTranspositionWorkWithSectionMarkers()
    {
        var score = new Score("Two", Key.DMajor, Meter.ThreeFour, 100, 4);
        var opening = score.Section("Opening", 2);
        var returnHome = score.Section("Return", 2);
        var part = score.Part("Bass", MusicTone.Bass);
        var phrase = new Phrase("Turn", new PhraseStep(new Pitch(61), 1), new PhraseStep(new Pitch(64), 2));
        part.Play(opening, phrase, bar: 2);
        part.Play(returnHome, phrase with
        {
            InvertAround = new Pitch(61),
            Transpose = Interval.Octave,
            Stretch = 2
        });
        var music = MusicCompiler.Compile(score);
        Assert.Equal([61, 64, 73, 70], music.Performance.Select(note => note.Pitch.Midi));
        Assert.Equal(new Duration(4), music.Performance[^1].Gate);
        using var bytes = new MemoryStream(music.ToMidi());
        var file = new MidiFile(bytes, true);
        var markers = file.Events[0].OfType<TextEvent>().Where(item => item.MetaEventType == MetaEventType.Marker).ToList();
        Assert.Equal(["Opening", "Return"], markers.Select(marker => marker.Text));
        Assert.Equal([0L, 6L * file.DeltaTicksPerQuarterNote], markers.Select(marker => marker.AbsoluteTime));
        Assert.Equal(12L * file.DeltaTicksPerQuarterNote, file.Events[0].Last().AbsoluteTime);
    }

    [Fact]
    public void InvalidPlacementAndIncompatiblePitchDomainsFailWithMusicalContext()
    {
        var theme = new Phrase("Call", Note(3, 1));
        void Reject(Phrase phrase, string code, int repeat = 1)
        {
            var score = new Score("Boundaries", Key.DMajor, Meter.ThreeFour, 90, 2);
            var first = score.Section("First", 1);
            score.Section("Second", 1);
            score.Part("Pipes", MusicTone.Pipe).Play(first, phrase, repeat: repeat);
            var error = Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score));
            Assert.Equal(code, error.Code);
            Assert.Equal("Pipes", error.Part);
            Assert.Equal(1, error.Bar);
        }
        Reject(theme, "MUS1201", repeat: 4);
        Reject(theme, "MUS1201", repeat: 0);
        Reject(theme with { Stretch = 0 }, "MUS1202");
        Reject(theme with { InvertAround = new Pitch(60) }, "MUS1203");
        Reject(theme with { Transpose = new Interval(70) }, "MUS1104");
        Reject(theme with { Gain = 2 }, "MUS1103");
        Assert.Throws<ArgumentOutOfRangeException>(() => theme.Fragment(0, 2));
    }

    [Fact]
    public void NamedSectionsMustBelongToTheScoreAndCoverItExactly()
    {
        var score = new Score("Sections", Key.DMajor, Meter.ThreeFour, 90, 2);
        var part = score.Part("Lead", MusicTone.Pipe);
        var opening = score.Section("Opening", 1);
        Assert.Equal("MUS1200", Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score)).Code);
        score.Section("Finale", 1);
        part.Play(opening with { }, new Phrase("Foreign", Note(1, 1)));
        Assert.Equal("MUS1201", Assert.Throws<MusicDiagnosticException>(() => MusicCompiler.Compile(score)).Code);
    }
}
