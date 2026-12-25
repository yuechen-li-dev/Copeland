namespace TinyFarm.Core;

public sealed record FarmBatch(ProductId Output, string Name, int Value, TinyFarmFoodEffect? Food,
    int Wave, TradeAction Action, string Story, IReadOnlyList<CookingRecipeInput> Ingredients, int Count = 1);

public static class TinyFarmProcessing
{
    public static readonly ProductId Meal = new("cornmeal");
    public static readonly ProductId Oil = new("sunflower-oil");
    public static readonly ProductId Bowl = new("harvest-bowl");

    // The order matches the rows of the larder illustration sheet.
    public static readonly IReadOnlyList<FarmBatch> Batches =
    [
        new(Meal, "Cornmeal", 6, null, 1, TradeAction.Grind,
            "One ear yields two bags. Save some for Bram's Harvest Bowl.", [new(new("maize"), 1)], 2),
        new(new("peanut-butter"), "Peanut butter", 19, new(6, 10), 3, TradeAction.Grind,
            "Ada roasts the nuts before they meet the stones.", [new(new("peanut"), 2)]),
        new(Oil, "Sunflower oil", 16, null, 3, TradeAction.Grind,
            "The cold press fills a bottle. Keep one for peppers.", [new(new("sunflower"), 1)]),
        new(new("squash-relish"), "Squash relish", 16, new(4, 7), 1, TradeAction.Pack,
            "A spoonful brightens a winter stew.", [new(new("squash"), 1)]),
        new(new("pickled-beans"), "Pickled beans", 23, new(5, 9), 2, TradeAction.Pack,
            "Pack the pods upright so they keep their snap.", [new(new("beans"), 2)]),
        new(new("hot-sauce"), "Hot sauce", 26, new(3, 12), 2, TradeAction.Pack,
            "One drop for the pot. Two for the brave.", [new(new("chili"), 2)]),
        new(new("purple-jam"), "Purple jam", 21, new(6, 9), 3, TradeAction.Pack,
            "A dark, silky spread for the last heel of bread.", [new(new("sweet-potato"), 2)]),
        new(Bowl, "Harvest Bowl", 36, new(12, 18), 2, TradeAction.HarvestBowl,
            "Bram folds the three crops into a bowl of golden porridge.",
            [new(Meal, 1), new(new("beans"), 1), new(new("squash"), 1)]),
        new(new("peppers-in-oil"), "Peppers in oil", 30, new(8, 12), 3, TradeAction.Pack,
            "Sweet green slices under a layer of gold.", [new(Oil, 1), new(TinyFarmKitchen.Pepper, 2)])
    ];

    public static FarmBatch? Find(ProductId? product) => Batches.FirstOrDefault(row => row.Output == product)
        ?? TinyFarmProvisioner.Feeds.FirstOrDefault(row => row.Output == product);

    public static void AddOffers(List<TradeOffer> offers, TinyFarmState state, TradeAction action)
    {
        int day = TinyFarmCommerce.Today(state);
        int wave = TinyFarmGold.Wave(state);
        var log = TinyFarmGold.Progress(state);
        if (action == TradeAction.Pack && Find(log.Crock) is { } jar)
        {
            bool ready = day > log.Packed;
            string due = TinyFarmCalendar.Date(log.Packed + 1).ToString();
            int value = jar.Value + TinyFarmHarbour.KitchenBonus(state, jar.Output);
            offers.Add(new TradeOffer(new(TradeAction.Unseal, day, jar.Output), jar.Name,
                $"{jar.Story} Ships for {value}c.", 0, "Take jar", [], jar.Output,
                Unavailable: ready ? null : $"Resting until {due} at dawn."));
            return;
        }

        foreach (var batch in Batches.Where(row => row.Wave <= wave && row.Action == action))
        {
            int cost = 0;
            string verb = "Fill crock";
            string time = "Ready at dawn.";
            if (action == TradeAction.Grind)
            {
                cost = TinyFarmCommerce.MillFee(state);
                verb = "Start mill";
                time = $"{TinyFarmCommerce.GrindTime(state)} min.";
            }
            if (action == TradeAction.HarvestBowl)
            {
                cost = state.Slice?.Harbour?.Charter == HarbourRoute.Cooks ? 1 : 3;
                verb = "Cook with Bram";
                time = "12 HP / 18 SP.";
            }
            var intent = new TradeIntent(action, day, batch.Output);
            int price = batch.Value + TinyFarmHarbour.KitchenBonus(state, batch.Output);
            string details = $"{batch.Story} {time} Ships for {price * batch.Count}c.";
            ProductId? output = action == TradeAction.HarvestBowl ? batch.Output : null;
            offers.Add(new TradeOffer(intent, batch.Name, details, -cost, verb, batch.Ingredients, output));
        }
    }

    public static VillageCommission? Order(TinyFarmState state, int day)
    {
        int first = TinyFarmGold.Progress(state).FirstJar;
        int since = day - first;
        if (first == 0 || since <= 0 || since % 5 != 1)
        {
            return null;
        }
        if (since % 10 == 1)
        {
            return new VillageCommission(TinyFarmIds.Sela, new("squash-relish"), 1, 24,
                "Save me a jar of squash relish for the ferry. A little taste of our fields for Amaru.",
                "I've wrapped the jar in straw. This one will reach the far shore in one piece.");
        }
        return new VillageCommission(TinyFarmFestival.Ada, Meal, 2, 20,
            "Two bags of cornmeal for the village oven. We want to see how high the loaves will rise.",
            "Golden crust and a crumb like sunshine. The children asked for the heels.");
    }

    public static void Validate(TinyFarmState state, int today)
    {
        var log = TinyFarmGold.Progress(state);
        int wave = TinyFarmGold.Wave(state);
        int arrival = TinyFarmExchange.Entry(state, TinyFarmGold.Maize).Arrived;
        if (log.MealDay < 0 || log.MealDay > today || log.MealDay > 0 && (wave == 0 || log.MealDay < arrival)
            || log.FirstJar < 0 || log.FirstJar > today || log.FirstJar > 0 && (wave == 0 || log.FirstJar <= arrival)
            || log.MillProduct is not null && (TinyFarmCommerce.Progress(state).MillReady == 0
                || !TinyFarmProvisioner.Enabled(state) && TinyFarmProvisioner.Feeds.Any(feed => feed.Output == log.MillProduct)
                || Find(log.MillProduct) is not { Action: TradeAction.Grind } mill || mill.Wave > wave)
            || log.Crock is null && log.Packed != 0
            || log.Crock is not null && (log.Packed < arrival || log.Packed > today
                || Find(log.Crock) is not { Action: TradeAction.Pack } jar || jar.Wave > wave))
        {
            throw new InvalidDataException("Invalid mill or preserving record.");
        }
    }
}
