using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum JournalProgress
{
    Note,
    Needed,
    Packed,
    Done
}

public readonly record struct JournalEntry(string Text, JournalProgress Progress = JournalProgress.Note)
{
    public override string ToString() => Progress switch
    {
        JournalProgress.Needed => "[  ] " + Text,
        JournalProgress.Packed => "[queued] " + Text,
        JournalProgress.Done => "[done] " + Text,
        _ => Text
    };
}

public sealed partial class TinyFarmGame
{
    public string JournalTitle
    {
        get
        {
            if (TinyFarmSpring.IsRestored(State))
            {
                return "SPRING RESTORED";
            }
            if (TinyFarmSpring.IsActive(State))
            {
                return "REOPEN THE SPRING";
            }
            return TinyFarmSupper.IsRequested(State) ? "SUPPER WITH MARA" : "THE SLEEPING SPRING";
        }
    }

    public string[] Objectives() => JournalEntries().Select(entry => entry.ToString()).ToArray();

    /// <summary>Project the journal from the saved world. Deposits remain reversible until pickup.</summary>
    public JournalEntry[] JournalEntries()
    {
        if (State.Version >= TinyFarmState.EconomySaveVersion && TinyFarmSpring.IsRestored(State)
            && State.CurrentScene == TinyFarmSceneIds.Farm)
        {
            int pickup = TinyFarmMarket.NextPickup(State);
            int next = TinyFarmMarket.NextWeek(pickup);
            ItemDefinition featured = Definitions.Item(TinyFarmMarket.Featured(pickup));
            ItemDefinition upcoming = Definitions.Item(TinyFarmMarket.Featured(next));
            return
            [
                new JournalEntry(State.Slice?.Fields?.Irrigation switch
                {
                    0 => "F  Add a channel for 24c",
                    1 => "F  Add a wheel for 48c",
                    2 => "F  Add a reservoir for 80c",
                    3 => "All beds are spring fed.",
                    _ => "The two fence beds stay wet."
                }),
                new JournalEntry($"09:00  /  {featured.Name} {TinyFarmMarket.Price(featured, pickup)}c each"),
                new JournalEntry($"{TinyFarmCalendar.Date(next)}  /  {upcoming.Name} {TinyFarmMarket.Price(upcoming, next)}c each")
            ];
        }
        if (State.Slice is not TinyFarmSliceState slice || TinyFarmSpring.IsRestored(State))
        {
            return [];
        }
        if (TinyFarmSpring.IsActive(State))
        {
            return SpringObjectives();
        }
        if (TinyFarmSupper.IsRequested(State))
        {
            return
            [
                TaskEntry(TinyFarmSupper.SeedPlanted(State), "Plant a seed / 1 + K"),
                TaskEntry(TinyFarmSupper.HasCookedMushrooms(State), "Saute river mushrooms at home"),
                TaskEntry(TinyFarmSupper.HasMint(State), "Pick wild mint by the river"),
                TaskEntry(TinyFarmSupper.BurrowCleared(State), "Clear Old Burrow"),
                TaskEntry(false, "Bring supper to Mara / E"),
            ];
        }
        if (TinyFarmSupper.CanRequest(State, Definitions))
        {
            return [new JournalEntry("Talk to Mara by the garden / E")];
        }
        if (slice.LoopComplete)
        {
            return [];
        }
        bool tended = slice.OwnHarvest || State.FarmPlots.Any(plot =>
            plot.Plants().Any(plant => plant.PlantedByPlayer && (plot.WateredToday || plant.GrowthStage > 0)));
        string kitchen = State.Version >= TinyFarmState.CraftingSaveVersion
            ? "Cook turnip + water at home"
            : "Cook turnip broth at home";
        return
        [
            TaskEntry(slice.CookedBroth, kitchen),
            TaskEntry(slice.Defeats > 0, "Go east to clear Old Burrow"),
            TaskEntry(slice.ReturnedHome, "Return to the garden"),
            TaskEntry(tended, "Plant / 1 + K, then water / E"),
            TaskEntry(slice.OwnHarvest, "Sleep and harvest your crop"),
        ];
    }

    private static JournalEntry TaskEntry(bool done, string text)
    {
        return new JournalEntry(text, done ? JournalProgress.Done : JournalProgress.Needed);
    }

    private JournalEntry[] SpringObjectives()
    {
        var lines = new List<JournalEntry> { new("Ship one of each by 09:00.") };
        foreach (TinyFarmSpringDelivery delivery in TinyFarmSpring.Deliveries)
        {
            JournalProgress progress = JournalProgress.Needed;
            if (State.Facts.Contains(delivery.Fact))
            {
                progress = JournalProgress.Done;
            }
            else if (delivery.IsQueued(State))
            {
                progress = JournalProgress.Packed;
            }
            lines.Add(new JournalEntry(delivery.Name, progress));
        }
        lines.Add(new JournalEntry($"Repair for {TinyFarmSpring.RepairCost} coins to water the two fence beds."));
        lines.Add(new JournalEntry(SpringHint()));
        return lines.ToArray();
    }

    private string SpringHint()
    {
        if (TinyFarmSpring.DeliveredAll(State))
        {
            return State.Actor(TinyFarmIds.Player).Money >= TinyFarmSpring.RepairCost
                ? "Ready! Choose Repair."
                : "Ship extra crops for coins.";
        }
        if (State.FarmPlots.Any(plot => !plot.WateredToday
            && plot.Plants().Any(plant => plant.GrowthStage < Definitions.Crop(plant.Crop).RequiredGrowth)))
        {
            return "Water dry seedlings before bed.";
        }
        if (TinyFarmSpring.Deliveries.All(delivery => State.Facts.Contains(delivery.Fact) || delivery.IsQueued(State)))
        {
            return "Packed! Sleep or wait for pickup.";
        }
        return "Mushrooms regrow each morning.";
    }
}
