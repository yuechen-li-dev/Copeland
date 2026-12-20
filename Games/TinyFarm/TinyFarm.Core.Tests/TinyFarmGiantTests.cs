using Xunit;
using Xunit.Abstractions;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmGiantTests(ITestOutputHelper output)
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private static readonly ActorId Chest = TinyFarmIds.ShippingChest;
    private static readonly FarmPlotId Bed = TinyFarmIds.PlotTwo;
    private readonly TinyFarmDefinitions definitions = TinyFarmGiantContent.Load();

    private TinyFarmState Start(int day = 1, int rank = 1)
    {
        TinyFarmState state = TinyFarmGiantContent.Start(definitions);
        state.Minute = (day - 1) * 1440 + 360;
        int index = state.MutableActors.FindIndex(actor => actor.Id == Player);
        ActorState player = state.Actor(Player);
        state.MutableActors[index] = player with
        {
            Money = 160, Rpg = player.Rpg! with { Skills = [new(TinyFarmSkill.Farming, rank)] }
        };
        Face(state, chest: false);
        return state;
    }

    private static void Face(TinyFarmState state, bool chest)
    {
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            Scene = TinyFarmSceneIds.Farm,
            WorldPosition = chest ? new ScenePosition(7680, 6100) : ScenePosition.FromGrid(new GridPosition(9, 6)),
            Facing = ActorFacing.Up
        };
    }

    private TinyFarmState Act(TinyFarmState state, GameIntent intent, IntentReason expected = IntentReason.None)
    {
        var envelope = new IntentEnvelope(Player, intent, state.Minute, 0, IntentSourceKind.Human);
        ResolutionBatchResult batch = new TinyFarmResolver(definitions).Resolve(state, [envelope]);
        IntentResult result = batch.Results.Single();
        Assert.Equal(expected, result.Reason);
        if (expected != IntentReason.None)
        {
            Assert.Equal(IntentResultStatus.Rejected, result.Status);
            Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(batch.State));
        }
        else
        {
            Assert.Equal(IntentResultStatus.Accepted, result.Status);
        }
        return batch.State;
    }

    private TinyFarmState Dawn(TinyFarmState state)
    {
        state.Minute = (state.Day - 1) * 1440 + 1319;
        return Act(state, new WaitIntent(1));
    }

    private TinyFarmState RoundTrip(TinyFarmState state)
    {
        byte[] bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        TinyFarmState loaded = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(loaded));
        return loaded;
    }

    private TinyFarmState Grow(TinyFarmState state)
    {
        int deadline = state.Day + 120;
        while (state.FarmPlots.Single(plot => plot.Id == Bed).FirstRipe(definitions) < 0)
        {
            Assert.True(state.Day < deadline);
            if (!state.FarmPlots.Single(plot => plot.Id == Bed).WateredToday)
            {
                state = Act(state, new WaterIntent(Bed));
            }
            state = Dawn(state);
            Face(state, chest: false);
        }
        return state;
    }

    private TinyFarmState Buy(TinyFarmState state, CropId crop)
    {
        Face(state, chest: true);
        state = Act(state, new OpenContainerIntent(Chest));
        state = Act(state, new SelectSeedIntent(crop));
        state = Act(state, new OrderSeedIntent(4));
        state = Act(state, new CloseContainerIntent(Chest));
        Face(state, chest: false);
        return state;
    }

    private static FarmPlotState Plot(TinyFarmState state) => state.FarmPlots.Single(row => row.Id == Bed);
    private static ItemState Prize(TinyFarmState state) => state.Items.Single(row => row.Specimen is not null);

    [Fact]
    public void WholeBedHasOnePlantAndNoOrdinaryInteractionCanSplitIt()
    {
        CropId crop = TinyFarmIds.TurnipCrop;
        var breed = new BreedGiantIntent(crop);
        var sow = new SowGiantIntent(Bed, crop);
        Act(Start(rank: 0), breed, IntentReason.GiantLocked);
        Act(Start(), sow, IntentReason.ItemNotOwned);
        TinyFarmState state = RoundTrip(Act(Start(), breed));
        Assert.Equal(2, state.ProductCount(Player, TinyFarmIds.TurnipSeed));
        Assert.Equal(1, state.ProductCount(Player, TinyFarmGiants.Seed(crop)));
        Assert.Equal(17, state.Actor(Player).Rpg!.SpiritCurrent);
        Act(state, breed, IntentReason.MissingIngredient);
        Act(Act(state, new FieldIntent(FieldAction.Clover)), sow, IntentReason.SoilResting);
        Act(Act(state, new PlantIntent(Bed, crop, 3)), sow, IntentReason.PlotOccupied);
        state = Act(state, sow);
        Assert.Equal(-1, Plot(state).FirstEmpty());
        Assert.Single(Plot(state).Plants());
        for (int i = 0; i < 4; i++)
        {
            Act(state, new PlantIntent(Bed, crop, i), IntentReason.PlotOccupied);
            Act(state, new HarvestIntent(Bed, i), IntentReason.CropImmature);
        }
        Act(state, sow, IntentReason.PlotOccupied);
        Act(state, new FieldIntent(FieldAction.Clover), IntentReason.PlotOccupied);
        state = Act(state, new SelectHotbarSlotIntent(new HotbarSlotId(2)));
        Act(state, new UseSelectedIntent(), IntentReason.PlotOccupied);
        state = Grow(state);
        Act(state, new FieldIntent(FieldAction.Sickle), IntentReason.FieldUnavailable);
        state = Act(state, new HarvestIntent(Bed, 3));
        Assert.Equal(0, Plot(state).Count);
        Assert.Null(Plot(state).Giant);
        Assert.Equal(0, state.ProductCount(Player, TinyFarmIds.Turnip));
        Assert.Equal(TinyFarmGiants.Id(1), Prize(state).Id);
        Act(state, new HarvestIntent(Bed), IntentReason.PlotEmpty);
        state = Act(state, new PlantIntent(Bed, crop, 2));
        Assert.Equal(1, Plot(state).Count);
    }

    [Fact]
    public void FailedBreedingDoesNotSpendSpiritAndOnlyAnEmptyBedInReachCanBeSown()
    {
        TinyFarmState state = Start();
        CropId crop = TinyFarmIds.TurnipCrop;
        int index = state.MutableActors.FindIndex(actor => actor.Id == Player);
        ActorState player = state.Actor(Player);
        state.MutableActors[index] = player with { Rpg = player.Rpg! with { SpiritCurrent = 2 } };
        Act(state, new BreedGiantIntent(crop), IntentReason.InsufficientSpirit);
        state.MutableActors[index] = player;
        state = Act(state, new BreedGiantIntent(crop));
        Face(state, chest: true);
        Act(state, new SowGiantIntent(Bed, crop), IntentReason.NotAdjacent);
        state = Act(state, new OpenContainerIntent(Chest));
        ProductId seed = TinyFarmGiants.Seed(crop);
        state = Act(state, new TransferContainerIntent(Chest, true, Product: seed));
        state = Act(state, new CloseContainerIntent(Chest));
        state = Act(RoundTrip(state), new WaitIntent(180));
        Assert.Equal(1, state.ProductCount(Chest, seed));
        Assert.Equal(0, state.ProductCount(Player, seed));
    }

    [Fact]
    public void CareIsRecordedAtDawnAndFrozenWhenRipe()
    {
        var crop = new CropId("cabbage");
        TinyFarmState seeds = Act(Buy(Start(), crop), new BreedGiantIntent(crop));
        TinyFarmState state = Act(seeds, new SowGiantIntent(Bed, crop));
        TinyFarmState late = Dawn(state);
        Face(late, chest: false);
        Assert.Equal(0, Plot(late).GrowthStage);
        Assert.Equal(1, Plot(late).Giant!.Dry);
        TinyFarmState healthy = Grow(state);
        late = Grow(late);
        Assert.Equal(healthy.Day + 1, late.Day);
        Assert.Equal(Plot(healthy).Giant!.Variation, Plot(late).Giant!.Variation);
        Assert.Equal(5, Plot(healthy).Giant!.Wet);
        Assert.Equal(30, Plot(healthy).Giant!.SeasonTotal);
        TinyFarmState rested = RoundTrip(Dawn(RoundTrip(healthy)));
        Assert.Equal(Plot(healthy).Giant, Plot(rested).Giant);
        Face(rested, chest: false);
        var harvest = new HarvestIntent(Bed);
        GiantSpecimen prize = Prize(Act(healthy, harvest)).Specimen!;
        Assert.Equal(prize, Prize(Act(rested, harvest)).Specimen);
        Assert.Equal(prize.Grams - 1080, Prize(Act(late, harvest)).Specimen!.Grams);
        Assert.Equal((late.Day, prize.Grams - 1080), TinyFarmGiants.Forecast(late, definitions, Plot(late)));
        TinyFarmState fed = Grow(Act(state, new FieldIntent(FieldAction.Compost)));
        Assert.True(Prize(Act(fed, harvest)).Specimen!.Grams > prize.Grams);
        seeds.Slice = seeds.Slice! with { Fields = seeds.Slice!.Fields!.Register(crop, 6) };
        TinyFarmState improved = Grow(Act(seeds, new SowGiantIntent(Bed, crop)));
        Assert.True(improved.Day < healthy.Day);
        Assert.True(Prize(Act(improved, harvest)).Specimen!.Grams > prize.Grams);
    }

    [Fact]
    public void ReplayAndStoragePreserveTheChosenGiantAndOnlyMarkedPrizesShip()
    {
        CropId crop = TinyFarmIds.TurnipCrop;
        TinyFarmState initial = Start();
        initial.Minute = 1319;
        TinyFarmState state = initial;
        var tape = new List<TinyFarmReplayRecord>();
        GameIntent[] actions = [new BreedGiantIntent(crop), new SowGiantIntent(Bed, crop), new WaterIntent(Bed), new WaitIntent(1)];
        foreach (GameIntent intent in actions)
        {
            var envelope = new IntentEnvelope(Player, intent, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Act(state, intent);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        TinyFarmReplayEnvelope replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "farm", tape);
        TinyFarmReplayResult result = TinyFarmSemanticReplay.Replay(
            TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay)), definitions, "farm");
        Assert.Equal(result.FinalHash, TinyFarmSemanticHash.Compute(RoundTrip(state)));
        Face(state, chest: false);
        state = Act(Grow(state), new HarvestIntent(Bed));
        ItemState first = Prize(state);
        state = Buy(state, crop);
        state = Act(state, new BreedGiantIntent(crop));
        state = Act(state, new SowGiantIntent(Bed, crop));
        state = Act(Grow(state), new HarvestIntent(Bed));
        ItemId second = TinyFarmGiants.Id(2);
        Assert.NotEqual(first.Id, second);
        Face(state, chest: true);
        state = Act(state, new OpenContainerIntent(Chest));
        state = Act(state, new TransferContainerIntent(Chest, true, Item: first.Id));
        state = Act(state, new TransferContainerIntent(Chest, true, Item: second));
        state = Act(state, new MarkSpecimenIntent(first.Id, true));
        state = Act(state, new MarkSpecimenIntent(first.Id, false));
        state = Act(state, new MarkSpecimenIntent(second, true));
        state = Act(state, new CloseContainerIntent(Chest));
        int coins = state.Actor(Player).Money;
        int price = TinyFarmGiants.SalePrice(definitions, state.Item(second).Specimen!, state.Day);
        state = Act(RoundTrip(state), new WaitIntent(180));
        Assert.Equal(coins + price, state.Actor(Player).Money);
        Assert.Equal(Chest, Prize(state).Owner);
        state = Act(state, new OpenContainerIntent(Chest));
        state = Act(state, new TransferContainerIntent(Chest, false, Item: first.Id));
        Assert.Equal(first, Prize(RoundTrip(state)));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(29, 1)]
    [InlineData(57, 1)]
    [InlineData(85, 1)]
    [InlineData(27, 1)]
    [InlineData(1, 5)]
    [InlineData(1, 10)]
    [InlineData(29, 10)]
    [InlineData(57, 10)]
    [InlineData(85, 10)]
    public void AllSixGiantCyclesAndFourRegularPlantsUseTheSameSeedBudget(int day, int level)
    {
        foreach (CropDefinition crop in definitions.Crops)
        {
            TinyFarmState purchased = Buy(Start(day), crop.Id);
            if (level > 1)
            {
                purchased.Slice = purchased.Slice! with { Fields = purchased.Slice!.Fields!.Register(crop.Id, level) };
            }
            TinyFarmState state = Act(purchased, new BreedGiantIntent(crop.Id));
            state = Act(state, new SowGiantIntent(Bed, crop.Id));
            CropDefinition cycle = TinyFarmGiants.Cycle(crop);
            int expected = TinyFarmCalendar.HarvestDay(cycle, 0, day, TinyFarmFields.SeedBonus(level));
            var forecast = TinyFarmGiants.Forecast(state, definitions, Plot(state));
            state = Grow(state);
            Assert.Equal(expected, state.Day);
            Assert.Equal(expected - day, Plot(state).Giant!.Wet);
            state = Act(state, new HarvestIntent(Bed));
            ItemState prize = Prize(RoundTrip(state));
            Assert.Equal((state.Day, prize.Specimen!.Grams), forecast);
            Assert.Equal(0, Plot(state).Count);
            Assert.Equal(0, state.ProductCount(Player, crop.HarvestItemId));

            TinyFarmState ordinary = purchased;
            for (int i = 0; i < 4; i++)
            {
                ordinary = Act(ordinary, new PlantIntent(Bed, crop.Id, i));
            }
            for (int i = 0; i < crop.Picks; i++)
            {
                ordinary = Grow(ordinary);
                for (int j = 0; j < 4; j++)
                {
                    ordinary = Act(ordinary, new HarvestIntent(Bed));
                }
            }
            Assert.Equal(ordinary.ProductCount(Player, crop.SeedItemId), state.ProductCount(Player, crop.SeedItemId));
            int units = ordinary.ProductCount(Player, crop.HarvestItemId);
            Assert.Equal(4 * crop.Picks * TinyFarmFields.Yield(crop, level), units);
            int cost = 4 * definitions.Item(crop.SeedItemId).BuyPrice;
            double regularDaily = (double)(units * definitions.Item(crop.HarvestItemId).SellPrice - cost) / (ordinary.Day - day);
            double giantDaily = (double)(prize.Price - cost) / (state.Day - day);
            output.WriteLine($"Day {day} Lv{level} {crop.Id.Value} regular {regularDaily:F2} giant {giantDaily:F2} ratio {giantDaily / regularDaily:F3}");
            Assert.InRange(giantDaily / regularDaily, .75, 1.35);
        }
    }

    [Fact]
    public void CorruptFootprintsAndRerolledSpecimensAreRejected()
    {
        CropId crop = TinyFarmIds.TurnipCrop;
        TinyFarmState state = Act(Act(Start(), new BreedGiantIntent(crop)), new SowGiantIntent(Bed, crop));
        TinyFarmState invalid = state.DeepCopy();
        invalid.MutableFarmPlots[1] = Plot(state).WithPlant(2, new FarmPlant(crop, 1, 0, true));
        Assert.Throws<InvalidDataException>(() => RoundTrip(invalid));
        invalid = state.DeepCopy();
        invalid.MutableFarmPlots[1] = Plot(state) with { Giant = Plot(state).Giant! with { Variation = 4 } };
        Assert.Throws<InvalidDataException>(() => RoundTrip(invalid));
        state = Act(Grow(state), new HarvestIntent(Bed));
        ItemState item = Prize(state);
        int index = state.MutableItems.FindIndex(row => row.Id == item.Id);
        state.MutableItems[index] = item with { Specimen = item.Specimen! with { Grams = 1 } };
        Assert.Throws<InvalidDataException>(() => RoundTrip(state));
    }
}
