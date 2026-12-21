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
    private static void Glass(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("glass");
        var state = game.State;
        var garden = state.Slice!.Glass;
        var player = state.Actor(TinyFarmIds.Player);
        int day = TinyFarmCommerce.Today(state);
        bool open = TinyFarmGlass.Open(state);
        var selected = game.GlassSelection;
        var variety = TinyFarmGlass.Plants[(int)selected];
        var cure = TinyFarmGlass.Cures[(int)selected];
        var sweet = TinyFarmGlass.Sweets[(int)selected];
        var work = game.GlassWork;
        string title;
        string subtitle;
        string story;
        string hint;
        string notice = game.GlassNotice;

        Panel("frame", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("heading", "THE GLASS GARDENS", 73, 58, 446, true, TextSize.H1);
        Label("date", $"{TinyFarmCalendar.Date(day)}   {TinyFarmCommerce.Clock(state.Minute)}", 523, 68, 234);
        Label("spirit", $"{player.Rpg!.SpiritCurrent} SP     {player.Money} coins", 783, 68, 240, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1032, 57, 168, style: TinyFarmUiTheme.Button()));
        Panel("page", 775, 115, 427, 500, 0x1F4037FF);
        if (open)
        {
            Button(GlassButton.Garden, "Conservatory", 69, 115, 220);
            Button(GlassButton.Curing, "Curing tray", 300, 115, 220);
            Button(GlassButton.Sweets, "Confectionery", 531, 115, 226);
            foreach (var crop in Enum.GetValues<GlassCrop>())
            {
                int i = (int)crop;
                string name = game.GlassPage switch
                {
                    GlassButton.Sweets => TinyFarmGlass.Sweets[i].Name,
                    GlassButton.Curing => TinyFarmGlass.Cures[i].Name,
                    _ => TinyFarmGlass.Plants[i].Name
                };
                Button(GlassButton.Cacao + i, name, 69 + 231 * i, 571, 220);
            }
        }
        else
        {
            Panel("plan", 69, 115, 688, 500, 0x234747FF);
            Label("signature", "FERN ISLE     /     A letter from Nima", 127, 559, 600, true);
        }

        if (!open)
        {
            title = "A little summer";
            subtitle = "Plans from Fern Isle";
            story = "I found a glazier who knows your river. Give him a corner of the farm and I'll send a sapling, a cutting and a crown.";
            hint = "48c includes three plants, a curing tray and eight bag slots. Ready next dawn.";
            if (!TinyFarmGlass.Invited(state))
            {
                int paid = state.Slice.Harbour?.Completed ?? 0;
                hint = $"Overseas payments   {paid} / 2. Finish Amaru's trials and use Y for Merchant Seasons.";
            }
            else if (garden is not null)
            {
                subtitle = $"Opens on {TinyFarmCalendar.Date(garden.Built + 1)}";
                story = "The panes are in. The glazier tests the copper pipes and the first mist settles on the roof.";
                hint = "Sleep at home. Open O tomorrow to plant your first three perennials.";
            }
        }
        else if (game.GlassPage == GlassButton.Curing)
        {
            title = cure.Name;
            subtitle = $"One {variety.Harvest.ToLowerInvariant()} per batch";
            story = cure.Story;
            hint = $"{cure.First + cure.Finish} dawns for {cure.Count} x {cure.Name}. Ships for {cure.Value}c each.";
            if (garden!.Tray is { } tray)
            {
                string when = TinyFarmCalendar.Date(TinyFarmGlass.TrayDue(tray)).ToString();
                string step = TinyFarmGlass.NeedsTurn(tray) ? TinyFarmGlass.Cures[(int)tray.Crop].Turn : "Collect";
                hint = $"Tray in use by {tray.Crop}. {step} from {when}.";
                if (tray.Crop != selected)
                {
                    hint += " Select its batch to continue.";
                }
            }
            Label("raw", $"{variety.Harvest} in bag   {Held(variety.Raw)}", 801, 374, 376);
            Label("cured", $"{cure.Name} in bag   {Held(cure.Output)}", 801, 405, 376);
        }
        else if (game.GlassPage == GlassButton.Sweets)
        {
            title = sweet.Name;
            int value = TinyFarmMarket.NextPrice(state, game.Definitions.Item(sweet.Output));
            subtitle = $"Ships for {value}c     /     In bag   {Held(sweet.Output)}";
            story = sweet.Story;
            hint = $"Restores {sweet.Food.HealthRestore} HP and {sweet.Food.SpiritRestore} SP. Share with a neighbour or check Bram's orders.";
            int line = 374;
            foreach (var ingredient in sweet.Ingredients)
            {
                var item = game.Definitions.Item(ingredient.Product);
                Label(item.Id.Value, $"{item.Name}   {Held(item.Id)} / {ingredient.Count} needed", 801, line, 379);
                line += 31;
            }
        }
        else
        {
            title = variety.Name;
            var plant = garden!.Plant(selected);
            var stage = TinyFarmGlass.Stage(state, selected);
            int yieldCount = TinyFarmGlass.Yield(selected, plant);
            subtitle = stage switch
            {
                GlassStage.Empty => "Ready to plant",
                GlassStage.Flowering => "In bloom   /   Care needed",
                GlassStage.Setting => $"Pick from {TinyFarmCalendar.Date(TinyFarmGlass.Due(selected, plant!))}",
                GlassStage.Ripe => "Ready to harvest",
                _ => $"{stage}   /   Blooms {TinyFarmCalendar.Date(TinyFarmGlass.Due(selected, plant!))}"
            };
            story = stage switch
            {
                GlassStage.Empty => $"Nima sent a {variety.Name.ToLowerInvariant()} start. Its first flowers come after {variety.Bloom} dawns. After harvest it flowers again in {variety.Repeat}.",
                GlassStage.Setting => "The wicks are full. The fruit ripens under glass even in winter. It will keep until you pick it.",
                GlassStage.Ripe => $"Pick {yieldCount} x {variety.Harvest}. The next flush grows from the same pot without buying another plant.",
                _ => variety.Advice
            };
            hint = garden.SunDay == day
                ? "Mirror used. It catches the sun again at dawn."
                : "Aim the sun mirror at one growing pot daily to bring bloom one dawn closer.";
            if (stage == GlassStage.Flowering)
            {
                var care = TinyFarmGlass.Treatments[(int)selected];
                string price = care.Supply is ProductId supply
                    ? $"{care.Spirit} SP + 1 {game.Definitions.Item(supply).Name} (held {Held(supply)})"
                    : $"{care.Spirit} SP";
                int extraYield = variety.Yield + care.ExtraYield;
                var due = TinyFarmCalendar.Date(day + variety.Ripen + care.ExtraDays);
                hint = $"X   {care.Name} costs {price}. Pick {extraYield} on {due}.";
            }
            string cycle = $"Harvests   {plant?.Picks ?? 0}     /     In bag   {Held(variety.Raw)}";
            if (stage == GlassStage.Flowering)
            {
                cycle = $"Usual care   /   Pick {yieldCount} on {TinyFarmCalendar.Date(day + variety.Ripen)}";
            }
            Label("cycles", cycle, 801, 374, 376);
            Label("yield", $"Yield   {yieldCount} x {variety.Harvest}   {variety.Price}c each", 801, 405, 376);
        }

        Label("name", title, 801, 147, 377, true, TextSize.H1);
        Label("subtitle", subtitle, 801, 212, 375, true);
        Paragraph("story", story, 258);
        Paragraph("hint", hint, 447, true);
        if (work is GlassAction action)
        {
            string verb = action switch
            {
                GlassAction.Build => $"Build for {TinyFarmGlass.Construction}c",
                GlassAction.Plant => variety.Start,
                GlassAction.Sun => "Aim sun mirror",
                GlassAction.Tend => variety.Care,
                GlassAction.Pick => "Harvest",
                GlassAction.Prepare => cure.Method,
                GlassAction.Turn => cure.Turn,
                GlassAction.Collect => "Collect batch",
                _ => "Make one"
            };
            int cost = TinyFarmGlass.Spirit(action, selected);
            if (cost > 0)
            {
                verb += $"  {cost} SP";
            }
            if (action == GlassAction.Tend)
            {
                Button(GlassButton.Primary, verb, 801, 552, 191, !TinyFarmGlass.AtHome(state));
                Button(GlassButton.Special, "X  " + TinyFarmGlass.Treatments[(int)selected].Name,
                    1000, 552, 177, !TinyFarmGlass.AtHome(state));
            }
            else
            {
                Button(GlassButton.Primary, verb, 801, 552, 376, !TinyFarmGlass.AtHome(state));
            }
        }
        if (!TinyFarmGlass.AtHome(state))
        {
            notice = "Visit your farm or farmhouse to work in the conservatory.";
        }
        if (notice.Length == 0)
        {
            notice = "LEFT / RIGHT   Page     UP / DOWN   Select     ENTER   Confirm     ESC   Close";
        }
        Label("notice", notice, 76, 636, 1120, game.GlassNotice.Length > 0);

        int Held(ProductId item) => state.ProductCount(TinyFarmIds.Player, item);

        void Button(GlassButton button, string text, int x, int y, int width, bool disabled = false)
        {
            bool active = button == game.GlassPage || button == GlassButton.Cacao + (int)selected || button == GlassButton.Primary;
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Glass[button], x, y, width, disabled: disabled,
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
