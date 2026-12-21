namespace TinyFarm.Core;

public static class TinyFarmMasterContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmVaultContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var cellar = new TinyFarmVillage.Plan(scenes[TinyFarmCellar.Room]);
        var room = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmMaster.Room, "Cool Chamber",
            15, 10, [], [], [], []));
        cellar.Portal("ice-door", 2, 4, room.Id, "ice.entry", "Enter cool chamber");
        cellar.Arrival("cellar.from-ice", 2, 5, ActorFacing.Down);
        room.Portal("ice-exit", 7, 4, cellar.Id, "cellar.from-ice", "Return to cellar");
        room.Arrival("ice.entry", 7, 5, ActorFacing.Down);
        room.Solid("ice-wall", "Ice blocks", 0, 0, 15, 4);
        room.Solid("ice-bench", "House culture", 3, 7, 1, 1);
        room.Solid("ice-tools", "Equipment", 7, 7, 1, 1);
        room.Solid("ice-bath", "Ice bath", 11, 7, 1, 1);
        scenes[cellar.Id] = cellar.Build();
        scenes.Add(room.Id, room.Build());
        return new TinyFarmDefinitions(TinyFarmMaster.Prefix + source.Identity, source.Items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
