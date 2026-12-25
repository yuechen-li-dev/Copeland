using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.WoolAction;
using static TinyFarm.Core.FibreKind;

namespace TinyFarm.Core.Tests;

public sealed partial class TinyFarmWoolTests : TinyFarmTrialFarm
{
    private static WoolProgress Book(TinyFarmState state) => TinyFarmWool.Progress(state);

    private static WoolIntent Order(TinyFarmState state, WoolAction action, FibreKind kind = Sheep,
        DyePlant plant = DyePlant.Radish, WoolFeed feed = WoolFeed.Protein)
    {
        var book = Book(state);
        int lot = action switch
        {
            Spin or Bind => book.Next(kind, YarnStage.Raw)?.Number ?? 0,
            Dye => book.Next(kind, YarnStage.Natural)?.Number ?? 0,
            Lift => book.Bath?.Number ?? 0,
            _ => 0
        };
        return new WoolIntent(action, kind, TinyFarmCommerce.Today(state), book.Revision, feed, plant, Lot: lot);
    }

    private static TinyFarmState Green()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var state = game.State;
        state.Minute = 6 * 1440 + TinyFarmCalendar.Dawn;
        state.Slice = state.Slice! with
        {
            Wagon = new WagonLedger(1, 8, 0, 8, 1),
            Pasture = new PastureProgress(2, Gate: 2, Coop: 2, Birds: [new Chicken("Pip", 2, 3, Laid: 1)])
        };
        var player = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with { Money = 50 };
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("pasture-gate");
        walk.Portal("wool-path");
        return game.State.DeepCopy();
    }

    private TinyFarmState NextDay(TinyFarmState state)
    {
        state.Minute = (state.Day - 1) * 1440 + TinyFarmCalendar.Bedtime - 1;
        state = Act(state, new WaitIntent(1));
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("residence-exit");
        walk.Portal("pasture-gate");
        walk.Portal("wool-path");
        return game.State.DeepCopy();
    }

    private TinyFarmState Grown()
    {
        var state = Green();
        foreach (var kind in new[] { Duck, Rabbit, Sheep })
        {
            state = Act(state, Order(state, Welcome, kind));
        }
        for (int i = 0; i < 8; i++)
        {
            if (i < 2)
            {
                state = Act(state, Order(state, Tend));
            }
            state = NextDay(state);
        }
        return RoundTrip(state);
    }

    [Fact]
    public void AdoptionAndCareRespectMoneyNamesDayAndRevision()
    {
        var away = Farm("residence");
        Act(away, Order(away, Welcome), IntentReason.WrongLocation);
        var state = Green();
        var order = Order(state, Welcome);
        state = Act(state, order);
        Act(state, order, IntentReason.WoolUnavailable);
        state = Act(state, Order(state, Welcome, Rabbit));
        state = Act(state, Order(state, Welcome, Duck));
        Assert.Equal(0, state.Actor(Player).Money);
        Act(state, Order(state, Name) with { Name = "thimble" }, IntentReason.WoolUnavailable);
        state = RoundTrip(Act(state, Order(state, Name) with { Name = "Cloud" }));
        Assert.Equal("Cloud", Book(state).Find(Sheep)!.Name);
        Act(state, Order(state, Feed, Duck, feed: WoolFeed.Hay), IntentReason.WoolUnavailable);
        state = Act(state, Order(state, Tend));
        Act(state, Order(state, Tend), IntentReason.WoolUnavailable);
        Act(state, Order(state, Gather), IntentReason.WoolUnavailable);
        Assert.All(Book(state).Animals, animal => Assert.Equal(8, animal.Rack.Count));
    }

    [Fact]
    public void DominatusSendsDucksToRainAndKeepsTheOthersUnderCover()
    {
        var state = Green();
        foreach (var kind in new[] { Duck, Rabbit, Sheep })
        {
            state = Act(state, Order(state, Welcome, kind));
        }
        state = NextDay(NextDay(NextDay(state)));
        Assert.Equal(10, TinyFarmCommerce.Today(state));
        state = RoundTrip(Act(state, new WaitIntent(120)));
        Assert.Equal(WoolGoal.Pond, Book(state).Find(Duck)!.Goal);
        Assert.True(Book(state).Find(Duck)!.Ready);
        Assert.Equal(WoolGoal.Shelter, Book(state).Find(Rabbit)!.Goal);
        Assert.Equal(WoolGoal.Shelter, Book(state).Find(Sheep)!.Goal);
        Assert.False(Book(state).Find(Sheep)!.Adult);
        Assert.True(Book(state).Find(Rabbit)!.Adult);
    }

    [Fact]
    public void WinterTrustAndBalancedFeedPreventTheColdSlowdown()
    {
        var cold = new FibreAnimal(Rabbit, "Kit", 7, [WoolFeed.Protein], Growth: 3);
        Assert.Equal(0, cold.Wake(85).Coat);
        Assert.Equal(1, cold.Wake(86).Coat);
        Assert.Equal(1, (cold with { Trust = 3 }).Wake(85).Coat);
        Assert.Equal(1, (cold with { Tended = 84 }).Wake(85).Coat);
        Assert.Equal(1, (cold with { Rack = [WoolFeed.Balanced] }).Wake(85).Coat);
        var duck = new FibreAnimal(Duck, "Brook", 9, [WoolFeed.Grain], Growth: 2);
        Assert.Equal(1, duck.Wake(88).Coat);
        Assert.Equal(2, duck.Wake(114).Coat);
    }

    [Fact]
    public void WetFleeceNeedsDryingAndOnlyFedMorningsReplaceIt()
    {
        var state = Grown();
        Assert.Equal(15, TinyFarmCommerce.Today(state));
        Assert.All(Book(state).Animals, animal => Assert.True(animal.Ready));
        Act(state, Order(state, Gather), IntentReason.WoolUnavailable);
        state = Act(state, Order(state, Tend));
        state = RoundTrip(Act(state, Order(state, Gather)));
        Assert.Equal(2, Book(state).Labels.Count);
        Assert.All(Book(state).Labels, label => Assert.True(label.Lot.Soft));
        Act(state, Order(state, Gather), IntentReason.WoolUnavailable);
        state = NextDay(state);
        Assert.Equal(0, Book(state).Find(Sheep)!.Coat);
        var item = TinyFarmWool.FeedProduct(WoolFeed.Balanced);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, item, 4));
        for (int i = 0; i < 4; i++)
        {
            state = Act(state, Order(state, Feed, feed: WoolFeed.Balanced));
            state = NextDay(state);
        }
        Assert.Equal(0, state.ProductCount(Player, item));
        var ewe = Book(state).Find(Sheep)!;
        Assert.True(ewe.Ready);
        Assert.True(ewe.Soft(20));
        Assert.Equal(3, ewe.Trust);
    }

    [Theory]
    [InlineData(DyePlant.Radish, YarnStage.Rose)]
    [InlineData(DyePlant.Spinach, YarnStage.Leaf)]
    public void OneBundleAndOnePlantMakeOneLabelledSkein(DyePlant plant, YarnStage colour)
    {
        var state = Grown();
        state = Act(state, Order(state, Gather, Rabbit));
        state = Act(state, Order(state, Name, Rabbit) with { Name = "Storm" });
        var spin = Order(state, Spin, Rabbit);
        Act(state, spin with { Lot = 900 }, IntentReason.WoolUnavailable);
        state = RoundTrip(Act(state, spin));
        Act(state, spin, IntentReason.WoolUnavailable);
        var dye = Order(state, Dye, Rabbit, plant);
        Act(state, dye, IntentReason.WoolUnavailable);
        var pigment = TinyFarmWool.Pigment(plant);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, pigment, 1));
        state = RoundTrip(Act(state, dye));
        Assert.Equal(0, state.ProductCount(Player, pigment));
        Assert.Equal("Thimble", Book(state).Bath!.Producer);
        Assert.Equal(colour, Book(state).Bath!.Stage);
        Assert.Empty(Book(state).Labels);
        Act(state, Order(state, Lift, Rabbit), IntentReason.WoolUnavailable);
        state = NextDay(state);
        Act(state, Order(state, Lift, Duck), IntentReason.WoolUnavailable);
        var lift = Order(state, Lift, Rabbit);
        state = RoundTrip(Act(state, lift));
        Act(state, lift, IntentReason.WoolUnavailable);
        var sample = Assert.Single(Book(state).Samples);
        Assert.Equal(sample, Assert.Single(Book(state).Labels).Lot);
        Assert.Equal(1, state.ProductCount(Player, sample.Product));
        Assert.Equal(27, sample.Price);
        Assert.True(TinyFarmFriendships.CanOffer(definitions, sample.Product));
        Assert.Equal(GiftTaste.Loves, TinyFarmFriendships.Taste(TinyFarmFestival.Ada, sample.Product));
    }

    [Fact]
    public void AFullBagLeavesBothTheCoatAndTheFinishedBathIntact()
    {
        var state = Grown();
        var stack = new InventoryStack(Player, TinyFarmWool.Item(Sheep, YarnStage.Raw).Id, 98);
        state = Act(state, Order(state, Tend));
        state.MutableInventoryStacks.Add(stack);
        Act(state, Order(state, Gather), IntentReason.InventoryFull);
        state.MutableInventoryStacks.Remove(stack);
        state = Act(state, Order(state, Gather));
        state = Act(state, Order(state, Spin));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId("radish"), 2));
        state = Act(state, Order(state, Dye));
        state = Act(state, Order(state, Spin));
        Act(state, Order(state, Dye), IntentReason.WoolUnavailable);
        state = NextDay(state);
        var full = new InventoryStack(Player, Book(state).Bath!.Product, 99);
        state.MutableInventoryStacks.Add(full);
        Act(state, Order(state, Lift), IntentReason.InventoryFull);
        state.MutableInventoryStacks.Remove(full);
        state = RoundTrip(Act(state, Order(state, Lift)));
        Assert.Null(Book(state).Bath);
        Assert.Equal(1, state.ProductCount(Player, new ProductId("radish")));
    }

    [Fact]
    public void ShippingPaysTheSoftPremiumOnceAndLeavesTheSampleBehind()
    {
        var state = Grown();
        state = Act(state, Order(state, Tend));
        state = Act(state, Order(state, Gather));
        state = Act(state, Order(state, Spin));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId("radish"), 1));
        state = Act(state, Order(state, Dye));
        state = NextDay(state);
        state = Act(state, Order(state, Lift));
        var sample = Assert.Single(Book(state).Samples);
        Assert.Equal(28, sample.Price);

        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("wool-exit");
        walk.Portal("pasture-exit");
        state = game.State.DeepCopy();
        var chest = TinyFarmIds.ShippingChest;
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            WorldPosition = new ScenePosition(7680, 6100),
            Facing = ActorFacing.Up
        };
        state = Act(state, new OpenContainerIntent(chest));
        var move = new TransferContainerIntent(chest, true, Product: sample.Product);
        state = Act(state, move);
        state = Act(state, move with { Deposit = false });
        state = Act(state, move);
        state = RoundTrip(Act(state, new CloseContainerIntent(chest)));
        Assert.Contains(Book(state).Labels, row => row.Owner == chest && row.Lot == sample);
        int before = state.Actor(Player).Money;
        state = RoundTrip(Act(state, new WaitIntent(180)));
        Assert.Equal(before + 28, state.Actor(Player).Money);
        Assert.DoesNotContain(Book(state).Labels, row => row.Lot == sample);
        Assert.Equal(sample, Assert.Single(Book(state).Samples));
    }

    [Fact]
    public void InvalidFeedDuplicateLabelsAndImpossibleDyesFailValidation()
    {
        var state = Grown();
        state = Act(state, Order(state, Gather, Duck));
        var book = Book(state);
        var first = book.Find(Duck)!;
        var label = Assert.Single(book.Labels);
        foreach (var invalid in new[]
        {
            book with { Animals = [first with { Rack = [WoolFeed.Hay] }] },
            book with { Animals = [first with { Coat = 7 }] },
            book with { Labels = [] },
            book with { Labels = [label, label] },
            book with { Serial = -1 },
            book with { Bath = label.Lot },
            book with { Samples = [label.Lot] }
        })
        {
            state.Slice = state.Slice! with { Wool = invalid };
            Assert.Throws<InvalidDataException>(() => TinyFarmWool.Validate(state));
        }
    }

    [Fact]
    public void OrdersAndAnimalActivitiesSurviveSerializedReplay()
    {
        var start = Grown();
        start.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId("spinach"), 1));
        var state = start;
        var records = new List<TinyFarmReplayRecord>();
        Record(Order(state, Tend));
        Record(Order(state, Gather));
        Record(Order(state, Spin));
        Record(Order(state, Dye, plant: DyePlant.Spinach));
        Record(new WaitIntent(120));
        var tape = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village", records);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(tape));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);

        void Record(GameIntent intent)
        {
            var envelope = new IntentEnvelope(Player, intent, state.Minute, records.Count, IntentSourceKind.Human);
            state = Act(state, intent);
            records.Add(new TinyFarmReplayRecord(records.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
    }
}
