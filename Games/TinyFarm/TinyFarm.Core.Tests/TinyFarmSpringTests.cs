using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmSpringTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private static readonly ActorId Chest = TinyFarmIds.ShippingChest;
    private readonly TinyFarmDefinitions definitions = TinyFarmSupperContent.Load();

    private TinyFarmState AtChest()
    {
        TinyFarmState state = TinyFarmSupperContent.Start(definitions);
        int index = state.ActorSceneIndex(Player);
        state.MutableActorScenes[index] = state.ActorScene(Player) with
        {
            WorldPosition = new ScenePosition(7680, 6100),
            Facing = ActorFacing.Up
        };
        return state;
    }

    private TinyFarmState Act(TinyFarmState state, GameIntent intent, IntentReason expected = IntentReason.None)
    {
        var envelope = new IntentEnvelope(Player, intent, state.Minute, 0, IntentSourceKind.Human);
        ResolutionBatchResult result = new TinyFarmResolver(definitions).Resolve(state, [envelope]);
        Assert.Equal(expected, result.Results.Single().Reason);
        if (expected == IntentReason.None)
        {
            Assert.Equal(IntentResultStatus.Accepted, result.Results.Single().Status);
        }
        else
        {
            Assert.Equal(IntentResultStatus.Rejected, result.Results.Single().Status);
            Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(result.State));
        }
        return result.State;
    }

    [Fact]
    public void SeedOrdersUseRealStockAndMoneyAndRequireAnOpenNearbyChest()
    {
        TinyFarmState state = AtChest();
        Act(state, new OrderSeedIntent(), IntentReason.ContainerClosed);
        state = Act(state, new InteractIntent());
        Act(state, new RepairSpringIntent(), IntentReason.DeliveriesMissing);
        int coins = state.Actor(TinyFarmIds.Sela).Money;
        for (int i = 0; i < 3; i++)
        {
            state = Act(state, new OrderSeedIntent());
        }
        Assert.Equal(9, state.ProductCount(Player, TinyFarmIds.TurnipSeed));
        Assert.Equal(6, state.Actor(Player).Money);
        Assert.Equal(coins + 6, state.Actor(TinyFarmIds.Sela).Money);
        Act(state, new OrderSeedIntent(), IntentReason.StockUnavailable);
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            WorldPosition = new ScenePosition(15000, 10000)
        };
        Act(state, new OrderSeedIntent(), IntentReason.NotAdjacent);
        Act(state, new RepairSpringIntent(), IntentReason.NotAdjacent);
    }

    [Fact]
    public void EmergencySeedRequiresEmptyPlotsAndNoSeedsInStorageOrPockets()
    {
        TinyFarmState state = AtChest();
        int player = state.MutableActors.FindIndex(actor => actor.Id == Player);
        state.MutableActors[player] = state.Actor(Player) with { Money = 0 };
        state = Act(state, new InteractIntent());
        state = Act(state, new TransferContainerIntent(Chest, true, 6, Product: TinyFarmIds.TurnipSeed));
        Act(state, new OrderSeedIntent(), IntentReason.InsufficientFunds);
        state.MutableInventoryStacks.Clear();
        Act(state, new OrderSeedIntent(), IntentReason.InsufficientFunds);
        state.MutableFarmPlots[0] = state.FarmPlots[0] with { Crop = null, PlantedDay = null, GrowthStage = 0 };
        state = Act(state, new OrderSeedIntent());
        Assert.Equal(1, state.ProductCount(Player, TinyFarmIds.TurnipSeed));
        Assert.Equal(0, state.Actor(Player).Money);
        Act(state, new OrderSeedIntent(), IntentReason.InsufficientFunds);
    }

    [Fact]
    public void OnlyPaidDeliveriesAfterSupperCountAndRepairWorksOnce()
    {
        TinyFarmState state = AtChest();
        state.MutableInventoryStacks.Add(new InventoryStack(Chest, TinyFarmIds.Turnip, 1));
        state = Act(state, new WaitIntent(60));
        Assert.DoesNotContain(WorldFact.SpringTurnipDelivered, state.Facts);
        state.MutableFacts.AddRange([WorldFact.SupperRequested, WorldFact.SupperCompleted]);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Chest, TinyFarmIds.SaltedTurnipSoup, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Chest, TinyFarmIds.SauteedHenOfTheWoods, 1));
        state = Act(state, new InteractIntent());
        state = Act(state, new TransferContainerIntent(Chest, true, Product: TinyFarmIds.Turnip));
        Assert.All(TinyFarmSpring.Deliveries, delivery => Assert.True(delivery.IsQueued(state)));
        state = Act(state, new TransferContainerIntent(Chest, false, Product: TinyFarmIds.Turnip));
        state.Minute = 1440 + 539;
        state = Act(state, new WaitIntent(1));
        Assert.Contains(WorldFact.SpringSoupDelivered, state.Facts);
        Assert.Contains(WorldFact.SpringMushroomsDelivered, state.Facts);
        Assert.DoesNotContain(WorldFact.SpringTurnipDelivered, state.Facts);
        Act(state, new RepairSpringIntent(), IntentReason.DeliveriesMissing);
        state = Act(state, new TransferContainerIntent(Chest, true, Product: TinyFarmIds.Turnip));
        state.Minute = 2880 + 539;
        state = Act(state, new WaitIntent(1));
        Assert.True(TinyFarmSpring.DeliveredAll(state));
        int money = state.Actor(Player).Money;
        state = Act(state, new RepairSpringIntent());
        Assert.Equal(money - TinyFarmSpring.RepairCost, state.Actor(Player).Money);
        Assert.True(TinyFarmSpring.IsRestored(state));
        Assert.True(state.FarmPlots[0].WateredToday);
        Act(state, new RepairSpringIntent(), IntentReason.AlreadyRepaired);
    }

    [Fact]
    public void MissingMintAndDepletedMushroomsRecoverAtDawnAndMintCannotShip()
    {
        TinyFarmState state = AtChest();
        state.MutableFacts.Add(WorldFact.SupperRequested);
        state.MutableItems.RemoveAll(item => item.Id == TinyFarmIds.WildMint);
        int node = state.MutableForageNodes.FindIndex(item => item.Id == TinyFarmIds.RiversideHenOfTheWoods);
        state.MutableForageNodes[node] = state.ForageNodes[node] with { Availability = ForageNodeAvailability.Depleted };
        state.Minute = 1319;
        state = Act(state, new WaitIntent(1));
        Assert.Equal(TinyFarmSceneIds.Riverside, state.Item(TinyFarmIds.WildMint).GroundScene);
        Assert.Equal(ForageNodeAvailability.Available, state.ForageNodes[node].Availability);

        state = AtChest();
        int mint = state.MutableItems.FindIndex(item => item.Id == TinyFarmIds.WildMint);
        state.MutableItems[mint] = state.Items[mint] with
        {
            GroundScene = null, GroundLocation = null, GroundPosition = null, Owner = Player
        };
        state.Actor(Player).Inventory.Add(TinyFarmIds.WildMint);
        state = Act(state, new InteractIntent());
        Act(state, new TransferContainerIntent(Chest, true, Item: TinyFarmIds.WildMint), IntentReason.KeyItemProtected);
    }
}
