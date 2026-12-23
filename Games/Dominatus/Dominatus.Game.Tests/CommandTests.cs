using System.Numerics;
using Aurelian.Strategy;
using Dominatus.RTSBenchmark.Simulation;
using Xunit;

namespace Dominatus.Game.Tests;

public sealed class CommandTests
{
    [Fact]
    public void ClosingShipCannotPushItsNeighborThroughTheArenaBoundary()
    {
        var limits = new Vector3(60);
        var pinned = new Ship(new Spawn(0, ShipClass.ScoutFrigate, Vector3.UnitY * limits.Y));
        var behind = pinned.Position - Vector3.UnitY * (2 * pinned.Radius + .08f);
        var incoming = new Ship(new Spawn(1, ShipClass.ScoutFrigate, behind));
        incoming.Velocity = Vector3.UnitY * 9;
        Ship[] ships = [pinned, incoming];
        var grid = new ShipGrid(ships, limits, exhaustive: false);
        grid.Rebuild();
        var traffic = new ShipTraffic(ships, limits, grid);
        traffic.Resolve(new Battle.Plan[2]);
        Assert.True(traffic.Velocity[0].Y <= 0);
        Assert.True(traffic.MinimumClearance > 0);
    }

    [Fact]
    public void MirroringDefendersReversesTheAttackWithoutChangingTheClock()
    {
        var original = WarFleet.Create(variant: "command");
        var mirrored = WarFleet.Create(variant: "command");
        foreach (var ship in mirrored.Ships.Where(s => s.Blue))
            ship.Position.Z *= -1;
        original.Step();
        mirrored.Step();

        var left = original.Staff!.Red!;
        var right = mirrored.Staff!.Red!;
        Assert.Equal(-left.Flank, right.Flank);
        Assert.Equal(10, left.Groups.Length);
        Assert.Equal(10, original.Staff.Blue!.Groups.Length);
        Assert.Equal(FleetPlan.Concentrate, left.Plan);
        Assert.Contains(left.Groups, g => g.Task == Mission.Sweep && g.Goal.Y > 30);
        Assert.Contains(left.Groups, g => g.Task == Mission.Sweep && g.Goal.Y < -30);
        Assert.Equal(-left.Groups.Single(g => g.Sector == 0 && g.Fast).Goal.Z,
            right.Groups.Single(g => g.Sector == 0 && g.Fast).Goal.Z);
    }

    [Fact]
    public void ExplicitOrdersDetachShipsUntilReleasedAndRetreatBeatsFormation()
    {
        var battle = WarFleet.Create(variant: "command");
        battle.Step();
        Assert.True(battle.Command([0], new Order(OrderKind.Hold)));
        Assert.True(battle.Command([1], new Order(OrderKind.Move, Vector3.Zero)));
        Assert.True(battle.Command([2], new Order(OrderKind.Focus, Target: 550)));
        for (int i = 0; i < CommandStaff.Interval; i++) battle.Step();
        var staff = battle.Staff!;
        Assert.Equal(497, staff.Blue!.Groups.Sum(group => group.Count));
        Assert.Equal(Maneuver.Guard, battle.Ships[0].Action);
        Assert.Equal(Vector3.Zero, battle.Ships[1].Order.Point);
        Assert.Equal(550, battle.Ships[2].Order.Target);
        Assert.All(staff.Assignments.Take(3), task => Assert.Equal(default, task));
        Assert.True(battle.Command([0, 1, 2], new Order(OrderKind.Auto)));
        for (int i = 0; i < CommandStaff.Interval; i++) battle.Step();
        Assert.Equal(500, staff.Blue.Groups.Sum(group => group.Count));
        Assert.Equal(Maneuver.Reposition, battle.Ships[0].Action);
        var captain = new Captain();
        Assert.Equal(Maneuver.Reposition, captain.Decide(new Contact(OrderKind.Auto, 1, true, true, false, true)));
        Assert.Equal(Maneuver.Withdraw, captain.Decide(new Contact(OrderKind.Auto, .1f, true, true, false, true)));
    }

    [Fact]
    public void CommandBattleSurvivesReversedDecisionsAndDispatchesReliefUnderFire()
    {
        var battle = WarFleet.Create(variant: "command");
        var reversed = WarFleet.Create(variant: "command");
        var scene = new FleetScene();
        var camera = new TacticalCamera { Bounds = battle.Limits, Distance = 445 };
        var selection = new EntitySelection<int>();
        selection.Apply(Enumerable.Range(0, 500), SelectionChange.Replace, battle.Friendly);
        var blue = battle.Staff!.Blue!;
        var red = battle.Staff.Red!;
        bool reinforced = false;
        bool movingFire = false;
        while (battle.Outcome == Result.Fighting && battle.Tick < 75 * Battle.Rate)
        {
            battle.Step();
            reversed.Step(reverseDecisions: true);
            if (blue.Reserve != null)
            {
                Assert.Equal(Mission.Reinforce, blue.Reserve.Task);
                Assert.True(blue.Distress!.Pressure > 0);
                reinforced = true;
            }
            foreach (var ship in battle.Ships)
            {
                var other = reversed.Ships[ship.Id];
                if (ship.Position != other.Position || ship.Hull != other.Hull ||
                    ship.Shield != other.Shield || ship.Action != other.Action || ship.LastShot != other.LastShot)
                    Assert.Fail($"Divergence at {battle.Tick} on ship {ship.Id}.");
                if (ship.LastShot != battle.Tick) continue;
                if (ship.Action == Maneuver.Reposition) movingFire = true;
                var target = battle.Staff.Assignments[ship.Id].FireAt!;
                Assert.NotEqual(ship.Blue, target.Blue);
                if (battle.Outcome == Result.Fighting)
                    Assert.True(Vector3.Distance(ship.DisplayPosition(1), target.DisplayPosition(1)) <= ship.Range + .001f);
            }
            if (battle.Tick % CommandStaff.Interval == 1)
            {
                var frame = scene.Draw(battle, camera, selection, -1, 1.6f, null, 0);
                Assert.InRange(frame.Geometry.Length, 3, 65536);
            }
        }
        Assert.True(reinforced);
        Assert.True(movingFire);
        Assert.True(battle.MinimumClearance > 0);
        Assert.Equal(Result.Victory, battle.Outcome);
        Assert.Equal([FleetPlan.Screen, FleetPlan.Counter, FleetPlan.Pursue], blue.History.Select(h => h.Plan));
        Assert.Equal([FleetPlan.Concentrate, FleetPlan.Assault], red.History.Select(h => h.Plan));
    }
}
