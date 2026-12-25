namespace TinyFarm.Core;

public static class TinyFarmNurseryContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmGuildContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var meadow = new TinyFarmVillage.Plan(scenes[TinyFarmPasture.Meadow]);
        var common = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmNursery.Common, "Willow Common",
            16, 10, [], [], [], []));
        meadow.Portal("common-path", 3, 3, common.Id, "common.entry", "Willow Common");
        meadow.Arrival("meadow.from-common", 3, 4, ActorFacing.Down);
        common.Arrival("common.entry", 8, 8, ActorFacing.Up);
        common.Portal("common-exit", 8, 9, meadow.Id, "meadow.from-common", "Old Pasture");
        common.Solid("nursery", "The nursery", 0, 0, 16, 3);
        common.Solid("willow", "Willow", 0, 3, 1, 7);
        common.Solid("apples", "Orchard", 15, 3, 1, 7);
        common.Solid("common-west", "Fence", 1, 9, 6, 1);
        common.Solid("common-east", "Fence", 9, 9, 6, 1);
        scenes[meadow.Id] = meadow.Build();
        scenes.Add(common.Id, common.Build());
        return new TinyFarmDefinitions(TinyFarmNursery.Prefix + source.Identity, source.Items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies)
        {
            ChooseBarnGoal = source.ChooseBarnGoal,
            ChooseWoolGoal = source.ChooseWoolGoal
        };
    }
}
