using System.Numerics;
using Dominatus.RTSBenchmark.Simulation;
using Xunit;

namespace Dominatus.Game.Tests;

public sealed class BattleTests
{
    private static Battle Duel() => new([
        new Spawn(0, ShipClass.ScoutFrigate, new(-6, 0, 0)),
        new Spawn(1, ShipClass.NeedleDrone, new(6, 0, 0))
    ]);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LethalShotsFromTheSameFrameTrade(bool reverse)
    {
        var battle = Duel();
        foreach (var ship in battle.Ships)
        {
            ship.Shield = 0;
            ship.Hull = 1;
        }
        battle.Step(reverse);
        Assert.Equal(Result.Draw, battle.Outcome);
        Assert.Equal(2, battle.Wrecks.Count);
        Assert.All(battle.Ships, s => Assert.Equal(1, s.LastShot));
    }

    [Fact]
    public void OpeningBattleIsOrderIndependentAndEnds()
    {
        var forward = new Battle();
        var reverse = new Battle(exhaustive: true);
        Assert.Equal(22, forward.Dominion);
        Assert.Equal(28, forward.Collective);
        Assert.Equal(12, forward.Ships.Select(s => s.Spec.Class).Distinct().Count());
        for (int i = 0; i < 120 * Battle.Rate && forward.Outcome == Result.Fighting; i++)
        {
            forward.Step();
            reverse.Step(reverseDecisions: true);
            Assert.Equal(forward.Outcome, reverse.Outcome);
            foreach (var a in forward.Ships)
            {
                var b = reverse.Ships[a.Id];
                Assert.Equal((a.Position, a.Velocity, a.Hull, a.Shield, a.Action, a.LastShot),
                    (b.Position, b.Velocity, b.Hull, b.Shield, b.Action, b.LastShot));
            }
        }
        Assert.NotEqual(Result.Fighting, forward.Outcome);
        Assert.True(forward.MinimumClearance > 0, $"Closest pass {forward.MinimumClearance}");
        int end = forward.Tick;
        var positions = forward.Ships.Select(s => s.Position).ToArray();
        for (int i = 0; i < 7 * Battle.Rate; i++) forward.Step();
        Assert.Equal(end, forward.Tick);
        Assert.Equal(positions, forward.Ships.Select(s => s.Position));
        Assert.All(forward.Ships, s => Assert.Equal(Vector3.Zero, s.Velocity));
        Assert.False(forward.Command([0], new(OrderKind.Move)));
    }

    [Fact]
    public void ScreenDoesNotLeaveUndamagedFleetBehindOnApproach()
    {
        var battle = new Battle();
        var start = battle.Ships.Select(s => s.Position.X).ToArray();
        for (int i = 0; i < 4 * Battle.Rate; i++) battle.Step();
        Assert.Empty(battle.Shots);
        foreach (var ship in battle.Ships)
            Assert.InRange(Math.Abs(ship.Position.X - start[ship.Id]), 12, 17);
    }

    [Fact]
    public void OrdersRespectOwnershipAndDeadTargets()
    {
        var battle = Duel();
        Assert.False(battle.Command([0, 1], new(OrderKind.Hold)));
        Assert.False(battle.Command([0], new(OrderKind.Focus, Target: 0)));
        Assert.False(battle.Command([0], new(OrderKind.Move, new(float.NaN, 0, 5))));
        Assert.Equal(OrderKind.Auto, battle.Ships[0].Order.Kind);
        Assert.True(battle.Command([0], new(OrderKind.Focus, Target: 1)));
        battle.Ships[1].Hull = 2;
        battle.Ships[1].Shield = 4;
        battle.Step();
        Assert.Equal(Result.Victory, battle.Outcome);
        Assert.Equal(OrderKind.Auto, battle.Ships[0].Order.Kind);
        Assert.Equal(21, battle.Ships[0].Shield);
        Assert.Equal(80, battle.Ships[0].Hull);
    }

    [Fact]
    public void HumanMoveEndsAtDistinctSlotsAndHoldsWhileCaptainsFight()
    {
        var battle = new Battle();
        Assert.True(battle.Command([1, 0], new(OrderKind.Move, new(-48, 0, 5))));
        var first = battle.Ships[0].Order.Point;
        Assert.NotEqual(first, battle.Ships[1].Order.Point);
        for (int i = 0; i < Battle.Rate * 4; i++) battle.Step();
        Assert.True(Vector3.Distance(first, battle.Ships[0].Position) < 1,
            $"Expected {first}, got {battle.Ships[0].Position}, {battle.Ships[0].Order}");
        Assert.Equal(OrderKind.Hold, battle.Ships[0].Order.Kind);
        Assert.True(battle.Command([0], new(OrderKind.Auto)));
        for (int i = 0; i < Battle.Rate; i++) battle.Step();
        Assert.True(battle.Ships[0].Position.X > first.X + 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSameOpeningCanBeLostByChangingOrders(bool focus)
    {
        var kind = focus ? OrderKind.Focus : OrderKind.Hold;
        var battle = new Battle();
        var fleet = battle.Ships.Where(s => s.Blue).Select(s => s.Id).ToArray();
        Assert.True(battle.Command(fleet, new Order(kind, Target: 37)));
        for (int i = 0; i < Battle.Rate * 90 && battle.Outcome == Result.Fighting; i++)
            battle.Step();
        Assert.Equal(Result.Defeat, battle.Outcome);
        Assert.Equal(0, battle.Dominion);
        Assert.True(battle.Collective > 0);
    }

    [Theory]
    [InlineData(960, 600, 0)]
    [InlineData(1537, 864, 1.8f)]
    [InlineData(1024, 768, -2.9f)]
    public void TacticalProjectionMatchesMousePicking(int width, int height, float angle)
    {
        var camera = new TacticalCamera { Center = new(-12, 6), Yaw = angle };
        var size = new Vector2(width, height);
        var desired = new Vector2(-20, -20);
        Assert.True(camera.Project(TacticalCamera.World(desired), size, out var pixel));
        Assert.True(camera.Pick(pixel, size, out var picked));
        Assert.InRange(Vector2.Distance(desired, picked), 0, .05f);
    }
}
