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
    private static void ContestLink(List<UiNode> nodes, TinyFarmGame game)
    {
        if (game.Definitions.Contests.Events.Count > 0)
        {
            nodes.Add(StandardUI.Button("X    Livestock show", TinyFarmUiActions.Contest[ContestButton.Programme],
                966, 627, 237, style: TinyFarmUiTheme.Button()));
        }
    }

    private static void Contest(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("contest");
        var programme = game.Contest;
        var date = programme.Event;
        var award = game.Judged;
        var entry = game.Exhibit;
        bool album = game.BrowsingAwards;
        ContestClass? slot = album ? null : game.ContestCategory;
        if (award is not null)
        {
            slot = programme.Classes.Single(row => row.Id == award.Class);
        }

        Panel("book", 46, 39, 1188, 642, TinyFarmUiTheme.MenuBackground);
        Label("title", date.Title.ToUpperInvariant(), 76, 60, 540, true, TextSize.H1);
        Label("time", $"{TinyFarmCalendar.Date(TinyFarmCommerce.Today(game.State))}    {TinyFarmCommerce.Clock(game.State.Minute)}",
            622, 69, 240);
        Button(ContestButton.Programme, game.Definitions.Contests.Events.Count > 1 ? "X   Next event" : "X   Fair", 866, 59, 162);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1040, 59, 162, style: TinyFarmUiTheme.Button()));
        int width = 1136 / (programme.Classes.Count + 1);
        for (int i = 0; i <= programme.Classes.Count; i++)
        {
            string title = i == programme.Classes.Count ? "Honours book" : programme.Classes[i].Title;
            nodes.Add(StandardUI.Button(title, TinyFarmUiActions.CategoriesAtFair[i], 76 + width * i, 119, width - 10,
                style: TinyFarmUiTheme.Button(selected: game.ClassIndex == i)));
        }

        Panel("portrait", 76, 180, 352, 389, 0x294E42FF);
        Panel("scorecard", 444, 180, 758, 389, 0x203D34FF);
        Label("entry", entry?.Title ?? (album ? "Honours book" : "Open class"), 99, 451, 311, true, TextSize.H1);
        Label("details", entry?.Detail ?? "Willowmere", 99, 510, 311);
        string hours = $"{TinyFarmCommerce.Clock(date.Opens)} - {TinyFarmCommerce.Clock(date.Closes)}";
        string notice = "No entries yet. Your first ribbon will open the book.";
        if (slot is not null)
        {
            string judge = game.State.Actor(slot.Judge).Name;
            Label("judge", $"{judge}   /   {slot.Title}", 472, 205, 480, true, TextSize.H1);
            Label("hours", award is null ? hours : TinyFarmDairy.Stamp(award.Day), 966, 219, 208);
            string comments = award is null ? slot.Guidance : slot.Remarks?.Invoke(award) ?? slot.Guidance;
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(comments, 697, id: key.Child("guidance"),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), 473, 269));
            if (entry is not null)
            {
                var score = entry.Score;
                string[] parts = [$"{slot.First}   {score.First}", $"{slot.Second}   {score.Second}", $"{slot.Third}   {score.Third}"];
                for (int i = 0; i < parts.Length; i++)
                {
                    Panel("tile" + i, 473 + i * 236, 351, 221, 54, 0x315647FF);
                    Label("mark" + i, parts[i], 494 + i * 236, 367, 194, true);
                }
                string result = award is null ? "Forecast" : "Awarded";
                Label("result", $"{result}    {score.Points} pts    /    {slot.Ribbon(score.Points)}    /    {slot.Prize(entry)}c",
                    473, 432, 688, true);
                Label("scale", $"Silver at {slot.Silver}     Gold at {slot.Gold}", 473, 517, 443);
            }
            notice = "Bring an eligible entry to " + game.Definitions.Scenes.Get(date.Venue).Name + ".";
            if (award is not null)
            {
                notice = "Recorded in the honours book. One entry per class each festival.";
            }
            else if (game.ContestClosed() is string closed)
            {
                notice = closed;
            }
            else if (entry is not null)
            {
                notice = game.ContestSelection?.Donate is null
                    ? "You keep your entry. The judges award a ribbon and prize money."
                    : "The village keeps one item. Your prize includes its value.";
            }
            if (!album && award is null)
            {
                if (game.WaitForShow > 0)
                {
                    Button(ContestButton.Submit, "Wait until " + TinyFarmCommerce.Clock(date.Opens), 946, 502, 226);
                }
                else if (game.ContestClosed() is null && entry is not null)
                {
                    Button(ContestButton.Submit, game.ConfirmContest ? "Confirm entry" : "Enter", 946, 502, 226);
                }
            }
        }
        else
        {
            Label("empty", "Every ribbon has a story", 473, 220, 682, true, TextSize.H1);
            Label("tip", "Enter a class to keep its scorecard here across seasons.", 473, 295, 680);
        }
        if (entry?.Producer is { } animal)
        {
            string source = $"From {animal.Name}    /    {TinyFarmDairy.Stamp(animal.SourceDay)}";
            if (TinyFarmShow.Retired(game.State, animal) is not null)
            {
                source += "    /    Retired at Willow Common";
            }
            Label("source", source, 473, 472, 703);
        }
        Label("notice", game.FairNotice.Length > 0 ? game.FairNotice : notice, 78, 588, 1120, true);
        Label("keys", "LEFT / RIGHT   Class     UP / DOWN   Browse     ENTER   Select", 78, 638, 737);
        if ((album || award is null) && game.ExhibitCount > 1)
        {
            Button(ContestButton.Previous, "Previous", 820, 626, 136);
            Label("index", $"{game.ExhibitIndex + 1} / {game.ExhibitCount}", 974, 638, 106);
            Button(ContestButton.Next, "Next", 1080, 626, 122);
        }

        void Panel(string id, int x, int y, int w, int h, uint colour)
        {
            nodes.Add(StandardUI.Panel(x, y, w, h, id: key.Child(id), style: TinyFarmUiTheme.Panel(colour)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Button(ContestButton action, string title, int x, int y, int width)
        {
            nodes.Add(StandardUI.Button(title, TinyFarmUiActions.Contest[action], x, y, width, style: TinyFarmUiTheme.Button()));
        }
    }
}
