namespace TinyFarm.Core;

/// <summary>Willowmere additions to the opening campaign. Preserve the original route and work anchor IDs.</summary>
internal static class TinyFarmVillage
{
    private sealed record Venue(SceneId Scene, string Name, int DoorX, int DoorY);

    private static readonly Venue[] Venues =
    [
        new(TinyFarmSceneIds.Tavern, "Copper Kettle", 3, 4),
        new(TinyFarmSceneIds.Chapel, "Bell Chapel", 10, 4),
        new(TinyFarmSceneIds.GeneralStore, "Sela's Store", 17, 4),
        new(TinyFarmSceneIds.Mill, "Willow Mill", 16, 11)
    ];

    public static TinyFarmSceneCatalog Connect(IEnumerable<SceneDefinition> opening)
    {
        var scenes = opening.ToDictionary(scene => scene.Id);
        var town = new Plan(scenes[TinyFarmSceneIds.Town]);
        var farm = new Plan(scenes[TinyFarmSceneIds.Farm]);
        farm.Portal("village-lane", 17, 9, town.Id, "town.from-farm", "Willowmere");
        farm.Arrival("farm.from-town", 16, 9, ActorFacing.Left);
        town.Portal("farm-lane", 0, 7, farm.Id, "farm.from-town", "Farm lane");
        town.Arrival("town.from-farm", 1, 7, ActorFacing.Right);
        town.Move("market-stall", 3, 9, 3, 1);
        town.Solid("rose-bed", "Village garden", 3, 12, 4, 1);
        town.RenameExit("town-exit", "Riverwood Approach");
        var woods = new Plan(scenes[TinyFarmSceneIds.Overworld]);
        woods.RenameExit("town-entrance", "Willowmere");

        foreach (Venue venue in Venues)
        {
            int wallX = venue.DoorX - 2;
            int wallY = 0;
            if (venue.Scene == TinyFarmSceneIds.Mill)
            {
                wallX = 15;
                wallY = 9;
            }
            town.Solid(venue.Scene.Value + "-wall", venue.Name, wallX, wallY, 5, venue.DoorY - wallY);
            if (venue.Scene == TinyFarmSceneIds.GeneralStore)
            {
                town.RenameExit("store-entrance", venue.Name);
                town.MoveArrival("town.from-store", venue.DoorX, venue.DoorY + 1, ActorFacing.Down);
                var store = new Plan(scenes[venue.Scene]);
                store.RenameExit("store-exit", "Willowmere");
                store.Move("shelves", 0, 2, 1, 4);
                store.Solid("produce", "Produce shelves", 0, 0, 11, 2);
                // The old prototype counter spends coins on Interact. Keep orders at the chest for V1.
                store.MakeFixture("shop-counter");
                scenes[venue.Scene] = store.Build(venue.Name, width: 11);
                continue;
            }

            string id = venue.Scene.Value;
            string arrival = "town.from-" + id;
            town.Portal(id + "-entrance", venue.DoorX, venue.DoorY, venue.Scene, id + ".door", venue.Name);
            town.Arrival(arrival, venue.DoorX, venue.DoorY + 1, ActorFacing.Down);
            var room = new Plan(new SceneDefinition(venue.Scene, venue.Name, 11, 8, [], [], [], []));
            room.Portal(id + "-exit", 5, 7, town.Id, arrival, "Willowmere");
            room.Arrival(id + ".door", 5, 6, ActorFacing.Up);
            Furnish(room);
            scenes.Add(room.Id, room.Build());
        }

        scenes[farm.Id] = farm.Build();
        scenes[town.Id] = town.Build("Willowmere");
        scenes[woods.Id] = woods.Build();
        return new TinyFarmSceneCatalog(scenes.Values);
    }

    private static void Furnish(Plan room)
    {
        if (room.Id == TinyFarmSceneIds.Mill)
        {
            room.Solid("millstone", "Millstones and gears", 0, 0, 11, 3);
            return;
        }
        bool chapel = room.Id == TinyFarmSceneIds.Chapel;
        room.Solid("back-wall", chapel ? "Altar" : "Bar and hearth", 0, 0, 11, 3);
        int width = chapel ? 1 : 2;
        string seat = chapel ? "Pews" : "Table";
        room.Solid("west-seats", seat, 0, 4, width, 2);
        room.Solid("east-seats", seat, 11 - width, 4, width, 2);
    }

    internal sealed class Plan(SceneDefinition source)
    {
        private readonly List<SceneObjectDefinition> objects = source.Objects.ToList();
        private readonly List<SceneLayoutRow> layout = source.Layout.ToList();
        private readonly List<SceneAnchorDefinition> anchors = source.Anchors.ToList();
        private readonly List<SceneRoute> routes = source.Routes.ToList();

        public SceneId Id => source.Id;

        public void Move(string id, int x, int y, int width, int height)
        {
            int index = layout.FindIndex(row => row.ObjectId.Value == id);
            layout[index] = new SceneLayoutRow(new SceneObjectId(id), x, y, width, height, 0);
        }

        public void Solid(string id, string name, int x, int y, int width, int height) =>
            Landmark(id, name, x, y, width, height, blocksMovement: true);

        public void Landmark(string id, string name, int x, int y, int width, int height, bool blocksMovement)
        {
            var key = new SceneObjectId(id);
            objects.Add(new SceneObjectDefinition(key, SceneObjectKind.Landmark, name, blocksMovement));
            layout.Add(new SceneLayoutRow(key, x, y, width, height, 0));
        }

        public void Arrival(string id, int x, int y, ActorFacing facing)
        {
            anchors.Add(new SceneAnchorDefinition(new SceneAnchorId(id), Id,
                ScenePosition.FromGrid(new GridPosition(x, y)), SceneAnchorKind.Spawn, Facing: facing));
        }

        public void MoveArrival(string id, int x, int y, ActorFacing facing)
        {
            int index = anchors.FindIndex(anchor => anchor.Id.Value == id);
            anchors[index] = anchors[index] with
            {
                Position = ScenePosition.FromGrid(new GridPosition(x, y)),
                Facing = facing
            };
        }

        public void Portal(string id, int x, int y, SceneId target, string arrival, string name)
        {
            var key = new SceneObjectId(id);
            objects.Add(new SceneObjectDefinition(key, SceneObjectKind.Portal, name, false));
            layout.Add(new SceneLayoutRow(key, x, y, 1, 1, 0));
            routes.Add(new SceneRoute(new SceneRouteId(Id.Value + "-" + target.Value),
                Id, key, target, new SceneAnchorId(arrival), name));
        }

        public void MakeFixture(string id)
        {
            int index = objects.FindIndex(item => item.Id.Value == id);
            objects[index] = objects[index] with { Kind = SceneObjectKind.Prop };
        }

        public void RenameExit(string id, string name)
        {
            int index = routes.FindIndex(route => route.TriggerObject.Value == id);
            routes[index] = routes[index] with { InteractionLabel = name };
            int item = objects.FindIndex(obj => obj.Id.Value == id);
            objects[item] = objects[item] with { Label = name };
        }

        public SceneDefinition Build(string? name = null, int? width = null)
        {
            return new SceneDefinition(Id, name ?? source.Name, width ?? source.Width, source.Height,
                objects, layout, anchors, routes);
        }
    }
}
