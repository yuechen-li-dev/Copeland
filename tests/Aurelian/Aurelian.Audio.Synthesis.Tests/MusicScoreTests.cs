using Xunit;

namespace Aurelian.Audio.Synthesis.Tests;

public sealed class MusicScoreTests
{
    [Fact]
    public void SteelStringRemainsDeterministicAndDecaysAcrossTheLoopBoundary()
    {
        var score = new MusicScore(120, 4);
        MusicNote[] notes = [new(3, 2, 38, MusicTone.SteelString, .8f, Pan: 1)];
        var one = score.Prepare(new("west"), notes);
        var two = score.Prepare(new("east"), notes);
        Assert.Equal(one.ContentHash, two.ContentHash);
        var attack = one.Samples.AsSpan(144_000, 48_000);
        var tail = one.Samples.AsSpan(0, 48_000);
        double attackEnergy = 0;
        double tailEnergy = 0;
        for (int i = 0; i < attack.Length; i += 2)
        {
            Assert.Equal(0, attack[i]);
            attackEnergy += attack[i + 1] * attack[i + 1];
            tailEnergy += tail[i + 1] * tail[i + 1];
        }
        Assert.True(tailEnergy > 0 && attackEnergy > tailEnergy);
    }

    [Fact]
    public void AbsoluteBeatPositionsKeepFractionalTemposInTime()
    {
        var score = new MusicScore(137, 16, 44_100);
        MusicNote[] notes = [new(15.5, .5, 69, MusicTone.Mallet, Pan: -1)];
        var clip = score.Prepare(new("left"), notes);
        Assert.Equal((long)Math.Round(16 * 60d * 44_100 / 137), clip.FrameCount);
        Assert.True(clip.LoopByDefault);
        int start = (int)Math.Round(15.5 * 60 * 44_100 / 137);
        Assert.Equal(2 * (start + 1), Array.FindIndex(clip.Samples, sample => sample != 0));
        for (int i = 1; i < clip.Samples.Length; i += 2)
        {
            Assert.Equal(0, clip.Samples[i]);
        }
        Assert.Equal(clip.ContentHash, score.Prepare(new("renamed"), notes).ContentHash);
        Assert.NotEqual(clip.ContentHash, score.Prepare(new("right"), [notes[0] with { Pan = 1 }]).ContentHash);
    }

    [Fact]
    public void Midi69Has440CyclesPerSecondAndNotesCanRingAcrossTheSeam()
    {
        var score = new MusicScore(60, 2, 8_000);
        var clip = score.Prepare(new("a"), [new(1.5, 1, 69, MusicTone.Bass)]);
        int crossings = 0;
        for (int i = 0; i < clip.FrameCount; i++)
        {
            int next = (i + 1) % (int)clip.FrameCount;
            if (clip.Samples[i * 2] <= 0 && clip.Samples[next * 2] > 0)
            {
                crossings++;
            }
        }
        Assert.Equal(440, crossings);
        Assert.NotEqual(0, clip.Samples[2]);
        Assert.Equal(0, clip.Samples[16_000]);
    }

    [Fact]
    public void InvalidNotesAndCancelledPreparationDoNotProduceResources()
    {
        var score = new MusicScore(90, 3);
        var note = new MusicNote(0, 1, 60, MusicTone.Pluck);
        foreach (var invalid in new[]
        {
            note with { Pitch = 128 }, note with { Velocity = float.NaN }, note with { Pan = -2 },
            note with { Beat = 3 }, note with { Beats = 0 }, note with { Tone = (MusicTone)99 }
        })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => score.Prepare(new("invalid"), [invalid]));
        }
        Assert.Throws<OperationCanceledException>(() =>
            score.Prepare(new("cancel"), [note], new CancellationToken(true)));
    }
}
