using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    private TablePartner[] neighbours = [];
    private Serving[] tray = [];
    private int firstSeat;
    private int secondSeat;
    private int circleIndex;
    private int memoryIndex;
    public Familiarity? SharedTaste => TinyFarmCircle.Book(State, Coauthor.Guest).Tried
        .Reverse().ElementAtOrDefault(memoryIndex);

    public CellarButton CircleTab { get; private set; }
    public Gathering? Party => CircleTab == CellarButton.History
        ? TinyFarmCircle.Progress(State).History.ElementAtOrDefault(circleIndex) : null;
    public TablePartner Coauthor => neighbours[circleIndex];
    public ActorId FirstGuest => Party?.Left.Guest ?? neighbours[firstSeat].Guest;
    public ActorId SecondGuest => Party?.Right.Guest ?? neighbours[secondSeat].Guest;
    public Serving? SelectionSample => CircleTab == CellarButton.Serve ? tray.ElementAtOrDefault(circleIndex) : Party?.Sample;
    public int CircleIndex => circleIndex;
    public int CircleCount => CircleTab switch
    {
        CellarButton.Serve => tray.Length,
        CellarButton.History => TinyFarmCircle.Progress(State).History.Count,
        _ => neighbours.Length
    };

    private void OpenCircle()
    {
        neighbours = TinyFarmCircle.Partners.Where(row => TinyFarmFriendships.IsResident(State, row.Guest)).ToArray();
        if (neighbours.Length < 2)
        {
            return;
        }
        BookPage = CellarPage.Circle;
        firstSeat = 0;
        secondSeat = 1;
        SelectCircle(CellarButton.Serve);
    }

    private void SelectCircle(CellarButton tab)
    {
        tray = TinyFarmCircle.Tray(State);
        circleIndex = 0;
        memoryIndex = 0;
        CircleTab = tab;
        CellarNotice = "";
    }

    public string? PartyBlock()
    {
        if (TinyFarmCircle.HostedToday(State))
        {
            return "One sitting a day. Read the evening's notes in History.";
        }
        if (SelectionSample is not { } sample)
        {
            return "Bring a pickle, juice, joint recipe or bottle from your bag.";
        }
        if (sample.Lot > 0 && (TinyFarmCircle.Dry(FirstGuest) || TinyFarmCircle.Dry(SecondGuest)))
        {
            return "This pair needs an alcohol-free choice. Try a juice or jar.";
        }
        return TinyFarmCircle.Closed(State);
    }

    public string? KitchenBlock()
    {
        var book = TinyFarmCircle.Book(State, Coauthor.Guest);
        if (!TinyFarmCircle.CanCook(book))
        {
            return "Share two different tastes. Host at least one at the tavern.";
        }
        bool atHome = State.CurrentScene == TinyFarmSceneIds.Residence && book.Cooked > 0;
        if (!atHome && TinyFarmCircle.Closed(State) is { } reason)
        {
            return reason;
        }
        if (Coauthor.Ingredients.Any(item => State.ProductCount(TinyFarmIds.Player, item.Product) < item.Count))
        {
            return "Bring both ingredients in your bag.";
        }
        return null;
    }

    private void HandleCircleInput(InputFrame input)
    {
        if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            int step = input.WasPressed(GameControls.UiUp) ? -1 : 1;
            SelectCircle(CellarButton.Serve + (CircleTab - CellarButton.Serve + step + 4) % 4);
        }
        else if (input.WasPressed(GameControls.UiLeft) || input.WasPressed(GameControls.UiRight))
        {
            UseCircle(input.WasPressed(GameControls.UiLeft) ? CellarButton.Previous : CellarButton.Next);
        }
        else if (input.WasPressed(GameControls.Kitchen) || input.WasPressed(GameControls.BrewStyle))
        {
            UseCircle(input.WasPressed(GameControls.Kitchen) ? CellarButton.FirstSeat : CellarButton.SecondSeat);
        }
        else if (input.WasPressed(GameControls.UiConfirm))
        {
            UseCircle(CellarButton.Primary);
        }
    }

    private void UseCircle(CellarButton button)
    {
        CellarNotice = "";
        if (button is >= CellarButton.Serve and <= CellarButton.Together)
        {
            SelectCircle(button);
            return;
        }
        if (button is CellarButton.Next or CellarButton.Previous)
        {
            int count = Math.Max(1, CircleCount);
            int step = button == CellarButton.Next ? 1 : -1;
            circleIndex = (circleIndex + count + step) % count;
            memoryIndex = 0;
            return;
        }
        if (CircleTab == CellarButton.Palates && button is CellarButton.FirstSeat or CellarButton.SecondSeat)
        {
            int count = Math.Max(1, TinyFarmCircle.Book(State, Coauthor.Guest).Tried.Count);
            int delta = button == CellarButton.FirstSeat ? -1 : 1;
            memoryIndex = (memoryIndex + count + delta) % count;
            return;
        }
        if (CircleTab == CellarButton.Serve && button is CellarButton.FirstSeat or CellarButton.SecondSeat)
        {
            if (button == CellarButton.FirstSeat)
            {
                firstSeat = NextSeat(firstSeat, secondSeat);
            }
            else
            {
                secondSeat = NextSeat(secondSeat, firstSeat);
            }
            return;
        }
        if (button != CellarButton.Primary)
        {
            return;
        }
        int day = TinyFarmCommerce.Today(State);
        var book = TinyFarmCircle.Progress(State);
        if (CircleTab == CellarButton.Serve && PartyBlock() is null && SelectionSample is { } sample)
        {
            var intent = new HostTastingIntent(day, book.Revision, FirstGuest, SecondGuest, sample.Product,
                sample.Lot, TinyFarmVault.Progress(State).Revision);
            if (Execute(intent).Results[0].Status == IntentResultStatus.Accepted)
            {
                SelectCircle(CellarButton.History);
                CellarNotice = "Tasting saved. Check Neighbours for changing tastes and Cook together for new ideas.";
            }
        }
        else if (CircleTab == CellarButton.Together && KitchenBlock() is null)
        {
            bool first = TinyFarmCircle.Book(State, Coauthor.Guest).Cooked == 0;
            var action = new CookTogetherIntent(day, book.Revision, Coauthor.Guest);
            var result = Execute(action).Results[0];
            if (result.Status == IntentResultStatus.Accepted)
            {
                CellarNotice = Coauthor.Dish.Name + " in your bag.";
                if (first)
                {
                    CellarNotice += " The recipe is yours. Use this page at home to make it again.";
                }
            }
            else
            {
                CellarNotice = "Make room in your bag. Both ingredients are safe.";
            }
        }
        else if (CircleTab == CellarButton.Palates)
        {
            CircleTab = CellarButton.Together;
        }
        else if (CircleTab == CellarButton.History)
        {
            SelectCircle(CellarButton.Serve);
        }
        if (CellarNotice.Length > 0)
        {
            Status = CellarNotice;
        }
    }

    private int NextSeat(int current, int other)
    {
        int next = (current + 1) % neighbours.Length;
        return next == other ? (next + 1) % neighbours.Length : next;
    }

    public string? TasteReply(ActorId id)
    {
        var keepsake = TinyFarmCircle.Book(State, id).Gift;
        if (keepsake is null || keepsake.Day != TinyFarmFriendships.Get(State, id).OfferDay)
        {
            return null;
        }
        var partner = TinyFarmCircle.Partner(id);
        string line = Voice(partner, keepsake.Reaction);
        if (partner.Dish.Id == keepsake.Sample.Product)
        {
            return "You kept the recipe! I can tell which part was your idea. That's the bit I saved for last.";
        }
        return line;
    }

    public static string FamiliarVoice(TablePartner partner, GiftTaste taste)
    {
        if (taste == GiftTaste.Accepts)
        {
            return "That part I flinched at the first time? I was waiting for it today.";
        }
        return partner.Guest.Value switch
        {
            "mara" => "I put out two cups this morning. I hoped you'd bring it again.",
            "ada" => "I could pick it out blind now. Even with the wheel going.",
            "bram" => "I've been saving the heel of the loaf for just this.",
            "nell" => "I thought of this on the stairs. I missed a whole chime.",
            "elias" => "Look, I gave it a mark of its own in the margin.",
            "sela" => "I've started keeping a little room in my lunch basket.",
            "hilda" => "I brought a second spoon this time. My brother can wait his turn.",
            "iona" => "There it is. I knew it as soon as you opened the door.",
            _ => "I kept thinking about this on the crossing. Pass it here."
        };
    }

    public static string Voice(TablePartner partner, GiftTaste taste) => taste switch
    {
        GiftTaste.Loves => partner.Delight,
        GiftTaste.Dislikes => partner.Doubt,
        GiftTaste.Likes => "Leave a little for me. I want to try that again.",
        _ => "Give me a minute. It changes as I taste it."
    };
}
