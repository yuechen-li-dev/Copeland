namespace TinyFarm.Core;

public static class TinyFarmWildContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmShowContent.Load();
        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var river = new TinyFarmVillage.Plan(scenes[TinyFarmSceneIds.Riverside]);
        var glade = new TinyFarmVillage.Plan(new SceneDefinition(TinyFarmWild.Glade, "Bramble Glade",
            16, 10, [], [], [], []));
        river.Portal("bramble-path", 4, 2, glade.Id, "glade.south", "Walk to Bramble Glade");
        river.Arrival("river.from-glade", 4, 3, ActorFacing.Down);
        glade.Portal("glade-exit", 8, 9, river.Id, "river.from-glade", "Return to Riverside");
        glade.Arrival("glade.south", 8, 8, ActorFacing.Up);
        glade.Portal("oak-trail", 8, 1, TinyFarmWoodland.Wood, "wood.entry", "Walk to Whisper Wood");
        glade.Arrival("glade.north", 8, 2, ActorFacing.Down);
        glade.Landmark("rowan", "Rowan the naturalist", TinyFarmNaturalist.Camp.X, TinyFarmNaturalist.Camp.Y,
            1, 1, blocksMovement: false);
        glade.Solid("glade-west", "Bramble hedge", 0, 0, 2, 10);
        glade.Solid("glade-east", "Hazel thicket", 14, 0, 2, 10);
        glade.Solid("glade-north", "Canopy", 2, 0, 12, 1);
        glade.Solid("glade-sw", "Briars", 2, 9, 5, 1);
        glade.Solid("glade-se", "Briars", 9, 9, 5, 1);
        scenes[river.Id] = river.Build();
        scenes.Add(glade.Id, glade.Build());

        // The south path leads back the way the player came. Never bypass the pasture gate.
        var wood = scenes[TinyFarmWoodland.Wood];
        var back = new SceneRoute(new("wood-glade"), wood.Id, new("wood-exit"), glade.Id,
            new("glade.north"), "Return to Bramble Glade");
        scenes[wood.Id] = new SceneDefinition(wood.Id, wood.Name, wood.Width, wood.Height,
            wood.Objects.Select(o => o.Id == back.TriggerObject ? o with { Label = "South path" } : o).ToArray(),
            wood.Layout, wood.Anchors, [.. wood.Routes, back]);

        foreach (var group in TinyFarmWild.Patches.GroupBy(p => p.Node.Scene))
        {
            var scene = scenes[group.Key];
            var objects = scene.Objects.ToList();
            var layout = scene.Layout.ToList();
            foreach (var patch in group)
            {
                var key = new SceneObjectId(patch.Node.Id.Value);
                var tile = patch.Node.Position.Tile;
                objects.Add(new SceneObjectDefinition(key, SceneObjectKind.Forage, patch.Item.Name, false, key.Value));
                layout.Add(new SceneLayoutRow(key, tile.X, tile.Y, 1, 1, 0));
            }
            scenes[group.Key] = new SceneDefinition(scene.Id, scene.Name, scene.Width, scene.Height,
                objects, layout, scene.Anchors, scene.Routes);
        }
        return new TinyFarmDefinitions(TinyFarmWild.Prefix + source.Identity,
            source.Items.Concat(TinyFarmWild.Patches.Select(p => p.Item)), source.Crops,
            new TinyFarmSceneCatalog(scenes.Values), source.SceneContent, source.Schedules, source.ScheduleContent,
            source.ForageNodes.Concat(TinyFarmWild.Patches.Select(p => p.Node)),
            source.CookingRecipes, source.Trees, source.Enemies)
        {
            ChooseBarnGoal = source.ChooseBarnGoal,
            ChooseWoolGoal = source.ChooseWoolGoal,
            Contests = source.Contests
        };
    }

    public static void Populate(TinyFarmState world)
    {
        foreach (var patch in TinyFarmWild.Patches)
        {
            world.MutableForageNodes.Add(new ForageNodeState(patch.Node.Id, ForageNodeAvailability.Available));
        }
        world.MutableForageNodes.Sort((left, right) => StringComparer.Ordinal.Compare(left.Id.Value, right.Id.Value));
    }
}
