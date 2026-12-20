using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmCultivationTests
{
    private readonly TinyFarmDefinitions definitions = TinyFarmSupperContent.Load();
    private static readonly ActorId Player = TinyFarmIds.Player;
    private static readonly FarmPlotId Meadow = TinyFarmCultivation.MeadowId(new GridPosition(8, 8));
    private static readonly SelectHotbarSlotIntent Hoe = new(new HotbarSlotId(2));

    private TinyFarmState Start(int x = 8, int y = 9)
    {
        TinyFarmState state = TinyFarmSupperContent.Start(definitions);
        FaceNorth(state, x, y);
        return state;
    }

    private static void FaceNorth(TinyFarmState state, int x, int y)
    {
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            Scene = TinyFarmSceneIds.Farm,
            WorldPosition = ScenePosition.FromGrid(new GridPosition(x, y)),
            Facing = ActorFacing.Up
        };
    }

    private TinyFarmState Step(TinyFarmState state, GameIntent intent, IntentReason reason = IntentReason.None)
    {
        var envelope = new IntentEnvelope(Player, intent, state.Minute, 0, IntentSourceKind.Human);
        ResolutionBatchResult result = new TinyFarmResolver(definitions).Resolve(state, [envelope]);
        IntentResult outcome = result.Results.Single();
        Assert.Equal(reason, outcome.Reason);
        if (reason == IntentReason.None)
        {
            Assert.Equal(IntentResultStatus.Accepted, outcome.Status);
        }
        else
        {
            Assert.Equal(IntentResultStatus.Rejected, outcome.Status);
            Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(result.State));
        }
        return result.State;
    }

    private TinyFarmState RoundTrip(TinyFarmState state)
    {
        byte[] bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        TinyFarmState loaded = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(loaded));
        return loaded;
    }

    [Fact]
    public void DryNightsPauseAndOneWateringCoversLaterPlantings()
    {
        TinyFarmState state = Step(Step(Start(), Hoe), new UseSelectedIntent());
        state = Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop, 3));
        Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop, 3), IntentReason.PlotOccupied);
        Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop, 4), IntentReason.InvalidCell);
        Step(state, new HarvestIntent(Meadow, -1), IntentReason.InvalidCell);
        Step(state, new UseSelectedIntent(), IntentReason.PlotOccupied);
        state.Minute = 1319;
        state = Step(state, new WaitIntent(1));
        Assert.Equal(0, state.FarmPlots.Last().SouthEast!.GrowthStage);
        FaceNorth(state, 8, 9);
        state = Step(state, new WaterIntent(Meadow));
        for (int cell = 0; cell < 3; cell++)
        {
            state = Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop));
        }
        Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop), IntentReason.PlotOccupied);
        Assert.Equal(2, state.ProductCount(Player, TinyFarmIds.TurnipSeed));
        state = RoundTrip(state);
        state.Minute = 1440 + 1319;
        state = Step(state, new WaitIntent(1));
        Assert.All(state.FarmPlots.Last().Plants(), plant => Assert.Equal(1, plant.GrowthStage));
        Assert.False(state.FarmPlots.Last().WateredToday);
        FaceNorth(state, 8, 9);
        state = Step(state, new HarvestIntent(Meadow, 2));
        Assert.Equal(3, state.FarmPlots.Last().Count);
        Assert.Null(state.FarmPlots.Last().SouthWest);
        Assert.True(state.Slice!.OwnHarvest);
        state = Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop));
        Step(state, new HarvestIntent(Meadow, 2), IntentReason.CropImmature);
        Assert.Equal(0, state.FarmPlots.Last().SouthWest!.GrowthStage);
        Assert.Equal(1, state.FarmPlots.Last().SouthEast!.PlantedDay);
    }

    [Fact]
    public void LiftedStarterSiteStaysGoneAndCanBeRetilledWithSpringWater()
    {
        TinyFarmState state = Start(9, 6);
        state.MutableFacts.Add(WorldFact.SpringRestored);
        state = Step(Step(state, Hoe), new UseSelectedIntent());
        state = RoundTrip(state);
        Assert.Single(state.FarmPlots);
        Assert.Null(TinyFarmSpatialQueries.SelectInteractionTarget(state, Player, definitions.Scenes));
        Step(state, new InteractIntent(new SceneObjectId("plot-2")), IntentReason.NoInteractionTarget);
        state = Step(state, new UseSelectedIntent());
        state = Step(state, new PlantIntent(TinyFarmIds.PlotTwo, TinyFarmIds.TurnipCrop, 1));
        Assert.True(state.FarmPlots.Last().WateredToday);
        FaceNorth(state, 8, 9);
        state = Step(state, new UseSelectedIntent());
        state = Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop));
        Assert.False(state.FarmPlots.Last().WateredToday);
    }

    [Fact]
    public void HoeRespectsRoadsAndSceneryAndAdjacentBedsStayDistinct()
    {
        TinyFarmState state = Step(Start(8, 7), Hoe);
        Step(state, new UseSelectedIntent(), IntentReason.UncultivableGround);
        FaceNorth(state, 4, 5);
        Step(state, new UseSelectedIntent(), IntentReason.UncultivableGround);
        FaceNorth(state, 8, 9);
        state = Step(state, new UseSelectedIntent());
        FaceNorth(state, 8, 10);
        state = Step(state, new UseSelectedIntent());
        Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop), IntentReason.NotAdjacent);
        FaceNorth(state, 8, 9);
        state = Step(state, new PlantIntent(Meadow, TinyFarmIds.TurnipCrop));
        Assert.Equal(0, state.FarmPlots.Last().Count);
        Assert.Equal(1, state.FarmPlots.Single(bed => bed.Id == Meadow).Count);
    }

    [Fact]
    public void InvalidSitesAndPlantDataCannotEnterTheSave()
    {
        TinyFarmState state = Step(Step(Start(), Hoe), new UseSelectedIntent());
        FarmPlotState valid = state.FarmPlots.Last();
        state.MutableFarmPlots[^1] = valid with { Anchor = new GridPosition(8, 6) };
        Assert.Throws<InvalidDataException>(() => RoundTrip(state));
        state.MutableFarmPlots[^1] = valid.WithPlant(3, new FarmPlant(TinyFarmIds.TurnipCrop, 1, 100, true));
        Assert.Throws<InvalidDataException>(() => RoundTrip(state));
    }

    [Fact]
    public void ReplayTracksCellIdentityAndPlayerOwnership()
    {
        TinyFarmState initial = Start();
        TinyFarmState state = initial;
        var tape = new List<TinyFarmReplayRecord>();
        GameIntent[] actions =
        [
            Hoe, new UseSelectedIntent(), new PlantIntent(Meadow, TinyFarmIds.TurnipCrop, 2),
            new WaterIntent(Meadow), new PlantIntent(Meadow, TinyFarmIds.TurnipCrop, 1)
        ];
        foreach (GameIntent intent in actions)
        {
            var envelope = new IntentEnvelope(Player, intent, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Step(state, intent);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        TinyFarmReplayEnvelope replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "garden", tape);
        TinyFarmReplayResult result = TinyFarmSemanticReplay.Replay(
            TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay)), definitions, "garden");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);
        FarmPlotState bed = state.FarmPlots.Last();
        state.MutableFarmPlots[^1] = bed with { SouthEast = bed.SouthWest, SouthWest = null };
        Assert.NotEqual(result.FinalHash, TinyFarmSemanticHash.Compute(state));
        state.MutableFarmPlots[^1] = bed with { SouthWest = bed.SouthWest! with { PlantedByPlayer = false } };
        Assert.NotEqual(result.FinalHash, TinyFarmSemanticHash.Compute(state));
    }
}
