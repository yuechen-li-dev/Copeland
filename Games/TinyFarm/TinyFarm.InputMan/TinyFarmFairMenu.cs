using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum FairChoice { Deliver, Previous, Next, Display, Enter, Programme }

public sealed partial class TinyFarmGame
{
    private ItemId? fairSelection;
    public FairChoice FairFocus { get; private set; }
    public bool ConfirmEntry { get; private set; }
    public string FairNotice { get; private set; } = "";
    public ItemState? FairItem => State.Items.FirstOrDefault(item => item.Id == fairSelection);
    public bool EnteredToday => State.Slice!.Fair!.Last?.Day == TinyFarmFair.Today(State);

    public bool FairChoiceAvailable(FairChoice choice)
    {
        return choice switch
        {
            FairChoice.Deliver => !TinyFarmFair.Delivered(State),
            FairChoice.Previous or FairChoice.Next => State.Items.Count(item => item.Specimen is not null) > 1,
            FairChoice.Display => FairItem is not null,
            FairChoice.Programme => TinyFarmFestival.Playing(State),
            FairChoice.Enter => TinyFarmFair.Open(State) && !EnteredToday
                && (!TinyFarmFestival.Enabled(State) || TinyFarmFestival.InSquare(State)) && fairSelection is not null
                && fairSelection == State.Slice!.Fair!.Display,
            _ => false
        };
    }

    private ItemState[] Collection()
    {
        return State.Items.Where(item => item.Specimen is not null)
            .OrderByDescending(item => item.Specimen!.Care.Number).ToArray();
    }

    private void OpenFair()
    {
        Remark = null;
        contestIndex = -1;
        confirmedEntry = null;
        programmeSelected = false;
        fairSelection = State.Slice!.Fair!.Display ?? Collection().FirstOrDefault()?.Id;
        FairFocus = fairSelection is null ? FairChoice.Deliver : FairChoice.Display;
        if (FairChoiceAvailable(FairChoice.Enter))
        {
            FairFocus = FairChoice.Enter;
        }
        ConfirmEntry = false;
        FairNotice = "";
        if (TinyFarmFestival.Playing(State) && fairSelection is null && !EnteredToday)
        {
            ShowProgramme(CurrentActivity());
        }
        uiFlow.Push(TinyFarmScreen.Fair);
    }

    private string SelaGreeting()
    {
        FairProgress fair = State.Slice!.Fair!;
        if (!TinyFarmFair.Open(State))
        {
            ProductId next = TinyFarmMarket.Featured(TinyFarmFair.Today(State) + 1);
            return $"Sela: Tomorrow we pay extra for {Definitions.Item(next).Name.ToLowerInvariant()}. Fill the chest before nine!";
        }
        if (EnteredToday)
        {
            return $"Sela: A {fair.Last!.Ribbon.ToString().ToLowerInvariant()} ribbon! I'll tell the market what you grew.";
        }
        if (fair.Display is ItemId id)
        {
            return "Sela: " + TinyFarmFair.Sela(TinyFarmFair.Judge(Definitions, State.Item(id).Specimen!, TinyFarmFair.Today(State)));
        }
        return "Sela: My scales are ready. Press H and put a giant on the stand.";
    }

    private void HandleFairInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.Kitchen) && Definitions.Contests.Events.Count > 0)
        {
            NextProgramme();
            return;
        }
        if (ContestOpen)
        {
            HandleContestInput(input);
            return;
        }
        if (ProgrammeOpen)
        {
            HandleFestivalInput(input);
            return;
        }
        bool back = input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiUp);
        if (back || input.WasPressed(GameControls.UiRight) || input.WasPressed(GameControls.UiDown))
        {
            int count = Enum.GetValues<FairChoice>().Length;
            int step = back ? -1 : 1;
            for (int i = 0; i < count; i++)
            {
                FairFocus = (FairChoice)(((int)FairFocus + count + step) % count);
                if (FairChoiceAvailable(FairFocus))
                {
                    break;
                }
            }
            FairNotice = "";
            ConfirmEntry = false;
        }
        if (input.WasPressed(GameControls.UiConfirm))
        {
            ApplyFairAction(FairFocus);
        }
    }

    private void ApplyFairAction(FairChoice choice)
    {
        if (!FairChoiceAvailable(choice))
        {
            return;
        }
        FairFocus = choice;
        bool confirmed = ConfirmEntry;
        ConfirmEntry = false;
        FairNotice = "";
        if (choice == FairChoice.Programme)
        {
            ShowProgramme(CurrentActivity());
            return;
        }
        if (choice == FairChoice.Deliver)
        {
            VillageRequest request = TinyFarmFair.Request(State);
            ProductId product = Definitions.Crop(request.Crop).HarvestItemId;
            if (State.ProductCount(TinyFarmIds.Player, product) < VillageRequest.Quantity)
            {
                FairNotice = $"Carry {VillageRequest.Quantity} regular {request.Crop.Value} in your pockets to deliver.";
                return;
            }
            Execute(new FillRequestIntent(request.Crop));
            FairFocus = FairChoice.Display;
            FairNotice = Status;
            return;
        }
        if (FairItem is not ItemState item)
        {
            FairNotice = "Reach Farming 1, then use V to breed and grow a giant.";
            return;
        }
        bool displayed = State.Slice!.Fair!.Display == item.Id;
        if (choice is FairChoice.Previous or FairChoice.Next)
        {
            ItemState[] collection = Collection();
            int step = choice == FairChoice.Next ? 1 : -1;
            int index = Array.IndexOf(collection, item);
            fairSelection = collection[(index + collection.Length + step) % collection.Length].Id;
            return;
        }
        if (choice == FairChoice.Display)
        {
            Execute(new DisplayGiantIntent(item.Id, !displayed));
            FairNotice = Status;
            return;
        }
        if (!confirmed)
        {
            ConfirmEntry = true;
            FairNotice = $"Give {item.Name} to the village permanently? Confirm to enter or choose another action.";
            return;
        }
        Execute(new EnterFairIntent(item.Id));
        FairNotice = Status;
        fairSelection = Collection().FirstOrDefault()?.Id;
        FairFocus = fairSelection is null ? FairChoice.Deliver : FairChoice.Display;
    }
}
