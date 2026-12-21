namespace TinyFarm.Core;

public static class TinyFarmGoldContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmTableContent.Load();
        var items = source.Items.ToList();
        var crops = source.Crops.ToList();
        foreach (var row in TinyFarmGold.Crops)
        {
            var seed = new ProductId(row.Id.Value + "-seed");
            var produce = new ProductId(row.Id.Value);
            items.Add(new ItemDefinition(seed, row.Name + " seed", row.Packet, 0));
            if (produce != TinyFarmKitchen.Pepper)
            {
                items.Add(new ItemDefinition(produce, row.Name, 0, row.Price));
            }
            items.Add(new ItemDefinition(TinyFarmGiants.Seed(row.Id), $"Giant {row.Name.ToLowerInvariant()} seed", 0, 0));
            var seasons = new CropSeasons(row.Best, FarmSeason.Winter, crops.Count);
            crops.Add(new CropDefinition(row.Id, seed, produce, row.Days, 1, row.Yield, seasons, row.Picks, row.Regrow));
        }
        foreach (var batch in TinyFarmProcessing.Batches)
        {
            items.Add(new ItemDefinition(batch.Output, batch.Name, 0, batch.Value, batch.Food));
        }
        return new TinyFarmDefinitions(TinyFarmGold.Prefix + source.Identity, items, crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }
}
