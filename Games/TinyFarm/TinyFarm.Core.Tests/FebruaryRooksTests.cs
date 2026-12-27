using Aurelian.Musica;
using Aurelian.Musica.Counterpoint;
using NAudio.Midi;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class FebruaryRooksTests
{
    [Fact]
    public void GeneratedLinesReplayExactlyAndEveryTrackSurvivesMidiExport()
    {
        var (music, trace) = FebruaryRooks.Compose(Strategy.Dominatus);
        var again = FebruaryRooks.Compose(Strategy.Dominatus);
        Assert.Equal(music.ToMidi(), again.Music.ToMidi());
        Assert.Equal(music.Inspect(), again.Music.Inspect());
        Assert.Equal(307, trace.Length);
        Assert.All(trace, decision =>
        {
            var winner = decision.Candidates.MaxBy(candidate => candidate.Utility)!;
            Assert.Equal(decision.Midi, winner.Midi);
            Assert.True(winner.Utility > 0);
        });

        using var stream = new MemoryStream(music.ToMidi());
        var file = new MidiFile(stream, true);
        Assert.Equal(5, file.Tracks);
        for (int i = 0; i < 4; i++)
        {
            var part = music.Score.Parts[i];
            var written = music.Performance.Where(note => note.Part == part.Name).OrderBy(note => note.Start).ToArray();
            var decoded = file.Events[i + 1].OfType<NoteOnEvent>().ToArray();
            Assert.Equal(written.Length, decoded.Length);
            for (int j = 0; j < written.Length; j++)
            {
                Assert.Equal(written[j].Pitch.Midi, decoded[j].NoteNumber);
                Assert.Equal(written[j].Start.ToBeats() * file.DeltaTicksPerQuarterNote, decoded[j].AbsoluteTime);
                Assert.Equal(written[j].Gate.ToBeats() * file.DeltaTicksPerQuarterNote, decoded[j].NoteLength);
            }
        }
    }

    [Fact]
    public void PartnerChangesPitchChoicesWithTheSameBackingRhythmsAndContours()
    {
        var duet = FebruaryRooks.Compose(Strategy.Dominatus);
        var isolated = FebruaryRooks.Compose(Strategy.DominatusSolo);
        var control = FebruaryRooks.Compose(Strategy.NearestChordTone);
        Assert.All(isolated.Trace, note => Assert.Null(note.Partner));
        Assert.Contains(duet.Trace, note => note.Partner.HasValue);
        foreach (var other in new[] { isolated, control })
        {
            Assert.Equal(duet.Trace.Select(item => item.Cue), other.Trace.Select(item => item.Cue));
            Assert.Equal(duet.Music.Performance.Where(n => n.Harmony != null),
                other.Music.Performance.Where(n => n.Harmony != null));
            Assert.True(duet.Trace.Zip(other.Trace).Count(pair => pair.First.Midi != pair.Second.Midi) >= 80);
        }

        int ornaments = 0;
        foreach (var voice in duet.Trace.GroupBy(item => item.Voice))
        {
            var notes = voice.ToArray();
            for (int i = 0; i < notes.Length; i++)
            {
                var note = notes[i];
                var slot = duet.Music.Score.Harmony!.Value[note.Slot];
                if (!slot.PitchClasses.Contains(note.Midi % 12))
                {
                    ornaments++;
                    Assert.True(note.Cue.Ornament);
                    Assert.InRange(Math.Abs(note.Midi - notes[i - 1].Midi), 1, 2);
                    Assert.InRange(Math.Abs(note.Midi - notes[i + 1].Midi), 1, 2);
                    var next = duet.Music.Score.Harmony.Value[notes[i + 1].Slot];
                    Assert.Contains(notes[i + 1].Midi % 12, next.PitchClasses);
                }
            }
        }
        Assert.True(ornaments > 0);
    }

    [Fact]
    public void OverlapsAndImpossibleCadencesFailBeforeScoring()
    {
        var score = new Score("Validation", Key.DMajor, Meter.FourFour, 100, 1);
        score.SetHarmony(1);
        var first = new Cue(new Position(1, 0), 2, 50, .7f);
        var low = new Line("Low", 48, 52, [first, first]);
        var high = new Line("High", 64, 76, []);
        Assert.Throws<ArgumentException>(() => Duet.Generate(score, low, high, Strategy.Dominatus));
        var invalid = low with { Cues = [first with { CadenceMember = 1 }] };
        Assert.Throws<ArgumentException>(() => Duet.Generate(score, invalid, high, Strategy.Dominatus));
    }
}
