namespace TinyFarm.Core;

/// <summary>F2 keeps the supper chapter, prices and starter garden and introduces the seed collection.</summary>
public static class TinyFarmCalendarContent
{
    public const string Prefix = "tinyfarm-calendar-f2-v1;";

    public static TinyFarmDefinitions Load()
    {
        TinyFarmDefinitions source = TinyFarmSupperContent.Load();
        var items = source.Items.ToList();
        var crops = new List<CropDefinition>
        {
            source.Crop(TinyFarmIds.TurnipCrop) with
            {
                GrowthDays = 3,
                Seasons = new CropSeasons(FarmSeason.Spring, FarmSeason.Summer, 0)
            }
        };
        Add("Radish", 4, 2, 8, new CropSeasons(FarmSeason.Spring, FarmSeason.Winter, 1, FarmSeason.Autumn));
        Add("Carrot", 5, 2, 12, new CropSeasons(FarmSeason.Autumn, FarmSeason.Summer, 2));
        Add("Cabbage", 6, 3, 15, new CropSeasons(FarmSeason.Spring, FarmSeason.Winter, 3));
        Add("Spinach", 4, 2, 10, new CropSeasons(FarmSeason.Winter, FarmSeason.Summer, 4));
        Add("Eggplant", 9, 3, 22, new CropSeasons(FarmSeason.Summer, FarmSeason.Winter, 5));
        return new TinyFarmDefinitions(Prefix + source.Identity, items, crops, source.Scenes, source.SceneContent,
            source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);

        void Add(string name, int days, int price, int value, CropSeasons seasons)
        {
            string id = name.ToLowerInvariant();
            var seed = new ProductId(id + "-seed");
            var produce = new ProductId(id);
            items.Add(new ItemDefinition(seed, name + " seed", price, 0));
            items.Add(new ItemDefinition(produce, name, 0, value));
            crops.Add(new CropDefinition(new CropId(id), seed, produce, days, 1, 1, seasons));
        }
    }

    public static TinyFarmState Start(TinyFarmDefinitions definitions)
    {
        TinyFarmState initial = TinyFarmSupperContent.Start(definitions);
        TinyFarmState world = Upgrade(initial, definitions);
        foreach (CropDefinition crop in definitions.Crops.Where(crop => crop.Id != TinyFarmIds.TurnipCrop && !TinyFarmExchange.Imported(crop.Id)))
        {
            world.MutableInventoryStacks.Add(new InventoryStack(TinyFarmIds.ShippingChest, crop.SeedItemId, 1));
        }
        return world;
    }

    public static TinyFarmState Upgrade(TinyFarmState source, TinyFarmDefinitions definitions)
    {
        if (source.Version != TinyFarmState.ContainerSaveVersion || source.Slice is null)
        {
            throw new InvalidDataException("The calendar requires a shipping or supper campaign.");
        }
        TinyFarmState world = source.DeepCopy();
        world.Version = TinyFarmState.CalendarSaveVersion;
        world.Slice = source.Slice with { SelectedCrop = TinyFarmIds.TurnipCrop };
        foreach (CropDefinition crop in definitions.Crops.Where(crop => crop.Id != TinyFarmIds.TurnipCrop && !TinyFarmExchange.Imported(crop.Id)))
        {
            world.MutableShopStock.Add(new ShopStock(crop.SeedItemId, 3, 3));
        }
        for (int index = 0; index < world.FarmPlots.Count; index++)
        {
            FarmPlotState bed = world.FarmPlots[index];
            for (int cell = 0; cell < FarmPlotState.Capacity; cell++)
            {
                if (bed.PlantAt(cell) is FarmPlant plant && plant.GrowthStage == 1)
                {
                    int ripe = definitions.Crop(plant.Crop).RequiredGrowth;
                    bed = bed.WithPlant(cell, plant with { GrowthStage = ripe });
                }
            }
            int today = TinyFarmCalendar.FarmDay(world.Minute);
            world.MutableFarmPlots[index] = bed with
            {
                WateredToday = bed.WateredToday || TinyFarmCalendar.AutoWater(world, bed, today)
            };
        }
        return world;
    }

    public static TinyFarmSemanticSaveSnapshot Migrate(TinyFarmSemanticSaveSnapshot snapshot, TinyFarmDefinitions definitions)
    {
        return snapshot with
        {
            RuntimeVersion = TinyFarmChunkedSaveCodec.RuntimeVersionFor(TinyFarmState.CalendarSaveVersion),
            World = Upgrade(snapshot.World, definitions)
        };
    }
}
