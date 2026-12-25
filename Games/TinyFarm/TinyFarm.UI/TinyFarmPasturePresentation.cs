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
    private static void Pasture(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.StovePanel].Child("pasture");
        var state = game.State;
        var yard = state.Slice!.Pasture!;
        var player = TinyFarmIds.Player;
        int today = TinyFarmCommerce.Today(state);
        bool gate = yard.Gate == 0;
        Panel("book", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("title", "THE OLD PASTURE", 73, 59, 432, true, TextSize.H1);
        Label("date", TinyFarmCalendar.Date(today).ToString(), 474, 69, 273);
        Label("purse", $"{state.Actor(player).Money}c     {state.ProductCount(player, TinyFarmIds.Wood)} wood", 788, 69, 225, true);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 57, 171, style: TinyFarmUiTheme.Button()));
        Panel("picture", 68, 124, 340, 440, 0x284D40FF);

        if (yard.Coop == 0)
        {
            Panel("plan", 423, 124, 780, 440, 0x1E4037FF);
            Label("subject", gate ? "Hilda" : "The henhouse", 104, 477, 293, true, TextSize.H1);
            Label("caption", gate ? "The Salt & Cleaver" : "Three roosts", 104, 521, 284);
            Label("chapter", gate ? "A visit at the west gate" : "A roof before nightfall", 459, 158, 708, true, TextSize.H1);
            Paragraph("story", gate
                ? "Hilda lifts a rusty bell out of her basket.  'Hear that? My brother could call a whole flock in from the rain with this. Found it under all those sacks you sent up the pass.'"
                : "The old latch still works. Inside, three low perches sit under a patch of open sky. From the basket at your feet comes a small, impatient peep.", 461, 227, 677);
            Paragraph("offer", gate
                ? "'I've got the hinge. You bring a board. Once we get that coop dry again, there's a little yellow chick I'd like you to meet.'"
                : "Mend the roof to welcome Pip. Hilda has packed four breakfasts. Three fed mornings to grow up, then a first egg the morning after.", 461, 356, 680);
            Button(gate ? PastureButton.Mend : PastureButton.Roof, gate ? "Mend gate   /   1 wood" : "Mend roof   /   1 wood", 460, 484, 330);
            Button(gate ? PastureButton.BuyGate : PastureButton.BuyRoof, gate ? "Buy boards   /   4c" : "Buy boards   /   6c", 809, 484, 342);
        }
        else
        {
            var bird = yard.Flock[game.BirdIndex];
            Panel("care", 422, 124, 382, 440, 0x1E4037FF);
            Panel("supplies", 818, 124, 385, 440, 0x28473CFF);
            Label("name", bird.Name, 96, 146, 292, true, TextSize.H1);
            string lays = bird.Laid == 1 ? "1 egg laid" : $"{bird.Laid} eggs laid";
            Label("stage", bird.Adult ? $"Hen   /   {lays}" : $"Chick   /   Growth {bird.Growth} of 3", 94, 396, 302);
            Label("trust", $"Trust   {bird.Trust} / 10", 94, 438, 305, true);
            Label("feed", $"Feed   {yard.Feed.Count}/12", 852, 235, 166, true);
            Label("eggs", $"Nest   {bird.Eggs}/3", 1039, 235, 153, true);
            if (game.NamingAnimal)
            {
                Label("name-title", "A name of her own", 443, 153, 349, true, TextSize.H1);
                Label("draft", game.AnimalDraft + "_", 446, 229, 330, true, TextSize.H1);
                Paragraph("rule", "Type up to 12 letters. Spaces, hyphens and apostrophes are welcome.", 448, 299, 320);
                Button(PastureButton.SaveName, "Keep name / Enter", 445, 429, 335);
                Button(PastureButton.CancelName, "Cancel", 445, 488, 335);
            }
            else
            {
                Button(PastureButton.Previous, "<", 90, 494, 77);
                Label("number", $"{game.BirdIndex + 1} / {yard.Flock.Count}", 211, 504, 79);
                Button(PastureButton.Next, ">", 308, 494, 77);
                Label("dawn", "This morning", 446, 149, 337, true, TextSize.H1);
                Paragraph("report", MorningReport(bird), 447, 205, 327);
                Label("bag", $"Eggs in bag   {state.ProductCount(player, TinyFarmPasture.Egg)}", 447, 315, 327, true);
                Button(PastureButton.Tend, bird.Tended == today ? "Tended today" : "Tend " + bird.Name, 445, 370, 335);
                Button(PastureButton.Collect, $"Gather eggs   /   {bird.Eggs}", 445, 429, 335);
                Button(PastureButton.Rename, "Give a name", 445, 488, 335);
                for (int i = 0; i < TinyFarmProvisioner.Feeds.Count; i++)
                {
                    int held = state.ProductCount(player, TinyFarmProvisioner.Feeds[i].Output);
                    Button(PastureButton.Protein + i, $"+  {(Ration)i}   /   {held} in bag", 839, 284 + i * 57, 342);
                }
                Button(PastureButton.Adopt, yard.Flock.Count == TinyFarmPasture.Capacity
                    ? "All roosts taken" : $"Adopt a chick   /   {TinyFarmPasture.ChickPrice}c", 839, 488, 342);
            }
            string next = yard.Feed.Count == 0 ? "Empty" : yard.Feed[0].ToString();
            string portions = yard.Feed.Count < yard.Flock.Count
                ? $"Short by {yard.Flock.Count - yard.Feed.Count} at dawn"
                : "One portion per bird at dawn";
            Label("turn", $"{portions}.   {yard.Flock[yard.First].Name} eats first.   Next feed   /   {next}", 77, 582, 1125);
        }
        string hint = yard.Coop == 0 ? "UP / DOWN   Choose repair      ENTER   Confirm"
            : "Left / right   Bird     Up / down   Action     Enter   Confirm     Mill soybeans or maize for feed.";
        if (game.NamingAnimal)
        {
            hint = "Enter   Keep name      Escape   Cancel      Backspace   Erase one letter";
        }
        Label("message", game.PastureNotice.Length > 0 ? game.PastureNotice : hint, 77, 625, 1120, true);

        void Button(PastureButton action, string text, int x, int y, int width)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Pasture[action], x, y, width,
                style: TinyFarmUiTheme.Button(selected: game.PastureFocus == action)));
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

    private static string MorningReport(Chicken bird) => bird.Morning switch
    {
        HenMorning.Arrived => "Just home. Three fed mornings to grow up, then a first egg.",
        HenMorning.Growing => "A little taller today. Keep the feeder stocked for dawn.",
        HenMorning.Mature => "All grown up! Feed her tonight for her first egg.",
        HenMorning.Hungry => "Missed breakfast. Growth and laying pause until she eats.",
        HenMorning.Cold => "Too cold to lay. Tend her, reach 4 trust or give balanced feed.",
        HenMorning.Full => "No space to lay this morning. Eggs keep until gathered.",
        HenMorning.Double => "Two eggs! Trust, attention and balanced feed paid off.",
        _ => "A fresh egg. At 4 trust, tend and give balanced feed for two."
    };
}
