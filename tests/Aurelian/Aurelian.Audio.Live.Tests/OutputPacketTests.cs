using System.Diagnostics;
using Xunit;

namespace Aurelian.Audio.Live.Tests;

public sealed class OutputPacketTests
{
    [Theory]
    [InlineData(48000, 48000)]
    [InlineData(384000, 384000)]
    public void ClockEstimateCombinesElapsedRequestTimeAndUnplayedFrames(int frequency, int position)
    {
        // The command was sent at ten seconds. One millisecond later the device clock
        // reaches source frame 48000, with 168 frames still ahead of the new packet.
        var packet = new OutputPacket(48168, 48, 168, 0, 0, 0,
            (ulong)position, (ulong)frequency, 100010000);
        Assert.Equal(4.5, packet.FirstSampleMilliseconds(10 * Stopwatch.Frequency, 48000), 6);
    }

    [Fact]
    public void AClockRunningPastTheSubmittedPacketIsNotClampedToZero()
    {
        var packet = new OutputPacket(47952, 48, 0, 0, 0, 0, 48000, 48000, 100000000);
        Assert.Equal(-1, packet.FirstSampleMilliseconds(10 * Stopwatch.Frequency, 48000), 6);
    }

    [Fact]
    public void LivePlayAndPauseReachTheFirstFrameOfEachVariableSizedRefill()
    {
        float[] stem = new float[48000];
        Array.Fill(stem, .25f);
        var mixer = new LiveMixer(48000, [stem]);
        Span<float> output = stackalloc float[448];
        foreach (int frames in new[] { 48, 37, 128, 59, 217, 224, 1 })
        {
            var packet = output[..(frames * 2)];
            Assert.True(mixer.TryPlay());
            mixer.Render(packet);
            Assert.Equal(-1, packet.IndexOfAnyExcept(.25f));
            Assert.True(mixer.TryPlay(false));
            mixer.Render(packet);
            Assert.Equal(-1, packet.IndexOfAnyExcept(0f));
        }
        Assert.Equal(mixer.Posted, mixer.Applied);
        Assert.Equal(0, mixer.LateCommands);
    }
}
