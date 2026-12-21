namespace TinyFarm.Core;

public sealed record GoldProgress(ProductId? MillProduct = null, int MealDay = 0,
    ProductId? Crock = null, int Packed = 0, int FirstJar = 0);

public sealed record GoldCrop(CropId Id, string Name, int Days, int Yield, int Price, int Packet,
    FarmSeason Best, string Advice, int Picks = 1, int Regrow = 0);

public sealed record SeedTrial(string Title, string Letter, string Goal, int Start, int Count);

public static class TinyFarmGold
{
    public const string Prefix = "tinyfarm-fields-of-gold-e5;";
    public static readonly CropId Maize = new("maize");
    public static readonly CropId Squash = new("squash");
    public static readonly CropId Beans = new("beans");
    public static readonly CropId Chili = new("chili");
    public static readonly CropId Pepper = new("bell-pepper");

    // Consecutive rows after the first eight keep packet, Almanac and giant selection in sync.
    public static readonly IReadOnlyList<GoldCrop> Crops =
    [
        new(Maize, "Maize", 7, 3, 6, 9, FarmSeason.Summer,
            "The stalks support climbing beans. Take an ear to Willow Mill for two bags of golden meal."),
        new(Squash, "Squash", 8, 2, 10, 10, FarmSeason.Autumn,
            "Leave one spot open for the runners. They grow faster with space. Seal a wedge in the farmhouse crock."),
        new(Beans, "Beans", 5, 1, 7, 10, FarmSeason.Summer,
            "Wind the vines up maize. Both grow faster. Leave the roots in the bed after the first picking.", 3, 2),
        new(Chili, "Chili", 6, 1, 8, 12, FarmSeason.Summer,
            "The fruit turns red when ripe. Leave the plant in place. Two chilies make one bottle of hot sauce.", 3, 2),
        new(new("sweet-potato"), "Sweet potato", 7, 3, 6, 9, FarmSeason.Autumn,
            "Snap a slip from a tuber to replant. Pack two roots in the crock for a deep purple winter conserve."),
        new(new("peanut"), "Peanut", 6, 3, 5, 8, FarmSeason.Summer,
            "The flower stalks peg into the soil. Dig up the pods together. Ada grinds two into a jar of peanut butter."),
        new(new("sunflower"), "Sunflower", 8, 2, 9, 10, FarmSeason.Summer,
            "Harvest the heavy heads for the oil press. Save a bottle to put up green peppers at home."),
        new(Pepper, "Bell pepper", 5, 2, 3, 6, FarmSeason.Summer,
            "A sweet pepper for Three Treasures or a jar of peppers in oil. Sela still sells individual peppers.", 3, 2)
    ];

    public static readonly IReadOnlyList<SeedTrial> Trials =
    [
        new("A handful of gold",
            "Bram sent a menu across the river. My sister pinned it above the stove. Here, try our maize and squash. Leave room for the vines.",
            "Receive tomatoes and establish potato or tomato with Sela.", 0, 2),
        new("A ladder of leaves",
            "Those long pods in my garden? The beans climb maize. Squash shades their roots. Plant all three together and save a spot for the runners.",
            "Harvest squash and collect cornmeal at Willow Mill.", 2, 2),
        new("Oil for the winter",
            "Four packets from our winter cupboard. Dig sweet potatoes and peanuts, press sunflower heads at the mill, then cover sweet peppers in the oil.",
            "Pick beans and chili. Collect a preserve from the farmhouse.", 4, 4)
    ];

    public static bool Enabled(TinyFarmState state) =>
        TinyFarmHarbour.Enabled(state)
        || state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true && state.Slice?.Fair is not null;

    public static bool IsCrop(CropId id) => Crops.Any(crop => crop.Id == id);

    public static GoldProgress Progress(TinyFarmState state) => state.Slice?.Gold ?? new GoldProgress();

    public static int Wave(TinyFarmState state)
    {
        int count = 0;
        foreach (var trial in Trials)
        {
            if (TinyFarmExchange.Entry(state, Crops[trial.Start].Id).Arrived == 0)
            {
                break;
            }
            count++;
        }
        return count;
    }

    public static int Seeds(TinyFarmState state, CropId id)
    {
        int count = id.Value is "potato" or "sweet-potato" ? 1 : 2;
        return state.Slice?.Harbour?.Charter == HarbourRoute.Growers ? count + 1 : count;
    }

    public static bool Qualified(TinyFarmState state, int wave, int day)
    {
        bool Recorded(int date) => date > 0 && date <= day;
        bool Picked(CropId crop) => Recorded(TinyFarmExchange.Entry(state, crop).First);
        var log = Progress(state);
        return wave switch
        {
            0 => Recorded(TinyFarmExchange.Entry(state, TinyFarmExchange.Tomato).Arrived)
                && (TinyFarmTable.Established(TinyFarmTable.Line(state, TinyFarmExchange.Potato), day)
                    || TinyFarmTable.Established(TinyFarmTable.Line(state, TinyFarmExchange.Tomato), day)),
            1 => Picked(Squash) && Recorded(log.MealDay),
            2 => Picked(Beans) && Picked(Chili) && Recorded(log.FirstJar),
            _ => false
        };
    }

    public static int CompanionBonus(FarmPlotState bed, CropId crop)
    {
        if (bed.Giant is not null || crop != Maize && crop != Beans && crop != Squash)
        {
            return 0;
        }
        bool maize = crop == Maize;
        bool beans = crop == Beans;
        bool squash = crop == Squash;
        foreach (var plant in bed.Plants())
        {
            maize |= plant.Crop == Maize;
            beans |= plant.Crop == Beans;
            squash |= plant.Crop == Squash;
        }
        if (crop == Squash)
        {
            return (bed.FirstEmpty() >= 0 ? 2 : 0) + (maize && beans ? 1 : 0);
        }
        if (!maize || !beans)
        {
            return 0;
        }
        return squash ? 3 : 2;
    }

    public static void Validate(TinyFarmState state)
    {
        int wave = Wave(state);
        if (!Enabled(state))
        {
            if (wave != 0 || state.Slice?.Gold is not null)
            {
                throw new InvalidDataException("Unexpected Fields of Gold progress.");
            }
            return;
        }
        int today = TinyFarmCommerce.Today(state);
        int opened = state.Slice!.Ferry?.Opened ?? 0;
        int last = 0;
        for (int i = 0; i < Trials.Count; i++)
        {
            var trial = Trials[i];
            int arrival = TinyFarmExchange.Entry(state, Crops[trial.Start].Id).Arrived;
            if (Crops.Skip(trial.Start).Take(trial.Count).Any(crop => TinyFarmExchange.Entry(state, crop.Id).Arrived != arrival)
                || i >= wave && arrival != 0
                || i < wave && (arrival <= last || arrival > today || opened == 0
                    || (arrival - opened) % TinyFarmFerry.Interval != 0
                    || TinyFarmFerry.Passenger(opened, arrival) != RiverVisitor.Zora || !Qualified(state, i, arrival)))
            {
                throw new InvalidDataException("Invalid seed trial history.");
            }
            last = arrival;
        }
        TinyFarmProcessing.Validate(state, today);
    }
}

public sealed partial class TinyFarmResolver
{
    private IntentResult ReceiveTrial(TinyFarmState state, ActorState actor, IntentEnvelope envelope, CropId crop, int day)
    {
        int wave = TinyFarmGold.Wave(state);
        if (!TinyFarmGold.Enabled(state) || !TinyFarmExchange.Visiting(state)
            || !TinyFarmGold.Qualified(state, wave, day))
        {
            return Rejected(envelope, IntentReason.ExchangeUnavailable);
        }
        var trial = TinyFarmGold.Trials[wave];
        if (crop != TinyFarmGold.Crops[trial.Start].Id)
        {
            return Rejected(envelope, IntentReason.ExchangeUnavailable);
        }
        var seeds = TinyFarmGold.Crops.Skip(trial.Start).Take(trial.Count)
            .Select(row => definitions!.Crop(row.Id)).ToArray();
        int slots = state.InventoryStacks.Count(stack => stack.Actor == actor.Id);
        // The trial also supplies a seed pouch. Its four slots are available on receipt.
        if (slots + seeds.Length > TinyFarmCrafting.Slots(state) + TinyFarmCrafting.TrialSlots)
        {
            return Rejected(envelope, IntentReason.InventoryFull);
        }
        var log = state.Slice!.Exchange!;
        foreach (var seed in seeds)
        {
            SetProductCount(state, actor.Id, seed.SeedItemId, 2);
            log = log.Update(new AlmanacEntry(seed.Id, day));
        }
        state.Slice = state.Slice with { Exchange = log, SelectedCrop = crop };
        state.SelectedHotbarSlot = 1;
        return Accepted(envelope, new GameEvent(GameEventKind.SeedExchanged, actor.Id, Crop: crop,
            Amount: seeds.Length * 2, Day: day));
    }
}
