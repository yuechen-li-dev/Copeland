using InputMan.Core;
using TinyFarm.Core;

namespace TinyFarm.InputMan;

public enum FriendView { Profile, Basket, Reaction, Story, Ending, Notes }
public enum FriendButton { Previous, Next, Gifts, Offer, Story, First, Second, Return, Notes }

public sealed partial class TinyFarmGame
{
    private int giftIndex;
    private ProductId[] basket = [];
    public int FriendIndex { get; private set; }
    public FriendView FriendPage { get; private set; }
    public FriendButton FriendFocus { get; private set; }
    public string FriendNotice { get; private set; } = "";
    public VillageStory Story => TinyFarmStories.All[FriendIndex];
    public Friendship Bond => TinyFarmFriendships.Get(State, Story.Speaker);
    public ProductId? Gift => basket.Length > 0 ? basket[giftIndex] : null;
    public bool Visiting => TinyFarmFriendships.Nearby(State, Story.Speaker);
    public bool CanGive => Visiting && Bond.OfferDay != TinyFarmFriendships.Today(State) && Gift.HasValue;
    public bool CanRead => Bond.Choice != MemoryChoice.None
        || Visiting && Bond.Points >= TinyFarmFriendships.StoryPoints;

    private void OpenFriends()
    {
        var target = TinyFarmSpatialQueries.SelectInteractionTarget(State, TinyFarmIds.Player, Definitions.Scenes);
        ActorId? nearby = target?.Actor ?? Remark?.Speaker;
        int closest = -1;
        for (int i = 0; i < TinyFarmStories.All.Count; i++)
        {
            var id = TinyFarmStories.All[i].Speaker;
            if (!TinyFarmFriendships.Nearby(State, id))
            {
                continue;
            }
            if (closest < 0 || id == nearby)
            {
                closest = i;
            }
        }
        if (closest >= 0)
        {
            FriendIndex = closest;
        }
        else if (!TinyFarmFriendships.IsResident(State, Story.Speaker))
        {
            FriendIndex = 0;
        }
        Remark = null;
        ShowProfile();
        uiFlow.Push(TinyFarmScreen.Friends);
    }

    private void ShowProfile()
    {
        basket = State.InventoryStacks
            .Where(stack => stack.Actor == TinyFarmIds.Player && stack.Count > 0
                && TinyFarmFriendships.CanOffer(State, Definitions, stack.Product)
                && !(TinyFarmCircle.Dry(Story.Speaker) && TinyFarmVault.IsDrink(stack.Product)))
            .Select(stack => stack.Product)
            .OrderBy(item => item.Value, StringComparer.Ordinal)
            .ToArray();
        giftIndex = 0;
        FriendPage = FriendView.Profile;
        FriendNotice = "";
        FriendFocus = CanGive ? FriendButton.Gifts : FriendButton.Notes;
        if (CanRead && (Bond.Choice == MemoryChoice.None || !CanGive))
        {
            FriendFocus = FriendButton.Story;
        }
    }

    private void HandleFriendInput(InputFrame input)
    {
        bool left = input.WasPressed(GameControls.UiLeft);
        bool right = input.WasPressed(GameControls.UiRight);
        if (left || right)
        {
            ApplyFriendAction(left ? FriendButton.Previous : FriendButton.Next);
        }
        if (input.WasPressed(GameControls.UiUp) || input.WasPressed(GameControls.UiDown))
        {
            if (FriendPage == FriendView.Story && Bond.Choice == MemoryChoice.None)
            {
                FriendFocus = FriendFocus == FriendButton.First ? FriendButton.Second : FriendButton.First;
            }
            else if (FriendPage == FriendView.Profile)
            {
                var options = new List<FriendButton> { FriendButton.Notes };
                if (CanGive)
                {
                    options.Add(FriendButton.Gifts);
                }
                if (CanRead)
                {
                    options.Add(FriendButton.Story);
                }
                int delta = input.WasPressed(GameControls.UiUp) ? -1 : 1;
                int index = options.IndexOf(FriendFocus);
                FriendFocus = options[(index + delta + options.Count) % options.Count];
            }
        }
        if (input.WasPressed(GameControls.UiConfirm))
        {
            ApplyFriendAction(FriendFocus);
        }
    }

    private void ApplyFriendAction(FriendButton button)
    {
        int step = button == FriendButton.Next ? 1 : -1;
        if (FriendPage == FriendView.Profile)
        {
            if (button is FriendButton.Previous or FriendButton.Next)
            {
                int count = TinyFarmStories.All.Count;
                for (int i = 0; i < count; i++)
                {
                    FriendIndex = (FriendIndex + step + count) % count;
                    if (TinyFarmFriendships.IsResident(State, Story.Speaker))
                    {
                        break;
                    }
                }
                ShowProfile();
            }
            else if (button == FriendButton.Notes)
            {
                FriendPage = FriendView.Notes;
                FriendFocus = FriendButton.Return;
            }
            else if (button == FriendButton.Gifts && CanGive)
            {
                FriendPage = FriendView.Basket;
                FriendFocus = FriendButton.Offer;
            }
            else if (button == FriendButton.Story && CanRead)
            {
                FriendPage = FriendView.Story;
                FriendFocus = FriendButton.First;
                if (Bond.Choice != MemoryChoice.None)
                {
                    FriendFocus = Bond.Choice == MemoryChoice.First ? FriendButton.First : FriendButton.Second;
                }
            }
            return;
        }
        if (button == FriendButton.Return)
        {
            ShowProfile();
        }
        else if (FriendPage == FriendView.Basket && button is FriendButton.Next or FriendButton.Previous)
        {
            giftIndex = (giftIndex + step + basket.Length) % basket.Length;
        }
        else if (FriendPage == FriendView.Basket && button == FriendButton.Offer && Gift is ProductId product)
        {
            var result = Execute(new OfferGiftIntent(Story.Speaker, product)).Results[0];
            if (result.Status != IntentResultStatus.Accepted)
            {
                ShowProfile();
                FriendNotice = "The gift couldn't be given. Check your pockets and try again nearby.";
                return;
            }
            var taste = TinyFarmFriendships.Taste(State, Definitions, Story.Speaker, product);
            string received = taste == GiftTaste.Dislikes ? "Returned" : "Given";
            FriendNotice = $"{received}   /   {Definitions.Item(product).Name}   /   {taste}   /   +{result.Events[0].Amount}";
            if (Bond.Points >= TinyFarmFriendships.CloseFriend
                && Bond.Points - result.Events[0].Amount < TinyFarmFriendships.CloseFriend)
            {
                FriendNotice += "   /   New letter";
            }
            FriendPage = FriendView.Reaction;
            FriendFocus = FriendButton.Return;
            Status = FriendshipHint(Story.Speaker);
        }
        else if (FriendPage == FriendView.Story && button is FriendButton.First or FriendButton.Second)
        {
            var answer = button == FriendButton.First ? MemoryChoice.First : MemoryChoice.Second;
            if (Bond.Choice == MemoryChoice.None)
            {
                var result = Execute(new ShareMemoryIntent(Story.Speaker, answer)).Results[0];
                if (result.Status != IntentResultStatus.Accepted)
                {
                    ShowProfile();
                    return;
                }
                Status = FriendshipHint(Story.Speaker);
            }
            else if (answer != Bond.Choice)
            {
                return;
            }
            FriendPage = FriendView.Ending;
            FriendFocus = FriendButton.Return;
        }
    }

    private string FriendshipHint(ActorId id)
    {
        var bond = TinyFarmFriendships.Get(State, id);
        string action = bond.Points >= TinyFarmFriendships.StoryPoints && bond.Choice == MemoryChoice.None
            ? "A story is ready" : "Friends and gifts";
        return $"{State.Actor(id).Name}   /   {TinyFarmFriendships.Rank(bond.Points)}   {bond.Points}/{TinyFarmFriendships.Maximum}    P   {action}";
    }

    private VillageRemark? RememberedGreeting(ActorId speaker)
    {
        if (!TinyFarmFriendships.IsResident(State, speaker)
            || speaker == TinyFarmIds.Sela && State.CurrentScene == TinyFarmSceneIds.Farm)
        {
            return null;
        }
        var story = TinyFarmStories.All.Single(row => row.Speaker == speaker);
        var bond = TinyFarmFriendships.Get(State, speaker);
        int yesterday = TinyFarmFriendships.Today(State) - 1;
        if (State.Slice?.Feast is { Hosted: > 0 } feast && feast.Hosted == yesterday && speaker == feast.Menu.Friend)
        {
            string sweet = Definitions.Item(feast.Menu.Dessert).Name.ToLowerInvariant();
            return new VillageRemark(speaker, story.Role,
                $"I found a crumb of {sweet} in my cuff this morning. For a moment I was back under those lanterns.");
        }
        var other = TinyFarmStories.All.Single(row => row.Confidant == speaker);
        if (yesterday > 0 && TinyFarmFriendships.Get(State, other.Speaker).MemoryDay == yesterday
            && TinyFarmStories.Echo(State, speaker) is string news)
        {
            return new VillageRemark(speaker, story.Role, news);
        }
        var toast = TinyFarmGrand.Progress(State).Album.FirstOrDefault(row => row.Guest == speaker && row.Day == yesterday);
        if (toast is not null)
        {
            string name = toast.Entry.Bottle?.Name ?? Definitions.Item(toast.Entry.Sample.Product).Name;
            string line = $"I found a flower from the table in my pocket. I can still taste that {name}.";
            return new VillageRemark(speaker, story.Role, line);
        }
        var keepsake = TinyFarmCircle.Book(State, speaker).Gift;
        if (keepsake is not null && keepsake.Day == yesterday)
        {
            string dish = Definitions.Item(keepsake.Sample.Product).Name;
            string tag = keepsake.Sample.Lot > 0 ? $" from lot {keepsake.Sample.Lot}" : "";
            string invitation = State.CurrentScene == TinyFarmSceneIds.Tavern
                ? "Have a seat. Shall we compare notes?"
                : "Meet me at the Kettle to compare notes?";
            string thought = keepsake.Reaction switch
            {
                GiftTaste.Loves => $"I put the {dish}{tag} on the high shelf. I wanted a whole quiet hour for it.",
                GiftTaste.Dislikes => $"Did anyone take the {dish}{tag}? I'd still sit down to try it with you.",
                _ => $"I wrote down what I tasted in the {dish}{tag}. {invitation}"
            };
            return new VillageRemark(speaker, story.Role, thought);
        }
        if (TableGreeting(speaker) is { } supper)
        {
            return supper;
        }
        if (bond.OfferDay == yesterday && bond.LastOffer is ProductId gift)
        {
            var name = Definitions.Item(gift).Name.ToLowerInvariant();
            string line = TinyFarmFriendships.Taste(State, Definitions, speaker, gift) switch
            {
                GiftTaste.Loves => $"I was still thinking about that {name} when I woke up. How did you know?",
                GiftTaste.Dislikes => $"Did you find a home for that {name}? I was glad you stopped by all the same.",
                GiftTaste.Likes => $"Yesterday's {name} went down a treat. Thank you for thinking of me.",
                _ => $"Thanks for the {name} yesterday. I owe you a visit."
            };
            return new VillageRemark(speaker, story.Role, line);
        }
        if (State.Slice?.Fair?.Last is FairResult prize && prize.Day == yesterday)
        {
            return new VillageRemark(speaker, story.Role,
                $"A {prize.Ribbon.ToString().ToLowerInvariant()} ribbon for that giant {prize.Entry.Crop.Value}! Everyone's talking about it.");
        }
        if (State.Slice?.Fair?.Festival is FestivalDay day && day.Day == yesterday)
        {
            string? memory = speaker.Value switch
            {
                "nell" when day.Rang => "The blackbird outside my window tried our ferry call this morning. Almost got it.",
                "elias" when day.Wish is not null => "I dried the paper boats on the sill. The map on yours has a whole new island.",
                _ when day.Guest == speaker.Value => "I saved the place card from our table yesterday. It's in my coat pocket.",
                _ => null
            };
            if (memory is not null)
            {
                return new VillageRemark(speaker, story.Role, memory);
            }
        }
        if (State.Slice?.Harbour is { Charter: { } route } harbour
            && (harbour.Chartered >= yesterday || TinyFarmFerry.Visitor(State) is not null))
        {
            string? line = (route, speaker.Value) switch
            {
                (HarbourRoute.Growers, "sela") => "Two coins less a packet. Nima showed us how to stack the trays. Same boat, twice the seedlings.",
                (HarbourRoute.Growers, "iona") => "Even a broken pot will do. Shell grit at the bottom, a thumb of soil, and a little patience.",
                (HarbourRoute.Merchants, "sela") => "Hear the scales ring? Two coins more for every crop you put on them. I can fill a hold before noon.",
                (HarbourRoute.Merchants, "corin") => "Oren's sent a list as long as my arm. I used to know every ship by her wake. I'll have to start again.",
                (HarbourRoute.Cooks, "bram") => "Lale asked for a second spoon. I thought she'd lost hers. Then she gave the first one to me.",
                (HarbourRoute.Cooks, "ada") => "Every baker down the coast wants a sack of my flour. I can smell the orange blossom from here.",
                _ => null
            };
            if (line is not null)
            {
                return new VillageRemark(speaker, story.Role, line);
            }
        }
        return null;
    }
}
