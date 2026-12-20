namespace TinyFarm.Core;

public static class TinyFarmGiantContent
{
    public const string Prefix = "tinyfarm-giants-f5-v1;";

    public static TinyFarmDefinitions Load()
    {
        TinyFarmDefinitions source = TinyFarmFieldContent.Load();
        var items = source.Items.ToList();
        foreach (CropDefinition crop in source.Crops)
        {
            string name = source.Item(crop.HarvestItemId).Name.ToLowerInvariant();
            items.Add(new ItemDefinition(TinyFarmGiants.Seed(crop.Id), $"Giant {name} seed", 0, 0));
        }
        return new TinyFarmDefinitions(Prefix + source.Identity, items, source.Crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }

    public static TinyFarmState Start(TinyFarmDefinitions definitions)
    {
        return Upgrade(TinyFarmFieldContent.Start(definitions));
    }

    private static TinyFarmState Upgrade(TinyFarmState world)
    {
        if (world.Version != TinyFarmState.FieldSaveVersion || world.Slice?.Fields is null)
        {
            throw new InvalidDataException("Giant cultivation requires a field campaign.");
        }
        world = world.DeepCopy();
        world.Version = TinyFarmState.GiantSaveVersion;
        return world;
    }

    public static TinyFarmSemanticSaveSnapshot Migrate(TinyFarmSemanticSaveSnapshot snapshot)
    {
        return snapshot with
        {
            RuntimeVersion = TinyFarmChunkedSaveCodec.RuntimeVersionFor(TinyFarmState.GiantSaveVersion),
            World = Upgrade(snapshot.World)
        };
    }
}
