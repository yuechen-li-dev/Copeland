using Aurelian.Audio;
using Xunit;

namespace Aurelian.Games.Tests;

public sealed class MountainPassDrivingTests
{
    private const float Dt = 1f / 120;

    [Fact]
    public void ShortTapAtSpeedDoesNotDemandFullLockAndReleaseReturnsToCentre()
    {
        var driver = new RallyControls();
        var right = RallyInput.Keys(false, true, false, false, false, false);
        for (int i = 0; i < 14; i++) driver.Update(right, 20, Dt);
        float tap = driver.Update(right, 20, Dt).Steering;
        Assert.InRange(tap, .02f, .05f);
        for (int i = 0; i < 6; i++) driver.Update(default, 20, Dt);
        Assert.Equal(0, driver.Update(default, 20, Dt).Steering);
        for (int i = 0; i < 60; i++) driver.Update(right, 20, Dt);
        Assert.InRange(driver.Update(right, 20, Dt).Steering, .14f, .17f);
        Assert.Equal(1, driver.Update(right, 0, Dt).Steering);
        driver.Reset();
        Assert.Equal(default, driver.Update(default, 0, Dt));
    }

    [Fact]
    public void RearSlipAssistIsBoundedAndReleasesForHandbrakeOrReverse()
    {
        var driver = new RallyControls();
        Assert.Equal(0, driver.Update(default, 20, Dt, .4f).Steering);
        Assert.Equal(-.14f, driver.Update(default, 20, Dt, -5).Steering);
        Assert.Equal(0, driver.Update(default, -8, Dt, 5).Steering);
        var slide = driver.Update(RallyInput.Pad(0, -1, 1, false, true), 20, Dt, 5);
        Assert.True(slide.Handbrake);
        Assert.Equal(0, slide.Steering);
        Assert.Equal(0, slide.Throttle);
    }

    [Fact]
    public void BrakingThroughZeroRequiresADeliberateHoldToReverse()
    {
        var driver = new RallyControls();
        var back = RallyInput.Keys(false, false, false, true, false, false);
        for (int i = 0; i < 120; i++) Assert.Equal(1, driver.Update(back, 4, Dt).Brake);
        for (int i = 0; i < 32; i++) Assert.Equal(0, driver.Update(back, 0, Dt).Throttle);
        driver.Update(default, 0, Dt);
        for (int i = 0; i < 32; i++) Assert.Equal(1, driver.Update(back, 0, Dt).Brake);
        for (int i = 0; i < 24; i++) driver.Update(back, 0, Dt);
        Assert.True(driver.Update(back, 0, Dt).Throttle < 0);
        var brake = driver.Update(RallyInput.Pad(0, -1, 0, false, false), -4, Dt);
        Assert.Equal(0, brake.Throttle);
        Assert.InRange(brake.Brake, .45f, .5f);
    }

    [Fact]
    public void PadRejectsDriftAndPreservesPartialTriggerAndStickTravel()
    {
        Assert.False(RallyInput.Pad(-.11f, -.92f, -.92f, false, false).Active);
        var pad = RallyInput.Pad(-.6f, -1, 0, false, false);
        Assert.InRange(pad.Turn, -.6f, -.3f);
        Assert.InRange(pad.Gas, .45f, .5f);
        Assert.Equal(1, RallyInput.Pad(1, 0, 0, false, false).Turn);
        Assert.Equal(-1, RallyInput.Pad(-1, 0, 0, false, false).Turn);
    }

    [Fact]
    public void SoundTracksTelemetryAndVideoUsesExactlyTheSubmittedSamples()
    {
        using var sink = new Recording();
        var mixer = new RallySound(sink);
        var road = new RallySound.SoundState(3300, 1, .7f, 14, 1, 0, 0, false, false);
        for (int i = 0; i < 4; i++) mixer.Render(road);
        Assert.Equal(1600, sink.SubmittedFrames);
        Assert.Equal(sink.Samples.ToArray(), mixer.VideoFrame.ToArray());
        Assert.All(mixer.VideoFrame.ToArray(), x => Assert.InRange(x, -.98f, .98f));
        Assert.Contains(mixer.VideoFrame.ToArray(), sample => Math.Abs(sample) > .05f);
        foreach (var changed in new[]
        {
            road with { Rpm = 5800 },
            road with { Gear = 3 },
            road with { Roughness = 1 },
            road with { Slip = 1 },
            road with { Impact = true },
        })
        {
            var other = new RallySound(null);
            for (int i = 0; i < 4; i++) other.Render(changed);
            Assert.False(mixer.VideoFrame.SequenceEqual(other.VideoFrame));
        }
        mixer.Muted = true;
        for (int i = 0; i < 16; i++) mixer.Render(road);
        Assert.All(mixer.VideoFrame.ToArray(), x => Assert.InRange(Math.Abs(x), 0, .00001f));
    }

    [Fact]
    public void HighlightCutsFadeWithoutInsertingOrDroppingSamples()
    {
        string path = Path.GetTempFileName();
        try
        {
            float[] block = Enumerable.Repeat(.4f, 3200).ToArray();
            using (var track = new RallyRecording(path))
            {
                track.Append(4, block);
                track.Append(8, block);
                track.Append(600, block);
            }
            using var wave = new NAudio.Wave.WaveFileReader(path);
            Assert.Equal(4800, wave.SampleCount);
            Assert.Equal(48000, wave.WaveFormat.SampleRate);
            Assert.Equal(2, wave.WaveFormat.Channels);
            wave.Position = 1599 * 4;
            Assert.InRange(wave.ReadNextSampleFrame()![0], .39f, .41f);
            Assert.InRange(wave.ReadNextSampleFrame()![0], .39f, .41f);
            wave.Position = 3199 * 4;
            Assert.Equal(0, wave.ReadNextSampleFrame()![0]);
            Assert.Equal(0, wave.ReadNextSampleFrame()![0]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class Recording : IAudioOutputBackend
    {
        public List<float> Samples { get; } = [];
        public string Name => "Recording";
        public bool IsAvailable => true;
        public long SubmittedFrames => Samples.Count / 2;
        public void Submit(ReadOnlySpan<float> samples, int sampleRateHz)
        {
            Assert.Equal(48000, sampleRateHz);
            Assert.Equal(800, samples.Length);
            Samples.AddRange(samples);
        }

        public void Dispose() { }
    }
}
