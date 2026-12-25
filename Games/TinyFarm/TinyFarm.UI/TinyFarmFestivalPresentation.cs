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
    private static void Programme(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("programme");
        var state = game.State;
        var season = game.SeasonFair;
        var day = game.Celebration;
        var joined = game.JoinedChoice;
        string speaker = state.Actor(joined?.Friend ?? TinyFarmFestival.Host(game.Activity)).Name;
        Panel("book", 46, 39, 1188, 642, TinyFarmUiTheme.MenuBackground);
        Label("title", season.Title.ToUpperInvariant(), 78, 61, 390, true, TextSize.H1);
        Label("time", $"Willowmere     {TinyFarmCalendar.Date(day.Day)}     {TinyFarmCommerce.Clock(state.Minute)}", 548, 70, 470);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1027, 59, 173, style: TinyFarmUiTheme.Button()));

        string[] titles = ["06:00   Bells", "12:00   Long table", "18:00   Lanterns"];
        foreach (var activity in Enum.GetValues<FestivalActivity>())
        {
            string mark = day.Joined(activity) ? "  *" : "";
            Button((FestivalButton)activity, titles[(int)activity] + mark, 76 + (int)activity * 284, 120, 274, game.Activity == activity);
        }
        Button(FestivalButton.Judging, "Giant judging", 928, 120, 272);
        Panel("portrait", 77, 186, 336, 401, 0x25483DFF);
        Label("speaker", speaker, 102, 538, 284, true, TextSize.H1);
        Panel("card", 432, 186, 768, 401, 0x203D34FF);

        string title = game.Activity switch
        {
            FestivalActivity.Bells => "The ferry call",
            FestivalActivity.Table => "One more place",
            _ => "Lights on the water"
        };
        Label("heading", title, 459, 211, 674, true, TextSize.H1);
        string invitation = game.Activity switch
        {
            FestivalActivity.Bells => "This was how we called the ferry through fog. Learn the four notes, then ring them back from memory.",
            FestivalActivity.Table => $"We've made {season.Supper}. Who's sitting beside you?",
            _ => $"We fold the old river charts into boats and fill them with {season.Light}. Which wish will yours carry?"
        };
        nodes.Add(StandardUI.Place(StandardUI.Paragraph(joined?.Reply ?? invitation, 681, id: key.Child("words"),
            foreground: TinyFarmUiTheme.Text, measurer: measurer), 459, 266));

        if (joined is not null)
        {
            Label("memory", joined.Label, 459, 391, 684, true);
            Label("again", "Remembered   /   Choose another gathering above.", 459, 450, 685);
        }
        else if (game.UntilActivity > 0)
        {
            Label("wait", "Waiting advances the village clock. Earlier activities stay open.", 459, 388, 710);
        }
        else if (game.Activity == FestivalActivity.Bells)
        {
            string notes = game.Peal ?? season.Peal;
            for (int i = 0; i < season.Peal.Length; i++)
            {
                string note = i >= notes.Length ? "..." : Note(notes[i]);
                int x = 459 + i * 176;
                Panel("note" + i, x, 375, 157, 64, 0x315647FF);
                Label("pitch" + i, note, x + 48, 395, 103, true);
            }
        }
        else if (game.Activity == FestivalActivity.Table)
        {
            Label("meal", "A free meal restores up to 6 SP.", 459, 355, 685, true);
        }

        var actions = game.FestivalActions();
        for (int i = 0; i < actions.Length; i++)
        {
            var action = actions[i];
            string caption = action switch
            {
                FestivalButton.Wait => $"Wait until {TinyFarmCommerce.Clock(TinyFarmFestival.Opens(game.Activity))}",
                FestivalButton.Begin => "Hide the notes and ring",
                FestivalButton.Low => "Low bell",
                FestivalButton.High => "High bell",
                _ => game.FestivalOptions[i].Label
            };
            int y = actions.Length == 3 ? 398 + 55 * i : 462 + 52 * i;
            Button(action, caption, 459, y, 708, game.FestivalIndex == i);
        }
        string hint = "Everyone is welcome until 22:00. No entry crop needed.";
        if (TinyFarmGrand.Enabled(state))
        {
            hint = day.Guest is not null && !TinyFarmGrand.Done(state, GrandPage.Toast)
                ? "Close and press TAB to share an old vintage or a dish with your table guest."
                : "Open until 22:00. No entry crop needed. Close and press TAB for the Garden and Cellar Cups.";
        }
        if (game.FairNotice.Length > 0)
        {
            hint = game.FairNotice;
        }
        Label("hint", hint, 79, 603, 1116, true);
        Label("help", "LEFT / RIGHT   Activity     UP / DOWN   Choose     ENTER   Join", 79, 640, 1126);

        ContestLink(nodes, game);

        static string Note(char pitch) => pitch == 'L' ? "LOW" : "HIGH";

        void Panel(string id, int x, int y, int w, int h, uint colour)
        {
            nodes.Add(StandardUI.Panel(x, y, w, h, id: key.Child(id), style: TinyFarmUiTheme.Panel(colour)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Button(FestivalButton button, string text, int x, int y, int width, bool selected = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Festival[button], x, y, width,
                style: TinyFarmUiTheme.Button(selected: selected)));
        }
    }
}
