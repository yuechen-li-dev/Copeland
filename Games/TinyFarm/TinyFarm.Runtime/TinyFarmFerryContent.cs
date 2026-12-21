namespace TinyFarm.Core;

public static class TinyFarmFerryContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmLaneContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var town = new TinyFarmVillage.Plan(scenes[TinyFarmSceneIds.Town]);
        var bank = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmFerry.Landing, "Willow Landing",
            16, 11, [], [], [], []));

        town.Portal("ferry-path", 34, 7, bank.Id, "landing.path", "Willow Landing");
        town.Arrival("town.from-landing", 33, 7, ActorFacing.Left);
        bank.Portal("landing-exit", 0, 7, town.Id, "town.from-landing", "East Lane");
        bank.Arrival("landing.path", 1, 7, ActorFacing.Right);
        bank.Solid("river", "River channel", 0, 0, 16, 6);
        bank.Solid("willow", "Weeping willow", 13, 6, 3, 5);
        bank.Solid("cargo", "Old cargo", 0, 8, 2, 3);
        bank.Solid("rushes", "River reeds", 2, 10, 11, 1);
        scenes[town.Id] = town.Build();
        scenes.Add(bank.Id, bank.Build());
        return new TinyFarmDefinitions(TinyFarmFerry.Prefix + source.Identity, source.Items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
