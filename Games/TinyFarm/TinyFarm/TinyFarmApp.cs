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
    private bool musicStarted;
    private readonly TinyFarmAutopilot autopilot;
    private long uiSounds;
    private readonly TinyFarmTerrainMode terrain;

    /// <param name="legacySaveDirectory">Where the pre-shell build kept its saves (default %LOCALAPPDATA%\TinyFarm\saves).</param>
    public TinyFarmApp(string? assetDirectory = null, string? legacySaveDirectory = null,
        TinyFarmTerrainMode terrain = TinyFarmTerrainMode.Multiscale)
    {
        if (!Enum.IsDefined(terrain))
        {
            throw new ArgumentOutOfRangeException(nameof(terrain));
        }
        this.terrain = terrain;
        this.assetDirectory = assetDirectory ?? Path.Combine(AppContext.BaseDirectory, "Assets");
        // The full game: the opening, the stove, the shipping chest and supper with Mara.
        game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Fair)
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
            Version = 6,
            Migrations =
            [
                new GameSaveMigration(1, node => TinyFarmChapterUpgrade.AddCalendar(node, TinyFarmCalendarContent.Load())),
                new GameSaveMigration(2, node => TinyFarmChapterUpgrade.AddEconomy(node, TinyFarmEconomyContent.Load())),
                new GameSaveMigration(3, node => TinyFarmChapterUpgrade.AddFields(node, TinyFarmFieldContent.Load())),
                new GameSaveMigration(4, node => TinyFarmChapterUpgrade.AddGiants(node, TinyFarmGiantContent.Load())),
                new GameSaveMigration(5, node => TinyFarmChapterUpgrade.AddFair(node, game.Definitions))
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
            if (game.IsAgentMenu && game.Menus.SearchFocused)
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
        if (!musicStarted && context is not null)
        {
            musicStarted = true;
            context.Audio.Play(new TinyFarmAudioProjector().FarmMusic(new AudioEventId("tinyfarm.music")) with { Priority = 100 });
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
        if (words.Length != 2 || words[0] != "walk")
        {
            return false;
        }
        var walkthrough = new TinyFarmWalkthrough(game);
        switch (words[1])
        {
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
        facts.Set("tinyfarm.dialogue-line", game.Dialogue.Presentation?.OperationId ?? "none");
        facts.Set("tinyfarm.dialogue", game.Dialogue.IsActive);
        facts.Set("tinyfarm.status", game.Status);
        facts.Set("tinyfarm.accepted", game.AcceptedActions);
        facts.Set("tinyfarm.rejected", game.RejectedActions);
        facts.Set("tinyfarm.semantic-hash", TinyFarmSemanticHash.Compute(state));
        facts.Set("tinyfarm.field-hash", game.Host.Session.Field.SemanticHash);
        var playerScene = state.ActorScene(TinyFarmIds.Player);
        facts.Set("tinyfarm.wading", game.Host.Session.Field.Contains(playerScene.Scene, playerScene.WorldPosition));
        facts.Set("tinyfarm.water-disturbed", game.Host.Session.Field.RecentEvents.Any(item => item.Kind == "movement-disturbance"));
        facts.Set("tinyfarm.search", game.Menus.Search);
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
        facts.Set("tinyfarm.fair-open", TinyFarmFair.Open(state));
        facts.Set("tinyfarm.delivered", TinyFarmFair.Delivered(state));
        facts.Set("tinyfarm.request", TinyFarmFair.Request(state).Crop.Value);
        facts.Set("tinyfarm.sela-scene", state.ActorScene(TinyFarmIds.Sela).Scene.Value);
        facts.Set("tinyfarm.mara-y", state.ActorScene(TinyFarmIds.Mara).WorldPosition.YUnits / 1024);
        facts.Set("tinyfarm.heaviest", state.Items.Max(item => item.Specimen?.Grams) ?? 0);
        foreach (CropDefinition crop in game.Definitions.Crops)
        {
            string key = "tinyfarm." + crop.Id.Value;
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
        facts.Set("tinyfarm.sp", state.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent);
        facts.Set("tinyfarm.pickup", state.Actor(TinyFarmIds.ShippingChest).Agent!.Container!.LastCollectionCoins);
        facts.Set("tinyfarm.catalogue", game.Screen == TinyFarmScreen.Container && game.CatalogueOpen);
        facts.Set("tinyfarm.coins", state.Actor(TinyFarmIds.Player).Money);
        facts.Set("tinyfarm.seeds", state.ProductCount(TinyFarmIds.Player, TinyFarmIds.TurnipSeed));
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
