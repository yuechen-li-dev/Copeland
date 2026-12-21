namespace TinyFarm.Core;

public static class TinyFarmGrandContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmCircleContent.Load();
        return new TinyFarmDefinitions(TinyFarmGrand.Prefix + source.Identity, source.Items, source.Crops,
            source.Scenes, source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
