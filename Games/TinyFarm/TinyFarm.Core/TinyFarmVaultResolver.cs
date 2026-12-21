namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveVault(TinyFarmState state, ActorState actor, IntentEnvelope envelope, VaultIntent intent)
    {
        if (definitions is null || !actor.IsPlayer || !TinyFarmVault.Enabled(state)
            || intent.Day != TinyFarmCommerce.Today(state) || !Enum.IsDefined(intent.Action)
            || !Enum.IsDefined(intent.Store) || !Enum.IsDefined(intent.Wood))
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        if (state.CurrentScene != TinyFarmVault.Room)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        var book = TinyFarmVault.Progress(state);
        if (book.Revision != intent.Revision)
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        var bottles = book.Bottles.ToList();
        var selected = bottles.ElementAtOrDefault(intent.Index);
        ProductId product;
        int amount;
        switch (intent.Action)
        {
            case VaultAction.Draw when intent.Wood != Cask.None && book.Get(intent.Wood) is null
                && intent.Index is >= 0 and < TinyFarmBrewing.Capacity:
                var vat = TinyFarmBrewing.Progress(state).Get(intent.Index);
                if (vat is null || vat.Number != intent.Other)
                {
                    return Rejected(envelope, IntentReason.CellarUnavailable);
                }
                var draw = new BrewIntent(BrewAction.Bottle, intent.Index, vat.Recipe, intent.Day, vat.Number,
                    vat.Culture, vat.Style);
                return ResolveBrew(state, actor, envelope, draw, intent.Wood);

            case VaultAction.Bottle when book.Get(intent.Wood) is { } wine:
                var sealedWine = new WineBottle(book.Serial + 1, wine with { Sealed = intent.Day });
                product = sealedWine.Product;
                amount = 1;
                if (!CanAddProduct(state, actor.Id, product, 1))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                bottles.Add(sealedWine);
                book = book.Set(intent.Wood, null) with { Serial = sealedWine.Lot };
                break;

            case VaultAction.Deposit when selected?.Store == BottleStore.Bag && intent.Store is >= BottleStore.West and <= BottleStore.Reserve:
                if (intent.Store == BottleStore.Reserve && !selected.Reserve)
                {
                    return Rejected(envelope, IntentReason.CellarUnavailable);
                }
                if (book.Count(intent.Store) >= TinyFarmVault.Capacity(intent.Store))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                bottles[intent.Index] = selected with { Store = intent.Store };
                product = selected.Product;
                amount = -1;
                break;

            case VaultAction.Retrieve when selected is not null && selected.Store == intent.Store
                && intent.Store is >= BottleStore.West and <= BottleStore.Reserve:
                product = selected.Product;
                amount = 1;
                if (!CanAddProduct(state, actor.Id, product, 1))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                bottles[intent.Index] = selected with { Store = BottleStore.Bag };
                break;

            case VaultAction.Blend when selected is { Store: BottleStore.Bag, Second: null }
                && bottles.ElementAtOrDefault(intent.Other) is { Store: BottleStore.Bag, Second: null } partner
                && selected.Lot != partner.Lot:
                product = TinyFarmVault.Blend;
                amount = 2;
                if (!CraftOutputFits(state, actor.Id, [new(selected.Product, 1), new(partner.Product, 1)], product, 2))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                var blend = new WineBottle(book.Serial + 1, selected.First, partner.First, intent.Day);
                bottles.Remove(selected);
                bottles.Remove(partner);
                bottles.Add(blend);
                bottles.Add(blend);
                book = book with { Serial = blend.Lot };
                ChangeBag(selected.Product, -1);
                ChangeBag(partner.Product, -1);
                break;

            default:
                return Rejected(envelope, IntentReason.CellarUnavailable);
        }

        ChangeBag(product, amount);
        book = book with { Revision = book.Revision + 1, Bottles = bottles };
        state.Slice = state.Slice! with { Vault = book };
        return Accepted(envelope, new GameEvent(GameEventKind.CellarChanged, actor.Id,
            Product: product, Amount: amount, Day: intent.Day));

        void ChangeBag(ProductId item, int delta)
        {
            SetProductCount(state, actor.Id, item, state.ProductCount(actor.Id, item) + delta, labelsHandled: true);
        }
    }
}
