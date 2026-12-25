namespace TinyFarm.Core;

public static class TinyFarmBreakfastContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmProvisionContent.Load();
        var items = source.Items.ToList();
        var recipes = source.CookingRecipes.ToList();
        foreach (var plate in TinyFarmBreakfast.Plates)
        {
            foreach (var input in plate.Slots.SelectMany(slot => slot))
            {
                source.Item(input.Product);
            }
            items.Add(new ItemDefinition(plate.Product, plate.Name, 0, plate.Coins,
                new TinyFarmFoodEffect(plate.Hp, plate.Sp)));
            recipes.Add(plate.Definition());
        }
        return new TinyFarmDefinitions(TinyFarmBreakfast.Prefix + source.Identity, items, source.Crops,
            source.Scenes, source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, recipes, source.Trees, source.Enemies);
    }
}
