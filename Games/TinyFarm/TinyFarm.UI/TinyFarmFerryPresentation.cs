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
    private static void Ferry(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        if (game.HarbourOpen)
        {
            Harbour(nodes, game, measurer);
            return;
        }
        bool overseas = TinyFarmHarbour.Unlocked(game.State);
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("ferry");
        var state = game.State;
        var stage = TinyFarmFerry.Stage(state);
        var log = state.Slice!.Ferry;
        int day = TinyFarmCommerce.Today(state);
        var visitor = TinyFarmFerry.Visitor(state);
        bool here = TinyFarmFerry.AtPier(state);
        bool enabled = here;
        string heading = "THE LAST FERRY";
        string title;
        string story;
        string goal;
        string? extra = null;
        string caption = "Willow Landing";
        string note = "East of the cottages";
        switch (stage)
        {
            case LandingStage.Ruins:
                title = "Something in the mud";
                story = "Every time the current lifts a broken board, something under it gives a small, clear note. A green rope runs down between the piles.";
                goal = here ? "Pull the rope to find out what the river kept."
                    : "Take the road east through Willowmere, past both cottages. Search the old pier at the water's edge.";
                break;
            case LandingStage.Crew:
                title = "Two hands on the rope";
                story = "Under the tarnish, a dedication to the keeper of Bell Chapel. The last crossing in the log is in a different hand. Someone has drawn a question mark where the river bends.";
                goal = CrewLine(TinyFarmFestival.Nell, log!.Call, "Ferry call");
                extra = CrewLine(TinyFarmIds.Elias, log.Chart, "New chart");
                note = "E   Ask both in person";
                break;
            case LandingStage.Beam:
                title = "A beam across the piles";
                story = TinyFarmLane.MovedIn(state, TinyFarmLane.Harbour)
                    ? "Corin runs his hand over the old mortise. I cut this joint the summer I turned sixteen. Bring me one sound beam. I can still make it fit."
                    : "Ada has lent the mill crew a saw. Bring a piece of wood from the farm tree, or buy a reclaimed mill beam. The crew can start today.";
                goal = $"Wood in bag   {Held(TinyFarmIds.Wood)}     /     Use the axe with 3 and K beside the farm tree.";
                break;
            case LandingStage.Framing:
                title = "The tide turns";
                story = "The first new timber is in place. Even back in the square you can hear the rhythm of hammers coming across the water.";
                goal = $"Come back on {TinyFarmCalendar.Date(log!.Frame + 1)} with two turnips and {TinyFarmFerry.Wages}c for the crew.";
                break;
            case LandingStage.Supper:
                title = "One last shift";
                story = "Bram has a pot on the hearth big enough for the whole crew. He's asking for two roots to finish the broth. Eight coins will cover the last shift.";
                goal = $"Turnips in bag   {Held(TinyFarmIds.Turnip)} / 2     /     Deck ready on {TinyFarmCalendar.Date(day + 1)}";
                break;
            case LandingStage.Decking:
                title = "A place for the bell";
                story = "The last planks are going down. A loop of new rope lies on the bank, exactly the right height for Nell's hand.";
                goal = $"From {TinyFarmCalendar.Date(log!.Supper + 1)}, ring twice between 09:00 and 17:00 to call the first boat.";
                break;
            case LandingStage.Bell:
                title = "One to ask, one to wait";
                story = "Across the bend a pilot has been looking for the landing on Elias's chart. The bell is back on its hook. Nell steps aside and holds out the rope.";
                goal = "Ring twice at the pier between 09:00 and 17:00. If you miss the light, the pilot will listen again tomorrow.";
                break;
            default:
                heading = "THE RIVER ROAD";
                int next = TinyFarmFerry.NextVisit(state);
                var passenger = TinyFarmFerry.Passenger(log!.Opened, next);
                title = visitor is null ? "The next crossing" : $"{visitor} at the landing";
                caption = passenger == RiverVisitor.Tavi ? "Tavi   /   River pilot" : "Zora   /   Coast trader";
                note = $"{TinyFarmCalendar.Date(next)}    09:00 - 17:00";
                story = VisitorStory(visitor, log.Opened == day, log.Exchanged == day);
                var order = TinyFarmFerry.Order(passenger);
                string cargo = passenger == RiverVisitor.Tavi ? "1 turnip for 8c" : "1 flour for 7c and 2 rock salt";
                goal = $"Cargo   /   {cargo}     In bag   {Held(order.Product)}";
                extra = $"Then   /   {TinyFarmCalendar.Date(next + TinyFarmFerry.Interval)}   {TinyFarmFerry.Passenger(log.Opened, next + TinyFarmFerry.Interval)}";
                break;
        }

        Panel("ledger", 45, 54, 1190, 612, TinyFarmUiTheme.MenuBackground);
        Label("heading", heading, 76, 80, 510, true, TextSize.H1);
        Label("date", $"{TinyFarmCalendar.Date(day)}    {TinyFarmCommerce.Clock(state.Minute)}", 619, 88, 254);
        Label("coins", $"{state.Actor(TinyFarmIds.Player).Money} coins", 880, 88, 145, true);
        nodes.Add(StandardUI.Button("Back / ESC", TinyFarmUiActions.Close, 1032, 78, 168, style: TinyFarmUiTheme.Button()));
        Panel("picture", 68, 149, 362, 409, 0x234747FF);
        Label("name", caption, 93, 482, 321, true);
        Label("time", note, 93, 516, 320);
        Panel("page", 447, 149, 755, 409, 0x1F4037FF);
        Label("title", title, 474, 178, 700, true, TextSize.H1);
        Paragraph("story", story, 243);
        Paragraph("goal", goal, 367, true);
        if (extra is not null)
        {
            Paragraph("extra", extra, 406, true);
        }
        if (stage == LandingStage.Beam)
        {
            Action(FerryAction.Timber, "Give 1 wood", 474, 305);
            Action(FerryAction.Salvage, $"Buy beam   {TinyFarmFerry.SalvagePrice}c", 800, 366);
        }
        else if (game.LandingAction is FerryAction action)
        {
            string label = action switch
            {
                FerryAction.Inspect => "Pull the rope",
                FerryAction.Provision => $"Give 2 turnips and {TinyFarmFerry.Wages}c",
                FerryAction.Ring => game.FirstPeal ? "Ring again" : "Ring the bell",
                _ => "Exchange cargo"
            };
            Action(action, label, 474, overseas ? 230 : 500);
        }
        if (stage == LandingStage.Open && TinyFarmExchange.Enabled(state))
        {
            if (overseas)
            {
                nodes.Add(StandardUI.Button("Merchant Seasons", TinyFarmUiActions.Harbour[HarbourButton.Open],
                    715, 479, 256, style: TinyFarmUiTheme.Button()));
            }
            string button = TinyFarmExchange.Visiting(state) ? "Meet Amaru" : "Seed exchange";
            if (state.Slice.Exchange?.Pending is { } parcel && TinyFarmExchange.Ready(state, parcel))
            {
                button = "Read letter";
            }
            nodes.Add(StandardUI.Button(button, TinyFarmUiActions.Almanac[AlmanacButton.Open],
                985, 479, 190, style: TinyFarmUiTheme.Button()));
        }
        string notice = game.FerryNotice;
        if (notice.Length == 0 && log is { Opened: > 0, ToldNell: false })
        {
            notice = "Visit Nell to tell her who answered the bell.";
        }
        if (notice.Length == 0 && !here && game.LandingAction is not null)
        {
            notice = "Stand at the foot of the pier in Willow Landing to continue.";
        }
        Label("notice", notice, 77, 574, 1110, true);
        string help = stage == LandingStage.Open && TinyFarmExchange.Enabled(state)
            ? $"RIGHT   Almanac     /     U   In the field     /     Amaru sails with Zora on {TinyFarmCalendar.Date(TinyFarmExchange.NextAmaru(state))}      /      ESC   Back"
            : "Y   Ferry log      E   By the pier      LEFT / RIGHT   Select      ENTER   Confirm      ESC   Back";
        if (overseas)
        {
            help = "LEFT   Merchant Seasons      /      RIGHT   Seed exchange      /      ENTER   Pilot trade      /      ESC   Back";
        }
        Label("help", help, 77, 615, 1110);

        string CrewLine(ActorId actor, bool done, string job)
        {
            var scene = state.ActorScene(actor).Scene;
            string status = $"At {game.Definitions.Scenes.Get(scene).Name}";
            if (done)
            {
                status = "Ready";
            }
            else if (actor == TinyFarmIds.Elias && scene == TinyFarmSceneIds.Riverside
                && !TinyFarmOpeningRoutes.IsOpen(state, scene))
            {
                status = "Try the tavern at 17:30";
            }
            return $"{state.Actor(actor).Name}   /   {job}   /   {status}";
        }

        int Held(ProductId id) => state.ProductCount(TinyFarmIds.Player, id);

        void Action(FerryAction action, string label, int x, int width)
        {
            nodes.Add(StandardUI.Button(label, TinyFarmUiActions.Ferry[action], x, 479, width, disabled: !enabled,
                style: TinyFarmUiTheme.Button(selected: enabled && game.LandingAction == action, disabled: !enabled)));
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
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 695, id: key.Child(id),
                foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer), 474, y));
        }
    }

    private static string VisitorStory(RiverVisitor? visitor, bool first, bool paid)
    {
        return visitor switch
        {
            null => "A ferry calls every third day. The names on the slate alternate between Tavi and Zora. One small consignment per crossing, and the boat leaves at five.",
            RiverVisitor.Tavi when paid => "There's a grower at the coast who asks about this valley every time I tie up. I'll tell them the way is open.",
            RiverVisitor.Tavi when first => "I was the boy who held the rope on the last crossing. I heard that first bell today and nearly dropped my oar. Then you rang again.",
            RiverVisitor.Tavi => "Each trip I take one good root downstream. By the time I get back, three more cooks have asked where I got it.",
            RiverVisitor.Zora when paid => "There's your salt. A grower across the water wants to know what you plant. I'll bring you a letter when it comes.",
            _ => "I bring salt up from the coast. The bakers down there say Ada's flour rises a full finger higher than their own. Shall we test it?"
        };
    }
}
