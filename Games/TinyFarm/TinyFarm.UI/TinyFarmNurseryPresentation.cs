using Machina.Core.Nodes;
using Machina.Standard.Authoring;
using Machina.Standard.Text;
using Machina.Standard.Theme;
using Machina.Core.Styling;
using TinyFarm.Core;
using TinyFarm.InputMan;
using static TinyFarm.Core.TinyFarmNursery;

namespace TinyFarm.Native;

internal static partial class TinyFarmMenuPresentation
{
    private static void Nursery(List<UiNode> nodes, TinyFarmGame game, IMachinaTextMeasurer? measurer)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.TinyFarmMenu].Child("family");
        var state = game.State;
        var book = Book(state);
        int day = TinyFarmCommerce.Today(state);
        int index = game.FamilyIndex;
        bool history = game.RegisterOpen;
        int count = history ? book.Retired.Count : Residents(state).Length;
        if (game.TreeOpen)
        {
            count = game.FamilyTree.Length;
        }
        string notice = game.FamilyNotice;
        string controls = "Left / right   Animal     Up / down   Match     X   Change page     Enter   Select";
        Panel("frame", 45, 38, 1190, 644, TinyFarmUiTheme.MenuBackground);
        Label("title", "WILLOW COMMON", 73, 58, 415, true, TextSize.H1);
        Label("today", $"{TinyFarmCalendar.Date(day)}      {state.Actor(TinyFarmIds.Player).Money} coins", 574, 68, 428);
        nodes.Add(StandardUI.Button("Close / ESC", TinyFarmUiActions.Close, 1030, 57, 171, style: TinyFarmUiTheme.Button()));
        Button(FamilyButton.Nursery, "Nursery", 70, 114, 189, !history && !game.TreeOpen);
        Button(FamilyButton.Pedigree, "Pedigree", 273, 114, 193, game.TreeOpen);
        Button(FamilyButton.Register, $"Retired   /   {book.Retired.Count}", 480, 114, 206, history);
        Button(FamilyButton.Previous, "<  Previous", 735, 114, 153);
        Label("page", $"{Math.Min(index + 1, count)} / {count}", 929, 122, 115, true);
        Button(FamilyButton.Next, "Next  >", 1050, 114, 151);
        if (game.TreeOpen)
        {
            int first = game.TreeStart;
            var selected = game.FamilyTree[index];
            for (int i = first; i < Math.Min(first + 4, count); i++)
            {
                var member = game.FamilyTree[i];
                var relative = member.Animal;
                int x = 70 + (i - first) * 286;
                Panel("card-" + i, x, 177, 273, 359, i == index ? 0x416650FFu : 0x203F35FFu);
                string status = member.ArchiveIndex < 0 ? "At home" : "Retired";
                if (TinyFarmShow.Titles(state, relative) > 0)
                {
                    status += " *";
                }
                Label("gen-" + i, $"G{member.Line.Generation}   /   {status}", x + 18, 196, 244, i == index);
                Label("relative-" + i, relative.Name, x + 18, 369, 244, true, TextSize.H1);
                Label("trait-" + i, $"{member.Line.Coat} / {member.Line.Temper}", x + 18, 431, 252);
                Label("sire-" + i, member.Sire is null ? "Founder" : "Sire  " + member.Sire, x + 18, 481, 252);
            }
            string parent = index == 0 ? "Founder" : "Dam   " + game.FamilyTree[index - 1].Animal.Name;
            Label("line", $"{Species(selected.Animal.Home)}   /   {parent}     /     Home since {TinyFarmDairy.Stamp(selected.Animal.HomeDay)}",
                74, 564, 829, true);
            if (selected.ArchiveIndex >= 0)
            {
                Button(FamilyButton.Visit, "Visit " + selected.Animal.Name, 905, 554, 296, true);
            }
            Label("controls", "Left / right   Generation     Enter   Visit retiree     X   Retired animals", 72, 634, 1132);
            return;
        }
        Panel("left", 70, 173, 342, 388, 0x345944FF);
        Panel("right", 425, 173, 777, 388, 0x203F35FF);
        if (history)
        {
            controls = "Left / right   Browse retirees     X   Nursery     Enter   Visit under the willow";
            if (count == 0)
            {
                Label("empty", "The first page is still blank", 461, 217, 710, true, TextSize.H1);
                Note("welcome", "Retired animals live here at Willow Common. After a handover, choose any of them here to spend time together.", 460, 301, 673);
            }
            else
            {
                var entry = book.Retired[index];
                var elder = entry.Animal;
                var line = Line(state, elder.Home, elder.HomeDay);
                Identity(elder, line);
                Label("retired", "A home beneath the willow", 457, 194, 712, true, TextSize.H1);
                Label("date", $"Retired   {TinyFarmDairy.Stamp(entry.Moved)}     /     {elder.Output} produced", 459, 264, 709);
                Label("parents", Parents(elder), 459, 310, 709);
                string birth = entry.Pair.Mate == Match.Foster
                    ? $"Fostered successor   {entry.Young}"
                    : $"{elder.Name}  +  {Sire(entry.Pair)}   /   {entry.Young}";
                Label("birth", birth, 459, 355, 709, true);
                var child = Child(line, entry.Pair.Mate);
                Label("child", $"G{child.Generation}   {child.Coat}    /    {child.Temper}", 459, 401, 710);
                Button(FamilyButton.Visit, "Visit " + elder.Name, 460, 482, 440, true);
            }
        }
        else
        {
            var animal = game.FamilyAnimal;
            var line = Line(state, animal.Home);
            Identity(animal, line);
            var order = game.FamilyOrder();
            string? blocked = Blocked(state, order);
            bool waiting = book.Pending is not null;
            bool foster = game.Partner == Match.Foster;
            var child = Child(line, game.Partner);
            Label("family", Parents(animal), 452, 197, 719, true);
            if (book.Pending is { } other && other.Home != animal.Home)
            {
                var reserved = Residents(state).Single(row => row.Home == other.Home);
                Label("busy", $"The nursery is reserved for {reserved.Name}.", 451, 265, 707, true);
                Note("wait", "Choose Nursery above to return to the reservation. You can still look through this animal's pedigree.", 451, 339, 501);
                Label("controls", controls, 72, 634, 1132);
                return;
            }
            if (book.Pending is { } pair)
            {
                string timing = Due(pair) > day ? "Due " + TinyFarmCalendar.Date(Due(pair)) : "Ready to come home";
                Label("plan", $"{Species(pair.Home)}    /    {Sire(pair)}    /    {timing}", 452, 253, 724);
            }
            else
            {
                Button(FamilyButton.Briar, "Briar   /   Chestnut", 449, 244, 260, game.Partner == Match.Briar);
                Button(FamilyButton.Brook, "Brook   /   Dapple", 720, 244, 248, game.Partner == Match.Brook);
                Button(FamilyButton.Foster, "Foster", 979, 244, 195, foster);
            }
            string pairing = game.Partner switch
            {
                Match.Briar => "Briar stock   /   Gentle",
                Match.Brook => "Brook stock   /   Thrifty",
                _ => "Foster   /   Unrelated youngster"
            };
            Label("mate", pairing, 454, 312, 506);
            Label("result", $"G{child.Generation}    {child.Coat}    /    {child.Temper}", 454, 357, 504, true);
            string trait = child.Temper switch
            {
                Temper.Gentle => "First care earns two trust. Maximum trust stays at ten.",
                Temper.Thrifty => "Keeps a rack portion every fourth dawn if fed from the rack.",
                _ => "A fresh family with the same potential for top quality."
            };
            Note("trait", trait, 454, 402, 494);
            string action = foster ? $"Reserve foster care   {Price}c" : $"Pair   /   {Price}c";
            if (waiting)
            {
                action = "Bring youngster home";
            }
            if (game.ConfirmFamily)
            {
                action = waiting ? "Confirm retirement" : "Confirm reservation";
                notice = waiting
                    ? $"Permanently retire {animal.Name} here and welcome {YoungName(state, animal.Home)} to the farm?"
                    : "One nursery place. The adult stays at home until you confirm retirement.";
            }
            Button(FamilyButton.Confirm, action, 454, 494, 477, blocked is null);
            if (notice.Length == 0)
            {
                notice = blocked ?? $"One youngster at a time. Up to {Meals} starter meals included. No change to maximum yield.";
            }
        }
        Label("notice", notice, 72, 588, 1132, true);
        Label("controls", controls, 72, 634, 1132);

        string Parents(Resident animal)
        {
            var previous = book.Retired.LastOrDefault(row => row.Animal.Home == animal.Home && row.Moved == animal.HomeDay);
            if (previous is null)
            {
                return "Founder   /   Raised on your farm";
            }
            if (previous.Pair.Mate == Match.Foster)
            {
                return "Founder   /   Fostered at Willow Common";
            }
            return $"Parents    {previous.Animal.Name}   +   {Sire(previous.Pair)}";
        }

        void Identity(Resident animal, Heritage line)
        {
            Label("name", animal.Name, 96, 367, 304, true, TextSize.H1);
            Label("kind", $"{Species(animal.Home)}   G{line.Generation}   /   Trust {animal.Trust}", 96, 432, 306);
            Label("coat", $"{line.Coat}   /   {line.Temper}", 96, 472, 306, true);
            string status = animal.Fed ? "Fed today" : "Needs breakfast";
            if (day == animal.HomeDay)
            {
                status = "New arrival";
            }
            int titles = TinyFarmShow.Titles(state, animal);
            if (titles > 0)
            {
                status = $"Champion   /   {titles} gold";
            }
            else if (history)
            {
                status = "Retired";
            }
            Label("status", status, 96, 514, 306, titles > 0);
        }

        void Button(FamilyButton button, string text, int x, int y, int width, bool selected = false)
        {
            nodes.Add(StandardUI.Button(text, TinyFarmUiActions.Family[button], x, y, width,
                style: TinyFarmUiTheme.Button(selected: selected)));
        }

        void Label(string id, string text, int x, int y, int width, bool gold = false, TextSize size = TextSize.Md)
        {
            nodes.Add(StandardUI.Label(text, x, y, width, id: key.Child(id), size: size,
                color: gold ? TinyFarmUiTheme.Accent : TinyFarmUiTheme.Text));
        }

        void Note(string id, string text, int x, int y, int width)
        {
            nodes.Add(StandardUI.Place(StandardUI.Paragraph(text, width, id: key.Child(id),
                foreground: TinyFarmUiTheme.Text, measurer: measurer), x, y));
        }

        void Panel(string id, int x, int y, int width, int height, uint color)
        {
            nodes.Add(StandardUI.Panel(x, y, width, height, id: key.Child(id), style: TinyFarmUiTheme.Panel(color)));
        }
    }
}
