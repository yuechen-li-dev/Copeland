namespace TinyFarm.Core;

public static class TinyFarmCellarContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmFeastContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var home = new TinyFarmVillage.Plan(scenes[TinyFarmSceneIds.Residence]);
        var room = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmCellar.Room, "Farmhouse Cellar",
            15, 10, [], [], [], []));
        home.Portal("cellar-hatch", 9, 4, room.Id, "cellar.stairs", "Descend to cellar");
        home.Arrival("home.from-cellar", 9, 5, ActorFacing.Down);
        room.Portal("cellar-exit", 7, 4, home.Id, "home.from-cellar", "Up to farmhouse");
        room.Arrival("cellar.stairs", 7, 5, ActorFacing.Down);
        room.Solid("cellar-wall", "Stone wall", 0, 0, 15, 4);
        room.Solid("west-shelf", "Preserves", 0, 4, 1, 6);
        room.Solid("east-shelf", "Barrels", 14, 4, 1, 6);
        for (int i = 0; i < TinyFarmCellar.Capacity; i++)
        {
            room.Solid("crock-" + i, "Pickling crock", TinyFarmCellar.Column(i), TinyFarmCellar.Row, 1, 1);
        }
        scenes[home.Id] = home.Build();
        scenes.Add(room.Id, room.Build());

        var items = source.Items.ToDictionary(row => row.Id);
        foreach (var recipe in TinyFarmCellar.Recipes)
        {
            items.TryAdd(recipe.Young.Id, recipe.Young);
            items.Add(recipe.Mature.Id, recipe.Mature);
        }
        return new TinyFarmDefinitions(TinyFarmCellar.Prefix + source.Identity, items.Values, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
