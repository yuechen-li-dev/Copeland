using TinyFarm.Core;

namespace TinyFarm.InputMan;

public sealed record VillageRemark(ActorId Speaker, string Role, string Text);

public sealed partial class TinyFarmGame
{
    // Passing remarks never stop a commute or take ownership of a quest conversation.
    public VillageRemark? Remark { get; private set; }
    private double remarkSeconds;

    private string? FestivalGreeting(ActorId speaker)
    {
        var day = Celebration;
        return speaker.Value switch
        {
            "hilda" when TinyFarmShow.Enabled(State) => "I stitched the smallest rosette for a hen. Bring a fed adult for judging from nine to six. H, then X.",
            "hilda" => "I made the ribbons. That very small one is for the hen who laid the egg in Bram's pie.",
            "iona" => "I slipped a seed into each paper boat. We'll know where they landed when the bank blooms.",
            "corin" => "Fold the bow up just a little. There. She'll carry a wish all the way downriver.",
            "nell" when day.Rang => "You had the little bell singing. Even the children on the mill steps got the last note right.",
            "nell" => "One bell in each hand. I'll show you the ferry call if you open the activities with H.",
            "bram" when day.Guest == "bram" => "You know, I can't remember the last time my soup was hot when I sat down.",
            "bram" => $"Smell that? It's {SeasonFair.Supper}. Take a seat at the long table from noon.",
            "ada" when day.Guest == "ada" => "That heel of bread was worth getting up before the sun to grind the flour.",
            "ada" => "One good knot holds up that whole string of flags. Nell taught it to me on the ferry.",
            "sela" when EnteredToday => $"A {State.Slice!.Fair!.Last!.Ribbon} ribbon! I'll tell the market what you grew.",
            "sela" when day.Guest == "sela" => "Thank you for saving me a seat. I almost missed the whole meal counting ribbons.",
            "sela" => "The shop is shut. I've brought the scales out here to weigh the giants. Use H for judging.",
            "elias" when day.Wish is not null => "Look where your light went. There's a small current round the rim of the fountain.",
            "elias" => "At six this evening we float our wishes. I've saved you the map with the old ferry landing on it.",
            _ => null
        };
    }

    private VillageRemark? Greet(ActorId speaker)
    {
        if (ShowGreeting(speaker) is { } memory)
        {
            return memory;
        }
        if (TinyFarmFestival.Playing(State) && FestivalGreeting(speaker) is string words)
        {
            return new VillageRemark(speaker, TinyFarmStories.All.Single(row => row.Speaker == speaker).Role, words);
        }
        var place = State.CurrentScene;
        bool wet = TinyFarmCalendar.Rains(State.Day);
        bool morning = State.Minute % 1440 < 720;
        bool alternate = State.Day % 3 == 0;
        bool InsideWith(ActorId other) => State.ActorScene(other).Scene == place;

        if (speaker == TinyFarmProvisioner.Hilda)
        {
            var wagon = TinyFarmProvisioner.Ledger(State);
            string hello = place switch
            {
                _ when place == TinyFarmSceneIds.Tavern => "Bram orders for twelve. Every Thursday I ask him who the other eleven are.",
                _ when place == TinyFarmSceneIds.Town => "A daisy under each string. That's how my niece knows which parcels are hers.",
                _ when wagon.Previous >= TinyFarmProvisioner.Target => "A full wagon last week! My brother sent an extra crate. A coin off everything this week.",
                _ when wagon.Lifetime > 0 => "Duchess kicks the trough if her breakfast is late. She's a hen. A very particular hen.",
                _ => "My brother sends the cuts down from the hills. I send feed back. Take soybeans to Ada, then press M here."
            };
            return new VillageRemark(speaker, "Butcher", hello);
        }
        if (speaker == TinyFarmLane.Orchard.Resident)
        {
            string wordsFromIona = place switch
            {
                _ when place == TinyFarmLane.Orchard.Home => "I kept the old door. See the little marks where someone measured a child?",
                _ when place == TinyFarmSceneIds.GeneralStore => "Sela saves the envelopes from her invoices. Just right for a pinch of seed.",
                _ when !morning => "All six packets in order. Now I can never remember where I left the key.",
                _ when TinyFarmLane.Built(State, LaneProject.Glasshouse) => "Fog on every pane. Come get your seed packet from the East Lane book with L.",
                _ => "I keep the small crooked ones up front. Sela's paying full price for those now too."
            };
            return new VillageRemark(speaker, "Seed keeper", wordsFromIona);
        }
        if (speaker == TinyFarmLane.Harbour.Resident)
        {
            string line = place switch
            {
                _ when place == TinyFarmLane.Harbour.Home => "Best thing about a bed on land? Both boots are where you put them.",
                _ when place == TinyFarmSceneIds.Mill => "Ada can spot a loose peg from across the river. I come here to keep myself honest.",
                _ when !morning => "Evening light shows every nick in the grain. Time to put the tools away.",
                _ when TinyFarmLane.Built(State, LaneProject.Wheel) => "Hear the two wheels? Half an hour from sack to flour. I timed them.",
                _ => "Three more coins for each new job on the board. Turns out letters are lighter than flour."
            };
            return new VillageRemark(speaker, "Shipwright", line);
        }
        if (speaker == TinyFarmVillageLife.Ada)
        {
            string line = place switch
            {
                _ when place == TinyFarmSceneIds.Farm => "I brought my folding rule. I may need to borrow another one.",
                _ when place == TinyFarmSceneIds.Tavern && InsideWith(TinyFarmVillageLife.Bram) =>
                    "Bram owes me a heel of bread for each sack. He keeps trying to pay me in soup.",
                _ when place == TinyFarmSceneIds.Tavern => "Fine flour here, coarse by the door. He'll know which is which.",
                _ when place == TinyFarmSceneIds.Mill && wet => "Hear that quick little knock? The river's getting up. Time to ease the gate.",
                _ when place == TinyFarmSceneIds.Mill => "See the blue paint on the wheel? That plank used to be the ferry's bow.",
                _ when morning => "Hold the corner of this sack, would you? One sneeze and we'll both look like ghosts.",
                _ => "I can tell how fast the wheel's going by the splash at the fountain."
            };
            return new VillageRemark(speaker, "Millwright", line);
        }
        if (speaker == TinyFarmVillageLife.Bram)
        {
            string line = place switch
            {
                _ when place == TinyFarmSceneIds.Farm => "If I hollowed that one out, I could serve the stew in it.",
                _ when place == TinyFarmSceneIds.Town && morning => "The bent carrots go for half. Show me a soup that cares which way a carrot grew.",
                _ when place == TinyFarmSceneIds.Town => "I came for two onions. Look at me. I'll need a cart.",
                _ when InsideWith(TinyFarmVillageLife.Ada) => "Here comes Ada. Quick, hide the burnt loaf. She takes it personally.",
                _ when wet => "Wet boots under the bench, please. I just fished a shoelace out of the kindling.",
                _ when alternate => "Nell says I salt like a sailor. I was one, so I take it kindly.",
                _ => "Twelve bowls again. Haven't cooked aboard the ferry in years, but my hands remember."
            };
            return new VillageRemark(speaker, "Cook at the Copper Kettle", line);
        }
        if (speaker == TinyFarmVillageLife.Nell)
        {
            string line = place switch
            {
                _ when place == TinyFarmSceneIds.Farm => "I'll give the winner three good peals. Best warn the hens.",
                _ when State.Slice?.Ferry is { Opened: > 0 } => "Now I keep the chapel window open. Two bells down by the river, and the little one in here answers all by itself.",
                _ when place == TinyFarmSceneIds.Chapel => "One pull to wake the valley. Two to call the ferry. I still have to stop my hand.",
                _ when place == TinyFarmSceneIds.Tavern && InsideWith(TinyFarmIds.Elias) =>
                    "Elias wants the date of the last crossing. I remember the song we sang. Will that do?",
                _ when place == TinyFarmSceneIds.Tavern => "Bram leaves the little blue cup for me. It's the only one with a handle big enough.",
                _ when alternate => "The children say there's a bell under the fountain. Bend down and listen.",
                _ when State.ActorScene(speaker).Position.Y >= 10 => "Mara grew all this from one cutting. It came across on the last ferry in a teacup.",
                _ => "Hear that? The fountain sings the same note as my little bell. Ada tuned it for me."
            };
            return new VillageRemark(speaker, "Bell keeper", line);
        }
        if (speaker == TinyFarmIds.Sela && place != TinyFarmSceneIds.Farm)
        {
            string line = place == TinyFarmSceneIds.GeneralStore
                ? "Look over the shelves with M. I still send seed orders straight to your farm, too."
                : "No more sums till morning. If I start counting the peas in my soup, give me a nudge.";
            return new VillageRemark(speaker, "Shopkeeper", line);
        }
        if (speaker == TinyFarmIds.Elias)
        {
            string line = place switch
            {
                _ when State.Slice?.Ferry is { Opened: > 0 } => "For years I wrote the date of the last crossing. Today I wrote the date of the next one.",
                _ when place == TinyFarmSceneIds.Tavern && InsideWith(TinyFarmVillageLife.Nell) =>
                    "I came for a date for the logbook. Nell's taught me six verses of a rowing song instead.",
                _ when place == TinyFarmSceneIds.Town => "Stand here when the bell rings. You can see the ripples run across the fountain.",
                _ => "The river moved a whole pace last winter. I had to draw the bend all over again."
            };
            return new VillageRemark(speaker, "River scholar", line);
        }
        return null;
    }
}
