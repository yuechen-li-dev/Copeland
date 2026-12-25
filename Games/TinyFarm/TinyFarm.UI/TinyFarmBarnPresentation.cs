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
    private static void Barn(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        if (game.PaddockBook)
        {
            Grazing(nodes, game, measurer);
            return;
        }
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("barn");
        var state = game.State;
        var player = TinyFarmIds.Player;
        var animal = game.BarnAnimal;
        int day = TinyFarmCommerce.Today(state);
        bool cow = game.Stall == DairyKind.Cow;
        bool repair = state.Slice?.Barn is null;

        Panel("book", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("heading", "A BARN OF OUR OWN", 74, 58, 436, true, TextSize.H1);
        Label("date", TinyFarmCalendar.Date(day).ToString(), 503, 68, 206);
        Label("money", $"{state.Actor(player).Money}c    Milk in bag   {state.ProductCount(player, TinyFarmBarn.Milk)}", 710, 68, 310, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 57, 171, style: TinyFarmUiTheme.Button()));
        bool paddocks = !repair && TinyFarmGrazing.Enabled(state);
        int width = paddocks ? 364 : 559;
        Button(BarnButton.Cow, "West stall   /   Cow", 69, 115, width, cow);
        Button(BarnButton.Goat, "East stall   /   Goat", 84 + width, 115, width, !cow);
        if (paddocks)
        {
            nodes.Add(StandardUI.Button("Paddocks   /   X", TinyFarmUiActions.Grazing[GrazingButton.Book],
                827, 115, 375, style: TinyFarmUiTheme.Button()));
        }
        Panel("portrait", 68, 173, 350, 409, 0x2A5042FF);
        if (animal is null)
        {
            Panel("plans", 433, 173, 770, 409, 0x1E4037FF);
            Label("stall", repair ? "The old dairy" : "An empty stall", 96, 508, 310, true, TextSize.H1);
            Label("offer", cow ? "Maple, a valley calf" : "Pippin, a hill kid", 469, 202, 675, true, TextSize.H1);
            Paragraph("story", cow
                ? "Maple knows the creak of a feed cart from three fields away. On fine mornings she takes the long way to the west grass."
                : "Pippin climbed out of her basket twice on the way down the pass. She likes the east hedge and a good scratch behind the horns.",
                472, 265, 444);
            Paragraph("growth", cow
                ? "Four fed dawns to grow. From the next fed dawn, two bottles per milking. A rich milking gives three after brushing."
                : "Three fed dawns to grow. From the next fed dawn, one bottle per milking. Brush before milking for a second bottle.",
                472, 393, 693);
            int price = repair ? TinyFarmBarn.RepairPrice : TinyFarmBarn.AdoptionPrice;
            string offer = repair ? "Repair + welcome" : "Welcome";
            Button(BarnButton.Welcome, $"{offer}   /   {price}c", 471, 508, 370);
            Label("starter", "Includes 8 meals", 879, 519, 297, true);
        }
        else
        {
            Panel("routine", 431, 173, 390, 409, 0x1E4037FF);
            Panel("chores", 834, 173, 369, 409, 0x28473CFF);
            Label("name", animal.Name, 94, 194, 302, true, TextSize.H1);
            string growth = animal.Adult ? $"{animal.Bottles} bottled" : $"Growth {animal.Growth}/{animal.Maturity}";
            Label("stage", $"{animal.Stage}   /   {growth}", 94, 463, 306);
            Label("bond", $"Trust   {animal.Trust}/10", 94, 511, 298, true);
            if (game.NamingAnimal)
            {
                Label("naming", "New brass tag", 452, 207, 344, true, TextSize.H1);
                Label("draft", game.AnimalDraft + "_", 452, 275, 345, true, TextSize.H1);
                Paragraph("rule", "Type a name up to twelve characters. Spaces, hyphens and apostrophes are welcome.", 453, 344, 340);
                Button(BarnButton.SaveName, "Keep name / Enter", 855, 278, 327);
                Button(BarnButton.CancelName, "Cancel / ESC", 855, 340, 327);
            }
            else
            {
                Label("goal", RoutineTitle(animal.Goal), 454, 196, 358, true, TextSize.H1);
                Paragraph("routine-text", RoutineText(animal, day), 455, 250, 334);
                string next = animal.Meals.Count > 0 ? animal.Meals[0].ToString() : "Empty";
                Label("rack", $"Rack   {animal.Meals.Count}/12   /   {next}", 454, 368, 349, true);
                Label("friend", animal.Met ? "Shared time today" : "One portion at dawn", 454, 411, 345);
                Paragraph("yield", MilkReport(animal, day), 454, 462, 336);
                Button(BarnButton.Brush, animal.Brushed == day ? "Brushed today" : "Brush coat", 854, 197, 329);
                Button(BarnButton.Milk, $"Milk   /   {animal.Yield(day)} ready", 854, 251, 329);
                Button(BarnButton.Rename, "Give a name", 854, 305, 329);
                Label("feed", "STOCK THIS RACK", 860, 371, 321, true);
                for (int i = 0; i < TinyFarmProvisioner.Feeds.Count; i++)
                {
                    int held = state.ProductCount(player, TinyFarmProvisioner.Feeds[i].Output);
                    Button(BarnButton.Protein + i, $"+  {(Ration)i}   /   {held} in bag", 854, 405 + 53 * i, 329);
                }
            }
        }
        string hint = "Left / right   Stall     Up / down   Choose chore     Enter   Confirm";
        string note = "Milk waits for you. Each stall holds one milking at a time.";
        if (animal is null)
        {
            note = TinyFarmBarn.Ready(state)
                ? "Hilda has the wagon ready. Choose a stall to welcome your new arrival."
                : "Raise a hen to her first egg to earn Hilda's help with the barn.";
        }
        else if (animal.Adult)
        {
            note = cow ? "Rich milk   /   4 trust, brushed yesterday and company, alfalfa or balanced feed."
                : "A gentle brush before milking earns an extra bottle.";
        }
        if (game.NamingAnimal)
        {
            hint = "Enter   Keep name     Escape   Cancel     Backspace   Erase";
        }
        Label("notice", game.BarnNotice.Length > 0 ? game.BarnNotice : note, 75, 599, 1126, true);
        Label("hint", hint, 75, 640, 1124);

        void Button(BarnButton action, string text, int x, int y, int width, bool tab = false)
        {
            bool selected = tab || game.BarnFocus == action;
            if (!tab && selected)
            {
                text = ">  " + text;
            }
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Barn[action], x, y, width,
                style: TinyFarmUiTheme.Button(selected: selected)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Paragraph(string id, string text, int x, int y, int width)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, width, id: key.Child(id),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), x, y));
        }

        void Panel(string id, int x, int y, int width, int height, uint color)
        {
            nodes.Add(StandardUI.Panel(x, y, width, height, id: key.Child(id), style: TinyFarmUiTheme.Panel(color)));
        }
    }

    private static string RoutineTitle(BarnGoal goal) => goal switch
    {
        BarnGoal.Manger => "At the manger",
        BarnGoal.Graze => "West grass",
        BarnGoal.Browse => "By the hedge",
        BarnGoal.Company => "Together",
        BarnGoal.Shelter => "Under cover",
        _ => "Fast asleep"
    };

    private static string RoutineText(DairyAnimal animal, int day) => animal.Goal switch
    {
        BarnGoal.Manger when animal.HomeDay == day => "Getting to know the sound of the feed scoop.",
        BarnGoal.Manger when animal.FieldMeal is not null => "The silo supplied a portion of hay this morning.",
        BarnGoal.Manger when animal.Breakfast is null => "Missed breakfast. Stock this rack before tomorrow.",
        BarnGoal.Manger => $"A good start with {animal.Breakfast.ToString()!.ToLowerInvariant()} feed this morning.",
        BarnGoal.Graze or BarnGoal.Browse when animal.FieldMeal?.Crop is ForageCrop crop =>
            $"{TinyFarmGrazing.Profile(crop).Name} for breakfast. Her rack stays stocked.",
        BarnGoal.Graze => "Nosing through the grass. She still needs her morning feed.",
        BarnGoal.Browse => "Picking the tender tips of the hedge by the east rail.",
        BarnGoal.Company => "Taking a break with her friend beside the path.",
        BarnGoal.Shelter when TinyFarmCalendar.Rains(day) => "Keeping dry under the deep eaves of the dairy.",
        BarnGoal.Shelter => "Settling into the straw in the warmth of the doorway.",
        _ => "Bedded down in the straw for the night."
    };

    private static string MilkReport(DairyAnimal animal, int day)
    {
        if (animal.MilkDay != 0)
        {
            if (animal.Meals.Count == 0 && !animal.Fed)
            {
                return "One milking kept. Restock the rack for more tomorrow.";
            }
            return animal.Rich && animal.Kind == DairyKind.Cow
                ? "Rich milk ready. Brush before milking for three bottles."
                : "Milk ready. Bring it to the stove with an egg for custard.";
        }
        if (animal.Milked == day)
        {
            return "Milked today. Leave a portion in the rack for tomorrow.";
        }
        if (!animal.Fed && animal.HomeDay < day)
        {
            return "Missed breakfast. Growth and milk wait for a fed dawn.";
        }
        return animal.Adult ? "All grown up. Milk starts next fed dawn." : "Still growing. Each fed dawn counts.";
    }
}
