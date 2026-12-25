using Xunit;

namespace Aurelian.Games.Tests;

public sealed class PiperDriverTests
{
    private static readonly DriverObservation Straight = new(14, 19, 0, 0, 0, false);

    [Fact]
    public void DominatusActsOnTheCurrentObservationIncludingEmergencyBrakingAndFinish()
    {
        var driver = new PiperDriver();
        var fast = Straight with { Speed = 24 };
        var brake = driver.Think(fast);
        Assert.Equal(DrivingIntent.Brake, brake.Intent);
        Assert.True(brake.Input(false).Brake);
        Assert.Equal(0, brake.Gas);

        Assert.Equal(DrivingIntent.Accelerate, driver.Think(Straight).Intent);
        var finish = driver.Think(Straight with { Finished = true });
        Assert.Equal(DrivingIntent.Stop, finish.Intent);
        Assert.True(finish.Input(false).Brake);
        var pad = finish.Input(true);
        Assert.True(pad.Brake);
        Assert.Equal(0, pad.Reverse);
        Assert.Equal(0, pad.Gas);
    }

    [Fact]
    public void EachCarRetainsItsOwnPedalHistoryAndCanCoastThroughASmallCorrection()
    {
        var first = new PiperDriver();
        var second = new PiperDriver();
        var slightExcess = Straight with { Speed = 20 };
        Assert.Equal(DrivingIntent.Accelerate, first.Think(Straight).Intent);
        Assert.Equal(DrivingIntent.Brake, second.Think(Straight with { Speed = 25 }).Intent);
        Assert.Equal(DrivingIntent.Lift, first.Think(slightExcess).Intent);
        Assert.Equal(DrivingIntent.Brake, second.Think(slightExcess).Intent);
        Assert.Equal(DrivingIntent.Brake, first.Think(slightExcess).Intent);
    }

    [Fact]
    public void ReportedScoresBelongToTheTickThatChoseThePedal()
    {
        var driver = new PiperDriver();
        var bend = Straight with { Speed = 20 };
        Assert.Equal(DrivingIntent.Lift, driver.Think(bend).Intent);
        // A trace queried after the switch must retain the bias from acceleration.
        Assert.Equal(.29f, driver.Score(DrivingIntent.Brake), 5);
        Assert.Equal(.46f, driver.Score(DrivingIntent.Lift));
        Assert.Equal(DrivingIntent.Brake, driver.Think(bend).Intent);
        Assert.Equal(.58f, driver.Score(DrivingIntent.Brake), 5);
    }

    [Fact]
    public void SlipAndEdgeRecoveryReleasePowerButDoNotStrandASlowCar()
    {
        var driver = new PiperDriver();
        var sliding = driver.Think(Straight with { RearSlip = -3, Steering = .5f });
        Assert.Equal(DrivingIntent.Stabilize, sliding.Intent);
        Assert.InRange(sliding.Steering, .1f, .49f);
        Assert.Equal(0, sliding.Gas);
        Assert.Equal(0, sliding.Brake);
        var edge = Straight with { LaneUse = 1 };
        Assert.Equal(DrivingIntent.Stabilize, driver.Think(edge).Intent);
        Assert.Equal(DrivingIntent.Accelerate, driver.Think(edge with { Speed = 0 }).Intent);
    }

    [Fact]
    public void BothActuatorsUseManualInputIncludingTheStickCurveAndDeadZone()
    {
        var driver = new PiperDriver();
        var correction = driver.Think(Straight with { Steering = -.4f, Speed = 19 });
        Assert.Equal(RallyInput.Keys(true, false, true, false, false, false), correction.Input(false));
        var pad = correction.Input(true);
        Assert.True(pad.Analog);
        Assert.InRange(pad.Turn, -.5f, -.1f);
        Assert.InRange(pad.Gas, .1f, .9f);
        var small = driver.Think(Straight with { Steering = .03f });
        Assert.Equal(0, small.Input(true).Turn);
        Assert.Equal(0, small.Input(false).Turn);
    }
}
