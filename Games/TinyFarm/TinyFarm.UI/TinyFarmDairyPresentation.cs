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
    private static void MilkAndRennet(List<UiNode> nodes, TinyFarmGame game)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("rennet");
        var state = game.State;
        var book = TinyFarmDairy.Progress(state);
        var batch = game.MilkBatch;
        int day = TinyFarmCommerce.Today(state);
        int station = game.DairyStation;
        bool notes = station == 4;
        int bottles = state.ProductCount(TinyFarmIds.Player, TinyFarmBarn.Milk);
        Label("title", "MILK & RENNET", 70, 113, 361, true, TextSize.H1);
        Label("date", TinyFarmDairy.Stamp(day), 466, 121, 259);
        Label("stock", $"Milk in bag   {bottles}     Batches   {book.Started}", 767, 121, 436, true);
        for (int i = 0; i < 2; i++)
        {
            var pot = book.Pot(i);
            string name = pot?.Recipe.ToString() ?? "Empty";
            if (pot is not null && day >= pot.Due)
            {
                name = "Ready";
            }
            Button(CellarButton.PotLeft + i, $"Pot {i + 1} / {name}", 69 + 231 * i, 163, 223, station == i);
            var wheel = book.Shelf(i);
            string age = wheel is null ? "Empty" : wheel.Age(day) + "d";
            Button(CellarButton.Upper + i, (i == 0 ? "Upper" : "Lower") + " / " + age,
                531 + 231 * i, 163, 223, station == i + 2);
        }
        Button(CellarButton.DairyNotes, $"Notes / {book.Journal.Count}", 993, 163, 212, notes);
        Panel("plate", 69, 316, 0x345849FF);
        Panel("bench", 397, 808, 0x203F35FF);
        string notice = game.CellarNotice;
        string hint = "Left / right   Station     Enter   Confirm     ESC   Close";
        if (station < 2 && batch is null)
        {
            var recipe = game.MilkRecipe;
            var culture = game.MilkCulture;
            var choice = game.SelectedMilk;
            int generation = book.Generation(culture);
            int wait = TinyFarmDairy.Duration(recipe, culture, generation);
            string source = choice?.Source?.Name ?? "Plain milk";
            if (choice is null)
            {
                source = "No milk";
            }
            string method = recipe == DairyRecipe.Curd ? "Rennet curds" : recipe.ToString();
            var preview = new DairyBatch(book.Started + 1, recipe, culture, generation, choice?.Source, day);
            var sample = new DairyNote(preview, preview.Due);
            int price = TinyFarmMarket.NextPrice(state, game.Definitions.Item(sample.Product)) + sample.Bonus;
            string duration = wait == 1 ? "One dawn" : "Two dawns";
            Caption(method, $"{duration}   /   {price}c");
            Button(CellarButton.MilkLot, $"{source} x{choice?.Count ?? 0}  >", 420, 240, 304);
            Button(CellarButton.MilkRecipe, method + "  >", 733, 240, 237);
            Button(CellarButton.MilkCulture, culture + "  >", 979, 240, 201);
            Line("milk", choice is null ? "Milk the herd or visit the Salt & Cleaver." : Source(choice.Source), 307, true);
            Line("pot", $"{culture}   /   Generation {generation}     Ready {TinyFarmDairy.Stamp(day + wait)}", 354);
            Line("starter", culture == DairyCulture.Hearth
                ? "Hearth sets thick yogurt in a single dawn."
                : "Brook ripens cream for butter in a single dawn.", 395);
            Line("culture", generation < 3 ? "At generation 3 this starter sets curds in one dawn."
                : "Mature starter. One dawn for curds with thistle rennet.", 435);
            string action = recipe switch
            {
                DairyRecipe.Curd => "Set with thistle rennet   /   2 milk",
                DairyRecipe.Butter => "Culture the cream   /   1 milk",
                _ => "Set yogurt   /   1 milk"
            };
            Button(CellarButton.Primary, action, 420, 508, 757, true);
            Advice(recipe == DairyRecipe.Curd
                ? "Thistle rennet supplied. Drain fresh or press a wheel for 7, 28 or 112 days."
                : "Each finished pot keeps a spoonful of starter for the next batch and earns 2 XP.");
            hint = "Left / right   Station    Up / down   Recipe    X   Milk    R   Culture    Enter   Set";
        }
        else if (batch is null)
        {
            Caption(notes ? "Dairy notes" : "Empty shelf", notes ? "Twelve labels" : "Wheel press");
            Line("empty", notes ? "A little book with room for twelve labels." : "The press is ready for a wheel.", 263, true);
            Line("start", "Set two bottles of milk with thistle rennet in a pot.", 326);
            Line("choice", "Once set, collect fresh cheese or press the curds.", 373);
            Line("age", "Cut at 7, 28 or 112 days for a different finish.", 420);
            Line("press-limit", "One press per dawn. Two shelves for aging.", 508, true);
            if (notice.Length == 0)
            {
                notice = "Use left and right to visit either pot, the two shelves and your dairy notes.";
            }
        }
        else
        {
            int end = notes ? game.SelectedNote!.Finished : day;
            int age = batch.Age(end);
            bool wheel = batch.Pressed > 0;
            string name = batch.Recipe switch
            {
                DairyRecipe.Butter => "Cultured butter",
                DairyRecipe.Curd => "Fresh cheese",
                _ => "Yogurt"
            };
            if (wheel)
            {
                name = age < 7 ? "Setting rind" : TinyFarmDairy.Wheel(age).Name;
            }
            string ageLabel = age == 1 ? "Age   1 day" : $"Age   {age} days";
            Caption(name, wheel ? ageLabel : $"Batch {batch.Number}");
            Line("heading", $"Batch {batch.Number}    {batch.Culture}   /   Gen {batch.Generation}    Set {TinyFarmDairy.Stamp(batch.Started)}", 240, true);
            Line("origin", Source(batch.Source), 290);
            if (notes)
            {
                int position = game.DairyPageIndex + 1;
                Line("entry", $"Finished {TinyFarmDairy.Stamp(end)}    Label {position} of {book.Journal.Count}", 341, true);
                Button(CellarButton.Previous, "<   Newer", 420, 508, 367);
                Button(CellarButton.Next, "Older   >", 801, 508, 376);
                hint = "Left / right   Station     Up / down   Browse labels     ESC   Close";
                notice = "The last twelve labels stay here even after the food leaves your bag.";
            }
            else if (wheel)
            {
                Line("press", $"Pressed {TinyFarmDairy.Stamp(batch.Pressed)}   /   Safe to leave on the shelf.", 341, true);
                Button(CellarButton.Primary, age < 7 ? "Rind forming" : $"Cut wheel   /   {Price()}c", 420, 508, 757, age >= 7);
                Advice("Cutting fixes the age. A wheel in your bag will keep that finish.");
            }
            else
            {
                bool ready = day >= batch.Due;
                Line("due", "Ready   /   " + TinyFarmDairy.Stamp(batch.Due), 341, true);
                bool curds = batch.Recipe == DairyRecipe.Curd;
                string action = batch.Recipe switch
                {
                    DairyRecipe.Butter => "Churn butter",
                    DairyRecipe.Curd => "Drain fresh cheese",
                    _ => "Spoon out yogurt"
                };
                Button(CellarButton.Primary, $"{action}   /   {Price()}c", 420, 508, curds ? 389 : 757, ready);
                if (curds)
                {
                    Button(CellarButton.WheelPress, "Press a wheel   /   R", 823, 508, 354);
                }
                if (curds && ready)
                {
                    Advice(TinyFarmDairy.Blocked(state, game.DairyOrder(true))
                        ?? $"Press now for {Price(7)}c in 7 days, {Price(28)}c in 28 or {Price(112)}c in 112.");
                }
                else
                {
                    Advice("Take the batch when you like. The next generation begins when the pot is emptied.");
                }
            }
            Line("flavour", batch.Tasting(end), 393);
            if (wheel)
            {
                Line("prices", $"7d   {Price(7)}c       28d   {Price(28)}c       112d   {Price(112)}c", 445, true);
            }
            else
            {
                Line("finish", $"Ships for {Price()}c.   Rich milk adds 2c to the base price.", 445, true);
            }

            int Price(int? at = null)
            {
                var item = at.HasValue ? TinyFarmDairy.Wheel(at.Value) : game.Definitions.Item(batch.Product(end));
                return TinyFarmMarket.NextPrice(state, item) + (batch.Source?.Rich == true ? 2 : 0);
            }
        }

        Label("notice", notice, 73, 593, 1136, true);
        Label("keys", hint, 73, 638, 1136);

        void Advice(string fallback)
        {
            if (notice.Length == 0)
            {
                notice = TinyFarmDairy.Blocked(state, game.DairyOrder()) ?? fallback;
            }
        }

        static string Source(MilkOrigin? milk)
        {
            if (milk is null)
            {
                return "Plain milk   /   Hilda's counter or an older bottle";
            }
            string grade = milk.Rich ? "Rich" : "Regular";
            string diet = milk.Diet switch
            {
                "Unknown" => "Earlier milking",
                "WinterRye" => "Winter rye",
                _ => milk.Diet
            };
            return $"{milk.Name}   {milk.Kind}   /   {TinyFarmDairy.Stamp(milk.Produced)}   {diet}   {grade}";
        }

        void Caption(string name, string detail)
        {
            Label("name", name, 102, 472, 276, true);
            Label("detail", detail, 102, 516, 276);
        }

        void Line(string id, string text, int y, bool gold = false) => Label(id, text, 421, y, 761, gold);

        void Panel(string id, int x, int width, uint color)
        {
            nodes.Add(StandardUI.Panel(x, 221, width, 351, id: key.Child(id), style: TinyFarmUiTheme.Panel(color)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Button(CellarButton button, string text, int x, int y, int width, bool selected = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Cellar[button], x, y, width,
                style: TinyFarmUiTheme.Button(selected: selected)));
        }
    }
}
