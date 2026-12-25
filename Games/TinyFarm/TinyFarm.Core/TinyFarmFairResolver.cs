namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private static bool AtFairBoard(TinyFarmState state, ActorState actor)
    {
        return actor.IsPlayer && state.Slice?.Fair is not null
            && (state.CurrentScene == TinyFarmSceneIds.Farm || TinyFarmFestival.InSquare(state));
    }

    private IntentResult ResolveRequest(TinyFarmState state, ActorState actor, IntentEnvelope envelope,
        FillRequestIntent intent)
    {
        if (!AtFairBoard(state, actor))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        if (TinyFarmFair.Delivered(state))
        {
            return Rejected(envelope, IntentReason.RequestComplete);
        }
        VillageRequest request = TinyFarmFair.Request(state);
        ProductId product = definitions!.Crop(request.Crop).HarvestItemId;
        int count = state.ProductCount(actor.Id, product);
        if (intent.Crop != request.Crop || count < VillageRequest.Quantity)
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        int reward = request.Reward(definitions);
        int money = checked(actor.Money + reward);
        SetProductCount(state, actor.Id, product, count - VillageRequest.Quantity);
        ReplaceActor(state, actor with { Money = money });
        state.Slice = state.Slice! with { Fair = state.Slice.Fair! with { DeliveryDay = TinyFarmFair.Today(state) } };
        return Accepted(envelope, new GameEvent(GameEventKind.RequestFilled, actor.Id, Target: request.Villager,
            Crop: request.Crop, Amount: reward));
    }

    private static IntentResult ResolveDisplay(TinyFarmState state, ActorState actor, IntentEnvelope envelope,
        DisplayGiantIntent intent)
    {
        if (!AtFairBoard(state, actor))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        FairProgress fair = state.Slice!.Fair!;
        ItemState? item = FindItem(state, intent.Item);
        if (item?.Specimen is not GiantSpecimen specimen
            || item.Owner != actor.Id && item.Owner != TinyFarmIds.ShippingChest
            || !intent.Show && fair.Display != item.Id)
        {
            return Rejected(envelope, IntentReason.ItemNotOwned);
        }
        // The stand references one existing item. Moving it to the chest cannot duplicate or sell it.
        ReplaceItem(state, item with { Specimen = specimen with { Ship = false } });
        state.Slice = state.Slice with { Fair = fair with { Display = intent.Show ? item.Id : null } };
        return Accepted(envelope, new GameEvent(GameEventKind.DisplayChanged, actor.Id, Item: item.Id));
    }

    private IntentResult ResolveFair(TinyFarmState state, ActorState actor, IntentEnvelope envelope, EnterFairIntent intent)
    {
        if (!AtFairBoard(state, actor))
        {
            return Rejected(envelope, IntentReason.FairClosed);
        }
        FairProgress fair = state.Slice!.Fair!;
        int day = TinyFarmFair.Today(state);
        // The original farm-only chapter predates the move into town.
        var date = TinyFarmEvents.Harvest;
        if (!TinyFarmFestival.Enabled(state))
        {
            date = date with { Venue = TinyFarmSceneIds.Farm };
        }
        var reason = date.Admission(state, day, fair.Last?.Day == day);
        if (reason != IntentReason.None)
        {
            return Rejected(envelope, reason);
        }
        ItemState? item = FindItem(state, intent.Item);
        if (item?.Specimen is not GiantSpecimen entry || item.Id != fair.Display || entry.Ship
            || item.Owner != actor.Id && item.Owner != TinyFarmIds.ShippingChest)
        {
            return Rejected(envelope, IntentReason.ItemNotOwned);
        }
        FairScore score = TinyFarmFair.Judge(definitions!, entry, day);
        int coins = item.Price + score.Bonus;
        int money = checked(actor.Money + coins);
        ActorState owner = state.Actor(item.Owner.Value);
        ReplaceActor(state, owner with { Inventory = owner.Inventory.Where(id => id != item.Id).ToList() });
        state.MutableItems.Remove(item);
        ReplaceActor(state, state.Actor(actor.Id) with { Money = money });
        state.Slice = state.Slice with
        {
            Fair = fair with
            {
                Last = new FairResult(day, entry, score.Ribbon, coins),
                Display = null,
                Ribbons = fair.Ribbons + 1
            }
        };
        return Accepted(envelope, new GameEvent(GameEventKind.RibbonAwarded, actor.Id, Item: item.Id,
            Crop: entry.Crop, Day: day, Amount: coins));
    }
}
