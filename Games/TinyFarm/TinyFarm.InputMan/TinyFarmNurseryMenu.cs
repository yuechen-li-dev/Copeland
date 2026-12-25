using InputMan.Core;
using TinyFarm.Core;
using static TinyFarm.Core.TinyFarmNursery;

namespace TinyFarm.InputMan;

public enum FamilyButton { Previous, Next, Nursery, Register, Pedigree, Briar, Brook, Foster, Confirm, Visit }

public sealed partial class TinyFarmGame
{
    public int FamilyIndex { get; private set; }
    public Match Partner { get; private set; }
    public FamilyMember[] FamilyTree { get; private set; } = [];
    public bool TreeOpen => FamilyTree.Length > 0;
    public int TreeStart => Math.Clamp(FamilyIndex - 2, 0, Math.Max(0, FamilyTree.Length - 4));
    public bool RegisterOpen { get; private set; }
    public bool ConfirmFamily { get; private set; }
    public string FamilyNotice { get; private set; } = "";
    public int VisitingElder { get; private set; } = -1;
    public Resident FamilyAnimal => Residents(State)[FamilyIndex];

    public NurseryIntent FamilyOrder()
    {
        var animal = FamilyAnimal;
        var book = Book(State);
        var action = book.Pending is null ? NurseryAction.Reserve : NurseryAction.Welcome;
        return new NurseryIntent(action, animal.Home, Partner, TinyFarmCommerce.Today(State), Revision(book), animal.HomeDay);
    }

    private bool TryOpenNursery()
    {
        if (State.CurrentScene != Common)
        {
            return false;
        }
        var target = TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes);
        if (target?.SceneObject?.Value == "common-exit")
        {
            return false;
        }
        var book = Book(State);
        FamilyTree = [];
        RegisterOpen = false;
        ConfirmFamily = false;
        FamilyNotice = "";
        FamilyIndex = 0;
        Partner = Match.Briar;
        if (book.Pending is { } pair)
        {
            FamilyIndex = Array.FindIndex(Residents(State), row => row.Home == pair.Home);
            Partner = pair.Mate;
        }
        uiFlow.Push(TinyFarmScreen.Nursery);
        return true;
    }

    private void HandleNurseryInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.Kitchen))
        {
            var page = FamilyButton.Pedigree;
            if (RegisterOpen)
            {
                page = FamilyButton.Nursery;
            }
            else if (TreeOpen)
            {
                page = FamilyButton.Register;
            }
            UseFamily(page);
        }
        else if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            UseFamily(input.WasPressed(GameControls.UiLeft) ? FamilyButton.Previous : FamilyButton.Next);
        }
        else if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int delta = input.WasPressed(GameControls.UiUp) ? 2 : 1;
            UseFamily(FamilyButton.Briar + ((int)Partner + delta) % 3);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseFamily(RegisterOpen || TreeOpen ? FamilyButton.Visit : FamilyButton.Confirm);
        }
    }

    private void UseFamily(FamilyButton button)
    {
        var book = Book(State);
        bool confirm = ConfirmFamily;
        ConfirmFamily = false;
        FamilyNotice = "";
        if (button is FamilyButton.Register or FamilyButton.Nursery)
        {
            var home = SelectedRelative()?.Home;
            FamilyTree = [];
            RegisterOpen = button == FamilyButton.Register;
            if (RegisterOpen)
            {
                FamilyIndex = Math.Max(0, book.Retired.Count - 1);
            }
            else
            {
                var selection = book.Pending?.Home ?? home;
                FamilyIndex = Math.Max(0, Array.FindIndex(Residents(State), row => row.Home == selection));
            }
        }
        else if (button == FamilyButton.Pedigree && SelectedRelative() is { } focus)
        {
            RegisterOpen = false;
            FamilyTree = Pedigree(State, focus);
            FamilyIndex = Array.FindIndex(FamilyTree, row => row.Animal.HomeDay == focus.HomeDay);
        }
        else if (button is FamilyButton.Previous or FamilyButton.Next)
        {
            int count = RegisterOpen ? book.Retired.Count : Residents(State).Length;
            if (TreeOpen)
            {
                count = FamilyTree.Length;
            }
            if (count > 0)
            {
                int step = button == FamilyButton.Previous ? -1 : 1;
                FamilyIndex = (FamilyIndex + step + count) % count;
            }
        }
        else if (RegisterOpen || TreeOpen)
        {
            int archive = TreeOpen ? FamilyTree[FamilyIndex].ArchiveIndex : FamilyIndex;
            if (button == FamilyButton.Visit && archive >= 0 && archive < book.Retired.Count)
            {
                VisitingElder = archive;
                var elder = book.Retired[VisitingElder].Animal;
                Status = $"{elder.Name} comes to the willow for a scratch.   /   {elder.Trust} trust   /   {elder.Output} produced";
                uiFlow.Back();
            }
        }
        else if (button is >= FamilyButton.Briar and <= FamilyButton.Foster && book.Pending is null)
        {
            Partner = (Match)(button - FamilyButton.Briar);
        }
        else if (button == FamilyButton.Confirm && (book.Pending is null || book.Pending.Home == FamilyAnimal.Home))
        {
            var order = FamilyOrder();
            if (Blocked(State, order) is string reason)
            {
                FamilyNotice = reason;
                return;
            }
            if (!confirm)
            {
                ConfirmFamily = true;
                return;
            }
            if (Execute(order).Results[0].Status != IntentResultStatus.Accepted)
            {
                FamilyNotice = "The register changed. Please check the family again.";
                return;
            }
            var updated = Book(State);
            if (updated.Pending is { } pair)
            {
                FamilyNotice = $"Reserved for {TinyFarmCalendar.Date(Due(pair))}. The youngster can wait here as long as needed.";
            }
            else
            {
                VisitingElder = updated.Retired.Count - 1;
                RegisterOpen = true;
                FamilyIndex = VisitingElder;
                FamilyNotice = $"{updated.Retired[VisitingElder].Young} is home. Come back to visit any time.";
            }
        }
    }

    private Resident? SelectedRelative()
    {
        if (TreeOpen)
        {
            return FamilyTree[FamilyIndex].Animal;
        }
        if (RegisterOpen)
        {
            return Book(State).Retired.ElementAtOrDefault(FamilyIndex)?.Animal;
        }
        return FamilyAnimal;
    }

    private string? NurseryNews()
    {
        if (State.Slice?.Nursery?.Pending is { } pair && Due(pair) == TinyFarmCommerce.Today(State))
        {
            return "A youngster is ready at Willow Common, northwest of the coop. Collect the parent's produce first.";
        }
        return null;
    }
}
