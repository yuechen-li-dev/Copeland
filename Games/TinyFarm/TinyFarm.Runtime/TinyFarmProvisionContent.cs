using static TinyFarm.Core.TinyFarmProvisioner;

namespace TinyFarm.Core;

public static class TinyFarmProvisionContent
{
    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmGrandContent.Load();
        var items = source.Items.ToList();
        items.Add(new ItemDefinition(Packet, "Soybean seed", 3, 0));
        items.Add(new ItemDefinition(Beans, "Soybean", 0, 5));
        items.Add(new ItemDefinition(TinyFarmGiants.Seed(Soy), "Giant soybean seed", 0, 0));
        items.Add(new ItemDefinition(Skillet, "Bacon and eggs", 0, 18, new TinyFarmFoodEffect(12, 24)));
        items.Add(TinyFarmCircle.Partner(Hilda).Dish);
        foreach (var product in Stock)
        {
            items.Add(new ItemDefinition(product.Product, product.Name, 0, product.Price / 2, product.Food));
        }
        foreach (var feed in Feeds)
        {
            items.Add(new ItemDefinition(feed.Output, feed.Name, 0, feed.Value));
        }

        // Known packets form a contiguous prefix, with imported plates following local seeds.
        var crops = new List<CropDefinition>();
        foreach (var crop in source.Crops)
        {
            if (TinyFarmExchange.Imported(crop.Id))
            {
                var seasons = crop.Seasons!;
                crops.Add(crop with { Seasons = seasons with { ArtRow = seasons.ArtRow + 1 } });
            }
            else
            {
                crops.Add(crop);
            }
        }
        crops.Add(new CropDefinition(Soy, Packet, Beans, 6, 1, 2,
            new CropSeasons(FarmSeason.Summer, FarmSeason.Winter, 6)));

        var recipes = source.CookingRecipes.ToList();
        recipes.Add(new CookingRecipeDefinition(Breakfast, CookingStationKind.Cooking,
            [new(new("bacon"), 1), new(new("egg"), 1)], Skillet, 1, new TinyFarmCraftingRules(0, 3, 20, [], [])));

        var scenes = source.Scenes.All.ToDictionary(scene => scene.Id);
        var town = new TinyFarmVillage.Plan(scenes[TinyFarmSceneIds.Town]);
        town.Solid("cleaver-wall", "The Salt & Cleaver", 7, 10, 3, 2);
        town.Portal("cleaver-entrance", 8, 12, Shop, "cleaver.door", "The Salt & Cleaver");
        town.Arrival("town.from-cleaver", 8, 13, ActorFacing.Down);
        var room = new TinyFarmVillage.Plan(new SceneDefinition(Shop, "The Salt & Cleaver", 11, 8, [], [], [], []));
        room.Solid("cleaver-shelves", "Provision shelves", 0, 0, 11, 3);
        room.Portal("cleaver-exit", 5, 7, town.Id, "town.from-cleaver", "Willowmere");
        room.Arrival("cleaver.door", 5, 6, ActorFacing.Up);
        scenes[town.Id] = town.Build();
        scenes.Add(Shop, room.Build());

        var anchors = new List<SceneAnchorDefinition>();
        var windows = source.Schedules.Windows.ToList();
        var candidates = source.Schedules.Candidates.ToList();
        var counter = Stop("counter", Shop, 5, 3);
        var hearth = Stop("hearth", Shop, 2, 4);
        var flowers = Stop("daisies", town.Id, 5, 11);
        var inn = Stop("supper", TinyFarmSceneIds.Tavern, 8, 5);
        var fair = Stop("fair", town.Id, 6, 8);
        Shift(0, 420, hearth, "Wrap bacon for the first wagon");
        Shift(420, 1080, counter, "Stock the Salt & Cleaver");
        windows.Add(new TinyFarmScheduleWindow("hilda.posy", Hilda, TinyFarmScheduleDay.EveryDay,
            1080, 1140, TinyFarmScheduleRegime.Open, null, 110, "Find flowers or shelter from rain"));
        candidates.Add(new TinyFarmUtilityCandidate("hilda.posy", flowers, "outdoors", .64, .05));
        candidates.Add(new TinyFarmUtilityCandidate("hilda.posy", hearth, "shelter", .39, .05));
        Shift(1140, 1260, inn, "Bring Bram tomorrow's order book");
        Shift(1260, 1440, hearth, "Write home to the uplands");
        windows.Add(new TinyFarmScheduleWindow(Hilda, TinyFarmScheduleDay.On(TinyFarmEvents.Harvest),
            TinyFarmEvents.Harvest.Opens, TinyFarmEvents.Harvest.Closes, fair, 200, "Carve the fair ham"));
        var catalog = new TinyFarmSceneCatalog(scenes.Values.Select(scene =>
            new SceneDefinition(scene.Id, scene.Name, scene.Width, scene.Height, scene.Objects, scene.Layout,
                scene.Anchors.Concat(anchors.Where(anchor => anchor.Scene == scene.Id)), scene.Routes)));
        TinyFarmScheduleCatalog.Validate(windows, candidates, windows.Select(window => window.Actor).ToHashSet(), catalog);
        return new TinyFarmDefinitions(Prefix + source.Identity, items, crops, catalog,
            source.SceneContent, new TinyFarmScheduleCatalog(windows, candidates, continuousTravel: true),
            source.ScheduleContent, source.ForageNodes, recipes, source.Trees, source.Enemies);

        SceneAnchorId Stop(string name, SceneId scene, int x, int y)
        {
            var id = new SceneAnchorId("hilda." + name);
            anchors.Add(new SceneAnchorDefinition(id, scene, ScenePosition.FromGrid(new GridPosition(x, y)),
                SceneAnchorKind.Social, TinyFarmScenes.LocationForScene(scene), Facing: ActorFacing.Down));
            return id;
        }

        void Shift(int start, int end, SceneAnchorId anchor, string duty)
        {
            windows.Add(new TinyFarmScheduleWindow(Hilda, TinyFarmScheduleDay.EveryDay, start, end, anchor, 110, duty));
        }
    }

    public static TinyFarmState Populate(TinyFarmState world, TinyFarmDefinitions definitions)
    {
        var decision = TinyFarmNpcSchedule.Decide(definitions.Schedules, Hilda, world.Minute);
        var stop = definitions.Scenes.GetAnchor(decision.SelectedAnchor);
        var template = TinyFarmAgentTemplate.Character("butcher") with { Control = TinyFarmAgentControl.Schedule };
        var spawn = new TinyFarmAgentSpawn(Hilda, "Hilda", stop.Scene, stop.Position, template, ActorFacing.Down);
        var result = world.DeepCopy();
        if (!result.ShopStock.Any(row => row.Product == Packet))
        {
            result.MutableShopStock.Add(new ShopStock(Packet, 4, 4));
        }
        // Older campaigns could save in the strip now occupied by the shop.
        for (int i = 0; i < result.ActorScenes.Count; i++)
        {
            var actor = result.ActorScenes[i];
            if (actor.Scene == TinyFarmSceneIds.Town && actor.Position.X is >= 7 and <= 9 && actor.Position.Y is 10 or 11)
            {
                var street = new GridPosition(actor.Position.X, 12);
                result.MutableActorScenes[i] = actor with { WorldPosition = ScenePosition.FromGrid(street) };
            }
        }
        return TinyFarmAgentAuthoring.Compile(result, definitions, [spawn]);
    }
}
