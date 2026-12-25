namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolvePasture(TinyFarmState state, ActorState actor, IntentEnvelope envelope, PastureIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        if (!actor.IsPlayer || definitions is null || !TinyFarmPasture.Enabled(state)
            || state.Slice?.Pasture is not { } yard || day != intent.Day || yard.Revision != intent.Revision
            || !Enum.IsDefined(intent.Feed) || !Enum.IsDefined(intent.Action))
        {
            return Rejected(envelope, IntentReason.PastureUnavailable);
        }
        if (yard.Gate == 0 ? !TinyFarmPasture.AtGate(state, definitions) : state.CurrentScene != TinyFarmPasture.Meadow)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }

        ProductId? spent = null;
        int price = 0;
        int eggs = 0;
        var birds = yard.Flock.ToList();
        var bird = birds.ElementAtOrDefault(intent.Bird);
        switch (intent.Action)
        {
            case PastureAction.Mend or PastureAction.BuyGate when yard.Gate == 0:
                if (intent.Action == PastureAction.Mend)
                {
                    spent = TinyFarmIds.Wood;
                }
                else
                {
                    price = TinyFarmPasture.GatePrice;
                }
                yard = yard with { Gate = day };
                break;
            case PastureAction.Roof or PastureAction.BuyRoof when yard.Gate > 0 && yard.Coop == 0:
                if (intent.Action == PastureAction.Roof)
                {
                    spent = TinyFarmIds.Wood;
                }
                else
                {
                    price = TinyFarmPasture.RoofPrice;
                }
                yard = yard with { Coop = day, Trough = Enumerable.Repeat(Ration.Protein, 4).ToArray() };
                birds.Add(new Chicken("Pip", day));
                break;
            case PastureAction.Adopt when yard.Coop > 0 && birds.Count < TinyFarmPasture.Capacity:
                price = TinyFarmPasture.ChickPrice;
                string[] names = ["Clover", "Saffron", "Crumb"];
                string name = names.First(candidate => !birds.Any(other =>
                    string.Equals(other.Name, candidate, StringComparison.OrdinalIgnoreCase)));
                birds.Add(new Chicken(name, day));
                break;
            case PastureAction.Name when bird is not null && TinyFarmPasture.ValidName(intent.Name)
                && !birds.Any(other => string.Equals(other.Name, intent.Name, StringComparison.OrdinalIgnoreCase)):
                birds[intent.Bird] = bird with { Name = intent.Name! };
                break;
            case PastureAction.Tend when bird is not null && bird.Tended != day:
                birds[intent.Bird] = bird with { Trust = TinyFarmNursery.Tend(bird.Trust, bird.Temper), Tended = day };
                break;
            case PastureAction.Feed when yard.Coop > 0 && yard.Feed.Count < TinyFarmPasture.TroughSize:
                spent = TinyFarmProvisioner.Feeds[(int)intent.Feed].Output;
                yard = yard with { Trough = [.. yard.Feed, intent.Feed] };
                break;
            case PastureAction.Collect when bird is { Eggs: > 0 }:
                eggs = bird.Eggs;
                if (!CraftOutputFits(state, actor.Id, [], TinyFarmPasture.Egg, eggs))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                birds[intent.Bird] = bird with { Eggs = 0 };
                break;
            default:
                return Rejected(envelope, IntentReason.PastureUnavailable);
        }

        if (actor.Money < price)
        {
            return Rejected(envelope, IntentReason.InsufficientFunds);
        }
        if (spent is ProductId input)
        {
            int held = state.ProductCount(actor.Id, input);
            if (held < 1)
            {
                return Rejected(envelope, IntentReason.MissingIngredient);
            }
            SetProductCount(state, actor.Id, input, held - 1);
        }
        if (price > 0)
        {
            ReplaceActor(state, actor with { Money = actor.Money - price });
        }
        if (eggs > 0)
        {
            SetProductCount(state, actor.Id, TinyFarmPasture.Egg, state.ProductCount(actor.Id, TinyFarmPasture.Egg) + eggs);
            Practice(state, actor.Id, 3 * eggs);
        }
        state.Slice = state.Slice with
        {
            Pasture = yard with { Birds = birds.ToArray(), Revision = checked(yard.Revision + 1) }
        };
        return Accepted(envelope, new GameEvent(GameEventKind.PastureChanged, actor.Id, Day: day,
            Product: eggs > 0 ? TinyFarmPasture.Egg : spent, Amount: eggs > 0 ? eggs : -price));
    }
}
