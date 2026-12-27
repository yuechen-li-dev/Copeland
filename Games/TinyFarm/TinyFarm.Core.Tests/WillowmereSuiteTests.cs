using Aurelian.Audio;
using Aurelian.Musica;
using Aurelian.Musica.Counterpoint;
using NAudio.Midi;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class WillowmereSuiteTests
{
    [Fact]
    public void SpringStudyKeepsEveryOriginalAttackAndAddsAnIndependentCello()
    {
        var bank = WillowmereSuite.Load();
        var original = WillowmereSuite.Spring(bank);
        var (study, trace) = WillowmereSuite.SpringCounterpoint(bank);
        Assert.Equal(study.ToMidi(), WillowmereSuite.SpringCounterpoint(bank).Music.ToMidi());
        foreach (var part in original.Score.Parts)
        {
            var id = new AudioAssetId(part.Name);
            var before = original.PreparePart(part.Name, id);
            var after = study.PreparePart(part.Name, id);
            Assert.True(before.Samples.AsSpan().SequenceEqual(after.Samples), part.Name);
        }

        var cello = study.Performance.Where(n => n.Part == "Cello").ToArray();
        Assert.Equal(trace.Select(d => d.Midi), cello.Select(n => n.Pitch.Midi));
        Assert.Contains(cello, n => !original.Performance.Any(wind =>
            wind.Part is "Flute" or "Clarinet" && wind.Position == n.Position));
        Assert.Contains(trace, d => d.Partner == null);
        Assert.Contains(trace, d => d.Midi != d.Candidates[0].Midi);
        Assert.Equal(50, trace[^1].Midi);
        foreach (var decision in trace)
        {
            var position = decision.Cue.At;
            string lead = position.Bar is >= 9 and <= 12 ? "Clarinet" : "Flute";
            Duration time = position.FromStart(original.Score.Meter);
            var partner = original.Performance.SingleOrDefault(n =>
            {
                Duration start = n.Position.FromStart(original.Score.Meter);
                return n.Part == lead && start <= time && time < start + n.Expression!.WrittenGate;
            });
            Assert.Equal(partner?.Pitch.Midi, decision.Partner);
            Assert.Equal(decision.Candidates.MaxBy(c => c.Utility)!.Midi, decision.Midi);
        }
    }

    [Fact]
    public void AnswerHearsTheExactWrittenMelodyIncludingNonChordTonesAndRests()
    {
        var score = new Score("Answer", Key.DMajor, Meter.FourFour, 100, 1);
        score.SetHarmony(1);
        var wind = score.Part("Wind", MusicTone.Pipe).Bar(1);
        wind.At(0, new Pitch(71), 2);
        wind.At(3, new Pitch(69), 1);
        var line = new Line("Bow", 48, 60, [
            new(new Position(1, 0), 1, 55, .5f),
            new(new Position(1, 1), 1, 55, .5f),
            new(new Position(1, 2), 1, 55, .5f),
            new(new Position(1, 3), 1, 55, .5f)
        ]);
        var trace = Duet.Answer(score, line, _ => true);
        Assert.Equal(new int?[] { 71, 71, null, 69 }, trace.Select(d => d.Partner));
        Assert.Throws<ArgumentException>(() => Duet.Answer(score, line, _ => false));
        Assert.Throws<ArgumentException>(() => Duet.Answer(score, line with { Name = "Wind" }, _ => true));
        wind.At(1, new Pitch(64), 1);
        Assert.Throws<ArgumentException>(() => Duet.Answer(score, line, _ => true));
    }

    [Fact]
    public void SeasonalVariationsRetainTheWillowThemeThroughTheCompleteCompilerAndMidiWriter()
    {
        var bank = WillowmereSuite.Load();
        CompiledScore[] suite = [WillowmereSuite.Spring(bank), WillowmereSuite.Summer(bank),
            WillowmereSuite.Autumn(bank), WillowmereSuite.Winter(bank)];
        Assert.Equal(4, suite.Select(m => m.Score.Bpm).Distinct().Count());
        Assert.Equal(3, suite.Select(m => m.Score.Meter).Distinct().Count());
        var theme = suite[0].Score.Parts[0].Phrases!.Value[0].Phrase;
        foreach (var movement in suite)
        {
            var lead = movement.Score.Parts[0];
            var statement = lead.Phrases!.Value[0].Phrase;
            Assert.Equal("Willowmere", statement.Theme);
            Assert.Equal(theme.Steps, statement.Steps);
            Assert.Contains(movement.Performance, n => n.Harmony != null);
            Assert.All(movement.Performance, n =>
            {
                Assert.Equal("Village", n.Instrument?.Bank);
                Assert.NotNull(n.Expression);
            });
            using var file = new MemoryStream(movement.ToMidi());
            var midi = new MidiFile(file, true);
            for (int i = 0; i < movement.Score.Parts.Length; i++)
            {
                var part = movement.Score.Parts[i];
                var emitted = midi.Events[i + 1].OfType<NoteOnEvent>().ToArray();
                var written = movement.Performance.Where(n => n.Part == part.Name);
                Assert.Equal(written.Select(n => n.Pitch.Midi).Order(), emitted.Select(n => n.NoteNumber).Order());
                Assert.All(emitted, e => Assert.Equal(part.Tone == MusicTone.Percussion, e.Channel == 10));
            }
        }
        Assert.Equal(new Duration(2), suite[3].Score.Parts[0].Phrases!.Value[0].Phrase.Stretch);
        Assert.Contains(suite[1].Performance, n => n.Tone == MusicTone.Percussion && n.Instrument?.Variation == 1);
    }
}
