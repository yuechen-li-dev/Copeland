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
    private static void Feast(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("feast");
        var state = game.State;
        var record = state.Slice!.Feast;
        bool served = record is { Hosted: > 0 };
        int today = TinyFarmCommerce.Today(state);
        int date = record?.Invited ?? today;
        var page = game.FeastPage;
        string notice = game.FeastNotice;
        string title = "One more chair";
        string caption = "A note from Bram";
        string story = "We've been eating each other's cooking for months. What if we got everyone in one place? Bring me a sweet from under glass and I'll find the long boards.";
        string note = "Keep the first ferry bell ringing. The cooks across the water will teach you what to make.";

        Panel("frame", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("heading", "A PLACE AT THE TABLE", 73, 58, 450, true, TextSize.H1);
        Label("date", $"{TinyFarmCalendar.Date(today)}   {TinyFarmCommerce.Clock(state.Minute)}", 521, 68, 239);
        Label("coins", $"{state.Actor(TinyFarmIds.Player).Money} coins", 801, 68, 210, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1032, 57, 168, style: TinyFarmUiTheme.Button()));
        Panel("page", 775, 115, 427, 500, 0x233C3AFF);
        if (game.Supper is { } menu)
        {
            string[] tabs = ["Roots", "Kitchen", "Tavern", "Sweets", "Friend", "Toast"];
            for (int i = 0; i < tabs.Length; i++)
            {
                Button((FeastButton)i, tabs[i], 69 + i * 116, 115, 108);
            }

            int count = 1;
            var friend = state.Actor(menu.Friend).Name;
            var guest = menu.Speaker is { } route ? TinyFarmHarbour.Partner(route) : null;
            string speaker = guest?.Name ?? "Amaru";
            int ports = record?.Ports ?? TinyFarmFeast.Invitations(state);
            var visitors = TinyFarmFeast.Visitors(ports).Select(port => TinyFarmHarbour.Partner(port).Name);
            string seats = string.Join(", ", new[] { "Amaru" }.Concat(visitors));
            string evening = $"{TinyFarmCalendar.Date(TinyFarmFeast.Next(state))}    16:00 - 21:00";
            var local = TinyFarmTable.Specials.Single(row => row.Recipe == menu.Local);
            var sweet = game.Definitions.Item(menu.Dessert).Name;
            int cost = TinyFarmFeast.Cost(state, menu, date);
            switch (page)
            {
                case FeastButton.Roots:
                    var entry = TinyFarmExchange.Entry(state, menu.Heritage);
                    int picks = record?.Picks ?? entry.Picks;
                    count = TinyFarmFeast.Heritage(state, game.Definitions).Length;
                    title = menu.Heritage.Value switch
                    {
                        "turnip" => "Thyme Turnips",
                        "carrot" => "Butter Carrots",
                        "spinach" => "Sesame Greens",
                        "radish" => "Radish Roses",
                        "cabbage" => "Cabbage Rolls",
                        _ => "Hearth Aubergines"
                    };
                    caption = $"I    /    Mara's garden    /    {picks} picked";
                    story = $"You first brought in {menu.Heritage.Value} on {TinyFarmCalendar.Date(entry.First)}. "
                        + (picks == 1 ? "Mara can still remember the size of that first one." : "Mara asks if you still kneel down and part the leaves to check, like you did that first week.");
                    note = "Mara sets out the old blue plates. A willow leaf hides under the last bite.";
                    if (TinyFarmLane.Built(state, LaneProject.Glasshouse, date))
                    {
                        note = "Iona folds little paper packets of seed for the guests to take home.";
                    }
                    else if (TinyFarmLane.Built(state, LaneProject.Market, date))
                    {
                        note = "Iona lends you her market boards for the table. Bram takes 2c off the bill.";
                    }
                    break;
                case FeastButton.Kitchen:
                    var recipes = TinyFarmFeast.Discoveries(state, game.Definitions);
                    count = recipes.Length;
                    var recipe = recipes.Single(row => row.OutputProduct == menu.Discovery);
                    title = game.Definitions.Item(menu.Discovery).Name;
                    caption = $"II    /    Your notebook    /    {recipe.Note!.Technique}";
                    story = served ? recipe.Note.Story : recipe.Note.Hint;
                    note = TinyFarmLane.Built(state, LaneProject.Post, date)
                        ? "Corin slips your recipe into the post. Amaru adds a little drawing of the pan."
                        : "Amaru copies your notes into the empty pages at the back of the ship's log.";
                    break;
                case FeastButton.Tavern:
                    count = TinyFarmTable.OnMenu(state).Count();
                    var line = TinyFarmTable.Line(state, local.Crop);
                    title = local.Name;
                    caption = "III    /    A Willowmere invention";
                    story = $"Bram first tasted your {local.Crop.Value} on {TinyFarmCalendar.Date(line.Tasted)}. {local.Story}";
                    note = $"First batch on {TinyFarmCalendar.Date(line.Batch)}. ";
                    note += TinyFarmLane.Built(state, LaneProject.Wheel, date)
                        ? "Corin grinds flour for the bread. Save 2c."
                        : "The tavern chalkboard still carries the name.";
                    break;
                case FeastButton.Sweets:
                    count = TinyFarmGlass.Sweets.Count;
                    title = sweet;
                    caption = "IV    /    Under glass";
                    story = TinyFarmGlass.Sweets.Single(row => row.Output == menu.Dessert).Story;
                    if (served)
                    {
                        string cook = game.LaleAttends ? "Lale" : "Bram";
                        story = menu.Dessert.Value switch
                        {
                            "dark-chocolate" => $"You break the bar along its seams. The last piece is too small to divide. {cook} breaks it anyway.",
                            "vanilla-truffles" => $"Someone sneezes. A puff of cocoa settles on the white cloth. {cook} draws a little boat in it with one finger.",
                            _ => "The rings catch the lantern light. For a moment every child in the square has a little golden window."
                        };
                    }
                    note = record is null
                        ? $"Bram needs one for the table. In your bag   {state.ProductCount(TinyFarmIds.Player, menu.Dessert)}."
                        : $"Your first sweet was ready on {TinyFarmCalendar.Date(state.Slice.Glass!.FirstSweet)}. The whole square can taste it now.";
                    break;
                case FeastButton.Friend:
                    count = TinyFarmFeast.Friends(state).Length;
                    var bond = TinyFarmFriendships.Get(state, menu.Friend);
                    int points = record?.Points ?? bond.Points;
                    title = friend;
                    caption = $"Beside you    /    {TinyFarmFriendships.Rank(points)}";
                    story = AtYourSide(game, menu, record, bond);
                    var loves = TinyFarmFeast.Favourites(game.Definitions, menu);
                    note = "Sharing the bench earns 2 points. Add up to 2 more with favourite dishes.";
                    if (loves.Length > 0)
                    {
                        string favourite = game.Definitions.Item(loves[0]).Name;
                        note = $"{favourite} is a favourite. Up to {2 + Math.Min(loves.Length, 2)} friendship points.";
                    }
                    if (served)
                    {
                        note = loves.Length == 0
                            ? $"{friend} keeps the place card. A little of the gold comes off on one thumb."
                            : $"{friend} goes back for seconds of {game.Definitions.Item(loves[0]).Name.ToLowerInvariant()}. You pass the plate.";
                    }
                    break;
                case FeastButton.Toast:
                    count = 1 + TinyFarmFeast.Visitors(ports).Count();
                    title = speaker;
                    caption = guest?.Port ?? "The first seed exchange";
                    story = $"Beside you, {friend}. From overseas, {seats}.";
                    note = $"Willowmere Square    /    {evening}";
                    if (record is null)
                    {
                        story += $" Bram will cook three courses for {cost}c. Send one serving of {sweet.ToLowerInvariant()} with the invitations.";
                        note = $"Reserve for {evening}. This seals your menu and guest list.";
                    }
                    else if (served)
                    {
                        story = LastToast(menu.Speaker);
                        note = $"After {record.Parcels} parcels, a table together. The ferry keeps its usual rounds.";
                    }
                    else
                    {
                        story += " The table is paid for. Miss a crossing and we'll meet on the next boat day outside the fair.";
                    }
                    break;
            }
            string verb = "Next course";
            bool disabled = false;
            if (page == FeastButton.Toast)
            {
                verb = "Send invitations";
                if (record is not null)
                {
                    verb = served ? "Back to Willowmere" : "Light the lanterns";
                    disabled = !served && !TinyFarmFeast.CanHost(state);
                }
            }
            else if (page == FeastButton.Sweets)
            {
                verb = "The seat beside you";
            }
            else if (page == FeastButton.Friend)
            {
                verb = served ? "Raise a glass" : "Review invitations";
            }
            Button(FeastButton.Primary, verb, 801, 552, 376, disabled);
            if (record is null)
            {
                Button(FeastButton.Previous, "Previous", 69, 569, 145, count == 1);
                Button(FeastButton.Next, "Next", 612, 569, 145, count == 1);
                Label("choices", $"{count} {(count == 1 ? "choice" : "choices")}    /    {cost}c + 1 sweet", 263, 579, 340, true);
            }
            else
            {
                string status = served ? "A night to remember" : "Your invitation";
                Label("seats", $"{status}    /    {TinyFarmCalendar.Date(TinyFarmFeast.Next(state))}    /    {seats}", 76, 579, 680, true);
            }
        }
        Label("name", title, 801, 143, 377, true, TextSize.H1);
        Label("caption", caption, 801, 206, 375, true);
        Paragraph("story", story, 249);
        Paragraph("hint", note, 434, true);
        if (notice.Length == 0)
        {
            notice = record is null
                ? "LEFT / RIGHT   Page     UP / DOWN   Choose     ENTER   Continue     ESC   Close"
                : "LEFT / RIGHT   Page     ENTER   Continue     ESC   Close";
        }
        Label("notice", notice, 76, 636, 1120, game.FeastNotice.Length > 0);

        void Button(FeastButton button, string text, int x, int y, int width, bool disabled = false)
        {
            bool active = button == game.FeastPage || button == FeastButton.Primary;
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Feast[button], x, y, width, disabled: disabled,
                style: TinyFarmUiTheme.Button(selected: active && !disabled, disabled: disabled)));
        }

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
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 375, id: key.Child(id),
                foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer), 801, y));
        }
    }

    private static string AtYourSide(TinyFarmGame game, FeastMenu menu, FeastRecord? record, Friendship bond)
    {
        var story = TinyFarmStories.All.Single(row => row.Speaker == menu.Friend);
        MemoryChoice choice = record?.Memory ?? bond.Choice;
        if (choice != MemoryChoice.None)
        {
            return $"Remember what you told me? \"{story.Ending(choice).Answer}\" I wrote it down. I wanted to keep the exact words.";
        }
        var gift = record is null ? bond.LastOffer : record.Gift;
        if (gift is { } item)
        {
            string name = game.Definitions.Item(item).Name.ToLowerInvariant();
            var taste = record?.Taste ?? TinyFarmFriendships.Taste(game.State, game.Definitions, menu.Friend, item);
            return taste switch
            {
                GiftTaste.Dislikes => $"I still can't face {name}. But I liked the part where you came looking for me.",
                GiftTaste.Loves => $"All this, and do you know what I still think about? The {name} you brought me.",
                _ => $"The last time you brought me {name}, you were on your feet the whole time. Sit with me tonight."
            };
        }
        return "We always seem to be halfway to somewhere when we talk. I saved the end of the bench so we could take our time.";
    }

    private static string LastToast(HarbourRoute? speaker) => speaker switch
    {
        HarbourRoute.Growers => "Our schoolchildren drew maps of your farm from my letters. Tomorrow I'll have to tell them about the river. They drew it much too small.",
        HarbourRoute.Merchants => "Mother puts a boat in the hem each time I come home. I'll ask her for two this year. One for each shore.",
        HarbourRoute.Cooks => "A little girl at home asked me where you lived. I can tell her now. Just upstream of the place where everyone licks the spoon.",
        _ => "When I left Puna, I counted the eyes on every potato. Tonight I tried to count how many people they fed. I lost my place twice."
    };
}
