using Aurelian.Audio;
using InputMan.Core;
using TinyFarm.Core;
using TinyFarm.Runtime;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public double FerryApproach { get; private set; }
    public string FerryNotice { get; private set; } = "";
    public bool FirstPeal { get; private set; }
    public bool BuyBeam { get; private set; }

    public FerryAction? LandingAction => TinyFarmFerry.Stage(State) switch
    {
        LandingStage.Ruins => FerryAction.Inspect,
        LandingStage.Beam => BuyBeam ? FerryAction.Salvage : FerryAction.Timber,
        LandingStage.Supper => FerryAction.Provision,
        LandingStage.Bell when TinyFarmFerry.Daylight(State) => FerryAction.Ring,
        LandingStage.Open when TinyFarmFerry.Visitor(State) is not null
            && State.Slice!.Ferry!.Exchanged != TinyFarmCommerce.Today(State) => FerryAction.Exchange,
        _ => null
    };

    private void FerryConversation(FerryProgress? previous)
    {
        if (previous is null || State.Slice?.Ferry is not FerryProgress ferry)
        {
            return;
        }
        if (!previous.Call && ferry.Call)
        {
            Remark = new VillageRemark(TinyFarmFestival.Nell, "Bell keeper",
                "That nick in the rim? My wedding ring. I held on till the rope broke. Two pulls, love. One to ask, one to say we'll wait.");
        }
        else if (!previous.Chart && ferry.Chart)
        {
            Remark = new VillageRemark(TinyFarmIds.Elias, "River scholar",
                "I drew the old channel in ink. The flood drew another through the reeds. Take this chart. I'll send word to the pilot.");
        }
        else if (!previous.ToldNell && ferry.ToldNell)
        {
            Remark = new VillageRemark(TinyFarmFestival.Nell, "Bell keeper",
                "Little Tavi? He had to stand on a box to reach the rope. I'll put two cups out tomorrow. One for me, one for whoever steps ashore.");
            remarkSeconds = 10;
            Status = "The Last Ferry   /   Complete. The coast road is open.   Y   Sailing times";
            return;
        }
        else
        {
            return;
        }
        remarkSeconds = 9;
        Status = "The Last Ferry   /   Y   Check the crew's notes";
    }

    private void OpenFerry()
    {
        Remark = null;
        HarbourOpen = false;
        FirstPeal = false;
        BuyBeam = State.ProductCount(TinyFarmIds.Player, TinyFarmIds.Wood) == 0;
        FerryNotice = "";
        uiFlow.Push(TinyFarmScreen.Ferry);
    }

    private void HandleFerryInput(InputFrame input)
    {
        if (HarbourOpen)
        {
            HandleHarbourInput(input);
            return;
        }
        if (TinyFarmHarbour.Unlocked(State) && input.WasPressed(GameControls.UiLeft))
        {
            ReadHarbour(HarbourButton.Open);
            return;
        }
        if (TinyFarmExchange.Enabled(State) && TinyFarmFerry.Stage(State) == LandingStage.Open
            && input.WasPressed(GameControls.UiRight))
        {
            uiFlow.Back();
            OpenAlmanac();
            return;
        }
        if (TinyFarmFerry.Stage(State) == LandingStage.Beam
            && (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight)))
        {
            BuyBeam = !BuyBeam;
            FerryNotice = "";
        }
        if (input.WasPressed(GameControls.UiConfirm) && LandingAction is FerryAction action)
        {
            ApplyFerry(action);
        }
    }

    private void ApplyFerry(FerryAction action)
    {
        if (!TinyFarmFerry.AtPier(State))
        {
            return;
        }
        if (action != LandingAction && !(TinyFarmFerry.Stage(State) == LandingStage.Beam
            && action is FerryAction.Timber or FerryAction.Salvage))
        {
            return;
        }
        if (action == FerryAction.Ring)
        {
            var id = new AudioEventId($"{FeedbackEpoch}:landing:{AudioEvents++}");
            PendingAudio.Enqueue(new AudioCue(id, TinyFarmAudioAssets.FerryBell, AudioBusId.Sfx, Volume: .78f));
            if (!FirstPeal)
            {
                FirstPeal = true;
                FerryNotice = "The sound rolls downriver. Somewhere beyond the reeds, an oar goes still.";
                return;
            }
        }

        var intent = new FerryIntent(action, TinyFarmCommerce.Today(State));
        var result = Execute(intent).Results[0];
        if (result.Status != IntentResultStatus.Accepted)
        {
            FerryNotice = result.Reason switch
            {
                IntentReason.InsufficientFunds => "Bring more coins to the landing.",
                IntentReason.InventoryFull => "Make room for two rock salt before unloading.",
                IntentReason.MissingIngredient when action == FerryAction.Timber => "Bring wood or choose the reclaimed beam.",
                IntentReason.MissingIngredient => "Bring the requested goods in your bag.",
                _ => "Check the log again before you start."
            };
        }
        else if (action == FerryAction.Ring)
        {
            uiFlow.Back();
            FerryApproach = 3;
            Status = "Two notes come back across the water. The ferry is home!   /   E   Meet the pilot";
            return;
        }
        else
        {
            FerryNotice = action switch
            {
                FerryAction.Inspect => "You lift a brass bell from the mud. Two letters on the rim read N.B.",
                FerryAction.Timber => "You wedge your beam between the piles. The crew takes the next shift.",
                FerryAction.Salvage => "The old mill beam fits. The crew sets to work.",
                FerryAction.Provision => "The crew gathers round the soup pot. Tomorrow the bell goes back up.",
                FerryAction.Exchange when intent.Day == State.Slice!.Ferry!.Opened =>
                    "First cargo aboard!  +8c   /   Tell Nell that Tavi heard her.",
                FerryAction.Exchange when TinyFarmFerry.Visitor(State) == RiverVisitor.Zora =>
                    "Flour aboard.  +7c   /   Two rock salt added to your bag.",
                _ => "Turnip aboard.  +8c"
            };
        }
        Status = FerryNotice;
    }
}
