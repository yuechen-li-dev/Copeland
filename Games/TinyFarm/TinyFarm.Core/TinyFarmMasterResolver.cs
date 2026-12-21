namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveMaster(TinyFarmState state, ActorState actor, IntentEnvelope envelope, MasterIntent intent)
    {
        int day = TinyFarmCommerce.Today(state);
        var book = TinyFarmMaster.Progress(state);
        if (!actor.IsPlayer || !TinyFarmMaster.Enabled(state) || definitions is null || intent.Day != day
            || intent.Revision != book.Revision || !Enum.IsDefined(intent.Action))
        {
            return Rejected(envelope, IntentReason.CellarUnavailable);
        }
        if (state.CurrentScene != TinyFarmMaster.Room)
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        int xp = TinyFarmCultures.Experience(state);
        int choice = intent.Choice;
        int fee = 0;
        switch (intent.Action)
        {
            case MasterAction.Found when book.Line is null && xp >= TinyFarmMaster.FoundXP
                && choice >= 0 && choice < TinyFarmMaster.Roots.Count:
                book = book with { Line = new HouseLine(choice) };
                break;
            case MasterAction.Train when TinyFarmMaster.CanTrain(book, (CultureTrait)choice):
                book = book with { Line = book.Line!.Train((CultureTrait)choice) };
                break;
            case MasterAction.Install when Enum.IsDefined((CellarTool)choice) && book.Installed((CellarTool)choice) == 0:
                var equipment = TinyFarmMaster.Tools[choice];
                if (xp < equipment.Experience)
                {
                    return Rejected(envelope, IntentReason.CellarUnavailable);
                }
                fee = equipment.Fee;
                book = (CellarTool)choice switch
                {
                    CellarTool.Weights => book with { Weights = day },
                    CellarTool.Coil => book with { Coil = day },
                    CellarTool.Bath => book with { Bath = day },
                    _ => throw new ArgumentOutOfRangeException(nameof(intent))
                };
                break;
            case MasterAction.Specialize when xp >= TinyFarmMaster.TradeXP
                && TinyFarmMaster.CanChoose(book, (CellarTrade)choice, day):
                fee = book.Chosen == 0 ? 0 : TinyFarmMaster.Retrain;
                book = book with { Trade = (CellarTrade)choice, Chosen = day };
                break;
            case MasterAction.Chill or MasterAction.Collect when book.Bath > 0:
                var vault = TinyFarmVault.Progress(state);
                var bottle = vault.Bottles.ElementAtOrDefault(choice);
                if (intent.VaultRevision != vault.Revision || bottle is null)
                {
                    return Rejected(envelope, IntentReason.CellarUnavailable);
                }
                var product = bottle.Product;
                int count = state.ProductCount(actor.Id, product);
                var labels = vault.Bottles.ToArray();
                if (intent.Action == MasterAction.Chill && book.Cooling is null && TinyFarmMaster.Eligible(bottle))
                {
                    book = book with { Cooling = new ColdFinish(day, book.Trade == CellarTrade.Vintner) };
                    labels[choice] = bottle with { Store = BottleStore.Cold };
                    SetProductCount(state, actor.Id, product, count - 1, labelsHandled: true);
                }
                else if (intent.Action == MasterAction.Collect && book.Cooling is { } cold
                    && day >= cold.Due && bottle.Store == BottleStore.Cold)
                {
                    if (!CanAddProduct(state, actor.Id, product, 1))
                    {
                        return Rejected(envelope, IntentReason.InventoryFull);
                    }
                    book = book with { Cooling = null };
                    labels[choice] = bottle with
                    {
                        Store = BottleStore.Bag,
                        First = bottle.First with { Cold = cold }
                    };
                    SetProductCount(state, actor.Id, product, count + 1);
                }
                else
                {
                    return Rejected(envelope, IntentReason.CellarUnavailable);
                }
                state.Slice = state.Slice! with { Vault = vault with { Bottles = labels, Revision = vault.Revision + 1 } };
                break;
            default:
                return Rejected(envelope, IntentReason.CellarUnavailable);
        }

        if (actor.Money < fee)
        {
            return Rejected(envelope, IntentReason.InsufficientFunds);
        }
        if (fee > 0)
        {
            ReplaceActor(state, actor with { Money = actor.Money - fee });
        }
        state.Slice = state.Slice! with { Master = book with { Revision = book.Revision + 1 } };
        return Accepted(envelope, new GameEvent(GameEventKind.CellarChanged, actor.Id, Day: day));
    }
}
