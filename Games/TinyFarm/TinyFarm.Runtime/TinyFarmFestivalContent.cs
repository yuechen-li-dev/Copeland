namespace TinyFarm.Core;

public static class TinyFarmFestivalContent
{
    public static TinyFarmDefinitions Load()
    {
        var village = TinyFarmCommerceContent.Load();
        // Keep the old anchors for travellers in V4 saves. Only the two show dates change.
        var windows = village.Schedules.Windows
            .Where(window => window.Day.SeasonDay != TinyFarmEvents.Harvest.SeasonDay && window.Day.SeasonDay != TinyFarmEvents.Harvest.SeasonDay - 1)
            .ToList();
        var retained = windows.Select(window => window.Id).ToHashSet();
        var candidates = village.Schedules.Candidates.Where(candidate => retained.Contains(candidate.WindowId)).ToList();
        var square = TinyFarmEvents.Harvest.Venue;
        var stops = new List<SceneAnchorDefinition>();
        var residents = new HashSet<ActorId>();

        SceneAnchorId Stop(string name, int x, int y, ActorFacing facing)
        {
            var id = new SceneAnchorId("square." + name);
            stops.Add(new SceneAnchorDefinition(id, square, ScenePosition.FromGrid(new GridPosition(x, y)),
                SceneAnchorKind.Social, TinyFarmScenes.LocationForScene(square), Facing: facing));
            return id;
        }

        var west = Stop("baskets", 6, 7, ActorFacing.Right);
        var east = Stop("scales", 13, 7, ActorFacing.Left);
        var table = Stop("exhibit", 11, 6, ActorFacing.Down);
        var steps = Stop("bells", 9, 5, ActorFacing.Down);
        var flowers = Stop("flowers", 7, 5, ActorFacing.Right);
        var water = Stop("lanterns", 8, 8, ActorFacing.Right);
        var kettle = Stop("kettle", 4, 5, ActorFacing.Down);
        var feast = Stop("feast", 5, 5, ActorFacing.Down);
        var southern = Stop("south", 11, 9, ActorFacing.Up);
        var eastern = Stop("east", 12, 5, ActorFacing.Left);

        int dawn = TinyFarmEvents.Harvest.Opens;
        const int lunch = TinyFarmFestival.Noon;
        const int dusk = TinyFarmFestival.Dusk;
        int close = TinyFarmEvents.Harvest.Closes;
        var fair = TinyFarmScheduleDay.On(TinyFarmEvents.Harvest);
        windows.Add(new TinyFarmScheduleWindow(TinyFarmIds.Mara, TinyFarmScheduleDay.EachSeason(TinyFarmEvents.Harvest.SeasonDay - 1),
            dawn, dusk, table, 200, "Dress the square for tomorrow"));

        void Shift(ActorId actor, int start, int end, SceneAnchorId station, string duty)
        {
            residents.Add(actor);
            windows.Add(new TinyFarmScheduleWindow(actor, fair, start, end, station, 200, duty));
        }

        Shift(TinyFarmIds.Mara, dawn, dusk, table, "Inspect the exhibits");
        Shift(TinyFarmIds.Mara, dusk, close, flowers, "Tie ribbons to the garlands");
        Shift(TinyFarmIds.Sela, dawn, dusk, east, "Weigh the entries");
        Shift(TinyFarmIds.Sela, dusk, close, table, "Hand out ribbons");
        Shift(TinyFarmFestival.Nell, dawn, lunch, steps, "Teach the ferry call");
        Shift(TinyFarmFestival.Nell, lunch, dusk, water, "Pass the bread");
        Shift(TinyFarmFestival.Nell, dusk, close, steps, "Ring the evening call");
        Shift(TinyFarmFestival.Bram, dawn, lunch, kettle, "Set up the long table");
        Shift(TinyFarmFestival.Bram, lunch, dusk, feast, "Serve the festival meal");
        Shift(TinyFarmFestival.Bram, dusk, close, west, "Pour hot cider");
        Shift(TinyFarmFestival.Ada, dawn, lunch, west, "Hang garlands");
        Shift(TinyFarmFestival.Ada, lunch, dusk, steps, "Cut the first loaf");
        Shift(TinyFarmFestival.Ada, dusk, close, southern, "Keep the lanterns lit");
        Shift(TinyFarmIds.Elias, dawn, lunch, water, "Write down the ferry call");
        Shift(TinyFarmIds.Elias, lunch, dusk, eastern, "Fold paper boats");
        Shift(TinyFarmIds.Elias, dusk, close, water, "Launch the wish lanterns");

        var scenes = new TinyFarmSceneCatalog(village.Scenes.All.Select(scene => scene.Id != square ? scene :
            new SceneDefinition(scene.Id, scene.Name, scene.Width, scene.Height, scene.Objects, scene.Layout,
                scene.Anchors.Concat(stops), scene.Routes)));
        TinyFarmScheduleCatalog.Validate(windows, candidates, residents, scenes);
        var schedules = new TinyFarmScheduleCatalog(windows, candidates, continuousTravel: true);
        return new TinyFarmDefinitions(TinyFarmFestival.Prefix + village.Identity,
            village.Items, village.Crops, scenes, village.SceneContent, schedules, village.ScheduleContent,
            village.ForageNodes, village.CookingRecipes, village.Trees, village.Enemies);
    }
}
