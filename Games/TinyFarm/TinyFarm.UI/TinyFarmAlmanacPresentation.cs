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
    private static void Almanac(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        if (game.InspectedBed is { } bed)
        {
            BedJournal(nodes, game, bed);
            return;
        }
        if (game.AlmanacPage == AlmanacButton.Table)
        {
            ChangingTable(nodes, game, measurer);
            return;
        }
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("almanac");
        var state = game.State;
        var log = state.Slice!.Exchange;
        var action = game.AlmanacAction;
        bool met = TinyFarmExchange.Known(state, TinyFarmExchange.Potato);
        bool visiting = TinyFarmExchange.Visiting(state);
        bool here = TinyFarmFerry.AtPier(state);
        int visit = TinyFarmExchange.NextAmaru(state);
        string next = visit == 0 ? "Reopen Willow Landing with Y." : $"Amaru   /   {Stamp(visit)}   09:00 - 17:00";
        string caption;
        string subtitle;
        string heading;
        string title;
        string story;
        string detail;
        string advice;
        string? button = null;
        bool enabled = false;
        bool browse = false;

        if (game.AlmanacPage == AlmanacButton.Fields)
        {
            browse = game.AlmanacBeds > 0;
            int wave = TinyFarmGold.Wave(state);
            caption = "Amaru   /   Trial beds";
            subtitle = $"Seed collections   {wave} / 3";
            heading = "FIELDS OF GOLD    /    WILLOW LANDING";
            if (wave < TinyFarmGold.Trials.Count)
            {
                var trial = TinyFarmGold.Trials[wave];
                title = trial.Title;
                bool ready = TinyFarmGold.Qualified(state, wave, TinyFarmCommerce.Today(state));
                story = ready ? trial.Letter : trial.Goal;
                var names = TinyFarmGold.Crops.Skip(trial.Start).Take(trial.Count).Select(row => row.Name);
                detail = "Two each   /   " + string.Join(", ", names);
                advice = ready ? $"Meet Amaru at the pier. {next}" : wave switch
                {
                    0 => "Use Table to share seed. Return after Sela opens the new line.",
                    1 => "M at Willow Mill to grind maize. M inside your house to put up squash overnight.",
                    _ => "M inside your house to start a preserve. Take it out after the next dawn."
                };
                button = "Take packets";
                enabled = ready && visiting && here;
            }
            else
            {
                title = "A garden in common";
                story = "My sister passed your address around the islands. Open the ferry log with Y and look left for Merchant Seasons.";
                detail = "Maize + beans grow faster. Add squash and leave a gap.";
                advice = "M at the mill for meal, peanut butter and oil. M inside your house for preserves. Take meal, beans and squash to Bram.";
            }
        }
        else if (game.AlmanacPage == AlmanacButton.Crops)
        {
            var crop = game.AlmanacCrop;
            var page = TinyFarmExchange.Entry(state, crop.Id);
            var seasons = crop.Seasons!;
            bool local = !TinyFarmExchange.Imported(crop.Id);
            string best = seasons.Favoured.ToString();
            if (seasons.AlsoFavoured is FarmSeason other)
            {
                best += " and " + other;
            }
            browse = true;
            caption = $"Plate {seasons.ArtRow + 1} of {game.KnownCropCount}   /   Best line Lv{TinyFarmFields.Level(state, crop.Id)}";
            subtitle = $"Bag   /   {Held(crop.SeedItemId)} seed     {Held(crop.HarvestItemId)} produce";
            heading = "WILLOWMERE    /    HERITAGE";
            if (!local)
            {
                string stage = TinyFarmTable.Stage(state, game.Definitions, crop.Id).ToString().ToUpperInvariant();
                heading = $"AMARU    /    {stage}    /    {Stamp(page.Arrived)}";
            }
            title = game.CropName(crop.Id);
            string harvest = crop.Picks == 1 ? $"{crop.Yield} per plant" : $"{crop.Picks} picks, {crop.RegrowDays} days apart";
            story = $"Best in {best}. Slow in {seasons.Slow}. Water daily for {crop.GrowthDays} base days. Expect {harvest}.";
            detail = page.First == 0 ? "First harvest   /   Awaiting a pick"
                : $"First harvest   /   {Stamp(page.First)}      Picks recorded   /   {page.Picks}";
            advice = "Sela stocks this line. Send a seed on the ferry and see how it fares across the sea.";
            if (!local)
            {
                advice = crop.Id == TinyFarmExchange.Potato
                    ? "High terraces of Puna. Set a tuber eye up. Save one from the hill. At home we bury the rest in the hot ashes."
                    : "Coastal gardens of Luma. Leave the vine after picking. Dry seed from a ripe fruit. A pinch of salt brings out the sweetness.";
                if (TinyFarmGold.Crops.FirstOrDefault(row => row.Id == crop.Id) is { } trialCrop)
                {
                    heading = $"FIELDS OF GOLD    /    {Stamp(page.Arrived)}";
                    advice = trialCrop.Advice;
                    story += $" Ships for {trialCrop.Price}c each.";
                    if (page.First > 0)
                    {
                        story += $" Seed at Sela's for {TinyFarmHarbour.SeedPrice(state, trialCrop.Packet)}c.";
                    }
                }
                else if (TinyFarmKitchen.Open(state))
                {
                    bool tomato = crop.Id == TinyFarmExchange.Tomato;
                    var dishes = game.KitchenPages.Where(recipe => TinyFarmTable.Uses(recipe, crop.Id)).ToArray();
                    int learned = dishes.Count(recipe => game.Learned(recipe.Id));
                    story += $" Kitchen {learned}/{dishes.Length}. X at your stove.";
                    if (tomato)
                    {
                        story += " Sela stocks bell peppers.";
                    }
                }
                if (action == ExchangeAction.Replace)
                {
                    enabled = here && visiting && page.Replaced != TinyFarmCommerce.Today(state);
                    button = "Ask for stock";
                    advice = page.First > 0 && TinyFarmGold.IsCrop(crop.Id) || TinyFarmTable.Established(TinyFarmTable.Line(state, crop.Id), TinyFarmCommerce.Today(state))
                        ? "Sela sells seed in the village. Amaru still offers a spare at the pier. " + next
                        : "Out of stock. Ask Amaru at the pier for a spare on their next visit. " + next;
                }
                else
                {
                    enabled = Held(crop.HarvestItemId) > 0;
                    int seeds = TinyFarmGold.Seeds(state, crop.Id);
                    button = seeds == 1 ? "Save 1 tuber" : $"Save {seeds} seeds";
                }
            }
        }
        else if (game.AlmanacPage == AlmanacButton.Letters && log?.Letter is { } letter)
        {
            caption = "From Amaru";
            subtitle = "Luma   /   The shore garden";
            heading = $"POSTED    /    {Stamp(letter.Day)}    /    Lv{letter.Level} {game.CropName(letter.Sent)}";
            title = "A folded sheet of blue paper";
            story = FieldLetter(letter.Sent);
            detail = letter.Level > 1
                ? "Your selection shows. I tied a gold thread around this row to save it for next year."
                : "I'll leave the strongest plant to set seed for next year's bed.";
            advice = letter.ReturnCrop == TinyFarmExchange.Tomato
                ? "Enclosed are two tomato seeds from my sister's wall garden. Leave the vine in after you pick. It gives three times."
                : "Two seed potatoes from the upper terraces. Look for the little eyes where the shoots push through.";
        }
        else if (log?.Pending is { } parcel)
        {
            bool ready = TinyFarmExchange.Ready(state, parcel);
            caption = "Willow Landing";
            subtitle = ready ? "A parcel under the bell" : "In the pilot's care";
            heading = $"SENT    /    {Stamp(parcel.Day)}    /    Lv{parcel.Level} {game.CropName(parcel.Sent)}";
            title = ready ? "The wax is still warm" : "A name on the packet";
            story = ready ? "The pilot slips a letter under the bell rope. A little packet, sewn shut with blue thread, rattles against the paper."
                : "Amaru writes your farm's name in a narrow hand. At the coast, the pilot will pass your seed to the gardeners who tend the trial beds.";
            detail = $"Reply at the pier   /   {Stamp(parcel.Day + TinyFarmFerry.Interval)}   from 09:00";
            advice = "The crew keeps your letter safe at Willow Landing, even after the boat has gone.";
            button = "Open parcel";
            enabled = here && ready;
        }
        else if (game.AlmanacPage == AlmanacButton.Letters)
        {
            caption = "Willow Landing";
            subtitle = "The letter box";
            heading = "CORRESPONDENCE";
            title = "Blank pages";
            story = "Offer a local seed to the ferry crew after you meet Amaru. Your first reply comes back on the following boat.";
            detail = next;
            advice = "The pilot brings mail every third day. Look under the bell rope for a packet with your name on it.";
        }
        else if (!met)
        {
            bool present = visiting && here;
            caption = present ? "Amaru   /   Seed keeper" : "Willow Landing";
            subtitle = present ? "Puna   /   High terraces" : "East of the cottages";
            heading = "SEEDS BEYOND THE SEA";
            title = present ? "Three for your first hill" : "A passenger from the coast";
            story = present
                ? "I'm Amaru. On the terraces my grandmother could tell a dozen potatoes apart in the dark. Feel here, where the skin dips? That's an eye. Plant it facing up."
                : "Zora has a passenger who keeps asking how far inland the salt wind blows. They want to find out which seeds can stand the cold on the upper terraces.";
            detail = present ? "A gift   /   Three seed potatoes for your farm" : next;
            advice = present
                ? "When you have a seed of your own to spare, I'd like to try it in our garden by the sea."
                : "Follow the path beyond East Lane. Meet Amaru at the foot of the pier when Zora's boat comes in.";
            button = "Accept the gift";
            enabled = present;
        }
        else
        {
            var offer = game.Offer;
            browse = true;
            caption = "Amaru   /   Seed keeper";
            subtitle = $"Next visit   /   {Stamp(visit)}";
            heading = "THE SHORE GARDEN    /    WILLOWMERE";
            title = "One seed for the crossing";
            story = "My sister and I are starting a trial bed behind the sea wall. Send us something you grow here. We'll write back with news and a little of our own stock.";
            detail = $"{game.CropName(offer.Id)}   /   Lv{TinyFarmFields.Level(state, offer.Id)}     Seeds in bag   /   {Held(offer.SeedItemId)}";
            advice = $"Send on any boat at the pier. Next sailing   /   {Stamp(TinyFarmFerry.NextVisit(state))}   09:00 - 17:00";
            button = "Send 1 seed";
            enabled = here && TinyFarmFerry.Visitor(state) is not null && Held(offer.SeedItemId) > 0;
        }

        Panel("ledger", 45, 40, 1190, 640, TinyFarmUiTheme.MenuBackground);
        Label("book", "Cultivator's Almanac", 74, 69, 464, true, TextSize.H1);
        BookTabs(nodes, game);
        nodes.Add(StandardUI.Button("Back / ESC", TinyFarmUiActions.Close, 1047, 66, 153, style: TinyFarmUiTheme.Button()));
        Panel("picture", 68, 137, 362, 431, 0x234747FF);
        Label("caption", caption, 92, 488, 325, true);
        Label("subtitle", subtitle, 92, 523, 325);
        Panel("page", 447, 137, 755, 431, 0x1F4037FF);
        Label("heading", heading, 474, 161, 695, true);
        Label("title", title, 474, 202, 701, true, TextSize.H1);
        Paragraph("story", story, 265);
        Paragraph("detail", detail, 359, true);
        Paragraph("advice", advice, 402);
        if (browse)
        {
            Tab(AlmanacButton.Previous, "Previous", 474, 492);
            Tab(AlmanacButton.Next, "Next", 645, 492);
        }
        if (button is not null)
        {
            nodes.Add(StandardUI.Button(button, TinyFarmUiActions.Almanac[AlmanacButton.Primary],
                918, 492, 253, disabled: !enabled, style: TinyFarmUiTheme.Button(selected: enabled, disabled: !enabled)));
        }
        string notice = game.AlmanacNotice;
        if (notice.Length == 0 && log?.Pending is { } shipment)
        {
            notice = TinyFarmExchange.Ready(state, shipment)
                ? "A letter is waiting at the pier. Open Exchange to collect it."
                : $"A reply arrives on {Stamp(shipment.Day + TinyFarmFerry.Interval)} at 09:00.";
        }
        if (notice.Length == 0)
        {
            notice = game.AlmanacPage == AlmanacButton.Crops ? next : "Willow Landing   /   East of the cottages in Willowmere";
            if (game.ShowTable && game.AlmanacPage == AlmanacButton.Crops && TinyFarmTable.Supports(game.AlmanacCrop.Id))
            {
                notice = "Table   /   See what Bram and the neighbours make of your harvest.";
            }
        }
        if (game.AlmanacNotice.Length == 0 && game.ShowGold && game.AlmanacPage == AlmanacButton.Fields)
        {
            notice = "Each collection adds four bag slots. Face a bed at home and open Fields to inspect it.";
        }
        Label("notice", notice, 79, 588, 1120, true);
        Label("help", "LEFT / RIGHT   Tabs       UP / DOWN   Browse       ENTER   Confirm       ESC   Close       U   Almanac", 79, 630, 1120);

        string Stamp(int day)
        {
            var date = TinyFarmCalendar.Date(day);
            return $"Y{date.Year} {date}";
        }

        void Tab(AlmanacButton tab, string text, int x, int y = 66)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Almanac[tab], x, y, 158,
                style: TinyFarmUiTheme.Button(selected: tab == game.AlmanacPage)));
        }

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
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, 695, id: key.Child(id),
                foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer), 474, y));
        }
    }

    private static void BookTabs(List<UiNode> nodes, TinyFarmGame game)
    {
        int width = game.ShowGold ? 112 : 134;
        int left = game.ShowGold ? 446 : 477;
        Add(AlmanacButton.Exchange, left);
        Add(AlmanacButton.Crops, left + width + 7);
        Add(AlmanacButton.Letters, left + 2 * (width + 7));
        if (game.ShowTable)
        {
            Add(AlmanacButton.Table, left + 3 * (width + 7));
        }
        if (game.ShowGold)
        {
            Add(AlmanacButton.Fields, left + 4 * (width + 7));
        }

        void Add(AlmanacButton page, int x)
        {
            nodes.Add(StandardUI.Button(page.ToString(), TinyFarmUiActions.Almanac[page], x, 66, width,
                style: TinyFarmUiTheme.Button(selected: page == game.AlmanacPage)));
        }
    }

    private static string FieldLetter(CropId crop) => crop.Value switch
    {
        "turnip" => "My niece left a footprint in the bed. I went to smooth it out and there was your turnip, two green ears in the heel of her boot.",
        "radish" => "Your radishes beat our cress out of the soil. The stems are already pink. My niece thinks we planted little matchsticks.",
        "carrot" => "I sowed your carrots where the sand blows over the wall. No green yet. My sister insists they like to keep us waiting.",
        "cabbage" => "We tucked your cabbage behind the wall. The salt blows right over it and lands on our laundry. We can live with stiff sheets.",
        "spinach" => "We tried the spinach in the shade of the drying nets. I marked the spot with a shell so we can see where the shade falls at noon.",
        _ => "Your eggplant has the warmest corner, by the oven. The baker offered to watch it for us if we share the first fruit."
    };
}
