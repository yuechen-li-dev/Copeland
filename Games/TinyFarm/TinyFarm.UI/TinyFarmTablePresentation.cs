using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Standard.Authoring;
using Machina.Standard.Text;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void ChangingTable(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("table");
        var state = game.State;
        var crop = game.Definitions.Crop(game.TableCrop);
        var entry = TinyFarmExchange.Entry(state, crop.Id);
        var stage = TinyFarmTable.Stage(state, game.Definitions, crop.Id);
        var guests = TinyFarmTable.Guests(state, game.Definitions, crop.Id);
        var line = game.TableLine;
        var dish = TinyFarmTable.Special(line);
        int day = TinyFarmCommerce.Today(state);
        int recipes = TinyFarmTable.Learned(state, game.Definitions, crop.Id);
        bool tomato = crop.Id == TinyFarmExchange.Tomato;
        int held = state.ProductCount(TinyFarmIds.Player, crop.HarvestItemId);
        int seed = state.ProductCount(TinyFarmIds.Player, crop.SeedItemId);
        string title = "Room for one more";
        string text;
        string next;
        string? primary = null;
        string? alternate = null;
        if (line.Tasted == 0)
        {
            text = tomato
                ? "Bram sets out the sugar. Red as a berry, isn't it? Then he looks across the counter at the salt cellar. What did your friend on the boat say?"
                : "Bram turns the tuber over. Eyes and a jacket, you say? I once had a deckhand who came aboard with less.";
            next = entry.First == 0 ? "Harvest your first crop, then bring one to Bram."
                : "Stand beside Bram and offer one from your harvest. This counts as today's gift.";
            if (entry.First > 0)
            {
                primary = "Give 1 to Bram";
            }
        }
        else if (line.Batch == 0)
        {
            title = tomato ? "Sugar, then salt" : "The heel of the loaf";
            text = tomato
                ? "The sugar just sat there. Then I tried salt. I had to fetch a heel of bread to wipe the board clean. Do we cook it down or keep that sharp little bite?"
                : "I baked it in the ashes. Ada took one bite and put her bread back. First time I've seen her leave the heel. Shall we try a thick soup or crisp up the edges?";
            next = recipes == 0
                ? "Discover a recipe with this crop at your stove. Come back with two after a night's rest."
                : "Give Bram a night to try it. Bring two to the Copper Kettle tomorrow.";
            if (game.TableStep == TableAction.First)
            {
                next = "Bring two to Bram at the open tavern. Choose a permanent house dish.";
                primary = TinyFarmTable.Choice(crop.Id, TableAction.First).Name;
                alternate = TinyFarmTable.Choice(crop.Id, TableAction.Second).Name;
                if (game.ConfirmStyle is TableAction choice)
                {
                    var chosen = TinyFarmTable.Choice(crop.Id, choice);
                    title = chosen.Name;
                    text = chosen.Story;
                    next = "Spend two from your harvest for this permanent dish? UP / DOWN changes the recipe.";
                    primary = "Cook together";
                    alternate = "Go back";
                }
            }
        }
        else
        {
            title = dish!.Name;
            text = dish.Story;
            next = "Finish the goals below. Give meals to neighbours with P and save seed for Sela.";
            if (line.Batch == day)
            {
                next = "On the menu tomorrow. Share homemade or tavern dishes with neighbours using P.";
            }
            else if (game.TableStep == TableAction.Share)
            {
                next = "Give one planting to Sela at the General Store. She'll raise stock for the village.";
                primary = "Share 1 seed";
            }
            else if (line.Shared == day)
            {
                next = "The beds are planted. Look for seed and fresh orders in Willowmere from tomorrow.";
            }
            else if (stage == Adoption.Established)
            {
                next = "Sela buys the harvest and sells seed. Join the fair table from noon on the 21st with H.";
            }
            else if (stage == Adoption.Traditional)
            {
                text = $"On {TinyFarmCalendar.Date(line.Feast)} Bram set out twelve servings of {dish.Name}. By the time he turned around, someone had fetched the other twelve.";
                next = "A village tradition. Look for it on the fair table and in orders on the square.";
            }
        }

        Panel("book", 45, 40, 1190, 640, TinyFarmUiTheme.MenuBackground);
        Label("title", "A Changing Table", 74, 69, 398, true, TextSize.H1);
        BookTabs(nodes, game);
        nodes.Add(StandardUI.Button("Back / ESC", TinyFarmUiActions.Close, 1047, 66, 153, style: TinyFarmUiTheme.Button()));
        Panel("picture", 68, 137, 362, 431, 0x234747FF);
        Label("caption", $"Bram   /   {game.CropName(crop.Id)}", 90, 485, 318, true);
        Label("stock", $"Bag   {held} produce    {seed} seed", 90, 520, 322);
        Panel("paper", 447, 137, 755, 431, 0x1F4037FF);
        Label("stage", $"{game.CropName(crop.Id).ToUpperInvariant()}   /   {stage.ToString().ToUpperInvariant()}", 474, 162, 432, true);
        if (game.SecondCrop && !game.ConfirmStyle.HasValue)
        {
            Button(AlmanacButton.Next, tomato ? "View potato" : "View tomato", 944, 152, 229);
        }
        Label("dish", title, 474, 205, 684, true, TextSize.H1);
        Paragraph("story", text, 259, false);
        Paragraph("next", next, 362, true);
        Label("goals", $"Picks {Math.Min(entry.Picks, 2)}/2     Recipes {Math.Min(recipes, 3)}/3     Homes {Math.Min(guests.Length, 2)}/2     Seed {(line.Shared > 0 ? "given" : "due")}",
            474, 438, 698);
        if (primary is not null)
        {
            Button(AlmanacButton.Primary, primary, 474, 492, 329);
        }
        else
        {
            var names = guests.Take(5).Select(id => state.Actor(id).Name);
            Label("guests", guests.Length == 0 ? "No suppers shared yet." : "At home   /   " + string.Join(", ", names),
                474, 501, 689, true);
        }
        if (alternate is not null)
        {
            Button(AlmanacButton.Alternative, alternate, 818, 492, 350);
        }
        string notice = game.AlmanacNotice;
        if (notice.Length == 0)
        {
            notice = line.Shared > 0
                ? $"Willowmere   /   First taste {TinyFarmCalendar.Date(line.Tasted)}     First batch {TinyFarmCalendar.Date(line.Batch)}     Seed shared {TinyFarmCalendar.Date(line.Shared)}"
                : "Share a batch with Bram, then meet all four goals to establish this crop.";
        }
        Label("notice", notice, 78, 588, 1125, true);
        Label("keys", "LEFT / RIGHT   Tabs     UP / DOWN   Crop or recipe     ENTER   Confirm     ESC   Close", 78, 630, 1125);

        void Button(AlmanacButton action, string label, int x, int y, int width)
        {
            nodes.Add(StandardUI.Button(label, TinyFarmUiActions.Almanac[action], x, y, width,
                style: TinyFarmUiTheme.Button(selected: action == AlmanacButton.Primary)));
        }

        void Paragraph(string id, string content, int y, bool gold)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(content, 689, id: key.Child(id),
                foreground: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text, measurer: measurer), 474, y));
        }

        void Panel(string id, int x, int y, int width, int height, uint colour)
        {
            nodes.Add(StandardUI.Panel(x, y, width, height, id: key.Child(id), style: TinyFarmUiTheme.Panel(colour)));
        }

        void Label(string id, string label, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(label, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }
    }
}
