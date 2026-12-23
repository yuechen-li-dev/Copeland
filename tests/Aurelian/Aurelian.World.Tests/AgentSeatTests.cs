using Aurelian.World.Agents;
using Xunit;

namespace Aurelian.World.Tests;

public sealed class AgentSeatTests
{
    [Fact]
    public void ReturningOwnerCannotReuseOldDecisionsOrDisconnectTheReplacement()
    {
        var seat = new AgentSeat("car.03");
        var first = seat.Assign("driver", ControllerKind.Human);
        var bot = seat.Assign("piper", ControllerKind.Dominatus);
        Assert.Throws<UnauthorizedAccessException>(() => seat.Observe("driver", 12, id => id));
        var view = seat.Observe("piper", 12, id => (id, Speed: 10));
        Assert.Equal(bot, view.Seat);
        Assert.Equal("car.03", view.View.id);
        var current = seat.Assign("driver", ControllerKind.Human);
        Assert.False(seat.Release(first));
        var late = new AgentRequest<int>(first, 12, 1, 5);
        Assert.Equal(Admission.WrongSeat, seat.Admit("driver", late, IntentDelivery.LatestInput, 13, 5));
        Assert.True(seat.Release(current));
        Assert.Equal(Admission.WrongOwner, seat.Admit("driver", late, IntentDelivery.LatestInput, 13, 5));
    }

    [Fact]
    public void LossyControlsAndOrderedActionsHaveIndependentSequences()
    {
        var seat = new AgentSeat("farmer");
        var lease = seat.Assign("planner", ControllerKind.LanguageModel);
        Admission Submit(long sequence, long observed, IntentDelivery lane = IntentDelivery.OrderedCommand)
        {
            var request = new AgentRequest<string>(lease, observed, sequence, "intent");
            return seat.Admit("planner", request, lane, 100, 8);
        }
        Assert.Equal(Admission.Admitted, Submit(5, 99, IntentDelivery.LatestInput));
        Assert.Equal(Admission.Duplicate, Submit(4, 98, IntentDelivery.LatestInput));
        Assert.Equal(Admission.Gap, Submit(2, 98));
        Assert.Equal(Admission.Invalid, Submit(1, 101));
        Assert.Equal(Admission.StaleObservation, Submit(1, 90));
        Assert.Equal(Admission.Duplicate, Submit(1, 99));
        Assert.Equal(Admission.Admitted, Submit(2, 92));
        Assert.Equal(Admission.Duplicate, Submit(2, 99));
    }
}
