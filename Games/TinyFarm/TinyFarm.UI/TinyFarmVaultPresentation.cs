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
    private static void VaultPage(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("vault");
        var state = game.State;
        var book = TinyFarmVault.Progress(state);
        int day = TinyFarmCommerce.Today(state);
        bool here = state.CurrentScene == TinyFarmVault.Room;
        bool blending = game.Station == CellarButton.Blend;
        string hint = "UP / DOWN   Station     LEFT / RIGHT   Select     ENTER   Confirm";
        string action;
        string[] tabs = ["Oak", "Mulberry", "West rack", "East rack", "Reserve", "Blend"];
        for (int i = 0; i < tabs.Length; i++)
        {
            var station = CellarButton.Oak + i;
            Button(station, tabs[i], 69 + 190 * i, 115, 181, game.Station == station);
        }
        nodes.Add(StandardUI.Panel(746, 170, 456, 445, id: key.Child("page"),
            style: TinyFarmUiTheme.Panel(0x263E39FF)));
        if (game.Wood != Cask.None)
        {
            var stored = book.Get(game.Wood);
            var batch = TinyFarmBrewing.Progress(state).Get(game.DrawVat);
            var wine = stored;
            if (wine is null && batch is not null)
            {
                int drawDay = Math.Max(day, TinyFarmBrewing.Due(batch));
                wine = new Vintage(batch.Recipe, batch, game.DrawVat, game.Wood, drawDay, Producer: TinyFarmIds.Player);
            }
            string selector = $"Vat {game.DrawVat + 1}   /   {TinyFarmBrewing.Stage(batch, day)}";
            if (stored is not null)
            {
                selector = $"From vat {stored.Vat + 1}   /   {Stamp(stored.Drawn)}";
            }
            Browse(selector, stored is not null);
            string effect = game.Wood == Cask.Oak ? "Body +1 at 7d   /   Acidity -1 at 28d" : "Aroma +1 at 7d   /   Sweetness +1 at 28d";
            Caption("effect", $"{game.Wood}    {effect}");
            action = $"Fill from vat {game.DrawVat + 1}";
            if (wine is null)
            {
                Title("Empty barrel");
                Paragraph("empty", "Brew a drink through the wheat door. Leave it in its vat when it finishes. Draw it here to free the vat and begin aging.", 257);
                Paragraph("later", "Bottle after 7 dawns for a rested drink or wait 28 for a reserve. A full year gives an heirloom.", 395);
                action = "Choose a ready vat";
            }
            else
            {
                var now = wine with { Sealed = day };
                Title($"{wine.Year}   {wine.Name}");
                Label("vintage", $"Vat {wine.Vat + 1}   /   Started {Stamp(wine.Batch!.Filled)}", 246);
                Label("price", $"{TinyFarmVault.Finish(now.Age)}   /   {now.Age} d   /   {now.Price}c", 281, true);
                Taste(TinyFarmVault.Profile(now), 317);
                int[] ages = [7, TinyFarmCalendar.SeasonLength, TinyFarmCalendar.YearLength];
                for (int i = 0; i < ages.Length; i++)
                {
                    int age = ages[i];
                    string when = Stamp(wine.Drawn + age);
                    int price = (wine with { Sealed = wine.Drawn + age }).Price;
                    Label("tier" + i, $"{TinyFarmVault.Finish(age)}   {when}   {price}c", 372 + 36 * i, age <= now.Age);
                }
                if (stored is not null)
                {
                    action = $"Bottle one   /   {now.Price}c";
                    Label("hold", "Bottling stops all aging.", 496);
                }
                else if (day < TinyFarmBrewing.Due(batch!))
                {
                    action = $"Ready {Stamp(TinyFarmBrewing.Due(batch!))}";
                }
                else
                {
                    Label("start", "One vat fills one barrel.", 496);
                }
            }
        }
        else
        {
            var (index, other) = game.Selection(book);
            var bottle = book.Bottles.ElementAtOrDefault(index);
            var partner = book.Bottles.ElementAtOrDefault(other);
            int[] labels = game.Labels(book);
            string source = game.Retrieving ? "Stored" : "Bag";
            string select = $"{source}   /   No bottles";
            if (bottle is not null)
            {
                select = $"{source} {Array.IndexOf(labels, index) + 1} of {labels.Length}   /   #{bottle.Lot} {bottle.Name}";
            }
            Browse(select, labels.Length < 2);
            if (blending)
            {
                string swap = partner is null ? "Second bottle needed" : $"Second   /   #{partner.Lot} {partner.Name}";
                Button(CellarButton.Swap, swap + "   / X", 69, 569, 443, false, labels.Length < 3);
                Button(CellarButton.Parent, "View label / R", 521, 569, 206, game.ViewSecond, partner is null);
                hint += "     X   Partner     R   Label";
                action = "Blend two bottles";
                if (bottle is null || partner is null)
                {
                    Title("Blending bench");
                    Paragraph("need", "Bring two single vintages in your bag. Take bottles off the rack first. Each blend yields two bottles.", 257);
                    Paragraph("pair", "Pair body 4 or more with aroma 4 or more in the other drink for a richer blend.", 395);
                }
                else
                {
                    var preview = new WineBottle(book.Serial + 1, bottle.First, partner.First, day);
                    Title(preview.Name);
                    Label("total", $"{bottle.Price + partner.Price}c in   /   2 x {preview.Price}c out", 246, true);
                    Taste(TinyFarmVault.Taste(preview), 281);
                    Label("reward", $"Blending bonus   +{TinyFarmVault.Harmony(bottle.First, partner.First)}c each", 316);
                    Provenance(game.ViewSecond ? partner.First : bottle.First, 370);
                    action = $"Seal two   /   {preview.Price * 2}c";
                }
            }
            else
            {
                int count = book.Count(game.Rack);
                int capacity = TinyFarmVault.Capacity(game.Rack);
                string mode = game.Retrieving ? "Browse bag" : "Browse stored";
                Button(CellarButton.Swap, $"{mode}   / X     {count} of {capacity} stored", 69, 569, 443);
                Button(CellarButton.Parent, "Other label / R", 521, 569, 206, game.ViewSecond, bottle?.Second is null);
                hint += "     X   Switch sides     R   Label";
                action = game.Retrieving ? "Take one" : "Store one";
                if (bottle is null)
                {
                    Title(game.Retrieving ? "Empty shelf" : "No bottles in bag");
                    string advice = game.Rack == BottleStore.Reserve
                        ? "The cabinet keeps bottles aged for at least a season. Both halves of a blend must qualify."
                        : "This wine rack keeps everyday and aged bottles safe. Stored bottles stay out of orders, vinegar and shipping.";
                    Paragraph("storage", advice, 259);
                    Paragraph("help", "Use X to switch sides. Take a bottle back into your bag to blend it or send it to the shipping chest.", 394);
                }
                else
                {
                    int remaining = book.Bottles.Count(row => row.Lot == bottle.Lot);
                    Title(bottle.Name);
                    Label("lot", $"Lot {bottle.Lot}   /   {remaining} left   /   {bottle.Price}c each", 246, true);
                    Taste(TinyFarmVault.Taste(bottle), 281);
                    string history = bottle.Second is null ? TinyFarmVault.Finish(bottle.First.Age) : $"Blended {Stamp(bottle.Blended)}";
                    if (bottle.First.Batch is null && bottle.Second is null)
                    {
                        history = "Earlier cellar";
                    }
                    Label("history", history, 316);
                    Provenance(game.ViewSecond && bottle.Second is not null ? bottle.Second : bottle.First, 370);
                    if (!game.Retrieving && game.Rack == BottleStore.Reserve && !bottle.Reserve)
                    {
                        action = "Needs 28 dawns in wood";
                    }
                    else if (!game.Retrieving && count == capacity)
                    {
                        action = "Shelf full";
                    }
                }
            }
        }
        Button(CellarButton.Primary, action, 770, 552, 408, true, !here || game.VaultWork(book) is null);
        if (!here)
        {
            hint = "Planning only. Take the purple door on the right in the brewhouse.   UP / DOWN   Station";
        }
        string footer = game.CellarNotice.Length > 0 ? game.CellarNotice : hint;
        nodes.Add(StandardUI.Label(footer, 75, 635, 1120, id: key.Child("hint"), color: TinyFarmUiTheme.Accent));

        static string Stamp(int date) => $"Y{TinyFarmCalendar.Date(date).Year} {TinyFarmCalendar.Date(date)}";

        void Taste(Flavour taste, int y) => Label("taste",
            $"Sweet {taste.Sweetness}   Acid {taste.Acidity}   Body {taste.Body}   Aroma {taste.Aroma}", y);

        void Provenance(Vintage wine, int y)
        {
            string cold = wine.Cold is null ? "" : $"   Ice +{wine.Cold.Premium}c";
            Label("name", $"{wine.Year}   {wine.Name}{cold}", y, true);
            if (wine.Batch is not { } batch)
            {
                Paragraph("old", "From an earlier cellar. The original date and maker are unknown.", y + 39);
                return;
            }
            Label("vat", $"Vat {wine.Vat + 1}   {Stamp(batch.Filled)}   {batch.Grade}", y + 34);
            Label("starter", $"{TinyFarmMaster.StarterFor(batch.Culture, batch.Craft).Name} / {batch.Style}", y + 68);
            string wood = wine.Wood == Cask.None ? "Direct" : $"{wine.Wood} {wine.Age}d";
            Label("finish", $"{wood}   /   Sealed {Stamp(wine.Sealed)}", y + 102);
            string maker = wine.Producer == TinyFarmIds.Player ? "Hearth House" : "Unknown";
            Label("maker", $"{maker}   /   Batch {batch.Number}", y + 136, true);
        }

        void Title(string text) => Label("title", text, 190, true, TextSize.H1);

        void Label(string id, string text, int y, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, 770, y, 413, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Browse(string text, bool locked)
        {
            Button(CellarButton.Previous, "Prev", 69, 519, 84, false, locked);
            Button(CellarButton.Next, "Next", 643, 519, 84, false, locked);
            nodes.Add(StandardUI.Label(text, 170, 529, 466, id: key.Child("selection"), color: TinyFarmUiTheme.Text));
        }

        void Caption(string id, string text)
        {
            nodes.Add(StandardUI.Label(text, 78, 580, 649, id: key.Child(id), color: TinyFarmUiTheme.Accent));
        }

        void Button(CellarButton button, string text, int x, int y, int width, bool selected = false, bool disabled = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Cellar[button], x, y, width, disabled: disabled,
                style: TinyFarmUiTheme.Button(selected: selected && !disabled, disabled: disabled)));
        }

        void Paragraph(string id, string text, int y)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 406, id: key.Child(id),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), 770, y));
        }
    }
}
