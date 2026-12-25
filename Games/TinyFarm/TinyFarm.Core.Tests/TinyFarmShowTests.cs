using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmShow;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmShowTests : TinyFarmTrialFarm
{
    private TinyFarmState FairDay()
    {
        var state = Farm("square");
        state.Minute = 48 * 1440 + 480;
        Chicken[] birds =
        [
            new("Pip", 2, 3, Trust: 9, Tended: 49, Eggs: 2, Laid: 8, Morning: HenMorning.Double),
            new("Goldie", 2, 3, Trust: 10, Morning: HenMorning.Hungry),
            new("Dot", 48, 1)
        ];
        var herd = new DairyAnimal(DairyKind.Cow, "Maple", 8, [], 4, Trust: 5, Breakfast: Ration.Protein,
            Milked: 49, Bottles: 4, Since: state.Minute);
        var ewe = new FibreAnimal(FibreKind.Sheep, "Bramble", 20, [], 4, Trust: 3,
            Meal: WoolFeed.Protein, Gathered: 2, Since: state.Minute);
        var yarn = new FibreLot(1, FibreKind.Sheep, "Bramble", 45, WoolFeed.Protein, true,
            YarnStage.Leaf, 46, DyePlant.Clover, 47);
        var wool = new FibreLot(2, FibreKind.Sheep, "Bramble", 45, WoolFeed.Protein, false);
        var milk = new MilkOrigin("Maple", DairyKind.Cow, 49, "Balanced", true);
        var previous = milk with { Produced = 15, Rich = false };
        var batch = new DairyBatch(1, DairyRecipe.Curd, DairyCulture.Hearth, 1, previous, 15, 19);
        var wheel = new DairyNote(batch, 48);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmBarn.Milk, 3));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, wheel.Product, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, yarn.Product, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, wool.Product, 1));
        state.Slice = state.Slice! with
        {
            Wagon = new WagonLedger(1, 8, 0, 8, 1),
            Pasture = new PastureProgress(2, Gate: 2, Coop: 2, Birds: birds),
            Barn = new BarnProgress(8, 1, [herd]),
            Dairy = new DairyProgress(2, 1, 1, 0,
                [new(Player, previous), new(Player, milk), new(Player, null, wheel)], [wheel]),
            Wool = new WoolProgress(1, 2, [ewe], [new(Player, yarn), new(Player, wool)], [])
        };
        return new TinyFarmSession(state, definitions).Step(new WaitIntent(60)).State;
    }

    private ContestIntent Enter(TinyFarmState state, string category, string key)
    {
        var slot = Programme.Classes.Single(row => row.Id == category);
        var offer = slot.Offers(state, definitions).Single(row => row.Exhibit.Key == key);
        return new ContestIntent(Id, category, TinyFarmCommerce.Today(state), TinyFarmContests.Album(state).Count, offer.Exhibit);
    }

    [Fact]
    public void IndividualCareAndAnExactNestEggCanWinAlongsideYarn()
    {
        var state = FairDay();
        var pens = Programme.Classes[0].Offers(state, definitions).Select(row => row.Exhibit.Title);
        Assert.Equal(["Pip", "Maple", "Bramble"], pens);
        var stale = Enter(state, Produce, "nest-Hen");
        var hen = Enter(state, Ring, "pen-Hen");
        Assert.Equal(19, hen.Entry.Score.Points);
        state = RoundTrip(Act(state, hen));
        Assert.Equal(58, state.Actor(Player).Money);
        Assert.Equal(3, state.Slice!.Pasture!.Flock.Count);
        Assert.Equal(2, state.Slice.Pasture.Eggs);
        Act(state, hen, IntentReason.AlreadyEntered);
        Act(state, stale, IntentReason.InvalidFestivalChoice);
        state = RoundTrip(Act(state, Enter(state, Produce, "nest-Hen")));
        Assert.Equal(1, state.Slice!.Pasture!.Eggs);
        state = RoundTrip(Act(state, Enter(state, Artisan, "fibre-1")));
        Assert.Equal(2, Assert.Single(TinyFarmWool.Progress(state).Labels).Lot.Number);
        Assert.Equal(3, Wins(state).Count());
        Assert.Equal(1, Titles(state, TinyFarmNursery.Residents(state)[0]));
        Assert.Equal(0, state.Slice!.Fair!.Ribbons);
    }

    [Fact]
    public void FreshLabelWinsOverOldAndPurchasedMilkAndTheCheeseNoteSurvives()
    {
        var state = FairDay();
        var fresh = Enter(state, Produce, "milk-Cow-49");
        var old = Enter(state, Produce, "milk-Cow-15");
        Assert.Equal(17, fresh.Entry.Score.Points);
        Assert.Equal(11, old.Entry.Score.Points);
        var forged = old.Entry with { Score = fresh.Entry.Score };
        Act(state, old with { Entry = forged }, IntentReason.InvalidFestivalChoice);
        state = RoundTrip(Act(state, fresh));
        Assert.Equal(2, state.ProductCount(Player, TinyFarmBarn.Milk));
        var left = TinyFarmDairy.Progress(state).Labels.Where(row => row.Milk is not null);
        Assert.Equal(15, Assert.Single(left).Milk!.Produced);
        state = RoundTrip(Act(state, Enter(state, Artisan, "dairy-1")));
        Assert.Single(TinyFarmDairy.Progress(state).Journal);
        Assert.Equal(0, state.ProductCount(Player, TinyFarmDairy.Aged.Id));
        Assert.Equal(2, Wins(state).Count());
    }

    [Fact]
    public void GatesRecheckDateVenueHostAndClosingTimeAndRejectBrokenHistory()
    {
        var state = FairDay();
        var order = Enter(state, Produce, "fibre-2");
        Act(Farm("residence"), order, IntentReason.FairClosed);
        Act(state, order with { Day = 48 }, IntentReason.FairClosed);
        var date = Programme.Event;
        Assert.Equal(IntentReason.TargetAbsent, date.Admission(state, 49, false,
            state.Actors.First(row => state.ActorScene(row.Id).Scene != date.Venue).Id));
        var before = state.DeepCopy();
        before.Minute--;
        Act(before, order, IntentReason.FairClosed);
        state = RoundTrip(Act(state, order));
        var record = Assert.Single(TinyFarmContests.Album(state));
        Assert.Equal(FairRibbon.Silver, record.Ribbon);
        state.Minute = 48 * 1440 + date.Closes;
        Act(state, order, IntentReason.FairClosed);
        Assert.Equal(77, date.Next(state));
        Assert.True(TinyFarmEvents.Harvest.Playing(state));
        var fair = state.Slice!.Fair!;
        state.Slice = state.Slice with { Fair = fair with { Awards = [record, record] } };
        Assert.Throws<InvalidDataException>(() => TinyFarmContests.Validate(state, definitions));
        state.Slice = state.Slice with { Fair = fair with { Awards = [record with { Coins = 1 }] } };
        Assert.Throws<InvalidDataException>(() => TinyFarmContests.Validate(state, definitions));
    }

    [Fact]
    public void CustomAnnualContestUsesTheSameResolverAndBookOutsideTheSquare()
    {
        var date = new VillageEvent("counter", "Counter day", TinyFarmProvisioner.Shop, 1, 540, 720, FarmSeason.Spring);
        var exhibit = new FestivalExhibit("visit", "Counter bell", "Spring", "show-trophy", 0, new ScoreCard(2, 3, 4));
        var category = new ContestClass("bell", "Bells", TinyFarmProvisioner.Hilda, "Visit the shop.",
            "Pitch", "Time", "Echo", 5, 9, (_, _) => [new ContestOffer(exhibit)], (_, _, row) => row.Entry == exhibit,
            Station: new SceneAnchorId("hilda.hearth"));
        var contest = new VillageContest(date, [category]);
        Assert.Throws<InvalidDataException>(() => new ContestCalendar(contest, contest));
        Assert.Throws<InvalidDataException>(() => new ContestCalendar(contest with { Classes = [category, category] }));
        var content = TinyFarmShowContent.Load(contest);
        var judge = TinyFarmProvisioner.Hilda;
        var schedules = content.Schedules;
        Assert.Equal(category.Station, TinyFarmNpcSchedule.Decide(schedules, judge, 540).SelectedAnchor);
        Assert.NotEqual(category.Station, TinyFarmNpcSchedule.Decide(schedules, judge, 28 * 1440 + 540).SelectedAnchor);
        Assert.Equal(category.Station, TinyFarmNpcSchedule.Decide(schedules, judge, 112 * 1440 + 540).SelectedAnchor);
        var start = TinyFarmVillageLife.Start(content);
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(content, start));
        game.Start();
        game.Execute(new WaitIntent(180));
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("village-lane");
        walk.Walk(new GridPosition(8, 6));
        walk.Portal("cleaver-entrance");
        Assert.False(TinyFarmEvents.Harvest.Open(game.State));
        var order = new ContestIntent(date.Id, category.Id, 1, 0, exhibit);
        Assert.Equal(IntentReason.None, game.Execute(order).Results[0].Reason);
        var bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(game.State, content), content);
        var saved = TinyFarmChunkedSaveCodec.Read(bytes, content).State;
        Assert.Equal(FairRibbon.Gold, Assert.Single(TinyFarmContests.Album(saved)).Ribbon);
        Assert.Empty(Wins(saved));
        saved.Minute = 720;
        Assert.Equal(113, date.Next(saved));
    }
}
