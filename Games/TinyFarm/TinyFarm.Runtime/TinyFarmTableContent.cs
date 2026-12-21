namespace TinyFarm.Core;

public static class TinyFarmTableContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmKitchenContent.Load();
        var items = source.Items.ToList();
        foreach (var special in TinyFarmTable.Specials)
        {
            items.Add(new ItemDefinition(special.Item, special.Name, special.Price, special.Price - 3, special.Food));
        }
        return new TinyFarmDefinitions(TinyFarmTable.Prefix + source.Identity, items, source.Crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }
}
