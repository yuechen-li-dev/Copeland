using System.Buffers.Binary;
using System.Diagnostics;
using Xunit;

namespace Aurelian.NetworkLab.Tests;

public sealed class ReplicationTests
{
    [Fact]
    public void GroupingPreservesEveryTransitionAndSkipsStableSignals()
    {
        var grouped = new Priorities(64, Scheduling.Grouped);
        var individual = new Priorities(64, Scheduling.Individual);
        for (int tick = 0; tick < 3; tick++)
        {
            for (int i = 0; i < 64; i++)
            {
                var signal = (Signals)(tick == 0 ? i / 8 : i % 8);
                var expected = PriorityBrain.Direct(signal);
                Assert.Equal(expected, grouped.Update(i, signal, tick));
                Assert.Equal(expected, individual.Update(i, signal, tick));
            }
        }
        Assert.Equal(64 + 56, individual.Calls);
        Assert.Equal(individual.Calls, grouped.Events);
        Assert.Equal(16, grouped.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectionIsLocalBoundedAndRespectsTeamVisibility(bool dense)
    {
        var world = new ReplicaWorld(100000, 10000, dense);
        world.Advance(0);
        var view = new Entity[64];
        int objects = 0;
        int privateObjects = 0;
        foreach (var priority in Enum.GetValues<Priority>())
        {
            for (int observer = 0; observer < 128; observer++)
            {
                Entity self = world.At(observer);
                int count = world.Select(observer, priority, view, out int inspected);
                Assert.InRange(count, 1, ReplicaWorld.Slots(priority));
                Assert.InRange(inspected, count - 1, 160);
                Assert.Equal(self, view[0]);
                Assert.Equal(count, view.Take(count).Select(e => e.Id).Distinct().Count());
                foreach (Entity e in view.AsSpan(0, count))
                {
                    Assert.Equal(world.At(e.Id), e);
                    Assert.InRange(Math.Abs((self.X >> 10) - (e.X >> 10)), 0, 1);
                    Assert.InRange(Math.Abs((self.Z >> 10) - (e.Z >> 10)), 0, 1);
                    if (e.Id < 10000) continue;
                    objects++;
                    if (e.Id % 4 != 0) continue;
                    privateObjects++;
                    Assert.Equal(observer % 4, e.Id / 4 % 4);
                }
                if (dense && priority == Priority.Conserve)
                {
                    Assert.Equal(16, count);
                    Assert.All(view.Take(count), e => Assert.True(e.Id < 10000));
                }
            }
        }
        Assert.True(privateObjects > 0 && privateObjects < objects);
    }

    private static byte[] Encode(SnapshotWriter writer, int tick, Entity[] view, bool key)
    {
        byte[] packet = new byte[801];
        int length = writer.Write(view[0].Id, tick, view, packet, true, out bool full, out var digest);
        Assert.Equal(key, full);
        Assert.Equal(SnapshotReader.Digest(view), digest);
        return packet[..length];
    }

    [Fact]
    public void LosingAKeyAckOrDeltaDoesNotPoisonTheNextView()
    {
        var writer = new SnapshotWriter();
        var reader = new SnapshotReader(0);
        Entity[] view = [new(0, 300, 200, 100, 4)];
        var late = Encode(writer, 0, view, true);
        var replacement = Encode(writer, 1, view, true);
        writer.Acknowledge(0);
        Assert.Equal(1, reader.Apply(replacement));
        var key = Encode(writer, 2, view, true);
        writer.Acknowledge(reader.Apply(key));
        Assert.Equal(-1, reader.Apply(late));
        Assert.Equal(1, reader.Stale);

        view[0] = view[0] with { X = 350 };
        var dropped = Encode(writer, 3, view, false);
        Assert.Equal(37, dropped.Length);
        view[0] = view[0] with { X = 172, Z = 327 };
        var next = Encode(writer, 4, view, false);
        Assert.Equal(37, next.Length);
        Assert.Equal(-1, reader.Apply(next));
        Assert.Equal(SnapshotReader.Digest(view), reader.LastDigest);
        Assert.Equal(-1, reader.Apply(dropped));
        Assert.Equal(4, reader.LastTick);
        var fresh = new SnapshotReader(0);
        Assert.Equal(-1, fresh.Apply(next));
        Assert.Equal(1, fresh.MissingKey);
        Assert.Equal(20, fresh.Apply(Encode(writer, 20, view, true)));
    }

    [Fact]
    public void RejectsBadRouteMasksAndPayloadBeforeAdvancingTheReplica()
    {
        var writer = new SnapshotWriter();
        var reader = new SnapshotReader(0);
        var view = Enumerable.Range(0, 64).Select(i => new Entity(i, 20, 20, 0, 1)).ToArray();
        var key = Encode(writer, 0, view, true);
        Assert.Throws<InvalidDataException>(() => new SnapshotReader(1).Apply(key));
        writer.Acknowledge(reader.Apply(key));
        view[63] = view[63] with { X = 148 };
        var delta = Encode(writer, 1, view, false);
        Assert.Equal(45, delta.Length);
        Assert.Equal(1UL << 63, BinaryPrimitives.ReadUInt64LittleEndian(delta.AsSpan(17)));
        var corrupt = delta.ToArray();
        corrupt[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => reader.Apply(corrupt));
        Assert.Throws<InvalidDataException>(() => reader.Apply(delta[..^1]));
        Assert.Throws<InvalidDataException>(() => reader.Apply([.. delta, 0]));
        corrupt = delta.ToArray();
        corrupt[25] = 1;
        Assert.Throws<InvalidDataException>(() => reader.Apply(corrupt));
        Assert.Equal(0, reader.LastTick);
        reader.Apply(delta);
        reader.Apply(Encode(writer, 2, view[..16], false));
        view[63] = view[63] with { Id = 1234 };
        reader.Apply(Encode(writer, 3, view, false));
        Assert.Equal(SnapshotReader.Digest(view), reader.LastDigest);
    }

    [Theory]
    [InlineData("sockets")]
    [InlineData("lite")]
    public void RealClientsKeepSeparateViewsAndAcknowledgeTheirOwnKeys(string link)
    {
        using ViewChannel channel = link == "lite" ? new LiteViews(101, 4) : new SocketViews(101, 4);
        channel.Open();
        for (int tick = 0; tick < 3; tick++)
        {
            for (int i = 0; i < 4; i++)
            {
                Entity[] view = [new(101 + i, (ushort)tick, 0, 0, 0)];
                channel.Send(i, Encode(channel.Writers[i], tick, view, tick == 0));
            }
            var timer = Stopwatch.StartNew();
            do
            {
                channel.Pump(1);
            }
            while (channel.Readers.Any(r => r.LastTick < tick) && timer.Elapsed.TotalSeconds < 3);
            channel.Pump(1);
            Assert.All(channel.Readers, r => Assert.Equal(tick + 1, r.Received));
        }
    }
}
