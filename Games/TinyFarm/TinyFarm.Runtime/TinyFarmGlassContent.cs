namespace TinyFarm.Core;

public static class TinyFarmGlassContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmHarbourContent.Load();
        var items = source.Items.ToList();
        foreach (var variety in TinyFarmGlass.Plants)
        {
            items.Add(new ItemDefinition(variety.Raw, variety.Harvest, 0, variety.Price));
        }
        foreach (var cure in TinyFarmGlass.Cures)
        {
            items.Add(new ItemDefinition(cure.Output, cure.Name, 0, cure.Value));
        }
        foreach (var sweet in TinyFarmGlass.Sweets)
        {
            items.Add(new ItemDefinition(sweet.Output, sweet.Name, 0, sweet.Value, sweet.Food));
        }
        return new TinyFarmDefinitions(TinyFarmGlass.Prefix + source.Identity, items, source.Crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }
}
