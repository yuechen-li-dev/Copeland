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
    private static void GrandVintage(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("grand");
        var state = game.State;
        var book = TinyFarmGrand.Progress(state);
        var memory = game.Keepsake;
        var page = memory?.Page ?? game.GrandTab;
        var entry = game.GrandSelection;
        string[] tabs = ["Garden Cup", "Cellar Cup", "Commissions", "Raise a glass", "Album"];
        for (int i = 0; i < tabs.Length; i++)
        {
            Button(CellarButton.GardenCup + i, tabs[i], 69 + i * 228, 115, 221, i == (int)game.GrandTab);
        }
        nodes.Add(StandardUI.Panel(746, 170, 456, 445, id: key.Child("page"),
            style: TinyFarmUiTheme.Panel(0x263E39FF)));
        bool single = game.GrandCount < 2;
        Button(CellarButton.Previous, "Prev", 69, 529, 90, false, single);
        Button(CellarButton.Next, "Next", 637, 529, 90, false, single);

        string caption = "The Grand Vintage";
        string hint = "UP / DOWN   Page     LEFT / RIGHT   Browse     ENTER   Confirm     ESC   Leave";
        string action = "Back to the cups";
        string footer = $"{book.Ribbons} ribbons      {book.Delivered} parcels paid      {book.Toasts} toasts";
        string title = "The Grand Vintage";
        bool swap = false;
        if (entry is not null)
        {
            title = entry.Bottle?.Name ?? game.Definitions.Item(entry.Sample.Product).Name;
            caption = entry.Sample.Lot == 0 ? "Alcohol-free" : $"Lot {entry.Sample.Lot}  {entry.Sample.Label}";
            var p = entry.Sample.Profile;
            Label("taste", $"Sweet {p.Sweetness}   Acid {p.Acidity}   Body {p.Body}   Aroma {p.Aroma}", 241);
        }
        if (memory is not null)
        {
            caption = Stamp(memory.Day) + "  /  " + caption;
        }
        if (!single)
        {
            caption += $"  ({game.GrandIndex + 1}/{game.GrandCount})";
        }
        if (page is GrandPage.Garden or GrandPage.Cellar)
        {
            int day = memory?.Day ?? TinyFarmFair.NextShow(state);
            var theme = TinyFarmGrand.Theme(day);
            string cup = tabs[(int)page];
            Label("occasion", $"{cup}   /   {Stamp(day)}", 284, true);
            if (entry is not null)
            {
                int score = TinyFarmGrand.Score(entry, day);
                int prize = TinyFarmGrand.Prize(game.Definitions, entry, day);
                var ribbon = TinyFarmGrand.Medal(entry, day);
                var rival = TinyFarmGrand.Rival(entry.Bottle is not null, day);
                string extra = entry.Bottle?.Reserve == true ? " Reserve +2." : "";
                Paragraph("rules", $"Sum all four. Double {theme}.{extra} Silver at 14. For gold, beat {rival.Name} ({rival.Points}).", 324);
                Label("prize", $"{score} points   /   {ribbon}   /   {prize}c", 423, true);
                string remark = ribbon switch
                {
                    FairRibbon.Gold => "The judges ask for a second taste. Even the clerk puts down her pen.",
                    FairRibbon.Silver => $"A lovely finish. A little more {theme.ToString().ToLowerInvariant()} might take the gold.",
                    _ => "A gentle start. Try a different starter or a bolder crop for the next fair."
                };
                Paragraph("judges", memory is null ? "One entry per cup. The judges keep the serving and pay its value plus a prize." : remark, 462);
                action = "Enter one   /   " + prize + "c";
            }
            else
            {
                string bring = page == GrandPage.Garden
                    ? "Pickles, juices and dishes made with a neighbour all qualify for the alcohol-free cup."
                    : "Bring a drink from the vats. Take a bottle off the rack first. Reserve labels earn two extra points.";
                Paragraph("rules", bring, 326);
                Paragraph("next", $"Every season on the 21st in the square. The judges count {theme.ToString().ToLowerInvariant()} twice this time.", 436);
            }
        }
        else if (game.GrandLetter is { } order)
        {
            var partner = TinyFarmHarbour.Partner(order.Route);
            var request = TinyFarmGrand.Request(order.Route);
            Label("partner", $"{partner.Name}   /   {partner.Port}   /   {request} 3+", 284, true);
            if (memory is not null)
            {
                Label("payment", $"Paid {memory.Coins}c   /   Sent {Stamp(order.Sent)}", 337, true);
                Paragraph("reply", order.Route switch
                {
                    HarbourRoute.Growers => "I passed it round the seed house with the lamps out. Every hand went straight to the right tray.",
                    HarbourRoute.Merchants => "The crew kept a place for you at supper. We tied the label to the empty chair.",
                    _ => "Our baker came for a taste and went home with a new idea. You'll smell it from the pier."
                }, 396);
            }
            else
            {
                bool signed = book.Order is not null;
                if (!signed)
                {
                    swap = true;
                    footer = "X   /   Change destination";
                }
                action = signed ? "Send one serving" : "Sign for " + partner.Port;
                string terms = $"One serving, any kind. We pay its value plus {8 + order.Bonus}c and 2c per point of {TinyFarmGrand.Theme(order.Signed)}.";
                if (order.Sent > 0)
                {
                    action = "Collect payment";
                    terms = $"Shipped {Stamp(order.Sent)}. Meet the ferry at the pier on any crossing from {Stamp(order.Sent + TinyFarmFerry.Interval)}.";
                }
                Paragraph("terms", terms, 326);
                if (TinyFarmHarbour.Unlocked(state))
                {
                    int deadline = TinyFarmHarbour.Deadline(state, order.Signed);
                    int visit = Math.Max(TinyFarmFerry.NextVisit(state), order.Sent + TinyFarmFerry.Interval);
                    string schedule = order.Sent > 0 ? "Parcel aboard" : $"Send by {TinyFarmCalendar.Date(deadline)}";
                    Label("dates", $"{schedule}   /   Ferry {TinyFarmCalendar.Date(visit)}", 439, true);
                    if (entry is not null && TinyFarmGrand.Matches(order, entry))
                    {
                        int price = TinyFarmGrand.Payment(game.Definitions, order, entry);
                        Label("quote", $"Payment   /   {price}c on return", 488);
                    }
                    else
                    {
                        Label("missing", $"Look for {request} 3 or more.", 488);
                    }
                }
                else
                {
                    Paragraph("closed", "Restore the ferry and finish the seed trials in the Almanac to trade.", 440);
                }
            }
        }
        else if (page == GrandPage.Toast)
        {
            if (game.ToastGuest is { } guest)
            {
                string who = Name(guest);
                if (memory is not null)
                {
                    Label("friend", $"{who}   /   +{memory.Gain} friendship", 284, true);
                    Paragraph("voice", ToastLine(guest, memory), 330);
                    Paragraph("keep", "The label goes between the pages. Someone has slipped a pressed flower in beside it.", 436);
                }
                else
                {
                    Label("friend", $"A place beside {who}", 284, true);
                    Paragraph("voice", TinyFarmCircle.Partner(guest).Welcome, 330);
                }
            }
            else
            {
                Paragraph("seat", "Take a seat at the fair table from noon with H, or host the village feast. Open this book in the square.", 283);
            }
            if (memory is null)
            {
                Paragraph("age", "Each label needs 28 days in wood or a past year. For a dry toast, bring a dish you learned with a neighbour.", 419);
            }
            action = "Share one at the table";
        }
        else
        {
            Paragraph("album", "Save your fair ribbons, letters from across the water and village toasts here.", 280);
            Paragraph("how", "The last sixteen occasions keep their labels. Read both sides of a blend to see where it began.", 414);
        }

        if (!swap && entry?.Bottle is { } bottle)
        {
            var wine = game.SecondLabel ? bottle.Second! : bottle.First;
            swap = bottle.Second is not null;
            string parent = swap ? "X  /  " : "";
            footer = parent + wine.Name + "   /   " + wine.Age + " days in wood";
            if (wine.Batch is { } batch)
            {
                var starter = TinyFarmMaster.StarterFor(batch.Culture, batch.Craft);
                footer = $"{parent}{wine.Name}  /  {Stamp(batch.Filled)}  /  {wine.Age}d wood  /  {starter.Keeper}";
                if (batch.Origin is { } origin)
                {
                    string charter = origin.Charter is { } route ? TinyFarmHarbour.Partner(route).Charter : "No charter";
                    string friend = origin.Friend is { } id ? $"{Name(id)} ({origin.Points})" : "No bonds yet";
                    hint = $"At filling    /    {origin.Beds} beds tended    /    {charter}    /    {friend}    /    {starter.Name}";
                }
                else
                {
                    hint = "An early label. The cellar kept the date and starter before anyone thought to record the farm.";
                }
            }
        }
        string? block = TinyFarmGrand.Closed(state, game.GrandTab, entry);
        if (game.GrandTab == GrandPage.Album)
        {
            block = null;
            action = memory is null ? "Back to the cups" : tabs[(int)page] + "   /   Return";
        }
        Label("title", title, 192, true, TextSize.H1);
        if (caption.Length > 43)
        {
            caption = caption.Replace("  ", " ", StringComparison.Ordinal);
        }
        Text("caption", caption, 171, 539, 458, true);
        if (swap)
        {
            Button(CellarButton.Swap, footer, 69, 580, 658);
        }
        else
        {
            Text("footer", footer, 80, 587, 647, false);
        }
        Button(CellarButton.Primary, block ?? action, 770, 552, 408, true, block is not null);
        Text("hint", game.CellarNotice.Length > 0 ? game.CellarNotice : hint, 76, 636, 1120, true);

        string Name(ActorId id) => state.Actor(id).Name;
        static string Stamp(int day) => $"Y{TinyFarmCalendar.Date(day).Year} {TinyFarmCalendar.Date(day)}";

        void Button(CellarButton button, string text, int x, int y, int width, bool selected = false, bool locked = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Cellar[button], x, y, width, disabled: locked,
                style: TinyFarmUiTheme.Button(selected: selected && !locked, disabled: locked)));
        }

        void Label(string id, string text, int y, bool gold = false, TextSize size = TextSize.Md) =>
            Text(id, text, 770, y, 413, gold, size);

        void Text(string id, string text, int x, int y, int width, bool gold, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Paragraph(string id, string text, int y)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 406, id: key.Child(id),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), 770, y));
        }
    }

    private static string ToastLine(ActorId guest, GrandMemory memory)
    {
        if (memory.Entry.Bottle is null)
        {
            return "To the cooks! Even with my eyes shut I can tell who helped you make this.";
        }
        if (memory.Entry.Bottle.First.Batch?.Origin?.Friend == guest || memory.Entry.Bottle.Second?.Batch?.Origin?.Friend == guest)
        {
            return "My name, there on the back. You were thinking of me even then? Give me a moment.";
        }
        return guest.Value switch
        {
            "ada" => "The wheel has gone round a good few times since you put this away. Here's to the next turn.",
            "bram" => "I was saving this seat for a customer. Funny how long it's been since I called you that.",
            "sela" => "I can price most things on this table. Ask me what this evening's worth and I'm lost.",
            _ => "Keep the label for me. I'll write everyone's name on the back while we're still here."
        };
    }
}
