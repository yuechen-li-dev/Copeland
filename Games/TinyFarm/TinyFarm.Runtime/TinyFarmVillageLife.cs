namespace TinyFarm.Core;

/// <summary>Willowmere's workday. The F6 farm visits take precedence over ordinary shifts.</summary>
public static class TinyFarmVillageLife
{
    public const string Prefix = TinyFarmFriendships.VillagePrefix;
    public static readonly ActorId Ada = new("ada");
    public static readonly ActorId Bram = new("bram");
    public static readonly ActorId Nell = new("nell");

    public static string? Profile(ActorId actor) => actor.Value switch
    {
        "hilda" => "Butcher. Sends feed up the mountain and pressed daisies home in the order book.",
        "ada" => "Millwright. Rebuilt the wheel from the ribs of a wrecked ferry.",
        "bram" => "Cook. Used to feed a ferry crew of twelve. Still cooks for twelve.",
        "iona" => "Seed keeper. Brought the last seed from the drowned orchard.",
        "corin" => "Shipwright. Once patched the ferry in the middle of a crossing.",
        "nell" => "Bell keeper. Rang the ferry in through fog for forty years.",
        "mara" => "Gardener. Saved the valley's oldest rose in a chipped teacup.",
        "elias" => "River scholar. Keeps a log of every crossing since the last flood.",
        "sela" => "Shopkeeper. Started with a seed box on the ferry landing.",
        _ => null
    };

    public static string Activity(TinyFarmScheduleDecision decision) => decision.SelectedAnchor.Value switch
    {
        "opening.mara-garden" => "Tend the kitchen garden",
        "riverside.elias-bench" => "Record the river level",
        "general-store.counter" => "Look after the shop",
        "ada.spout" => "Check the water pressure",
        "ada.pantry" when decision.Regime == TinyFarmScheduleRegime.Open => "Help in the pantry",
        "bram.menu" => "Chalk up the menu",
        "bram.market" when decision.Regime == TinyFarmScheduleRegime.Open => "Collect roots for stew",
        "bram.bar" when decision.Regime == TinyFarmScheduleRegime.Open => "Set out bowls",
        "bram.oven" when decision.Regime == TinyFarmScheduleRegime.Open => "Stir the stew",
        "nell.fountain" when decision.Regime == TinyFarmScheduleRegime.Open => "Listen by the fountain",
        "nell.wicks" when decision.Regime == TinyFarmScheduleRegime.Open => "Trim the wicks",
        "nell.roses" => "Tend the roses",
        "nell.tea" => "Tell stories over tea",
        "mara.roses" => "Trade cuttings",
        "mara.soup" => "Help with soup",
        "elias.notes" => "Read by the chapel",
        "elias.stories" when decision.Regime == TinyFarmScheduleRegime.Open => "Tell river stories",
        "sela.takings" => "Count the day's takings",
        "sela.supper" => "Share supper",
        _ => decision.Reason
    };

    public static TinyFarmDefinitions Load()
    {
        var source = TinyFarmFairContent.Load();
        var stops = new List<SceneAnchorDefinition>();
        var windows = source.Schedules.Windows.ToList();
        var candidates = source.Schedules.Candidates.ToList();

        SceneAnchorId Stop(string id, SceneId scene, int x, int y, ActorFacing facing = ActorFacing.Down)
        {
            var key = new SceneAnchorId(id);
            stops.Add(new SceneAnchorDefinition(key, scene, ScenePosition.FromGrid(new GridPosition(x, y)),
                SceneAnchorKind.Social, TinyFarmScenes.LocationForScene(scene), Facing: facing));
            return key;
        }

        void Shift(ActorId actor, int start, int end, SceneAnchorId anchor, string reason)
        {
            windows.Add(new TinyFarmScheduleWindow(actor, TinyFarmScheduleDay.EveryDay,
                start, end, anchor, 110, reason));
        }

        void Break(ActorId actor, int start, int end, SceneAnchorId outside, SceneAnchorId shelter, string reason)
        {
            string key = $"{actor.Value}.break.{start}";
            windows.Add(new TinyFarmScheduleWindow(key, actor, TinyFarmScheduleDay.EveryDay, start, end,
                TinyFarmScheduleRegime.Open, null, 110, reason));
            candidates.Add(new TinyFarmUtilityCandidate(key, outside, "outdoors", .64, .05));
            candidates.Add(new TinyFarmUtilityCandidate(key, shelter, "shelter", .39, .05));
        }

        var town = TinyFarmSceneIds.Town;
        var inn = TinyFarmSceneIds.Tavern;
        var chapel = TinyFarmSceneIds.Chapel;
        var mill = TinyFarmSceneIds.Mill;
        var wheel = Stop("ada.gears", mill, 4, 3);
        var flour = Stop("ada.sacks", mill, 8, 4, ActorFacing.Left);
        var handoff = Stop("ada.delivery", town, 6, 8, ActorFacing.Left);
        var pantry = Stop("ada.pantry", inn, 7, 3, ActorFacing.Left);
        var quay = Stop("ada.spout", town, 11, 8, ActorFacing.Left);
        var counter = Stop("bram.bar", inn, 6, 3);
        var fire = Stop("bram.oven", inn, 2, 3, ActorFacing.Right);
        var baskets = Stop("bram.market", town, 4, 10, ActorFacing.Right);
        var board = Stop("bram.menu", town, 4, 5, ActorFacing.Right);
        var bells = Stop("nell.bells", chapel, 6, 3);
        var roses = Stop("nell.roses", town, 5, 11, ActorFacing.Left);
        var candles = Stop("nell.wicks", chapel, 2, 4, ActorFacing.Right);
        var west = Stop("nell.fountain", town, 8, 7, ActorFacing.Right);
        var bridge = Stop("nell.tea", inn, 3, 5, ActorFacing.Right);
        var garden = Stop("mara.roses", town, 4, 11, ActorFacing.Right);
        var soup = Stop("mara.soup", inn, 4, 4, ActorFacing.Down);
        var books = Stop("elias.notes", town, 11, 5, ActorFacing.Left);
        var nook = Stop("elias.stories", inn, 4, 5, ActorFacing.Left);
        var walk = Stop("sela.takings", town, 12, 7, ActorFacing.Left);
        var supper = Stop("sela.supper", inn, 7, 5, ActorFacing.Left);

        // Leave twenty real seconds for a player coming from the garden on day one.
        // Stagger departures so Ada and Bram meet before the first batch of bread.
        Shift(Ada, 0, 466, wheel, "Check the mill gears");
        Shift(Ada, 466, 500, handoff, "Deliver flour to the stall");
        Shift(Ada, 500, 530, pantry, "Bring the fine flour to Bram");
        Shift(Ada, 530, 690, wheel, "Turn the stones");
        Break(Ada, 690, 780, quay, pantry, "Check the water or help in the pantry");
        Shift(Ada, 780, 960, flour, "Fill flour sacks");
        Shift(Ada, 960, 1010, handoff, "Deliver the afternoon batch");
        Shift(Ada, 1010, 1130, wheel, "Brush down the gears");
        Break(Ada, 1130, 1230, quay, pantry, "Check the water or help in the pantry");
        Shift(Ada, 1230, 1440, flour, "Close the mill");

        Shift(Bram, 0, 450, fire, "Warm the bread oven");
        Shift(Bram, 450, 507, baskets, "Choose vegetables for the pot");
        Shift(Bram, 507, 647, fire, "Bake the first batch");
        Break(Bram, 647, 710, board, counter, "Chalk the menu or set out bowls");
        Shift(Bram, 710, 890, counter, "Serve lunch");
        Break(Bram, 890, 953, baskets, fire, "Collect roots or stir the stew");
        Shift(Bram, 953, 1050, fire, "Start the evening stew");
        Shift(Bram, 1050, 1270, counter, "Serve supper");
        Shift(Bram, 1270, 1440, fire, "Bank the fire");

        Shift(Nell, 0, 435, bells, "Ring the morning bell");
        Break(Nell, 435, 511, west, candles, "Meet neighbours or trim the wicks");
        Break(Nell, 511, 605, roses, candles, "Tend the roses or trim the wicks");
        Shift(Nell, 605, 730, bells, "Prepare the noon bells");
        Break(Nell, 730, 855, west, bridge, "Listen to the water or share tea");
        Break(Nell, 855, 1020, roses, bridge, "Prune the roses or share tea");
        Shift(Nell, 1020, 1120, bells, "Ring the evening bell");
        Shift(Nell, 1120, 1210, bridge, "Tell stories over tea");
        Shift(Nell, 1210, 1440, candles, "Snuff the candles");

        // The opening campaign supplies the normal garden, river and shop shifts.
        Break(TinyFarmIds.Mara, 780, 960, garden, soup, "Trade cuttings or help with soup");
        Break(TinyFarmIds.Elias, 785, 1030, books, nook, "Read by the chapel or tell river stories");
        Shift(TinyFarmIds.Elias, 1030, 1200, nook, "Write up the river log");
        Break(TinyFarmIds.Sela, 1080, 1125, walk, supper, "Count the takings or meet for supper");
        Shift(TinyFarmIds.Sela, 1125, 1280, supper, "Share supper at the Copper Kettle");

        // Weekly market mornings run longer. The fair takes the third market's place.
        for (int day = 7; day <= TinyFarmCalendar.SeasonLength; day += 7)
        {
            if (day == TinyFarmFair.ShowDay)
            {
                continue;
            }
            var market = TinyFarmScheduleDay.EachSeason(day);
            windows.Add(new TinyFarmScheduleWindow(Ada, market, 540, 642, handoff, 150, "Sell flour at market"));
            windows.Add(new TinyFarmScheduleWindow(Bram, market, 550, 647, baskets, 150, "Buy the week's roots"));
            windows.Add(new TinyFarmScheduleWindow(Nell, market, 505, 605, west, 150, "Collect market gossip"));
        }

        foreach (var (actor, x, y) in new[] { (Ada, 4, 7), (Bram, 7, 8), (Nell, 9, 8) })
        {
            var stand = Stop(actor.Value + ".fair", TinyFarmSceneIds.Farm, x, y, ActorFacing.Up);
            windows.Add(new TinyFarmScheduleWindow(actor, TinyFarmScheduleDay.EachSeason(TinyFarmFair.ShowDay),
                540, 900, stand, 180, "Admire the giant harvest"));
        }

        var scenes = new TinyFarmSceneCatalog(source.Scenes.All.Select(scene =>
            new SceneDefinition(scene.Id, scene.Name, scene.Width, scene.Height, scene.Objects, scene.Layout,
                scene.Anchors.Concat(stops.Where(stop => stop.Scene == scene.Id)), scene.Routes)));
        TinyFarmScheduleCatalog.Validate(windows, candidates,
            new HashSet<ActorId> { Ada, Bram, Nell, TinyFarmIds.Mara, TinyFarmIds.Sela, TinyFarmIds.Elias }, scenes);
        var schedule = new TinyFarmScheduleCatalog(windows, candidates, continuousTravel: true);
        return new TinyFarmDefinitions(Prefix + source.Identity, source.Items, source.Crops, scenes,
            source.SceneContent, schedule, source.ScheduleContent, source.ForageNodes, source.CookingRecipes,
            source.Trees, source.Enemies);
    }

    public static TinyFarmState Start(TinyFarmDefinitions definitions)
    {
        var world = Populate(TinyFarmFairContent.Start(definitions), definitions);
        TinyFarmWild.Initialise(world);
        return world;
    }

    public static TinyFarmState Populate(TinyFarmState world, TinyFarmDefinitions definitions)
    {
        TinyFarmAgentSpawn Resident(ActorId actor, string name, string role)
        {
            var decision = TinyFarmNpcSchedule.Decide(definitions.Schedules, actor, world.Minute);
            var stop = definitions.Scenes.GetAnchor(decision.SelectedAnchor);
            var template = TinyFarmAgentTemplate.Character(role) with { Control = TinyFarmAgentControl.Schedule };
            return new TinyFarmAgentSpawn(actor, name, stop.Scene, stop.Position, template, stop.Facing ?? ActorFacing.Down);
        }

        var residents = new List<TinyFarmAgentSpawn>
        {
            Resident(Ada, "Ada", "millwright"),
            Resident(Bram, "Bram", "cook"),
            Resident(Nell, "Nell", "bell-keeper")
        };
        if (TinyFarmProvisioner.Enabled(world))
        {
            residents.Add(Resident(TinyFarmProvisioner.Hilda, "Hilda", "butcher"));
        }
        return TinyFarmAgentAuthoring.Compile(world, definitions, residents);
    }
}
