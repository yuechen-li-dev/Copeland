using System.Buffers.Binary;
using System.Text.Json;
using Dominatus.RTSBenchmark.Simulation;
using Xunit;

namespace Aurelian.NetworkLab.Tests;

public sealed class FleetTests
{
    [Fact]
    public void TrialReportsOnlyMeasuredTrafficIncludingRecovery()
    {
        string path = Path.Combine(AppContext.BaseDirectory, $"fleets-{Guid.NewGuid():N}.json");
        try
        {
            int code = FleetTrial.Run(["fleets", "64", "10", "1", "2", "0", "30",
                "adaptive", "280", "packed", path]);
            Assert.Equal(0, code);
            using var report = JsonDocument.Parse(File.ReadAllBytes(path));
            var result = report.RootElement;
            Assert.Equal(64, result.GetProperty("ActivePlayers").GetInt32());
            Assert.Equal(1920, result.GetProperty("Accepted").GetInt32());
            var phases = result.GetProperty("Phases");
            Assert.Equal(640, phases[0].GetProperty("Views").GetInt32());
            // This 640-ship system uses Explore (741 B) and Track (581 B).
            // Each lane fits 14 views on the first capped tick, then all 32.
            Assert.Equal(2 * 14 + 9 * 64, phases[1].GetProperty("Views").GetInt32());
            Assert.Equal(36, result.GetProperty("Throttled").GetInt32());
            Assert.True(phases[1].GetProperty("ViewBytes").GetInt32() <= 640 * 280);
            Assert.Equal(640, phases[2].GetProperty("Views").GetInt32());
            Assert.Equal(18, result.GetProperty("ConservativeLaneTicks").GetInt32());
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OrdersCannotCrossSystemsOrAttackFriendlies()
    {
        var battle = new FleetBattle(8, 10, 2);
        string actor = FleetBattle.Actor(0);
        Assert.False(battle.Resolve(actor, new(ShipActionType.FocusFire, 2)));
        Assert.False(battle.Resolve(actor, new(ShipActionType.FocusFire, 5)));
        Assert.False(battle.Resolve(actor, new(ShipActionType.FocusFire, 8)));
        Assert.False(battle.Resolve(actor, new(ShipActionType.RepairAlly, 4)));
        Assert.True(battle.Resolve(actor, new(ShipActionType.FocusFire, 6)));
        Assert.Equal(1, battle.Accepted[0]);
        var view = battle.Project(actor, Priority.Track);
        Assert.Equal(30, Slots(view).Length);
        Assert.Equal(battle.Ship(6, 0), Slots(view)[10]);
        Assert.All(Slots(view)[10..], index => Assert.Contains(battle.Captain(index), new[] { 4, 6 }));
    }

    private static int[] Slots(byte[] view)
    {
        int count = (view.Length - FleetBattle.Header) / FleetBattle.Record;
        var slots = new int[count];
        for (int i = 0; i < count; i++)
        {
            int offset = FleetBattle.Header + i * FleetBattle.Record;
            slots[i] = BinaryPrimitives.ReadInt32LittleEndian(view.AsSpan(offset));
        }
        return slots;
    }

    [Fact]
    public void CrowdedViewsPinTheFleetAndRotateDistinctEnemyContacts()
    {
        var battle = new FleetBattle(10000, 10, 1);
        const int player = 8433;
        string actor = FleetBattle.Actor(player);
        Assert.Equal(Signals.Crowded, battle.Interest(actor));
        Assert.True(battle.Resolve(actor, new(ShipActionType.FocusFire, 42)));
        int tick = 0;
        foreach (var priority in Enum.GetValues<Priority>())
        {
            var slots = Slots(battle.Project(actor, priority));
            Assert.Equal(ReplicaWorld.Slots(priority), slots.Length);
            Assert.Equal(slots.Length, slots.Distinct().Count());
            Assert.All(slots[..10], index => Assert.Equal(player, battle.Captain(index)));
            Assert.Equal(battle.Ship(42, 0), slots[10]);
            Assert.All(slots[10..], index => Assert.InRange(battle.Captain(index), 0, 4999));
            battle.Step(tick++);
            var next = Slots(battle.Project(actor, priority));
            Assert.Equal(slots[..11], next[..11]);
            Assert.NotEqual(slots[11], next[11]);
        }
    }

    [Fact]
    public void VaryingPrioritiesCoverEveryEnemyWithoutReplayingSlices()
    {
        var battle = new FleetBattle(200, 10, 1);
        string actor = FleetBattle.Actor(0);
        var seen = new HashSet<int>();
        for (int tick = 0; tick < 36; tick++)
        {
            var priority = tick % 2 == 0 ? Priority.Crowd : Priority.Track;
            var view = battle.Project(actor, priority);
            Assert.Equal(view, battle.Project(actor, priority));
            seen.UnionWith(Slots(view)[10..]);
            battle.Step(tick);
        }
        Assert.Equal(1000, seen.Count);
    }

    [Fact]
    public void SimultaneousDamageAndReplacementsIgnoreLaneOrder()
    {
        var forward = new FleetBattle(24, 10, 1);
        var reverse = new FleetBattle(24, 10, 1);
        for (int tick = 0; tick < 100; tick++)
        {
            for (int i = 0; i < forward.Players; i++)
            {
                int other = forward.Players - 1 - i;
                Assert.True(forward.Resolve(FleetBattle.Actor(i), new(ShipActionType.FocusFire, i < 12 ? 12 : 0)));
                Assert.True(reverse.Resolve(FleetBattle.Actor(other), new(ShipActionType.FocusFire, other < 12 ? 12 : 0)));
            }
            forward.Step(tick);
            reverse.Step(tick);
            for (int i = 0; i < forward.Players; i++)
            {
                string actor = FleetBattle.Actor(i);
                Assert.Equal(forward.Project(actor, Priority.Track), reverse.Project(actor, Priority.Track));
            }
        }
        Assert.True(forward.Reinforcements > 0);
        Assert.Equal(forward.Shots, reverse.Shots);
        Assert.Equal(forward.Losses, reverse.Losses);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TwoLoopbackLanesShareOneBattleAndRecoverFromThrottling(bool packed)
    {
        var battle = new FleetBattle(32, 10, 1);
        using var left = new FleetLane(battle, 0, 16, packed);
        using var right = new FleetLane(battle, 16, 16, packed);
        Assert.True(SpinWait.SpinUntil(() => left.Connect() && right.Connect(), TimeSpan.FromSeconds(3)));
        for (int tick = 0; tick < 20; tick++)
        {
            left.SendOrders();
            right.SendOrders();
            battle.Step(tick);
            int bytes = packed ? 280 : 550;
            int budget = tick is >= 4 and < 12 ? bytes : 0;
            left.Publish(budget, true);
            right.Publish(budget, true);
            left.ReceiveViews();
            right.ReceiveViews();
        }
        Assert.All(battle.Accepted, count => Assert.Equal(20, count));
        Assert.True(battle.Shots > 0);
        foreach (var lane in new[] { left, right })
        {
            Assert.Equal(7, lane.LimitedTicks);
            Assert.Equal(1, lane.WorstAge);
            Assert.Equal(19, lane.MinViews);
            Assert.Equal(lane.Views, lane.Echoes);
            Assert.Equal(320, lane.Views + lane.Host.ThrottledViews);
            Assert.Equal(0, lane.Host.RejectedPackets);
        }
    }

    [Fact]
    public void PackedEnvelopesPreserveTheLeaseRevisionAndSequence()
    {
        var ticket = new SeatInvitation(new("fleet.00001", 7), Guid.NewGuid(), new byte[32]);
        var codec = new FleetCodec();
        var order = new FleetOrder(ShipActionType.FocusFire, 9999);
        var request = new Submission<FleetOrder>(new(ticket.Seat, 42, 91, order), Guid.NewGuid());
        byte[] packet = SessionWire.Intent(ticket, request, codec);
        Assert.Equal(90, packet.Length);
        Assert.True(SessionWire.Authenticate(ticket, packet, out var kind));
        Assert.Equal(PacketKind.PackedIntent, kind);
        Assert.True(SessionWire.ReadIntent(ticket, kind, packet, codec, out var decoded));
        Assert.Equal(request, decoded);
        Assert.False(SessionWire.ReadView(ticket, kind, packet, codec, out _));
        Assert.False(SessionWire.ReadIntent<byte[], FleetOrder>(ticket, kind, packet, null, out _));
        Assert.False(SessionWire.ReadIntent(ticket, kind, packet[..^1], codec, out _));
        packet[^1] ^= 1;
        Assert.False(SessionWire.Authenticate(ticket, packet, out _));
    }

    [Fact]
    public void FleetCodecRejectsPartialRecordsAndTrailingData()
    {
        var codec = new FleetCodec();
        byte[] payload = new byte[6];
        var order = new FleetOrder(ShipActionType.FocusFire, 9999);
        Assert.Equal(5, codec.WriteIntent(order, payload));
        Assert.True(codec.ReadIntent(payload.AsSpan(0, 5), out var decoded));
        Assert.Equal(order, decoded);
        Assert.False(codec.ReadIntent(payload, out _));
        Assert.False(codec.ReadIntent(payload.AsSpan(0, 4), out _));
        Assert.False(codec.ReadView(new byte[FleetBattle.Header + 21], out _));
        Assert.False(codec.ReadView(new byte[FleetBattle.Header + 650], out _));
    }
}
