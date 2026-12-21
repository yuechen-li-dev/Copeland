using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum HarbourButton { Open, Ferry, Letters, Visitors, Charter, Growers, Merchants, Cooks, Primary }

public sealed partial class TinyFarmGame
{
    public bool HarbourOpen { get; private set; }
    public bool ConfirmCharter { get; private set; }
    public HarbourButton HarbourPage { get; private set; }
    public HarbourRoute SelectedRoute { get; private set; }
    public string HarbourNotice { get; private set; } = "";

    public int NextPassenger(HarbourRoute route)
    {
        int day = TinyFarmFerry.NextVisit(State);
        int offset = ((int)route - (int)TinyFarmHarbour.Passenger(State, day) + 3) % 3;
        return day + offset * TinyFarmFerry.Interval;
    }

    private void HandleHarbourInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            int step = input.WasPressed(GameControls.UiLeft) ? 2 : 1;
            int index = HarbourPage - HarbourButton.Letters;
            ReadHarbour(HarbourButton.Letters + (index + step) % 3);
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiUp) ? 2 : 1;
            ReadHarbour(HarbourButton.Growers + ((int)SelectedRoute + step) % 3);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            ReadHarbour(HarbourButton.Primary);
        }
    }

    private void ReadHarbour(HarbourButton button)
    {
        if (!TinyFarmHarbour.Unlocked(State) || !HarbourOpen && button != HarbourButton.Open)
        {
            return;
        }
        var log = TinyFarmHarbour.Progress(State);
        if (button == HarbourButton.Primary)
        {
            ApplyHarbour(log);
            return;
        }

        ConfirmCharter = false;
        HarbourNotice = "";
        switch (button)
        {
            case HarbourButton.Ferry:
                HarbourOpen = false;
                return;
            case HarbourButton.Open:
            case HarbourButton.Letters:
                HarbourOpen = true;
                HarbourPage = HarbourButton.Letters;
                SelectedRoute = log.Order?.Route ?? log.Charter ?? HarbourRoute.Growers;
                if (State.Slice?.Harbour?.Order is not null && log.Order is null)
                {
                    HarbourNotice = "The last order expired. No goods or coins were lost. Choose a fresh letter.";
                }
                return;
            case HarbourButton.Visitors:
                HarbourPage = button;
                SelectedRoute = TinyFarmHarbour.Passenger(State, TinyFarmFerry.NextVisit(State));
                return;
            case HarbourButton.Charter:
                HarbourPage = button;
                SelectedRoute = log.Charter ?? HarbourRoute.Growers;
                return;
            default:
                if (HarbourPage == HarbourButton.Letters && log.Order is not null
                    || HarbourPage == HarbourButton.Charter && log.Charter is not null)
                {
                    return;
                }
                SelectedRoute = (HarbourRoute)(button - HarbourButton.Growers);
                break;
        }
    }

    private void ApplyHarbour(HarbourProgress log)
    {
        var partner = TinyFarmHarbour.Partner(SelectedRoute);
        int day = TinyFarmCommerce.Today(State);
        HarbourAction action;
        if (HarbourPage == HarbourButton.Charter)
        {
            if (!TinyFarmHarbour.CanCharter(log) || !TinyFarmFerry.AtPier(State) || !TinyFarmFerry.Daylight(State))
            {
                return;
            }
            if (!ConfirmCharter)
            {
                ConfirmCharter = true;
                HarbourNotice = "Permanent choice. Confirm again to sign, or select another page to cancel.";
                return;
            }
            action = HarbourAction.Charter;
        }
        else if (HarbourPage == HarbourButton.Visitors)
        {
            action = HarbourAction.Barter;
        }
        else
        {
            action = log.Order switch
            {
                null => HarbourAction.Sign,
                { Sent: 0 } => HarbourAction.Dispatch,
                _ => HarbourAction.Collect
            };
        }
        var result = Execute(new HarbourIntent(action, SelectedRoute, day)).Results[0];
        ConfirmCharter = false;
        if (result.Status != IntentResultStatus.Accepted)
        {
            HarbourNotice = result.Reason switch
            {
                IntentReason.InventoryFull => "Make room in your bag. The parcel will wait.",
                IntentReason.InsufficientFunds => "Bring enough coins for the passage fee.",
                IntentReason.MissingIngredient => "Bring the goods in your bag.",
                IntentReason.WrongLocation => "Visit the pier at Willow Landing.",
                _ => "Check the tide and the passenger list before trading."
            };
            return;
        }
        HarbourNotice = action switch
        {
            HarbourAction.Sign => "Order signed. Deliver at the pier by the last sailing shown.",
            HarbourAction.Dispatch => "Cargo aboard. The reply comes back on the next boat.",
            HarbourAction.Collect when log.Completed == 1 =>
                $"+{result.Events[0].Amount}c and {partner.Goods}. Nima sent greenhouse plans! Press O on the farm.",
            HarbourAction.Collect => $"+{result.Events[0].Amount}c and {partner.Goods} received. {partner.Use}",
            HarbourAction.Barter => $"{partner.Goods} received. {partner.Use}",
            _ => $"{partner.Charter} signed. The new stall is open on the riverbank."
        };
        if (action == HarbourAction.Collect && log.Charter is null)
        {
            HarbourPage = HarbourButton.Charter;
        }
        Status = HarbourNotice;
    }
}
