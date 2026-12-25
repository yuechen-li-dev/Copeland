using Xunit;

namespace TinyFarm.Core.Tests;

public sealed partial class TinyFarmBarnTests
{
    private static GrazingIntent Work(TinyFarmState state, GrazingAction action,
        PaddockSide side = PaddockSide.West, ForageCrop crop = ForageCrop.Grass) =>
        new(action, TinyFarmCommerce.Today(state), state.Slice!.Barn!.Revision, side, crop);

    private static GrazingProgress Land(TinyFarmState state) => state.Slice!.Barn!.Grazing!;

    [Fact]
    public void PaddockOrdersRequireTheYardAndCurrentHerdAndCannotEraseStandingForage()
    {
        var state = Pair();
        var divide = Work(state, GrazingAction.Divide);
        Act(AtBed(state), divide, IntentReason.WrongLocation);
        Act(state, Work(state, GrazingAction.Cut), IntentReason.GrazingUnavailable);
        state = RoundTrip(Act(state, divide));
        Act(state, divide, IntentReason.GrazingUnavailable);
        Act(state, Work(state, GrazingAction.Divide), IntentReason.GrazingUnavailable);
        Act(state, Work(state, GrazingAction.Sow, crop: ForageCrop.Clover), IntentReason.GrazingUnavailable);
        Act(state, Work(state, GrazingAction.Open, PaddockSide.East), IntentReason.GrazingUnavailable);
        var cut = Work(state, GrazingAction.Cut);
        state = Act(state, Work(state, GrazingAction.Feeder));
        Act(state, cut, IntentReason.GrazingUnavailable);
        state = Act(state, Work(state, GrazingAction.Cut));
        state = RoundTrip(Act(state, Work(state, GrazingAction.Sow, crop: ForageCrop.Wildflowers)));
        Assert.Equal(6, Land(state).Hay);
        Assert.Equal(new Paddock(ForageCrop.Wildflowers, 0, 70), Land(state).West);
        Assert.Equal(62, state.Actor(Player).Money);
    }

    [Fact]
    public void TomorrowMatchesTheBookThroughRainRackFeedingAndCompost()
    {
        var state = Pair();
        state = Act(state, Work(state, GrazingAction.Divide));
        state = Act(state, Work(state, GrazingAction.Sow, PaddockSide.East, ForageCrop.Clover));
        state = Act(state, Work(state, GrazingAction.Rotate));
        var preview = TinyFarmGrazing.Dawn(state.Slice!.Barn!, 9);
        state = RoundTrip(Act(AtBed(state), new SleepIntent()));
        Assert.Equal(preview.Grazing, Land(state));
        Assert.Equal(new PastureMeal(PaddockSide.West, ForageCrop.Grass), Cow(state).FieldMeal);
        Assert.Equal(8, Cow(state).Meals.Count);
        Assert.Equal(2, Land(state).East.Portions);
        Assert.Equal(PaddockSide.East, Land(state).Next);
        state = ReturnToYard(state);
        Act(state, Work(state, GrazingAction.Compost), IntentReason.GrazingUnavailable);
        state = ReturnToYard(Act(AtBed(state), new SleepIntent()));
        Assert.Null(Goat(state).FieldMeal);
        Assert.Equal(7, Goat(state).Meals.Count);
        Assert.Equal(4, Land(state).Manure);
        Assert.Equal(PaddockSide.East, Land(state).Next);
        state = RoundTrip(Act(state, Work(state, GrazingAction.Compost)));
        Assert.Equal(0, Land(state).Manure);
        Assert.Equal(12, Land(state).ReadyDay);
        state = Act(AtBed(state), new SleepIntent());
        Assert.Equal(0, Land(state).Compost);
        state = ReturnToYard(Act(state, new SleepIntent()));
        Assert.Equal(1, Land(state).Compost);
        int soil = Land(state).West.Soil;
        state = RoundTrip(Act(state, Work(state, GrazingAction.Spread)));
        Assert.Equal(Math.Min(100, soil + 36), Land(state).West.Soil);
        Assert.Equal(0, Land(state).Compost);
        Act(state, Work(state, GrazingAction.Spread), IntentReason.GrazingUnavailable);
    }

    [Fact]
    public void WinterOnlySiloFeedsTwoForExactlyTwentyEightDawns()
    {
        var land = new GrazingProgress(8, new Paddock(ForageCrop.Grass, 9), new Paddock(),
            GrazingMode.West, Feeder: SiloMode.Winter, Hay: 56);
        var barn = HungryPair(land);
        Assert.Equal(56, TinyFarmGrazing.Dawn(barn, 84).Grazing!.Hay);
        for (int day = 85; day <= 112; day++)
        {
            barn = TinyFarmGrazing.Dawn(barn, day);
            Assert.All(barn.Herd, animal => Assert.Equal(new PastureMeal(), animal.FieldMeal));
            Assert.Equal(2 * (112 - day), barn.Grazing!.Hay);
        }
        Assert.Equal(9, barn.Grazing!.West.Portions);
        Assert.Equal(TinyFarmGrazing.HeapSize, barn.Grazing.Manure);
        Assert.All(barn.Herd, animal => Assert.True(animal.Adult));
        var closed = barn with { Grazing = barn.Grazing with { Mode = GrazingMode.Closed } };
        var hungry = TinyFarmGrazing.Dawn(closed, 113);
        Assert.All(hungry.Herd, animal => Assert.False(animal.Fed));
    }

    private static BarnProgress HungryPair(GrazingProgress land) =>
        new(8, 1, [new DairyAnimal(DairyKind.Cow, "Hazel", 8, []),
            new DairyAnimal(DairyKind.Goat, "Pippin", 8, [])], land);

    [Fact]
    public void RyeAloneCanFeedOnSnowAndExhaustedLandRecoversBeforeGrazing()
    {
        int clear = Enumerable.Range(85, 28).First(day => !TinyFarmCalendar.Rains(day));
        var west = new Paddock(ForageCrop.Alfalfa, 10);
        var east = new Paddock(ForageCrop.WinterRye, 5, 19);
        var land = new GrazingProgress(8, west, east, GrazingMode.Rotate);
        var rested = TinyFarmGrazing.Dawn(HungryPair(land), clear).Grazing!;
        Assert.Equal(24, rested.East.Soil);
        Assert.Equal(5, rested.East.Portions);
        Assert.Equal(10, rested.West.Portions);
        Assert.Equal(PaddockSide.East, rested.OpenAt(clear, 2));
        Assert.Equal(1, (east with { Soil = 40 }).DailyGrowth(FarmSeason.Winter));
        Assert.Equal(4, west.DailyGrowth(FarmSeason.Summer));
        Assert.Equal(2, (west with { Soil = 39 }).DailyGrowth(FarmSeason.Summer));
        Assert.Equal(34, new Paddock(ForageCrop.Wildflowers, Soil: 19).FinishDay(FarmSeason.Spring, 0).Soil);
    }

    [Fact]
    public void AScarceBreakfastUsesBothSourcesAndTheHungryAnimalHasFirstClaimTomorrow()
    {
        var land = new GrazingProgress(8, new Paddock(ForageCrop.Grass, 1), new Paddock(), GrazingMode.West);
        var barn = HungryPair(land);
        var cow = barn.Herd[0] with { Meals = [Ration.Grain] };
        var shared = TinyFarmGrazing.Dawn(barn with { Herd = [cow, barn.Herd[1]] }, 9);
        Assert.Equal(Ration.Grain, shared.Herd[0].Breakfast);
        Assert.Equal(ForageCrop.Grass, shared.Herd[1].FieldMeal!.Crop);
        Assert.Equal(2, shared.Grazing!.Manure);

        var shortfall = TinyFarmGrazing.Dawn(barn, 9);
        Assert.True(shortfall.Herd[0].Fed);
        Assert.False(shortfall.Herd[1].Fed);
        Assert.Equal(1, shortfall.Grazing!.First);
        var backup = shortfall.Grazing with { Hay = 1, Feeder = SiloMode.Auto };
        var rain = TinyFarmGrazing.Dawn(shortfall with { Grazing = backup }, 10);
        Assert.True(rain.Herd[1].Fed);
        Assert.False(rain.Herd[0].Fed);
        Assert.Equal(0, rain.Grazing!.Hay);
    }

    [Fact]
    public void FreshAlfalfaCountsTowardRichMilkButStoredHayDoesNot()
    {
        var cow = new DairyAnimal(DairyKind.Cow, "Hazel", 1, [], Growth: 4, Trust: 4, Brushed: 8);
        var alfalfa = new PastureMeal(PaddockSide.West, ForageCrop.Alfalfa);
        Assert.True(cow.Wake(9, alfalfa).Rich);
        Assert.False(cow.Wake(9, new PastureMeal()).Rich);
        Assert.False((cow with { Trust = 3 }).Wake(9, alfalfa).Rich);
    }

    [Fact]
    public void TheLastSlotLeavesForageStandingAndFullStorageCannotBeCutAgain()
    {
        var state = Pair();
        var barn = state.Slice!.Barn!;
        var land = new GrazingProgress(8, new Paddock(ForageCrop.Grass, 7), new Paddock(), Hay: 63);
        state.Slice = state.Slice with { Barn = barn with { Grazing = land } };
        state = RoundTrip(Act(state, Work(state, GrazingAction.Cut)));
        Assert.Equal(64, Land(state).Hay);
        Assert.Equal(6, Land(state).West.Portions);
        Act(state, Work(state, GrazingAction.Cut), IntentReason.GrazingUnavailable);
    }

    [Fact]
    public void BadForageMealsAndOverfullStorageAreRejectedOnLoad()
    {
        var state = Pair();
        state = Act(state, Work(state, GrazingAction.Divide));
        var barn = state.Slice!.Barn!;
        var land = Land(state);
        foreach (var invalid in new[]
        {
            land with { Hay = 65 },
            land with { First = 2 },
            land with { Manure = -1 },
            land with { ReadyDay = 8 },
            land with { Compost = 12, ReadyDay = 10 },
            land with { West = new Paddock(ForageCrop.Grass, 10) },
            land with { East = new Paddock(Portions: 1) },
            land with { East = new Paddock(Soil: -1) }
        })
        {
            state.Slice = state.Slice with { Barn = barn with { Grazing = invalid } };
            Assert.Throws<InvalidDataException>(() => TinyFarmBarn.Validate(state));
        }
        var wrong = Cow(state) with { FieldMeal = new PastureMeal(PaddockSide.West) };
        state.Slice = state.Slice with { Barn = barn with { Herd = [wrong, Goat(state)] } };
        Assert.Throws<InvalidDataException>(() => TinyFarmBarn.Validate(state));
    }
}
