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
    private static void Cellar(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("cellar");
        var state = game.State;
        int day = TinyFarmCommerce.Today(state);
        var cellar = TinyFarmCellar.Progress(state);
        var batch = cellar.Get(game.Vessel);
        var stage = TinyFarmCellar.Stage(batch, day);
        var recipe = TinyFarmCellar.Recipes[(int)game.Pickling];
        bool here = state.CurrentScene == TinyFarmCellar.Room;
        int start = batch?.Packed ?? day;
        int first = start + recipe.YoungDay;
        var preview = game.CellarPreview;
        int finish = start + TinyFarmCultures.MatureDay(preview);
        string notice = "";
        string story = "One crock makes one jar. Choose your starter in Cultures.";
        string verb = "Pack crock " + (game.Vessel + 1);
        string detail = string.Join("  ", recipe.Inputs.Select(input =>
            $"{input.Count} {game.Definitions.Item(input.Product).Name} ({state.ProductCount(TinyFarmIds.Player, input.Product)})"));
        if (batch is not null)
        {
            detail = $"Batch {batch.Number}   /   Packed {Stamp(start)}";
            switch (stage)
            {
                case CrockStage.Working:
                    story = "Bubbles gather at the rim. Check back at dawn. This crock can wait while you work outside.";
                    verb = "Fermenting";
                    break;
                case CrockStage.Young:
                    story = recipe.FirstTaste;
                    verb = "Take " + recipe.Young.Name;
                    notice = $"Take the young jar now or leave it until {Stamp(finish)} for {recipe.Mature.Name}.";
                    break;
                case CrockStage.Mature:
                    story = recipe.Finish;
                    verb = "Take " + recipe.Mature.Name;
                    notice = "Fully mature. Leave this jar here as long as you like.";
                    break;
            }
        }
        if (here && game.CellarNotice.Length > 0)
        {
            notice = game.CellarNotice;
        }
        if (!here)
        {
            notice = "Reading from afar. Use E at the hatch on the right side of the farmhouse to work downstairs.";
        }
        else if (notice.Length == 0)
        {
            notice = $"Today   {Stamp(day)}     LEFT / RIGHT   Crock     UP / DOWN   Recipe     X   Pages     ENTER   Confirm";
        }

        Panel("frame", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Button(CellarButton.Fruit, "Fruit P", 62, 57, 91);
        Button(CellarButton.Brews, "Brews V", 158, 57, 91);
        Button(CellarButton.Crocks, "Crocks", 254, 57, 83);
        Button(CellarButton.Cultures, "Cultures", 342, 57, 99);
        Button(CellarButton.Journal, "Tastings", 446, 57, 99);
        Button(CellarButton.Vault, "Vault B", 550, 57, 91);
        Button(CellarButton.Master, "Master H", 646, 57, 99);
        Button(CellarButton.Circle, "Table T", 750, 57, 91);
        Button(CellarButton.Grand, "Grand G", 846, 57, 91);
        if (TinyFarmDairy.Enabled(state))
        {
            Button(CellarButton.Dairy, "Milk Y", 942, 57, 83);
        }
        int xp = TinyFarmCultures.Experience(state);
        Label("count", $"Lv{TinyFarmCultures.Level(xp)} {xp}XP", 1034, 68, 107, true);
        nodes.Add(StandardUI.Button("ESC", TinyFarmUiActions.Close, 1142, 57, 61, style: TinyFarmUiTheme.Button()));
        if (game.BookPage == CellarPage.Dairy)
        {
            MilkAndRennet(nodes, game);
            return;
        }
        if (game.BookPage == CellarPage.Grand)
        {
            GrandVintage(nodes, game, measurer);
            return;
        }
        if (game.BookPage == CellarPage.Circle)
        {
            CirclePage(nodes, game, measurer);
            return;
        }
        if (game.BookPage == CellarPage.Master)
        {
            MasterPage(nodes, game, measurer);
            return;
        }
        if (game.BookPage == CellarPage.Vault)
        {
            VaultPage(nodes, game, measurer);
            return;
        }
        if (game.BookPage == CellarPage.Fruit)
        {
            FruitPage(nodes, game, measurer);
            return;
        }
        if (game.BookPage == CellarPage.Brews)
        {
            BrewingPage(nodes, game, measurer);
            return;
        }
        if (game.BookPage != CellarPage.Crocks)
        {
            TastingPage(nodes, game, measurer);
            return;
        }
        for (int i = 0; i < TinyFarmCellar.Capacity; i++)
        {
            string label = TinyFarmCellar.Stage(cellar.Get(i), day).ToString();
            Button((CellarButton)i, $"{i + 1}   /   {label}", 69 + i * 232, 115, 222);
        }
        string[] names = ["Turnip", "Radish", "Carrot", "Cabbage", "Beans", "Peppers"];
        for (int i = 0; i < names.Length; i++)
        {
            bool locked = batch is not null && (int)game.Pickling != i;
            Button(CellarButton.Turnip + i, names[i], 69 + i * 116, 569, 108, locked);
        }
        Panel("page", 775, 115, 427, 500, 0x263E39FF);
        Label("title", recipe.Name, 801, 142, 270, true, TextSize.H1);
        string status = "Needed (in bag)";
        if (batch is not null)
        {
            string unit = day - start == 1 ? "dawn" : "dawns";
            status = $"{stage}   /   {day - start} {unit}";
        }
        Label("state", status, 801, 198, 260);
        Label("supplies", detail, 801, 239, 380, true);
        Outcome("young", recipe.Young, first, 288, stage == CrockStage.Young);
        Outcome("mature", recipe.Mature, finish, 365, stage == CrockStage.Mature);
        Label("starter", $"{TinyFarmMaster.StarterFor(preview.Culture, preview.Craft).Name} / {preview.Style} / {preview.Grade}", 801, 438, 380, true);
        Paragraph("story", story, 472);
        Button(CellarButton.Primary, verb, 801, 552, 376, !here || stage == CrockStage.Working);
        Label("notice", notice, 76, 636, 1120, game.CellarNotice.Length > 0);

        static string Stamp(int day)
        {
            var date = TinyFarmCalendar.Date(day);
            return $"Y{date.Year} {date}";
        }

        void Outcome(string id, ItemDefinition jar, int due, int y, bool ready)
        {
            int value = TinyFarmMarket.NextPrice(state, jar);
            string label = id == "young" ? "Young" : "Mature";
            Label(id, $"{label}  {jar.Name}  /  {value}c", 801, y, 376, true);
            string timing = ready ? "Ready now" : Stamp(due);
            if (stage == CrockStage.Mature && id == "young")
            {
                timing = "Passed";
            }
            Label(id + "-due", $"{timing}    {jar.Food!.HealthRestore} HP  {jar.Food.SpiritRestore} SP", 801, y + 29, 376);
        }

        void Button(CellarButton button, string text, int x, int y, int width, bool disabled = false)
        {
            bool active = (int)button == game.Vessel || button == CellarButton.Turnip + (int)game.Pickling
                || button == CellarButton.Primary
                || button == CellarButton.Brews && game.BookPage == CellarPage.Brews
                || button == CellarButton.Dairy && game.BookPage == CellarPage.Dairy
                || button == CellarButton.Grand && game.BookPage == CellarPage.Grand
                || button == CellarButton.Circle && game.BookPage == CellarPage.Circle
                || button == CellarButton.Master && game.BookPage == CellarPage.Master
                || button == CellarButton.Vault && game.BookPage == CellarPage.Vault
                || button == CellarButton.Fruit && game.BookPage == CellarPage.Fruit
                || game.BookPage < CellarPage.Brews && button == CellarButton.Crocks + (int)game.BookPage;
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Cellar[button], x, y, width, disabled: disabled,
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
}
