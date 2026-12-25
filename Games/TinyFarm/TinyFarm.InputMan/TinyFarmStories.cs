using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed record StoryEnding(string Answer, string Reply, string Echo);

public sealed record VillageStory(
    ActorId Speaker, ActorId Confidant, string Role, string Hint, string Title,
    string Opening, string Question, StoryEnding First, StoryEnding Second)
{
    public StoryEnding Ending(MemoryChoice choice) => choice switch
    {
        MemoryChoice.First => First,
        MemoryChoice.Second => Second,
        _ => throw new ArgumentOutOfRangeException(nameof(choice))
    };
}

/// <summary>Ordered to match the two rows of the illustrated memory sheet.</summary>
public static class TinyFarmStories
{
    public static IReadOnlyList<VillageStory> Original { get; } =
    [
        new(TinyFarmIds.Mara, TinyFarmIds.Sela, "Gardener",
            "The smallest white roots make the sweetest soup.", "A rose in a teacup",
            "Mara turns a chipped cup in her hands. A little root has found its way out through the handle.",
            "Mother kept her ticket for the last ferry. I kept the rose she was carrying. It's ready to leave the cup. Where shall we plant it?",
            new("Beside the old landing.",
                "When the river rises, we'll take cuttings. You'll have to teach me how to say goodbye to the first one.",
                "Mara wants a rose by the landing. I've put aside a spool of red cord to mark the high water."),
            new("At the gate, for everyone to smell.",
                "Then I'll leave a pair of snips there. Imagine six little cups on six different windowsills.",
                "Mara borrowed my snips for the gate rose. Someone brought them back with a cutting tied to the handle.")),
        new(TinyFarmIds.Elias, TinyFarmVillageLife.Nell, "River scholar",
            "Dark leafy greens travel well in my field bag.", "A blank in the river log",
            "Elias lays a feather across the last empty line of his log. On the facing page the river forks around a patch of spilled ink.",
            "Every other crossing has an hour and a date. All Nell can give me is a rowing song. What's a careful historian to do?",
            new("Write the song in the margin.",
                "In her own hand, I think. I'll rule the lines. She'll go right across them.",
                "Elias asked for the song in my own hand. I filled both margins. He had to paste in a flap."),
            new("Leave a little room for doubt.",
                "A blank with a witness. Will you sign here, beside me? I don't want anyone thinking I forgot.",
                "I saw your name beside that blank. You two have left room for the rest of us to remember.")),
        new(TinyFarmIds.Sela, TinyFarmIds.Mara, "Shopkeeper",
            "I like something purple to roast over the coals.", "The penny drawer",
            "Beneath the seed trays is a drawer just deep enough for a single coin. Sela slides it open with her thumb.",
            "My first customer paid a penny for a pinch of seed. I owed her change for thirty years. Now her granddaughter's come asking for work.",
            new("Pay the debt with a garden.",
                "A patch of her own and first pick of the packets. And wages, mind you. I know what an hour of weeding costs.",
                "Sela's new helper came for a spade. She'd already drawn up a garden on the back of her pay slip."),
            new("Let her make the first sale.",
                "I'll stand outside and buy a pinch of seed. This time I'll bring the right money.",
                "I watched Sela queue outside her own store this morning. You'd think she'd never bought a seed before.")),
        new(TinyFarmVillageLife.Ada, TinyFarmVillageLife.Bram, "Millwright",
            "Something red, crisp and sharp keeps me awake on the early shift.", "One blue paddle",
            "Ada sets a flake of blue paint on your palm. It curls up like a tiny boat.",
            "I made the wheel from the ferry. Every turn takes a little more blue off the last paddle. I've had a pot of paint ready for months.",
            new("Paint it together.",
                "You hold the lantern, I'll do the edges. If we miss a bit, it'll come round again.",
                "A streak of fresh blue on Ada's sleeve! I knew she'd get that paint tin open with a little help."),
            new("Let the wood show through.",
                "There's a child's height mark under there. Mine. Shall we see if I ever got taller than the rail?",
                "Ada found the old height marks. Mine's the low one. I bent my knees so she'd win.")),
        new(TinyFarmVillageLife.Bram, TinyFarmVillageLife.Ada, "Tavern cook",
            "A good white turnip gives a whole pot of stew its backbone.", "The twelfth bowl",
            "Eleven bowls are drying beside the hearth. Bram has one more wrapped in a clean apron.",
            "The youngest deckhand used to lick this one clean. Now she runs the mill and eats standing up. What do you think would bring her back to the table?",
            new("Carry the table to her.",
                "Mind the legs on your way through the door. I'll bring the pot. The river can do the washing up.",
                "Bram came up the mill steps backwards with a table. I should've guessed who had the other end."),
            new("Ask her to teach us something.",
                "A lesson in gears, then. I'll cut some carrots into little wheels. She can eat the ones I get wrong.",
                "Bram carved me a set of gears out of carrots. I got halfway through explaining the teeth before I ate one.")),
        new(TinyFarmVillageLife.Nell, TinyFarmIds.Elias, "Bell keeper",
            "A sweet orange root is a fine treat after all those stairs.", "The second pull",
            "Nell loops the rope around your hand. The bronze is quiet, but a little tremor travels up your wrist.",
            "One pull for morning. Two for the ferry. Some days my hand still wants to ring twice. If I did, who'd answer?",
            new("I'll answer from the garden.",
                "Tap your hoe on the gate. Twice, mind. I'll know exactly who it is.",
                "Two peals, then two taps from the garden. I wrote it down as a crossing. Something got across."),
            new("Let's listen for the river.",
                "There. Just under the echo. All those years I thought I was calling the boat, and the water was calling back.",
                "Nell had me listen after the bell. There's a note the river holds long after the bronze goes still."))
    ];

    public static IReadOnlyList<VillageStory> All { get; } =
    [
        .. Original,
        new(TinyFarmLane.Orchard.Resident, TinyFarmLane.Harbour.Resident, "Seed keeper",
            "I like to see a little earth on a root.", "The seventh envelope",
            "Six seed packets lie on the step. A seventh, still sealed, has a waterline halfway up. On the flap, a small ink pear.",
            "The orchard went under the year the river turned. What if I open this and there's nothing left? Will you sit with me?",
            new("I'll fetch a saucer and a damp cloth.",
                "Just one pip. Here, fold the cloth over. Tomorrow, if you come early, we can be afraid to look together.",
                "Iona's got a pip on the sill. I've been asked for a little wooden pot. She said to make it deep."),
            new("Tell me what the pears tasted like.",
                "A mouthful of honey and grit. We ate them leaning over the wall. Oh! I can see my brother's elbows again.",
                "Iona told me about the pear wall. There's room for a low one here. Just high enough to lean on.")),
        new(TinyFarmLane.Harbour.Resident, TinyFarmLane.Orchard.Resident, "Shipwright",
            "Something sharp to bite or a pie to warm my hands.", "A plank of names",
            "Corin turns a length of ferry rail over on his knee. The underside is crowded with tiny initials. His thumb fits a worn hollow.",
            "We all cut our names in on the last trip. There's just enough sound wood for a seat. Which side goes up?",
            new("Names up, for everyone to read.",
                "Then I'll rub a little oil in each letter. See the crooked C? I was doing fine till Nell rang the bell.",
                "Corin asked me for linseed oil. You can read every name now. One of them is my brother's."),
            new("Keep them safe underneath.",
                "Like the old days. You'd have to lie on the deck to see them. I'll leave room for someone small to crawl under.",
                "I lay in the dust to read the names under Corin's seat. Found my brother's. Worth every bit of washing.")),
        new(TinyFarmProvisioner.Hilda, TinyFarmFestival.Bram, "Butcher",
            "I used to eat soybeans straight from the pan. The ones that caught were the best.",
            "A place in the ledger",
            "Between two pages of Hilda's order book lies a pressed daisy. Below it, in a child's hand, are twelve names. 'The first hens I ever knew. I wrote down what they liked for breakfast.'",
            "My niece has a flock now. What shall I send her?",
            new("A blank book of her own", "I'll rule the columns. Name, breakfast, favourite hiding place. That last one wants a whole page.",
                "Hilda asked me for a fresh book. I gave her my biggest. Apparently there's a hen that sleeps in a boot."),
            new("A daisy for each hen", "Twelve for the old girls and six for the new. Help me find a yellow one for Duchess.",
                "Hilda left one flower on my doorstep. Apparently I'm an honorary member of the flock."))
    ];

    public static string Note(ActorId speaker, bool postscript) => (speaker.Value, postscript) switch
    {
        ("mara", false) => "I used to weed the path all the way to your door just to have a reason to knock. I left the daisies this time.",
        ("mara", true) => "You can tell which way I went home by the petals in my shoes.",
        ("elias", false) => "The map is nearly finished. I kept drawing your garden too large. On the fourth try I decided the scale was wrong.",
        ("elias", true) => "I put a small star where we stand to talk. It isn't in the key.",
        ("sela", false) => "I still have the little paper bag from our first visit. I was adding up the week's good things and there you were.",
        ("sela", true) => "I had to turn it over and start a second column.",
        ("ada", false) => "I can pick out your footsteps over the wheel now. Sometimes I let the stones run a little longer, so you'll come in to check on me.",
        ("ada", true) => "There's a second hook for a coat. I made it your height.",
        ("bram", false) => "I caught myself humming while I washed up. First time since the ferry. I think it was the sound of you laughing in the next room.",
        ("bram", true) => "I've started setting a thirteenth place. Don't make me eat two suppers.",
        ("hilda", false) => "The wagon came back with a note. Duchess laid her first egg on my brother's good hat.",
        ("hilda", true) => "He's wearing his other hat. She's still using that one.",
        ("iona", false) => "I found a seed in the seam of my apron. For once I know exactly where I want to plant it.",
        ("iona", true) => "Keep the sunny side of your gate free for me.",
        ("corin", false) => "I've stopped checking the knots on the cottage every morning. Took a while to trust the land to stay still.",
        ("corin", true) => "Still check the chair by the fire. Can't have it give way under a friend.",
        ("nell", false) => "I used to count the stairs on my way up. These days I count the things I want to tell you. Yesterday I reached the top before I ran out.",
        ("nell", true) => "I saved the best one for the walk down. Come with me sometime.",
        _ => throw new ArgumentOutOfRangeException(nameof(speaker))
    };

    public static string? Echo(TinyFarmState state, ActorId listener)
    {
        var story = All.Where(entry => entry.Confidant == listener)
            .OrderByDescending(entry => TinyFarmFriendships.Get(state, entry.Speaker).MemoryDay).FirstOrDefault();
        if (story is null)
        {
            return null;
        }
        var bond = TinyFarmFriendships.Get(state, story.Speaker);
        if (bond.MemoryDay == 0 || bond.MemoryDay >= TinyFarmFriendships.Today(state))
        {
            return null;
        }
        return story.Ending(bond.Choice).Echo;
    }

    public static string Reaction(ActorId id, GiftTaste taste) => (id.Value, taste) switch
    {
        ("mara", GiftTaste.Loves) => "Oh, smell that! Mother always saved the first bowl for whoever brought the roots.",
        ("elias", GiftTaste.Loves) => "My favourite greens. I'll put them in the other pocket this time. The map's still stained.",
        ("sela", GiftTaste.Loves) => "The skin goes almost black over the coals. Inside, it's as soft as butter. How did you know?",
        ("ada", GiftTaste.Loves) => "That's got a kick! You can hear the crunch over the millstones.",
        ("bram", GiftTaste.Loves) => "Now there's a proper supper. Pull up a stool. I can always stretch it to one more.",
        ("hilda", GiftTaste.Loves) => "I know that smell. You've brought me a little piece of home.",
        ("iona", GiftTaste.Loves) => "Oh, a beauty! I'll have half with lunch and save the rest for my walk.",
        ("corin", GiftTaste.Loves) => "Put that right here on the bench. Both hands free now. Best part of the day.",
        ("nell", GiftTaste.Loves) => "You came all this way with my favourite? Come sit a minute. Let me look at you.",
        ("ada", GiftTaste.Dislikes) => "Ah, turnips. A winter of nothing else on the ferry. Keep it for Bram, will you?",
        ("bram", GiftTaste.Dislikes) => "Too sharp for me! Ada likes a bite that'll bring tears to her eyes. Try her.",
        (_, GiftTaste.Dislikes) => "Kind of you to think of me. Take it home, though. I'd hate to see it go to waste.",
        (_, GiftTaste.Likes) => "I was hoping for just this. I'll save it for the best part of the day.",
        _ => "For me? Thank you. I'll find a place for it."
    };
}
