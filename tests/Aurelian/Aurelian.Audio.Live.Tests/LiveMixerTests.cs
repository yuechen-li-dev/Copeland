using Xunit;

namespace Aurelian.Audio.Live.Tests;

public sealed class LiveMixerTests
{
    private static readonly float[] Pulse = [.1f, -.1f, .2f, -.2f, .3f, -.3f, .4f, -.4f];

    [Fact]
    public void OutputTimeKeepsRunningAcrossPauseAndHalfOpenSourceLoop()
    {
        var mixer = new LiveMixer(48000, [Pulse]);
        Assert.True(mixer.TryLocate(2, 1, 3));
        Assert.True(mixer.TryPlay(atFrame: 1));
        Assert.True(mixer.TryPlay(false, 4));
        Assert.True(mixer.TryPlay(atFrame: 6));
        float[] audio = new float[16];
        mixer.Render(audio);
        Assert.Equal([0, 0, .3f, -.3f, .2f, -.2f, .3f, -.3f, 0, 0, 0, 0, .2f, -.2f, .3f, -.3f], audio);
        Assert.Equal(8, mixer.RenderedFrames);
        Assert.Equal(1, mixer.SourceFrame);
        Assert.Equal(4, mixer.Applied);
    }

    [Fact]
    public void PublishCopiesTheWholeMixAndMuteWinsEvenOnASoloedTrack()
    {
        var mixer = new LiveMixer(48000, [Pulse, Pulse]);
        TrackMix[] mix = [new(Solo: true, Balance: 1), default];
        mixer.TryMix(mix);
        mixer.TryPlay();
        mix[0] = new TrackMix(Muted: true, Solo: true);
        mixer.TryMix(mix, atFrame: 1);
        mix[0] = new TrackMix(GainDb: 24);
        mixer.TryMix(mix, atFrame: 2);
        float[] audio = new float[6];
        mixer.Render(audio);
        Assert.Equal([0, -.1f * MathF.Sqrt(2), 0, 0, 1, -1], audio);
    }

    [Fact]
    public void MidRampRetargetStartsFromCurrentGainAndEndsExactlyOnTarget()
    {
        var mixer = new LiveMixer(48000, [new float[] { 1, 1 }]);
        mixer.TryPlay();
        mixer.TryMix([new TrackMix(Muted: true)], 4);
        mixer.TryMix([default], 2, atFrame: 2);
        float[] audio = new float[10];
        mixer.Render(audio);
        Assert.Equal([.75f, .75f, .5f, .5f, .75f, .75f, 1, 1, 1, 1], audio);
    }

    [Fact]
    public void OffGridEditsAreBitIdenticalAcrossCallbackSizes()
    {
        static float[] Render(int chunk)
        {
            var mixer = new LiveMixer(48000, [Pulse, Pulse], edgeFadeFrames: 1);
            mixer.TryPlay();
            mixer.TryMix([new TrackMix(Balance: -.7f), new TrackMix(GainDb: -8)], 293, 11);
            mixer.TryLocate(1, 0, 3, 247);
            mixer.TryPlay(false, 261);
            mixer.TryPlay(atFrame: 306);
            mixer.TryMix([default, new TrackMix(Muted: true)], 170, 313);
            var output = new float[4102];
            for (int i = 0; i < output.Length; i += 2 * chunk)
            {
                mixer.Render(output.AsSpan(i, Math.Min(output.Length - i, 2 * chunk)));
            }
            return output;
        }

        var expected = Render(2051);
        Assert.Contains(expected, value => value != 0);
        Assert.Equal(expected, Render(1));
        Assert.Equal(expected, Render(127));
        Assert.Equal(expected, Render(256));
    }

    [Fact]
    public void FullAndOutOfOrderCommandsCannotOverwritePendingControls()
    {
        var mixer = new LiveMixer(48000, [Pulse], capacity: 2);
        Assert.True(mixer.TryPlay(atFrame: 1));
        Assert.Throws<ArgumentException>(() => mixer.TryPlay(false, 0));
        Assert.True(mixer.TryLocate(3, atFrame: 1));
        Assert.False(mixer.TryMix([new TrackMix(Muted: true)]));
        float[] audio = new float[4];
        mixer.Render(audio);
        Assert.Equal([0, 0, .4f, -.4f], audio);
        Assert.True(mixer.TryPlay(false, 0));
        mixer.Render(audio);
        Assert.Equal(1, mixer.LateCommands);
        Assert.All(audio, sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void InvalidInputDoesNotPublishPartialState()
    {
        Assert.Throws<ArgumentException>(() => new LiveMixer(48000, []));
        Assert.Throws<ArgumentException>(() => new LiveMixer(48000, [new float[3]]));
        Assert.Throws<ArgumentException>(() => new LiveMixer(48000, [Pulse, new float[2]]));
        var mixer = new LiveMixer(48000, [Pulse]);
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.TryLocate(2, 1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.TryMix([new TrackMix(float.NaN)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => mixer.TryMix([new TrackMix(Balance: 2)]));
        Assert.Throws<ArgumentException>(() => mixer.TryMix([]));
        Assert.Throws<ArgumentException>(() => mixer.Render(new float[3]));
        Assert.Equal(0, mixer.Posted);
        Assert.Equal(0, mixer.RenderedFrames);
    }

    [Fact]
    public void SteadyStateAutomationAndRenderingAllocateZeroManagedBytes()
    {
        var mixer = new LiveMixer(48000, [Pulse, Pulse], edgeFadeFrames: 1);
        float[] buffer = new float[256];
        TrackMix[] controls = [new(-2, .5f), default];
        mixer.TryPlay();

        void Exercise()
        {
            mixer.TryLocate(1);
            mixer.TryMix(controls, 96);
            mixer.Render(buffer);
            mixer.TryMix(controls);
            mixer.Render(buffer);
        }

        for (int i = 0; i < 512; i++)
        {
            Exercise();
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++)
        {
            Exercise();
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        Assert.Equal(0, allocated);
        Assert.Equal(mixer.Posted, mixer.Applied);
        Assert.Equal(10512 * 256, mixer.RenderedFrames);
    }

    [Fact]
    public async Task ConcurrentProducerCanReuseTwoSlotsWithoutTearingAnUpdate()
    {
        var mixer = new LiveMixer(48000, [new float[] { .25f, 0 }, new float[] { 0, .25f }], capacity: 2);
        mixer.TryPlay();
        const int iterations = 25000;
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        Task producer = Task.Run(() =>
        {
            TrackMix[] mix = new TrackMix[2];
            for (int i = 0; i < iterations; i++)
            {
                mix[0] = new TrackMix(Muted: i % 2 != 0);
                mix[1] = new TrackMix(Muted: i % 2 == 0);
                while (!mixer.TryMix(mix, atFrame: i))
                {
                    if (timeout.Elapsed > TimeSpan.FromSeconds(10))
                    {
                        throw new TimeoutException("Consumer stopped draining commands.");
                    }
                    Thread.Yield();
                }
            }
        });

        var frame = new float[2];
        for (int i = 0; i < iterations; i++)
        {
            while (mixer.Posted < i + 2)
            {
                if (timeout.Elapsed > TimeSpan.FromSeconds(10))
                {
                    throw new TimeoutException("Producer stopped publishing commands.");
                }
                Thread.Yield();
            }
            mixer.Render(frame);
            Assert.Equal(i % 2 == 0 ? .25f : 0, frame[0]);
            Assert.Equal(i % 2 == 0 ? 0 : .25f, frame[1]);
        }
        await producer;
        Assert.Equal(0, mixer.LateCommands);
        Assert.Equal(iterations + 1, mixer.Applied);
    }
}
