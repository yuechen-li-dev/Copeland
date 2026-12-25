namespace TinyFarm.Core;

public static class TinyFarmGuildContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmWoolContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var cave = new TinyFarmVillage.Plan(scenes[TinyFarmSceneIds.DungeonEntrance]);
        var trap = TinyFarmGuild.Trap;
        var bell = TinyFarmGuild.Bell;
        cave.Landmark("guild-trap", "Pheasant basket", trap.X, trap.Y, 1, 1, blocksMovement: false);
        cave.Landmark("guild-bell", "Crystal bell", bell.X, bell.Y, 1, 1, blocksMovement: false);
        scenes[cave.Id] = cave.Build();

        var shop = new TinyFarmVillage.Plan(scenes[TinyFarmProvisioner.Shop]);
        var yard = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmGuild.Yard, "The Smoke Yard",
            16, 10, [], [], [], []));
        shop.Portal("smoke-door", 9, 4, yard.Id, "smoke.entry", "The Smoke Yard");
        shop.Arrival("shop.from-yard", 8, 4, ActorFacing.Left);
        yard.Portal("smoke-exit", 8, 9, shop.Id, "shop.from-yard", "Return to Hilda");
        yard.Arrival("smoke.entry", 8, 8, ActorFacing.Up);
        yard.Solid("yard-bench", "Packing bench", 0, 0, 16, 3);
        yard.Solid("alder-house", "Alder smokehouse", 2, 3, 4, 3);
        yard.Solid("oak-house", "Oak smokehouse", 10, 3, 4, 3);
        yard.Solid("yard-left", "Woodpile", 0, 3, 1, 7);
        yard.Solid("yard-right", "Provision stores", 15, 3, 1, 7);
        yard.Solid("yard-west", "Wall", 1, 9, 5, 1);
        yard.Solid("yard-east", "Wall", 10, 9, 5, 1);
        scenes[shop.Id] = shop.Build();
        scenes.Add(yard.Id, yard.Build());
        return new TinyFarmDefinitions(TinyFarmGuild.Prefix + source.Identity, source.Items.Concat(TinyFarmGuild.Items),
            source.Crops, new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules,
            source.ScheduleContent, source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies)
        {
            ChooseBarnGoal = source.ChooseBarnGoal,
            ChooseWoolGoal = source.ChooseWoolGoal
        };
    }
}
