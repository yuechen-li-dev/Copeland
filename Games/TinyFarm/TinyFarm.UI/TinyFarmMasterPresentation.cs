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
    private static void MasterPage(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("master");
        var state = game.State;
        var book = TinyFarmMaster.Progress(state);
        int xp = TinyFarmCultures.Experience(state);
        int day = TinyFarmCommerce.Today(state);
        int coins = state.Actor(TinyFarmIds.Player).Money;
        int index = game.MasterIndex;
        bool here = state.CurrentScene == TinyFarmMaster.Room;
        string[] tabs = ["House culture", "Equipment", "Specialization", "Ice bath", "Forecast"];
        for (int i = 0; i < tabs.Length; i++)
        {
            var tab = CellarButton.House + i;
            Button(tab, tabs[i], 69 + i * 228, 115, 219, tab == game.MasterTab);
        }
        nodes.Add(StandardUI.Panel(746, 170, 456, 445, id: key.Child("page"),
            style: TinyFarmUiTheme.Panel(0x263E39FF)));
        Button(CellarButton.Previous, "Prev", 69, 519, 86, false, game.MasterCount < 2);
        Button(CellarButton.Next, "Next", 641, 519, 86, false, game.MasterCount < 2);
        string title;
        string selection;
        string description;
        string detail;
        string subtitle;
        string action;
        string note;
        switch (game.MasterTab)
        {
            case CellarButton.House when book.Line is null:
                var root = TinyFarmMaster.Roots[index];
                title = root.Name;
                selection = $"Starter {index + 1} of 3   /   {root.Name}";
                subtitle = "A new line from Bram's jar";
                description = root.Letter;
                detail = "Choose one permanent house culture. Each jar or vat you finish with it helps you develop new traits.";
                action = xp < TinyFarmMaster.FoundXP ? "Earn 2 XP to begin" : "Found " + root.Name;
                note = "Free after your first tasting. Other starters stay available.";
                break;
            case CellarButton.House:
                var line = book.Line!;
                int next = TinyFarmMaster.Next(line);
                var trait = (CultureTrait)(index + 1);
                bool learned = line.Traits().Contains(trait);
                title = TinyFarmMaster.Roots[line.Root].Name;
                selection = $"Trait {index + 1} of 4   /   {trait}";
                subtitle = $"Generation {line.Generation + 1}   /   {book.Batches} batches";
                description = $"House bonuses\n{Taste(line.Change())}";
                detail = $"Train {trait} for a permanent +1 on future house batches. Each trait can be learned once.";
                action = "Train " + trait;
                note = $"Next generation at {next} finished house batches.";
                if (next == 0)
                {
                    action = "Line established";
                    detail = "Your house culture is fully developed. Look for its name in Cultures, the brew log and vintage labels.";
                    note = "The fourth generation passes down all three traits.";
                }
                else if (learned)
                {
                    action = "Already learned";
                }
                else if (book.Batches < next)
                {
                    action = $"Finish {next - book.Batches} more";
                }
                break;
            case CellarButton.Equipment:
                var tool = TinyFarmMaster.Tools[index];
                int installed = book.Installed((CellarTool)index);
                title = tool.Name;
                selection = $"Upgrade {index + 1} of 3   /   {tool.Name}";
                subtitle = $"Workshop   /   {coins}c available";
                description = tool.Detail;
                detail = $"Requires {tool.Experience} Cellarmanship XP. One payment of {tool.Fee}c equips the whole cellar.";
                note = "Installed tools stay with the farm. Sealed batches keep their dates.";
                action = xp < tool.Experience ? $"Need {tool.Experience} XP" : $"Install   /   {tool.Fee}c";
                if (installed > 0)
                {
                    action = "Installed";
                    detail = $"In use since {Stamp(installed)}.";
                }
                break;
            case CellarButton.Trade:
                var trade = (CellarTrade)(index + 1);
                title = trade.ToString();
                selection = $"Trade {index + 1} of 3   /   {trade}";
                subtitle = $"Current   {book.Trade}   /   {coins}c available";
                description = TinyFarmMaster.Trades[(int)trade];
                detail = "The first choice is free at 10 XP. After seven dawns, change trades for 8c. Only one can be active.";
                note = "New work follows your trade. Existing batches keep their bonuses.";
                action = book.Chosen == 0 ? "Choose " + trade : "Change trade   /   8c";
                if (xp < TinyFarmMaster.TradeXP)
                {
                    action = "Earn 10 XP";
                }
                else if (trade == book.Trade)
                {
                    action = "Current trade";
                }
                else if (trade == CellarTrade.Vintner && book.Bath == 0)
                {
                    action = "Install the ice bath";
                }
                else if (book.Chosen > 0 && day < book.Chosen + TinyFarmMaster.ReviewDays)
                {
                    action = $"Change {Stamp(book.Chosen + TinyFarmMaster.ReviewDays)}";
                }
                break;
            case CellarButton.Ice:
                var vault = TinyFarmVault.Progress(state);
                int[] choices = game.ColdChoices(vault);
                var plan = book.Cooling ?? new ColdFinish(day, book.Trade == CellarTrade.Vintner);
                title = "Cold finish";
                selection = "No eligible bottles";
                subtitle = "One bottle at a time";
                description = "Bring a single unchilled bottle in your bag. Take it off the rack first. Blends cannot go on ice.";
                detail = book.Bath == 0
                    ? "Install the ice bath in Equipment. You can chill a young bottle or a barrel reserve."
                    : "The bath is empty. Bottle a finished vat or take a vintage out of storage.";
                note = "A cold finish adds aroma. The original lot and vintage remain.";
                action = "Bring a bottle";
                if (choices.Length > 0)
                {
                    var bottle = vault.Bottles[choices[index]];
                    title = bottle.Name;
                    selection = $"Lot {bottle.Lot}   /   {bottle.First.Year}   {bottle.Name}";
                    subtitle = $"{bottle.Price}c now   /   {bottle.Price + plan.Premium}c finished";
                    int aroma = TinyFarmVault.Taste(bottle).Aroma;
                    description = $"Aroma {aroma} to {Math.Min(5, aroma + 1)}   /   {plan.Due - plan.Started} dawns";
                    detail = $"Ready {Stamp(plan.Due)}. A finished bottle stays on ice until you take it.";
                    action = "Put one on ice";
                    if (book.Cooling is not null)
                    {
                        action = day < plan.Due ? $"{plan.Due - day} dawns left" : "Collect bottle";
                    }
                }
                if (book.Bath == 0)
                {
                    action = "Install the ice bath";
                }
                break;
            default:
                title = "Tasting forecast";
                selection = "Bram's tasting marks";
                subtitle = $"Cellarmanship   /   {xp} XP";
                description = "Compare every starter and method you know. Find the quickest way to hit the most marks.";
                detail = "Keep making pickles and brewing. The guide opens at 10 XP.";
                note = "Uses the best grade in your bag or Standard if missing.";
                action = "Earn 10 XP";
                if (game.Forecast is { } forecast)
                {
                    title = forecast.Product;
                    selection = $"Recipe {index + 1} of {game.MasterCount}   /   {forecast.Finish}";
                    var starter = TinyFarmMaster.StarterFor(forecast.Culture, forecast.Craft);
                    subtitle = $"{starter.Name}   /   {forecast.Method}";
                    description = $"{forecast.Grade}   /   {forecast.Days} dawns   /   +{forecast.Coins}c\n{Taste(forecast.Taste)}";
                    detail = $"Bram wants {Targets(forecast.Target)}. Start today and finish on {Stamp(day + forecast.Days)}.";
                    action = $"{forecast.Marks()} of 2 marks";
                }
                break;
        }

        Label("title", title, 770, 192, 413, true, TextSize.H1);
        Label("sub", subtitle, 770, 249, 413);
        Paragraph("summary", description, 301, true);
        Paragraph("detail", detail, 413, false);
        Label("selection", selection, 174, 529, 462, true);
        Label("note", note, 70, 579, 660);
        Button(CellarButton.Primary, action, 770, 552, 408, true, !here || game.MasterWork() is null);
        string hint = "UP / DOWN   Page     LEFT / RIGHT   Choice     ENTER   Confirm     H   Crocks";
        if (!here)
        {
            hint = "Visit the snowflake door on the left of the cellar to make changes.   UP / DOWN   Page";
        }
        Label("hint", game.CellarNotice.Length > 0 ? game.CellarNotice : hint, 75, 635, 1120, true);

        static string Stamp(int date) => $"Y{TinyFarmCalendar.Date(date).Year} {TinyFarmCalendar.Date(date)}";

        static string Taste(Flavour taste) =>
            $"Sweet {taste.Sweetness}   Acid {taste.Acidity}   Body {taste.Body}   Aroma {taste.Aroma}";

        static string Targets(Flavour taste)
        {
            string[] names = ["sweetness", "acidity", "body", "aroma"];
            int[] scores = taste.Scores();
            return string.Join(" and ", Enumerable.Range(0, scores.Length)
                .Where(i => scores[i] > 0).Select(i => $"{names[i]} {scores[i]}+"));
        }

        void Button(CellarButton button, string text, int x, int y, int width, bool selected, bool disabled = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Cellar[button], x, y, width, disabled: disabled,
                style: TinyFarmUiTheme.Button(selected: selected && !disabled, disabled: disabled)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Paragraph(string id, string text, int y, bool gold)
        {
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                var paragraph = StandardUI.Paragraph(lines[i], 406, id: key.Child(id + i),
                    foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer);
                nodes.Add(StandardUI.Place(paragraph, 770, y + 36 * i));
            }
        }
    }
}
