namespace TinyFarm.Core;

public static class TinyFarmPastureContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmBreakfastContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var farm = new TinyFarmVillage.Plan(scenes[TinyFarmSceneIds.Farm]);
        var meadow = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmPasture.Meadow, "The Old Pasture",
            16, 10, [], [], [], []));
        farm.Portal("pasture-gate", 2, 7, meadow.Id, "pasture.path", "The Old Pasture");
        farm.Arrival("farm.from-pasture", 2, 8, ActorFacing.Down);
        meadow.Portal("pasture-exit", 8, 9, farm.Id, "farm.from-pasture", "Return to farm");
        meadow.Arrival("pasture.path", 8, 8, ActorFacing.Up);
        meadow.Solid("henhouse", "Henhouse", 6, 1, 4, 3);
        meadow.Solid("north-rail", "Fence", 0, 0, 16, 1);
        meadow.Solid("west-rail", "Fence", 0, 1, 1, 9);
        meadow.Solid("east-rail", "Fence", 15, 1, 1, 9);
        meadow.Solid("south-west-rail", "Fence", 1, 9, 6, 1);
        meadow.Solid("south-east-rail", "Fence", 9, 9, 6, 1);
        scenes[farm.Id] = farm.Build();
        scenes.Add(meadow.Id, meadow.Build());
        return new TinyFarmDefinitions(TinyFarmPasture.Prefix + source.Identity, source.Items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
