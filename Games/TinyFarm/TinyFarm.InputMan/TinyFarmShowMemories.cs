using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    private VillageRemark? ShowGreeting(ActorId speaker)
    {
        if (!TinyFarmShow.Enabled(State) || speaker.Value is not ("hilda" or "bram" or "ada" or "nell"))
        {
            return null;
        }

        int day = TinyFarmCommerce.Today(State);
        var winners = TinyFarmShow.Wins(State).ToArray();
        string preferred = speaker.Value switch
        {
            "bram" => TinyFarmShow.Produce,
            "ada" => TinyFarmShow.Artisan,
            _ => TinyFarmShow.Ring
        };
        var history = winners.Where(row => row.Class == preferred).ToArray();
        if (history.Length == 0)
        {
            history = winners;
        }

        // Let ordinary greetings through between visits. Even an unplaced
        // animal can leave a memory with the keepers at the common.
        var elders = TinyFarmNursery.Book(State).Retired;
        bool fair = TinyFarmFestival.Playing(State);
        string? words = null;
        if (history.Length > 0 && (fair || day - history[0].Day <= 2 || day % 3 == 0))
        {
            int index = day == history[0].Day ? 0 : day / 3 % history.Length;
            var win = history[index];
            var producer = win.Entry.Producer!;
            var elder = TinyFarmShow.Retired(State, producer);
            string name = elder?.Animal.Name ?? producer.Name;
            string date = TinyFarmDairy.Stamp(win.Day);
            if (elder is not null)
            {
                words = $"{name} still comes when I shake the ribbon box at the willow. Gold on {date}, and still first to the gate.";
            }
            else if (win.Class == TinyFarmShow.Ring)
            {
                var line = TinyFarmNursery.Line(State, producer.Home, producer.HomeDay);
                words = line.Generation == 1
                    ? $"I remember {name} on {date}. All that noise, and your champion only had eyes for you."
                    : $"You bred {name} here. Imagine that! Generation {line.Generation}, and a gold ribbon on {date}.";
            }
            else
            {
                words = $"I wrote {name} beside your {win.Entry.Title.ToLowerInvariant()} in my book. Gold on {date}. I kept the label.";
            }
        }
        else if (elders.Count > 0 && speaker.Value is "nell" or "hilda")
        {
            var elder = elders[^1];
            if (day - elder.Moved <= 2 || day % 5 == 0)
            {
                words = $"I sat with {elder.Animal.Name} under the willow. Every time you pass the gate, those ears prick up.";
            }
        }
        return words is null ? null : new VillageRemark(speaker, TinyFarmStories.All.Single(row => row.Speaker == speaker).Role, words);
    }
}
