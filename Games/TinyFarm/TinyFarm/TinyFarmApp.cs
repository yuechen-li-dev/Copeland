using Aurelian.Audio;
using Aurelian.Composition;
using Aurelian.Games;
using Aurelian.Profile.Graphics;
using Aurelian.Rendering.Contracts.Shaders;
using Copeland.Profile;
using System.Numerics;
using Copeland.TS.Profiles;
using InputMan.Core;
using Machina.Runtime.Input;
using TinyFarm.Core;
using TinyFarm.InputMan;
using TinyFarm.Native;
using TinyFarm.Runtime;
using Controls = TinyFarm.InputMan.GameControls;

namespace TinyFarm;

/// <summary>
/// TinyFarm: The Sleeping Spring on the Aurelian game shell. The shell supplies the window, title, pause, settings,
/// rebinding, saves and playtesting. This class adapts TinyFarm's existing simulation host, dialogue, menus and
/// presentation: input becomes TinyFarm's InputMan frames, the world and HUD draw as two native layers, and the world
/// state is saved as TinyFarm's semantic snapshot.
/// </summary>
public sealed class TinyFarmApp : IGame
{
    private readonly TinyFarmGame game;
    private readonly TinyFarmSemanticSaveSnapshot initial;
    private readonly TinyFarmNativeUi ui;
    private readonly string assetDirectory;
    private GameContext? context;
    private NativeGameGraphics? graphics;
    private TinyFarmWorldPresenter? world;
    private TinyFarmNativeOverlay? overlay;
    private TinyFarmPortrait? portrait;
    private TinyFarmFrame frame;
    private TinyFarmPresentationLayout layout = new(1920, 1080);
    private Vector2 lastPointer = new(-1, -1);
    internal WillowmereMusic? Music { get; private set; }
    private readonly bool firstFerry;
    private FirstFerry? score;
    private readonly TinyFarmAutopilot autopilot;
    private long uiSounds;
    private readonly TinyFarmTerrainMode terrain;

    /// <param name="legacySaveDirectory">Where the pre-shell build kept its saves (default %LOCALAPPDATA%\TinyFarm\saves).</param>
    public TinyFarmApp(string? assetDirectory = null, string? legacySaveDirectory = null,
        TinyFarmTerrainMode terrain = TinyFarmTerrainMode.Multiscale, bool firstFerry = false)
    {
        if (!Enum.IsDefined(terrain))
        {
            throw new ArgumentOutOfRangeException(nameof(terrain));
        }
        this.terrain = terrain;
        this.firstFerry = firstFerry;
        this.assetDirectory = assetDirectory ?? Path.Combine(AppContext.BaseDirectory, "Assets");
        // The full game: the opening, the stove, the shipping chest and supper with Mara.
        game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village)
        {
            CheckpointHost = RequestCheckpoint,
        };
        game.Presentation.HostMenus = true;
        initial = game.Persistence.CaptureSnapshot();
        ui = new TinyFarmNativeUi(game);
        autopilot = new TinyFarmAutopilot(game);
        frame = TinyFarmFrameProjector.Project(game.State, game.Definitions);
        // The identity stays the same across chapters. When a chapter changes the definitions, raise Version and add a
        // migration that runs TinyFarmChapterUpgrade, so saves from the previous chapter keep loading.
        string legacy = legacySaveDirectory ?? TinyFarmLegacySaves.DefaultDirectory;
        Saves = new GameSaveSchema<TinyFarmSemanticSaveSnapshot>(TinyFarmDeliverancePersistence.SnapshotJson,
            "tinyfarm.sleeping-spring",
            game.Persistence.CaptureSnapshot,
            game.Persistence.Validate,
            Restore)
        {
            Version = 40,
            Migrations =
            [
                new GameSaveMigration(1, node => TinyFarmChapterUpgrade.AddCalendar(node, TinyFarmCalendarContent.Load())),
                new GameSaveMigration(2, node => TinyFarmChapterUpgrade.AddEconomy(node, TinyFarmEconomyContent.Load())),
                new GameSaveMigration(3, node => TinyFarmChapterUpgrade.AddFields(node, TinyFarmFieldContent.Load())),
                new GameSaveMigration(4, node => TinyFarmChapterUpgrade.AddGiants(node, TinyFarmGiantContent.Load())),
                new GameSaveMigration(5, node => TinyFarmChapterUpgrade.AddFair(node, TinyFarmFairContent.Load())),
                new GameSaveMigration(6, node => TinyFarmChapterUpgrade.AddResidents(node, TinyFarmVillageLife.Load())),
                new GameSaveMigration(7, node => TinyFarmChapterUpgrade.AddCommerce(node, TinyFarmCommerceContent.Load())),
                new GameSaveMigration(8, node => TinyFarmChapterUpgrade.AddFestival(node, TinyFarmFestivalContent.Load())),
                new GameSaveMigration(9, node => TinyFarmChapterUpgrade.AddLane(node, TinyFarmLaneContent.Load())),
                new GameSaveMigration(10, node => TinyFarmChapterUpgrade.AddFerry(node, TinyFarmFerryContent.Load())),
                new GameSaveMigration(11, node => TinyFarmChapterUpgrade.AddExchange(node, TinyFarmExchangeContent.Load())),
                new GameSaveMigration(12, node => TinyFarmChapterUpgrade.AddKitchen(node, TinyFarmKitchenContent.Load())),
                new GameSaveMigration(13, node => TinyFarmChapterUpgrade.AddTable(node, TinyFarmTableContent.Load())),
                new GameSaveMigration(14, node => TinyFarmChapterUpgrade.AddGold(node, TinyFarmGoldContent.Load())),
                new GameSaveMigration(15, node => TinyFarmChapterUpgrade.AddHarbour(node, TinyFarmHarbourContent.Load())),
                new GameSaveMigration(16, node => TinyFarmChapterUpgrade.AddGlass(node, TinyFarmGlassContent.Load())),
                new GameSaveMigration(17, node => TinyFarmChapterUpgrade.AddFeast(node, TinyFarmFeastContent.Load())),
                new GameSaveMigration(18, node => TinyFarmChapterUpgrade.AddCellar(node, TinyFarmCellarContent.Load())),
                new GameSaveMigration(19, node => TinyFarmChapterUpgrade.AddCultures(node, TinyFarmCulturesContent.Load())),
                new GameSaveMigration(20, node => TinyFarmChapterUpgrade.AddBrewing(node, TinyFarmBrewingContent.Load())),
                new GameSaveMigration(21, node => TinyFarmChapterUpgrade.AddVine(node, TinyFarmVineContent.Load())),
                new GameSaveMigration(22, node => TinyFarmChapterUpgrade.AddVault(node, TinyFarmVaultContent.Load())),
                new GameSaveMigration(23, node => TinyFarmChapterUpgrade.AddMaster(node, TinyFarmMasterContent.Load())),
                new GameSaveMigration(24, node => TinyFarmChapterUpgrade.AddCircle(node, TinyFarmCircleContent.Load())),
                new GameSaveMigration(25, node => TinyFarmChapterUpgrade.AddGrand(node, TinyFarmGrandContent.Load())),
                new GameSaveMigration(26, node => TinyFarmChapterUpgrade.AddProvisioner(node, TinyFarmProvisionContent.Load())),
                new GameSaveMigration(27, node => TinyFarmChapterUpgrade.AddBreakfast(node, TinyFarmBreakfastContent.Load())),
                new GameSaveMigration(28, node => TinyFarmChapterUpgrade.AddPasture(node, TinyFarmPastureContent.Load())),
                new GameSaveMigration(29, node => TinyFarmChapterUpgrade.AddBarn(node, TinyFarmBarnContent.Load())),
                new GameSaveMigration(30, node => TinyFarmChapterUpgrade.AddGrazing(node, TinyFarmBarnContent.WithPaddocks())),
                new GameSaveMigration(31, node => TinyFarmChapterUpgrade.AddDairy(node, TinyFarmBarnContent.WithDairy())),
                new GameSaveMigration(32, node => TinyFarmChapterUpgrade.AddWool(node, TinyFarmWoolContent.BeforeWoodland())),
                new GameSaveMigration(33, node => TinyFarmChapterUpgrade.AddWoodland(node, TinyFarmWoolContent.Load())),
                new GameSaveMigration(34, node => TinyFarmChapterUpgrade.AddGuild(node, TinyFarmGuildContent.Load())),
                new GameSaveMigration(35, node => TinyFarmChapterUpgrade.AddNursery(node, TinyFarmNurseryContent.Load())),
                new GameSaveMigration(36, node => TinyFarmChapterUpgrade.AddShow(node, TinyFarmShowContent.Load())),
                new GameSaveMigration(37, node => TinyFarmChapterUpgrade.AddWild(node, game.Definitions)),
                new GameSaveMigration(38, TinyFarmChapterUpgrade.AddRain),
                new GameSaveMigration(39, TinyFarmChapterUpgrade.AddGuide)
            ],
            Legacy = () => TinyFarmLegacySaves.Import(legacy, game.Definitions),
        };
    }

    public GameManifest Manifest { get; } = new("tinyfarm", "TINYFARM", TinyFarmShellInput.Layout)
    {
        Tagline = "THE SLEEPING SPRING",
        ControlsHint = "WASD MOVE   E / RIGHT CLICK USE   K / LEFT CLICK TOOL   J SWORD   SPACE DODGE   I POCKETS",
        DefaultDisplay = new GameDisplaySettings(1920, 1080),
    };

    public GameSaveSchema Saves { get; }

    /// <summary>TinyFarm's game logic, for tests and inspection.</summary>
    public TinyFarmGame Game => game;

    public IReadOnlyCollection<string> InputContexts
    {
        get
        {
            if (game.NamingAnimal || game.IsAgentMenu && game.Menus.SearchFocused)
            {
                return [TinyFarmShellInput.Text];
            }
            if (game.Dialogue.IsActive)
            {
                return [TinyFarmShellInput.Dialogue];
            }
            if (game.CapturesGameplay)
            {
                return [TinyFarmShellInput.Menu];
            }
            return [GameInputContext.Play];
        }
    }

    public void Start(GameContext context)
    {
        this.context = context;
        TinyFarmAudio.Register(context.AudioResources);
        if (firstFerry)
        {
            score = new FirstFerry(context.AudioResources, context.Audio, assetDirectory);
        }
        else
        {
            Music = new WillowmereMusic(context.Audio, VillageSound.Observe(game.State, title: true));
        }
    }

    public void NewGame()
    {
        Restore(initial);
        game.ShowOpeningStatus();
    }

    public void OnFrame(GameFrame frame)
    {
        // Behind the shell's title menu, show TinyFarm's title painting rather than the last frame of play.
        if (frame.Screen == "title" && game.Screen != TinyFarmScreen.Title)
        {
            game.ShowTitle();
        }
        if (score is not null)
        {
            score.Visit(game.State.CurrentScene ?? TinyFarmSceneIds.Farm);
        }
        else
        {
            ActorId? speaker = game.Dialogue.IsActive ? game.Dialogue.SpeakingActor : null;
            if (game.Screen == TinyFarmScreen.Friends)
            {
                speaker = game.Story.Speaker;
            }
            Music?.Visit(VillageSound.Observe(game.State, game.Screen == TinyFarmScreen.Title, speaker));
        }
    }

    public void FixedUpdate(GameTick tick)
    {
        // The cursor and typing act on TinyFarm's screens directly; keys become TinyFarm's InputMan frame.
        ApplyPointer(tick.Input.Pointer);
        ApplyTyping(tick.Input.Typing);
        ClickToGo(tick.Input.Pointer);
        bool moving = tick.Input.Axis("move.left", "move.right") != 0 || tick.Input.Axis("move.down", "move.up") != 0
            || tick.Input.LeftStick != Vector2.Zero;
        (int X, int Y)? steer = autopilot.Steer(moving);
        Vector2? walk = steer is { } direction ? new Vector2(direction.X, direction.Y) : null;
        bool pickedSeed = TryPickSeed(tick.Input.Pointer);
        var input = TinyFarmShellInput.Frame(tick.Input, tick.Index, tick.Seconds, WheelHotbar(tick.Input.Pointer), walk, pickedSeed);
        string? dialogueBefore = game.Dialogue.Presentation?.OperationId;
        TinyFarmScreen screenBefore = game.Screen;
        int feedbackEpoch = game.FeedbackEpoch;
        game.Handle(input);
        // A restore inside Handle starts a new feedback epoch; that tick's input belongs to the old world.
        if (feedbackEpoch == game.FeedbackEpoch)
        {
            game.Advance(TimeSpan.FromSeconds(tick.Seconds), input, focused: true);
        }
        if (dialogueBefore != game.Dialogue.Presentation?.OperationId || screenBefore != game.Screen)
        {
            context?.PlaySound(TinyFarmAudio.Confirm.Value, 0.3f, AudioBusId.UI);
            uiSounds++;
        }
        while (game.PendingAudio.TryDequeue(out AudioCue? cue))
        {
            context?.Audio.Play(cue);
        }
    }

    public GameView? View(GameViewRequest request)
    {
        Resize(request.Width, request.Height);
        frame = TinyFarmFrameProjector.Project(game.State, game.Definitions);
        // 2D: the world and HUD are native layers.
        return null;
    }

    /// <summary>
    /// "walk STAGE" walks through the chapter or approaches a target for a scripted key press.
    /// Movement and interactions use the ordinary resolver.
    /// </summary>
    public bool Command(string command)
    {
        string[] words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        // Lighting studies use the same clock, dawn and bed checks as free play.
        if (words.Length == 2 && int.TryParse(words[1], out int count))
        {
            if (words[0] == "rest" && count is > 0 and <= TinyFarmCalendar.SeasonLength)
            {
                for (int i = 0; i < count; i++)
                {
                    if (game.Execute(new SleepIntent()).Results[0].Status != IntentResultStatus.Accepted)
                    {
                        return false;
                    }
                }
                return true;
            }
            if (words[0] == "minutes" && count is > 0 and <= 960)
            {
                while (count > 0)
                {
                    int step = Math.Min(count, 240);
                    if (game.Execute(new WaitIntent(step)).Results[0].Status != IntentResultStatus.Accepted)
                    {
                        return false;
                    }
                    count -= step;
                }
                return true;
            }
        }
        if (words.Length == 2 && words[0] == "approach")
        {
            var scene = game.Definitions.Scenes.Get(game.State.ActorScene(TinyFarmIds.Player).Scene);
            var target = scene.Objects.FirstOrDefault(item => item.Id.Value == words[1]);
            if (target is null)
            {
                throw new InvalidOperationException($"No object '{words[1]}' in {scene.Name}.");
            }
            new TinyFarmWalkthrough(game).ApproachObject(target.Kind, words[1]);
            frame = TinyFarmFrameProjector.Project(game.State, game.Definitions);
            return true;
        }
        if (words.Length != 2 || words[0] != "walk")
        {
            return false;
        }
        var walkthrough = new TinyFarmWalkthrough(game);
        switch (words[1])
        {
            case "ice-0":
            case "ice-1":
            case "ice-2":
                int desk = words[1][^1] - '0';
                walkthrough.Walk(new GridPosition(TinyFarmCellar.Column(desk), TinyFarmCellar.Row - 1));
                break;
            case "vault-0":
            case "vault-1":
            case "vault-2":
            case "vault-3":
            case "vault-4":
                int station = words[1][^1] - '0';
                walkthrough.Walk(new GridPosition(TinyFarmVault.Column(station), TinyFarmVault.Row - 1));
                break;
            case "fruit-press":
                walkthrough.Walk(new GridPosition(2, 5));
                break;
            case "tree-0":
            case "tree-1":
            case "tree-2":
                int tree = words[1][^1] - '0';
                walkthrough.Walk(new GridPosition(TinyFarmVine.Column(tree), TinyFarmVine.Row - 1));
                break;
            case "vat-0":
            case "vat-1":
            case "vat-2":
            case "crock-0":
            case "crock-1":
            case "crock-2":
                int vessel = words[1][^1] - '0';
                walkthrough.Walk(new GridPosition(TinyFarmCellar.Column(vessel), TinyFarmCellar.Row - 1));
                break;
            case "pier":
                walkthrough.Walk(new GridPosition(8, 7));
                break;
            case "tree":
                walkthrough.ApproachObject(SceneObjectKind.Tree, TinyFarmIds.FarmTree.Value);
                break;
            case "lane":
                walkthrough.Walk(new GridPosition(20, 7));
                walkthrough.Walk(new GridPosition(27, 7));
                break;
            case "square":
                walkthrough.Walk(new GridPosition(7, 7));
                walkthrough.Walk(new GridPosition(8, 6));
                break;
            case "elias":
            case "hilda":
            case "iona":
            case "corin":
            case "ada":
            case "bram":
            case "nell":
                walkthrough.Approach(game.State.ActorScene(new ActorId(words[1])).WorldPosition);
                break;
            case "shopkeeper":
                walkthrough.Approach(game.State.ActorScene(TinyFarmIds.Sela).WorldPosition);
                break;
            case "mill-lane":
                walkthrough.Walk(new GridPosition(13, 6));
                walkthrough.Walk(new GridPosition(13, 12));
                break;
            case "conservatory":
                walkthrough.Walk(new GridPosition(12, 7));
                walkthrough.Walk(new GridPosition(12, 5));
                break;
            case "garden":
                if (game.AtGlassDoor)
                {
                    walkthrough.Walk(new GridPosition(12, 7));
                }
                walkthrough.Walk(new GridPosition(8, 7));
                break;
            case "woodland":
                walkthrough.Portal("farm-exit");
                break;
            case "bridge":
                walkthrough.Walk(new GridPosition(13, 8));
                break;
            case "entrance":
                walkthrough.Walk(new GridPosition(16, 8));
                walkthrough.Walk(new GridPosition(19, 4));
                break;
            case "cave":
                walkthrough.Portal("dungeon-entrance");
                break;
            case "slime":
                walkthrough.Approach(game.State.Slice!.SlimePosition);
                break;
            case "leave-burrow":
                walkthrough.LeaveBurrow();
                break;
            case "burrow":
                game.Start();
                walkthrough.TalkToMara();
                walkthrough.FinishDialogue();
                walkthrough.ClearOldBurrow();
                break;
            case "request":
                walkthrough.TalkToMara();
                walkthrough.FinishDialogue();
                break;
            case "riverside":
                walkthrough.PlantForTomorrow();
                walkthrough.GoToRiverside();
                break;
            case "gather":
                walkthrough.GatherAndReturnHome();
                break;
            case "cook":
                walkthrough.CookAtHome();
                break;
            case "mara":
                walkthrough.TalkToMara();
                break;
            case "finish":
                walkthrough.FinishDialogue();
                break;
            case "chest":
                walkthrough.Approach(game.State.ActorScene(TinyFarmIds.ShippingChest).WorldPosition);
                break;
            case "plot-1":
            case "plot-2":
                walkthrough.ApproachObject(SceneObjectKind.Plot, words[1]);
                break;
            case "salt":
                walkthrough.Approach(game.Definitions.ForageNode(TinyFarmCraftingContent.SaltOutcrop).Position);
                break;
            case "meadow":
                walkthrough.Approach(ScenePosition.FromGrid(new GridPosition(8, 8)), fromSide: true);
                break;
            case "bed":
            case "stove":
                if (game.State.CurrentScene == TinyFarmSceneIds.Farm)
                {
                    walkthrough.Portal("residence-entrance");
                }
                if (words[1] == "bed")
                {
                    walkthrough.ApproachObject(SceneObjectKind.Bed, "player-bed");
                }
                else
                {
                    walkthrough.ApproachObject(SceneObjectKind.CookingStation);
                }
                break;
            case "outside":
                walkthrough.Portal("residence-exit");
                break;
            case "mushrooms":
                walkthrough.GoToRiverside();
                walkthrough.GatherMushroomsAndReturnHome();
                break;
            default:
                return false;
        }
        frame = TinyFarmFrameProjector.Project(game.State, game.Definitions);
        return true;
    }

    public (double X, double Y)? ActionPoint(string action, GameViewRequest surface)
    {
        if (!game.IsModalMenu || !ui.TryActionCenter(frame, action, out PointerPoint point))
        {
            return null;
        }
        var target = layout with { Width = surface.Width, Height = surface.Height };
        double x = target.UiLeft + point.X * target.UiScale;
        double y = target.UiTop + point.Y * target.UiScale;
        return (x / surface.Width, y / surface.Height);
    }

    public void Observe(GameFacts facts)
    {
        TinyFarmState state = game.State;
        facts.Set("tinyfarm.screen", game.Screen.ToString().ToLowerInvariant());
        facts.Set("tinyfarm.scene", state.ActorScene(TinyFarmIds.Player).Scene.Value);
        facts.Set("tinyfarm.terrain", terrain.ToString().ToLowerInvariant());
        facts.Set("tinyfarm.minute", state.Minute);
        if (Music?.Player is { } player)
        {
            facts.Set("tinyfarm.music", player.Current.Movement.Score.Title);
            facts.Set("tinyfarm.arrangement", player.Current.Name);
            facts.Set("tinyfarm.music-bar", player.Bar);
            facts.Set("tinyfarm.motif", Music.PlayingCompany.First.Description);
            facts.Set("tinyfarm.motif-other", Music.PlayingCompany.Second.Description);
            facts.Set("tinyfarm.music-next", player.Pending?.Name ?? "none");
        }
        facts.Set("tinyfarm.friend", game.Story.Speaker.Value);
        facts.Set("tinyfarm.gift", game.Gift?.Value ?? "none");
        var grand = TinyFarmGrand.Progress(state);
        facts.Set("tinyfarm.grand.cups", grand.Ribbons);
        facts.Set("tinyfarm.grand.toasts", grand.Toasts);
        facts.Set("tinyfarm.grand.paid", grand.Delivered);
        facts.Set("tinyfarm.grand.sent", grand.Order?.Sent ?? 0);
        facts.Set("tinyfarm.grand.route", grand.Order?.Route.ToString() ?? "none");
        facts.Set("tinyfarm.grand.coins", grand.Album.FirstOrDefault()?.Coins ?? 0);
        if (game.Screen == TinyFarmScreen.Cellar && game.BookPage == CellarPage.Grand)
        {
            facts.Set("tinyfarm.grand.tab", game.GrandTab.ToString());
            facts.Set("tinyfarm.grand.guest", game.ToastGuest?.Value ?? "none");
            facts.Set("tinyfarm.grand.sample", game.GrandSelection?.Sample.Product.Value ?? "none");
            facts.Set("tinyfarm.grand.lot", game.GrandSelection?.Sample.Lot ?? 0);
            if (game.GrandSelection is { } entry)
            {
                facts.Set("tinyfarm.grand.score", TinyFarmGrand.Score(entry, game.Keepsake?.Day ?? TinyFarmFair.NextShow(state)));
            }
        }
        var nursery = TinyFarmNursery.Book(state);
        facts.Set("tinyfarm.family.retired", nursery.Retired.Count);
        facts.Set("tinyfarm.family.mate", nursery.Pending?.Mate.ToString() ?? "none");
        facts.Set("tinyfarm.family.last", nursery.Retired.LastOrDefault()?.Animal.Name ?? "none");
        foreach (var resident in TinyFarmNursery.Residents(state))
        {
            var line = TinyFarmNursery.Line(state, resident.Home);
            string family = "tinyfarm.family." + resident.Home.ToString().ToLowerInvariant();
            facts.Set(family + ".gen", line.Generation);
            facts.Set(family + ".coat", line.Coat.ToString());
            facts.Set(family + ".temper", resident.Temper.ToString());
            facts.Set(family + ".name", resident.Name);
            facts.Set(family + ".trust", resident.Trust);
            facts.Set(family + ".output", resident.Output);
            facts.Set(family + ".fed", resident.Fed);
        }
        var guild = TinyFarmGuild.Progress(state);
        facts.Set("tinyfarm.guild.trap", guild.Trapped);
        facts.Set("tinyfarm.guild.caught", guild.Caught);
        facts.Set("tinyfarm.guild.sample", guild.SampleWaiting);
        facts.Set("tinyfarm.guild.slain", guild.Slain);
        facts.Set("tinyfarm.guild.sales", guild.Sales);
        facts.Set("tinyfarm.guild.assayed", guild.Identified);
        facts.Set("tinyfarm.guild.dressed", guild.Dressed);
        facts.Set("tinyfarm.guild.trips", guild.Trips);
        facts.Set("tinyfarm.guild.alder", guild.Alder);
        facts.Set("tinyfarm.guild.oak", guild.Oak);
        facts.Set("tinyfarm.guild.guard", guild.Guard);
        facts.Set("tinyfarm.guild.hp", state.Slice?.Health ?? 0);
        foreach (var item in TinyFarmGuild.Items)
        {
            facts.Set("tinyfarm.guild." + item.Id.Value, state.ProductCount(TinyFarmIds.Player, item.Id));
        }
        if (TinyFarmWild.Enabled(state))
        {
            facts.Set("tinyfarm.wild.route", TinyFarmWild.OnFoot(state) ? "walk" : "normal");
            var guide = TinyFarmNaturalist.Book(state);
            facts.Set("tinyfarm.guide.met", guide.Met);
            facts.Set("tinyfarm.guide.identified", guide.Identified);
            facts.Set("tinyfarm.guide.rank", guide.Rank);
            facts.Set("tinyfarm.guide.page", game.GuidePatch?.Item.Id.Value ?? "rowan");
            foreach (var patch in TinyFarmWild.Patches)
            {
                var key = "tinyfarm.wild." + patch.Item.Id.Value;
                var entry = guide.Find(patch.Item.Id);
                facts.Set(key + ".known", entry?.Known == true ? 1 : 0);
                facts.Set(key + ".best", entry?.Best.ToString() ?? "none");
                var growth = WildGrowth.Observe(state, patch);
                facts.Set(key, state.ProductCount(TinyFarmIds.Player, patch.Item.Id));
                facts.Set(key + ".stage", growth.Stage.ToString());
                facts.Set(key + ".pressure", growth.Pressure);
                facts.Set(key + ".yield", growth.Yield);
            }
        }
        var wool = TinyFarmWool.Progress(state);
        facts.Set("tinyfarm.wool.count", wool.Animals.Count);
        facts.Set("tinyfarm.wood.trips", wool.Hunt?.Trips ?? 0);
        facts.Set("tinyfarm.wood.find", wool.Hunt?.Find.ToString() ?? "none");
        facts.Set("tinyfarm.wood.ivory", wool.Hunt?.Ivory ?? 0);
        facts.Set("tinyfarm.wood.brush", wool.Brush ? "yes" : "no");
        facts.Set("tinyfarm.wood.trail", TinyFarmWoodland.Trail(TinyFarmCommerce.Today(state)).ToString());
        foreach (var find in TinyFarmWoodland.Finds)
        {
            facts.Set("tinyfarm.wood." + find.Id.Value, state.ProductCount(TinyFarmIds.Player, find.Id));
        }
        facts.Set("tinyfarm.wool.samples", wool.Samples.Count);
        facts.Set("tinyfarm.wool.tub", wool.Bath?.Stage.ToString() ?? "empty");
        facts.Set("tinyfarm.wool.last", wool.Samples.FirstOrDefault()?.Producer ?? "none");
        facts.Set("tinyfarm.wool.page", game.WoolPage.ToString());
        facts.Set("tinyfarm.wool.notice", game.WoolNotice);
        foreach (var animal in wool.Animals)
        {
            string id = "tinyfarm." + animal.Kind.ToString().ToLowerInvariant();
            facts.Set(id + ".name", animal.Name);
            facts.Set(id + ".goal", animal.Goal.ToString());
            facts.Set(id + ".growth", animal.Growth);
            facts.Set(id + ".coat", animal.Coat);
            facts.Set(id + ".trust", animal.Trust);
            facts.Set(id + ".rack", animal.Rack.Count);
            foreach (var stage in Enum.GetValues<YarnStage>())
            {
                if (animal.Kind == FibreKind.Pig && stage != YarnStage.Raw)
                {
                    continue;
                }
                var product = TinyFarmWool.Item(animal.Kind, stage).Id;
                facts.Set(id + "." + stage.ToString().ToLowerInvariant(), state.ProductCount(TinyFarmIds.Player, product));
            }
        }
        var dairy = TinyFarmDairy.Progress(state);
        facts.Set("tinyfarm.dairy.started", dairy.Started);
        facts.Set("tinyfarm.dairy.hearth", dairy.Generation(DairyCulture.Hearth));
        facts.Set("tinyfarm.dairy.brook", dairy.Generation(DairyCulture.Brook));
        facts.Set("tinyfarm.dairy.notes", dairy.Journal.Count);
        facts.Set("tinyfarm.dairy.last", dairy.Journal.FirstOrDefault()?.Product.Value ?? "none");
        facts.Set("tinyfarm.dairy.origin", dairy.Journal.FirstOrDefault()?.Batch.Source?.Name ?? "plain");
        facts.Set("tinyfarm.dairy.milk", state.ProductCount(TinyFarmIds.Player, TinyFarmBarn.Milk));
        facts.Set("tinyfarm.dairy.age", dairy.Upper?.Age(TinyFarmCommerce.Today(state)) ?? -1);
        if (game.Screen == TinyFarmScreen.Cellar && game.BookPage == CellarPage.Dairy)
        {
            facts.Set("tinyfarm.dairy.station", game.DairyStation);
            facts.Set("tinyfarm.dairy.choice", game.SelectedMilk?.Source?.Name ?? "plain");
            facts.Set("tinyfarm.dairy.recipe", game.MilkRecipe.ToString());
            facts.Set("tinyfarm.dairy.culture", game.MilkCulture.ToString());
            facts.Set("tinyfarm.dairy.notice", game.CellarNotice);
        }
        var circle = TinyFarmCircle.Progress(state);
        facts.Set("tinyfarm.circle.history", circle.History.Count);
        facts.Set("tinyfarm.circle.recipes", circle.Guests.Count(row => row.Cooked > 0));
        if (game.Screen == TinyFarmScreen.Cellar && game.BookPage == CellarPage.Circle)
        {
            facts.Set("tinyfarm.circle.tab", game.CircleTab.ToString());
            facts.Set("tinyfarm.circle.left", game.FirstGuest.Value);
            facts.Set("tinyfarm.circle.right", game.SecondGuest.Value);
            facts.Set("tinyfarm.circle.sample", game.SelectionSample?.Product.Value ?? "none");
            facts.Set("tinyfarm.circle.lot", game.SelectionSample?.Lot ?? 0);
        }
        if (circle.History.FirstOrDefault() is { } latest)
        {
            facts.Set("tinyfarm.circle.first", latest.Left.Taste.ToString());
            facts.Set("tinyfarm.circle.second", latest.Right.Taste.ToString());
        }
        foreach (var guest in circle.Guests)
        {
            string key = "tinyfarm.circle." + guest.Guest.Value;
            facts.Set(key + ".visits", guest.Visits);
            facts.Set(key + ".gift", guest.Gift?.Sample.Product.Value ?? "none");
            facts.Set(key + ".tastes", guest.Tried.Count);
            facts.Set(key + ".cooked", guest.Cooked);
            var dish = TinyFarmCircle.Partner(guest.Guest).Dish;
            facts.Set(key + ".dish", state.ProductCount(TinyFarmIds.Player, dish.Id));
        }
        facts.Set("tinyfarm.friend-view", game.FriendPage.ToString().ToLowerInvariant());
        facts.Set("tinyfarm.dialogue-line", game.Dialogue.Presentation?.OperationId ?? "none");
        facts.Set("tinyfarm.dialogue", game.Dialogue.IsActive);
        facts.Set("tinyfarm.status", game.Status);
        facts.Set("tinyfarm.accepted", game.AcceptedActions);
        facts.Set("tinyfarm.rejected", game.RejectedActions);
        facts.Set("tinyfarm.semantic-hash", TinyFarmSemanticHash.Compute(state));
        facts.Set("tinyfarm.field-hash", game.Host.Session.Field.SemanticHash);
        var playerScene = state.ActorScene(TinyFarmIds.Player);
        facts.Set("tinyfarm.player-x", playerScene.Position.X);
        facts.Set("tinyfarm.player-y", playerScene.Position.Y);
        facts.Set("tinyfarm.player-x-units", playerScene.WorldPosition.XUnits);
        facts.Set("tinyfarm.player-y-units", playerScene.WorldPosition.YUnits);
        facts.Set("tinyfarm.facing", playerScene.Facing.ToString().ToLowerInvariant());
        facts.Set("tinyfarm.prompt", ui.InteractionPrompt() ?? "");
        facts.Set("tinyfarm.wading", game.Host.Session.Field.Contains(playerScene.Scene, playerScene.WorldPosition));
        facts.Set("tinyfarm.water-disturbed", game.Host.Session.Field.RecentEvents.Any(item => item.Kind == "movement-disturbance"));
        facts.Set("tinyfarm.search", game.Menus.Search);
        if (game.Screen == TinyFarmScreen.Fields && game.FieldBed is { } bed && game.State.Slice?.Fields is { } fields)
        {
            var soil = fields.Soil(bed.Id);
            facts.Set("tinyfarm.bed.fertility", soil.Fertility);
            facts.Set("tinyfarm.bed.health", soil.Health);
        }
        facts.Set("tinyfarm.barn", game.State.Slice?.Barn?.Herd.Count ?? 0);
        if (game.State.Slice?.Barn is { } barn)
        {
            if (barn.Grazing is { } land)
            {
                facts.Set("tinyfarm.hay", land.Hay);
                facts.Set("tinyfarm.feeder", land.Feeder.ToString());
                facts.Set("tinyfarm.manure", land.Manure);
                facts.Set("tinyfarm.compost", land.Compost);
                facts.Set("tinyfarm.heap", land.ReadyDay);
                facts.Set("tinyfarm.grazing", land.Mode.ToString());
                foreach (var side in Enum.GetValues<PaddockSide>())
                {
                    var plot = land.Get(side);
                    string field = "tinyfarm." + side.ToString().ToLowerInvariant();
                    facts.Set(field + ".crop", plot.Crop?.ToString() ?? "bare");
                    facts.Set(field + ".stock", plot.Portions);
                    facts.Set(field + ".soil", plot.Soil);
                }
            }
            foreach (var animal in barn.Herd)
            {
                string key = "tinyfarm." + animal.Kind.ToString().ToLowerInvariant();
                facts.Set(key + ".name", animal.Name);
                facts.Set(key + ".growth", animal.Growth);
                facts.Set(key + ".goal", animal.Goal.ToString());
                facts.Set(key + ".met", animal.Met);
                facts.Set(key + ".trust", animal.Trust);
                facts.Set(key + ".rack", animal.Meals.Count);
                facts.Set(key + ".milk", animal.Yield(TinyFarmCommerce.Today(game.State)));
                facts.Set(key + ".bottles", animal.Bottles);
                string meal = animal.Breakfast?.ToString() ?? "none";
                if (animal.FieldMeal is { } pastureMeal)
                {
                    meal = pastureMeal.Crop?.ToString() ?? "Hay";
                }
                facts.Set(key + ".meal", meal);
            }
        }
        if (game.State.Slice?.Pasture is { } yard)
        {
            facts.Set("tinyfarm.pasture", yard.Coop > 0 ? "coop" : yard.Gate > 0 ? "gate" : "invited");
            facts.Set("tinyfarm.hens", yard.Flock.Count);
            facts.Set("tinyfarm.trough", yard.Feed.Count);
            facts.Set("tinyfarm.nest", yard.Eggs);
            for (int i = 0; i < yard.Flock.Count; i++)
            {
                var bird = yard.Flock[i];
                facts.Set($"tinyfarm.hen{i}.name", bird.Name);
                facts.Set($"tinyfarm.hen{i}.growth", bird.Growth);
                facts.Set($"tinyfarm.hen{i}.trust", bird.Trust);
                facts.Set($"tinyfarm.hen{i}.morning", bird.Morning.ToString());
            }
        }
        facts.Set("tinyfarm.search-focused", game.Menus.SearchFocused);
        facts.Set("tinyfarm.inspector-visible", game.Presentation.InspectorVisible);
        facts.Set("tinyfarm.stats-agent", game.Menus.StatsAgent.Value);
        facts.Set("tinyfarm.portrait-actor", TinyFarmPortrait.SelectedActor(game)?.Value ?? "none");
        facts.Set("tinyfarm.hotbar", state.SelectedHotbarSlot);
        facts.Set("tinyfarm.day", state.Day);
        int farmDay = TinyFarmCalendar.FarmDay(state.Minute);
        FarmDate date = TinyFarmCalendar.Date(farmDay);
        facts.Set("tinyfarm.year", date.Year);
        facts.Set("tinyfarm.season", date.Season.ToString());
        facts.Set("tinyfarm.season-day", date.Day);
        facts.Set("tinyfarm.rain", TinyFarmCalendar.Rains(farmDay));
        facts.Set("tinyfarm.farming", TinyFarmFields.Skill(state).Rank);
        facts.Set("tinyfarm.irrigation", state.Slice?.Fields?.Irrigation ?? 0);
        facts.Set("tinyfarm.clover", state.FarmPlots.Count(plot => TinyFarmFields.Covered(state, plot.Id)));
        facts.Set("tinyfarm.packet", state.SelectedCrop.Value);
        facts.Set("tinyfarm.growing-giants", state.FarmPlots.Count(plot => plot.Giant is not null));
        facts.Set("tinyfarm.giant-seeds", game.Definitions.Crops.Sum(crop =>
            state.ProductCount(TinyFarmIds.Player, TinyFarmGiants.Seed(crop.Id))));
        facts.Set("tinyfarm.specimens", state.Items.Count(item => item.Specimen is not null));
        facts.Set("tinyfarm.stored-giants", state.Items.Count(item => item.Specimen is not null && item.Owner == TinyFarmIds.ShippingChest));
        facts.Set("tinyfarm.marked-giants", state.Items.Count(item => item.Specimen?.Ship == true));
        FairProgress fair = state.Slice!.Fair!;
        facts.Set("tinyfarm.display", fair.Display?.Value ?? "none");
        facts.Set("tinyfarm.ribbons", fair.Ribbons);
        facts.Set("tinyfarm.ribbon", fair.Last?.Ribbon.ToString() ?? "none");
        foreach (var house in TinyFarmLane.Houses)
        {
            var work = TinyFarmLane.Work(state, house);
            facts.Set($"tinyfarm.{house.Resident.Value}-project", work?.Project.ToString() ?? "none");
            facts.Set($"tinyfarm.{house.Resident.Value}-arrived", TinyFarmLane.MovedIn(state, house));
        }
        facts.Set("tinyfarm.amaru", TinyFarmExchange.Visiting(state));
        facts.Set("tinyfarm.sent", state.Slice?.Exchange?.Pending?.Sent.Value ?? "none");
        facts.Set("tinyfarm.letter", state.Slice?.Exchange?.Letter?.ReturnCrop.Value ?? "none");
        facts.Set("tinyfarm.landing", TinyFarmFerry.Stage(state).ToString());
        facts.Set("tinyfarm.told-nell", state.Slice?.Ferry?.ToldNell ?? false);
        facts.Set("tinyfarm.pilot", TinyFarmFerry.Visitor(state)?.ToString() ?? "none");
        facts.Set("tinyfarm.next-boat", TinyFarmFerry.NextVisit(state));
        facts.Set("tinyfarm.cargo-day", state.Slice?.Ferry?.Exchanged ?? 0);
        facts.Set("tinyfarm.wood", state.ProductCount(TinyFarmIds.Player, TinyFarmIds.Wood));
        facts.Set("tinyfarm.rock-salt", state.ProductCount(TinyFarmIds.Player, TinyFarmFerry.Salt));
        facts.Set("tinyfarm.packet-day", state.Slice?.Lane?.PacketDay ?? 0);
        var album = TinyFarmContests.Album(state);
        facts.Set("tinyfarm.show.entries", album.Count);
        facts.Set("tinyfarm.show.gold", TinyFarmShow.Wins(state).Count());
        facts.Set("tinyfarm.show.winner", album.FirstOrDefault()?.Entry.Producer?.Name ?? "none");
        facts.Set("tinyfarm.show.greeting", game.Remark?.Text ?? "none");
        if (game.Screen == TinyFarmScreen.Fair && game.ContestOpen)
        {
            facts.Set("tinyfarm.show.page", game.BrowsingAwards ? "honours" : game.ContestCategory.Id);
            facts.Set("tinyfarm.show.exhibit", game.Exhibit?.Title ?? "none");
            facts.Set("tinyfarm.show.score", game.Exhibit?.Score.Points ?? 0);
            facts.Set("tinyfarm.show.result", game.Judged?.Ribbon.ToString() ?? "none");
        }
        var festival = TinyFarmFestival.Today(state);
        facts.Set("tinyfarm.festival", TinyFarmFestival.Playing(state));
        facts.Set("tinyfarm.bells", festival.Rang);
        facts.Set("tinyfarm.guest", festival.Guest ?? "none");
        facts.Set("tinyfarm.wish", festival.Wish ?? "none");
        facts.Set("tinyfarm.fair-open", TinyFarmFair.Open(state));
        facts.Set("tinyfarm.delivered", TinyFarmFair.Delivered(state));
        facts.Set("tinyfarm.request", TinyFarmFair.Request(state).Crop.Value);
        if (game.Chapter == TinyFarmChapter.Village)
        {
            foreach (var actor in state.Actors.Where(TinyFarmAgentPolicy.IsScheduled))
            {
                var placement = state.ActorScene(actor.Id);
                var bond = TinyFarmFriendships.Get(state, actor.Id);
                facts.Set($"tinyfarm.{actor.Id.Value}-bond", bond.Points);
                facts.Set($"tinyfarm.{actor.Id.Value}-memory", bond.Choice.ToString().ToLowerInvariant());
                facts.Set($"tinyfarm.{actor.Id.Value}-offer", bond.LastOffer?.Value ?? "none");
                facts.Set($"tinyfarm.{actor.Id.Value}-scene", placement.Scene.Value);
                facts.Set($"tinyfarm.{actor.Id.Value}-tile", $"{placement.Position.X},{placement.Position.Y}");
            }
        }
        facts.Set("tinyfarm.mara-y", state.ActorScene(TinyFarmIds.Mara).WorldPosition.YUnits / 1024);
        facts.Set("tinyfarm.heaviest", state.Items.Max(item => item.Specimen?.Grams) ?? 0);
        foreach (CropDefinition crop in game.Definitions.Crops)
        {
            string key = "tinyfarm." + crop.Id.Value;
            var page = TinyFarmExchange.Entry(state, crop.Id);
            if (TinyFarmExchange.Imported(crop.Id))
            {
                var line = TinyFarmTable.Line(state, crop.Id);
                facts.Set(key + ".stage", TinyFarmTable.Stage(state, game.Definitions, crop.Id).ToString());
                facts.Set(key + ".tasted", line.Tasted);
                facts.Set(key + ".recipe", line.Recipe.ToString());
                facts.Set(key + ".homes", TinyFarmTable.Guests(state, game.Definitions, crop.Id).Length);
                facts.Set(key + ".shared", line.Shared);
            }
            facts.Set(key + ".first", page.First);
            facts.Set(key + ".arrival", page.Arrived);
            facts.Set(key + ".picks", page.Picks);
            facts.Set(key + ".level", TinyFarmFields.Level(state, crop.Id));
            facts.Set(key + ".stock", state.ProductCount(TinyFarmIds.Player, crop.SeedItemId));
            facts.Set(key + ".picked", state.ProductCount(TinyFarmIds.Player, crop.HarvestItemId));
            facts.Set(key + ".regrowing", state.FarmPlots.SelectMany(bed => bed.Plants())
                .Count(plant => plant.Crop == crop.Id && plant.Harvests > 0));
            facts.Set(key + ".growth", state.FarmPlots.SelectMany(bed => bed.Plants())
                .Where(plant => plant.Crop == crop.Id && plant.PlantedByPlayer)
                .Select(plant => plant.GrowthStage).DefaultIfEmpty().Max());
        }
        foreach (ItemDefinition dish in game.Definitions.Items.Where(item => item.Food is not null))
        {
            facts.Set($"tinyfarm.dish.{dish.Id.Value}", state.ProductCount(TinyFarmIds.Player, dish.Id));
        }
        facts.Set("tinyfarm.plates", game.BreakfastCount);
        facts.Set("tinyfarm.board-dish", TinyFarmBreakfast.Special(state)?.Id ?? "none");
        if (game.AtBreakfast)
        {
            facts.Set("tinyfarm.plate", game.BreakfastDish.Id);
            facts.Set("tinyfarm.plate-sp", game.CraftQuote.SpiritCost);
            facts.Set("tinyfarm.plate-ready", game.CraftQuote.IngredientsAvailable);
        }
        facts.Set("tinyfarm.peppers", state.ProductCount(TinyFarmIds.Player, TinyFarmKitchen.Pepper));
        facts.Set("tinyfarm.sauce", state.ProductCount(TinyFarmIds.Player, TinyFarmKitchen.Sauce));
        facts.Set("tinyfarm.technique", game.Technique.ToString());
        facts.Set("tinyfarm.discoveries", game.DiscoveryCount);
        facts.Set("tinyfarm.sp", state.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent);
        if (game.Screen == TinyFarmScreen.Crafting)
        {
            facts.Set("tinyfarm.craft-cost", game.CraftInputs.Count == 0 ? 0 : game.CraftQuote.SpiritCost);
        }
        facts.Set("tinyfarm.pickup", state.Actor(TinyFarmIds.ShippingChest).Agent!.Container!.LastCollectionCoins);
        facts.Set("tinyfarm.catalogue", game.Screen == TinyFarmScreen.Container && game.CatalogueOpen);
        facts.Set("tinyfarm.coins", state.Actor(TinyFarmIds.Player).Money);
        facts.Set("tinyfarm.seeds", state.ProductCount(TinyFarmIds.Player, TinyFarmIds.TurnipSeed));
        var commerce = TinyFarmCommerce.Progress(state);
        facts.Set("tinyfarm.trade-page", game.ShopPage.ToString());
        var wagon = TinyFarmProvisioner.Ledger(state);
        facts.Set("tinyfarm.wagon", wagon.Portions);
        facts.Set("tinyfarm.wagon.previous", wagon.Previous);
        facts.Set("tinyfarm.feed", TinyFarmProvisioner.FeedCount(state));
        foreach (var item in TinyFarmProvisioner.Stock)
        {
            facts.Set("tinyfarm.provisions." + item.Id, state.ProductCount(TinyFarmIds.Player, item.Product));
        }
        facts.Set("tinyfarm.breakfast", state.ProductCount(TinyFarmIds.Player, TinyFarmProvisioner.Skillet));
        if (game.Screen == TinyFarmScreen.Trade)
        {
            facts.Set("tinyfarm.offer", game.TradeRows[game.TradeIndex].Intent.Product?.Value ?? "none");
        }
        facts.Set("tinyfarm.trade-notice", game.TradeNotice);
        facts.Set("tinyfarm.wheat", state.ProductCount(TinyFarmIds.Player, TinyFarmCommerce.Wheat));
        facts.Set("tinyfarm.flour", state.ProductCount(TinyFarmIds.Player, TinyFarmCommerce.Flour));
        facts.Set("tinyfarm.pies", state.ProductCount(TinyFarmIds.Player, TinyFarmCommerce.Pie));
        facts.Set("tinyfarm.forged", commerce.Forged);
        facts.Set("tinyfarm.jobs", commerce.Completed);
        facts.Set("tinyfarm.accepted", commerce.AcceptedDay);
        facts.Set("tinyfarm.mill", commerce.MillReady);
        var processing = TinyFarmGold.Progress(state);
        facts.Set("tinyfarm.wave", TinyFarmGold.Wave(state));
        var cellar = TinyFarmCellar.Progress(state);
        var orchard = TinyFarmVine.Progress(state);
        facts.Set("tinyfarm.fruit-mode", game.FruitMode.ToString());
        facts.Set("tinyfarm.fruit-vinegar", state.ProductCount(TinyFarmIds.Player, TinyFarmVine.Vinegar));
        facts.Set("tinyfarm.orchard-slaw", state.ProductCount(TinyFarmIds.Player, new ProductId("orchard-slaw")));
        facts.Set("tinyfarm.vinegar-source", orchard.Jar?.Source.ToString() ?? "none");
        foreach (var fruit in Enum.GetValues<Fruit>())
        {
            var row = TinyFarmVine.Fruits[(int)fruit];
            var plant = orchard.Get(fruit);
            string key = "tinyfarm.orchard." + fruit.ToString().ToLowerInvariant();
            facts.Set(key, TinyFarmVine.Stage(fruit, plant, TinyFarmCommerce.Today(state)).ToString());
            facts.Set(key + ".picked", plant?.Picks ?? 0);
            facts.Set(key + ".raw", state.ProductCount(TinyFarmIds.Player, row.Raw.Id));
            facts.Set(key + ".juice", state.ProductCount(TinyFarmIds.Player, row.Juice.Id));
        }
        var brewing = TinyFarmBrewing.Progress(state);
        var vault = TinyFarmVault.Progress(state);
        var master = TinyFarmMaster.Progress(state);
        facts.Set("tinyfarm.master.tab", game.MasterTab.ToString());
        facts.Set("tinyfarm.master.generation", (master.Line?.Generation ?? -1) + 1);
        facts.Set("tinyfarm.master.batches", master.Batches);
        facts.Set("tinyfarm.master.trade", master.Trade.ToString());
        facts.Set("tinyfarm.master.due", master.Cooling?.Due ?? 0);
        facts.Set("tinyfarm.master.weights", master.Weights);
        facts.Set("tinyfarm.master.coil", master.Coil);
        facts.Set("tinyfarm.master.bath", master.Bath);
        facts.Set("tinyfarm.vault.station", game.Station.ToString());
        facts.Set("tinyfarm.vault.serial", vault.Serial);
        facts.Set("tinyfarm.vault.blend", state.ProductCount(TinyFarmIds.Player, TinyFarmVault.Blend));
        foreach (var store in Enum.GetValues<BottleStore>())
        {
            string key = "tinyfarm.vault." + store.ToString().ToLowerInvariant();
            facts.Set(key, vault.Count(store));
            facts.Set(key + ".value", vault.Bottles.Where(bottle => bottle.Store == store).Sum(bottle => bottle.Price));
        }
        foreach (var wood in new[] { Cask.Oak, Cask.Mulberry })
        {
            var wine = vault.Get(wood);
            string key = "tinyfarm.vault." + wood.ToString().ToLowerInvariant();
            facts.Set(key, wine?.Recipe.ToString() ?? "empty");
            facts.Set(key + ".age", wine is null ? 0 : TinyFarmCommerce.Today(state) - wine.Drawn);
        }
        facts.Set("tinyfarm.brew-choice", game.BrewChoice.ToString());
        facts.Set("tinyfarm.brews", brewing.Started);
        facts.Set("tinyfarm.brew-xp", brewing.Experience);
        facts.Set("tinyfarm.brew-log", brewing.Log.Count);
        facts.Set("tinyfarm.mill-orders", brewing.MillOrders);
        facts.Set("tinyfarm.tavern-orders", brewing.TavernOrders);
        foreach (var recipe in TinyFarmBrewing.Recipes)
        {
            facts.Set("tinyfarm." + recipe.Drink.Id.Value, state.ProductCount(TinyFarmIds.Player, recipe.Drink.Id));
        }
        for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
        {
            var vat = brewing.Get(i);
            string key = $"tinyfarm.vat-{i}";
            facts.Set(key, TinyFarmBrewing.Stage(vat, TinyFarmCommerce.Today(state)).ToString());
            facts.Set(key + ".recipe", vat?.Recipe.ToString() ?? "none");
            facts.Set(key + ".grade", vat?.Grade.ToString() ?? "none");
            facts.Set(key + ".style", vat?.Style.ToString() ?? "none");
            facts.Set(key + ".culture", vat?.Culture.ToString() ?? "none");
            facts.Set(key + ".due", vat is null ? 0 : TinyFarmBrewing.Due(vat));
        }
        facts.Set("tinyfarm.batches", cellar.Started);
        int cellarXp = TinyFarmCultures.Experience(state);
        facts.Set("tinyfarm.cellar-xp", cellarXp);
        facts.Set("tinyfarm.cellar-level", TinyFarmCultures.Level(cellarXp));
        facts.Set("tinyfarm.cellar-page", game.BookPage.ToString());
        facts.Set("tinyfarm.tastings", cellar.Book?.Notes.Count ?? 0);
        facts.Set("tinyfarm.taste", game.CurrentNote?.Profile is { } taste ? string.Join("-", taste.Scores()) : "none");
        facts.Set("tinyfarm.tip", game.CurrentNote?.Tip ?? 0);
        facts.Set("tinyfarm.cultures", Enum.GetValues<JarCulture>().Count(culture => TinyFarmCultures.Known(state, culture)));
        facts.Set("tinyfarm.vessel", game.Vessel);
        for (int i = 0; i < TinyFarmCellar.Capacity; i++)
        {
            var batch = cellar.Get(i);
            string key = $"tinyfarm.crock-{i}";
            facts.Set(key, TinyFarmCellar.Stage(batch, TinyFarmCommerce.Today(state)).ToString());
            facts.Set(key + ".batch", batch?.Number ?? 0);
            facts.Set(key + ".recipe", batch?.Recipe.ToString() ?? "none");
            facts.Set(key + ".packed", batch?.Packed ?? 0);
            facts.Set(key + ".culture", batch?.Culture.ToString() ?? "none");
            facts.Set(key + ".grade", batch?.Grade.ToString() ?? "none");
            facts.Set(key + ".style", batch?.Style.ToString() ?? "none");
            facts.Set(key + ".finish", batch is null ? 0 : batch.Packed + TinyFarmCultures.MatureDay(batch));
        }
        var feast = state.Slice?.Feast;
        var menu = feast?.Menu;
        if (game.Screen == TinyFarmScreen.Feast)
        {
            menu = game.Supper;
        }
        facts.Set("tinyfarm.invited", feast?.Invited ?? 0);
        facts.Set("tinyfarm.hosted", feast?.Hosted ?? 0);
        facts.Set("tinyfarm.feast-date", feast is null ? 0 : TinyFarmFeast.Next(state));
        facts.Set("tinyfarm.ports", feast?.Ports ?? TinyFarmFeast.Invitations(state));
        facts.Set("tinyfarm.heritage", menu?.Heritage.Value ?? "none");
        facts.Set("tinyfarm.discovery", menu?.Discovery.Value ?? "none");
        facts.Set("tinyfarm.local-dish", menu?.Local.ToString() ?? "none");
        facts.Set("tinyfarm.dessert", menu?.Dessert.Value ?? "none");
        facts.Set("tinyfarm.seat", menu?.Friend.Value ?? "none");
        facts.Set("tinyfarm.toast", menu?.Speaker?.ToString() ?? "Amaru");
        facts.Set("tinyfarm.course", game.FeastPage.ToString());
        var garden = state.Slice?.Glass;
        facts.Set("tinyfarm.conservatory", garden?.Built ?? 0);
        facts.Set("tinyfarm.mirror", garden?.SunDay ?? 0);
        facts.Set("tinyfarm.tray", garden?.Tray?.Crop.ToString() ?? "empty");
        facts.Set("tinyfarm.turned", garden?.Tray?.Turned ?? 0);
        facts.Set("tinyfarm.sweets", garden?.FirstSweet ?? 0);
        foreach (var kind in Enum.GetValues<GlassCrop>())
        {
            var variety = TinyFarmGlass.Plants[(int)kind];
            var cured = TinyFarmGlass.Cures[(int)kind].Output;
            string key = "tinyfarm.glass." + kind.ToString().ToLowerInvariant();
            facts.Set(key, TinyFarmGlass.Stage(state, kind).ToString());
            facts.Set(key + ".picks", garden?.Plant(kind)?.Picks ?? 0);
            facts.Set("tinyfarm.goods." + variety.Raw.Value, state.ProductCount(TinyFarmIds.Player, variety.Raw));
            facts.Set("tinyfarm.goods." + cured.Value, state.ProductCount(TinyFarmIds.Player, cured));
        }
        var harbour = TinyFarmHarbour.Progress(state);
        facts.Set("tinyfarm.charter", harbour.Charter?.ToString() ?? "none");
        facts.Set("tinyfarm.exports", harbour.Completed);
        facts.Set("tinyfarm.order", harbour.Order?.Route.ToString() ?? "none");
        facts.Set("tinyfarm.dispatched", harbour.Order?.Sent ?? 0);
        foreach (var partner in TinyFarmHarbour.Partners)
        {
            facts.Set("tinyfarm.goods." + partner.Import.Value, state.ProductCount(TinyFarmIds.Player, partner.Import));
        }
        facts.Set("tinyfarm.inspected", game.InspectedBed?.Id.Value ?? "none");
        facts.Set("tinyfarm.crock", processing.Crock?.Value ?? "empty");
        facts.Set("tinyfarm.milling", processing.MillProduct?.Value ?? "none");
        foreach (var batch in TinyFarmProcessing.Batches)
        {
            facts.Set("tinyfarm.goods." + batch.Output.Value, state.ProductCount(TinyFarmIds.Player, batch.Output));
        }
        facts.Set("tinyfarm.sacks", commerce.Sacks);
        facts.Set("tinyfarm.bundle", commerce.Bundle);
        facts.Set("tinyfarm.special", commerce.Special);
        facts.Set("tinyfarm.turnips", state.ProductCount(TinyFarmIds.Player, TinyFarmIds.Turnip));
        facts.Set("tinyfarm.watered", state.FarmPlots.Count(plot => plot.WateredToday));
        facts.Set("tinyfarm.beds", state.FarmPlots.Count);
        facts.Set("tinyfarm.plants", state.FarmPlots.Sum(plot => plot.Count));
        facts.Set("tinyfarm.ripe", state.FarmPlots.Sum(plot => plot.Plants()
            .Count(plant => plant.GrowthStage >= plot.GrowthCrop(game.Definitions, plant).RequiredGrowth)));
        facts.Set("tinyfarm.deliveries", TinyFarmSpring.Deliveries.Count(delivery => state.Facts.Contains(delivery.Fact)));
        facts.Set("tinyfarm.spring", TinyFarmSpring.IsRestored(state));
        if (state.Slice is TinyFarmSliceState slice)
        {
            facts.Set("tinyfarm.broth-cooked", slice.CookedBroth);
            facts.Set("tinyfarm.defeats", slice.Defeats);
            facts.Set("tinyfarm.returned-home", slice.ReturnedHome);
            facts.Set("tinyfarm.slept", slice.Slept);
            facts.Set("tinyfarm.own-harvest", slice.OwnHarvest);
        }
        facts.Set("tinyfarm.supper", TinyFarmSupper.IsComplete(state) ? "complete" : TinyFarmSupper.IsRequested(state) ? "requested" : "not-started");
        facts.Set("tinyfarm.supper-seed", TinyFarmSupper.SeedPlanted(state));
        facts.Set("tinyfarm.journal", game.JournalTitle);
    }

    public void AttachGraphics(NativeGameGraphics graphics)
    {
        this.graphics = graphics;
        graphics.Clear = new(0.11f, 0.16f, 0.12f, 1);
        GameAssets assets = context?.Assets ?? new GameAssets();
        TinyFarmSpriteAtlas atlas = TinyFarmSpriteAtlas.Load(Path.Combine(assetDirectory, "M11", "tinyfarm-sprite-atlas-source.png"));
        TinyFarmM24Assets painterly = TinyFarmM24Assets.Load(Path.Combine(assetDirectory, "m24"));
        var artSlots = new TinyFarmArtSlots(Path.Combine(assetDirectory, "art", "art-slots.json"));
        world = new TinyFarmWorldPresenter(new LayerId("tinyfarm-world"), graphics.Plant,
            assets.Shader("AnalyticShape2D.v.ts"), assets.Shader("SoftShockwave.v.ts"),
            TinyFarmShaders.Compile(Path.Combine(assetDirectory, "Shaders", "ForwardTextured.v.ts")),
            TinyFarmShaders.Compile(Path.Combine(assetDirectory, "Shaders", "PainterlyTerrainWater.v.ts")),
            TinyFarmShaders.Compile(Path.Combine(assetDirectory, "Shaders", "SeasonalMeadow.v.ts")),
            TinyFarmShaders.Compile(Path.Combine(assetDirectory, "Shaders", "Atmosphere.v.ts")),
            atlas, painterly, artSlots, game, () => frame, () => layout, terrain);
        TinyFarmNativeUiFont font = TinyFarmNativeUiFont.Create(Path.Combine(assetDirectory, "SpaceMono-Regular.ttf"));
        ui.SetTextMeasurer(font);
        overlay = new TinyFarmNativeOverlay(new LayerId("tinyfarm-hud"), graphics.Plant,
            assets.Shader("AnalyticShape2D.v.ts"), assets.Shader("MsdfText.v.ts"),
            font, () => ui.Resources(frame), ui.InspectorResource, game, () => layout, () => world.LastCamera,
            world.PresentMenuArt);
        portrait = new TinyFarmPortrait(new LayerId("tinyfarm-portrait"), graphics.Plant,
            TinyFarmShaders.Compile(Path.Combine(assetDirectory, "Shaders", "ForwardTextured.v.ts")), game,
            new TinyFarmCharacterPortraits(assetDirectory), () => layout);
        graphics.Layers.Add(world, 0);
        graphics.Layers.Add(overlay, 100);
        graphics.Layers.Add(portrait, 150);
    }

    public void DetachGraphics()
    {
        if (graphics is not null)
        {
            if (overlay is not null)
            {
                graphics.Layers.Remove(overlay.Layer);
            }
            if (portrait is not null)
            {
                graphics.Layers.Remove(portrait.Layer);
            }
            if (world is not null)
            {
                graphics.Layers.Remove(world.Layer);
            }
        }
        overlay = null;
        portrait = null;
        world = null;
        graphics = null;
    }

    public void Dispose()
    {
        score?.Dispose();
        Music?.Dispose();
        game.Dispose();
    }

    private void Resize(int width, int height)
    {
        if (width > 0 && height > 0 && (width != layout.Width || height != layout.Height))
        {
            layout = layout with { Width = width, Height = height };
        }
    }

    private bool TryPickSeed(GamePointer pointer)
    {
        if (!game.ShowPackets || !pointer.Present || !pointer.WasPressed(GamePointerButton.Primary))
        {
            return false;
        }
        foreach (CropDefinition crop in game.Definitions.Crops)
        {
            if (!TinyFarmExchange.Known(game.State, crop.Id))
            {
                continue;
            }
            var rect = layout.PacketRect(crop.Seasons!.ArtRow);
            if (pointer.Position.X >= rect.X && pointer.Position.X < rect.X + rect.Width
                && pointer.Position.Y >= rect.Y && pointer.Position.Y < rect.Y + rect.Height)
            {
                game.Execute(new SelectSeedIntent(crop.Id));
                return true;
            }
        }
        return false;
    }

    /// <summary>Hand the cursor to TinyFarm's menu hit-testing, in its 1280x720 menu space.</summary>
    private void ApplyPointer(GamePointer pointer)
    {
        if (!pointer.Present)
        {
            return;
        }
        // Headless sessions never call View; the pointer still says which surface its pixels belong to.
        Resize((int)pointer.Surface.X, (int)pointer.Surface.Y);
        var point = new PointerPoint((pointer.Position.X - layout.UiLeft) / layout.UiScale,
            (pointer.Position.Y - layout.UiTop) / layout.UiScale);
        bool moved = lastPointer != pointer.Position;
        lastPointer = pointer.Position;
        bool pressed = pointer.WasPressed(GamePointerButton.Primary);
        bool released = pointer.WasReleased(GamePointerButton.Primary);
        TinyFarmMenuInputRouter.Pointer(game, ui, new TinyFarmPointerInput(point, moved, pressed, released,
            pointer.Wheel.X, pointer.Wheel.Y));
    }

    private void ApplyTyping(IReadOnlyList<GameTyping> typing)
    {
        foreach (GameTyping item in typing)
        {
            switch (item.Edit)
            {
                case GameTextEdit.Backspace:
                    game.EditMenuSearch(false);
                    break;
                case GameTextEdit.Delete:
                    game.EditMenuSearch(true);
                    break;
                case GameTextEdit.Tab:
                    if (game.IsAgentMenu)
                    {
                        game.Menus.SearchFocused = !game.Menus.SearchFocused;
                    }
                    break;
                default:
                    game.EnterMenuText(item.Text);
                    break;
            }
        }
    }

    /// <summary>Walk to a point in the current scene (or to what is there, and use it), as a right click does.</summary>
    public bool WalkTo(ScenePosition point) => autopilot.Go(point);

    public bool Walking => autopilot.Active;

    /// <summary>In free play a right click on the world walks there through the camera the world was last drawn with.</summary>
    private void ClickToGo(GamePointer pointer)
    {
        if (game.CapturesGameplay || !pointer.Present || !pointer.WasPressed(GamePointerButton.Secondary)
            || world?.LastCamera is not { } camera)
        {
            return;
        }
        double tileX = (pointer.Position.X - camera.Viewport.X) / layout.WorldScale + camera.Position.X;
        double tileY = (pointer.Position.Y - camera.Viewport.Y) / layout.WorldScale + camera.Position.Y;
        autopilot.Go(new ScenePosition((int)Math.Round(tileX * ScenePosition.UnitsPerTile),
            (int)Math.Round(tileY * ScenePosition.UnitsPerTile)));
    }

    /// <summary>In free play the wheel steps through the four tool slots.</summary>
    private ActionId[] WheelHotbar(GamePointer pointer)
    {
        if (game.CapturesGameplay || pointer.Wheel.Y == 0)
        {
            return [];
        }
        int step = pointer.Wheel.Y > 0 ? -1 : 1;
        int slot = (game.State.SelectedHotbarSlot - 1 + step + 4) % 4 + 1;
        ActionId[] slots = [Controls.Hotbar1, Controls.Hotbar2, Controls.Hotbar3, Controls.Hotbar4];
        return [slots[slot - 1]];
    }

    private void Restore(TinyFarmSemanticSaveSnapshot snapshot)
    {
        game.Persistence.Restore(snapshot);
        game.AfterRestore();
        frame = TinyFarmFrameProjector.Project(game.State, game.Definitions);
    }

    private bool RequestCheckpoint()
    {
        if (context is null)
        {
            return false;
        }
        context.RequestSave();
        return true;
    }
}
