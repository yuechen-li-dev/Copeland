namespace TinyFarm.Core;

public sealed partial class TinyFarmResolver
{
    private IntentResult ResolveBurrow(TinyFarmState state, ActorState actor, IntentEnvelope envelope, BurrowIntent intent)
    {
        bool trap = intent.Action is BurrowAction.SetTrap or BurrowAction.CheckTrap;
        if (!actor.IsPlayer || !TinyFarmGuild.Enabled(state)
            || !TinyFarmGuild.Near(state, trap ? TinyFarmGuild.Trap : TinyFarmGuild.Bell))
        {
            return Rejected(envelope, IntentReason.WrongLocation);
        }
        if (!Enum.IsDefined(intent.Action) || intent.Day != TinyFarmCommerce.Today(state)
            || TinyFarmGuild.Blocked(state, intent.Action) is not null)
        {
            return Rejected(envelope, IntentReason.BurrowUnavailable);
        }

        var book = TinyFarmGuild.Progress(state);
        var slice = state.Slice!;
        ProductId? product = null;
        switch (intent.Action)
        {
            case BurrowAction.SetTrap:
                book = book with { Trapped = intent.Day };
                break;
            case BurrowAction.CheckTrap:
                product = TinyFarmGuild.Pheasant;
                book = book with { Trapped = 0, Caught = book.Caught + 1 };
                break;
            case BurrowAction.TakeSample:
                product = TinyFarmGuild.Sample;
                book = book with { SampleWaiting = false };
                break;
            case BurrowAction.Ring:
                var slime = definitions!.Enemy(TinyFarmIds.DungeonSlime);
                int index = state.MutableEnemies.FindIndex(row => row.Id == slime.Id);
                state.MutableEnemies[index] = new EnemyState(slime.Id, slime.MaxHealth);
                slice = slice with
                {
                    SlimePosition = slime.SpawnPosition,
                    SlimePhase = SlimePhase.Watch,
                    SlimeDirection = default,
                    SlimeTicks = 35
                };
                break;
        }
        if (product is ProductId id)
        {
            if (!CanAddProduct(state, actor.Id, id, 1))
            {
                return Rejected(envelope, IntentReason.InventoryFull);
            }
            SetProductCount(state, actor.Id, id, state.ProductCount(actor.Id, id) + 1);
        }
        state.Slice = slice with { Guild = book };
        return Accepted(envelope, new GameEvent(GameEventKind.BurrowChanged, actor.Id,
            Product: product, Day: intent.Day, Amount: product.HasValue ? 1 : 0));
    }
}
