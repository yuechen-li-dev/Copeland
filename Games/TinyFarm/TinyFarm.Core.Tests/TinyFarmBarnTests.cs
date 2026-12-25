using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed partial class TinyFarmBarnTests : TinyFarmTrialFarm
{
    [Fact]
    public void FirstEggUnlocksBothChoicesAndStalePurchasesCannotSpendTwice()
    {
        var state = Yard();
        var request = Request(state, BarnAction.Welcome, DairyKind.Goat);
        var pasture = state.Slice!.Pasture!;
        state.Slice = state.Slice with { Pasture = pasture with { Birds = [new Chicken("Pip", 2)] } };
        Act(state, request, IntentReason.BarnUnavailable);
        state.Slice = state.Slice with { Pasture = pasture };
        var shortOfCoins = state.DeepCopy();
        var player = shortOfCoins.Actor(Player);
        shortOfCoins.MutableActors[shortOfCoins.MutableActors.IndexOf(player)] = player with { Money = 17 };
        Act(shortOfCoins, request, IntentReason.InsufficientFunds);
        state = RoundTrip(Act(state, request));
        Assert.Equal(82, state.Actor(Player).Money);
        Act(state, request, IntentReason.BarnUnavailable);
        Act(state, Request(state, BarnAction.Welcome, DairyKind.Goat), IntentReason.BarnUnavailable);
        state = Act(state, Request(state, BarnAction.Name, DairyKind.Goat) with { Name = "Maple" });
        state = RoundTrip(Act(state, Request(state, BarnAction.Welcome)));
        Assert.Equal(62, state.Actor(Player).Money);
        Assert.Equal("Sorrel", Cow(state).Name);
        Act(state, Request(state, BarnAction.Name) with { Name = "maple" }, IntentReason.BarnUnavailable);
        Act(state, Request(state, BarnAction.Milk), IntentReason.BarnUnavailable);
        var away = AtBed(state);
        Act(away, Request(away, BarnAction.Brush), IntentReason.WrongLocation);
    }

    [Fact]
    public void DominatusChoosesJourneysFromSpeciesCompanyAndWeather()
    {
        var state = Pair();
        Assert.Equal(BarnGoal.Manger, Cow(state).Goal);
        state = Act(state, new WaitIntent(120));
        Assert.Equal(BarnGoal.Graze, Cow(state).Goal);
        Assert.Equal(BarnGoal.Browse, Goat(state).Goal);
        Assert.Equal(BarnGoal.Manger, Goat(state).From);
        Assert.Equal(state.Minute, Goat(state).Since);
        state = RoundTrip(Act(state, new WaitIntent(1)));
        Assert.Equal(1, state.Minute - Goat(state).Since);
        state = Act(state, new WaitIntent(239));
        Assert.Equal(BarnGoal.Company, Cow(state).Goal);
        Assert.True(Goat(state).Met);
        state = Act(state, new WaitIntent(240));
        state = Act(state, new WaitIntent(240));
        Assert.Equal(BarnGoal.Sleep, Goat(state).Goal);
        Assert.Equal(BarnGoal.Sleep, Cow(state).Goal);
        state = Act(AtBed(state), new SleepIntent());
        state = Act(state, new SleepIntent());
        Assert.True(TinyFarmCalendar.Rains(TinyFarmCommerce.Today(state)));
        state = Act(state, new WaitIntent(120));
        Assert.Equal(BarnGoal.Shelter, Cow(state).Goal);
        Assert.Equal(BarnGoal.Shelter, Goat(state).Goal);
        Assert.True(Cow(state).Met);
    }

    [Fact]
    public void AWeekAtHomeAndAWeekOfSkippedShiftsLeaveExactlyTheSameHerd()
    {
        var yard = Pair();
        var away = AtBed(yard);
        for (int day = 0; day < 7; day++)
        {
            for (int shift = 0; shift < 7; shift++)
            {
                yard = Act(yard, new WaitIntent(120));
            }
            Assert.Equal(TinyFarmBarn.Yard, yard.CurrentScene);
            yard = Act(yard, new WaitIntent(120));
            away = Act(away, new SleepIntent());
            if (day == 3)
            {
                away = RoundTrip(away);
            }
            Assert.Equal(away.Minute, yard.Minute);
            Assert.Equal(away.Slice!.Barn!.Revision, yard.Slice!.Barn!.Revision);
            Assert.Equal(away.Slice.Barn.Herd.Count, yard.Slice.Barn.Herd.Count);
            foreach (var animal in away.Slice.Barn.Herd)
            {
                var present = TinyFarmBarn.Find(yard, animal.Kind)!;
                Assert.Equal(animal.Meals.ToArray(), present.Meals.ToArray());
                Assert.Equal(animal, present with { Meals = animal.Meals });
            }
            yard = ReturnToYard(yard);
        }
        Assert.Single(Cow(away).Meals);
        Assert.Equal(2, Cow(away).Yield(15));
        Assert.Equal(1, Goat(away).Yield(15));
        Assert.Equal(12, Goat(away).MilkDay);
        Assert.Equal(13, Cow(away).MilkDay);
    }

    [Fact]
    public void BrushMilkAndRefillRespectTheDayTheRackAndTheBag()
    {
        var state = Pair();
        for (int i = 0; i < 5; i++)
        {
            state = Act(state, Request(state, BarnAction.Brush));
            Act(state, Request(state, BarnAction.Brush), IntentReason.BarnUnavailable);
            state = ReturnToYard(Act(AtBed(state), new SleepIntent()));
        }
        Assert.True(Cow(state).Rich);
        Assert.Equal(2, Cow(state).Yield(13));
        state = RoundTrip(Act(state, Request(state, BarnAction.Brush)));
        Assert.Equal(3, Cow(state).Yield(13));
        var stack = new InventoryStack(Player, TinyFarmBarn.Milk, TinyFarmCrafting.StackLimit - 2);
        state.MutableInventoryStacks.Add(stack);
        var milk = Request(state, BarnAction.Milk);
        Act(state, milk, IntentReason.InventoryFull);
        state.MutableInventoryStacks.Remove(stack);
        state = RoundTrip(Act(state, milk));
        Assert.Equal(3, Cow(state).Bottles);
        Act(state, Request(state, BarnAction.Milk), IntentReason.BarnUnavailable);
        state = Act(state, Request(state, BarnAction.Brush, DairyKind.Goat));
        state = Act(state, Request(state, BarnAction.Milk, DairyKind.Goat));
        Assert.Equal(5, state.ProductCount(Player, TinyFarmBarn.Milk));
        Assert.Equal(2, Goat(state).Bottles);

        for (int day = 0; day < 5; day++)
        {
            state = Act(AtBed(state), new SleepIntent());
        }
        state = ReturnToYard(state);
        Assert.Empty(Cow(state).Meals);
        Assert.Null(Cow(state).Breakfast);
        Assert.Equal(14, Cow(state).MilkDay);
        state = Act(state, Request(state, BarnAction.Milk));
        Act(state, Request(state, BarnAction.Feed), IntentReason.MissingIngredient);
        var output = TinyFarmProvisioner.Feeds[(int)Ration.Balanced].Output;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, output, 13));
        for (int i = 0; i < TinyFarmBarn.RackSize; i++)
        {
            state = Act(state, Request(state, BarnAction.Feed) with { Feed = Ration.Balanced });
        }
        Act(state, Request(state, BarnAction.Feed) with { Feed = Ration.Balanced }, IntentReason.BarnUnavailable);
        Assert.Equal(1, state.ProductCount(Player, output));
        state = Act(AtBed(state), new SleepIntent());
        Assert.Equal(Ration.Balanced, Cow(state).Breakfast);
        Assert.Equal(19, Cow(state).MilkDay);
        Assert.Equal(11, Cow(state).Meals.Count);
    }

    [Fact]
    public void AQuietStallNeedsGoodFeedForRichMilkAndTrustPersistsWhenHungry()
    {
        var calf = new DairyAnimal(DairyKind.Cow, "Sunny", 1, [], Growth: 2, Trust: 4, Brushed: 4);
        var hungry = calf.Wake(5);
        Assert.Equal(2, hungry.Growth);
        Assert.Equal(4, hungry.Trust);
        Assert.Equal(0, hungry.Yield(5));

        var cow = calf with { Growth = 4, Brushed = 5, Meals = [Ration.Grain] };
        Assert.False(cow.Wake(6).Rich);
        Assert.True((cow with { Met = true }).Wake(6).Rich);
        Assert.True((cow with { Meals = [Ration.Balanced] }).Wake(6).Rich);
        Assert.False((cow with { Trust = 3, Met = true }).Wake(6).Rich);
        Assert.False((cow with { Brushed = 4, Met = true }).Wake(6).Rich);
    }

    [Fact]
    public void StallSelectionCareAndDominatusDecisionsSurviveSerializedReplay()
    {
        var start = Yard();
        var state = start;
        var records = new List<TinyFarmReplayRecord>();
        Record(Request(state, BarnAction.Welcome, DairyKind.Goat));
        Record(Request(state, BarnAction.Name, DairyKind.Goat) with { Name = "Lark" });
        Record(Request(state, BarnAction.Brush, DairyKind.Goat));
        Record(Request(state, BarnAction.Welcome));
        Record(new WaitIntent(120));
        Record(new WaitIntent(240));
        Assert.True(Goat(state).Met);
        Record(Work(state, GrazingAction.Divide));
        Record(Work(state, GrazingAction.Sow, PaddockSide.East, ForageCrop.WinterRye));
        Record(Work(state, GrazingAction.Cut));
        Record(Work(state, GrazingAction.Feeder));
        Record(Work(state, GrazingAction.Rotate));
        var replay = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village", records);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);

        void Record(GameIntent intent)
        {
            var envelope = new IntentEnvelope(Player, intent, state.Minute, records.Count, IntentSourceKind.Human);
            state = Act(state, intent);
            records.Add(new TinyFarmReplayRecord(records.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
    }

    [Fact]
    public void TheRackAndIdentityAreValidatedOnLoad()
    {
        var state = Pair();
        var barn = state.Slice!.Barn!;
        var cow = Cow(state);
        var goat = Goat(state);
        foreach (var corrupt in new[]
        {
            barn with { Herd = [cow, cow] },
            barn with { Herd = [cow, goat with { Name = cow.Name }] },
            barn with { Herd = [cow with { Meals = [(Ration)255] }] },
            barn with { Herd = [cow with { MilkDay = 8 }] },
            barn with { Herd = [cow with { Since = state.Minute + 1 }] }
        })
        {
            state.Slice = state.Slice with { Barn = corrupt };
            Assert.Throws<InvalidDataException>(() => TinyFarmBarn.Validate(state));
        }
    }

    private static DairyAnimal Cow(TinyFarmState state) => TinyFarmBarn.Find(state, DairyKind.Cow)!;
    private static DairyAnimal Goat(TinyFarmState state) => TinyFarmBarn.Find(state, DairyKind.Goat)!;

    private static BarnIntent Request(TinyFarmState state, BarnAction action, DairyKind kind = DairyKind.Cow) =>
        new(action, kind, TinyFarmCommerce.Today(state), state.Slice!.Barn?.Revision ?? 0);

    private TinyFarmState Pair()
    {
        var state = Yard();
        state = Act(state, Request(state, BarnAction.Welcome));
        return Act(state, Request(state, BarnAction.Welcome, DairyKind.Goat));
    }

    private static TinyFarmState Yard()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var state = game.State;
        state.Minute = 7 * 1440 + TinyFarmCalendar.Dawn;
        state.Slice = state.Slice! with
        {
            Wagon = new WagonLedger(1, 8, 0, 8, 1),
            Pasture = new PastureProgress(2, Gate: 2, Coop: 2, Birds: [new Chicken("Pip", 2, 3, Laid: 1)])
        };
        var player = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with { Money = 100 };
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("pasture-gate");
        walk.Portal("barn-path");
        return game.State.DeepCopy();
    }

    private TinyFarmState AtBed(TinyFarmState state)
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        if (state.CurrentScene == TinyFarmBarn.Yard)
        {
            walk.Portal("barn-exit");
            walk.Portal("pasture-exit");
            walk.Portal("residence-entrance");
        }
        walk.ApproachObject(SceneObjectKind.Bed, "player-bed");
        return game.State.DeepCopy();
    }

    private TinyFarmState ReturnToYard(TinyFarmState state)
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("residence-exit");
        walk.Portal("pasture-gate");
        walk.Portal("barn-path");
        return game.State.DeepCopy();
    }
}
