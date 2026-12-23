using System.Numerics;
using Aurelian.Strategy;
using Dominatus.RTSBenchmark.Simulation;
using Xunit;

namespace Dominatus.Game.Tests;

public sealed class WarFleetTests
{
    [Fact]
    public void BattleMatchesExhaustiveReversedPlanningAndClearsDestroyedHulls()
    {
        var battle = WarFleet.Create();
        var reference = WarFleet.Create(exhaustive: true);
        var report = new BattleReport();
        battle.Report = report;
        Assert.Equal(500, battle.Dominion);
        Assert.Equal(500, battle.Collective);
        Assert.False(battle.Exercise);
        Assert.Equal(12, battle.Ships.Select(s => s.Spec.Class).Distinct().Count());

        var scene = new FleetScene();
        var view = new TacticalCamera { Bounds = battle.Limits };
        var selection = new EntitySelection<int>();
        selection.Apply(Enumerable.Range(0, 500), SelectionChange.Replace, battle.Friendly);
        var initial = scene.Draw(battle, view, selection, -1, 1.6f, null, 0);
        Assert.Equal(12, initial.Instances.Select(i => i.Mesh).Distinct().Count());
        while (battle.Outcome == Result.Fighting && battle.Tick < 60 * Battle.Rate)
        {
            battle.Step();
            reference.Step(reverseDecisions: true);
            Assert.Equal(reference.Volleys, battle.Volleys);
            Assert.Equal(reference.Outcome, battle.Outcome);
            foreach (var ship in battle.Ships)
            {
                var other = reference.Ships[ship.Id];
                if (ship.Position != other.Position || ship.Hull != other.Hull ||
                    ship.Shield != other.Shield || ship.LastShot != other.LastShot || ship.Action != other.Action)
                    Assert.Fail($"Divergence at step {battle.Tick}, ship {ship.Id}.");
            }
            if (battle.Tick % 30 == 0 || battle.Outcome != Result.Fighting)
            {
                var frame = scene.Draw(battle, view, selection, -1, 1.6f, null, 0);
                Assert.Equal(battle.Ships.Where(ship => ship.Alive).Select(ship => $"ship-{ship.Id}"),
                    frame.Instances.Select(i => i.Identity));
                Assert.InRange(frame.Geometry.Length, 3, 65536);
            }
        }

        Assert.True(battle.MinimumClearance > 0);
        Assert.Equal(Result.Victory, battle.Outcome);
        Assert.Equal(337, battle.Dominion);
        Assert.Equal(6788, battle.Volleys);
        Assert.Equal(123, battle.Ships.Count(s => s.Spec.Class == ShipClass.NeedleDrone && s.LastShot == -1));
        Assert.Empty(battle.Shots);
        var transit = Battle.Crossing(large: true);
        var next = scene.Draw(transit, view, selection, -1, 1.6f, null, 0);
        Assert.Equal(1000, next.Instances.Count);
        Assert.Equal(2, next.Instances.Select(i => i.Mesh).Distinct().Count());
    }

    [Fact]
    public void ArmedTransitFiresWithoutCancellingMoveOrders()
    {
        var battle = WarFleet.Create(variant: "transit");
        for (int i = 0; i < Battle.Rate * 45; i++) battle.Step();
        Assert.Equal(Result.Fighting, battle.Outcome);
        Assert.Equal((144, 25, 7296), (battle.Dominion, battle.Collective, battle.Volleys));
        Assert.True(battle.MinimumClearance > 0);
        Assert.All(battle.Ships.Where(s => s.Alive), ship =>
        {
            Assert.Equal(OrderKind.Hold, ship.Order.Kind);
            Assert.InRange(Vector3.Distance(ship.Position, ship.Order.Point), 0, 1);
        });
    }

    [Fact]
    public void TargetQueryHandlesTiesAndDeadPreviousEnemies()
    {
        var battle = new Battle([
            new(0, ShipClass.ScoutFrigate, Vector3.Zero),
            new(1, ShipClass.NeedleDrone, new(0, 30, 0)),
            new(2, ShipClass.SporeFrigate, new(-30, 0, 0))
        ]);
        var grid = new ShipGrid(battle.Ships, battle.Limits, exhaustive: false);
        grid.Rebuild();
        var first = grid.NearestEnemy(battle.Ships[0], battle.Ships[2], out float range);
        Assert.Same(battle.Ships[1], first);
        Assert.Equal(30, range);
        battle.Ships[1].Hull = 0;
        grid.Rebuild();
        Assert.Same(battle.Ships[2], grid.NearestEnemy(battle.Ships[0], first, out _));
    }

    [Fact]
    public void RangeControlPreservesSlotsAndDoesNotModifySharedStats()
    {
        var control = WarFleet.Create(variant: "drone-range");
        var normal = WarFleet.Create();
        foreach (var drone in normal.Ships.Where(ship => ship.Spec.Class == ShipClass.NeedleDrone))
        {
            Assert.Equal(drone.Position, control.Ships[drone.Id].Position);
            Assert.Equal(28 * .72f, drone.Range);
            Assert.Equal(46 * .72f, control.Ships[drone.Id].Range);
        }
    }
}
