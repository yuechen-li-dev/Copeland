using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum ContestButton { Programme, Previous, Next, Submit }

public sealed partial class TinyFarmGame
{
    private int contestIndex = -1;
    private ContestIntent? confirmedEntry;
    public int ClassIndex { get; private set; }
    public int ExhibitIndex { get; private set; }
    public bool ContestOpen => contestIndex >= 0;
    public bool ConfirmContest => confirmedEntry is not null;
    public VillageContest Contest => Definitions.Contests.Events[contestIndex];
    public bool BrowsingAwards => ClassIndex == Contest.Classes.Count;
    public ContestClass ContestCategory => Contest.Classes[ClassIndex];

    public FestivalAward[] Awards => TinyFarmContests.Album(State)
        .Where(row => row.Event == Contest.Event.Id).ToArray();

    public FestivalAward? Judged
    {
        get
        {
            if (BrowsingAwards)
            {
                return Awards.ElementAtOrDefault(ExhibitIndex);
            }
            return TinyFarmContests.Result(State, Contest.Event.Id, ContestCategory.Id, TinyFarmCommerce.Today(State));
        }
    }

    public ContestOffer[] ShowOffers => ContestCategory.Offers(State, Definitions)
        .OrderByDescending(row => row.Exhibit.Score.Points).ToArray();

    public ContestOffer? ContestSelection => BrowsingAwards || Judged is not null ? null : ShowOffers.ElementAtOrDefault(ExhibitIndex);
    public FestivalExhibit? Exhibit => Judged?.Entry ?? ContestSelection?.Exhibit;
    public int ExhibitCount => BrowsingAwards ? Awards.Length : ShowOffers.Length;

    public int WaitForShow
    {
        get
        {
            var date = Contest.Event;
            if (!date.FallsOn(TinyFarmCommerce.Today(State)) || date.Venue != State.CurrentScene)
            {
                return 0;
            }
            return Math.Max(0, date.Opens - State.Minute % 1440);
        }
    }

    public string? ContestClosed()
    {
        var date = Contest.Event;
        if (!date.Open(State))
        {
            return $"Next judging   {TinyFarmDairy.Stamp(date.Next(State))}   /   {TinyFarmCommerce.Clock(date.Opens)}";
        }
        if (date.Venue != State.CurrentScene)
        {
            return "Meet at " + Definitions.Scenes.Get(date.Venue).Name + " for judging.";
        }
        if (State.ActorScene(ContestCategory.Judge).Scene != date.Venue)
        {
            return State.Actor(ContestCategory.Judge).Name + " is on the way. Try again shortly.";
        }
        return null;
    }

    private void SelectClass(int index)
    {
        if (!ContestOpen || index < 0 || index > Contest.Classes.Count)
        {
            return;
        }
        ClassIndex = index;
        ExhibitIndex = 0;
        confirmedEntry = null;
        FairNotice = "";
    }

    private void NextProgramme()
    {
        contestIndex++;
        ConfirmEntry = false;
        confirmedEntry = null;
        FairNotice = "";
        if (contestIndex >= Definitions.Contests.Events.Count)
        {
            contestIndex = -1;
            return;
        }
        SelectClass(0);
    }

    private void HandleContestInput(InputFrame input)
    {
        bool back = input.WasPressed(GameControls.UiLeft);
        bool up = input.WasPressed(GameControls.UiUp);
        if (back || input.WasPressed(GameControls.UiRight))
        {
            int count = Contest.Classes.Count + 1;
            SelectClass((ClassIndex + count + (back ? -1 : 1)) % count);
        }
        else if (up || input.WasPressed(GameControls.UiDown))
        {
            UseContest(up ? ContestButton.Previous : ContestButton.Next);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseContest(ContestButton.Submit);
        }
    }

    private void UseContest(ContestButton button)
    {
        if (button == ContestButton.Programme)
        {
            NextProgramme();
            return;
        }
        var confirm = confirmedEntry;
        confirmedEntry = null;
        FairNotice = "";
        if (button is ContestButton.Previous or ContestButton.Next)
        {
            int count = ExhibitCount;
            if (count > 0 && (BrowsingAwards || Judged is null))
            {
                int step = button == ContestButton.Previous ? -1 : 1;
                ExhibitIndex = (ExhibitIndex + count + step) % count;
            }
            return;
        }
        if (BrowsingAwards || Judged is not null)
        {
            return;
        }
        if (WaitForShow > 0)
        {
            WaitForActivity(WaitForShow);
            return;
        }
        if (ContestClosed() is not null || ContestSelection is not { } offer)
        {
            return;
        }
        var order = new ContestIntent(Contest.Event.Id, ContestCategory.Id, TinyFarmCommerce.Today(State),
            TinyFarmContests.Album(State).Count, offer.Exhibit);
        if (confirm != order)
        {
            confirmedEntry = order;
            FairNotice = offer.Donate is null
                ? $"Enter {offer.Exhibit.Title}? Confirm once more for judging."
                : "Donate this exact item to the village? Confirm once more to enter.";
            return;
        }
        var result = Execute(order).Results[0];
        ExhibitIndex = 0;
        if (result.Status != IntentResultStatus.Accepted)
        {
            FairNotice = "The entry changed. Check your selection again.";
            return;
        }
        var award = Judged!;
        FairNotice = $"{award.Ribbon} ribbon   /   +{award.Coins}c   /   Recorded in the honours book";
        Status = FairNotice;
    }
}
