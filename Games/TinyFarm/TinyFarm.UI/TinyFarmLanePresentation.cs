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
    private static void Lane(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("lane");
        var state = game.State;
        var house = game.SelectedHouse;
        var plan = game.Restoration;
        int today = TinyFarmCommerce.Today(state);
        bool moved = TinyFarmLane.MovedIn(state, house);
        bool review = game.ConfirmProject;
        var blocked = game.LaneBlock();
        Panel("ledger", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("heading", "WILLOWMERE   /   EAST LANE", 76, 58, 540, true, TextSize.H1);
        Label("date", TinyFarmCalendar.Date(today).ToString(), 671, 68, 190);
        Label("purse", $"{state.Actor(TinyFarmIds.Player).Money} coins", 881, 68, 145, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1032, 57, 168, style: TinyFarmUiTheme.Button()));

        Button(LaneButton.Orchard, TinyFarmLane.Orchard.Title, 68, 114, 362, house == TinyFarmLane.Orchard, review);
        Button(LaneButton.Harbour, TinyFarmLane.Harbour.Title, 447, 114, 362, house == TinyFarmLane.Harbour, review);
        Label("street", "East past Sela's store", 855, 122, 331);
        Panel("picture", 68, 167, 362, 411, 0x25483DFF);
        Label("resident", $"{house.Name}   /   {house.Role}", 95, 504, 310, true);
        string stage = "Boarded up";
        if (plan is not null)
        {
            stage = moved ? $"Home since {TinyFarmCalendar.Date(plan.Opens)}" : $"Moving in on {TinyFarmCalendar.Date(plan.Opens)}";
        }
        Label("phase", stage, 95, 540, 310);

        Panel("detail", 447, 167, 755, 411, 0x1F4037FF);
        string letter = house == TinyFarmLane.Orchard
            ? "My mother carried our orchard here in six envelopes. Give me a dry roof and I'll share what she saved."
            : "I kept the ferry afloat for twenty winters. I'd like to build something that stays put for a change.";
        Paragraph("letter", letter, 189);
        if (plan is null)
        {
            Button(LaneButton.First, TinyFarmLane.Title(house.First), 474, 266, 335, game.Project == house.First, review);
            Button(LaneButton.Second, TinyFarmLane.Title(house.Second), 826, 266, 344, game.Project == house.Second, review);
        }
        else
        {
            Label("chosen", TinyFarmLane.Title(game.Project), 474, 263, 690, true, TextSize.H1);
        }
        Paragraph("effect", TinyFarmLane.Benefit(game.Project), 328);
        if (plan is null)
        {
            string item = game.Definitions.Item(house.Supply).Name;
            int held = state.ProductCount(TinyFarmIds.Player, house.Supply);
            Label("cost", $"Restore for {house.Price}c + {house.Quantity} x {item}     /     In bag   {held}", 474, 406, 697, true);
            string date = TinyFarmCalendar.Date(today + TinyFarmLane.BuildDays).ToString();
            Label("when", $"Ready on {date}. Choose one project for good.", 474, 450, 697);
            if (review)
            {
                Button(LaneButton.Cancel, "Go back", 474, 509, 210);
                Button(LaneButton.Confirm, $"Fund {TinyFarmLane.Title(game.Project)}", 703, 509, 467, true);
            }
            else
            {
                Button(LaneButton.Review, "Review plan", 474, 509, 335, blocked is null, blocked is not null);
            }
        }
        else if (moved && game.Project == LaneProject.Glasshouse)
        {
            var packet = TinyFarmLane.Packet(state, game.Definitions);
            Label("today", $"Today's packet    /    {game.Definitions.Item(packet).Name}", 474, 410, 697, true);
            Button(LaneButton.Collect, "Collect packet", 474, 509, 335, blocked is null, blocked is not null);
        }
        else
        {
            string note = moved ? $"Look for {house.Name} by the yard between eight and noon."
                : $"The carpenters started on {TinyFarmCalendar.Date(plan.Started)}. Come back after two dawns.";
            Paragraph("progress", note, 424, true);
        }
        string notice = game.LaneNotice.Length > 0 ? game.LaneNotice : blocked ?? "";
        if (review)
        {
            var other = game.Project == house.First ? house.Second : house.First;
            notice = $"This is permanent. You give up the {TinyFarmLane.Title(other)}.";
        }
        Label("notice", notice, 77, 598, 1118, true);
        Label("help", "LEFT / RIGHT   Cottage      UP / DOWN   Project      ENTER   Choose      ESC   Back", 77, 637, 1118);

        void Button(LaneButton button, string title, int x, int y, int width, bool selected = false, bool disabled = false)
        {
            nodes.Add(StandardUI.Button(title, TinyFarmUiActions.Lane[button], x, y, width, disabled: disabled,
                style: TinyFarmUiTheme.Button(selected: selected, disabled: disabled)));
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
}
