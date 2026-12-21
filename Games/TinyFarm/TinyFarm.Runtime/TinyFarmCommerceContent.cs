namespace TinyFarm.Core;

public static class TinyFarmCommerceContent
{
    public static TinyFarmDefinitions Load()
    {
        var village = TinyFarmVillageLife.Load();
        ItemDefinition[] additions =
        [
            new(TinyFarmCommerce.Wheat, "Wheat sack", 5, 2),
            new(TinyFarmCommerce.Flour, "Stoneground flour", 0, 3),
            new(TinyFarmCommerce.Pie, "Mill pie", 0, 11, new TinyFarmFoodEffect(7, 16))
        ];
        return new TinyFarmDefinitions(TinyFarmCommerce.Prefix + village.Identity,
            village.Items.Concat(additions), village.Crops, village.Scenes, village.SceneContent,
            village.Schedules, village.ScheduleContent, village.ForageNodes, village.CookingRecipes,
            village.Trees, village.Enemies);
    }
}
