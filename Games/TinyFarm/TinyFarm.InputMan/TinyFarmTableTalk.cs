using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed partial class TinyFarmGame
{
    public string? TableReaction(ActorId speaker, ProductId product)
    {
        if (!ShowTable)
        {
            return null;
        }
        if (speaker == TinyFarmFestival.Bram && product.Value is "tomato" or "potato")
        {
            var line = TinyFarmTable.Line(State, new CropId(product.Value));
            if (line.Tasted == TinyFarmCommerce.Today(State))
            {
                return product.Value == "tomato"
                    ? "Sugar made it taste like wet jam. Now, with salt... oh! Bring two more after tonight. Open Table in your Almanac and we'll decide what to make."
                    : "I roasted it right in the ashes. Ada's already asking for seconds. Bring two more tomorrow and open Table in your Almanac.";
            }
        }
        if (speaker == TinyFarmFestival.Nell && product.Value == "tomato")
        {
            return TinyFarmFriendships.Taste(State, Definitions, speaker, product) == GiftTaste.Dislikes
                ? "Red as the berries that made my brother ill. You keep it. If I saw it sliced for supper first, perhaps..."
                : "Now I know what's under that skin. Just a pinch of salt, wasn't it? Let me have the knife.";
        }
        bool tomato = TinyFarmTable.Meal(Definitions, product, TinyFarmExchange.Tomato);
        if (!tomato && !TinyFarmTable.Meal(Definitions, product, TinyFarmExchange.Potato))
        {
            return null;
        }
        return speaker.Value switch
        {
            "nell" when tomato => "So that's what the red fruit tastes like! It's bright as a bell. Next time bring me a whole one. I'll slice it myself.",
            "nell" => "I could take a plate up the tower. There's a ledge by the little bell just wide enough.",
            "ada" when tomato => "I'll put a saucer of this beside the mill door. Every apprentice will find a reason to walk past.",
            "ada" => "Potatoes and flour! I'll try a handful from the fine stones. Bram can have the first one if he comes to sit down.",
            "sela" => "Wait there. I'm writing down what went into this. Someone will ask me for the very same supper before the day is out.",
            "elias" => "I've been carrying supper in a folded map for years. For this, I might actually go home and set the table.",
            "mara" => "I want the children to taste this before I show them the plant. Let's see who guesses.",
            "iona" => "Leave me a little. I've promised myself I'd save the best of the seed this year.",
            "corin" => "I could smell this all the way down the lane. We need a bigger kitchen table.",
            _ => "Put it here by the window. I want to see what you did with the edges."
        };
    }

    private VillageRemark? TableGreeting(ActorId speaker)
    {
        if (!ShowTable || !TinyFarmFriendships.IsResident(State, speaker))
        {
            return null;
        }
        int day = TinyFarmCommerce.Today(State);
        var bond = TinyFarmFriendships.Get(State, speaker);
        string role = TinyFarmStories.All.Single(row => row.Speaker == speaker).Role;
        foreach (var crop in new[] { TinyFarmExchange.Tomato, TinyFarmExchange.Potato })
        {
            var line = TinyFarmTable.Line(State, crop);
            if (speaker == TinyFarmFestival.Bram && line.Tasted > 0 && line.Batch == 0
                && (day <= line.Tasted + 1 || (day - line.Tasted) % 5 == 0))
            {
                string reminder = line.Tasted == day ? "Give me a night to think about it."
                    : $"Have two more of that {crop.Value} crop? Open U, then Table, while I'm in the kitchen.";
                if (day > line.Tasted && TinyFarmTable.Learned(State, Definitions, crop) == 0)
                {
                    reminder = $"Have you tried that {crop.Value} at your stove yet? I'd like to compare notes before we try a batch.";
                }
                return new VillageRemark(speaker, role, reminder);
            }
            var special = TinyFarmTable.Special(line);
            if (special is null || day <= line.Batch)
            {
                continue;
            }
            if (speaker == TinyFarmFestival.Bram && line.Feast > 0 && line.Feast == day - 1)
            {
                return new VillageRemark(speaker, role, $"The children asked if we'll have {special.Name} again next fair. I told them we'd better ask the farmer.");
            }
            if (speaker == TinyFarmFestival.Bram && (line.Batch + 1 == day || (day - line.Batch) % 5 == 0))
            {
                return new VillageRemark(speaker, role, $"I meant to chalk up {special.Name} for one morning. Now they ask for it before I've even lit the fire.");
            }
            if (speaker == TinyFarmIds.Sela && TinyFarmTable.Established(line, day) && (day == line.Shared + 1 || (day - line.Shared) % 5 == 0))
            {
                return new VillageRemark(speaker, role, $"That {crop.Value} line of yours has its own drawer now. I put Bram's order aside before I open.");
            }
            bool yesterday = bond.OfferDay + 1 == day;
            if (yesterday && bond.LastOffer is { } gift && !TinyFarmTable.Meal(Definitions, gift, crop))
            {
                continue;
            }
            if ((yesterday || (day - line.Batch) % 6 == 0)
                && bond.Discoveries.Any(item => TinyFarmTable.Meal(Definitions, item, crop)))
            {
                return new VillageRemark(speaker, role, SupperAtHome(speaker, special));
            }
        }
        return null;
    }

    private static string SupperAtHome(ActorId speaker, HouseSpecial dish)
    {
        return speaker.Value switch
        {
            "nell" when dish.Recipe == HouseRecipe.Fresh =>
                "I made Tide Toast before the first bell. Me, with a red fruit on my windowsill! I even saved the seeds.",
            "nell" => $"I took {dish.Name} up the tower. I could see your roof from there. I wondered if we were eating the same supper.",
            "ada" => $"My apprentice brought {dish.Name} to the mill. We sat on the steps with our feet in the water until the lunch bell.",
            "mara" => $"The children played tavern yesterday. All they served was {dish.Name}. They charged me three acorns.",
            "elias" => $"I found a space for {dish.Name} in the village book. Between a flood and a wedding, if you can believe it.",
            "sela" => $"I made {dish.Name} for supper. Half the queue stayed to ask how. I'll have to start copying out the recipe.",
            "iona" => $"I traded my last cuttings for {dish.Name}. Corin says that's the first thing I've grown that we could eat hot.",
            "corin" => $"I tried my hand at {dish.Name}. Iona had seconds. That's high praise in our house.",
            _ => $"They keep asking for {dish.Name}. I should have written the recipe down the first time."
        };
    }
}
