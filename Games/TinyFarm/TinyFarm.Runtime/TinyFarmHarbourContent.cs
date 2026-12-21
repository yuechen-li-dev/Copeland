namespace TinyFarm.Core;

public static class TinyFarmHarbourContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmGoldContent.Load();
        var items = source.Items.ToList();
        foreach (var partner in TinyFarmHarbour.Partners)
        {
            items.Add(new ItemDefinition(partner.Import, partner.Goods, 0, 8));
        }
        items.Add(new ItemDefinition(TinyFarmHarbour.Cake, "Honey cake", 0, 24, new(10, 16)));
        return new TinyFarmDefinitions(TinyFarmHarbour.Prefix + source.Identity, items, source.Crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }
}
