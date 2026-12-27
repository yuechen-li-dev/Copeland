using Aurelian.Audio;
using NAudio.Midi;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class AshDuetTests
{
    [Fact]
    public void EachGuitarSurvivesIndependentMidiDecodingWithItsOwnPhrasing()
    {
        var music = AshDuet.Compile();
        using var stream = new MemoryStream(music.ToMidi());
        var midi = new MidiFile(stream, true);
        Assert.Equal(3, midi.Tracks);
        Assert.Equal(2, music.Score.Parts.Length);
        Assert.Equal(6, midi.Events[0].OfType<TextEvent>().Count(item => item.MetaEventType == MetaEventType.Marker));
        for (int i = 0; i < 2; i++)
        {
            var part = music.Score.Parts[i];
            Assert.Equal(MusicTone.SteelString, part.Tone);
            var written = music.Performance.Where(note => note.Part == part.Name).OrderBy(note => note.Start).ToArray();
            var track = midi.Events[i + 1];
            Assert.All(track.OfType<PatchChangeEvent>(), patch => Assert.Equal(25, patch.Patch));
            var attacks = track.OfType<NoteOnEvent>().ToArray();
            Assert.Equal(written.Length, attacks.Length);
            Assert.Equal(192L * midi.DeltaTicksPerQuarterNote, track.Last().AbsoluteTime);
            for (int n = 0; n < written.Length; n++)
            {
                var note = written[n];
                Assert.NotNull(note.Origin);
                Assert.Equal(i == 0, note.Pan < 0);
                Assert.Equal(note.Pitch.Midi, attacks[n].NoteNumber);
                Assert.Equal((long)Math.Round(note.Start.ToBeats() * midi.DeltaTicksPerQuarterNote), attacks[n].AbsoluteTime);
                Assert.Equal((int)Math.Round(note.Gate.ToBeats() * midi.DeltaTicksPerQuarterNote), attacks[n].NoteLength);
            }
        }
    }

    [Fact]
    public void RoomIsContinuousAcrossBlocksAndTheStemsReconstructTheDuet()
    {
        var west = new float[48_000];
        var east = new float[48_000];
        west[0] = .5f;
        east[139] = -.35f;
        var mix = west.Zip(east, (a, b) => a + b).ToArray();
        var output = DuetRoom.Process([mix[..3012], mix[3012..]]).SelectMany(block => block).ToArray();
        float[] a = DuetRoom.Process([west]).Single();
        float[] b = DuetRoom.Process([east]).Single();
        Assert.Contains(output.Skip(3012), sample => Math.Abs(sample) > .001);
        for (int i = 0; i < output.Length; i++)
        {
            Assert.InRange(Math.Abs(output[i] - a[i] - b[i]), 0, 1e-6f);
        }
    }
}
