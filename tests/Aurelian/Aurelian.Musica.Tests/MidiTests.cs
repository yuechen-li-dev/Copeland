using Aurelian.Audio;
using NAudio.Midi;
using Xunit;

namespace Aurelian.Musica.Tests;

public sealed class MidiTests
{
    [Fact]
    public void IndependentReaderRecoversConductorTracksTripletsAndClippedRelease()
    {
        var score = new Score("Waltz", Key.DMajor, Meter.ThreeFour, 90, 2);
        Bar melody = score.Part("Pipe", MusicTone.Pipe).Bar(1);
        for (int step = 1; step <= 3; step++)
        {
            melody.Play(new Degree(step), Duration.Eighth.Triplet(), .5f);
        }
        melody.Rest(2);
        score.Part("Bells", MusicTone.Mallet).Bar(2).At(2, new Pitch(69), 2);
        var compiled = MusicCompiler.Compile(score);
        byte[] bytes = compiled.ToMidi();
        Assert.Equal(bytes, compiled.ToMidi());
        using var stream = new MemoryStream(bytes);
        var midi = new MidiFile(stream, true);
        Assert.Equal(1, midi.FileFormat);
        Assert.Equal(3, midi.Tracks);
        int beat = midi.DeltaTicksPerQuarterNote;
        Assert.Equal(9600, beat);
        var conductor = midi.Events[0];
        Assert.Equal(666667, Assert.Single(conductor.OfType<TempoEvent>()).MicrosecondsPerQuarterNote);
        Assert.Equal(2, Assert.Single(conductor.OfType<KeySignatureEvent>()).SharpsFlats);
        Assert.Equal("3/4", Assert.Single(conductor.OfType<TimeSignatureEvent>()).TimeSignature);
        Assert.Equal(73, Assert.Single(midi.Events[1].OfType<PatchChangeEvent>()).Patch);
        var notes = midi.Events[1].OfType<NoteOnEvent>().ToArray();
        Assert.Equal([62, 64, 66], notes.Select(note => note.NoteNumber));
        Assert.Equal([0L, beat / 3, 2 * beat / 3], notes.Select(note => note.AbsoluteTime));
        Assert.All(notes, note =>
        {
            Assert.Equal(64, note.Velocity);
            Assert.Equal(beat / 3, note.NoteLength);
        });
        var last = Assert.Single(midi.Events[2].OfType<NoteOnEvent>());
        Assert.Equal(5 * beat, last.AbsoluteTime);
        Assert.Equal(beat, last.NoteLength);
        for (int track = 0; track < midi.Tracks; track++)
        {
            Assert.Equal(6 * beat, midi.Events[track].Last().AbsoluteTime);
        }
    }

    [Fact]
    public void SimultaneousPanAndPitchConflictsGetIndependentChannels()
    {
        var score = new Score("Echo", Key.DMajor, Meter.FourFour, 110, 1);
        Bar bar = score.Part("Bells", MusicTone.Mallet).Bar(1);
        bar.At(0, new Pitch(60), 2, pan: -1);
        bar.At(0, new Pitch(64), 1, pan: -1);
        bar.At(0, new Pitch(67), 1, pan: 1);
        bar.At(1, new Pitch(60), 2, pan: -1);
        bar.At(2, new Pitch(60), 1, pan: -1);
        using var stream = new MemoryStream(MusicCompiler.Compile(score).ToMidi());
        var midi = new MidiFile(stream, true);
        var notes = midi.Events[1].OfType<NoteOnEvent>().ToArray();
        Assert.Equal(notes[0].Channel, notes[1].Channel);
        Assert.NotEqual(notes[0].Channel, notes[2].Channel);
        Assert.NotEqual(notes[0].Channel, notes[3].Channel);
        Assert.Equal(notes[0].Channel, notes[4].Channel);
        Assert.Equal(2 * midi.DeltaTicksPerQuarterNote, notes[0].NoteLength);
    }

    [Fact]
    public void MidiLimitationsFailExplicitlyAndDoNotBlockNativeRendering()
    {
        var score = new Score("Cluster", Key.DMajor, Meter.ThreeFour, 120, 1);
        var bar = score.Part("Echo", MusicTone.Pipe).Bar(1);
        for (int i = 0; i < 15; i++)
        {
            bar.At(0, new Pitch(60), 1, .03f);
        }
        using var stream = new MemoryStream(MusicCompiler.Compile(score).ToMidi());
        var midi = new MidiFile(stream, true);
        Assert.DoesNotContain(midi.Events[1].OfType<NoteOnEvent>(), note => note.Channel == 10);
        bar.At(0, new Pitch(60), 1, .03f);
        var compiled = MusicCompiler.Compile(score);
        Assert.Equal("MUS2002", Assert.Throws<MusicDiagnosticException>(compiled.ToMidi).Code);
        Assert.Equal(12_000, compiled.PreparePart("Echo", new("cluster"), 8_000).FrameCount);

        var small = new Score("Short", Key.DMajor, Meter.ThreeFour, 90, 1);
        small.Part("Pipe", MusicTone.Pipe).Bar(1).At(0, new Pitch(60), new Duration(1, 20000));
        Assert.Equal("MUS2001", Assert.Throws<MusicDiagnosticException>(MusicCompiler.Compile(small).ToMidi).Code);
    }
}
