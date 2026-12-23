using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using Xunit;

namespace Aurelian.NetworkLab.Tests;

public sealed class NetworkLabTests
{
    [Fact]
    public void StreamReaderKeepsPartialMessagesAndSeparatesCoalescedMessages()
    {
        var frames = new Workload(1, 1).Build(1);
        byte[] pair = [.. frames[0].Data, .. frames[1].Data];
        var bytes = new ReadOnlySequence<byte>(pair);
        var partial = bytes.Slice(0, 17);
        List<byte[]> seen = [];
        void Collect(ReadOnlySpan<byte> data) => seen.Add(data.ToArray());

        Assert.False(Framing.TryRead(ref partial, Collect));
        Assert.Equal(17, partial.Length);
        Assert.True(Framing.TryRead(ref bytes, Collect));
        Assert.True(Framing.TryRead(ref bytes, Collect));
        Assert.True(bytes.IsEmpty);
        Assert.Equal(frames[0].Data, seen[0]);
        Assert.Equal(frames[1].Data, seen[1]);
        BinaryPrimitives.WriteInt32LittleEndian(pair, 65536);
        bytes = new ReadOnlySequence<byte>(pair);
        Assert.Throws<InvalidDataException>(() => Framing.TryRead(ref bytes, Collect));
    }

    [Fact]
    public void CountsIntegrityLossReorderingAndDuplicationIndependently()
    {
        var frames = new Workload(1, 1).Build(42);
        var samples = new Samples(frames) { Start = Stopwatch.GetTimestamp() };
        Assert.Equal(150, frames.Length);
        Assert.Equal(20480, frames.Sum(f => f.Data.Length));
        var commands = frames.Where(f => f.Lane == Traffic.Command).ToArray();
        Assert.Equal(10, commands.Length);
        samples.Accept(commands[1].Data);
        Thread.SpinWait(200);
        samples.Accept(commands[0].Data);
        samples.Accept(commands[1].Data);
        var bad = commands[2].Data.ToArray();
        bad[^1] ^= 1;
        samples.Accept(bad);

        var result = samples.Lane(Traffic.Command);
        Assert.Equal(1, samples.Duplicates);
        Assert.Equal(1, samples.Corrupt);
        Assert.Equal(8, result.Lost);
        Assert.Equal(1, result.Reordered);
        Assert.Equal(120, samples.Freshness(120).MissingAtStart);
    }

    [Fact]
    public void TailUsesNearestRank()
    {
        var stats = Distribution.Measure(Enumerable.Range(1, 100).Select(n => n * Stopwatch.Frequency));
        Assert.Equal(50000, stats.P50);
        Assert.Equal(99000, stats.P99);
        Assert.Equal(100000, stats.P999);
        Assert.Equal(0, Distribution.Measure([]).Samples);
    }

    [Theory]
    [InlineData("udp")]
    [InlineData("udp-ack")]
    [InlineData("tcp")]
    public async Task ManagedLinksDeliverActualFrames(string name)
    {
        await using var link = Transport.Create(name);
        var frames = new Workload(1, 1).Build(3);
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var samples = new Samples(frames);
        await link.Open(data =>
        {
            samples.Accept(data);
            if (samples.Delivered == 3) seen.TrySetResult();
        }, port => port);
        foreach (var frame in frames.Take(3)) await link.Send(frame.Data, frame.Lane);
        await seen.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(0, samples.Corrupt);
    }
}
