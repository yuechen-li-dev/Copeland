namespace TinyFarm.Core;

public sealed record OrderSeedIntent(int Quantity = 1) : GameIntent;
public sealed record RepairSpringIntent : GameIntent;

public sealed record TinyFarmSpringDelivery(WorldFact Fact, string Name, ProductId Product, ProductId? Alternate = null)
{
    public bool Accepts(ProductId? product)
    {
        return product is not null && (product == Product || product == Alternate);
    }

    public bool IsQueued(TinyFarmState state)
    {
        return state.InventoryStacks.Any(stack => stack.Actor == TinyFarmIds.ShippingChest
            && stack.Count > 0 && Accepts(stack.Product));
    }
}

/// <summary>After supper the village helps reopen the spring in return for provisions and parts.</summary>
public static class TinyFarmSpring
{
    public const int RepairCost = 30;

    public static IReadOnlyList<TinyFarmSpringDelivery> Deliveries { get; } =
    [
        new(WorldFact.SpringTurnipDelivered, "Turnip", TinyFarmIds.Turnip),
        new(WorldFact.SpringSoupDelivered, "Turnip soup", TinyFarmIds.TurnipSoup, TinyFarmIds.SaltedTurnipSoup),
        new(WorldFact.SpringMushroomsDelivered, "Sauteed hen-of-the-woods", TinyFarmIds.SauteedHenOfTheWoods)
    ];

    public static bool IsRestored(TinyFarmState state) => state.Facts.Contains(WorldFact.SpringRestored);

    public static bool IsActive(TinyFarmState state)
    {
        return state.Slice is not null && TinyFarmSupper.IsComplete(state) && !IsRestored(state);
    }

    public static bool DeliveredAll(TinyFarmState state)
    {
        return Deliveries.All(delivery => state.Facts.Contains(delivery.Fact));
    }

    // A player who cooked and ate their entire harvest can always start another row.
    public static bool NeedsStarterSeed(TinyFarmState state, int price)
    {
        return state.Actor(TinyFarmIds.Player).Money < price
            && state.ProductCount(TinyFarmIds.Player, TinyFarmIds.TurnipSeed) == 0
            && state.ProductCount(TinyFarmIds.ShippingChest, TinyFarmIds.TurnipSeed) == 0
            && state.FarmPlots.All(plot => plot.Count == 0);
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveFarmOrder(TinyFarmState state, ActorState actor, IntentEnvelope envelope)
    {
        ActorState? chest = FindActor(state, TinyFarmIds.ShippingChest);
        if (actor.Id != TinyFarmIds.Player || state.Version < TinyFarmState.ContainerSaveVersion
            || !TinyFarmSupper.IsAuthored(definitions) || chest?.Agent?.Container is not { Shipping: true } container
            || container.Beneficiary != actor.Id)
        {
            return Rejected(envelope, IntentReason.ContainerUnavailable);
        }
        if (container.OpenedBy != actor.Id || chest.Agent.ObjectPose != TinyFarmObjectPose.Open)
        {
            return Rejected(envelope, IntentReason.ContainerClosed);
        }
        if (!CanReachContainer(state, actor.Id, chest.Id))
        {
            return Rejected(envelope, IntentReason.NotAdjacent);
        }
        if (envelope.Intent is OrderSeedIntent order)
        {
            if (order.Quantity != 1 && (order.Quantity != FarmPlotState.Capacity || state.Version < TinyFarmState.EconomySaveVersion))
            {
                return Rejected(envelope, IntentReason.StockUnavailable);
            }
            ProductId seed = definitions!.Crop(state.SelectedCrop).SeedItemId;
            return PurchaseProduct(state, actor, envelope, state.Actor(TinyFarmIds.Sela), seed, order.Quantity);
        }
        if (TinyFarmSpring.IsRestored(state))
        {
            return Rejected(envelope, IntentReason.AlreadyRepaired);
        }
        if (!TinyFarmSpring.IsActive(state) || !TinyFarmSpring.DeliveredAll(state))
        {
            return Rejected(envelope, IntentReason.DeliveriesMissing);
        }
        if (actor.Money < TinyFarmSpring.RepairCost)
        {
            return Rejected(envelope, IntentReason.InsufficientFunds);
        }

        ReplaceActor(state, actor with { Money = actor.Money - TinyFarmSpring.RepairCost });
        AddFact(state, WorldFact.SpringRestored);
        foreach (FarmPlotState plot in state.FarmPlots.ToArray())
        {
            if (TinyFarmCultivation.HasSpringWater(state, plot))
            {
                ReplacePlot(state, plot with { WateredToday = true });
            }
        }
        return Accepted(envelope, new GameEvent(GameEventKind.SpringRepaired, actor.Id, Amount: TinyFarmSpring.RepairCost));
    }

    private static void RefreshRiverbank(TinyFarmState state)
    {
        int index = state.MutableForageNodes.FindIndex(node => node.Id == TinyFarmIds.RiversideHenOfTheWoods);
        if (index >= 0)
        {
            ForageNodeState node = state.ForageNodes[index];
            state.MutableForageNodes[index] = node with { Availability = ForageNodeAvailability.Available };
        }

        // Older saves could sell the only sprig of mint before giving it to Mara.
        if (!TinyFarmSupper.IsComplete(state) && FindItem(state, TinyFarmIds.WildMint) is null)
        {
            state.MutableItems.Add(new ItemState(TinyFarmIds.WildMint, "wild mint", 2, TinyFarmIds.Riverside, null,
                TinyFarmSceneIds.Riverside, ScenePosition.FromGrid(new GridPosition(5, 5))));
        }
    }
}
