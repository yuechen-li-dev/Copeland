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
    private static void Harbour(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("harbour");
        var state = game.State;
        var log = TinyFarmHarbour.Progress(state);
        var route = game.SelectedRoute;
        var partner = TinyFarmHarbour.Partner(route);
        var page = game.HarbourPage;
        int day = TinyFarmCommerce.Today(state);
        int next = TinyFarmFerry.NextVisit(state);
        bool present = TinyFarmFerry.AtPier(state);
        bool docked = TinyFarmFerry.Visitor(state) is not null;

        Panel("ledger", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("heading", "THE MERCHANT SEASONS", 76, 59, 550, true, TextSize.H1);
        Label("date", $"{TinyFarmCalendar.Date(day)}    {TinyFarmCommerce.Clock(state.Minute)}", 633, 68, 236);
        Label("coins", $"{state.Actor(TinyFarmIds.Player).Money} coins", 884, 68, 143, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1032, 57, 168, style: TinyFarmUiTheme.Button()));
        Button(HarbourButton.Ferry, "<   Ferry log", 68, 115, 250);
        Button(HarbourButton.Letters, "Overseas letters", 329, 115, 281);
        Button(HarbourButton.Visitors, "Travelling specialists", 621, 115, 293);
        Button(HarbourButton.Charter, "Harbour charter", 925, 115, 277);
        Panel("picture", 68, 170, 352, 405, 0x254844FF);
        Panel("page", 435, 170, 767, 405, 0x1F4037FF);

        bool locked = page == HarbourButton.Letters && log.Order is not null
            || page == HarbourButton.Charter && log.Charter is not null;
        foreach (var destination in Enum.GetValues<HarbourRoute>())
        {
            var row = TinyFarmHarbour.Partner(destination);
            var option = HarbourButton.Growers + (int)destination;
            string label = page switch
            {
                HarbourButton.Visitors => row.Name,
                HarbourButton.Charter => destination.ToString(),
                _ => row.Port
            };
            Button(option, label, 455 + (int)destination * 245, 186, 235, locked && route != destination);
        }

        string caption = partner.Port;
        string foot = $"{partner.Name}   /   {partner.Role}";
        string title;
        string story;
        string terms;
        string timing;
        string verb;
        bool enabled;
        string note = $"Next ferry   /   {TinyFarmCalendar.Date(next)}   09:00 - 17:00 at Willow Landing     /     Paid orders   {log.Completed}";
        if (page == HarbourButton.Visitors)
        {
            int visit = game.NextPassenger(route);
            caption = foot;
            foot = $"{TinyFarmCalendar.Date(visit)}    09:00 - 17:00";
            title = partner.Goods;
            story = partner.Greeting;
            string item = game.Definitions.Item(partner.Supply).Name.ToLowerInvariant();
            if (partner.Supply == TinyFarmIds.Turnip)
            {
                item = "turnips";
            }
            string fee = partner.Fee == 0 ? "" : $" + {partner.Fee}c";
            terms = $"Give {partner.Count} {item}{fee}   /   Held {Held(partner.Supply)}   /   Get 1 {partner.Goods}";
            timing = partner.Use;
            bool done = log.Bartered == visit;
            verb = done ? "Already traded" : "Trade at pier";
            enabled = present && docked && day == visit && !done;
            note = $"One trade per crossing   /   Meet {partner.Name} at Willow Landing. The next visitor arrives three days later.";
        }
        else if (page == HarbourButton.Charter)
        {
            title = partner.Charter;
            caption = log.Charter is null ? "Proposed stall" : "Willow Landing";
            foot = log.Charter is null ? "One permanent choice" : $"Since {TinyFarmCalendar.Date(log.Chartered)}";
            story = partner.Benefit;
            terms = "All crops, recipes and visiting traders remain available.";
            timing = "Sign at the pier any day from 09:00 to 17:00.";
            if (log.Charter is not null)
            {
                terms = partner.Opening;
                timing = "";
            }
            else if (log.Completed == 0)
            {
                timing = "Collect your first overseas payment to open the vote.";
            }
            else if (log.Order is not null)
            {
                timing = "Settle the open order before signing.";
            }
            verb = game.ConfirmCharter ? "Confirm forever" : "Choose stall";
            enabled = TinyFarmHarbour.CanCharter(log) && present && TinyFarmFerry.Daylight(state);
        }
        else
        {
            int signed = log.Order?.Signed ?? day;
            var letter = TinyFarmHarbour.Letter(state, route, signed);
            string cargo = game.Definitions.Item(letter.Cargo).Name;
            int last = TinyFarmHarbour.Deadline(state, signed);
            title = $"{TinyFarmCalendar.Date(signed).Season}   /   {cargo} x{letter.Quantity}";
            story = letter.Message;
            terms = $"In bag   {Held(letter.Cargo)} / {letter.Quantity}      Return   {letter.Price}c + {partner.Goods}";
            timing = $"Ship by {TinyFarmCalendar.Date(last)}, 17:00. Paid one crossing after shipment.";
            enabled = true;
            verb = "Sign order";
            if (log.Order is null && TinyFarmHarbour.CanCharter(log))
            {
                note = "Your vote is ready. Visit Harbour charter before signing another order.";
            }
            if (log.Order is { Sent: 0 })
            {
                verb = "Send cargo";
                enabled = present && docked;
            }
            if (log.Order is { Sent: > 0 } order)
            {
                var due = TinyFarmCalendar.Date(order.Sent + TinyFarmFerry.Interval);
                enabled = present && docked && day > order.Sent;
                story = day >= order.Sent + TinyFarmFerry.Interval
                    ? partner.Reply
                    : "The crate is lashed to the deck. The crew will bring a reply on their next crossing.";
                terms = $"Payment   {letter.Price}c + {partner.Goods}     /     From {due}";
                timing = "Collect on any ferry visit. Your parcel will keep.";
                verb = "Collect reply";
            }
        }
        Label("caption", caption, 90, 495, 316, true);
        Label("foot", foot, 90, 530, 316);
        Label("title", title, 462, 245, 707, true, TextSize.H1);
        Paragraph("story", story, 302);
        Paragraph("terms", terms, 385, true);
        Paragraph("timing", timing, 443);
        if (page != HarbourButton.Charter || log.Charter is null)
        {
            Button(HarbourButton.Primary, verb, 910, 509, 261, !enabled);
        }
        Label("goods", $"{partner.Goods}   x{Held(partner.Import)}", 544, 519, 346, true);
        Label("notice", game.HarbourNotice.Length > 0 ? game.HarbourNotice : note, 77, 590, 1120, true);
        Label("help", "LEFT / RIGHT   Page      UP / DOWN   Partner      ENTER   Confirm      ESC   Close", 77, 631, 1120);

        int Held(ProductId id) => state.ProductCount(TinyFarmIds.Player, id);

        void Button(HarbourButton button, string label, int x, int y, int width, bool disabled = false)
        {
            bool chosen = button == page || button == HarbourButton.Growers + (int)route || button == HarbourButton.Primary;
            nodes.Add(StandardUI.Button(label, TinyFarmUiActions.Harbour[button], x, y, width,
                disabled: disabled, style: TinyFarmUiTheme.Button(selected: chosen && !disabled, disabled: disabled)));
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
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 704, id: key.Child(id),
                foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer), 462, y));
        }
    }
}
