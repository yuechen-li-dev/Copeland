using Aurelian.Networking;
using Aurelian.World.Agents;
using Xunit;

namespace Aurelian.Networking.Tests;

public sealed class InputHistoryTests
{
    private readonly SeatLease seat = new("driver", 3);

    [Fact]
    public void GapsAreRetiredByTheAppliedSequenceOnlyWithinOneLease()
    {
        var inputs = new InputHistory<int>(seat, 4);
        for (int i = 1; i <= 4; i++) inputs.Append(i, 10 * i);
        Assert.True(inputs.Accept(seat, 100, 2));
        Assert.Equal(30, inputs[0]);
        Assert.False(inputs.Accept(new("driver", 2), 101, 4));
        Assert.False(inputs.Accept(new("other", 3), 101, 4));
        Assert.False(inputs.Accept(seat, 99, 4));
        Assert.False(inputs.Accept(seat, 100, 3));
        Assert.False(inputs.Accept(seat, 101, 1));
        Assert.False(inputs.Accept(seat, 101, 5));
        Assert.True(inputs.Accept(seat, 101, 2));
        Assert.Equal(2, inputs.Count);
        inputs.Append(5, 50);
        Assert.Equal(50, inputs[2]);
        Assert.True(inputs.Accept(seat, 104, 5));
        Assert.Equal(0, inputs.Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => inputs[0]);
        Assert.Throws<ArgumentException>(() => inputs.Append(7, 70));
    }

    [Fact]
    public void OverrunIsExplicitAndARecentCheckpointAllowsReplayAgain()
    {
        var inputs = new InputHistory<int>(seat, 2);
        inputs.Append(1, 1);
        inputs.Append(2, 2);
        inputs.Append(3, 3);
        Assert.True(inputs.Overflowed);
        Assert.True(inputs.Accept(seat, 8, 0));
        Assert.True(inputs.Overflowed);
        Assert.True(inputs.Accept(seat, 9, 1));
        Assert.False(inputs.Overflowed);
        Assert.Equal(2, inputs[0]);
        Assert.Equal(3, inputs[1]);
    }
}
