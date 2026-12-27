using Aurelian.Audio;
using Xunit;

namespace Aurelian.Musica.Tests;

public sealed class AdaptiveMusicTests
{
    private static PreparedMovement Study(int bpm = 99, int rate = 8000)
    {
        var score = new Score("Windows", Key.DMajor, new Meter(6, 8), bpm, 4);
        score.Section("Call", 2);
        score.Section("Answer", 2);
        var high = score.Part("High", MusicTone.Pipe);
        var low = score.Part("Low", MusicTone.Bass);
        for (int bar = 1; bar <= 4; bar++)
        {
            high.Bar(bar).At(0, new Degree(bar), 3, .6f, -1);
            low.Bar(bar).At(0, new Degree(bar, 3), 3, .6f, 1);
        }
        return new PreparedMovement(MusicCompiler.Compile(score), rate);
    }

    [Fact]
    public void AnIndependentScoreCanJoinOnTheSameClockWithoutChangingTheBaseMix()
    {
        static CompiledScore Line(string name, int bpm = 100)
        {
            var score = new Score(name, Key.DMajor, new Meter(4, 4), bpm, 2);
            score.Part(name, MusicTone.Pipe).Bar(2).At(0, new Degree(3), 1);
            return MusicCompiler.Compile(score);
        }

        var song = Line("Tune");
        var answer = Line("Answer");
        var movement = new PreparedMovement(song, 8000, overlay: answer);
        var reference = new PreparedMovement(song, 8000);
        float[] Play(PreparedMovement source, string track)
        {
            var audio = new float[2 * source.Frames];
            var mix = new MusicArrangement(track, source, name => name == track ? 1 : 0);
            new AdaptiveMusic(mix).Render(audio);
            return audio;
        }

        var baseline = Play(reference, "Tune");
        Assert.Contains(baseline, sample => sample != 0);
        Assert.Equal(baseline, Play(movement, "Tune"));
        Assert.Equal(baseline, Play(movement, "Answer"));
        Assert.Throws<MusicDiagnosticException>(() => new PreparedMovement(song, 8000, overlay: song));
        Assert.Throws<ArgumentException>(() => new PreparedMovement(song, 8000, overlay: Line("Fast", 101)));
    }

    [Theory]
    [InlineData(MusicBoundary.Immediate, 17)]
    [InlineData(MusicBoundary.Beat, 7273)]
    [InlineData(MusicBoundary.Bar, 14545)]
    [InlineData(MusicBoundary.Section, 29091)]
    public void RequestsLandAtTheRoundedAbsoluteFrameWithoutResettingPhase(MusicBoundary boundary, int expected)
    {
        var score = Study();
        var high = new MusicArrangement("High", score, p => p == "High" ? 1 : 0);
        var low = new MusicArrangement("Low", score, p => p == "Low" ? 1 : 0);
        var music = new AdaptiveMusic(high);
        music.Render(new float[34]);
        music.Request(low, boundary, fade: new Duration(0));
        float[] audio = new float[70000];
        music.Render(audio);
        Assert.Equal(expected, music.LastChangeFrame);
        Assert.Equal(35017, music.SourceFrame);
        var control = new AdaptiveMusic(low);
        float[] reference = new float[70034];
        control.Render(reference);
        Assert.True(audio.AsSpan((expected - 17) * 2).SequenceEqual(reference.AsSpan(expected * 2)));
        Assert.Contains(reference, sample => sample != 0);
    }

    [Fact]
    public void LatestRequestSupersedesAnExitAndCanCancelBeforeTheDownbeat()
    {
        var score = Study();
        var home = new MusicArrangement("Home", score, _ => 1);
        var away = new MusicArrangement("Away", Study(132), _ => 1);
        var music = new AdaptiveMusic(home);
        music.Render(new float[200]);
        music.Request(away);
        music.Request(home);
        music.Render(new float[40000]);
        Assert.Same(home, music.Current);
        Assert.Equal(0, music.Changes);
        Assert.Null(music.Pending);
        music.Request(away, MusicBoundary.Section, entryBar: 3);
        music.Render(new float[20000]);
        Assert.Equal(29091, music.LastChangeFrame);
        Assert.Same(away, music.Current);
        Assert.Equal(away.Movement.BarStart(3) + 1009, music.SourceFrame);
    }

    [Fact]
    public void HorizontalChangesAreIndependentOfDeviceBlockSizeAndDoNotAllocateDuringRender()
    {
        var first = new MusicArrangement("Call", Study(), _ => .9f);
        var second = new MusicArrangement("Answer", Study(126), _ => .8f);
        float[] Capture(int size)
        {
            var music = new AdaptiveMusic(first, 4);
            music.Render(new float[100]);
            music.Request(second, entryBar: 3);
            var buffer = new float[80000];
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < buffer.Length; i += size)
            {
                music.Render(buffer.AsSpan(i, Math.Min(size, buffer.Length - i)));
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, bytes);
            Assert.Equal(first.Movement.Frames - first.Movement.BarStart(4), music.LastChangeFrame);
            Assert.Equal(1, music.Changes);
            return buffer;
        }

        Assert.Equal(Capture(80000), Capture(254));
    }

    [Fact]
    public void MusicBusRespectsGainMutePauseStopAndRateAdmission()
    {
        var arrangement = new MusicArrangement("Both", Study(), _ => 1);
        var music = new AdaptiveMusic(arrangement);
        var output = new NullAudioOutputBackend();
        using var bus = new AurelianAudioRuntime(new AudioResourceScope(), output, sampleRateHz: 8000);
        var wrong = new AdaptiveMusic(new MusicArrangement("Wrong rate", Study(rate: 16000), _ => 1));
        Assert.Throws<ArgumentException>(() => bus.PlayMusicSource(new("start"), new("suite"), wrong));
        var id = bus.PlayMusicSource(new("start"), new("suite"), music);
        Assert.NotNull(id);
        bus.SetBusVolume(AudioBusId.Music, .5f);
        bus.SetBusVolume(AudioBusId.Master, .5f);
        bus.Update(TimeSpan.FromSeconds(1));
        var reference = new float[16000];
        new AdaptiveMusic(arrangement).Render(reference);
        Assert.Equal(reference.Select(sample => sample * .25f), output.LastSubmission);
        bus.SetBusPaused(AudioBusId.Music, true);
        bus.Update(TimeSpan.FromSeconds(1));
        Assert.Equal(8000, music.RenderedFrames);
        bus.SetBusPaused(AudioBusId.Music, false);
        bus.SetBusMuted(AudioBusId.Music, true);
        bus.Update(TimeSpan.FromSeconds(1));
        Assert.Equal(16000, music.RenderedFrames);
        Assert.All(output.LastSubmission, s => Assert.Equal(0, s));
        Assert.True(bus.Stop(id.Value));
        bus.Update(TimeSpan.FromSeconds(1));
        Assert.Equal(16000, music.RenderedFrames);
        Assert.Empty(bus.Inspect().ActiveVoices);
    }

    [Fact]
    public void WarmGameBusRendersAutomationWithoutGarbageAndStopsAtTheFadeBoundary()
    {
        var score = Study();
        var full = new MusicArrangement("Both", score, _ => 1);
        var solo = new MusicArrangement("Solo", score, p => p == "Low" ? 1 : 0);
        var music = new AdaptiveMusic(full);
        var sink = new CountingOutput();
        using var bus = new AurelianAudioRuntime(new AudioResourceScope(), sink, sampleRateHz: 8000);
        var id = bus.PlayMusicSource(new("start"), new("suite"), music);
        Assert.NotNull(id);
        var step = TimeSpan.FromMilliseconds(10);
        for (int i = 0; i < 128; i++)
        {
            bus.Update(step);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            if (i % 100 == 0)
            {
                music.Request(i % 200 == 0 ? solo : full, MusicBoundary.Beat);
            }
            bus.Update(step);
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, bytes);
        Assert.Equal(10, music.Changes);
        Assert.Equal(music.RenderedFrames, sink.SubmittedFrames);
        long start = music.RenderedFrames;
        Assert.True(bus.Stop(id.Value, TimeSpan.FromMilliseconds(60)));
        bus.Update(TimeSpan.FromSeconds(1));
        Assert.Equal(start + 480, music.RenderedFrames);
        Assert.Empty(bus.Inspect().ActiveVoices);
    }

    private sealed class CountingOutput : IAudioOutputBackend
    {
        public string Name => "Counting";
        public bool IsAvailable => true;
        public long SubmittedFrames { get; private set; }
        public void Submit(ReadOnlySpan<float> samples, int sampleRateHz) => SubmittedFrames += samples.Length / 2;
        public void Dispose() { }
    }
}
