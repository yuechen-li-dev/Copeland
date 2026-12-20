using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmFairTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private static readonly FarmPlotId Bed = TinyFarmIds.PlotTwo;
    private readonly TinyFarmDefinitions definitions = TinyFarmFairContent.Load();

    private TinyFarmState Start(int day)
    {
        TinyFarmState state = TinyFarmFairContent.Start(definitions);
        state.Minute = (day - 1) * 1440 + 360;
        int index = state.MutableActors.FindIndex(actor => actor.Id == Player);
        ActorState player = state.Actor(Player);
        state.MutableActors[index] = player with
        {
            Money = 160, Rpg = player.Rpg! with { Skills = [new(TinyFarmSkill.Farming, 1)] }
        };
        return state;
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

    private TinyFarmState RoundTrip(TinyFarmState state)
    {
        byte[] bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        TinyFarmState loaded = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(loaded));
        return loaded;
    }

    private TinyFarmState Harvest(int start)
    {
        TinyFarmState state = Start(start);
        FaceBed(state);
        state = Act(state, new BreedGiantIntent(TinyFarmIds.TurnipCrop));
        state = Act(state, new SowGiantIntent(Bed, TinyFarmIds.TurnipCrop));
        while (state.FarmPlots.Single(plot => plot.Id == Bed).FirstRipe(definitions) < 0)
        {
            Assert.True(state.Day < start + 10);
            if (!state.FarmPlots.Single(plot => plot.Id == Bed).WateredToday)
            {
                state = Act(state, new WaterIntent(Bed));
            }
            state.Minute = (state.Day - 1) * 1440 + 1319;
            state = Act(state, new WaitIntent(1));
            FaceBed(state);
        }
        return Act(state, new HarvestIntent(Bed));
    }

    private static void FaceBed(TinyFarmState state)
    {
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            Scene = TinyFarmSceneIds.Farm,
            WorldPosition = ScenePosition.FromGrid(new GridPosition(9, 6)),
            Facing = ActorFacing.Up
        };
    }

    [Fact]
    public void VillageActionsReplayThroughTheSerializedIntentTape()
    {
        TinyFarmState initial = Harvest(1);
        initial.Minute = 20 * 1440 + 360;
        initial.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 2));
        ItemId id = TinyFarmGiants.Id(1);
        TinyFarmState state = initial;
        var tape = new List<TinyFarmReplayRecord>();
        GameIntent[] actions =
        [
            new FillRequestIntent(TinyFarmIds.TurnipCrop),
            new DisplayGiantIntent(id, true),
            new EnterFairIntent(id)
        ];
        foreach (GameIntent action in actions)
        {
            var envelope = new IntentEnvelope(Player, action, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Act(state, action);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        TinyFarmReplayEnvelope replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "farm", tape);
        TinyFarmReplayResult result = TinyFarmSemanticReplay.Replay(
            TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay)), definitions, "farm");
        Assert.Equal(result.FinalHash, TinyFarmSemanticHash.Compute(RoundTrip(state)));
    }

    [Fact]
    public void StagingCancelsShippingAndOnlyOneAwardCanBePaid()
    {
        TinyFarmState state = Harvest(1);
        ItemId id = TinyFarmGiants.Id(1);
        var enter = new EnterFairIntent(id);
        state = Act(state, new MarkSpecimenIntent(id, true));
        state = RoundTrip(Act(state, new DisplayGiantIntent(id, true)));
        Assert.False(state.Item(id).Specimen!.Ship);
        Act(state, new MarkSpecimenIntent(id, true), IntentReason.SpecimenDisplayed);
        Act(state, enter, IntentReason.FairClosed);
        state.Minute = 20 * 1440 + 360;
        state = Act(state, new DisplayGiantIntent(id, false));
        Act(state, enter, IntentReason.ItemNotOwned);
        state = Act(state, new DisplayGiantIntent(id, true));
        int price = state.Item(id).Price;
        int before = state.Actor(Player).Money;
        TinyFarmState judged = RoundTrip(Act(state, enter));
        FairResult result = judged.Slice!.Fair!.Last!;
        Assert.Equal(price + 10 * (int)result.Ribbon, result.Coins);
        Assert.Equal(before + result.Coins, judged.Actor(Player).Money);
        Assert.DoesNotContain(id, judged.Actor(Player).Inventory);
        Assert.Null(judged.Slice.Fair.Display);
        Act(judged, enter, IntentReason.AlreadyEntered);
        judged.Slice = judged.Slice with { Fair = judged.Slice.Fair with { Last = result with { Coins = 9999 } } };
        Assert.Throws<InvalidDataException>(() => RoundTrip(judged));
    }

    [Fact]
    public void MissingTheFairPreservesTheDisplayAndNextSeasonAcceptsIt()
    {
        TinyFarmState state = Harvest(2);
        ItemId id = TinyFarmGiants.Id(1);
        state = Act(state, new DisplayGiantIntent(id, true));
        state.Minute = 20 * 1440 + 1319;
        Assert.True(TinyFarmFair.Open(state));
        state = RoundTrip(Act(state, new WaitIntent(1)));
        Assert.False(TinyFarmFair.Open(state));
        Assert.Equal(49, TinyFarmFair.NextShow(state));
        Assert.Equal(id, state.Slice!.Fair!.Display);
        Assert.Equal(0, state.Slice.Fair.Ribbons);
        FaceBed(state);
        Act(state, new EnterFairIntent(id), IntentReason.FairClosed);
        state = Act(state, new PlantIntent(Bed, TinyFarmIds.TurnipCrop, 0));
        state = Act(state, new WaterIntent(Bed));
        state.Minute = 48 * 1440 + 360;
        Assert.Equal(0, TinyFarmFair.Judge(definitions, state.Item(id).Specimen!, 49).Rarity);
        Assert.Equal(1, Act(state, new EnterFairIntent(id)).Slice!.Fair!.Ribbons);
    }

    [Fact]
    public void OnlyActuallyGrowingInAdverseWeatherEarnsRarity()
    {
        TinyFarmState state = Harvest(29);
        GiantSpecimen turnip = state.Item(TinyFarmGiants.Id(1)).Specimen!;
        FairScore summer = TinyFarmFair.Judge(definitions, turnip, 49);
        Assert.Equal(10, summer.Rarity);
        Assert.Equal(0, TinyFarmFair.Judge(definitions, turnip, 77).Rarity);
        Assert.Equal(FairRibbon.Bronze, new FairScore(98, 1, 0).Ribbon);
        Assert.Equal(FairRibbon.Silver, new FairScore(95, 5, 0).Ribbon);
        Assert.Equal(FairRibbon.Gold, new FairScore(95, 5, 10).Ribbon);
        foreach (CropDefinition crop in definitions.Crops)
        {
            int grams = TinyFarmGiants.StandardGrams(crop.Id, 1);
            var average = turnip with { Crop = crop.Id, Grams = grams };
            Assert.Equal(100, TinyFarmFair.Judge(definitions, average, 49).Size);
        }
    }

    [Fact]
    public void RequestsRotateAndCannotDoublePay()
    {
        TinyFarmState state = Start(1);
        var request = new FillRequestIntent(TinyFarmIds.TurnipCrop);
        Act(state, request, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 4));
        state = RoundTrip(Act(state, request));
        Assert.Equal(175, state.Actor(Player).Money);
        Assert.Equal(2, state.ProductCount(Player, TinyFarmIds.Turnip));
        Act(state, request, IntentReason.RequestComplete);
        state.Minute += 28 * 1440;
        Assert.False(TinyFarmFair.Delivered(state));
        Assert.Equal("eggplant", TinyFarmFair.Request(state).Crop.Value);
        Act(state, request, IntentReason.MissingIngredient);
    }

    [Fact]
    public void DominatusRoutesVillagersAndCanChooseRestAfterJudging()
    {
        ActorId sela = TinyFarmIds.Sela;
        ActorId mara = TinyFarmIds.Mara;
        var schedules = definitions.Schedules;
        TinyFarmScheduleCatalog.Validate(schedules.Windows, schedules.Candidates,
            new HashSet<ActorId> { sela, mara, TinyFarmIds.Elias }, definitions.Scenes);
        int marketMorning = 6 * 1440 + TinyFarmCalendar.Dawn;
        Assert.Equal(TinyFarmFairContent.Stand, TinyFarmNpcSchedule.Decide(schedules, sela, marketMorning).SelectedAnchor);
        Assert.Equal(TinyFarmAnchorIds.StoreCounter, TinyFarmNpcSchedule.Decide(schedules, sela, marketMorning + 360).SelectedAnchor);
        foreach (int show in new[] { 21, 49, 77, 105, 133 })
        {
            int morning = (show - 1) * 1440 + 360;
            Assert.Equal(TinyFarmFairContent.Stand, TinyFarmNpcSchedule.Decide(schedules, mara, morning - 1440).SelectedAnchor);
            Assert.Equal(TinyFarmAnchorIds.StoreCounter, TinyFarmNpcSchedule.Decide(schedules, sela, morning - 1440).SelectedAnchor);
            Assert.Equal(TinyFarmAnchorIds.FarmWorkArea, TinyFarmNpcSchedule.Decide(schedules, sela, morning).SelectedAnchor);
            Assert.Equal(TinyFarmAnchorIds.StoreCounter, TinyFarmNpcSchedule.Decide(schedules, sela, morning + 1440).SelectedAnchor);
            TinyFarmScheduleDecision tired = TinyFarmNpcSchedule.Decide(schedules, sela, morning + 720,
                TinyFarmAnchorIds.FarmWorkArea, includeTrace: true, energy: 0);
            Assert.Equal(TinyFarmAnchorIds.SelaHomeBed, tired.SelectedAnchor);
            Assert.Equal(2, tired.UtilityScores.Count);
            Assert.Equal(TinyFarmAnchorIds.FarmWorkArea, TinyFarmNpcSchedule.Decide(schedules, sela, morning + 720,
                TinyFarmAnchorIds.FarmWorkArea).SelectedAnchor);
        }

        var session = new TinyFarmSession(Start(21), definitions);
        var host = new TinyFarmSimulationHost(session, definitions, TinyFarmSimulationMode.Playing,
            new TinyFarmSimulationRates(NormalRealSecondsPerGameMinute: 1));
        for (int i = 0; i < 22; i++)
        {
            host.AdvanceHostTime(TimeSpan.FromSeconds(1));
        }
        CheckPosition(mara, TinyFarmFairContent.Stand);
        CheckPosition(sela, TinyFarmAnchorIds.FarmWorkArea);

        void CheckPosition(ActorId actor, SceneAnchorId target)
        {
            ActorSceneState placement = session.State.ActorScene(actor);
            SceneAnchorDefinition anchor = definitions.Scenes.GetAnchor(target);
            Assert.Equal(anchor.Scene, placement.Scene);
            Assert.InRange(placement.WorldPosition.SquaredDistance(anchor.Position), 0,
                (long)anchor.ArrivalRadiusUnits * anchor.ArrivalRadiusUnits);
        }
    }
}
