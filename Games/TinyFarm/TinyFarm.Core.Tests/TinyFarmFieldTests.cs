using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmFieldTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private static readonly ActorId Chest = TinyFarmIds.ShippingChest;
    private static readonly FarmPlotId Bed = TinyFarmIds.PlotTwo;
    private readonly TinyFarmDefinitions definitions = TinyFarmFieldContent.Load();

    private TinyFarmState Start(int day = 1, int coins = 160)
    {
        TinyFarmState state = TinyFarmFieldContent.Start(definitions);
        state.Minute = (day - 1) * 1440 + 360;
        int index = state.MutableActors.FindIndex(actor => actor.Id == Player);
        state.MutableActors[index] = state.Actor(Player) with { Money = coins };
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
        int deadline = state.Day + 20;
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

    private TinyFarmState FullBed(TinyFarmState state, CropId crop)
    {
        Face(state, chest: true);
        state = Act(state, new OpenContainerIntent(Chest));
        state = Act(state, new SelectSeedIntent(crop));
        state = Act(state, new OrderSeedIntent(4));
        state = Act(state, new CloseContainerIntent(Chest));
        Face(state, chest: false);
        for (int i = 0; i < 4; i++)
        {
            state = Act(state, new PlantIntent(Bed, crop, i));
        }
        state = Grow(state);
        for (int i = 0; i < 4; i++)
        {
            state = Act(state, new HarvestIntent(Bed, i));
        }
        return state;
    }

    [Fact]
    public void RotationAvoidsThirdCyclePenaltyAndLiftingDoesNotResetLand()
    {
        CropId turnip = TinyFarmIds.TurnipCrop;
        TinyFarmState first = FullBed(Start(), turnip);
        Assert.Equal(3, first.Day);
        Assert.Equal(1, TinyFarmFields.Skill(first).Rank);
        TinyFarmState repeated = FullBed(FullBed(first, turnip), turnip);
        TinyFarmState rotated = FullBed(FullBed(first, new CropId("radish")), turnip);
        SoilSite tired = repeated.Slice!.Fields!.Soil(Bed);
        SoilSite healthy = rotated.Slice!.Fields!.Soil(Bed);
        Assert.Equal((32, 16, 1), (tired.Fertility, tired.Health, tired.Level));
        Assert.Equal((64, 100, 3), (healthy.Fertility, healthy.Health, healthy.Level));
        Assert.Equal(8, repeated.Day);
        Assert.Equal(8, rotated.Day);
        repeated = Act(repeated, new SelectHotbarSlotIntent(new HotbarSlotId(2)));
        repeated = RoundTrip(Act(repeated, new UseSelectedIntent()));
        repeated = Act(repeated, new UseSelectedIntent());
        Assert.Equal(tired.Health, repeated.Slice!.Fields!.Soil(Bed).Health);
        repeated = Act(repeated, new FieldIntent(FieldAction.Compost));
        Act(repeated, new FieldIntent(FieldAction.Compost), IntentReason.FieldUnavailable);
        repeated = Act(repeated, new FieldIntent(FieldAction.Clover));
        Act(repeated, new PlantIntent(Bed, turnip), IntentReason.SoilResting);
        Act(repeated, new UseSelectedIntent(), IntentReason.SoilResting);
        repeated = RoundTrip(Dawn(repeated));
        Assert.True(TinyFarmFields.Covered(repeated, Bed));
        repeated = Dawn(repeated);
        SoilSite rested = repeated.Slice!.Fields!.Soil(Bed);
        Assert.False(TinyFarmFields.Covered(repeated, Bed));
        Assert.Equal((100, 78, 2), (rested.Fertility, rested.Health, rested.Level));
        Assert.All(rested.Previous, crop => Assert.Null(crop));
    }

    [Fact]
    public void SickleRegistersOncePerGenerationAndReplaysWithBothPlantFormats()
    {
        CropId crop = TinyFarmIds.TurnipCrop;
        TinyFarmState initial = Act(Start(), new PlantIntent(Bed, crop, 0));
        initial = Grow(Act(initial, new PlantIntent(Bed, crop, 1)));
        var tape = new List<TinyFarmReplayRecord>();
        TinyFarmState state = initial;
        GameIntent[] actions = [new FieldIntent(FieldAction.Sickle, 0), new PlantIntent(Bed, crop, 0),
            new PlantIntent(Bed, crop, 3)];
        foreach (GameIntent intent in actions)
        {
            var envelope = new IntentEnvelope(Player, intent, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Act(state, intent);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        TinyFarmReplayEnvelope replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "farm", tape);
        TinyFarmReplayResult result = TinyFarmSemanticReplay.Replay(
            TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay)), definitions, "farm");
        state = RoundTrip(state);
        Assert.Equal(result.FinalHash, TinyFarmSemanticHash.Compute(state));
        Assert.Equal(0, state.ProductCount(Player, TinyFarmIds.Turnip));
        Assert.Equal(3, state.ProductCount(Player, TinyFarmIds.TurnipSeed));
        Assert.Equal(18, state.Actor(Player).Rpg!.SpiritCurrent);
        Assert.Equal(2, state.FarmPlots[1].SeedLevel);
        Assert.Equal(1, state.FarmPlots[1].NorthEast!.SeedLevel);
        Assert.Equal(2, state.FarmPlots[1].SouthEast!.SeedLevel);
        Act(state, new FieldIntent(FieldAction.Sickle, 1), IntentReason.FieldUnavailable);
        state.MutableFarmPlots[1] = state.FarmPlots[1] with { SeedLevel = 3 };
        Assert.Throws<InvalidDataException>(() => TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions));
    }

    [Fact]
    public void RegisteredPacketsCanReachLevelTenThroughFarmingAndCare()
    {
        TinyFarmState state = Start();
        CropId crop = TinyFarmIds.TurnipCrop;
        for (int level = 1; level <= 10; level++)
        {
            while (level < 10 && TinyFarmFields.Skill(state).Rank < level - 1)
            {
                Assert.True(state.Day < 224);
                state = FullBed(state, crop);
                Face(state, chest: true);
                state = Act(state, new OpenContainerIntent(Chest));
                int amount = state.ProductCount(Player, TinyFarmIds.Turnip);
                state = Act(state, new TransferContainerIntent(Chest, true, amount, Product: TinyFarmIds.Turnip));
                state = Act(state, new CloseContainerIntent(Chest));
                Face(state, chest: false);
                state = Act(state, new FieldIntent(FieldAction.Clover));
                state = Dawn(Dawn(state));
                Face(state, chest: false);
            }
            state = Grow(Act(state, new PlantIntent(Bed, crop)));
            Assert.Equal(level, state.FarmPlots[1].SeedLevel);
            if (level < 10)
            {
                state = Act(state, new FieldIntent(FieldAction.Sickle));
            }
        }
        Act(state, new FieldIntent(FieldAction.Sickle), IntentReason.FieldUnavailable);
        int before = state.ProductCount(Player, TinyFarmIds.Turnip);
        state = Act(state, new HarvestIntent(Bed));
        Assert.Equal(before + 4, state.ProductCount(Player, TinyFarmIds.Turnip));
        Assert.Equal(188, state.Day);
    }

    [Theory]
    [InlineData("radish", 2, 26)]
    [InlineData("cabbage", 5, 54)]
    [InlineData("eggplant", 10, 28)]
    [InlineData("spinach", 10, 110)]
    public void SelaSellsTheRegisteredLevelAndPredictsAllPicks(string name, int level, int day)
    {
        TinyFarmState state = Start(day);
        CropDefinition crop = definitions.Crop(new CropId(name));
        state.Slice = state.Slice! with { Fields = state.Slice!.Fields!.Register(crop.Id, level) };
        CropReturn forecast = TinyFarmMarket.Forecast(definitions, crop, day, level);
        Face(state, chest: true);
        state = Act(state, new OpenContainerIntent(Chest));
        state = Act(state, new SelectSeedIntent(crop.Id));
        state = Act(state, new OrderSeedIntent());
        state = Act(state, new CloseContainerIntent(Chest));
        Face(state, chest: false);
        state = Act(state, new PlantIntent(Bed, crop.Id));
        Assert.Equal(level, state.FarmPlots[1].SeedLevel);
        int revenue = 0;
        for (int pick = 0; pick < crop.Picks; pick++)
        {
            state = Grow(state);
            if (pick == 0)
            {
                Assert.Equal(forecast.FirstDay, state.Day);
            }
            int before = state.ProductCount(Player, crop.HarvestItemId);
            state = Act(state, new HarvestIntent(Bed));
            int count = state.ProductCount(Player, crop.HarvestItemId) - before;
            revenue += count * TinyFarmMarket.Price(definitions.Item(crop.HarvestItemId), state.Day);
        }
        Assert.Equal(forecast.LastDay, state.Day);
        Assert.Equal(forecast.NetCoins, revenue - definitions.Item(crop.SeedItemId).BuyPrice);
    }

    private static void FaceMeadow(TinyFarmState state, int x, int y)
    {
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            Scene = TinyFarmSceneIds.Farm,
            WorldPosition = ScenePosition.FromGrid(new GridPosition(x, y)),
            Facing = ActorFacing.Down
        };
    }

    [Fact]
    public void ChargesScaleWithPracticeAndSkipExistingOrAlreadyWetBeds()
    {
        TinyFarmState state = Act(Start(), new SelectHotbarSlotIntent(new HotbarSlotId(2)));
        FaceMeadow(state, 8, 7);
        Act(state, new ChargeIntent(1), IntentReason.FieldUnavailable);
        SetRank(1);
        state = Act(state, new ChargeIntent(1));
        Assert.Equal(5, state.FarmPlots.Count);
        Act(state, new ChargeIntent(1), IntentReason.NoToolTargets);
        Act(state, new ChargeIntent(2), IntentReason.FieldUnavailable);
        SetRank(3);
        state = Act(state, new ChargeIntent(2));
        Assert.Equal(11, state.FarmPlots.Count);
        Assert.Equal(11, state.Actor(Player).Rpg!.SpiritCurrent);
        state = Act(state, new SelectHotbarSlotIntent(new HotbarSlotId(1)));
        for (int x = 7; x <= 9; x++)
        {
            FaceMeadow(state, x, 7);
            state = Act(state, new PlantIntent(TinyFarmCultivation.MeadowId(new GridPosition(x, 8)), TinyFarmIds.TurnipCrop));
        }
        FaceMeadow(state, 8, 7);
        SetRank(5);
        state = Act(state, new ChargeIntent(1));
        Assert.Equal(3, state.FarmPlots.Count(bed => bed.WateredToday));
        Assert.Equal(9, state.Actor(Player).Rpg!.SpiritCurrent);
        Act(state, new ChargeIntent(1), IntentReason.NoToolTargets);
        state = Act(state, new SelectHotbarSlotIntent(new HotbarSlotId(2)));
        FaceMeadow(state, 2, 4);
        state = Act(state, new ChargeIntent(2));
        FaceMeadow(state, 2, 7);
        Act(state, new ChargeIntent(2), IntentReason.InsufficientSpirit);

        void SetRank(int rank)
        {
            int index = state.MutableActors.FindIndex(actor => actor.Id == Player);
            ActorState player = state.Actor(Player);
            state.MutableActors[index] = player with { Rpg = player.Rpg! with { Skills = [new(TinyFarmSkill.Farming, rank)] } };
        }
    }

    [Fact]
    public void WaterworksExtendInOrderAndStayWetThroughDryDawns()
    {
        TinyFarmState state = Act(Start(3), new SelectHotbarSlotIntent(new HotbarSlotId(2)));
        Act(state, new FieldIntent(FieldAction.Channel), IntentReason.FieldUnavailable);
        state.MutableFacts.Add(WorldFact.SpringRestored);
        Act(state, new FieldIntent(FieldAction.Wheel), IntentReason.FieldUnavailable);
        FaceMeadow(state, 8, 7);
        state = Act(state, new UseSelectedIntent());
        state = Act(state, new FieldIntent(FieldAction.Channel));
        Assert.True(state.FarmPlots.Last().WateredToday);
        Act(state, new FieldIntent(FieldAction.Channel), IntentReason.AlreadyRepaired);
        FaceMeadow(state, 6, 7);
        state = Act(state, new UseSelectedIntent());
        Assert.False(state.FarmPlots.Last().WateredToday);
        state = Act(state, new FieldIntent(FieldAction.Wheel));
        Assert.True(state.FarmPlots.Last().WateredToday);
        FaceMeadow(state, 2, 4);
        state = Act(state, new UseSelectedIntent());
        Assert.False(state.FarmPlots.Last().WateredToday);
        state = Act(state, new FieldIntent(FieldAction.Reservoir));
        Assert.Equal(8, state.Actor(Player).Money);
        FaceMeadow(state, 1, 4);
        state = Act(state, new UseSelectedIntent());
        Assert.True(state.FarmPlots.Last().WateredToday);
        state = Dawn(RoundTrip(state));
        Assert.All(state.FarmPlots, bed => Assert.True(bed.WateredToday));
    }
}
