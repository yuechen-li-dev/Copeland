namespace TinyFarm.Core;

/// <summary>F3 adds a market and recipes to the six calendar crops.</summary>
public static class TinyFarmEconomyContent
{
    public const string Prefix = "tinyfarm-economy-f3-v1;";

    public static readonly CookingRecipeId Pickles = new("pickled-radish");
    public static readonly CookingRecipeId Rolls = new("cabbage-rolls");
    public static readonly CookingRecipeId Stew = new("spinach-stew");
    public static readonly CookingRecipeId Roast = new("roast-eggplant");

    public static TinyFarmDefinitions Load()
    {
        TinyFarmDefinitions source = TinyFarmCalendarContent.Load();
        var items = source.Items.ToDictionary(item => item.Id);
        var crops = source.Crops.ToDictionary(crop => crop.Id);
        var recipes = source.CookingRecipes.ToList();

        Tune("radish", 2, 11, Pickles);
        Tune("carrot", 3, 16, Rolls);
        Tune("cabbage", 5, 20, Rolls);
        Tune("spinach", 4, 11, Stew, picks: 2, regrow: 3);
        Tune("eggplant", 7, 18, Roast, picks: 3, regrow: 4);

        Dish(Pickles, "Pickled Radish", 14, new TinyFarmFoodEffect(2, 8), 0, 3, "radish", "water");
        Dish(Rolls, "Cabbage Rolls", 44, new TinyFarmFoodEffect(10, 16), 2, 5, "cabbage", "carrot");
        Dish(Stew, "Spinach Stew", 22, new TinyFarmFoodEffect(5, 20), 1, 4, "spinach", "turnip", "water");
        Dish(Roast, "Roast Eggplant", 23, new TinyFarmFoodEffect(8, 10), 1, 5, "eggplant");

        return new TinyFarmDefinitions(Prefix + source.Identity, items.Values, crops.Values, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, recipes,
            source.Trees, source.Enemies);

        void Tune(string name, int seed, int sale, CookingRecipeId recipe, int picks = 1, int regrow = 0)
        {
            CropDefinition crop = crops[new CropId(name)];
            items[crop.SeedItemId] = items[crop.SeedItemId] with { BuyPrice = seed };
            items[crop.HarvestItemId] = items[crop.HarvestItemId] with { SellPrice = sale };
            crops[crop.Id] = crop with { Picks = picks, RegrowDays = regrow, HarvestRecipe = recipe };
        }

        void Dish(CookingRecipeId id, string name, int price, TinyFarmFoodEffect recovery,
            int level, int cost, params string[] products)
        {
            var output = new ProductId(id.Value);
            items.Add(output, new ItemDefinition(output, name, 0, price, recovery));
            CookingRecipeInput[] inputs = products.Select(product => new CookingRecipeInput(new ProductId(product), 1)).ToArray();
            ProductId[] supplies = products.Contains("water") ? [TinyFarmCraftingContent.Water] : [];
            recipes.Add(new CookingRecipeDefinition(id, CookingStationKind.Cooking, inputs, output, 1,
                new TinyFarmCraftingRules(level, cost, 20, supplies, [])));
        }
    }

    public static TinyFarmState Start(TinyFarmDefinitions definitions)
    {
        return Upgrade(TinyFarmCalendarContent.Start(definitions));
    }

    private static TinyFarmState Upgrade(TinyFarmState source)
    {
        if (source.Version != TinyFarmState.CalendarSaveVersion || source.Slice is null)
        {
            throw new InvalidDataException("The farm economy requires a calendar campaign.");
        }
        TinyFarmState world = source.DeepCopy();
        world.Version = TinyFarmState.EconomySaveVersion;
        for (int i = 0; i < world.ShopStock.Count; i++)
        {
            ShopStock stock = world.ShopStock[i];
            // Preserve purchases already made on the day of the upgrade.
            int sold = stock.DailyRestockCount - stock.Count;
            world.MutableShopStock[i] = new ShopStock(stock.Product, FarmPlotState.Capacity - sold, FarmPlotState.Capacity);
        }
        return world;
    }

    public static TinyFarmSemanticSaveSnapshot Migrate(TinyFarmSemanticSaveSnapshot snapshot)
    {
        return snapshot with
        {
            RuntimeVersion = TinyFarmChunkedSaveCodec.RuntimeVersionFor(TinyFarmState.EconomySaveVersion),
            World = Upgrade(snapshot.World)
        };
    }
}
