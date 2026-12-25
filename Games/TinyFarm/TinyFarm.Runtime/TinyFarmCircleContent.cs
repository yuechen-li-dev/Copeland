namespace TinyFarm.Core;

public static class TinyFarmCircleContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmMasterContent.Load();
        var items = source.Items.Concat(TinyFarmCircle.Partners.Where(row => row.Guest != TinyFarmProvisioner.Hilda).Select(partner => partner.Dish)).ToArray();
        return new TinyFarmDefinitions(TinyFarmCircle.Prefix + source.Identity, items, source.Crops,
            source.Scenes, source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
