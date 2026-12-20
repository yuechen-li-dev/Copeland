namespace TinyFarm.Core;

public static class TinyFarmFieldContent
{
    public const string Prefix = "tinyfarm-fields-f4-v1;";

    public static TinyFarmDefinitions Load()
    {
        TinyFarmDefinitions source = TinyFarmEconomyContent.Load();
        return new TinyFarmDefinitions(Prefix + source.Identity, source.Items, source.Crops, source.Scenes,
            source.SceneContent, source.Schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }

    public static TinyFarmState Start(TinyFarmDefinitions definitions)
    {
        return Upgrade(TinyFarmEconomyContent.Start(definitions));
    }

    private static TinyFarmState Upgrade(TinyFarmState world)
    {
        if (world.Version != TinyFarmState.EconomySaveVersion || world.Slice is null)
        {
            throw new InvalidDataException("Field progression requires an economy campaign.");
        }
        world = world.DeepCopy();
        world.Version = TinyFarmState.FieldSaveVersion;
        world.Slice = world.Slice! with { Fields = new FarmProgress([], [], 0) };
        return world;
    }

    public static TinyFarmSemanticSaveSnapshot Migrate(TinyFarmSemanticSaveSnapshot snapshot)
    {
        return snapshot with
        {
            RuntimeVersion = TinyFarmChunkedSaveCodec.RuntimeVersionFor(TinyFarmState.FieldSaveVersion),
            World = Upgrade(snapshot.World)
        };
    }
}
