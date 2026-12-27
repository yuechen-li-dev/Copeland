using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    private DigIntent? inspectedPatch;

    public RootSite? InspectedSite => inspectedPatch?.Site;

    private bool TryHunt()
    {
        if (State.CurrentScene != TinyFarmWoodland.Wood || TinyFarmWild.OnFoot(State))
        {
            return false;
        }
        var target = TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes);
        if (target?.SceneObject?.Value == "wood-exit" || target?.ForageNode != null)
        {
            inspectedPatch = null;
            return false;
        }
        if (TinyFarmWoodland.Closed(State) is string closed)
        {
            Status = closed + " South path home.";
            return true;
        }
        if (TinyFarmWoodland.Nearby(State) is not RootSite site)
        {
            inspectedPatch = null;
            Status = "Walk to the hollow log, old oak or silver birches. E beside a mound to check it.";
            return true;
        }
        var book = TinyFarmWool.Progress(State);
        int day = TinyFarmCommerce.Today(State);
        var order = new DigIntent(site, day, book.Revision);
        if (inspectedPatch != order)
        {
            inspectedPatch = order;
            Status = TinyFarmWoodland.Clue(book, day, site) + "   /   E to dig or try another mound.";
            return true;
        }
        var result = Execute(order).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            Status = result.Reason == IntentReason.InventoryFull
                ? "Make room in the bag. You can still dig today."
                : "Check the trail again.";
            return true;
        }
        inspectedPatch = null;
        var hunt = TinyFarmWool.Progress(State).Hunt!;
        var item = TinyFarmWoodland.Finds[(int)hunt.Find];
        Status = $"{book.Find(FibreKind.Pig)!.Name} found {item.Name}   /   {item.SellPrice}c   /   South path home";
        return true;
    }

    private JournalEntry[] HuntJournal()
    {
        var book = TinyFarmWool.Progress(State);
        int day = TinyFarmCommerce.Today(State);
        var pig = book.Find(FibreKind.Pig)!;
        string scent = TinyFarmWoodland.Bloom(day) ? "Ivory weather" : "Ordinary trail";
        string hint = "Bind bristles at the wheel";
        if (book.Brush)
        {
            hint = pig.Trust >= 5 && pig.Tended == day ? "Check all three mounds" : "Tend at trust 5 for ivory";
        }
        if (book.Hunt?.Day == day)
        {
            scent = TinyFarmWoodland.Finds[(int)book.Hunt.Find].Name;
            hint = "South path home";
        }
        return
        [
            new JournalEntry($"{pig.Name}   /   Trust {pig.Trust}"),
            new JournalEntry(scent),
            new JournalEntry(hint),
            new JournalEntry($"Black {book.Hunt?.Black ?? 0}    Ivory {book.Hunt?.Ivory ?? 0}")
        ];
    }
}
