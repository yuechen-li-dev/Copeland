namespace TinyFarm.Core;

public static class TinyFarmVaultContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmVineContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var brewery = new TinyFarmVillage.Plan(scenes[TinyFarmBrewing.Room]);
        var room = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmVault.Room, "The Reserve Vault",
            15, 10, [], [], [], []));
        brewery.Portal("vault-door", 12, 4, room.Id, "vault.entry", "Enter reserve vault");
        brewery.Arrival("brew.from-vault", 12, 5, ActorFacing.Down);
        room.Portal("vault-exit", 7, 4, brewery.Id, "brew.from-vault", "Return to brewhouse");
        room.Arrival("vault.entry", 7, 5, ActorFacing.Down);
        room.Solid("vault-wall", "Cellar arches", 0, 0, 15, 4);
        string[] stations = ["West wine rack", "Oak barrel", "Reserve cabinet", "Mulberry barrel", "East wine rack"];
        for (int i = 0; i < stations.Length; i++)
        {
            room.Solid("vault-" + i, stations[i], TinyFarmVault.Column(i), TinyFarmVault.Row, 1, 1);
        }
        scenes[brewery.Id] = brewery.Build();
        scenes.Add(room.Id, room.Build());
        var items = source.Items.Append(new ItemDefinition(TinyFarmVault.Blend, "House Blend", 0, 13));
        return new TinyFarmDefinitions(TinyFarmVault.Prefix + source.Identity, items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
