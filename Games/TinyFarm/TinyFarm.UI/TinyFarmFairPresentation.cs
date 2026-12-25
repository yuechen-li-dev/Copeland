using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Standard.Authoring;
using Machina.Standard.Theme;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void Fair(List<UiNode> nodes, TinyFarmGame game)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("fair");
        TinyFarmState state = game.State;
        FairProgress fair = state.Slice!.Fair!;
        int today = TinyFarmFair.Today(state);
        int show = TinyFarmFair.NextShow(state);
        bool open = TinyFarmFair.Open(state);
        VillageRequest request = TinyFarmFair.Request(state);
        int count = state.ProductCount(TinyFarmIds.Player, game.Definitions.Crop(request.Crop).HarvestItemId);
        bool delivered = TinyFarmFair.Delivered(state);
        string date = open ? "TODAY   /   06:00 - 22:00" : $"Judging   /   {TinyFarmCalendar.Date(show)}   /   06:00 - 22:00";
        nodes.Add(StandardUI.Panel(44, 42, 1192, 636, id: key, style: TinyFarmUiTheme.Panel(TinyFarmUiTheme.MenuBackground)));
        nodes.Add(StandardUI.Label("HARVEST FAIR", 70, 61, 360, id: key.Child("title"), size: TextSize.H1, color: TinyFarmUiTheme.Accent));
        if (TinyFarmFestival.Playing(state))
        {
            Button(FairChoice.Programme, "Activities", 310, 61, 163);
        }
        if (TinyFarmFestival.Enabled(state))
        {
            date = open ? "Willowmere Square   /   06:00 - 22:00" : $"Willowmere Square   /   {TinyFarmCalendar.Date(show)}";
        }
        Label("when", date, 495, 70, 522, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 61, 178, style: TinyFarmUiTheme.Button()));

        Panel("request", 66, 112, 454, 237);
        string season = TinyFarmCalendar.Date(today).Season.ToString().ToUpperInvariant();
        Label("season", season + "   /   " + state.Actor(request.Villager).Name + "'s request", 86, 130, 418, true);
        Label("note", request.Note, 86, 163, 422);
        Label("order", $"{game.CropName(request.Crop)} x{VillageRequest.Quantity}   /   {request.Reward(game.Definitions)}c", 202, 206, 303, true);
        Label("stock", $"In pockets   /   {count}", 202, 238, 303);
        Button(FairChoice.Deliver, delivered ? "Delivered" : "Deliver produce", 87, 292, 412);

        Panel("ribbons", 66, 361, 454, 225);
        Label("record", $"RIBBONS   /   {fair.Ribbons} earned", 86, 380, 413, true);
        if (fair.Last is FairResult result)
        {
            FarmDate won = TinyFarmCalendar.Date(result.Day);
            GiantSpecimen prize = result.Entry;
            Label("won", $"Y{won.Year}  {won}   /   {result.Ribbon}", 221, 423, 286, true);
            Label("winner", $"Giant {prize.Crop.Value} #{prize.Care.Number}", 221, 456, 286);
            Label("weight", $"{TinyFarmGiants.Weight(prize.Grams)}   /   {result.Coins}c", 221, 489, 286);
            Label("thanks", "Silver at 100 points. Gold at 110.", 86, 543, 418);
        }
        else
        {
            Label("limits", "One giant each season on day 21.", 86, 427, 418);
            Label("rules", "Silver at 100 points. Gold at 110.", 86, 462, 418);
            Label("bonus", "Prize = base price + 10 / 20 / 30c.", 86, 497, 418);
            Label("optional", "Skip a fair and keep your harvest.", 86, 542, 418, true);
        }

        Panel("stand", 533, 112, 678, 474);
        string stand = fair.Display is ItemId id ? state.Item(id).Name : "Empty";
        Label("display", $"ON THE STAND   /   {stand}", 554, 130, 630, true);
        bool displayed = false;
        if (game.FairItem is ItemState item && item.Specimen is GiantSpecimen entry)
        {
            displayed = fair.Display == item.Id;
            FairScore score = TinyFarmFair.Judge(game.Definitions, entry, show);
            string where = item.Owner == TinyFarmIds.Player ? "Pockets" : "Chest";
            Label("name", $"{item.Name}   /   {where}", 803, 181, 397, true);
            Label("size", $"Lv{entry.Level}   /   {TinyFarmGiants.Weight(entry.Grams)}", 803, 216, 397);
            Label("score", $"Size {score.Size}   Care {score.Care}   Rarity {score.Rarity}", 803, 251, 397);
            Label("forecast", $"{score.Points} pts   /   {score.Ribbon}   /   {item.Price + score.Bonus}c", 803, 286, 397, true);
            int pickup = TinyFarmMarket.NextPickup(state);
            int price = TinyFarmGiants.SalePrice(game.Definitions, entry, pickup);
            Label("shipping", $"Shipping {TinyFarmCalendar.Date(pickup)}   /   {price}c", 803, 321, 397);
            Label("mara", "Mara   /   " + TinyFarmFair.Mara(entry), 554, 371, 639);
            Label("sela", "Sela   /   " + TinyFarmFair.Sela(score), 554, 403, 639);
        }
        else if (game.EnteredToday)
        {
            FairResult prize = fair.Last!;
            Label("winner-title", $"{prize.Ribbon.ToString().ToUpperInvariant()} RIBBON", 803, 194, 390, true);
            Label("winning-name", $"Giant {prize.Entry.Crop.Value} #{prize.Entry.Care.Number}", 803, 238, 390);
            Label("awarded", $"{TinyFarmGiants.Weight(prize.Entry.Grams)}   /   +{prize.Coins}c", 803, 275, 390, true);
            Label("judged", "Sela   /   I'll tell the whole market about this one!", 554, 378, 635);
            Label("next", "Your next chance to enter is next season.", 554, 410, 635);
        }
        else
        {
            Label("start", "GROW AN ENTRY", 803, 185, 386, true);
            Label("rank", "Reach Farming 1 and press V.", 803, 224, 394);
            Label("breed", "Breed four matching packets.", 803, 258, 394);
            Label("water", "Water the whole bed daily.", 803, 292, 394);
            Label("mara", "Mara   /   I look for good seed and steady watering.", 554, 371, 639);
            Label("sela", "Sela   /   A giant grown in its slow season? Extra points!", 554, 403, 639);
        }
        Button(FairChoice.Previous, "< Prev", 554, 454, 117);
        Button(FairChoice.Next, "Next >", 681, 454, 117);
        Button(FairChoice.Display, displayed ? "Take down" : "Put on display", 810, 454, 379);
        string action = open ? "Enter giant" : $"Opens {TinyFarmCalendar.Date(show)}";
        if (open && !displayed)
        {
            action = "Display a giant to enter";
        }
        if (open && TinyFarmFestival.Enabled(state) && !TinyFarmFestival.InSquare(state))
        {
            action = "Enter in Willowmere Square";
        }
        if (game.EnteredToday)
        {
            action = "Ribbon awarded";
        }
        if (game.ConfirmEntry)
        {
            action = "Confirm handover";
        }
        Button(FairChoice.Enter, action, 554, 521, 635);
        string help = "Displaying keeps a giant safe. Entering gives it to the village permanently.";
        if (game.FairItem?.Specimen?.Ship == true)
        {
            help = "Marked for shipping! Putting this giant on display will cancel the sale.";
        }
        else if (displayed && !game.EnteredToday)
        {
            help = "Safe on display. Take it down to ship, or enter it permanently on fair day.";
        }
        Label("notice", game.FairNotice.Length > 0 ? game.FairNotice : help, 70, 608, 1140, true);
        Label("keys", $"ARROWS   Choose     ENTER   Use     ESC   Return       /       {TinyFarmCalendar.Date(today)}    {state.Actor(TinyFarmIds.Player).Money}c", 70, 641, 1138);

        ContestLink(nodes, game);

        void Panel(string id, int x, int y, int width, int height)
        {
            nodes.Add(StandardUI.Panel(x, y, width, height, id: key.Child(id), style: TinyFarmUiTheme.Panel(0x203D34FF)));
        }

        void Label(string id, string text, int x, int y, int width, bool accent = false)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id),
                color: accent ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Button(FairChoice choice, string text, int x, int y, int width)
        {
            bool disabled = !game.FairChoiceAvailable(choice);
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.FairActions[choice], x, y, width,
                disabled: disabled, style: TinyFarmUiTheme.Button(selected: !disabled && game.FairFocus == choice, disabled: disabled)));
        }
    }
}
