namespace TinyFarm.Core;

public static class TinyFarmExchangeContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmFerryContent.Load();
        var items = source.Items.ToList();
        var crops = source.Crops.ToList();
        Add(TinyFarmExchange.Potato, "Potato", "Seed potato", 5, 3, 5,
            new CropSeasons(FarmSeason.Spring, FarmSeason.Winter, 6, FarmSeason.Autumn));
        Add(TinyFarmExchange.Tomato, "Tomato", "Tomato seed", 6, 1, 9,
            new CropSeasons(FarmSeason.Summer, FarmSeason.Winter, 7), picks: 3, regrow: 2);
        return new TinyFarmDefinitions(TinyFarmExchange.Prefix + source.Identity, items, crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);

        void Add(CropId id, string name, string packet, int days, int yield, int value, CropSeasons seasons,
            int picks = 1, int regrow = 0)
        {
            var seed = new ProductId(id.Value + "-seed");
            var produce = new ProductId(id.Value);
            items.Add(new ItemDefinition(seed, packet, 0, 0));
            items.Add(new ItemDefinition(produce, name, 0, value));
            items.Add(new ItemDefinition(TinyFarmGiants.Seed(id), $"Giant {id.Value} seed", 0, 0));
            crops.Add(new CropDefinition(id, seed, produce, days, 1, yield, seasons, picks, regrow));
        }
    }
}
