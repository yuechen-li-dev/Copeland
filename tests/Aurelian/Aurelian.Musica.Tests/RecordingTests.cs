using Aurelian.Audio;
using Xunit;

namespace Aurelian.Musica.Tests;

public sealed class RecordingTests
{
    private const int Rate = 8000;

    private static CompiledScore Score()
    {
        var score = new Score("Studio", Key.DMajor, new Meter(6, 8), 99, 4);
        var pipe = score.Part("Pipe", MusicTone.Pipe);
        for (int bar = 1; bar <= 4; bar++)
        {
            pipe.Bar(bar).At(0, new Degree(bar), 3, .3f);
        }
        return MusicCompiler.Compile(score);
    }

    private static Recording Take()
    {
        float[] samples = new float[30000];
        for (int i = 0; i < samples.Length; i += 2)
        {
            samples[i] = i / 40000f;
            samples[i + 1] = -.5f;
        }
        var audio = new AudioClipResource(new("room"), "hash", Rate, 2, 15000, samples);
        return new Recording("Room", audio, "Test", Key.DMajor, new Meter(6, 8), 99,
            [new(2, 1, SourceFrame: 100, Gain: .5f), new(4, 1)]);
    }

    [Fact]
    public void EditsRoundAbsoluteBoundariesPreserveStereoAndLeaveTheScoreAlone()
    {
        var score = Score();
        byte[] midi = score.ToMidi();
        var prepared = Take().Prepare(score, Rate);
        var edit = prepared.Sheet.Edits[0];
        Assert.Equal(14545, edit.StartFrame);
        Assert.Equal(14546, edit.Frames);
        Assert.Equal(43636, prepared.Sheet.Edits[1].StartFrame);
        Assert.Equal(58182 * 2, prepared.Samples.Length);
        var pcm = prepared.Samples.AsSpan();
        Assert.True(pcm[..(2 * 14546)].IndexOfAnyExcept(0f) < 0);
        Assert.Equal(.005f, pcm[2 * (14545 + 100)]);
        Assert.Equal(-.25f, pcm[2 * (14545 + 100) + 1]);
        Assert.True(pcm[(2 * 29090)..(2 * 43637)].IndexOfAnyExcept(0f) < 0);
        Assert.Equal(0, pcm[^1]);
        Assert.Equal(midi, score.ToMidi());
        Assert.Single(score.Score.Parts);
    }

    [Fact]
    public void MutingIsBitExactAndSectionEntryPlaysTheTakeWithoutCallbackAllocation()
    {
        var score = Score();
        var take = Take();
        var mono = take with
        {
            Track = "Mono",
            Key = null,
            Source = take.Source with { Channels = 1, FrameCount = 30000 }
        };
        var hybrid = new PreparedMovement(score, Rate, recordings: [take, mono]);
        Assert.Equal(new[] { "Pipe", "Room", "Mono" }, hybrid.TrackNames.ToArray());
        var reference = new PreparedMovement(score, Rate);
        var original = new AdaptiveMusic(new MusicArrangement("Written", reference, _ => 1));
        var player = new AdaptiveMusic(new MusicArrangement("Muted", hybrid, p => p == "Pipe" ? 1 : 0));
        float[] expected = new float[2 * hybrid.Frames];
        float[] actual = new float[expected.Length];
        original.Render(expected);
        player.Render(actual);
        Assert.True(expected.AsSpan().SequenceEqual(actual));

        var solo = new MusicArrangement("Solo", hybrid, p => p == "Mono" ? 1 : 0);
        var entry = new AdaptiveMusic(solo, firstBar: 4);
        float[] block = new float[1024];
        entry.Render(block);
        long before = GC.GetAllocatedBytesForCurrentThread();
        entry.Render(block);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.Equal(hybrid.BarStart(4) + 1024, entry.SourceFrame);
        Assert.Equal(-.5f, block[2]);
        Assert.Equal(block[2], block[3]);
    }

    [Fact]
    public void RejectsMismatchedSessionsBadEditsAndInvalidAudioBeforePlayback()
    {
        var score = Score();
        var take = Take();
        void Reject(string code, Recording bad)
        {
            var error = Assert.Throws<MusicDiagnosticException>(() => bad.Prepare(score, Rate));
            Assert.Equal(code, error.Code);
        }
        Reject("MUS1601", take with { Track = "Pipe" });
        Assert.Throws<MusicDiagnosticException>(() => new PreparedMovement(score, Rate, recordings: [take, take]));
        Reject("MUS1602", take with { Bpm = 98 });
        Reject("MUS1602", take with { Meter = Meter.FourFour });
        Reject("MUS1602", take with { Key = new Key(PitchClass.D, Mode.NaturalMinor) });
        Reject("MUS1603", take with { Source = take.Source with { SampleRateHz = 44100 } });
        Reject("MUS1603", take with { Source = take.Source with { FrameCount = 1 } });
        Reject("MUS1604", take with { Regions = [] });
        Reject("MUS1604", take with { Regions = [new(2, 1), new(2, 1)] });
        Reject("MUS1604", take with { Regions = [new(4, 2)] });
        Reject("MUS1605", take with { Regions = [new(1, 1, SourceFrame: 456)] });
        Reject("MUS1605", take with { Regions = [new(1, 1, FadeInMs: 2000)] });
        Reject("MUS1605", take with { Regions = [new(1, 1, Gain: float.NaN)] });
        take.Source.Samples[300] = float.NaN;
        Reject("MUS1606", take);
        Assert.Throws<OperationCanceledException>(() => take.Prepare(score, Rate, new CancellationToken(true)));
    }
}
