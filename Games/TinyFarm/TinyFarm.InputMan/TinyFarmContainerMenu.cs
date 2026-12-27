using InputMan.Core;
using TinyFarm.Core;
using static TinyFarm.InputMan.TinyFarmMenuMessage;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    private TinyFarmContainerViewState ContainerState => UiScope.GetOrCreate(TinyFarmUiStateKeys.Container, () => new TinyFarmContainerViewState());
    public ActorId? OpenContainer
    {
        get => ContainerState.Container;
        private set => ContainerState.Container = value;
    }

    public bool ContainerMoveStack
    {
        get => ContainerState.MoveStack;
        private set => ContainerState.MoveStack = value;
    }

    public bool ContainerDepositSide
    {
        get => ContainerState.DepositSide;
        private set => ContainerState.DepositSide = value;
    }

    public int ContainerPlayerOffset
    {
        get => ContainerState.PlayerOffset;
        private set => ContainerState.PlayerOffset = value;
    }

    public int ContainerChestOffset
    {
        get => ContainerState.ChestOffset;
        private set => ContainerState.ChestOffset = value;
    }

    public int ContainerSelection
    {
        get => ContainerState.Selection;
        private set => ContainerState.Selection = value;
    }

    public const int ContainerPageSize = 7;

    public bool CatalogueOpen => ContainerState.Catalogue;
    public bool BuyBed => ContainerState.BuyBed;
    public bool HasCatalogue => HasFarmOrders && State.Version >= TinyFarmState.EconomySaveVersion;

    public bool HasFarmOrders => OpenContainer == TinyFarmIds.ShippingChest && TinyFarmSupper.IsAuthored(Definitions);

    public bool CanSelectRepair => HasFarmOrders && TinyFarmSpring.IsActive(State) && TinyFarmSpring.DeliveredAll(State);

    public IReadOnlyList<TinyFarmInventoryRow> ContainerRows(bool deposit)
    {
        ActorId owner = deposit ? TinyFarmIds.Player : OpenContainer ?? TinyFarmIds.Player;
        return TinyFarmInventory.Project(State, Definitions, owner)
            .OrderBy(row => row.Name, StringComparer.Ordinal)
            .ThenBy(row => row.Key is TinyFarmInventoryKey.Product)
            .ThenBy(row => row.Key.Value, StringComparer.Ordinal)
            .ToArray();
    }

    public bool ContainerRowProtected(TinyFarmInventoryRow row)
    {
        return row.Equipped || row.Item is ItemId item && (TinyFarmContainers.IsKey(State.Item(item))
                || State.Item(item).Owner == TinyFarmIds.Player && TinyFarmContainers.IsEssential(item, Definitions))
            || row.Product is ProductId product && Definitions.Item(product).IsKeyItem;
    }

    private string SpecimenTransferHint(GiantSpecimen specimen, bool deposit)
    {
        string weight = TinyFarmGiants.Weight(specimen.Grams);
        if (State.Slice?.Fair?.Display == TinyFarmGiants.Id(specimen.Care.Number))
        {
            return $"{weight} stays on display. Use H on the farm to take it down.";
        }
        if (!deposit)
        {
            return $"Retrieved {weight} specimen. Only marked specimens in the chest sell.";
        }
        return specimen.Ship
            ? $"{weight} queued for 09:00. Press V outside the chest to cancel."
            : $"{weight} stored safely. Press V outside the chest to mark for sale.";
    }

    private void HandleContainerAction(TinyFarmMenuMessage action)
    {
        if (HasCatalogue && action is Command(TinyFarmMenuCommand.Catalogue))
        {
            if (TinyFarmExchange.Imported(Packet.Id))
            {
                Execute(new SelectSeedIntent(TinyFarmIds.TurnipCrop));
            }
            ContainerState.Catalogue = true;
            ContainerState.BuyBed = false;
            ContainerSelection = -1;
            ContainerDepositSide = true;
            Status = "Prices include the weekly market bonus. Each morning Sela restocks four of each seed.";
            return;
        }
        if (CatalogueOpen && action is TinyFarmMenuMessage.Packet(var id) && !TinyFarmExchange.Imported(id))
        {
            Execute(new SelectSeedIntent(id));
            return;
        }
        if (CatalogueOpen && action is Command(TinyFarmMenuCommand.OrderBed))
        {
            Execute(new OrderSeedIntent(FarmPlotState.Capacity));
            return;
        }
        if (HasFarmOrders && action is Command(TinyFarmMenuCommand.CycleSeed))
        {
            CycleSeed();
            return;
        }
        if (HasFarmOrders && action is Command(TinyFarmMenuCommand.OrderSeed))
        {
            if (TinyFarmExchange.Imported(Packet.Id))
            {
                Status = "Sela has no stock of this line. Leave the chest and press U to save seed.";
                return;
            }
            Execute(new OrderSeedIntent());
            return;
        }
        if (CanSelectRepair && action is Command(TinyFarmMenuCommand.RepairSpring))
        {
            Execute(new RepairSpringIntent());
            if (TinyFarmSpring.IsRestored(State))
            {
                ContainerSelection = 0;
            }
            return;
        }
        if (action is MoveStack(var moveStack))
        {
            ContainerMoveStack = moveStack;
            return;
        }
        if (action is ContainerPage(var side, var direction) && Enum.IsDefined(side) && direction is -1 or 1)
        {
            bool deposit = side == TinyFarmContainerSide.Bag;
            int offset = deposit ? ContainerPlayerOffset : ContainerChestOffset;
            int maximum = Math.Max(0, (ContainerRows(deposit).Count - 1) / ContainerPageSize * ContainerPageSize);
            offset = Math.Clamp(offset + direction * ContainerPageSize, 0, maximum);
            if (deposit)
            {
                ContainerPlayerOffset = offset;
            }
            else
            {
                ContainerChestOffset = offset;
            }
            ContainerSelection = 0;
            return;
        }
        if (action is not Transfer(var source, var key) || !Enum.IsDefined(source) || OpenContainer is not ActorId chest)
        {
            return;
        }
        bool put = source == TinyFarmContainerSide.Bag;
        TinyFarmInventoryRow? row = ContainerRows(put).FirstOrDefault(value => value.Key == key);
        if (row is null)
        {
            return;
        }
        Execute(new TransferContainerIntent(chest, put, ContainerMoveStack ? row.Quantity : 1, row.Item, row.Product));
        ContainerPlayerOffset = Math.Min(ContainerPlayerOffset, Math.Max(0, (ContainerRows(true).Count - 1) / ContainerPageSize * ContainerPageSize));
        ContainerChestOffset = Math.Min(ContainerChestOffset, Math.Max(0, (ContainerRows(false).Count - 1) / ContainerPageSize * ContainerPageSize));
        int sourceOffset = put ? ContainerPlayerOffset : ContainerChestOffset;
        int visibleCount = ContainerRows(put).Skip(sourceOffset).Take(ContainerPageSize).Count();
        ContainerSelection = Math.Min(ContainerSelection, Math.Max(0, visibleCount - 1));
    }

    private void HandleContainerInput(InputFrame input)
    {
        if (CatalogueOpen)
        {
            int step = (input.WasPressed(GameControls.UiDown) ? 1 : 0) - (input.WasPressed(GameControls.UiUp) ? 1 : 0);
            if (step != 0)
            {
                CycleSeed(step);
            }
            if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
            {
                ContainerState.BuyBed = input.WasPressed(GameControls.UiRight);
            }
            if (input.WasPressed(GameControls.UiPurchase))
            {
                DispatchMenu(BuyBed ? TinyFarmUiActions.OrderBed : TinyFarmUiActions.OrderSeed);
            }
            return;
        }
        // The row above the inventory holds Sela's seed and repair buttons.
        if (ContainerSelection < 0)
        {
            if (input.WasPressed(GameControls.UiUp))
            {
                CycleSeed();
                ContainerDepositSide = true;
                return;
            }
            if (input.WasPressed(GameControls.UiDown))
            {
                ContainerSelection = 0;
            }
            else if (input.WasPressed(GameControls.UiLeft))
            {
                if (ContainerDepositSide && HasCatalogue)
                {
                    DispatchMenu(TinyFarmUiActions.Catalogue);
                    return;
                }
                ContainerDepositSide = true;
            }
            else if (input.WasPressed(GameControls.UiRight) && CanSelectRepair)
            {
                ContainerDepositSide = false;
            }
            else if (input.WasPressed(GameControls.UiPurchase))
            {
                DispatchMenu(ContainerDepositSide ? TinyFarmUiActions.OrderSeed : TinyFarmUiActions.RepairSpring);
            }
            else if (input.WasPressed(GameControls.UiConfirm))
            {
                Status = "Press ENTER to confirm this order or ESC to leave.";
            }
            return;
        }
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            ContainerDepositSide = input.WasPressed(GameControls.UiLeft);
            ContainerSelection = 0;
        }
        int offset = ContainerDepositSide ? ContainerPlayerOffset : ContainerChestOffset;
        TinyFarmContainerSide side = ContainerDepositSide ? TinyFarmContainerSide.Bag : TinyFarmContainerSide.Chest;
        IReadOnlyList<TinyFarmInventoryRow> allRows = ContainerRows(ContainerDepositSide);
        TinyFarmInventoryRow[] rows = allRows.Skip(offset).Take(ContainerPageSize).ToArray();
        if (input.WasPressed(GameControls.UiUp))
        {
            if (ContainerSelection == 0 && offset > 0)
            {
                DispatchMenu(TinyFarmUiActions.ContainerPage(side, -1));
                ContainerSelection = ContainerPageSize - 1;
                return;
            }
            if (ContainerSelection == 0 && HasFarmOrders)
            {
                ContainerSelection = -1;
                ContainerDepositSide = ContainerDepositSide || !CanSelectRepair;
                return;
            }
            ContainerSelection = Math.Max(0, ContainerSelection - 1);
        }
        if (input.WasPressed(GameControls.UiDown))
        {
            if (ContainerSelection == ContainerPageSize - 1 && offset + ContainerPageSize < allRows.Count)
            {
                DispatchMenu(TinyFarmUiActions.ContainerPage(side, 1));
                return;
            }
            ContainerSelection = Math.Min(Math.Max(0, rows.Length - 1), ContainerSelection + 1);
        }
        if (input.WasPressed(GameControls.UiConfirm) && ContainerSelection < rows.Length)
        {
            DispatchMenu(TinyFarmUiActions.Transfer(side, rows[ContainerSelection].Key));
        }
    }

    private void RestoreContainerPresentation()
    {
        ActorState? chest = State.Actors.FirstOrDefault(actor => actor.Agent?.Container?.OpenedBy == TinyFarmIds.Player);
        if (chest is not null)
        {
            uiFlow.Push(TinyFarmScreen.Container);
            OpenContainer = chest.Id;
        }
    }

    private void ApplyContainerFeedback(IntentResult result)
    {
        if (result.Envelope.Intent is OrderSeedIntent or RepairSpringIntent)
        {
            Status = result.Reason switch
            {
                IntentReason.InsufficientFunds => "Short on coins. Ship a harvest and collect the proceeds at 09:00.",
                IntentReason.StockUnavailable => "Too few packets for that order. Sela restocks each morning.",
                IntentReason.InventoryFull => "Make room in your pockets for a seed.",
                _ when result.Status == IntentResultStatus.Rejected => "Order unavailable. " + result.Reason,
                _ when result.Envelope.Intent is RepairSpringIntent => "The spring is flowing! It waters the two beds by the fence.",
                _ when result.Events[0].Amount == 0 => "Sela tucked a spare seed into your pockets. Get growing!",
                _ when result.Envelope.Intent is OrderSeedIntent { Quantity: 4 }
                    => $"Four {Packet.Id.Value} seeds for {result.Events[0].Amount} coins. Enough for a full bed.",
                _ => $"One {Packet.Id.Value} seed from Sela for {result.Events[0].Amount} coins."
            };
            return;
        }
        GameEvent? opened = result.Events.FirstOrDefault(value => value.Kind == GameEventKind.ContainerOpened);
        if (opened?.Target is ActorId chest)
        {
            uiFlow.ReturnTo(TinyFarmScreen.Playing);
            uiFlow.Push(TinyFarmScreen.Container);
            OpenContainer = chest;
            ContainerState.Catalogue = false;
            bool shipping = State.Actor(chest).Agent!.Container!.Shipping;
            Status = shipping
                ? "Pick a row to move goods. Items worth zero coins stay in the chest."
                : "Pick a row to move goods. Nothing in storage is sold.";
        }
        else if (result.Events.Any(value => value.Kind == GameEventKind.ContainerClosed))
        {
            uiFlow.ReturnTo(TinyFarmScreen.Playing);
            if (TinyFarmSpring.IsRestored(State))
            {
                Status = SpringWaterHint();
            }
            else
            {
                ActorId closed = result.Events.First(value => value.Kind == GameEventKind.ContainerClosed).Target!.Value;
                Status = State.Actor(closed).Agent!.Container!.Shipping
                    ? "Pickup is at 09:00. Later deposits wait until tomorrow."
                    : "Chest closed. Your items remain in storage.";
            }
        }
        else if (result.Envelope.Intent is TransferContainerIntent transfer)
        {
            Status = result.Reason switch
            {
                IntentReason.KeyItemProtected => "Key items cannot be transferred.",
                IntentReason.EquippedItemProtected => "Unequip this item in I before transferring it.",
                IntentReason.InventoryFull => "Destination inventory is full. Nothing moved.",
                _ when result.Status == IntentResultStatus.Rejected => "Transfer rejected: " + result.Reason,
                _ when transfer.Item is ItemId id && State.Item(id).Specimen is GiantSpecimen specimen
                    => SpecimenTransferHint(specimen, transfer.Deposit),
                _ => (transfer.Deposit ? "Deposited " : "Retrieved ") + transfer.Count + "."
            };
        }
        GameEvent? shipment = result.Events.FirstOrDefault(value => value.Kind == GameEventKind.ShipmentCollected);
        if (shipment is not null)
        {
            Status = $"Shipping collected: +{shipment.Amount} coins. Your chest receipt shows the latest pickup.";
        }
    }
}
