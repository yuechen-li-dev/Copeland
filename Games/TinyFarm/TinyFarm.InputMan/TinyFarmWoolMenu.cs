using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum WoolButton
{
    Duck, Rabbit, Sheep, Alpaca, Pig, Pens, Wheel, Vat, Samples, Welcome, Tend, Gather, Rename,
    Protein, Grain, Balanced, Hay, SaveName, CancelName, Spin, Plant, Dye, Lift, Previous, Next, Bind
}

public sealed partial class TinyFarmGame
{
    private static readonly WoolButton[] Chores =
    [
        WoolButton.Tend, WoolButton.Gather, WoolButton.Rename, WoolButton.Protein,
        WoolButton.Grain, WoolButton.Balanced, WoolButton.Hay
    ];

    public FibreKind Pen { get; private set; }
    public WoolButton WoolPage { get; private set; }
    public WoolButton WoolFocus { get; private set; }
    public DyePlant DyeChoice { get; private set; }
    public int Swatch { get; private set; }
    public string WoolNotice { get; private set; } = "";
    public FibreAnimal? Resident => TinyFarmWool.Progress(State).Find(Pen);
    public FibreLot? Thread
    {
        get
        {
            var book = TinyFarmWool.Progress(State);
            return WoolPage switch
            {
                WoolButton.Wheel => book.Next(Pen, YarnStage.Raw),
                WoolButton.Vat => book.Bath ?? book.Next(Pen, YarnStage.Natural),
                WoolButton.Samples => book.Samples.ElementAtOrDefault(Swatch),
                _ => null
            };
        }
    }

    private string? WoolNews()
    {
        if (State.Slice?.Wool is not { } book)
        {
            return null;
        }
        int day = TinyFarmCommerce.Today(State);
        if (book.Bath is { } bath && bath.Dyed + 1 == day)
        {
            return $"Spinner's Green   /   {bath.Producer}'s {bath.Stage} yarn is ready to lift.";
        }
        var empty = book.Animals.FirstOrDefault(row => row.Rack.Count == 0 && row.Meal is not null);
        return empty is null ? null : $"Spinner's Green   /   {empty.Name} ate the last meal. Refill the rack today.";
    }

    private bool TryOpenWool()
    {
        if (State.CurrentScene != TinyFarmWool.Green || !TinyFarmWool.Enabled(State))
        {
            return false;
        }
        var target = TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes);
        if (target?.SceneObject?.Value == "wood-path")
        {
            inspectedPatch = null;
            if (TinyFarmWoodland.Closed(State) is string reason)
            {
                Status = reason;
                return true;
            }
            return false;
        }
        if (target?.SceneObject?.Value == "wool-exit")
        {
            return false;
        }
        Remark = null;
        AnimalDraft = null;
        Pen = FibreKind.Duck;
        DyeChoice = DyePlant.Radish;
        Swatch = 0;
        SelectWool(WoolButton.Pens);
        uiFlow.Push(TinyFarmScreen.Wool);
        return true;
    }

    private void SelectWool(WoolButton page)
    {
        WoolPage = page;
        WoolNotice = "";
        var bath = TinyFarmWool.Progress(State).Bath;
        if (page == WoolButton.Vat && Pen == FibreKind.Pig)
        {
            Pen = FibreKind.Duck;
        }
        if (page == WoolButton.Vat && bath is not null)
        {
            Pen = bath.Kind;
            DyeChoice = bath.Plant!.Value;
        }
        WoolFocus = page switch
        {
            WoolButton.Wheel when Pen == FibreKind.Pig => WoolButton.Bind,
            WoolButton.Wheel => WoolButton.Spin,
            WoolButton.Vat => bath is null ? WoolButton.Dye : WoolButton.Lift,
            WoolButton.Samples => WoolButton.Next,
            _ when Resident is null => WoolButton.Welcome,
            _ when Resident.Ready && Resident.Tended == TinyFarmCommerce.Today(State) => WoolButton.Gather,
            _ => WoolButton.Tend
        };
    }

    private void HandleWoolInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.Kitchen))
        {
            SelectWool(WoolButton.Pens + (WoolPage - WoolButton.Pens + 1) % 4);
        }
        else if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int step = input.WasPressed(GameControls.UiLeft) ? -1 : 1;
            int count = WoolPage == WoolButton.Vat ? (int)FibreKind.Pig : Enum.GetValues<FibreKind>().Length;
            UseWool(WoolButton.Duck + ((int)Pen + step + count) % count);
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            if (WoolPage == WoolButton.Pens && Resident is not null)
            {
                int index = Array.IndexOf(Chores, WoolFocus);
                int count = Pen is FibreKind.Pig or FibreKind.Duck ? Chores.Length - 1 : Chores.Length;
                WoolFocus = Chores[(index + step + count) % count];
                WoolNotice = "";
            }
            else if (WoolPage is WoolButton.Vat or WoolButton.Samples)
            {
                UseWool(step > 0 ? WoolButton.Next : WoolButton.Previous);
            }
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseWool(WoolFocus);
        }
    }

    public WoolIntent WoolOrder(WoolButton button)
    {
        var book = TinyFarmWool.Progress(State);
        var action = button switch
        {
            WoolButton.Welcome => WoolAction.Welcome,
            WoolButton.Tend => WoolAction.Tend,
            WoolButton.Gather => WoolAction.Gather,
            WoolButton.SaveName => WoolAction.Name,
            WoolButton.Spin => WoolAction.Spin,
            WoolButton.Bind => WoolAction.Bind,
            WoolButton.Dye => WoolAction.Dye,
            WoolButton.Lift => WoolAction.Lift,
            _ => WoolAction.Feed
        };
        var feed = action == WoolAction.Feed ? (WoolFeed)(button - WoolButton.Protein) : WoolFeed.Protein;
        return new WoolIntent(action, Pen, TinyFarmCommerce.Today(State), book.Revision, feed, DyeChoice,
            AnimalDraft?.Trim(), Thread?.Number ?? 0);
    }

    private void UseWool(WoolButton button)
    {
        var book = TinyFarmWool.Progress(State);
        WoolNotice = "";
        if (NamingAnimal)
        {
            if (button == WoolButton.CancelName)
            {
                AnimalDraft = null;
                return;
            }
            if (button != WoolButton.SaveName)
            {
                return;
            }
        }
        else if (button is >= WoolButton.Pens and <= WoolButton.Samples)
        {
            SelectWool(button);
            return;
        }
        else if (button is >= WoolButton.Duck and <= WoolButton.Pig)
        {
            Pen = (FibreKind)(int)button;
            SelectWool(WoolPage);
            return;
        }
        else if (button is WoolButton.Next or WoolButton.Previous or WoolButton.Plant)
        {
            int step = button == WoolButton.Previous ? -1 : 1;
            if (WoolPage == WoolButton.Samples && book.Samples.Count > 0)
            {
                Swatch = (Swatch + step + book.Samples.Count) % book.Samples.Count;
            }
            if (WoolPage == WoolButton.Vat && book.Bath is null)
            {
                DyeChoice = (DyePlant)(((int)DyeChoice + step + 4) % 4);
            }
            return;
        }
        else if (button == WoolButton.Rename && Resident is not null)
        {
            AnimalDraft = "";
            return;
        }
        var order = WoolOrder(button);
        if (TinyFarmWool.Blocked(State, order) is string reason)
        {
            WoolNotice = reason;
            return;
        }
        var result = Execute(order).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            WoolNotice = result.Reason switch
            {
                IntentReason.InventoryFull => "Make room in your bag. Nothing was lost.",
                IntentReason.InsufficientFunds => "Ship goods in the farm chest to earn the adoption fee.",
                _ => "Check the flock again."
            };
            return;
        }
        AnimalDraft = null;
        Swatch = 0;
        SelectWool(WoolPage);
        var animal = Resident!;
        if (order.Action == WoolAction.Feed)
        {
            WoolFocus = button;
        }
        WoolNotice = order.Action switch
        {
            WoolAction.Welcome => $"{animal.Name} is home with eight meals. Tend once each day to build trust.",
            WoolAction.Name => $"A new name tag for {animal.Name}.",
            WoolAction.Tend when Pen is FibreKind.Sheep or FibreKind.Alpaca && TinyFarmCalendar.Rains(order.Day) =>
                $"{animal.Name} is dry under the eaves. A full fleece can be shorn now.",
            WoolAction.Tend when Pen == FibreKind.Pig =>
                $"{animal.Name} nudges your boot. Collect bristles here or take the east trail together.",
            WoolAction.Tend => $"{animal.Name} settles in beside you. Tend on collection day at trust 3 for soft fibre.",
            WoolAction.Gather when Pen == FibreKind.Pig => "Bristles in your bag. Bind a brush at the wheel or ship them.",
            WoolAction.Bind => "Truffle brush packed. Tend at trust 5 on the first clear day after rain or snow.",
            WoolAction.Gather => $"{animal.Profile.Fibre} x{result.Events[0].Amount} in the bag. X opens the spinning wheel.",
            WoolAction.Feed => $"One {order.Feed} meal added for {animal.Name}.",
            WoolAction.Spin => "Natural yarn wound. Ship it now or press X to visit the dye bath.",
            WoolAction.Dye => $"Lift the skein on {TinyFarmCalendar.Date(order.Day + 1)}. The colour will keep.",
            _ => $"{book.Bath!.Stage} yarn in your bag. A swatch went into the sample book."
        };
        Status = WoolNotice;
    }
}
