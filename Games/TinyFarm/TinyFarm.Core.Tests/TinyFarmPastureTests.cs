using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmPastureTests : TinyFarmTrialFarm
{
    [Fact]
    public void HildaCountsEarlierDeliveriesAndWaitsUntilDawn()
    {
        var state = Gate();
        state.Slice = state.Slice! with { Wagon = new WagonLedger(1, 7, 0, 7, 1) };
        TinyFarmPasture.Invite(state, 2);
        Assert.Null(state.Slice.Pasture);
        state.Slice = state.Slice with { Wagon = new WagonLedger(1, 8, 0, 8, 1) };
        TinyFarmPasture.Invite(state, 1);
        Assert.Null(state.Slice.Pasture);
        TinyFarmPasture.Invite(state, 2);
        Assert.Equal(2, state.Slice.Pasture!.Visit);
        Act(state, Request(state, PastureAction.Roof), IntentReason.PastureUnavailable);
        Act(state, Request(state, PastureAction.Mend), IntentReason.MissingIngredient);
        var quote = Request(state, PastureAction.BuyGate);
        state = RoundTrip(Act(state, quote));
        Assert.Equal(96, state.Actor(Player).Money);
        Act(state, quote, IntentReason.PastureUnavailable);
        Act(state, Request(state, PastureAction.BuyRoof), IntentReason.WrongLocation);
        state = Act(state, new InteractIntent(new SceneObjectId("pasture-gate")));
        Assert.Equal(TinyFarmPasture.Meadow, state.CurrentScene);
        state = RoundTrip(Act(state, Request(state, PastureAction.BuyRoof)));
        Assert.Equal(90, state.Actor(Player).Money);
        Assert.Equal(4, state.Slice!.Pasture!.Feed.Count);
        Assert.Equal("Pip", Assert.Single(state.Slice.Pasture.Flock).Name);
    }

    [Fact]
    public void FeedingPausesAndResumesWithoutLosingAnEggOrOverfillingANest()
    {
        var state = Coop();
        state = Act(state, Request(state, PastureAction.Name) with { Name = "Penny" });
        state = Act(state, Request(state, PastureAction.Tend));
        Act(state, Request(state, PastureAction.Tend), IntentReason.PastureUnavailable);
        for (int day = 3; day <= 5; day++)
        {
            Wake(state, day);
            Assert.Equal(day - 2, Bird(state).Growth);
            Assert.Equal(0, Bird(state).Eggs);
        }
        Assert.Equal(HenMorning.Mature, Bird(state).Morning);
        var stale = Request(state, PastureAction.Collect);
        Wake(state, 6);
        Act(state, stale, IntentReason.PastureUnavailable);
        Assert.Equal(1, Bird(state).Eggs);
        Wake(state, 7);
        Assert.Equal(HenMorning.Hungry, Bird(state).Morning);
        Assert.Equal(1, Bird(state).Eggs);
        Act(state, Request(state, PastureAction.Feed), IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId("soy-feed"), 3));
        for (int day = 8; day <= 10; day++)
        {
            state = Act(state, Request(state, PastureAction.Feed));
            Wake(state, day);
        }
        Assert.Equal(0, TinyFarmProvisioner.FeedCount(state));
        Assert.Equal(HenMorning.Full, Bird(state).Morning);
        Assert.Equal(3, Bird(state).Laid);
        state = RoundTrip(state);
        Assert.Equal("Penny", Bird(state).Name);
        var stack = new InventoryStack(Player, TinyFarmPasture.Egg, TinyFarmCrafting.StackLimit - 1);
        state.MutableInventoryStacks.Add(stack);
        var collect = Request(state, PastureAction.Collect);
        Act(state, collect, IntentReason.InventoryFull);
        Assert.Equal(3, Bird(state).Eggs);
        state.MutableInventoryStacks.Remove(stack);
        state = RoundTrip(Act(state, collect));
        Assert.Equal(3, state.ProductCount(Player, TinyFarmPasture.Egg));
        Assert.Equal(0, Bird(state).Eggs);
        Act(state, collect, IntentReason.PastureUnavailable);
        Act(state, Request(state, PastureAction.Collect), IntentReason.PastureUnavailable);
    }

    [Fact]
    public void ThreeNamedBirdsShareMealsInOrderEvenAcrossReloads()
    {
        var state = Coop();
        state = Act(state, Request(state, PastureAction.Adopt));
        state = Act(state, Request(state, PastureAction.Adopt));
        Assert.Equal(58, state.Actor(Player).Money);
        Act(state, Request(state, PastureAction.Adopt), IntentReason.PastureUnavailable);
        var rename = Request(state, PastureAction.Name) with { Bird = 1 };
        foreach (var name in new[] { "pip", " ", "123", "BirdWithALongName", "x\ny" })
        {
            Act(state, rename with { Name = name }, IntentReason.PastureUnavailable);
        }
        state = Act(state, rename with { Name = "Rose-Bud" });
        Wake(state, 3);
        Wake(state, 4);
        state = RoundTrip(state);
        Assert.Equal(1, state.Slice!.Pasture!.First);
        Assert.Equal("Rose-Bud", Bird(state, 1).Name);
        Assert.Equal(HenMorning.Hungry, Bird(state, 1).Morning);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId("grain-feed"), 14));
        state = Act(state, Request(state, PastureAction.Feed) with { Feed = Ration.Grain });
        Wake(state, 5);
        Assert.Equal(2, Bird(state, 1).Growth);
        Assert.Equal(HenMorning.Hungry, Bird(state).Morning);
        Assert.Equal(2, state.Slice!.Pasture!.First);
        for (int i = 0; i < TinyFarmPasture.TroughSize; i++)
        {
            state = Act(state, Request(state, PastureAction.Feed) with { Feed = Ration.Grain });
        }
        Act(state, Request(state, PastureAction.Feed) with { Feed = Ration.Grain }, IntentReason.PastureUnavailable);
        Assert.Equal(1, TinyFarmProvisioner.FeedCount(state));
    }

    [Fact]
    public void WinterLayingRewardsCareAndClampsTheExtraEgg()
    {
        var hen = new Chicken("Snow", 1, Growth: 3);
        Assert.Equal(HenMorning.Laid, hen.Wake(84, Ration.Grain).Morning);
        Assert.Equal(HenMorning.Cold, hen.Wake(85, Ration.Grain).Morning);
        Assert.Equal(1, hen.Wake(85, Ration.Balanced).Eggs);
        Assert.Equal(1, (hen with { Tended = 84 }).Wake(85, Ration.Protein).Eggs);
        Assert.Equal(1, (hen with { Trust = 4 }).Wake(85, Ration.Grain).Eggs);
        var cared = hen with { Trust = 4, Tended = 84 };
        Assert.Equal(HenMorning.Double, cared.Wake(85, Ration.Balanced).Morning);
        Assert.Equal(2, cared.Wake(85, Ration.Balanced).Eggs);
        Assert.Equal(3, (cared with { Eggs = 2 }).Wake(85, Ration.Balanced).Eggs);
    }

    [Fact]
    public void CorruptFlocksAndTroughsCannotLoad()
    {
        var state = Coop();
        var yard = state.Slice!.Pasture!;
        var chick = Bird(state);
        foreach (var invalid in new[]
        {
            yard with { Birds = [] },
            yard with { Birds = [chick, chick] },
            yard with { Birds = [chick with { Eggs = 1 }] },
            yard with { Trough = [(Ration)100] },
            yard with { First = 1 }
        })
        {
            state.Slice = state.Slice with { Pasture = invalid };
            Assert.Throws<InvalidDataException>(() => TinyFarmPasture.Validate(state));
        }
    }

    private static Chicken Bird(TinyFarmState state, int index = 0) => state.Slice!.Pasture!.Flock[index];

    private static PastureIntent Request(TinyFarmState state, PastureAction action) =>
        new(action, TinyFarmCommerce.Today(state), state.Slice!.Pasture!.Revision);

    private static void Wake(TinyFarmState state, int day)
    {
        state.Minute = (day - 1) * 1440 + 480;
        TinyFarmPasture.Dawn(state, day);
    }

    private static TinyFarmState Gate()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.ApproachObject(SceneObjectKind.Portal, "pasture-gate");
        var state = game.State.DeepCopy();
        state.Minute = 1440 + 480;
        var farmer = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(farmer)] = farmer with { Money = 100 };
        return state;
    }

    private TinyFarmState Coop()
    {
        var state = Gate();
        state.Slice = state.Slice! with { Wagon = new WagonLedger(1, 8, 0, 8, 1) };
        TinyFarmPasture.Invite(state, 2);
        state = Act(state, Request(state, PastureAction.BuyGate));
        state = Act(state, new InteractIntent(new SceneObjectId("pasture-gate")));
        return Act(state, Request(state, PastureAction.BuyRoof));
    }
}
