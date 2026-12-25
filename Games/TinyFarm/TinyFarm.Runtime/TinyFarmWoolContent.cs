namespace TinyFarm.Core;

public static class TinyFarmWoolContent
{
    public static TinyFarmDefinitions Load() => Build(includeWood: true);

    public static TinyFarmDefinitions BeforeWoodland() => Build(includeWood: false);

    private static TinyFarmDefinitions Build(bool includeWood)
    {
        var source = TinyFarmBarnContent.WithDairy();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var meadow = new TinyFarmVillage.Plan(scenes[TinyFarmPasture.Meadow]);
        var green = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmWool.Green, "Spinner's Green",
            16, 10, [], [], [], []));
        meadow.Portal("wool-path", 2, 6, green.Id, "wool.path", "Spinner's Green");
        meadow.Arrival("pasture.from-green", 3, 6, ActorFacing.Right);
        green.Portal("wool-exit", 8, 9, meadow.Id, "pasture.from-green", "Return to coop");
        green.Arrival("wool.path", 8, 8, ActorFacing.Up);
        green.Solid("spinnery", "Spinning cottage", 5, 1, 6, 3);
        green.Solid("duck-pond", "Reed pond", 1, 4, 3, 2);
        green.Solid("wool-north", "Hedge", 0, 0, 16, 1);
        green.Solid("wool-west", "Hedge", 0, 1, 1, 9);
        green.Solid("wool-east", "Hedge", 15, 1, 1, 9);
        green.Solid("wool-sw", "Fence", 1, 9, 6, 1);
        green.Solid("wool-se", "Fence", 9, 9, 6, 1);
        string identity = TinyFarmWool.Prefix + source.Identity;
        var items = source.Items.Concat(TinyFarmWool.Items.Take(12));
        if (includeWood)
        {
            identity = TinyFarmWoodland.Prefix + identity;
            items = source.Items.Concat(TinyFarmWool.Items).Concat(TinyFarmWoodland.Finds);
            var wood = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmWoodland.Wood, "Whisper Wood",
                16, 10, [], [], [], []));
            green.Portal("wood-path", 14, 6, wood.Id, "wood.entry", "Hunt with your hog");
            green.Arrival("green.from-wood", 13, 6, ActorFacing.Left);
            wood.Portal("wood-exit", 8, 9, green.Id, "green.from-wood", "Return to the green");
            wood.Arrival("wood.entry", 8, 8, ActorFacing.Up);
            wood.Solid("wood-canopy", "Oak roots", 0, 0, 16, 3);
            wood.Solid("wood-log", "Hollow log", 0, 3, 2, 7);
            wood.Solid("wood-birch", "Silver birches", 14, 3, 2, 7);
            wood.Solid("wood-sw", "Bracken", 2, 9, 5, 1);
            wood.Solid("wood-se", "Bracken", 9, 9, 5, 1);
            foreach (var site in Enum.GetValues<RootSite>())
            {
                var tile = TinyFarmWoodland.Position(site);
                wood.Landmark("roots-" + site.ToString().ToLowerInvariant(), site + " patch",
                    tile.X, tile.Y, 1, 1, blocksMovement: false);
            }
            scenes.Add(wood.Id, wood.Build());
        }
        scenes[meadow.Id] = meadow.Build();
        scenes.Add(green.Id, green.Build());
        return new TinyFarmDefinitions(identity, items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies)
        {
            ChooseBarnGoal = source.ChooseBarnGoal,
            ChooseWoolGoal = new TinyFarmWoolRoutine().ThinkOnce
        };
    }
}
