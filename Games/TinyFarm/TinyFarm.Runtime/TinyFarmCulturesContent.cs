namespace TinyFarm.Core;

public static class TinyFarmCulturesContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmCellarContent.Load();
        return new TinyFarmDefinitions(TinyFarmCultures.Prefix + source.Identity, source.Items, source.Crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }
}
