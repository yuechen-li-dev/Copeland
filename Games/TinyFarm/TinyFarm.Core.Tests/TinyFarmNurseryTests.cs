using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmNursery;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmNurseryTests : TinyFarmTrialFarm
{
    private TinyFarmState CommonFarm()
    {
        var state = Farm("residence");
        var birds = new[] { "Pip", "Goldie", "Dot" }
            .Select(name => new Chicken(name, 2, 3, Trust: 3, Morning: HenMorning.Mature)).ToArray();
        birds[0] = birds[0] with { Laid = 4 };
        var herd = new DairyAnimal[]
        {
            new(DairyKind.Cow, "Maple", 8, [Ration.Balanced], 4, Trust: 5, Breakfast: Ration.Protein,
                Milked: 35, Bottles: 2, Since: state.Minute),
            new(DairyKind.Goat, "Peach", 8, [], 3, Trust: 3, Breakfast: Ration.Grain, Since: state.Minute)
        };
        var green = Enum.GetValues<FibreKind>().Select(kind => new FibreAnimal(kind,
            TinyFarmWool.Profile(kind).Name, 20, [], TinyFarmWool.Profile(kind).Maturity, Trust: 3,
            Meal: WoolFeed.Protein, Since: state.Minute)).ToArray();
        var source = new MilkOrigin("Maple", DairyKind.Cow, 35, "Balanced", true);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmBarn.Milk, 1));
        state.Slice = state.Slice! with
        {
            Wagon = new WagonLedger(1, 8, 0, 8, 1),
            Pasture = new PastureProgress(2, Gate: 2, Coop: 2, Birds: birds),
            Barn = new BarnProgress(8, 1, herd),
            Dairy = new DairyProgress(1, 0, 0, 0, [new DairyLabel(Player, source)], []),
            Wool = new WoolProgress(1, 0, green, [], [])
        };
        return Walk(state, "residence-exit", "pasture-gate", "common-path");
    }

    private TinyFarmState Walk(TinyFarmState state, params string[] gates)
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        foreach (string gate in gates)
        {
            walk.Portal(gate);
        }
        return RoundTrip(game.State);
    }

    private static NurseryIntent Order(TinyFarmState state, AnimalHome home, Match mate)
    {
        var book = Book(state);
        var action = book.Pending is null ? NurseryAction.Reserve : NurseryAction.Welcome;
        var resident = Residents(state).Single(row => row.Home == home);
        return new NurseryIntent(action, home, mate, TinyFarmCommerce.Today(state), Revision(book), resident.HomeDay);
    }

    [Theory]
    [InlineData(AnimalHome.Hen)]
    [InlineData(AnimalHome.HenTwo)]
    [InlineData(AnimalHome.HenThree)]
    [InlineData(AnimalHome.Cow)]
    [InlineData(AnimalHome.Goat)]
    [InlineData(AnimalHome.Duck)]
    [InlineData(AnimalHome.Rabbit)]
    [InlineData(AnimalHome.Sheep)]
    [InlineData(AnimalHome.Alpaca)]
    [InlineData(AnimalHome.Pig)]
    public void OnlyTheChosenResidentRetiresAndTheNewbornStartsWithFreshRecords(AnimalHome home)
    {
        var state = CommonFarm();
        var before = Residents(state);
        var reserve = Order(state, home, Match.Briar);
        state = RoundTrip(Act(state, reserve));
        Assert.Equal(34, state.Actor(Player).Money);
        Act(state, reserve, IntentReason.NurseryUnavailable);
        int due = Due(Book(state).Pending!);
        state.Minute += (due - 37) * 1440;
        Act(state, Order(state, home, Match.Briar), IntentReason.NurseryUnavailable);
        state.Minute += 1440;
        var move = Order(state, home, Match.Briar);
        Act(state, move with { Match = Match.Brook }, IntentReason.NurseryUnavailable);
        state = RoundTrip(Act(state, move));
        Act(state, move, IntentReason.NurseryUnavailable);
        Assert.Equal(34, state.Actor(Player).Money);
        var line = Pedigree(state, before.Single(row => row.Home == home));
        Assert.Equal(2, line.Length);
        Assert.Equal("Briar #36", line[1].Sire);
        Assert.Equal(0, line[0].ArchiveIndex);
        Assert.Equal(-1, line[1].ArchiveIndex);
        Assert.Equal(before.Single(row => row.Home == home), Assert.Single(Book(state).Retired).Animal);
        var young = Residents(state).Single(row => row.Home == home);
        Assert.Equal(due, young.HomeDay);
        Assert.Equal(0, young.Output);
        Assert.Equal(0, young.Trust);
        Assert.False(young.Adult);
        Assert.Equal(Temper.Gentle, young.Temper);
        Assert.Equal(new Heritage(2, Marking.Chestnut, Temper.Gentle), Line(state, home));
        Assert.Equal(before.Where(row => row.Home != home), Residents(state).Where(row => row.Home != home));
        Assert.True(TinyFarmBarn.Ready(state));
        Assert.Equal("Maple", Assert.Single(state.Slice!.Dairy!.Labels).Milk!.Name);
        Act(state, Order(state, home, Match.Foster), IntentReason.NurseryUnavailable);
    }

    [Fact]
    public void CollectTheCowsLastMilkAndWalkStraightBackToTheNursery()
    {
        var state = CommonFarm();
        var barn = state.Slice!.Barn!;
        var cow = barn.Herd[0] with { MilkDay = 36, MilkDiet = "Protein" };
        state.Slice = state.Slice with { Barn = barn with { Herd = [cow, barn.Herd[1]] } };
        state = Act(state, Order(state, AnimalHome.Cow, Match.Brook));
        state.Minute += 3 * 1440;
        var move = Order(state, AnimalHome.Cow, Match.Brook);
        Act(state, move, IntentReason.NurseryUnavailable);
        state = Walk(state, "common-exit", "barn-path");
        state = Act(state, new BarnIntent(BarnAction.Milk, DairyKind.Cow, 39, state.Slice!.Barn!.Revision));
        state = Walk(state, "barn-exit", "common-path");
        state = RoundTrip(Act(state, move));
        Assert.Equal(3, state.Slice!.Dairy!.Labels.Count);
        Assert.All(state.Slice.Dairy.Labels, label => Assert.Equal("Maple", label.Milk!.Name));
        Assert.Equal(0, TinyFarmBarn.Find(state, DairyKind.Cow)!.Bottles);
    }

    [Fact]
    public void AColdOrUnbondedAnimalCanRetireWithoutBreeding()
    {
        var state = CommonFarm();
        var yard = state.Slice!.Pasture!;
        var birds = yard.Flock.ToArray();
        birds[1] = birds[1] with { Morning = HenMorning.Hungry, Trust = 0 };
        state.Slice = state.Slice with { Pasture = yard with { Birds = birds } };
        var home = AnimalHome.HenTwo;
        var reserve = Order(state, home, Match.Brook);
        Act(state, reserve, IntentReason.NurseryUnavailable);
        state = Act(state, reserve with { Match = Match.Foster });
        state.Minute += 1440 * 12;
        state = RoundTrip(Act(state, Order(state, home, Match.Foster)));
        Assert.Equal(Founder, Line(state, home));
        var current = Residents(state).Single(animal => animal.Home == home);
        var retired = Assert.Single(Book(state).Retired).Animal;
        Assert.Equal(current, Assert.Single(Pedigree(state, current)).Animal);
        Assert.Equal(retired, Assert.Single(Pedigree(state, retired)).Animal);
        Assert.Equal(0, Assert.Single(Book(state).Retired).Animal.Trust);
    }

    [Fact]
    public void OnlyOneNurseryAndNoLostNestOnHandover()
    {
        var state = CommonFarm();
        var reserve = Order(state, AnimalHome.Hen, Match.Brook);
        Act(Walk(state, "common-exit"), reserve, IntentReason.WrongLocation);
        Act(state, reserve with { HomeDay = 4 }, IntentReason.NurseryUnavailable);
        Act(state, reserve with { Day = 30 }, IntentReason.NurseryUnavailable);
        state = Act(state, reserve);
        Act(state, Order(state, AnimalHome.Goat, Match.Foster) with { Action = NurseryAction.Reserve },
            IntentReason.NurseryUnavailable);
        state.Minute += 1440 * 2;
        var yard = state.Slice!.Pasture!;
        var birds = yard.Flock.ToArray();
        birds[0] = birds[0] with { Eggs = 1 };
        state.Slice = state.Slice with { Pasture = yard with { Birds = birds } };
        var move = Order(state, AnimalHome.Hen, Match.Brook);
        Act(state, move, IntentReason.NurseryUnavailable);
        state = Walk(state, "common-exit");
        state = Act(state, new PastureIntent(PastureAction.Collect, 38, yard.Revision));
        state = Walk(state, "common-path");
        state = RoundTrip(Act(state, move));
        Assert.Equal(1, state.ProductCount(Player, TinyFarmPasture.Egg));
        Assert.Equal(4, state.Slice!.Pasture!.Feed.Count);
        Assert.True(TinyFarmBarn.Ready(state));
    }

    [Fact]
    public void CareAndInheritanceHaveFixedLimitsAndNeverRequireABredAnimalForTopQuality()
    {
        var second = Child(Founder, Match.Brook);
        var third = Child(second, Match.Briar);
        var fourth = Child(third, Match.Briar);
        Assert.Equal(new Heritage(2, Marking.Dapple, Temper.Thrifty), second);
        Assert.Equal(new Heritage(3, Marking.Chestnut, Temper.Thrifty), third);
        Assert.Equal(new Heritage(4, Marking.Chestnut, Temper.Gentle), fourth);
        Assert.Equal(2, Tend(0, fourth.Temper));
        Assert.Equal(3, Tend(2, fourth.Temper));
        Assert.Equal(10, Tend(10, fourth.Temper));
        Assert.Equal(Founder, Child(fourth, Match.Foster));
        foreach (var temper in Enum.GetValues<Temper>())
        {
            var adult = new FibreAnimal(FibreKind.Sheep, "Dot", 4, [WoolFeed.Protein],
                Growth: 4, Tended: 12, Trust: 10, Temper: temper);
            Assert.True(adult.Soft(12));
            Assert.Equal(temper == Temper.Thrifty ? 1 : 0, adult.Wake(12).Rack.Count);
            Assert.Empty(adult.Wake(13).Rack);
            Assert.Null((adult with { Rack = [] }).Wake(12).Meal);
            var bird = new Chicken("Pip", 2, 3, Trust: 10, Tended: 11, Temper: temper);
            Assert.Equal(2, bird.Wake(12, Ration.Balanced).Eggs);
        }
    }

    [Fact]
    public void NurseryOrdersReplayAndTamperingCannotInventAnAncestor()
    {
        var start = CommonFarm();
        var order = Order(start, AnimalHome.Cow, Match.Briar);
        var state = Act(start, order);
        var tape = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village",
            [new TinyFarmReplayRecord(0, new IntentEnvelope(Player, order, start.Minute, 0, IntentSourceKind.Human),
                TinyFarmSemanticHash.Compute(state))]);
        var replay = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(tape));
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticReplay.Replay(replay, definitions, "village").FinalHash);
        state.Minute += 3 * 1440;
        state = Act(state, Order(state, AnimalHome.Cow, Match.Briar));
        var row = Assert.Single(Book(state).Retired);
        foreach (var broken in new NurseryProgress[]
        {
            new([row, row]), new([row with { Moved = 37 }]), new([]),
            new([row with { Pair = row.Pair with { Mate = Match.Brook } }])
        })
        {
            state.Slice = state.Slice! with { Nursery = broken };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }
    }
}
