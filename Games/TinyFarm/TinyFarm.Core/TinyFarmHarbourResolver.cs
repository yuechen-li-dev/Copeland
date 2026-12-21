namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveHarbour(TinyFarmState state, ActorState actor, IntentEnvelope envelope, HarbourIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        if (!actor.IsPlayer || !TinyFarmHarbour.Unlocked(state) || intent.Day != day || !Enum.IsDefined(intent.Route))
        {
            return Rejected(envelope, IntentReason.HarbourUnavailable);
        }
        if (intent.Action != HarbourAction.Sign && !TinyFarmFerry.AtPier(state))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }

        var log = TinyFarmHarbour.Progress(state);
        var partner = TinyFarmHarbour.Partner(intent.Route);
        bool docked = TinyFarmFerry.Visitor(state) is not null;
        ProductId? output = null;
        List<CookingRecipeInput> inputs = [];
        int coins = 0;
        switch (intent.Action)
        {
            case HarbourAction.Sign when log.Order is null:
                log = log with { Order = new OverseasOrder(intent.Route, day) };
                break;
            case HarbourAction.Dispatch when docked && log.Order is { Sent: 0 } order && order.Route == intent.Route:
                var letter = TinyFarmHarbour.Letter(state, order.Route, order.Signed);
                inputs.Add(new(letter.Cargo, letter.Quantity));
                log = log with { Order = order with { Sent = day } };
                break;
            case HarbourAction.Collect when docked && log.Order is { Sent: > 0 } sent
                && sent.Route == intent.Route && day > sent.Sent:
                coins = TinyFarmHarbour.Letter(state, sent.Route, sent.Signed).Price;
                output = partner.Import;
                log = log with { Completed = log.Completed + 1, Paid = day, Order = null };
                break;
            case HarbourAction.Barter when docked && log.Bartered != day
                && TinyFarmHarbour.Passenger(state, day) == intent.Route:
                inputs.Add(new(partner.Supply, partner.Count));
                coins = -partner.Fee;
                output = partner.Import;
                log = log with { Bartered = day };
                break;
            case HarbourAction.Charter when TinyFarmFerry.Daylight(state) && TinyFarmHarbour.CanCharter(log):
                log = log with { Charter = intent.Route, Chartered = day };
                break;
            default:
                return Rejected(envelope, IntentReason.HarbourUnavailable);
        }

        long balance = (long)actor.Money + coins;
        if (balance < 0)
        {
            return Rejected(envelope, IntentReason.InsufficientFunds);
        }
        if (inputs.Any(input => state.ProductCount(actor.Id, input.Product) < input.Count))
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        if (balance > int.MaxValue || output is ProductId item && !CraftOutputFits(state, actor.Id, inputs, item, 1))
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }
        foreach (var input in inputs)
        {
            SetProductCount(state, actor.Id, input.Product, state.ProductCount(actor.Id, input.Product) - input.Count);
        }
        if (output is ProductId product)
        {
            SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + 1);
        }
        ReplaceActor(state, actor with { Money = (int)balance });
        if (TinyFarmFeast.Enabled(state) && intent.Action is HarbourAction.Barter or HarbourAction.Collect)
        {
            int contacts = TinyFarmFeast.Contacts(state) | (1 << (int)intent.Route);
            log = log with { Contacts = contacts };
        }
        state.Slice = state.Slice! with { Harbour = log };
        return Accepted(envelope, new GameEvent(GameEventKind.HarbourChanged, actor.Id,
            Amount: coins, Product: output ?? inputs.FirstOrDefault()?.Product, Day: day));
    }
}
