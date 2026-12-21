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
    private static void CirclePage(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("circle");
        var state = game.State;
        var tab = game.CircleTab;
        string[] tabs = ["Host a tasting", "History", "Neighbours", "Cook together"];
        for (int i = 0; i < tabs.Length; i++)
        {
            var page = CellarButton.Serve + i;
            Button(page, tabs[i], 69 + i * 285, 115, 276, page == tab);
        }
        nodes.Add(StandardUI.Panel(746, 170, 456, 445, id: key.Child("page"),
            style: TinyFarmUiTheme.Panel(0x263E39FF)));
        bool single = game.CircleCount < 2;
        Button(CellarButton.Previous, "Prev", 69, 529, 90, false, single);
        Button(CellarButton.Next, "Next", 637, 529, 90, false, single);
        string caption = "The Copper Kettle";
        string note = "One serving for two neighbours. One sitting per day.";
        string hint = "UP / DOWN   Page     LEFT / RIGHT   Browse     ENTER   Confirm     T   Crocks";
        string action = "Host a tasting";
        bool disabled = false;
        if (tab is CellarButton.Serve or CellarButton.History)
        {
            var meal = game.Party;
            var sample = game.SelectionSample;
            if (sample is not null)
            {
                Label("name", Item(sample.Product), 192, true, TextSize.H1);
                var p = sample.Profile;
                Label("profile", $"Sweet {p.Sweetness}   Acid {p.Acidity}   Body {p.Body}   Aroma {p.Aroma}", 242);
                caption = sample.Lot == 0 ? "Alcohol-free" : $"Lot {sample.Lot}   /   {sample.Label}";
                if (meal is null)
                {
                    caption += $"   /   {game.CircleIndex + 1} of {game.CircleCount}";
                }
            }
            else
            {
                Label("name", "The Copper Kettle", 192, true, TextSize.H1);
            }
            if (tab == CellarButton.Serve)
            {
                var block = game.PartyBlock();
                disabled = block is not null;
                Button(CellarButton.FirstSeat, Seat(game.FirstGuest) + "   /   X", 69, 580, 321);
                Button(CellarButton.SecondSeat, Seat(game.SecondGuest) + "   /   R", 403, 580, 324);
                hint = block ?? "X / R   Change guests     LEFT / RIGHT   Serving     ENTER   Share one     UP / DOWN   Page";
                Guest(game.FirstGuest, 287);
                Guest(game.SecondGuest, 409);
                if (TinyFarmCircle.HostedToday(state))
                {
                    action = "Next sitting tomorrow";
                }
                else if (sample is not null)
                {
                    int count = state.ProductCount(TinyFarmIds.Player, sample.Product);
                    action = $"Serve one   /   {count} in bag";
                }
            }
            else if (meal is not null)
            {
                caption = Stamp(meal.Day) + "   /   " + caption;
                Reaction(meal.Left, 287);
                Reaction(meal.Right, 409);
                note = $"Sitting {game.CircleIndex + 1} of {game.CircleCount}    /    First impressions stay on the page.";
                action = "Back to invitations";
            }
            else
            {
                Paragraph("empty", "Bring a jar, juice or bottle to the Copper Kettle during service. Invite two neighbours and share one serving.", 273);
                Paragraph("history", "Keep the last twelve sittings here. Each neighbour remembers the flavours you share.", 407);
            }
        }
        else
        {
            var author = game.Coauthor;
            var book = TinyFarmCircle.Book(state, author.Guest);
            string name = Name(author.Guest);
            caption = $"{name}   /   {game.CircleIndex + 1} of {game.CircleCount}";
            if (tab == CellarButton.Palates)
            {
                Label("name", Seat(author.Guest), 192, true, TextSize.H1);
                Label("preference", $"Seeks {author.Favourite}   /   Avoids {author.Avoid}", 242, true);
                Paragraph("line", author.Welcome, 284);
                Label("visits", $"Sittings   {book.Visits}     Distinct tastes   {book.Tried.Count}", 365, true);
                if (book.Gift is { } gift)
                {
                    string label = gift.Sample.Lot > 0 ? $"   Lot {gift.Sample.Lot}   {gift.Sample.Label}" : "";
                    Paragraph("gift", $"Gift   /   {Stamp(gift.Day)}   {Item(gift.Sample.Product)}{label}   /   {gift.Reaction}", 406);
                }
                else
                {
                    Paragraph("gift", "Give a jar, juice or dish with P when you meet. A keepsake goes here.", 406);
                }
                note = "A taste grows familiar after two days and again after four.";
                if (game.SharedTaste is { } last)
                {
                    var current = TinyFarmCircle.Judge(author, last.Sample, last.Days);
                    Label("latest", $"{Item(last.Product)}   {last.Days} d   /   {current}", 501, true);
                    hint = "X / R   Browse tastes     LEFT / RIGHT   Neighbour     ENTER   Recipe     UP / DOWN   Page";
                }
                action = "See recipe";
            }
            else
            {
                bool ready = TinyFarmCircle.CanCook(book);
                var dish = author.Dish;
                Label("name", dish.Name, 192, true, TextSize.H1);
                Label("cook", $"With {name}    /    {dish.SellPrice}c    /    Alcohol-free", 242, true);
                string clue = $"Invite {name} to a tasting. Share two different items, including gifts they accept.";
                Paragraph("idea", ready ? author.Idea : clue, 280);
                for (int i = 0; i < author.Ingredients.Count; i++)
                {
                    var input = author.Ingredients[i];
                    int count = state.ProductCount(TinyFarmIds.Player, input.Product);
                    Label("input" + i, $"{Item(input.Product)}   {count} / {input.Count}", 387 + 36 * i, count >= input.Count);
                }
                string visit = book.Visits > 0 ? "Invited" : "Invite once";
                Label("progress", $"{visit}    /    Tastes {Math.Min(2, book.Tried.Count)} of 2", 489);
                note = "Cook at the Copper Kettle first. Then use this page at home.";
                if (book.Cooked > 0)
                {
                    note = "First made together on " + Stamp(book.Cooked) + ". Cook again here or at home.";
                }
                var block = game.KitchenBlock();
                disabled = block is not null;
                hint = block ?? hint;
                action = book.Cooked == 0 ? "Cook with " + name : "Make another";
            }
        }

        Text("caption", caption, 174, 539, 455, true);
        if (tab == CellarButton.Palates && game.SharedTaste is not null)
        {
            bool one = TinyFarmCircle.Book(state, game.Coauthor.Guest).Tried.Count < 2;
            Button(CellarButton.FirstSeat, "Previous taste / X", 69, 580, 321, false, one);
            Button(CellarButton.SecondSeat, "Next taste / R", 403, 580, 324, false, one);
        }
        else if (tab != CellarButton.Serve)
        {
            Text("note", note, 70, 586, 660, false);
        }
        Button(CellarButton.Primary, action, 770, 552, 408, true, disabled);
        Text("hint", game.CellarNotice.Length > 0 ? game.CellarNotice : hint, 75, 635, 1120, true);

        void Guest(ActorId id, int y)
        {
            var partner = TinyFarmCircle.Partner(id);
            var sample = game.SelectionSample;
            string suffix = "";
            if (sample is not null)
            {
                int days = TinyFarmCircle.Days(TinyFarmCircle.Book(state, id), sample.Product);
                if (days > 0)
                {
                    suffix = $"   /   {days} d   {TinyFarmCircle.Judge(partner, sample, days)}";
                }
            }
            Label("seat-" + id.Value, Name(id) + "   /   " + partner.Favourite + suffix, y, true);
            Paragraph("voice-" + id.Value, partner.Welcome, y + 35);
        }

        void Reaction(Verdict verdict, int y)
        {
            string suffix = verdict.Familiar ? "   Familiar" : "";
            Label("guest-" + verdict.Guest.Value, $"{Name(verdict.Guest)}   {verdict.Taste}   +{verdict.Gain}{suffix}", y, true);
            var partner = TinyFarmCircle.Partner(verdict.Guest);
            string reply = TinyFarmGame.Voice(partner, verdict.Taste);
            if (verdict.Familiar)
            {
                reply = TinyFarmGame.FamiliarVoice(partner, verdict.Taste);
            }
            Paragraph("reply-" + verdict.Guest.Value, reply, y + 35);
        }

        string Name(ActorId id) => state.Actor(id).Name;
        string Seat(ActorId id) => Name(id) + (TinyFarmCircle.Dry(id) ? "   /   Alcohol-free" : "");
        string Item(ProductId id) => game.Definitions.Item(id).Name;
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
}
