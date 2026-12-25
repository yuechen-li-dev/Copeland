namespace TinyFarm.Core;

public static partial class TinyFarmDairy
{
    internal static void Bottle(TinyFarmState state, DairyAnimal animal, int count)
    {
        if (!Enabled(state))
        {
            return;
        }
        var book = Progress(state);
        var source = new MilkOrigin(animal.Name, animal.Kind, animal.MilkDay, animal.MilkDiet ?? "Unknown", animal.Rich);
        var labels = book.Labels.ToList();
        for (int i = 0; i < count; i++)
        {
            labels.Add(new DairyLabel(TinyFarmIds.Player, source));
        }
        state.Slice = state.Slice! with { Dairy = book with { Labels = labels, Revision = book.Revision + 1 } };
    }

    public static IEnumerable<DairyLabel> Stack(DairyProgress book, ActorId owner, ProductId product) =>
        book.Labels.Where(label => label.Owner == owner && label.Product == product);

    // Ordinary cooking, shipping and gifts use plain stock before named lots.
    internal static void Remove(TinyFarmState state, ActorId owner, ProductId product, int count, ActorId? destination)
    {
        var book = state.Slice!.Dairy!;
        var stack = Stack(book, owner, product).ToArray();
        int plain = state.ProductCount(owner, product) - stack.Length;
        if (count <= plain || stack.Length == 0)
        {
            return;
        }
        var labels = book.Labels.ToList();
        foreach (var label in stack.Take(count - plain))
        {
            labels.Remove(label);
            if (destination is ActorId target)
            {
                labels.Add(label with { Owner = target });
            }
        }
        state.Slice = state.Slice with { Dairy = book with { Labels = labels, Revision = book.Revision + 1 } };
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveDairy(TinyFarmState state, ActorState actor, IntentEnvelope envelope, DairyIntent intent)
    {
        if (!actor.IsPlayer || TinyFarmDairy.Blocked(state, intent) is not null)
        {
            return Rejected(envelope, IntentReason.DairyUnavailable);
        }
        var book = TinyFarmDairy.Progress(state);
        int slot = intent.Slot;
        int day = intent.Day;
        var pot = book.Pot(slot);
        ProductId? product = null;
        int amount = 0;
        if (intent.Action == DairyAction.Set)
        {
            product = TinyFarmBarn.Milk;
            amount = -TinyFarmDairy.Bottles(intent.Recipe);
            var labels = book.Labels.ToList();
            if (intent.Source is not null)
            {
                var label = new DairyLabel(actor.Id, intent.Source);
                for (int i = 0; i < -amount; i++)
                {
                    labels.Remove(label);
                }
            }
            SetProductCount(state, actor.Id, product.Value, state.ProductCount(actor.Id, product.Value) + amount,
                labelsHandled: true);
            var batch = new DairyBatch(book.Started + 1, intent.Recipe, intent.Culture,
                book.Generation(intent.Culture), intent.Source, day);
            book = book.SetPot(slot, batch) with { Started = batch.Number, Labels = labels };
        }
        else
        {
            bool cutting = intent.Action == DairyAction.Cut;
            var batch = cutting ? book.Shelf(slot)! : pot!;
            if (!cutting)
            {
                // Return a spoonful to the mother pot as soon as the curds leave it.
                book = book.SetPot(slot, null);
                book = batch.Culture == DairyCulture.Hearth
                    ? book with { Hearth = book.Hearth + 1 }
                    : book with { Brook = book.Brook + 1 };
            }
            if (intent.Action == DairyAction.Press)
            {
                int shelf = book.Upper is null ? 0 : 1;
                book = book.SetShelf(shelf, batch with { Pressed = day });
            }
            else
            {
                var note = new DairyNote(batch, day);
                product = note.Product;
                if (!CraftOutputFits(state, actor.Id, [], product.Value, 1))
                {
                    return Rejected(envelope, IntentReason.InventoryFull);
                }
                if (cutting)
                {
                    book = book.SetShelf(slot, null);
                }
                amount = 1;
                SetProductCount(state, actor.Id, product.Value, state.ProductCount(actor.Id, product.Value) + 1);
                book = book with
                {
                    Labels = [.. book.Labels, new DairyLabel(actor.Id, null, note)],
                    Journal = book.Journal.Prepend(note).Take(TinyFarmDairy.Pages).ToArray()
                };
            }
        }
        state.Slice = state.Slice! with { Dairy = book with { Revision = checked(book.Revision + 1) } };
        return Accepted(envelope, new GameEvent(GameEventKind.DairyChanged, actor.Id,
            Day: day, Product: product, Amount: amount));
    }
}
