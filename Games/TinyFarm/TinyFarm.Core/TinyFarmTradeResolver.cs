namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveTrade(TinyFarmState state, ActorState actor, IntentEnvelope envelope, TradeIntent trade)
    {
        if (!actor.IsPlayer || definitions is null || !TinyFarmCommerce.Enabled(state)
            || !Enum.IsDefined(trade.Action) || trade.Day != TinyFarmCommerce.Today(state))
        {
            return Rejected(envelope, IntentReason.TradeUnavailable);
        }
        if (TinyFarmCommerce.Closed(state, trade.Action) is not null)
        {
            return Rejected(envelope, IntentReason.StoreClosed);
        }

        var page = TinyFarmCommerce.Page(trade.Action);
        var offer = TinyFarmCommerce.Offers(state, definitions, page).SingleOrDefault(row => row.Intent == trade);
        if (offer is null || offer.Unavailable is not null)
        {
            return Rejected(envelope, IntentReason.TradeUnavailable);
        }
        if (trade.Action == TradeAction.Seed)
        {
            return PurchaseProduct(state, actor, envelope, state.Actor(TinyFarmIds.Sela), offer.Output!.Value);
        }

        long balance = (long)actor.Money + offer.Coins;
        if (balance < 0)
        {
            return Rejected(envelope, IntentReason.InsufficientFunds);
        }
        if (balance > int.MaxValue)
        {
            return Rejected(envelope, IntentReason.TradeUnavailable);
        }
        if (offer.Inputs.Any(input => state.ProductCount(actor.Id, input.Product) < input.Count))
        {
            return Rejected(envelope, IntentReason.MissingIngredient);
        }
        // A final ingredient can free a slot for the pie. Validate before changing any stacks.
        if (offer.Output is ProductId output && !CraftOutputFits(state, actor.Id, offer.Inputs, output, offer.Quantity))
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }

        var book = TinyFarmCommerce.Progress(state);
        ActorId? client = null;
        switch (trade.Action)
        {
            case TradeAction.Outfit:
                client = TinyFarmProvisioner.Hilda;
                TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, client.Value), 2);
                TinyFarmGuild.Record(state, trade);
                break;
            case TradeAction.GuildSale:
            case TradeAction.DressGame:
            case TradeAction.Identify:
            case TradeAction.Smoke:
            case TradeAction.Unrack:
                TinyFarmGuild.Record(state, trade);
                break;
            case TradeAction.Barter:
                TinyFarmProvisioner.Deliver(state, trade.Day, offer.Inputs.Sum(item => item.Count));
                break;
            case TradeAction.Wheat:
                book = book with { Sacks = book.Sacks + 1 };
                break;
            case TradeAction.Bundle:
                book = book with { Bundle = true };
                break;
            case TradeAction.Pack:
                state.Slice = state.Slice! with
                {
                    Gold = TinyFarmGold.Progress(state) with { Crock = trade.Product, Packed = trade.Day }
                };
                break;
            case TradeAction.Unseal:
                var preserving = TinyFarmGold.Progress(state);
                int first = preserving.FirstJar == 0 ? trade.Day : preserving.FirstJar;
                state.Slice = state.Slice! with
                {
                    Gold = preserving with { Crock = null, Packed = 0, FirstJar = first }
                };
                break;
            case TradeAction.Grind:
                if (trade.Product.HasValue)
                {
                    state.Slice = state.Slice! with { Gold = TinyFarmGold.Progress(state) with { MillProduct = trade.Product } };
                }
                book = book with { MillReady = checked(state.Minute + TinyFarmCommerce.GrindTime(state)) };
                break;
            case TradeAction.Collect:
                if (trade.Product.HasValue)
                {
                    var milling = TinyFarmGold.Progress(state);
                    int day = milling.MealDay;
                    if (trade.Product == TinyFarmProcessing.Meal && day == 0)
                    {
                        day = trade.Day;
                    }
                    state.Slice = state.Slice! with { Gold = milling with { MillProduct = null, MealDay = day } };
                }
                book = book with { MillReady = 0 };
                break;
            case TradeAction.Forge:
                book = book with { Forged = true };
                break;
            case TradeAction.Special:
                book = book with { Special = true };
                break;
            case TradeAction.Accept:
                book = book with { AcceptedDay = trade.Day };
                break;
            case TradeAction.MillBrew:
            case TradeAction.TavernBrew:
                var brewery = TinyFarmBrewing.Progress(state);
                if (trade.Action == TradeAction.MillBrew)
                {
                    client = TinyFarmFestival.Ada;
                    brewery = brewery with { MillDay = trade.Day, MillOrders = brewery.MillOrders + 1 };
                }
                else
                {
                    client = TinyFarmFestival.Bram;
                    brewery = brewery with { TavernDay = trade.Day, TavernOrders = brewery.TavernOrders + 1 };
                }
                state.Slice = state.Slice! with { Brewery = brewery };
                TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, client.Value), 2);
                break;
            case TradeAction.Deliver:
                client = TinyFarmCommerce.Commission(state, definitions).Client;
                book = book with
                {
                    PaidOrderDay = book.AcceptedDay,
                    AcceptedDay = 0,
                    PaidDay = trade.Day,
                    Completed = book.Completed + 1
                };
                TinyFarmFriendships.Store(state, TinyFarmFriendships.Get(state, client.Value), 2);
                break;
        }

        foreach (var input in offer.Inputs)
        {
            SetProductCount(state, actor.Id, input.Product, state.ProductCount(actor.Id, input.Product) - input.Count);
        }
        if (offer.Output is ProductId product)
        {
            SetProductCount(state, actor.Id, product, state.ProductCount(actor.Id, product) + offer.Quantity);
        }
        if (trade.Action is TradeAction.Provision or TradeAction.Barter && trade.Product?.Value is "bacon" or "egg")
        {
            actor = actor with { Rpg = LearnRecipe(actor.Rpg!, TinyFarmProvisioner.Breakfast, "Hilda") };
        }
        ReplaceActor(state, actor with { Money = (int)balance });
        state.Slice = state.Slice! with { Commerce = book };
        return Accepted(envelope, new GameEvent(GameEventKind.TradeCompleted, actor.Id, Target: client,
            Product: offer.Output ?? trade.Product, Amount: offer.Coins, Day: trade.Day));
    }
}
