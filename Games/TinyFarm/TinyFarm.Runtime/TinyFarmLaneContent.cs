namespace TinyFarm.Core;

/// <summary>Extend the square eastward without changing any existing tile, arrival or route.</summary>
public static class TinyFarmLaneContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmFestivalContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var town = new TinyFarmVillage.Plan(scenes[TinyFarmSceneIds.Town]);
        var windows = source.Schedules.Windows.ToList();
        var candidates = source.Schedules.Candidates.ToList();
        var anchors = new List<SceneAnchorDefinition>();

        foreach (var house in TinyFarmLane.Houses)
        {
            bool orchard = house == TinyFarmLane.Orchard;
            int x = orchard ? 24 : 31;
            string key = house.Resident.Value;
            town.Solid(key + "-house", house.Title, x - 2, 0, 5, 5);
            town.Portal(key + "-entrance", x, 5, house.Home, key + ".door", house.Title);
            town.Arrival("town.from-" + key, x, 6, ActorFacing.Down);
            town.Solid(key + "-yard", "Community plot", x - 1, 9, 3, 1);
            var room = new TinyFarmVillage.Plan(new SceneDefinition(house.Home, house.Title, 11, 8, [], [], [], []));
            room.Portal(key + "-exit", 5, 7, town.Id, "town.from-" + key, "East Lane");
            room.Arrival(key + ".door", 5, 6, ActorFacing.Up);
            room.Solid(key + "-shelves", "Cottage furnishings", 0, 0, 11, 3);
            room.Solid(key + "-bed", "Bed", 0, 3, 2, 2);
            scenes.Add(house.Home, room.Build());

            SceneAnchorId Stop(string name, SceneId scene, int column, int row, ActorFacing facing)
            {
                var id = new SceneAnchorId(key + "." + name);
                anchors.Add(new SceneAnchorDefinition(id, scene, ScenePosition.FromGrid(new GridPosition(column, row)),
                    SceneAnchorKind.Social, TinyFarmScenes.LocationForScene(scene), Facing: facing));
                return id;
            }

            var home = Stop("home", house.Home, 4, 4, ActorFacing.Down);
            var work = Stop("work", town.Id, x - 2, 7, ActorFacing.Down);
            var errand = orchard
                ? Stop("visit", TinyFarmSceneIds.GeneralStore, 3, 4, ActorFacing.Right)
                : Stop("visit", TinyFarmSceneIds.Mill, 6, 5, ActorFacing.Up);
            var rest = orchard
                ? Stop("rest", town.Id, 6, 11, ActorFacing.Down)
                : Stop("rest", town.Id, 14, 10, ActorFacing.Right);
            var fair = Stop("fair", town.Id, orchard ? 7 : 13, orchard ? 6 : 9, ActorFacing.Down);

            void Shift(int start, int end, SceneAnchorId anchor, string reason)
            {
                windows.Add(new TinyFarmScheduleWindow(house.Resident, TinyFarmScheduleDay.EveryDay,
                    start, end, anchor, 110, reason));
            }
            Shift(0, 480, home, "Start the day at home");
            Shift(480, 720, work, orchard ? "Sort seed packets" : "Finish the joinery");
            Shift(720, 900, errand, orchard ? "Compare seed stock with Sela" : "Test the gears with Ada");
            string breakId = key + ".afternoon";
            windows.Add(new TinyFarmScheduleWindow(breakId, house.Resident, TinyFarmScheduleDay.EveryDay,
                900, 1020, TinyFarmScheduleRegime.Open, null, 110, "Walk outside or shelter indoors"));
            candidates.Add(new TinyFarmUtilityCandidate(breakId, rest, "outdoors", .64, .05));
            candidates.Add(new TinyFarmUtilityCandidate(breakId, home, "shelter", .39, .05));
            Shift(1020, 1140, work, "Close up the yard");
            Shift(1140, 1440, home, "Settle in for the night");
            windows.Add(new TinyFarmScheduleWindow(house.Resident, TinyFarmScheduleDay.On(TinyFarmEvents.Harvest),
                TinyFarmEvents.Harvest.Opens, TinyFarmEvents.Harvest.Closes, fair, 200, orchard ? "Dress the stand" : "Trim the boats"));
        }

        scenes[town.Id] = town.Build(width: 35);
        var catalog = new TinyFarmSceneCatalog(scenes.Values.Select(scene =>
            new SceneDefinition(scene.Id, scene.Name, scene.Width, scene.Height, scene.Objects, scene.Layout,
                scene.Anchors.Concat(anchors.Where(anchor => anchor.Scene == scene.Id)), scene.Routes)));
        TinyFarmScheduleCatalog.Validate(windows, candidates, windows.Select(window => window.Actor).ToHashSet(), catalog);
        return new TinyFarmDefinitions(TinyFarmLane.Prefix + source.Identity, source.Items, source.Crops, catalog,
            source.SceneContent, new TinyFarmScheduleCatalog(windows, candidates, continuousTravel: true),
            source.ScheduleContent, source.ForageNodes, source.CookingRecipes, source.Trees, source.Enemies);
    }
}
