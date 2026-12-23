using System.Buffers.Binary;
using Xunit;

namespace Aurelian.NetworkLab.Tests;

public sealed class PackedTests
{
    [Fact]
    public void SpreadingPreservesPayloadsAndLaneOrderButReducesTheLargestBurst()
    {
        var workload = new Workload(1, 20);
        var burst = workload.Build(211);
        var spread = workload.Build(211, spread: true);
        Assert.Equal(17920, PeakBytes(burst));
        Assert.Equal(3968, PeakBytes(spread));
        foreach (var lane in Enum.GetValues<Traffic>())
        {
            var original = burst.Where(f => f.Lane == lane).ToArray();
            var actual = spread.Where(f => f.Lane == lane).ToArray();
            Assert.Equal(original.Length, actual.Length);
            for (int i = 0; i < original.Length; i++)
                Assert.Equal(original[i].Data[8..], actual[i].Data[8..]);
        }
        for (int i = 0; i < spread.Length; i++)
            Assert.Equal(i, BinaryPrimitives.ReadInt32LittleEndian(spread[i].Data.AsSpan(4)));
    }

    private static int PeakBytes(Frame[] frames) =>
        frames.GroupBy(f => f.Tick).Max(group => group.Sum(f => f.Data.Length));

    [Fact]
    public void PackedReaderRejectsAShortOrInvalidFrameWithoutLooping()
    {
        Assert.Throws<InvalidDataException>(() => PackedLink.Unpack(new byte[3], _ => { }));
        Assert.Throws<InvalidDataException>(() => PackedLink.Unpack(new byte[16], _ => { }));
        byte[] truncated = new Workload(1, 1).Build(1)[0].Data[..15];
        Assert.Throws<InvalidDataException>(() => PackedLink.Unpack(truncated, _ => { }));
    }

    [Fact]
    public void EventDispatchSkipsStableInputsAndAppliesChangesImmediately()
    {
        var policy = new RetryPolicy(PolicyMode.Event);
        policy.Evaluate(default, 0);
        policy.Evaluate(default, 1);
        Assert.Equal(1, policy.Calls);
        Assert.Equal(Health.Stable, policy.State);
        policy.Evaluate(new Feedback(true, false), 2);
        Assert.Equal(Health.Delayed, policy.State);
        policy.Evaluate(new Feedback(true, true), 3);
        Assert.Equal(Health.Recovering, policy.State);
        policy.Evaluate(new Feedback(false, true), 3);
        Assert.Equal(Health.Recovering, policy.State);
        policy.Evaluate(default, 4);
        Assert.Equal(Health.Stable, policy.State);
        Assert.Equal(3, policy.Transitions);
    }

    [Fact]
    public void AllOrchestrationModesAgreeOnRetryDeadlines()
    {
        foreach (var mode in Enum.GetValues<PolicyMode>()) PolicyReplay.Measure(mode, 2);
    }

    [Theory]
    [InlineData("packed")]
    [InlineData("packed-event")]
    [InlineData("packed-tick")]
    [InlineData("packed-frame")]
    public async Task TickFlushPreservesAllLanesAcrossPacketBoundaries(string name)
    {
        await using var link = Transport.Create(name);
        var frames = new Workload(1, 20).Build(8).Take(300).ToArray();
        var samples = new Samples(frames);
        var delivered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await link.Open(data =>
        {
            samples.Accept(data);
            if (samples.Delivered == frames.Length) delivered.TrySetResult();
        }, port => port);
        link.BeginMeasurement();
        foreach (var group in frames.GroupBy(f => f.Tick))
        {
            foreach (var f in group) await link.Send(f.Data, f.Lane);
            link.EndTick(group.Key);
        }
        await delivered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, samples.Corrupt);
        Assert.Equal(0, samples.Duplicates);
        Assert.Equal(0, samples.Lane(Traffic.Command).Reordered);
    }
}
