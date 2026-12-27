using Aurelian.Audio;
using Aurelian.Games;
using NAudio.Midi;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class FirstFerryTests
{
    [Fact]
    public void ExportedWaltzKeepsEveryAttackAndEndsOnTheLoopBoundary()
    {
        var score = FirstFerryComposition.Compile();
        Assert.Equal(171, score.Performance.Length);
        Assert.Equal(342, score.Events.Length);
        using var stream = new MemoryStream(score.ToMidi());
        var file = new MidiFile(stream, true);
        Assert.Equal(4, file.Tracks);
        int resolution = file.DeltaTicksPerQuarterNote;
        int end = 36 * resolution;
        for (int track = 1; track < file.Tracks; track++)
        {
            string name = score.Score.Parts[track - 1].Name;
            var expected = score.Performance.Where(note => note.Part == name).OrderBy(note => note.Start).ToArray();
            var actual = file.Events[track].OfType<NoteOnEvent>().ToArray();
            Assert.Equal(expected.Length, actual.Length);
            Assert.Equal(end, file.Events[track].Last().AbsoluteTime);
            for (int i = 0; i < actual.Length; i++)
            {
                var note = expected[i];
                long start = (long)Math.Round(note.Start.ToBeats() * resolution);
                long stop = (long)Math.Round((note.Start + note.Gate).ToBeats() * resolution);
                Assert.Equal(note.Pitch.Midi, actual[i].NoteNumber);
                Assert.Equal(start, actual[i].AbsoluteTime);
                Assert.Equal(Math.Min(stop, end) - start, actual[i].NoteLength);
            }
        }
    }

    [Fact]
    public void ScenesRebalanceOneContinuousScoreAcrossTheLoop()
    {
        string directory = Path.Combine(Path.GetTempPath(), "tinyfarm-score-tests", Guid.NewGuid().ToString("N"));
        var output = new NullAudioOutputBackend();
        var app = new TinyFarmApp(legacySaveDirectory: directory, firstFerry: true);
        using var session = new GameSession(app, directory, output);
        session.Activate("start");
        session.Audio.SetBusVolume(AudioBusId.UI, 0);
        session.Audio.SetBusVolume(AudioBusId.Music, 1);
        var resources = session.Context.AudioResources;
        var recording = resources.Get(new("tinyfarm.ferry.recording"));
        var strings = resources.Get(new("tinyfarm.ferry.strings"));
        var tune = resources.Get(new("tinyfarm.ferry.tune"));
        var response = resources.Get(new("tinyfarm.ferry.response"));
        Assert.Equal(24 * 48_000, recording.FrameCount);

        // Present scene changes through the shell without advancing the farming simulation.
        var actors = app.Game.State.MutableActorScenes;
        int player = actors.FindIndex(item => item.Actor == TinyFarmIds.Player);
        void Visit(SceneId scene)
        {
            actors[player] = actors[player] with { Scene = scene };
            session.Advance(TimeSpan.Zero);
        }

        Visit(TinyFarmSceneIds.Farm);
        session.Audio.Update(TimeSpan.FromSeconds(1));
        var initial = output.LastSubmission;
        for (int i = 0; i < initial.Length; i += 137)
        {
            float expected = strings.Samples[i] + tune.Samples[i] + .85f * response.Samples[i];
            Assert.Equal(expected, initial[i], 5);
        }
        var voice = Assert.Single(session.Audio.Inspect().ActiveVoices, v => v.Bus == AudioBusId.Music);
        Visit(TinyFarmSceneIds.Riverside);
        session.Audio.Update(TimeSpan.FromSeconds(1));
        Visit(TinyFarmSceneIds.Riverside);
        session.Audio.Update(TimeSpan.FromSeconds(1));
        session.Audio.Update(TimeSpan.FromSeconds(1));
        for (int i = 0; i < output.LastSubmission.Length; i += 137)
        {
            Assert.Equal(.85f * recording.Samples[3 * 96_000 + i], output.LastSubmission[i], 5);
        }

        Visit(TinyFarmSceneIds.Town);
        session.Audio.Update(TimeSpan.FromSeconds(2));
        session.Audio.Update(TimeSpan.FromSeconds(16));
        for (int i = 0; i < output.LastSubmission.Length; i += 137)
        {
            int index = 6 * 96_000 + i;
            float expected = .64f * strings.Samples[index] + response.Samples[index] + .72f * recording.Samples[index];
            Assert.Equal(expected, output.LastSubmission[i], 5);
            Assert.InRange(Math.Abs(expected), 0, .95f);
        }

        Visit(TinyFarmSceneIds.Farm);
        session.Audio.Update(TimeSpan.FromSeconds(2));
        session.Audio.Update(TimeSpan.FromSeconds(1));
        Assert.True(initial.AsSpan().SequenceEqual(output.LastSubmission));
        Assert.Contains(tune.Samples, sample => sample != 0);
        Assert.Equal(voice.Voice, Assert.Single(session.Audio.Inspect().ActiveVoices).Voice);
    }
}
