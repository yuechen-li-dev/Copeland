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
    private static void FieldGuide(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("field-guide");
        var state = game.State;
        var book = TinyFarmNaturalist.Book(state);
        var patch = game.GuidePatch;
        bool near = TinyFarmNaturalist.NearRowan(state);
        bool introduction = near && book.Met == 0;
        int pending = book.Entries.Count(e => !e.Known);
        string primary = pending > 0 ? "Next sketch" : "Rowan";
        string? alternative = null;
        string help = "UP / DOWN    Turn page       LEFT / RIGHT    Tabs       ENTER    Select       ESC    Close";

        Panel("cover", 45, 40, 1190, 640, TinyFarmUiTheme.MenuBackground);
        Label("title", "Field Guide", 74, 69, 300, true, TextSize.H1);
        BookTabs(nodes, game);
        nodes.Add(StandardUI.Button("Back / ESC", TinyFarmUiActions.Close, 1047, 66, 153, style: TinyFarmUiTheme.Button()));
        Panel("mount", 68, 132, 366, 432, 0x234747FF);
        Panel("edge", 87, 148, 328, 328, 0xC69C5AFF);
        Panel("paper", 90, 151, 322, 322, 0xFCEED7FF);
        Panel("page", 448, 132, 755, 432, 0x1F4037FF);
        Label("level", $"Foraging {book.Rank}    /    {book.Identified} of 12    /    {pending} to study", 474, 154, 704, true);

        if (patch is null)
        {
            Label("plate", "ROWAN", 91, 489, 320, true);
            Label("habitat", "Bramble Glade", 91, 522, 320);
            Label("species", "A natural history of Willowmere", 474, 196, 710, true, TextSize.H1);
            string greeting = book.Met == 0
                ? "I used to lead expeditions over the pass. Ask me about the river at my own back door and I couldn't name half the leaves. Will you help me fill these pages?"
                : "Keep a sketch of each find. You can send the crop to market and still bring me the drawing. Once we've named four together, try working from the plates on your own.";
            if (book.Rank == 4)
            {
                greeting = "Twelve names, in your own hand. When the children ask who mapped this valley, I'll show them the mud on the back of your book.";
            }
            Paragraph("story", greeting, 252);
            Paragraph("progress", TinyFarmGame.GuideLesson(book), 364, true);
            Paragraph("where", near ? "Rowan is here. Ask her to check any sketch for free."
                : "Find Rowan in the yellow cape north of Riverside.", 414);
            if (pending == 0)
            {
                primary = "First plate";
            }
        }
        else
        {
            var entry = book.Find(patch.Item.Id);
            var note = TinyFarmNaturalist.Notes(patch.Item.Id);
            var place = game.Definitions.Scenes.Get(patch.Node.Scene).Name;
            Label("plate", $"PLATE   {game.GuideIndex:00}   /   12", 91, 489, 320, true);
            Label("habitat", place, 91, 522, 320);
            Label("species", TinyFarmNaturalist.Name(state, patch.Item), 474, 193, 690, true, TextSize.H1);
            string seasons = patch.Seasons == WildSeason.All ? "All seasons" : patch.Seasons.ToString();
            Label("season", $"{seasons}    /    {WildGrowth.Observe(state, patch).Stage} today", 474, 245, 695);
            if (entry is { Gathered: > 0 })
            {
                var first = TinyFarmCalendar.Date(entry.First);
                var last = TinyFarmCalendar.Date(entry.Last);
                var weather = WildWeather.At(patch.Node.Scene, entry.Last);
                string sky = weather.AfterRain ? "after rain" : "clear";
                if (TinyFarmCalendar.Rains(entry.Last))
                {
                    sky = "rain";
                }
                Label("dates", $"First Y{first.Year} {first}   /   Last Y{last.Year} {last}, {weather.Temperature} C, {sky}", 474, 285, 700);
                Label("best", $"{entry.Gathered} gathered   /   Last {entry.LastGrade}   /   Best {entry.Best}", 474, 322, 690, true);
            }
            else
            {
                Paragraph("empty", $"Gather a sample in {place} to record the date and quality.", 290, true);
            }
            if (entry?.Known == true)
            {
                Paragraph("notes", "Rowan   /   " + note.Note, 366);
            }
            else if (entry is null)
            {
                Paragraph("notes", "No sketch yet. Look for the shape in the picture. Leave thin patches to recover for a better pick.", 366);
            }
            else if (near || book.Rank < 2)
            {
                Paragraph("notes", near ? "Rowan   /   Let's see what you found. I'll write its name beside your sketch."
                    : "Sketch saved. Meet Rowan in Bramble Glade to confirm the name before cooking, eating or gifting.", 366);
                primary = near ? "Ask Rowan" : "Find Rowan";
            }
            else
            {
                Paragraph("notes", "Which feature matches the drawing? Choose one to identify the specimen, or let Rowan check it at camp.", 366);
                primary = note.First;
                alternative = note.Second;
                help = "ENTER    First feature       X    Second feature       UP / DOWN    Turn page       ESC    Close";
            }
        }
        if (introduction)
        {
            primary = "Join survey";
        }
        Button(AlmanacButton.Previous, "Prev", 472, 98);
        Button(AlmanacButton.Next, "Next", 579, 98);
        if (alternative is null)
        {
            Button(AlmanacButton.Index, "Cover", 686, 109);
            Button(AlmanacButton.Primary, primary, 862, 310, true);
        }
        else
        {
            Button(AlmanacButton.Primary, primary, 693, 214, true);
            Button(AlmanacButton.Alternative, alternative, 916, 256);
        }
        string notice = game.AlmanacNotice;
        if (notice.Length == 0)
        {
            notice = patch is null ? "Shipping bonus per find    /    Choice +1c    /    Prime +2c" : TinyFarmGame.GuideLesson(book);
        }
        Label("notice", notice, 77, 588, 1110, true);
        Label("help", help, 77, 630, 1120);

        void Panel(string id, int x, int y, int w, int h, uint color)
        {
            nodes.Add(StandardUI.Panel(x, y, w, h, id: key.Child(id), style: TinyFarmUiTheme.Panel(color)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Paragraph(string id, string text, int y, bool gold = false)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 695, id: key.Child(id),
                foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer), 474, y));
        }

        void Button(AlmanacButton action, string text, int x, int width, bool selected = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Almanac[action], x, 490, width,
                style: TinyFarmUiTheme.Button(selected: selected)));
        }
    }
}
