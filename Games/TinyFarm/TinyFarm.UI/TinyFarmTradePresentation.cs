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
    private static void Trade(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("trade");
        var state = game.State;
        var book = TinyFarmCommerce.Progress(state);
        int today = TinyFarmCommerce.Today(state);
        var rows = game.TradeRows;
        var offer = rows[game.TradeIndex];
        int coins = state.Actor(TinyFarmIds.Player).Money;
        Panel("book", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("heading", "WILLOWMERE   /   MARKET", 76, 58, 516, true, TextSize.H1);
        Label("date", $"{TinyFarmCalendar.Date(today)}     {TinyFarmCommerce.Clock(state.Minute)}", 636, 68, 230);
        Label("purse", $"{coins} coins", 881, 68, 145, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1032, 57, 168, style: TinyFarmUiTheme.Button()));

        string[] titles = ["Store", "Crops", "Mill", "Smithy", "Tavern", "Jobs", "Crock", "Butcher", "Guild", "Smoke"];
        var pages = game.TradePages;
        int tab = 1146 / pages.Length;
        for (int index = 0; index < pages.Length; index++)
        {
            var page = pages[index];
            nodes.Add(StandardUI.Button(titles[(int)page], TinyFarmUiActions.Shops[page],
                68 + index * tab, 114, tab - 10, style: TinyFarmUiTheme.Button(selected: game.ShopPage == page)));
        }

        if (game.ShopPage == TradePage.Butcher)
        {
            ProvisionCounter(nodes, game, measurer);
            return;
        }

        Panel("picture", 68, 167, 340, 411, 0x25483DFF);
        var counter = TinyFarmCommerce.Counter(game.ShopPage);
        string host = counter is null ? "Willowmere Square" : $"{state.Actor(counter.Keeper).Name}   /   {counter.Name}";
        string hours = counter?.Hours ?? $"{book.Completed} commissions filled";
        if (game.ShopPage == TradePage.Crock)
        {
            host = "Farmhouse pantry";
            hours = "One jar overnight";
        }
        if (game.ShopPage == TradePage.Smoke)
        {
            host = "The Smoke Yard";
            hours = "Open day and night";
        }
        if (game.ShopPage == TradePage.Guild)
        {
            host = "Hilda   /   Game counter";
        }
        Label("host", host, 91, 509, 300, true);
        Label("hours", hours, 91, 540, 300);

        int spacing = Math.Clamp(410 / rows.Count, 37, 51);
        bool paged = rows.Count > 11;
        int first = paged ? game.TradeIndex / 10 * 10 : 0;
        int end = paged ? Math.Min(first + 10, rows.Count) : rows.Count;
        if (paged)
        {
            string label = end < rows.Count ? "More stock  >" : "<  First page";
            int target = end < rows.Count ? end : 0;
            nodes.Add(StandardUI.Button(label, TinyFarmUiActions.Offers[target], 428, 543, 334,
                style: TinyFarmUiTheme.Button()));
        }
        for (int i = first; i < end; i++)
        {
            var row = rows[i];
            string price = row.Coins == 0 ? "" : $"     {row.Coins:+0;-0}c";
            nodes.Add(StandardUI.Button(row.Label + price, TinyFarmUiActions.Offers[i],
                428, 171 + (i - first) * spacing, 334, style: TinyFarmUiTheme.Button(selected: game.TradeIndex == i)));
        }
        if (game.ShopPage == TradePage.Guild)
        {
            var guild = TinyFarmGuild.Progress(state);
            Label("log", "GUILD REGISTER", 442, 491, 317, true);
            Label("trips", $"Sales {guild.Sales}    Expeditions {guild.Trips}", 442, 535, 317);
        }
        if (game.ShopPage == TradePage.Smoke)
        {
            var guild = TinyFarmGuild.Progress(state);
            Label("houses", "FIRE WATCH", 442, 406, 317, true);
            Label("alder", "Alder    " + TinyFarmGuild.Rack(today, guild.Alder, 1), 442, 451, 317);
            Label("oak", "Oak       " + TinyFarmGuild.Rack(today, guild.Oak, 2), 442, 494, 317);
            Label("pantry", $"Guard   {guild.Guard}", 442, 538, 317);
        }
        if (game.ShopPage == TradePage.Board)
        {
            var job = TinyFarmCommerce.Commission(state, game.Definitions);
            string client = state.Actor(job.Client).Name;
            int points = TinyFarmFriendships.Get(state, job.Client).Points;
            if (book.PaidDay == today)
            {
                Label("client", $"A note from {client}", 441, 248, 310, true);
                Label("pay", $"{job.Reward} coins received", 441, 285, 310);
                Label("friend", $"{TinyFarmFriendships.Rank(points)}   {points}/{TinyFarmFriendships.Maximum}", 441, 325, 310);
            }
            else
            {
                int gain = Math.Min(2, TinyFarmFriendships.Maximum - points);
                string bonus = gain > 0 ? $"   /   +{gain} friendship" : "";
                Label("client", $"For {client}", 441, 248, 310, true);
                Label("pay", $"{job.Reward} coins{bonus}", 441, 285, 310);
                int start = book.AcceptedDay == 0 ? today : book.AcceptedDay;
                var last = TinyFarmCalendar.Date(start + TinyFarmCommerce.CommissionDays - 1);
                Label("due", $"Deliver by {last}", 441, 325, 310);
                Label("active", book.AcceptedDay == 0 ? "One job at a time" : "Accepted   /   In progress",
                    441, 381, 310, true);
            }
        }
        if (game.ShopPage == TradePage.Mill && (TinyFarmGold.Wave(state) > 0 || TinyFarmProvisioner.Enabled(state)))
        {
            if (rows.Count <= 6)
            {
                Label("mill", "WILLOW MILL", 442, 490, 312, true);
                Label("millHint", "Collect here, even after hours.", 442, 529, 320);
            }
        }
        else if (game.ShopPage == TradePage.Tavern && rows.Count > 6)
        {
            if (rows.Count == 7)
            {
                Label("house", "U   Table with Bram", 442, 550, 312, true);
            }
        }
        else if (game.ShopPage == TradePage.Tavern && rows.Count > 3)
        {
            Label("house", "FROM YOUR FARM", 442, 481, 312, true);
            Label("houseHint", "U   Table with Bram", 442, 523, 312);
        }
        else if (game.ShopPage is TradePage.Mill or TradePage.Forge or TradePage.Tavern)
        {
            Label("pantry", "IN YOUR BAG", 442, 380, 312, true);
            Label("wheat", $"Wheat sacks      {Held(TinyFarmCommerce.Wheat)}", 442, 422, 312);
            Label("flour", $"Bags of flour     {Held(TinyFarmCommerce.Flour)}", 442, 459, 312);
            Label("pies", $"Mill pies            {Held(TinyFarmCommerce.Pie)}", 442, 496, 312);
        }

        Panel("detail", 781, 167, 422, 411, 0x1F4037FF);
        Label("name", offer.Label, 804, 190, 374, true, TextSize.H1);
        Paragraph("details", offer.Details, 243);
        int line = 354;
        foreach (var input in offer.Inputs)
        {
            string item = game.Definitions.Item(input.Product).Name;
            Label(item, $"{item}     {Held(input.Product)} / {input.Count} needed", 805, line, 370);
            line += 31;
        }
        if (offer.Inputs.Count < 3 && offer.Output is ProductId product)
        {
            Label("owned", $"In bag     {Held(product)}", 805, line, 370);
        }
        else if (offer.Intent.Action == TradeAction.Accept && book.PaidDay != today)
        {
            Label("owned", $"In bag     {Held(offer.Intent.Product!.Value)}", 805, line, 370);
        }

        string? blocked = game.TradeBlock(offer);
        string verb = offer.Verb;
        int wait = TinyFarmCommerce.WaitMinutes(state, offer.Intent.Action);
        if (wait > 0)
        {
            verb = $"Wait {wait} min";
        }
        else if (offer.Coins != 0)
        {
            verb += $"     {offer.Coins:+0;-0}c";
        }
        if (blocked is not null)
        {
            Paragraph("blocked", blocked, 451, true);
        }
        bool disabled = blocked is not null && wait == 0;
        nodes.Add(StandardUI.Button(verb, TinyFarmUiActions.Primary, 805, 513, 372, disabled: disabled,
            style: TinyFarmUiTheme.Button(selected: !disabled, disabled: disabled)));
        string notice = game.TradeNotice;
        if (notice.Length == 0 && book.MillReady > 0)
        {
            string order = TinyFarmProcessing.Find(state.Slice?.Gold?.MillProduct)?.Name ?? "Flour";
            notice = book.MillReady <= state.Minute ? $"{order} ready at Willow Mill."
                : $"Willow Mill   /   {order} ready at {TinyFarmCommerce.Clock(book.MillReady)}";
        }
        Label("notice", notice, 77, 598, 1118, true);
        Label("help", "LEFT / RIGHT   Shop       UP / DOWN   Select       ENTER   Confirm       C   Check rounds in town", 77, 637, 1118);

        int Held(ProductId id) => state.ProductCount(TinyFarmIds.Player, id);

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
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 374, id: key.Child(id),
                foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer), 805, y));
        }
    }
}
