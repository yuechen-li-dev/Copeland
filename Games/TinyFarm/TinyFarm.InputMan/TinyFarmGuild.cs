using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    private bool TryGuildAction()
    {
        if (!TinyFarmGuild.Enabled(State))
        {
            return false;
        }
        if (State.CurrentScene == TinyFarmGuild.Yard)
        {
            var target = TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes);
            if (target?.SceneObject?.Value == "smoke-exit")
            {
                return false;
            }
            OpenTrade();
            return true;
        }
        if (State.CurrentScene != TinyFarmSceneIds.DungeonEntrance)
        {
            return false;
        }
        var guild = TinyFarmGuild.Progress(State);
        BurrowAction action;
        if (TinyFarmGuild.Near(State, TinyFarmGuild.Trap))
        {
            action = guild.Trapped == 0 ? BurrowAction.SetTrap : BurrowAction.CheckTrap;
        }
        else if (TinyFarmGuild.Near(State, TinyFarmGuild.Bell))
        {
            action = guild.SampleWaiting ? BurrowAction.TakeSample : BurrowAction.Ring;
        }
        else
        {
            return false;
        }
        if (TinyFarmGuild.Blocked(State, action) is string reason)
        {
            Status = reason;
            return true;
        }
        var result = Execute(new BurrowIntent(action, TinyFarmCommerce.Today(State))).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            Status = result.Reason == IntentReason.InventoryFull
                ? "Make room in your bag. Your find will wait here." : "Check the burrow again.";
            return true;
        }
        Status = action switch
        {
            BurrowAction.SetTrap => "Basket set. Return after dawn to collect wild pheasant.",
            BurrowAction.CheckTrap => "Wild pheasant packed. E again to reset the trap. Hilda buys game at the Guild counter.",
            BurrowAction.TakeSample => "Sealed gel sample. Visit Hilda and choose M then Guild to identify it.",
            _ => "The crystals hum. A fresh slime rises from the spring!"
        };
        return true;
    }

    private EatIntent QuickMeal()
    {
        if (State.CurrentScene == TinyFarmSceneIds.DungeonEntrance && TinyFarmGuild.Progress(State).Guard == 0)
        {
            foreach (var ration in new[] { TinyFarmGuild.Roll, TinyFarmGuild.Pie })
            {
                if (State.ProductCount(TinyFarmIds.Player, ration) > 0)
                {
                    return new EatIntent(ration);
                }
            }
        }
        return new EatIntent();
    }

    private string? GuildNews()
    {
        if (State.Slice?.Guild is not { } guild)
        {
            return null;
        }
        int day = TinyFarmCommerce.Today(State);
        if (guild.Alder > 0 && guild.Alder + 1 == day || guild.Oak > 0 && guild.Oak + 2 == day)
        {
            return "A batch is ready in the smoke yard. Take the east door at the Salt & Cleaver.";
        }
        if (guild.Trapped > 0 && guild.Trapped + 1 == day)
        {
            return "A pheasant in the basket! Check the eastern trap in Old Burrow.";
        }
        return null;
    }

    private JournalEntry[] GuildJournal()
    {
        var book = TinyFarmGuild.Progress(State);
        int day = TinyFarmCommerce.Today(State);
        if (State.CurrentScene == TinyFarmGuild.Yard)
        {
            return
            [
                new JournalEntry("E   Smoke and pack"),
                new JournalEntry("Alder   " + TinyFarmGuild.Rack(day, book.Alder, 1)),
                new JournalEntry("Oak   " + TinyFarmGuild.Rack(day, book.Oak, 2)),
                new JournalEntry("South   Hilda's shop")
            ];
        }
        bool living = State.Enemy(TinyFarmIds.DungeonSlime).Lifecycle == EnemyLifecycle.Alive;
        string bell = book.Slain == day ? "Resting" : "Ring for slime";
        if (living || book.SampleWaiting)
        {
            bell = living ? "Slime awake" : "Collect gel";
        }
        string trap = book.Trapped == 0 ? "Set trap" : TinyFarmGuild.Rack(day, book.Trapped, 1);
        return
        [
            new JournalEntry("NW bell   " + bell),
            new JournalEntry("SE basket   " + trap),
            new JournalEntry($"Guard   {book.Guard}   /   R   Eat"),
            new JournalEntry("E   Inspect     West   Exit")
        ];
    }
}
