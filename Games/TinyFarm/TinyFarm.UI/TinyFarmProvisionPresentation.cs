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
    private static void ProvisionCounter(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("cleaver");
        var state = game.State;
        var ledger = TinyFarmProvisioner.Ledger(state);
        var stock = TinyFarmProvisioner.Stock;
        var rows = game.TradeRows;
        var selected = stock[game.TradeIndex];
        var buy = rows[game.TradeIndex];
        var trade = game.FeedOffer;
        int feed = TinyFarmProvisioner.FeedCount(state);
        nodes.Add(StandardUI.Panel(68, 167, 340, 414, id: key.Child("picture"),
            style: TinyFarmUiTheme.Panel(0x25483DFF)));
        nodes.Add(StandardUI.Panel(781, 167, 422, 414, id: key.Child("detail"),
            style: TinyFarmUiTheme.Panel(0x1F4037FF)));
        Label("shop", "The Salt & Cleaver", 89, 463, 312, true, TextSize.H1);
        Label("hours", "Hilda   /   " + TinyFarmProvisioner.Counter.Hours, 92, 513, 300);
        int daysLeft = ledger.Week * 7 - TinyFarmCommerce.Today(state);
        string departure = daysLeft == 0 ? "Leaves tonight" : $"Leaves in {daysLeft}d";
        Label("wagon", $"Wagon {ledger.Portions}/{TinyFarmProvisioner.Target}   {departure}", 92, 548, 312, true);

        string[] sections = ["UPLAND CUTS", "THE DAIRY", "EGGS & SMOKEHOUSE"];
        for (int i = 0; i < rows.Count; i++)
        {
            int top = 174 + i / 4 * 139;
            if (i % 4 == 0)
            {
                Label("shelf-" + i, sections[i / 4], 437, top, 330, true);
            }
            int x = 427 + i % 2 * 175;
            int y = top + 34 + i % 4 / 2 * 46;
            nodes.Add(StandardUI.Button(rows[i].Label, TinyFarmUiActions.Offers[i], x, y, 167,
                style: TinyFarmUiTheme.Button(selected: i == game.TradeIndex)));
        }

        int held = state.ProductCount(TinyFarmIds.Player, selected.Product);
        Label("title", selected.Name, 805, 190, 368, true, TextSize.H1);
        Paragraph("detail-text", selected.Description, 239);
        Label("owned", $"In bag   {held}     /     Feed   {feed}", 805, 335, 372, true);
        string cost = string.Join(" + ", trade.Inputs.Select(input =>
            $"{input.Count} {game.Definitions.Item(input.Product).Name.Split(' ')[0].ToLowerInvariant()}"));
        if (feed >= selected.Feed)
        {
            Paragraph("barter", $"Uses {cost}. You'll have {feed - selected.Feed} feed left.", 377);
        }
        else
        {
            Paragraph("barter", $"Short by {selected.Feed - feed} feed. Ada mills soybeans into feed for free.", 377);
        }

        string? closed = TinyFarmCommerce.Closed(state, TradeAction.Provision);
        int wait = TinyFarmCommerce.WaitMinutes(state, TradeAction.Provision);
        string price = wait > 0 ? $"Wait {wait} min" : $"Buy   {-buy.Coins}c";
        string? blocked = game.TradeBlock(buy);
        bool cantBuy = wait == 0 && blocked is not null;
        bool cantTrade = game.TradeBlock(trade) is not null;
        string status = blocked ?? $"After purchase   {state.Actor(TinyFarmIds.Player).Money + buy.Coins}c";
        if (cantBuy && !cantTrade)
        {
            status = "You can pay in feed.";
        }
        Paragraph("status", closed ?? status, 451);
        nodes.Add(StandardUI.Button(price, TinyFarmUiActions.Primary, 802, 514, 168, disabled: cantBuy,
            style: TinyFarmUiTheme.Button(selected: !cantBuy, disabled: cantBuy)));
        nodes.Add(StandardUI.Button(trade.Verb + " / X", TinyFarmUiActions.Barter, 981, 514, 205, disabled: cantTrade,
            style: TinyFarmUiTheme.Button(selected: !cantTrade, disabled: cantTrade)));

        string hint = ledger.Previous >= TinyFarmProvisioner.Target
            ? "Last week's wagon brought extra stock. All coin prices include a 1c discount."
            : "Send 8 feed by week's end for 1c off everything next week.";
        if (TinyFarmPasture.Enabled(state) && state.Slice?.Pasture is null)
        {
            hint = ledger.Lifetime >= TinyFarmProvisioner.Target
                ? "Hilda will visit your farm tomorrow. Bring wood to the west gate."
                : $"Old Pasture   /   {ledger.Lifetime} of 8 feed sent. Fill this week's wagon for 1c off next week.";
        }
        Label("notice", game.TradeNotice.Length > 0 ? game.TradeNotice : hint, 77, 599, 1118, true);
        Label("help", "UP / DOWN   Select     ENTER   Coins     X   Feed     LEFT / RIGHT   Change shop", 77, 637, 1118);

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Paragraph(string id, string text, int y)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 372, id: key.Child(id),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), 805, y));
        }
    }
}
