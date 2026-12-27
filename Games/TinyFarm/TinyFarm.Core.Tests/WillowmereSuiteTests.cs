using Aurelian.Audio;
using Aurelian.Musica;
using NAudio.Midi;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class WillowmereSuiteTests
{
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
