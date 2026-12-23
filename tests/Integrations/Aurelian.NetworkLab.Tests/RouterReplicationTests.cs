using Xunit;

namespace Aurelian.NetworkLab.Tests;

public sealed class RouterReplicationTests
{
    [Fact]
    public void BadGpuResultsAreRejectedBeforeInstallingTheTable()
    {
        var world = new ReplicaWorld(1, 1, dense: false);
        world.Advance(0);
        Assert.Throws<ArgumentException>(() => world.UseRoutes(new uint[17], verify: true));

        // The one live bucket and every empty bucket must all have offset zero.
        uint[] table = new uint[18];
        for (int index = 0; index < table.Length; index++)
        {
            table[index] = 1;
            Assert.Throws<InvalidDataException>(() => world.UseRoutes(table, verify: true));
            table[index] = 0;
        }
        world.UseRoutes(table, verify: true);
        var view = new Entity[64];
        Assert.Equal(1, world.Select(0, Priority.Track, view, out _));
        Assert.Equal(world.At(0), view[0]);
    }

    [Fact]
    public void AdvancingTheWorldInvalidatesPreviousRouteOffsets()
    {
        var world = new ReplicaWorld(4000, 500, dense: true);
        var reference = new ReplicaWorld(4000, 500, dense: true);
        world.Advance(0);
        reference.Advance(0);
        var expired = new uint[500 * 18];
        Array.Fill(expired, uint.MaxValue);
        world.UseRoutes(expired, verify: false);
        world.Advance(1);
        reference.Advance(1);
        var expected = new Entity[64];
        var actual = new Entity[64];
        int count = reference.Select(47, Priority.Track, expected, out _);
        Assert.Equal(count, world.Select(47, Priority.Track, actual, out _));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(64)]
    public void BatchesKeepUnevenShardsAndKeyAcksIndependent(int size)
    {
        var trial = new Trial("sockets", 2000, 47, 25, 60, 2, true, Scheduling.Grouped, true);
        using var first = new ViewWorker(trial, 0, 23);
        using var second = new ViewWorker(trial, 23, 24);
        var workers = new[] { first, second };
        var batches = new PublicationBatches(workers, size, new ParallelOptions { MaxDegreeOfParallelism = 2 });
        foreach (var worker in workers) worker.Open();
        var world = new ReplicaWorld(trial.Entities, trial.Players, trial.Dense);
        int expectedKeys = trial.Players;
        for (int tick = 0; tick < trial.Ticks; tick++)
        {
            world.Advance(tick);
            foreach (var worker in workers) worker.Build(world, tick);
            batches.Publish(tick);
            if (tick == 0) continue;
            for (int observer = 0; observer < trial.Players; observer++)
            {
                if ((observer + tick) % 20 == 0) expectedKeys++;
            }
        }
        Assert.Equal(expectedKeys, first.Keys + second.Keys);
        Assert.All(workers.SelectMany(w => w.Totals), count => Assert.Equal(trial.Ticks, count));
        Assert.All(workers, worker =>
        {
            Assert.Equal(0, worker.MissingKeys);
            Assert.Equal(0, worker.Stale);
            Assert.Equal(0, worker.MaxAge);
        });
    }

    [Fact]
    public void BatchesRequireASocketChannelAndAnExplicitPositiveSize()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PublicationBatches([], 0, new ParallelOptions()));
        Assert.Throws<ArgumentException>(() => ReplicationLab.Run([
            "replicate", "lite", "20", "10", "5", "60", "2", "sparse", "Grouped", "delta",
            "invalid.json", "cpu", "64"
        ]));
    }
}
