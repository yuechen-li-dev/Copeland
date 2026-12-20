using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmEconomyTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private static readonly ActorId Chest = TinyFarmIds.ShippingChest;
    private static readonly FarmPlotId Bed = TinyFarmIds.PlotTwo;
    private readonly TinyFarmDefinitions definitions = TinyFarmEconomyContent.Load();

    private TinyFarmState Start(int day = 1, int coins = 100)
    {
        TinyFarmState state = TinyFarmEconomyContent.Start(definitions);
        state.Minute = (day - 1) * 1440 + 360;
        int index = state.MutableActors.FindIndex(actor => actor.Id == Player);
        state.MutableActors[index] = state.Actor(Player) with { Money = coins };
        Face(state, chest: true);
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

    private TinyFarmState Ship(TinyFarmState state, ProductId product, int quantity)
    {
        Face(state, chest: true);
        state = Act(state, new OpenContainerIntent(Chest));
        state = Act(state, new TransferContainerIntent(Chest, true, quantity, Product: product));
        state = Act(state, new CloseContainerIntent(Chest));
        return Act(state, new WaitIntent(180));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(29)]
    [InlineData(57)]
    [InlineData(85)]
    [InlineData(108)]
    public void FullBedSalesMatchTheCatalogueAcrossWeeksAndSeasons(int start)
    {
        foreach (CropDefinition crop in definitions.Crops)
        {
            TinyFarmState state = Start(start);
            CropReturn plan = TinyFarmMarket.Forecast(definitions, crop, start);
            state = Act(state, new OpenContainerIntent(Chest));
            state = Act(state, new SelectSeedIntent(crop.Id));
            state = Act(state, new OrderSeedIntent(4));
            Act(state, new OrderSeedIntent(), IntentReason.StockUnavailable);
            state = Act(state, new CloseContainerIntent(Chest));
            Face(state, chest: false);
            for (int spot = 0; spot < 4; spot++)
            {
                state = Act(state, new PlantIntent(Bed, crop.Id, spot));
            }
            for (int pick = 0; pick < crop.Picks; pick++)
            {
                while (state.FarmPlots[1].FirstRipe(definitions) < 0)
                {
                    Assert.True(state.Day < plan.LastDay);
                    if (!state.FarmPlots[1].WateredToday)
                    {
                        state = Act(state, new WaterIntent(Bed));
                    }
                    state = Dawn(state);
                    Face(state, chest: false);
                }
                if (pick == 0)
                {
                    Assert.Equal(plan.FirstDay, state.Day);
                }
                bool wet = state.FarmPlots[1].WateredToday;
                for (int spot = 0; spot < 4; spot++)
                {
                    state = Act(state, new HarvestIntent(Bed, spot));
                }
                Assert.Equal(wet, state.FarmPlots[1].WateredToday);
                Assert.Equal(pick + 1 == crop.Picks ? 0 : 4, state.FarmPlots[1].Count);
                state = Ship(state, crop.HarvestItemId, crop.Yield * 4);
                Face(state, chest: false);
            }
            Assert.Equal(plan.LastDay, state.Day);
            Assert.Equal(100 + 4 * plan.NetCoins, state.Actor(Player).Money);
        }
    }

    [Fact]
    public void ZeroCoinsCanBecomeTwoTurnipsThenAFullBed()
    {
        TinyFarmState state = Start(coins: 0);
        state.MutableInventoryStacks.Clear();
        state.MutableFarmPlots[0] = state.FarmPlots[0].WithPlant(0, null);
        state = Act(state, new OpenContainerIntent(Chest));
        Act(state, new OrderSeedIntent(4), IntentReason.InsufficientFunds);
        state = Act(state, new OrderSeedIntent());
        Act(state, new OrderSeedIntent(), IntentReason.InsufficientFunds);
        state = Act(state, new CloseContainerIntent(Chest));
        Face(state, chest: false);
        state = Act(state, new PlantIntent(Bed, TinyFarmIds.TurnipCrop));
        state = Act(state, new WaterIntent(Bed));
        state = Dawn(Dawn(state));
        Face(state, chest: false);
        state = Act(state, new HarvestIntent(Bed));
        state = Ship(state, TinyFarmIds.Turnip, 2);
        Assert.Equal(10, state.Actor(Player).Money);
        state = Act(state, new OpenContainerIntent(Chest));
        state = Act(state, new OrderSeedIntent(4));
        Assert.Equal(2, state.Actor(Player).Money);
        Assert.Equal(4, state.ProductCount(Player, TinyFarmIds.TurnipSeed));
    }

    [Fact]
    public void BonusEndsAtTheLastPickupOfTheWeek()
    {
        var radish = new ProductId("radish");
        TinyFarmState state = Start(7);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, radish, 2));
        Assert.Equal(16, TinyFarmMarket.NextPrice(state, definitions.Item(radish)));
        state = Ship(state, radish, 1);
        Assert.Equal(116, state.Actor(Player).Money);
        Assert.Equal(11, TinyFarmMarket.NextPrice(state, definitions.Item(radish)));
        state = Act(state, new OpenContainerIntent(Chest));
        state = Act(state, new TransferContainerIntent(Chest, true, Product: radish));
        state = Act(state, new CloseContainerIntent(Chest));
        state = Act(Dawn(state), new WaitIntent(180));
        Assert.Equal(127, state.Actor(Player).Money);
    }

    [Fact]
    public void QuickMealProtectsTheMoreValuableDishAndFullHealthConsumesNothing()
    {
        TinyFarmState state = Start();
        var rolls = new ProductId("cabbage-rolls");
        var pickles = new ProductId("pickled-radish");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, rolls, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, pickles, 1));
        state.Slice = state.Slice! with { Health = 10 };
        state = Act(state, new EatIntent());
        Assert.Equal(12, state.Slice!.Health);
        Assert.Equal(0, state.ProductCount(Player, pickles));
        Assert.Equal(1, state.ProductCount(Player, rolls));
        var envelope = new IntentEnvelope(Player, new EatIntent(), state.Minute, 0, IntentSourceKind.Human);
        ResolutionBatchResult full = new TinyFarmResolver(definitions).Resolve(state, [envelope]);
        Assert.Equal(IntentResultStatus.NoOp, full.Results.Single().Status);
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(full.State));
    }

    [Fact]
    public void RegrowthAndRecipeDiscoverySurviveReplayAndSave()
    {
        TinyFarmState initial = Start(28);
        Face(initial, chest: false);
        CropDefinition crop = definitions.Crop(new CropId("eggplant"));
        var ripe = new FarmPlant(crop.Id, 7, crop.RequiredGrowth, true);
        initial.MutableFarmPlots[1] = initial.FarmPlots[1].WithPlant(0, ripe).WithPlant(3, ripe);
        initial.Minute = 27 * 1440 + 1319;
        TinyFarmState state = initial;
        var tape = new List<TinyFarmReplayRecord>();
        GameIntent[] actions = [new HarvestIntent(Bed, 3), new HarvestIntent(Bed, 0), new WaterIntent(Bed), new WaitIntent(1)];
        foreach (GameIntent action in actions)
        {
            var envelope = new IntentEnvelope(Player, action, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Act(state, action);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        TinyFarmReplayEnvelope replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "farm", tape);
        TinyFarmReplayResult result = TinyFarmSemanticReplay.Replay(
            TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay)), definitions, "farm");
        byte[] bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        TinyFarmState loaded = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
        Assert.Equal(result.FinalHash, TinyFarmSemanticHash.Compute(loaded));
        Assert.Single(loaded.Actor(Player).Rpg!.Crafting!.KnownRecipes, entry => entry.Recipe == TinyFarmEconomyContent.Roast);
        Assert.All(loaded.FarmPlots[1].Plants(), plant =>
        {
            Assert.Equal(1, plant.Harvests);
            Assert.Equal(39, plant.GrowthStage);
            Assert.Equal(7, plant.PlantedDay);
        });
        TinyFarmState dry = Dawn(loaded);
        Assert.Equal(39, dry.FarmPlots[1].GrowthStage);
        dry.MutableFarmPlots[1] = dry.FarmPlots[1] with { Harvests = 3 };
        Assert.Throws<InvalidDataException>(() => TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(dry, definitions), definitions));
    }
}
