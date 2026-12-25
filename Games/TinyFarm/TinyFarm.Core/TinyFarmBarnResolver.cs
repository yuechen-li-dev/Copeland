namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveBarn(TinyFarmState state, ActorState actor, IntentEnvelope envelope, BarnIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        var existing = state.Slice?.Barn;
        if (!actor.IsPlayer || definitions is null || !TinyFarmBarn.Enabled(state) || !TinyFarmBarn.Ready(state)
            || intent.Day != day || intent.Revision != (existing?.Revision ?? 0)
            || !Enum.IsDefined(intent.Stall) || !Enum.IsDefined(intent.Feed))
        {
            return Rejected(envelope, IntentReason.BarnUnavailable);
        }
        if (state.CurrentScene != TinyFarmBarn.Yard)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        var barn = existing ?? new BarnProgress(day, 0, []);
        var herd = barn.Herd.ToList();
        int index = herd.FindIndex(animal => animal.Kind == intent.Stall);
        int amount = 0;
        ProductId? product = null;
        if (intent.Action == BarnAction.Welcome && index < 0)
        {
            int price = existing is null ? TinyFarmBarn.RepairPrice : TinyFarmBarn.AdoptionPrice;
            if (actor.Money < price)
            {
                return Rejected(envelope, IntentReason.InsufficientFunds);
            }
            string name = intent.Stall == DairyKind.Cow ? "Maple" : "Pippin";
            if (herd.Any(other => string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                name = "Sorrel";
            }
            herd.Add(new DairyAnimal(intent.Stall, name, day,
                Enumerable.Repeat(Ration.Protein, TinyFarmBarn.StarterMeals).ToArray(), Since: state.Minute));
            barn = TinyFarmBarn.Plan(barn with { Herd = herd.ToArray() }, definitions, state.Minute);
            ReplaceActor(state, actor with { Money = actor.Money - price });
            amount = -price;
        }
        else
        {
            if (index < 0)
            {
                return Rejected(envelope, IntentReason.BarnUnavailable);
            }
            var animal = herd[index];
            switch (intent.Action)
            {
                case BarnAction.Name when TinyFarmPasture.ValidName(intent.Name)
                    && !herd.Any(other => string.Equals(other.Name, intent.Name, StringComparison.OrdinalIgnoreCase)):
                    herd[index] = animal with { Name = intent.Name! };
                    break;
                case BarnAction.Brush when animal.Brushed != day:
                    herd[index] = animal with { Brushed = day, Trust = TinyFarmNursery.Tend(animal.Trust, animal.Temper) };
                    break;
                case BarnAction.Feed when animal.Meals.Count < TinyFarmBarn.RackSize:
                    product = TinyFarmProvisioner.Feeds[(int)intent.Feed].Output;
                    int stock = state.ProductCount(actor.Id, product.Value);
                    if (stock == 0)
                    {
                        return Rejected(envelope, IntentReason.MissingIngredient);
                    }
                    amount = -1;
                    SetProductCount(state, actor.Id, product.Value, stock - 1);
                    herd[index] = animal with { Meals = [.. animal.Meals, intent.Feed] };
                    break;
                case BarnAction.Milk when animal.Adult && animal.MilkDay > 0 && animal.Milked != day:
                    amount = animal.Yield(day);
                    product = TinyFarmBarn.Milk;
                    if (!CraftOutputFits(state, actor.Id, [], product.Value, amount))
                    {
                        return Rejected(envelope, IntentReason.InventoryFull);
                    }
                    SetProductCount(state, actor.Id, product.Value, state.ProductCount(actor.Id, product.Value) + amount);
                    TinyFarmDairy.Bottle(state, animal, amount);
                    herd[index] = animal with
                    {
                        MilkDay = 0,
                        MilkDiet = null,
                        Milked = day,
                        Rich = false,
                        Bottles = checked(animal.Bottles + amount)
                    };
                    Practice(state, actor.Id, 3 * amount);
                    break;
                default:
                    return Rejected(envelope, IntentReason.BarnUnavailable);
            }
            barn = barn with { Herd = herd.ToArray(), Revision = checked(barn.Revision + 1) };
        }
        state.Slice = state.Slice! with { Barn = barn };
        return Accepted(envelope, new GameEvent(GameEventKind.BarnChanged, actor.Id,
            Day: day, Product: product, Amount: amount));
    }
}
