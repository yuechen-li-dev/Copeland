namespace TinyFarm.Core;

public static class TinyFarmBarnContent
{
    public static TinyFarmDefinitions Load() => Build(TinyFarmBarn.Prefix);

    public static TinyFarmDefinitions WithPaddocks() => Build(TinyFarmGrazing.Prefix + TinyFarmBarn.Prefix);

    public static TinyFarmDefinitions WithDairy() =>
        Build(TinyFarmDairy.Prefix + TinyFarmGrazing.Prefix + TinyFarmBarn.Prefix);

    private static TinyFarmDefinitions Build(string prefix)
    {
        var source = TinyFarmPastureContent.Load();
        var items = source.Items.ToList();
        if (prefix.StartsWith(TinyFarmDairy.Prefix, StringComparison.Ordinal))
        {
            items.AddRange([TinyFarmDairy.Yogurt, TinyFarmDairy.Young, TinyFarmDairy.Aged, TinyFarmDairy.Reserve]);
        }
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var pasture = new TinyFarmVillage.Plan(scenes[TinyFarmPasture.Meadow]);
        var yard = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmBarn.Yard, "The Barnyard",
            16, 10, [], [], [], []));
        pasture.Portal("barn-path", 13, 6, yard.Id, "barn.path", "The barnyard");
        pasture.Arrival("pasture.from-barn", 12, 6, ActorFacing.Left);
        yard.Portal("barn-exit", 8, 9, pasture.Id, "pasture.from-barn", "Return to coop");
        yard.Arrival("barn.path", 8, 8, ActorFacing.Up);
        yard.Solid("spring-trough", "Stone trough", 1, 4, 1, 1);
        yard.Solid("dairy", "Dairy barn", 6, 1, 4, 3);
        yard.Solid("barn-north", "Fence", 0, 0, 16, 1);
        yard.Solid("barn-west", "Fence", 0, 1, 1, 9);
        yard.Solid("barn-east", "Fence", 15, 1, 1, 9);
        yard.Solid("barn-sw", "Fence", 1, 9, 6, 1);
        yard.Solid("barn-se", "Fence", 9, 9, 6, 1);
        scenes[pasture.Id] = pasture.Build();
        scenes.Add(yard.Id, yard.Build());
        return new TinyFarmDefinitions(prefix + source.Identity, items, source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies)
        {
            ChooseBarnGoal = new TinyFarmHerdRoutine().ThinkOnce
        };
    }
}
