namespace TinyFarm.Core;

public static class TinyFarmFairContent
{
    public const string Prefix = "tinyfarm-village-f6-v1;";
    public static readonly SceneAnchorId Stand = new("farm.fair-stand");

    public static TinyFarmDefinitions Load()
    {
        TinyFarmDefinitions source = TinyFarmGiantContent.Load();
        var scenes = new TinyFarmSceneCatalog(source.Scenes.All.Select(scene =>
        {
            if (scene.Id != TinyFarmSceneIds.Farm)
            {
                return scene;
            }
            var stand = new SceneAnchorDefinition(Stand, scene.Id, ScenePosition.FromGrid(new GridPosition(6, 7)),
                SceneAnchorKind.Social, TinyFarmIds.Farmhouse);
            return new SceneDefinition(scene.Id, scene.Name, scene.Width, scene.Height, scene.Objects, scene.Layout,
                scene.Anchors.Append(stand).ToArray(), scene.Routes);
        }));
        TinyFarmScheduleDay show = TinyFarmScheduleDay.EachSeason(TinyFarmFair.ShowDay);
        var windows = source.Schedules.Windows.ToList();
        windows.Add(new TinyFarmScheduleWindow(TinyFarmIds.Mara, TinyFarmScheduleDay.EachSeason(TinyFarmFair.ShowDay - 1),
            TinyFarmCalendar.Dawn, 1080, Stand, 200, "Set up the show table"));
        windows.Add(new TinyFarmScheduleWindow(TinyFarmIds.Mara, show,
            TinyFarmCalendar.Dawn, TinyFarmFair.Closing, Stand, 200, "Inspect giant crops"));
        windows.Add(new TinyFarmScheduleWindow(TinyFarmIds.Sela, show,
            TinyFarmCalendar.Dawn, 1080, TinyFarmAnchorIds.FarmWorkArea, 200, "Weigh the entries"));
        // The shopkeeper visits on the last morning of each market week.
        for (int day = 7; day <= TinyFarmCalendar.SeasonLength; day += 7)
        {
            if (day != TinyFarmFair.ShowDay)
            {
                windows.Add(new TinyFarmScheduleWindow(TinyFarmIds.Sela, TinyFarmScheduleDay.EachSeason(day),
                    TinyFarmCalendar.Dawn, 720, Stand, 150, "Visit the farm before the market changes"));
            }
        }
        const string evening = "sela.fair.evening";
        windows.Add(new TinyFarmScheduleWindow(evening, TinyFarmIds.Sela, show, 1080, TinyFarmFair.Closing,
            TinyFarmScheduleRegime.Open, null, 200, "Stay for ribbons or rest"));
        var schedules = new TinyFarmScheduleCatalog(windows,
        [
            new(evening, TinyFarmAnchorIds.FarmWorkArea, "current-location-stickiness", .55, .10),
            new(evening, TinyFarmAnchorIds.SelaHomeBed, "energy-rest", .10, 0)
        ]);
        return new TinyFarmDefinitions(Prefix + source.Identity, source.Items, source.Crops, scenes,
            source.SceneContent, schedules, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }

    public static TinyFarmState Start(TinyFarmDefinitions definitions)
    {
        return Upgrade(TinyFarmGiantContent.Start(definitions));
    }

    private static TinyFarmState Upgrade(TinyFarmState world)
    {
        if (world.Version != TinyFarmState.GiantSaveVersion || world.Slice?.Fields is null)
        {
            throw new InvalidDataException("Village life requires a giant cultivation campaign.");
        }
        world = world.DeepCopy();
        world.Version = TinyFarmState.FairSaveVersion;
        world.Slice = world.Slice! with { Fair = new FairProgress() };
        return world;
    }

    public static TinyFarmSemanticSaveSnapshot Migrate(TinyFarmSemanticSaveSnapshot snapshot)
    {
        return snapshot with
        {
            RuntimeVersion = TinyFarmChunkedSaveCodec.RuntimeVersionFor(TinyFarmState.FairSaveVersion),
            World = Upgrade(snapshot.World)
        };
    }
}
