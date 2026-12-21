using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Standard.Authoring;
using Machina.Standard.Text;
using Machina.Standard.Theme;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void Friends(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("friends");
        var state = game.State;
        var story = game.Story;
        var bond = game.Bond;
        string name = state.Actor(story.Speaker).Name;
        int today = TinyFarmFriendships.Today(state);
        bool offered = bond.OfferDay == today;
        bool reading = game.FriendPage is FriendView.Story or FriendView.Ending;
        bool replay = bond.Choice != MemoryChoice.None;
        string location = game.Definitions.Scenes.Get(state.ActorScene(story.Speaker).Scene).Name;
        string header = reading ? "THE LAST FERRY" : "WILLOWMERE   /   FRIENDS";
        Panel("book", 55, 40, 1170, 640, TinyFarmUiTheme.MenuBackground);
        Label("heading", header, 86, 64, 600, true, TextSize.H1);
        Label("date", TinyFarmCalendar.Date(today).ToString(), 852, 75, 166, true);
        string close = game.FriendPage == FriendView.Profile ? "Close / ESC" : "Back / ESC";
        nodes.Add(StandardUI.Button(close, TinyFarmUiActions.Close, 1026, 66, 168, style: TinyFarmUiTheme.Button()));

        Panel("leaf", 84, 122, 340, 476, 0x25483DFF);
        Panel("paper", 94, 132, 320, 320, 0x35584AFF);
        Label("name", name + "   /   " + story.Role, 105, 470, 308, true);
        Label("rank", $"{TinyFarmFriendships.Rank(bond.Points)}   {bond.Points} / {TinyFarmFriendships.Maximum}",
            105, 507, 304);
        for (int i = 0; i < TinyFarmFriendships.Maximum; i++)
        {
            int x = 106 + i * 12 + i / 8 * 6;
            Panel("point-" + i, x, 550, 9, 17, i < bond.Points ? 0xF7BE78FF : 0x142F28FF);
        }
        Panel("page", 442, 122, 752, 476, 0x203D34FF);
        string help = "ENTER   Continue";
        switch (game.FriendPage)
        {
            case FriendView.Profile:
                string visit = game.Visiting ? "Together" : "Find " + name;
                string daily = bond.TalkDay == today ? "Talked today" : "Talk for +2";
                Label("where", $"{visit}   /   {location}   /   {daily}", 470, 147, 700, true);
                string? echo = TinyFarmStories.Echo(state, story.Speaker);
                Paragraph("voice", echo ?? story.Hint, 190);
                Label("tastes", "TASTE NOTES", 470, 283, 362, true);
                string notesButton = bond.Points >= TinyFarmFriendships.CloseFriend ? "Notes & letter" : "All notes";
                Button(FriendButton.Notes, notesButton, 926, 274, 240);
                string notes = "Try a harvest or a dish. You'll remember their favourites here.";
                if (bond.Discoveries.Count > 0)
                {
                    notes = string.Join("    /    ", bond.Discoveries.Reverse().Take(3).Select(item =>
                        $"{TinyFarmFriendships.Taste(state, game.Definitions, story.Speaker, item)} {game.Definitions.Item(item).Name}"));
                }
                Paragraph("notes", notes, 320);
                string news = "One offer each day. A declined gift stays in your pockets.";
                if (offered)
                {
                    news = "Already offered a gift today. Visit again tomorrow.";
                }
                else if (!game.Visiting)
                {
                    news = "Stand beside " + name + " to give a gift or share a new story.";
                }
                else if (game.Gift is null)
                {
                    news = "Bring a crop or cooked dish from home.";
                }
                if (game.FriendNotice.Length > 0)
                {
                    news = game.FriendNotice;
                }
                Paragraph("daily", news, 396, true);
                Button(FriendButton.Gifts, "Choose a gift", 471, 476, 694, !game.CanGive);
                string title = replay ? "Read again" : $"At {TinyFarmFriendships.StoryPoints} points";
                if (game.CanRead && !replay)
                {
                    title = "Share a story";
                }
                Button(FriendButton.Story, title + "   /   " + story.Title, 471, 534, 694, !game.CanRead);
                Button(FriendButton.Previous, "<  Previous", 84, 618, 164);
                Button(FriendButton.Next, "Next  >", 260, 618, 164);
                help = "LEFT / RIGHT   Neighbour       UP / DOWN   Choose       ENTER   Open";
                break;
            case FriendView.Notes:
                Label("title", name + "'s favourites", 470, 146, 690, true, TextSize.H1);
                int y = 197;
                foreach (var taste in Enum.GetValues<GiftTaste>().Reverse())
                {
                    var items = bond.Discoveries.Where(item => TinyFarmFriendships.Taste(state, game.Definitions, story.Speaker, item) == taste)
                        .Select(item => game.Definitions.Item(item).Name);
                    string list = string.Join(", ", items);
                    Label("taste-" + taste, taste.ToString(), 470, y, 116, true);
                    var foods = StandardUI.Paragraph(list.Length == 0 ? "?" : list, 578,
                        id: key.Child("foods-" + taste), foreground: TinyFarmUiTheme.Text, measurer: measurer);
                    nodes.Add(StandardUI.Place(foods, 590, y));
                    y += Math.Max(32, (int)Math.Ceiling(foods.Height!.Value) + 3);
                }
                if (bond.Points < TinyFarmFriendships.CloseFriend)
                {
                    Paragraph("clue", story.Hint, 364);
                    Paragraph("letter", $"A letter from {name} at {TinyFarmFriendships.CloseFriend} points.", 448, true);
                }
                else
                {
                    Paragraph("letter", TinyFarmStories.Note(story.Speaker, false), 368, true);
                    string extra = bond.Points == TinyFarmFriendships.Maximum
                        ? "P.S. " + TinyFarmStories.Note(story.Speaker, true)
                        : $"A postscript at {TinyFarmFriendships.Maximum} points.";
                    Paragraph("extra", extra, 461);
                }
                Button(FriendButton.Return, "Return to friends", 471, 540, 694);
                break;
            case FriendView.Basket:
                var product = game.Gift!.Value;
                Label("basket", "A GIFT FOR " + name.ToUpperInvariant(), 470, 158, 682, true);
                string hint = story.Hint;
                if (TinyFarmVault.IsDrink(product))
                {
                    var bottle = TinyFarmVault.Stack(TinyFarmVault.Progress(state), TinyFarmIds.Player, product).First();
                    hint = $"Offering lot {bottle.Lot}, {bottle.First.Year}, worth {bottle.Price}c. Rack a bottle to keep it safe.";
                }
                Paragraph("hint", hint, 216);
                Label("item", game.Definitions.Item(product).Name, 600, 320, 428, true, TextSize.H1);
                Label("count", $"In pockets   /   {state.ProductCount(TinyFarmIds.Player, product)}", 600, 371, 442);
                Button(FriendButton.Previous, "<", 470, 326, 106);
                Button(FriendButton.Next, ">", 1058, 326, 106);
                bool tasted = TinyFarmCircle.Days(TinyFarmCircle.Book(state, story.Speaker), product) > 0;
                string known = tasted || bond.Discoveries.Contains(product)
                    ? $"{name}   /   {TinyFarmFriendships.Taste(state, game.Definitions, story.Speaker, product)} this"
                    : "You haven't tried this one yet.";
                Paragraph("known", known + "   One offer per day.", 447);
                Button(FriendButton.Offer, "Offer one " + game.Definitions.Item(product).Name, 471, 526, 694);
                help = "LEFT / RIGHT   Change gift       ENTER   Give one       ESC   Cancel";
                break;
            case FriendView.Reaction:
                Label("result", game.FriendNotice, 470, 166, 690, true);
                Paragraph("reaction", game.TasteReply(story.Speaker) ?? game.TableReaction(story.Speaker, bond.LastOffer!.Value)
                    ?? TinyFarmStories.Reaction(story.Speaker,
                    TinyFarmFriendships.Taste(state, game.Definitions, story.Speaker, bond.LastOffer!.Value)), 242);
                if (game.CanRead && !replay)
                {
                    Paragraph("invitation", name + " has a story to share with you.", 416, true);
                }
                Button(FriendButton.Return, "Return to friends", 471, 526, 694);
                break;
            case FriendView.Story:
                Label("title", story.Title, 470, 146, 690, true, TextSize.H1);
                Paragraph("opening", story.Opening, 212);
                Paragraph("question", story.Question, 319, true);
                Button(FriendButton.First, story.First.Answer, 471, 473, 694, bond.Choice == MemoryChoice.Second);
                Button(FriendButton.Second, story.Second.Answer, 471, 532, 694, bond.Choice == MemoryChoice.First);
                help = replay ? "ENTER   Remember your answer" : "UP / DOWN   Choose your answer       ENTER   Remember it";
                break;
            case FriendView.Ending:
                var ending = story.Ending(bond.Choice);
                Label("title", story.Title, 470, 146, 690, true, TextSize.H1);
                Paragraph("answer", ending.Answer, 219);
                Paragraph("reply", ending.Reply, 289, true);
                var date = TinyFarmCalendar.Date(bond.MemoryDay);
                Paragraph("saved", $"Y{date.Year}  {date}    /    Remembered with {name}", 442);
                Button(FriendButton.Return, "Return to friends", 471, 526, 694);
                break;
        }
        Label("help", help, 451, 627, 744);

        void Panel(string id, int x, int y, int w, int h, uint colour)
        {
            nodes.Add(StandardUI.Panel(x, y, w, h, id: key.Child(id), style: TinyFarmUiTheme.Panel(colour)));
        }

        void Label(string id, string text, int x, int y, int w, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, w, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Paragraph(string id, string text, int y, bool gold = false)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 685, id: key.Child(id),
                foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer), 470, y));
        }

        void Button(FriendButton button, string text, int x, int y, int width, bool disabled = false)
        {
            bool focus = !disabled && button == game.FriendFocus;
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.FriendActions[button], x, y, width,
                disabled: disabled, style: TinyFarmUiTheme.Button(selected: focus, disabled: disabled)));
        }
    }
}
