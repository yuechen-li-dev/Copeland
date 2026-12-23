using System.Numerics;
using Aurelian.Strategy;
using Dominatus.RTSBenchmark.Simulation;
using Xunit;

namespace Dominatus.Game.Tests;

public sealed class ShipGridTests
{
    [Fact]
    public void BoundaryQueriesMatchBruteForceInStableOrder()
    {
        var battle = Battle.Crossing(large: true);
        var grid = new ShipGrid(battle.Ships, battle.Limits, exhaustive: false);
        var random = new Random(8430);
        foreach (var ship in battle.Ships)
        {
            var fraction = new Vector3(random.NextSingle(), random.NextSingle(), random.NextSingle());
            ship.Position = (fraction * 2 - Vector3.One) * battle.Limits;
            if (ship.Id % 11 == 0) ship.Hull = 0;
        }
        battle.Ships[1].Position = -battle.Limits;
        battle.Ships[2].Position = -battle.Limits + Vector3.UnitY * 24;
        battle.Ships[3].Position = battle.Limits;
        grid.Rebuild();
        foreach (var ship in battle.Ships.Where(s => s.Alive).Take(80))
        {
            foreach (float radius in new[] { 24, 51, 75, 130 })
            {
                var expected = battle.Ships.Where(other => other.Alive && other != ship &&
                    Vector3.Distance(other.Position, ship.Position) <= radius + .001f);
                Assert.Equal(expected.Select(other => other.Id), grid.Query(ship, radius).ToArray());
            }
        }
    }

    [Fact]
    public void SparseClearanceIncludesPairsBeyondTheContactCells()
    {
        var battle = new Battle([
            new(0, ShipClass.ScoutFrigate, new(-110, -32, -72)),
            new(1, ShipClass.Carrier, new(24, 20, 58)),
            new(2, ShipClass.HiveArk, new(104, 20, 58))
        ]);
        var a = battle.Ships[1];
        var b = battle.Ships[2];
        battle.Step();
        float gap = Vector3.Distance(a.Position, b.Position) - a.Radius - b.Radius;
        Assert.Equal(gap, battle.MinimumClearance, 4);
    }

    [Fact]
    public void ThousandShipTransitMatchesReversedExhaustiveDecisions()
    {
        var battle = Battle.Crossing(large: true);
        var reference = Battle.Crossing(large: true, exhaustive: true);
        Assert.Equal(500, battle.Dominion);
        Assert.Equal(500, battle.Collective);
        var goals = battle.Ships.Select(ship => ship.Order.Point).ToArray();
        var heights = new float[goals.Length];
        Assert.All(battle.Ships, ship =>
        {
            Assert.Equal(0, ship.Position.Y);
            Assert.Equal(0, goals[ship.Id].Y);
            Assert.True(ship.Position.X * goals[ship.Id].X < 0);
        });
        for (int tick = 0; tick < 42 * Battle.Rate; tick++)
        {
            battle.Step();
            reference.Step(reverseDecisions: true);
            foreach (var ship in battle.Ships)
            {
                var other = reference.Ships[ship.Id];
                if (ship.Position != other.Position || ship.Velocity != other.Velocity || ship.Order != other.Order)
                    Assert.Fail($"Grid diverged at step {battle.Tick}, ship {ship.Id}.");
                heights[ship.Id] = Math.Max(heights[ship.Id], Math.Abs(ship.Position.Y));
            }
            Assert.Equal(reference.MinimumClearance, battle.MinimumClearance);
        }
        Assert.Equal((long)battle.Tick * 1000 * 999, reference.NeighborVisits);
        Assert.True(battle.NeighborVisits < reference.NeighborVisits / 10);
        Assert.True(battle.MinimumClearance > 0);
        Assert.All(heights, h => Assert.True(h > 5));
        Assert.All(battle.Ships, ship =>
        {
            Assert.Equal(OrderKind.Hold, ship.Order.Kind);
            Assert.InRange(Vector3.Distance(goals[ship.Id], ship.Position), 0, .01f);
        });
    }

    [Fact]
    public void FleetSelectionFitsAlongsideOneThousandInstancedHulls()
    {
        var battle = Battle.Crossing(large: true);
        var scene = new FleetScene();
        var selection = new EntitySelection<int>();
        selection.Apply(Enumerable.Range(0, 500), SelectionChange.Replace, battle.Friendly);
        var view = scene.Draw(battle, new TacticalCamera(), selection, 0, 1.6f, null, 0);
        Assert.Equal(1000, view.Instances.Count);
        Assert.Equal(2, view.Instances.Select(i => i.Mesh).Distinct().Count());
        Assert.InRange(view.Geometry.Length, 3, 65536);
        foreach (var ship in battle.Ships)
            Assert.Equal(ship.Position, view.Instances[ship.Id].Transform.Translation);
    }
}
