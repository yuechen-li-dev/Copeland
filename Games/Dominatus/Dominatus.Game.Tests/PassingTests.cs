using System.Numerics;
using Dominatus.RTSBenchmark.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace Dominatus.Game.Tests;

public sealed class PassingTests(ITestOutputHelper log)
{
    private static Battle Swap(bool blocked)
    {
        var fleet = new List<Spawn>
        {
            new(0, ShipClass.ScoutFrigate, new(-16, 0, 0)),
            new(1, ShipClass.ScoutFrigate, new(16, 0, 0)),
            new(2, ShipClass.HiveArk, new(110, 0, 65))
        };
        if (blocked)
            fleet.Add(new Spawn(3, ShipClass.Carrier, new(0, 10, 0)));
        var battle = new Battle(fleet);
        Assert.True(battle.Command([0], new(OrderKind.Move, new(16, 0, 0))));
        Assert.True(battle.Command([1], new(OrderKind.Move, new(-16, 0, 0))));
        if (blocked)
            Assert.True(battle.Command([3], new(OrderKind.Hold)));
        return battle;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReciprocalOrders(bool blocked)
    {
        var battle = Swap(blocked);
        var reverse = Swap(blocked);
        float peakAcceleration = 0;
        float sideways = 0;
        int changes = 0;
        int last = 0;
        for (int i = 0; i < 300; i++)
        {
            var pilot = battle.Ships[0];
            var before = pilot.Velocity;
            battle.Step();
            reverse.Step(true);
            foreach (var ship in battle.Ships)
                Assert.Equal(ship.Position, reverse.Ships[ship.Id].Position);
            peakAcceleration = Math.Max(peakAcceleration, (pilot.Velocity - before).Length() * Battle.Rate);
            sideways = Math.Max(sideways, Math.Abs(pilot.Position.Z));
            if (Math.Abs(pilot.Velocity.Y) > .1f)
            {
                int direction = Math.Sign(pilot.Velocity.Y);
                if (last == -direction) changes++;
                last = direction;
            }
        }
        log.WriteLine($"gap {battle.MinimumClearance} height {battle.PeakAltitude} acceleration {peakAcceleration} reversals {changes}");
        Assert.True(battle.MinimumClearance > 0);
        Assert.All(battle.Ships.Take(2), ship =>
        {
            Assert.Equal(OrderKind.Hold, ship.Order.Kind);
            Assert.InRange(Vector3.Distance(ship.Order.Point, ship.Position), 0, .01f);
        });
        Assert.True(peakAcceleration <= battle.Ships[0].Acceleration + .01f);
        if (blocked)
        {
            Assert.True(sideways > 4);
            Assert.Equal(new Vector3(0, 10, 0), battle.Ships[3].Position);
        }
        else
        {
            Assert.True(battle.PeakAltitude > 4);
            Assert.Equal(1, changes);
        }
    }

    [Fact]
    public void FasterScoutOvertakesMovingCarrier()
    {
        var battle = new Battle([
            new(0, ShipClass.ScoutFrigate, new(-36, 0, 0)),
            new(1, ShipClass.Carrier, new(-15, 0, 0)),
            new(2, ShipClass.HiveArk, new(110, 0, 65))
        ]);
        battle.Command([0], new(OrderKind.Move, new(45, 0, 0)));
        battle.Command([1], new(OrderKind.Move, new(18, 0, 0)));
        for (int i = 0; i < 300; i++) battle.Step();
        Assert.True(battle.MinimumClearance > 0);
        Assert.True(battle.PeakAltitude > 5);
        Assert.All(battle.Ships.Take(2), ship => Assert.Equal(OrderKind.Hold, ship.Order.Kind));
    }

    [Fact]
    public void HighFlyerDoesNotDisturbStationaryShips()
    {
        var battle = new Battle([
            new(0, ShipClass.ScoutFrigate, new(-30, 16, 0)),
            new(1, ShipClass.Carrier, Vector3.Zero),
            new(2, ShipClass.HiveArk, new(110, 0, 65))
        ]);
        battle.Command([0], new(OrderKind.Move, new(30, 16, 0)));
        battle.Command([1], new(OrderKind.Hold));
        for (int i = 0; i < 240; i++)
        {
            battle.Step();
            Assert.Equal(16, battle.Ships[0].Position.Y);
            Assert.Equal(Vector3.Zero, battle.Ships[1].Position);
        }
        Assert.Equal(OrderKind.Hold, battle.Ships[0].Order.Kind);
    }

    [Fact]
    public void DirectlyOverheadWeaponRangeAndSalvoUseAltitude()
    {
        var battle = new Battle([
            new(0, ShipClass.ScoutFrigate, Vector3.Zero),
            new(1, ShipClass.NeedleDrone, new(0, 33, 0))
        ]);
        battle.Command([0], new(OrderKind.Hold));
        battle.Step();
        Assert.Empty(battle.Shots);
        while (battle.Shots.Count == 0 && battle.Tick < Battle.Rate) battle.Step();
        var shot = Assert.Single(battle.Shots);
        Assert.True(shot.Blue);
        Assert.Equal(Vector3.Zero, shot.From);
        Assert.InRange(shot.To.Y, 29, battle.Ships[0].Range);
    }

    [Fact]
    public void CoincidentStartsSeparateWithoutInvalidHeadings()
    {
        var battle = new Battle([
            new(0, ShipClass.ScoutFrigate, Vector3.Zero),
            new(1, ShipClass.ScoutFrigate, Vector3.Zero),
            new(2, ShipClass.HiveArk, new(110, 0, 65))
        ]);
        battle.Command([0, 1], new(OrderKind.Hold));
        for (int i = 0; i < 120; i++) battle.Step();
        var a = battle.Ships[0];
        var b = battle.Ships[1];
        Assert.True(Vector3.Distance(a.Position, b.Position) >= a.Radius + b.Radius);
        Assert.All(battle.Ships, s => Assert.InRange(s.Facing.LengthSquared(), .999f, 1.001f));
    }

    [Fact]
    public void EntireFleetsPass()
    {
        var battle = Battle.Crossing();
        var reverse = Battle.Crossing();
        var peaks = new float[battle.Ships.Length];
        Assert.All(battle.Ships, ship =>
        {
            Assert.Equal(0, ship.Position.Y);
            Assert.Equal(0, ship.Order.Point.Y);
            Assert.True(ship.Position.X * ship.Order.Point.X < 0);
        });
        float acceleration = 0;
        for (int i = 0; i < 18 * Battle.Rate; i++)
        {
            battle.Step();
            foreach (var ship in battle.Ships)
            {
                peaks[ship.Id] = Math.Max(peaks[ship.Id], Math.Abs(ship.Position.Y));
                var prior = reverse.Ships[ship.Id];
                float change = (ship.Velocity - prior.Velocity).Length() * Battle.Rate;
                Assert.InRange(change, 0, ship.Acceleration + .01f);
                acceleration = Math.Max(acceleration, change);
                Assert.InRange(Vector3.Distance(ship.DisplayPosition(1), prior.Position), 0, .0001f);
            }
            reverse.Step(true);
            foreach (var ship in battle.Ships)
                Assert.Equal(ship.Position, reverse.Ships[ship.Id].Position);
            if (i == 15 * Battle.Rate - 1)
                Assert.All(battle.Ships, ship => Assert.Equal(OrderKind.Hold, ship.Order.Kind));
        }
        log.WriteLine($"gap {battle.MinimumClearance} heights {peaks.Min()} .. {peaks.Max()} acceleration {acceleration}");
        Assert.Equal(80, battle.Ships.Length);
        Assert.True(battle.MinimumClearance > 0);
        Assert.All(peaks, p => Assert.True(p > 3));
        Assert.All(battle.Ships, ship =>
        {
            Assert.Equal(OrderKind.Hold, ship.Order.Kind);
            Assert.InRange(Vector3.Distance(ship.Position, ship.Order.Point), 0, .1f);
        });
    }
}
