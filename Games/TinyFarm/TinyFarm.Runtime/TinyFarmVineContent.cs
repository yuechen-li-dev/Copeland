namespace TinyFarm.Core;

public static class TinyFarmVineContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmBrewingContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var farm = new TinyFarmVillage.Plan(scenes[TinyFarmSceneIds.Farm]);
        var orchard = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmVine.Room, "The Orchard",
            18, 12, [], [], [], []));
        farm.Portal("orchard-gate", 16, 3, orchard.Id, "orchard.path", "Enter orchard");
        farm.Arrival("farm.from-orchard", 16, 4, ActorFacing.Down);
        orchard.Portal("orchard-exit", 8, 4, farm.Id, "farm.from-orchard", "Farm gate");
        orchard.Arrival("orchard.path", 8, 5, ActorFacing.Down);
        orchard.Solid("orchard-fence", "Fence", 0, 0, 18, 4);
        for (int i = 0; i < TinyFarmVine.Sites; i++)
        {
            orchard.Solid("tree-" + i, TinyFarmVine.Fruits[i].Raw.Name, TinyFarmVine.Column(i), TinyFarmVine.Row, 1, 1);
        }
        scenes[farm.Id] = farm.Build();
        scenes.Add(orchard.Id, orchard.Build());

        var items = source.Items.ToList();
        foreach (var fruit in TinyFarmVine.Fruits)
        {
            if (fruit.Brew != Brew.Pineapple)
            {
                items.Add(fruit.Raw);
            }
            items.Add(fruit.Juice);
            items.Add(TinyFarmBrewing.Recipes[(int)fruit.Brew].Drink);
        }
        items.Add(new ItemDefinition(TinyFarmVine.Vinegar, "Fruit vinegar", 0, 10));
        var slaw = new ProductId(TinyFarmVine.Slaw.Value);
        items.Add(new ItemDefinition(slaw, "Orchard Slaw", 0, 22, new TinyFarmFoodEffect(5, 14)));
        var recipes = source.CookingRecipes.ToList();
        recipes.Add(new CookingRecipeDefinition(TinyFarmVine.Slaw, CookingStationKind.Cooking,
            [new(TinyFarmVine.Vinegar, 1), new(new("apple"), 1)], slaw, 1,
            new TinyFarmCraftingRules(0, 3, 20, [], [])));

        return new TinyFarmDefinitions(TinyFarmVine.Prefix + source.Identity, items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, recipes, source.Trees, source.Enemies);
    }
}
