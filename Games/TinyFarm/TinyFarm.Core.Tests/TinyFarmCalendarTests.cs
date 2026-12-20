using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmCalendarTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private readonly TinyFarmDefinitions definitions = TinyFarmCalendarContent.Load();

    private TinyFarmState Garden(int day = 1)
    {
        TinyFarmState state = TinyFarmCalendarContent.Start(definitions);
        state.Minute = (day - 1) * 1440 + 480;
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            WorldPosition = ScenePosition.FromGrid(new GridPosition(9, 6)),
            Facing = ActorFacing.Up
        };
        return state;
    }

    private TinyFarmState Step(TinyFarmState state, GameIntent intent)
    {
        var envelope = new IntentEnvelope(Player, intent, state.Minute, 0, IntentSourceKind.Human);
        var result = new TinyFarmResolver(definitions).Resolve(state, [envelope]);
        Assert.Equal(IntentResultStatus.Accepted, result.Results.Single().Status);
        return result.State;
    }

    private TinyFarmState Plant(TinyFarmState state, string name)
    {
        CropDefinition crop = definitions.Crop(new CropId(name));
        if (state.ProductCount(Player, crop.SeedItemId) == 0)
        {
            state.MutableInventoryStacks.Add(new InventoryStack(Player, crop.SeedItemId, 1));
        }
        state = Step(state, new SelectSeedIntent(crop.Id));
        return Step(state, new UseSelectedIntent());
    }

    private TinyFarmState EndDay(TinyFarmState state)
    {
        state.Minute = (state.Day - 1) * 1440 + 1319;
        return Step(state, new WaitIntent(1));
    }

    [Theory]
    [InlineData("turnip", 3, 2, 5, 3, 3)]
    [InlineData("radish", 4, 3, 4, 3, 6)]
    [InlineData("carrot", 5, 5, 8, 4, 5)]
    [InlineData("cabbage", 6, 4, 6, 6, 9)]
    [InlineData("spinach", 4, 4, 6, 4, 3)]
    [InlineData("eggplant", 9, 9, 6, 9, 14)]
    public void EveryCropMatchesItsForecastInAllSeasons(string name, int days, int spring, int summer, int autumn, int winter)
    {
        CropDefinition crop = definitions.Crop(new CropId(name));
        Assert.Equal(days, crop.GrowthDays);
        int[] duration = [spring, summer, autumn, winter];
        for (int season = 0; season < 4; season++)
        {
            int start = 1 + season * 28;
            TinyFarmState state = Garden(start);
            state.MutableFacts.Add(WorldFact.SpringRestored);
            state = Plant(state, name);
            Assert.Equal(start + duration[season], TinyFarmCalendar.HarvestDay(crop, 0, start));
            for (int dawn = 1; dawn <= duration[season]; dawn++)
            {
                Assert.Equal(-1, state.FarmPlots[1].FirstRipe(definitions));
                state = EndDay(state);
                Assert.True(state.FarmPlots[1].WateredToday);
            }
            Assert.Equal(0, state.FarmPlots[1].FirstRipe(definitions));
            Assert.Equal(days * 6, state.FarmPlots[1].GrowthStage);
        }
    }

    [Theory]
    [InlineData(28, FarmSeason.Summer, 1, 4, 9)]
    [InlineData(56, FarmSeason.Autumn, 1, 6, 6)]
    [InlineData(84, FarmSeason.Winter, 1, 6, 4)]
    [InlineData(112, FarmSeason.Spring, 2, 9, 6)]
    public void MixedBedCrossesSeasonsWithoutReset(int day, FarmSeason expected, int year, int turnip, int eggplant)
    {
        TinyFarmState state = Plant(Plant(Garden(day - 1), "turnip"), "eggplant");
        state.MutableFarmPlots[1] = state.FarmPlots[1] with { WateredToday = true };
        state = EndDay(state);
        FarmPlotState before = state.FarmPlots[1];
        state.MutableFarmPlots[1] = before with { WateredToday = true };
        state = EndDay(state);
        FarmPlotState after = state.FarmPlots[1];
        Assert.Equal(new FarmDate(year, expected, 1), TinyFarmCalendar.Date(TinyFarmCalendar.FarmDay(state.Minute)));
        Assert.Equal(before.GrowthStage + turnip, after.GrowthStage);
        Assert.Equal(before.NorthEast!.GrowthStage + eggplant, after.NorthEast!.GrowthStage);
        Assert.Equal(day - 1, after.PlantedDay);
    }

    [Fact]
    public void MidnightInOldBurrowDoesNotGrowAnythingUntilSix()
    {
        TinyFarmState state = Plant(Garden(28), "turnip");
        state = Step(state, new WaterIntent(TinyFarmIds.PlotTwo));
        int index = state.ActorSceneIndex(Player);
        state.MutableActorScenes[index] = state.ActorScene(Player) with { Scene = TinyFarmSceneIds.DungeonEntrance };
        state.Minute = 28 * 1440 - 1;
        state = Step(state, new WaitIntent(1));
        Assert.Equal(28, TinyFarmCalendar.FarmDay(state.Minute));
        state = Step(state, new WaitIntent(240));
        state = Step(state, new WaitIntent(119));
        Assert.True(state.FarmPlots[1].WateredToday);
        Assert.Equal(0, state.FarmPlots[1].GrowthStage);
        state = Step(state, new WaitIntent(1));
        Assert.Equal(29, TinyFarmCalendar.FarmDay(state.Minute));
        Assert.Equal(4, state.FarmPlots[1].GrowthStage);
        Assert.False(state.FarmPlots[1].WateredToday);
        state = Step(state, new WaitIntent(1));
        Assert.Equal(4, state.FarmPlots[1].GrowthStage);
    }

    [Fact]
    public void RainSuppliesTomorrowWithoutCreditingYesterdayAndDryDaysPause()
    {
        TinyFarmState state = EndDay(Plant(Garden(), "turnip"));
        Assert.Equal(0, state.FarmPlots[1].GrowthStage);
        Assert.All(state.FarmPlots, bed => Assert.True(bed.WateredToday));
        state = EndDay(state);
        Assert.Equal(9, state.FarmPlots[1].GrowthStage);
        Assert.False(state.FarmPlots[1].WateredToday);
        state = EndDay(state);
        Assert.Equal(9, state.FarmPlots[1].GrowthStage);
    }

    [Fact]
    public void SelectedSeedAndFractionalProgressSurviveReplayAndSave()
    {
        TinyFarmState initial = Garden(28);
        initial.Minute = 27 * 1440 + 1319;
        initial.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId("eggplant-seed"), 1));
        TinyFarmState state = initial;
        var tape = new List<TinyFarmReplayRecord>();
        GameIntent[] actions =
        [
            new SelectSeedIntent(new CropId("eggplant")), new UseSelectedIntent(),
            new WaterIntent(TinyFarmIds.PlotTwo), new WaitIntent(1)
        ];
        foreach (GameIntent action in actions)
        {
            var envelope = new IntentEnvelope(Player, action, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Step(state, action);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        TinyFarmReplayEnvelope replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "calendar", tape);
        TinyFarmReplayResult result = TinyFarmSemanticReplay.Replay(
            TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay)), definitions, "calendar");
        byte[] bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        TinyFarmState loaded = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
        Assert.Equal(result.FinalHash, TinyFarmSemanticHash.Compute(loaded));
        Assert.Equal("eggplant", loaded.SelectedCrop.Value);
        Assert.Equal(9, loaded.FarmPlots[1].GrowthStage);
        Assert.Equal(34, TinyFarmCalendar.HarvestDay(definitions.Crop(loaded.SelectedCrop), 9, 29));
    }
}
