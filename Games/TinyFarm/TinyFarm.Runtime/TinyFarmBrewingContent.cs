namespace TinyFarm.Core;

public static class TinyFarmBrewingContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmCulturesContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var cellar = new TinyFarmVillage.Plan(scenes[TinyFarmCellar.Room]);
        var room = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmBrewing.Room, "Grain & Honey",
            15, 10, [], [], [], []));
        cellar.Portal("brew-door", 12, 4, room.Id, "brew.entry", "Enter brewhouse");
        cellar.Arrival("cellar.from-brew", 12, 5, ActorFacing.Down);
        room.Portal("brew-exit", 7, 4, cellar.Id, "cellar.from-brew", "Return to cellar");
        room.Arrival("brew.entry", 7, 5, ActorFacing.Down);
        room.Solid("brew-wall", "Copper kettle", 0, 0, 15, 4);
        for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
        {
            room.Solid("vat-" + i, "Brewing vat", TinyFarmCellar.Column(i), TinyFarmCellar.Row, 1, 1);
        }
        scenes[cellar.Id] = cellar.Build();
        scenes.Add(room.Id, room.Build());
        var items = source.Items.Concat(TinyFarmBrewing.Recipes.Take((int)Brew.Grape).Select(recipe => recipe.Drink));
        return new TinyFarmDefinitions(TinyFarmBrewing.Prefix + source.Identity, items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
