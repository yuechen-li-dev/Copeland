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
    private static void TastingPage(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("tastings");
        var state = game.State;
        var cellar = TinyFarmCellar.Progress(state);
        bool journal = game.BookPage == CellarPage.Journal;
        bool packed = cellar.Get(game.Vessel) is not null;
        var note = game.CurrentNote;
        var batch = game.CellarPreview;
        if (journal && note is not null)
        {
            batch = note.Batch;
        }
        var recipe = TinyFarmCellar.Recipes[(int)batch.Recipe];
        int level = TinyFarmCultures.Level(TinyFarmCultures.Experience(state));
        int count = TinyFarmCultures.Count(state);
        bool known = TinyFarmCultures.Known(state, game.ViewedStarter);
        bool single = journal && (cellar.Book?.Notes.Count ?? 0) < 2;
        string heading = $"Starter   {(int)game.ViewedStarter + 1} / {count}";
        string verb = "Back to crocks";
        string hint = "LEFT / RIGHT   Browse    X   Pages     ENTER   Back to crocks";
        nodes.Add(StandardUI.Panel(775, 115, 427, 500, id: key.Child("page"),
            style: TinyFarmUiTheme.Panel(0x263E39FF)));

        if (journal)
        {
            heading = "Tasting journal";
            if (note is null)
            {
                Label("title", "First impressions", 801, 143, 380, true, TextSize.H1);
                Paragraph("story", "Lift a jar to record its flavour. Bram pays 3c for a taste that meets both gold marks. Keep the whole jar.", 217);
                Paragraph("grade", "Grow level 2 seeds or enrich healthy soil for Choice produce. Do both for Prime. Look for more aroma and sweetness.", 365);
                Label("details", "The last 24 tastings will appear here.", 85, 581, 652, true);
            }
            else
            {
                heading = $"Tasting   {game.NoteIndex + 1} / {cellar.Book!.Notes.Count}";
                var jar = TinyFarmCellar.Ready(batch, note.Lifted)!;
                Label("title", jar.Name, 801, 135, 380, true, TextSize.H1);
                string start = Stamp(batch.Packed);
                Label("dates", $"#{batch.Number}  {start} to {Stamp(note.Lifted)}", 801, 196, 380);
                bool mature = TinyFarmCellar.Stage(batch, note.Lifted) == CrockStage.Mature;
                Paragraph("story", mature ? recipe.Finish : recipe.FirstTaste, 238);
                Profile(note, null);
                string mark = note.Tip > 0 ? $"Earned   +{note.Tip}c" : "Strive for both marks";
                Label("earned", $"+{note.XP} XP     /     {mark}", 801, 500, 382, true);
                var source = TinyFarmMaster.StarterFor(batch.Culture, batch.Craft);
                Label("details", $"{source.Keeper}'s {source.Name}   /   {batch.Grade}   /   {batch.Style}   /   {note.Lifted - batch.Packed} d", 85, 581, 666, true);
            }
        }
        else
        {
            var craft = TinyFarmMaster.Capture(state, game.ViewedStarter, false);
            var starter = TinyFarmMaster.StarterFor(game.ViewedStarter, craft);
            int found = Enum.GetValues<JarCulture>().Count(id => TinyFarmCultures.Known(state, id));
            heading = $"{starter.Keeper}     /     {(int)game.ViewedStarter + 1} of {count}";
            Label("title", starter.Name, 801, 135, 390, true, TextSize.H1);
            string status = known ? $"Owned {found}/{count}" : "Locked";
            Label("source", $"{status} / {recipe.Name} / {batch.Grade}", 801, 196, 382);
            Paragraph("story", known ? starter.Letter : starter.Hint, 234);
            var trial = batch with { Culture = game.ViewedStarter, Craft = craft };
            int finish = TinyFarmCultures.MatureDay(trial);
            var young = TinyFarmCultures.Taste(trial, trial.Packed + recipe.YoungDay);
            var mature = TinyFarmCultures.Taste(trial, trial.Packed + finish);
            Profile(young, mature);
            Label("pay", $"Young  +{young.XP} XP  {young.Tip}c     Mature  +{mature.XP} XP  {mature.Tip}c", 801, 500, 380, true);
            if (packed)
            {
                Label("details", $"Trial for #{batch.Number}  /  {batch.Style}  /  Sealed with {TinyFarmMaster.StarterFor(batch.Culture, batch.Craft).Name}", 78, 580, 674, true);
            }
            else
            {
                Button(CellarButton.Style, $"Method  /  {game.Method}", 69, 569, 338, level == 1);
                Button(CellarButton.Grade, game.SaveBest ? "Produce  /  Save best" : "Produce  /  Best first", 417, 569, 340);
                verb = known ? "Use this combination" : "Starter needed";
                string next = level switch
                {
                    1 => $"Quick at {TinyFarmCultures.QuickAt} XP",
                    2 => $"Slow at {TinyFarmCultures.SlowAt} XP",
                    _ => "All methods learned"
                };
                hint = $"LEFT / RIGHT   Starter     UP   Method     DOWN   Produce     ENTER   Choose     X   Pages     {next}";
            }
        }
        Label("heading", heading, 315, 125, 285, true);
        Button(CellarButton.Previous, "Previous", 69, 115, 163, single);
        Button(CellarButton.Next, "Next", 594, 115, 163, single);
        Button(CellarButton.Primary, verb, 801, 552, 376, !journal && !packed && !known);
        Label("hint", hint, 76, 636, 1125);

        void Profile(Tasting first, Tasting? second)
        {
            int[] goals = TinyFarmCultures.Goal(batch.Recipe).Scores();
            int[] left = first.Profile.Scores();
            int[]? right = second?.Profile.Scores();
            string young = journal ? "Taste" : $"Young {first.Lifted - batch.Packed}d";
            Label("goal", "Bram  +3c", 801, 305, 132, true);
            Label("young", young, 951, 305, 98, true);
            if (second is not null)
            {
                Label("mature", $"Mature {second.Lifted - batch.Packed}d", 1070, 305, 102, true);
            }
            string[] names = ["Sweetness", "Acidity", "Body", "Aroma"];
            for (int i = 0; i < names.Length; i++)
            {
                int y = 345 + i * 36;
                string target = goals[i] == 0 ? "" : $"  {goals[i]}+";
                Label("axis-" + i, names[i] + target, 801, y, 148, goals[i] > 0);
                Meter("a-" + i, left[i], goals[i], 951, y);
                if (right is not null)
                {
                    Meter("b-" + i, right[i], goals[i], 1070, y);
                }
            }
        }

        void Meter(string id, int score, int goal, int x, int y)
        {
            bool hit = goal > 0 && score >= goal;
            uint ink = hit ? 0xF9C567FF : 0xA9D8BAFF;
            for (int i = 0; i < 5; i++)
            {
                nodes.Add(StandardUI.Panel(x + 14 * i, y + 7, 11, 11, id: key.Child(id + "-" + i),
                    style: TinyFarmUiTheme.Panel(i < score ? ink : 0x405A53FF)));
            }
            Label(id, score.ToString(), x + 77, y, 24, hit);
        }

        static string Stamp(int day)
        {
            var date = TinyFarmCalendar.Date(day);
            return $"Y{date.Year} {date}";
        }

        void Button(CellarButton button, string text, int x, int y, int width, bool disabled = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Cellar[button], x, y, width, disabled: disabled,
                style: TinyFarmUiTheme.Button(selected: button == CellarButton.Primary && !disabled, disabled: disabled)));
        }

        void Label(string id, string text, int x, int y, int w, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, w, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Paragraph(string id, string text, int y)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 375, id: key.Child(id),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), 801, y));
        }
    }
}
