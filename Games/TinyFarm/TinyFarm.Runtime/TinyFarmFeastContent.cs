namespace TinyFarm.Core;

public static class TinyFarmFeastContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmGlassContent.Load();
        return new TinyFarmDefinitions(TinyFarmFeast.Prefix + source.Identity, source.Items, source.Crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }
}
