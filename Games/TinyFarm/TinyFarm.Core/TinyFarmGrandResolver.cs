namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveGrand(TinyFarmState state, ActorState actor, IntentEnvelope envelope, GrandIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        var book = TinyFarmGrand.Progress(state);
        var vault = TinyFarmVault.Progress(state);
        if (!actor.IsPlayer || definitions is null || !TinyFarmGrand.Enabled(state)
            || intent.Day != day || intent.Revision != book.Revision || intent.VaultRevision != vault.Revision
            || !Enum.IsDefined(intent.Action) || !Enum.IsDefined(intent.Route))
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }

        var page = intent.Action switch
        {
            GrandAction.Garden => GrandPage.Garden,
            GrandAction.Cellar => GrandPage.Cellar,
            GrandAction.Toast => GrandPage.Toast,
            _ => GrandPage.Letters
        };
        GrandEntry? entry = null;
        if (intent.Action is not (GrandAction.Sign or GrandAction.Collect))
        {
            entry = TinyFarmGrand.Tray(state, page).FirstOrDefault(row =>
                row.Sample.Product == intent.Product && row.Sample.Lot == intent.Lot);
            if (entry is null)
            {
                return Rejected(envelope, IntentReason.MissingIngredient);
            }
        }
        if (TinyFarmGrand.Closed(state, page, entry) is not null)
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }

        GrandMemory? memory = null;
        switch (intent.Action)
        {
            case GrandAction.Garden:
            case GrandAction.Cellar:
                memory = new GrandMemory(page, day, entry!, TinyFarmGrand.Prize(definitions, entry!, day));
                book = book with { Ribbons = book.Ribbons + 1 };
                break;
            case GrandAction.Sign when book.Order is null:
                book = book with { Order = TinyFarmGrand.Offer(state, intent.Route) };
                break;
            case GrandAction.Dispatch when book.Order is { Sent: 0 } order && order.Route == intent.Route:
                book = book with { Order = order with { Sent = day, Cargo = entry } };
                break;
            case GrandAction.Collect when book.Order is { Cargo: { } cargo } sent && sent.Route == intent.Route:
                int price = TinyFarmGrand.Payment(definitions, sent, cargo);
                memory = new GrandMemory(page, day, cargo, price, sent with { Cargo = null });
                book = book with { Order = null, Delivered = book.Delivered + 1 };
                break;
            case GrandAction.Toast when TinyFarmGrand.Guest(state) is { } guest:
                var bond = TinyFarmFriendships.Get(state, guest);
                var sample = entry!.Sample;
                var tastes = TinyFarmCircle.Book(state, guest);
                var reaction = TinyFarmCircle.Judge(TinyFarmCircle.Partner(guest), sample, TinyFarmCircle.Days(tastes, sample.Product));
                int gain = reaction switch
                {
                    GiftTaste.Loves => 3,
                    GiftTaste.Dislikes => 1,
                    _ => 2
                };
                int points = TinyFarmFriendships.Store(state, bond, gain);
                memory = new GrandMemory(page, day, entry, 0, Guest: guest, Gain: points);
                book = book with { Toasts = book.Toasts + 1 };
                break;
            default:
                return Rejected(envelope, IntentReason.CellarUnavailable);
        }

        int coins = memory?.Coins ?? 0;
        if (coins > int.MaxValue - actor.Money)
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }
        if (entry is not null)
        {
            ConsumeServing(state, actor.Id, entry.Sample, vault);
        }
        if (coins > 0)
        {
            ReplaceActor(state, actor with { Money = actor.Money + coins });
        }
        if (memory is not null)
        {
            book = book with { Album = book.Album.Prepend(memory).Take(TinyFarmGrand.Pages).ToArray() };
        }
        state.Slice = state.Slice! with { Grand = book with { Revision = book.Revision + 1 } };
        return Accepted(envelope, new GameEvent(GameEventKind.CellarChanged, actor.Id,
            Product: entry?.Sample.Product, Amount: coins, Day: day));
    }
}
