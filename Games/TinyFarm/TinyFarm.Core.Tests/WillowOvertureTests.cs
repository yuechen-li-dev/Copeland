using Aurelian.Musica;
using NAudio.Midi;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class WillowOvertureTests
{
    [Fact]
    public void EveryNoteHasASourceAndEverySectionHasAnExportedMarker()
    {
        var music = WillowOverture.Compile();
        Assert.Equal(new Duration(192), music.Length);
        Assert.Equal(841, music.Performance.Length);
        Assert.Equal(6, music.Score.Parts.Length);
        Assert.Equal(8, music.Score.Sections!.Value.Length);

        byte[] midi = music.ToMidi();
        Assert.Equal(midi, WillowOverture.Compile().ToMidi());
        using var stream = new MemoryStream(midi);
        var file = new MidiFile(stream, true);
        Assert.Equal(7, file.Tracks);
        int beat = file.DeltaTicksPerQuarterNote;
        var markers = file.Events[0].OfType<TextEvent>().Where(item => item.MetaEventType == MetaEventType.Marker);
        Assert.Equal(music.Score.Sections.Value.Select(section => section.Name), markers.Select(marker => marker.Text));
        Assert.Equal(Enumerable.Range(0, 8).Select(i => 24L * i * beat), markers.Select(marker => marker.AbsoluteTime));

        for (int i = 0; i < music.Score.Parts.Length; i++)
        {
            PartMir part = music.Score.Parts[i];
            var notes = music.Performance.Where(note => note.Part == part.Name).OrderBy(note => note.Start).ToArray();
            var track = file.Events[i + 1];
            var attacks = track.OfType<NoteOnEvent>().ToArray();
            Assert.Equal(notes.Length, attacks.Length);
            Assert.Equal(192L * beat, track.Last().AbsoluteTime);
            for (int n = 0; n < notes.Length; n++)
            {
                var note = notes[n];
                var origin = Assert.IsType<PhraseOrigin>(note.Origin);
                var placement = part.Phrases!.Value[origin.Placement];
                int source = origin.Step - placement.Phrase.FirstStep;
                Assert.NotNull(placement.Phrase.Steps[source].Pitch);
                Assert.InRange(origin.Repetition, 0, placement.Repeat - 1);
                Assert.Equal(note.Pitch.Midi, attacks[n].NoteNumber);
                Assert.Equal((long)Math.Round(note.Start.ToBeats() * beat), attacks[n].AbsoluteTime);
                Assert.Equal((int)Math.Round(note.Gate.ToBeats() * beat), attacks[n].NoteLength);
            }
        }
    }
}
