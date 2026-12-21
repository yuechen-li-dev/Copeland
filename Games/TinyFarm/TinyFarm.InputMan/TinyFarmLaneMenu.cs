using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum LaneButton { Orchard, Harbour, First, Second, Review, Confirm, Cancel, Collect }

public sealed partial class TinyFarmGame
{
    public LaneHouse SelectedHouse { get; private set; } = TinyFarmLane.Orchard;
    public LaneProject Project { get; private set; }
    public Restoration? Restoration => TinyFarmLane.Work(State, SelectedHouse);
    public bool ConfirmProject { get; private set; }
    public string LaneNotice { get; private set; } = "";

    private void OpenLane()
    {
        Remark = null;
        bool harbour = State.CurrentScene == TinyFarmLane.Harbour.Home
            || State.CurrentScene == TinyFarmSceneIds.Town && State.ActorScene(TinyFarmIds.Player).Position.X >= 28;
        SelectHouse(harbour ? TinyFarmLane.Harbour : TinyFarmLane.Orchard);
        uiFlow.Push(TinyFarmScreen.Lane);
    }

    private void SelectHouse(LaneHouse house)
    {
        SelectedHouse = house;
        Project = Restoration?.Project ?? house.First;
        CancelProject();
    }

    private void CancelProject()
    {
        ConfirmProject = false;
        LaneNotice = "";
    }

    public string? LaneBlock()
    {
        if (State.CurrentScene != TinyFarmSceneIds.Town)
        {
            return "Visit Willowmere to take part.";
        }
        if (Restoration is not null)
        {
            if (!TinyFarmLane.MovedIn(State, SelectedHouse))
            {
                return "The carpenters are at work.";
            }
            if (Project != LaneProject.Glasshouse)
            {
                return "Open for the whole village.";
            }
            return State.Slice!.Lane!.PacketDay == TinyFarmCommerce.Today(State) ? "Collected. Another packet tomorrow." : null;
        }
        if (State.Actor(TinyFarmIds.Player).Money < SelectedHouse.Price)
        {
            return "You need more coins.";
        }
        if (State.ProductCount(TinyFarmIds.Player, SelectedHouse.Supply) < SelectedHouse.Quantity)
        {
            return "Bring the supplies in your bag.";
        }
        return null;
    }

    private void HandleLaneInput(InputFrame input)
    {
        if (!ConfirmProject)
        {
            if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
            {
                SelectHouse(SelectedHouse == TinyFarmLane.Orchard ? TinyFarmLane.Harbour : TinyFarmLane.Orchard);
            }
            if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
            {
                ApplyLane(Project == SelectedHouse.First ? LaneButton.Second : LaneButton.First);
            }
        }
        if (input.WasPressed(GameControls.UiConfirm))
        {
            if (Restoration is not null)
            {
                ApplyLane(LaneButton.Collect);
                return;
            }
            ApplyLane(ConfirmProject ? LaneButton.Confirm : LaneButton.Review);
        }
    }

    private void ApplyLane(LaneButton button)
    {
        if (button == LaneButton.Cancel)
        {
            CancelProject();
            return;
        }
        if (ConfirmProject && button != LaneButton.Confirm)
        {
            return;
        }
        if (button is LaneButton.Orchard or LaneButton.Harbour)
        {
            SelectHouse(button == LaneButton.Orchard ? TinyFarmLane.Orchard : TinyFarmLane.Harbour);
            return;
        }
        if (button is LaneButton.First or LaneButton.Second && Restoration is null)
        {
            Project = button == LaneButton.First ? SelectedHouse.First : SelectedHouse.Second;
            LaneNotice = "";
            return;
        }
        if (LaneBlock() is string blocked)
        {
            LaneNotice = blocked;
            return;
        }
        int day = TinyFarmCommerce.Today(State);
        if (button == LaneButton.Collect && Restoration is not null)
        {
            var packet = TinyFarmLane.Packet(State, Definitions);
            var result = Execute(new CollectPacketIntent(day)).Results[0];
            LaneNotice = result.Status == IntentResultStatus.Accepted
                ? $"{Definitions.Item(packet).Name} added to your bag. Come back tomorrow." : "Make room in your bag first.";
        }
        else if (button == LaneButton.Review && Restoration is null)
        {
            ConfirmProject = true;
            LaneNotice = "";
            return;
        }
        else if (button == LaneButton.Confirm && ConfirmProject)
        {
            ConfirmProject = false;
            var result = Execute(new RestoreCottageIntent(Project, day)).Results[0];
            LaneNotice = result.Status == IntentResultStatus.Accepted
                ? $"Work started. {SelectedHouse.Name} arrives on {TinyFarmCalendar.Date(Restoration!.Opens)}."
                : "This plan is no longer available.";
        }
        Status = LaneNotice;
    }
}
