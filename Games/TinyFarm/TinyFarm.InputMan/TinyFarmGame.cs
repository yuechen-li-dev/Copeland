using Aurelian.Audio;
using Aurelian.Effects2D;
using Deliverance.Core;
using Deliverance.Core.Storage;
using InputMan.Core;
using Machina.Runtime.State;
using TinyFarm.Core;
using TinyFarm.Runtime;
using TinyFarm.Oblivion;

namespace TinyFarm.InputMan;

public enum TinyFarmScreen
{
    Title,
    Playing,
    Paused,
    Inventory,
    Stats,
    Crafting,
    Fields,
    Giants,
    Fair,
    Ferry,
    Almanac,
    Lane,
    Trade,
    Friends,
    Container,
    Glass,
    Feast,
    Cellar,
    Pasture,
    Barn,
    Wool,
    Nursery
}

/// <summary>
/// The Sleeping Spring grows in authored chapters. Each adds content to the one before and keeps its own definition
/// identity, so older chapters stay reproducible for their tests.
/// </summary>
public enum TinyFarmChapter
{
    /// <summary>Gate A: garden, broth, Old Burrow, sleep and your own harvest.</summary>
    Opening,

    /// <summary>A2: the stove, recipes, experiments and rock salt.</summary>
    Crafting,

    /// <summary>A3: the shipping chest.</summary>
    Shipping,

    /// <summary>A4: Mara's supper, the river road, mushrooms and mint.</summary>
    Supper,
    Calendar,
    Economy,
    Fields,
    Giants,
    Fair,
    Village,
}

/// <summary>Small-game application policy; all world changes go through the simulation host.</summary>
public sealed partial class TinyFarmGame : IDisposable
{
    private readonly TinyFarmInputController controls = new();
    private readonly TinyFarmUiFlow uiFlow = new();
    private readonly TinyFarmAudioProjector audioProjector = new();
    private readonly TinyFarmVisualEffectProjector effectProjector = new();
    private readonly ISaveStore store;
    private SceneId? effectsScene;
    private bool completionShown;
    private bool supperShown;
    private Task? pendingSave;
    private Task<LoadedSaveCandidate>? pendingLoad;

    /// <param name="authored">A specific world instead of the chapter's start (tests and tools).</param>
    public TinyFarmGame(ISaveStore store, TinyFarmChapter chapter = TinyFarmChapter.Supper, TinyFarmAuthoredWorld? authored = null)
    {
        this.store = store;
        Chapter = chapter;
        Definitions = authored?.Definitions ?? LoadDefinitions(chapter);
        TinyFarmState initial = authored?.State ?? StartState(chapter, Definitions);
        Host = new TinyFarmSimulationHost(new TinyFarmSession(initial, Definitions), Definitions,
            rates: new TinyFarmSimulationRates(NormalRealSecondsPerGameMinute: 1));
        Dialogue = new TinyFarmDialogueCoordinator(Host);
        Persistence = new TinyFarmDeliverancePersistence(Host, Definitions, store, dialogue: Dialogue);
        LiveInspection = new TinyFarmOblivionLiveSurfaces(Host);
        MenuSaveAvailable = HasSave;
        Menus = new TinyFarmMenus(() => UiScope);
    }

    public TinyFarmChapter Chapter { get; }
    public TinyFarmDefinitions Definitions { get; }
    public TinyFarmSimulationHost Host { get; }
    public TinyFarmDialogueCoordinator Dialogue { get; }
    public TinyFarmDeliverancePersistence Persistence { get; }
    public TinyFarmOblivionLiveSurfaces LiveInspection { get; }
    public TinyFarmState State => Host.Session.State;
    public TinyFarmScreen Screen => uiFlow.Screen;
    public UiStateScope UiScope => uiFlow.Scope;
    public IReadOnlyList<TinyFarmScreen> UiPath => uiFlow.Path;
    public string Status { get; private set; } = "A note from Mara: let us make this place feel like home.";
    public bool ShouldQuit { get; private set; }
    public TinyFarmPresentationPreferences Presentation { get; } = new();
    public TinyFarmMenus Menus { get; }
    public bool CapturesGameplay => Screen != TinyFarmScreen.Playing || Dialogue.IsActive;
    public EffectRuntime Effects { get; private set; } = NewEffects();
    public Queue<AudioCue> PendingAudio { get; } = new();
    public int AcceptedActions { get; private set; }
    public int RejectedActions { get; private set; }
    public int EffectEvents { get; private set; }
    public int AudioEvents { get; private set; }
    public int FeedbackEpoch { get; private set; }
    private string SaveSlot => Chapter switch
    {
        TinyFarmChapter.Calendar => "sleeping-spring-f2",
        TinyFarmChapter.Economy => "sleeping-spring-f3",
        TinyFarmChapter.Fields => "sleeping-spring-f4",
        TinyFarmChapter.Giants => "sleeping-spring-f5",
        TinyFarmChapter.Village => "sleeping-spring-v2",
        TinyFarmChapter.Fair => "sleeping-spring-f6",
        TinyFarmChapter.Supper => "sleeping-spring-a4",
        TinyFarmChapter.Shipping => "sleeping-spring-a3",
        TinyFarmChapter.Crafting => "sleeping-spring-a2",
        _ => "sleeping-spring-gate-a",
    };
    public bool HasSave => store.ExistsAsync(SaveSlot).GetAwaiter().GetResult();
    public bool SaveInProgress => pendingSave is not null;
    public bool LoadInProgress => pendingLoad is not null;

    public ActionMapId[] Contexts
    {
        get
        {
            if (NamingAnimal || IsAgentMenu && Menus.SearchFocused)
            {
                return [GameControls.System, GameControls.TextEntry];
            }
            if (Dialogue.IsActive)
            {
                return [GameControls.System, GameControls.Dialogue];
            }
            if (CapturesGameplay)
            {
                return [GameControls.System, GameControls.Shortcuts, GameControls.Ui];
            }
            return [GameControls.System, GameControls.Shortcuts, GameControls.Gameplay];
        }
    }

    public bool ShowingSupper => Dialogue.Presentation?.OperationId == "mara.supper-thanks";

    public bool IsAgentMenu => Screen is TinyFarmScreen.Inventory or TinyFarmScreen.Stats;
    public bool IsModalMenu => IsAgentMenu || Screen is TinyFarmScreen.Crafting or TinyFarmScreen.Title or TinyFarmScreen.Container or TinyFarmScreen.Fields or TinyFarmScreen.Giants or TinyFarmScreen.Fair or TinyFarmScreen.Friends or TinyFarmScreen.Trade or TinyFarmScreen.Lane or TinyFarmScreen.Ferry or TinyFarmScreen.Almanac or TinyFarmScreen.Nursery or TinyFarmScreen.Wool or TinyFarmScreen.Barn or TinyFarmScreen.Pasture or TinyFarmScreen.Glass or TinyFarmScreen.Feast or TinyFarmScreen.Cellar;

    public void Start()
    {
        if (Screen == TinyFarmScreen.Title)
        {
            ShowOpeningStatus();
        }
        uiFlow.ReturnTo(TinyFarmScreen.Playing);
    }

    private string TurnipDishName => State.Version >= TinyFarmState.CraftingSaveVersion ? "Turnip Soup" : "turnip broth";

    /// <summary>The first hint of a fresh game.</summary>
    public void ShowOpeningStatus()
    {
        Status = State.Version >= TinyFarmState.CalendarSaveVersion
            ? $"A turnip is ready. Cook {TurnipDishName} at home. Five more seed packets await in the chest."
            : $"A turnip is ready. Harvest it, make {TurnipDishName} at home, then follow the path to Old Burrow.";
    }

    /// <summary>Show the title backdrop again (for example after the host returns to its title menu).</summary>
    public void ShowTitle()
    {
        uiFlow.Reset(TinyFarmScreen.Title);
    }

    public void Dispose()
    {
        uiFlow.Dispose();
    }

    public void Handle(InputFrame input)
    {
        Presentation.Handle(input);
        if (NamingAnimal)
        {
            if (input.WasPressed(GameControls.UiCancel))
            {
                FinishAnimalName(cancel: true);
            }
            else if (input.WasPressed(GameControls.UiSearchFinish))
            {
                FinishAnimalName(cancel: false);
            }
            return;
        }
        if (IsAgentMenu && Menus.SearchFocused)
        {
            if (input.WasPressed(GameControls.UiSearchFinish) || input.WasPressed(GameControls.UiCancel))
            {
                Menus.SearchFocused = false;
            }
            return;
        }
        if (input.WasPressed(GameControls.Save) && Screen != TinyFarmScreen.Title)
        {
            BeginSave();
            return;
        }
        if (input.WasPressed(GameControls.Load))
        {
            if (Screen == TinyFarmScreen.Title && !MenuSaveAvailable)
            {
                Status = "No saved game yet. Choose New Game to begin.";
                return;
            }
            BeginLoad();
            return;
        }
        if (Screen != TinyFarmScreen.Playing && input.WasPressed(GameControls.Quit))
        {
            if (SaveInProgress || LoadInProgress)
            {
                Status = "Wait for the checkpoint operation before quitting.";
                return;
            }
            ShouldQuit = true;
            return;
        }
        if (Dialogue.IsActive)
        {
            if (controls.MapDialogue(input) is TinyFarmDialogueAction action)
            {
                ApplyDialogue(action);
            }
            return;
        }
        if (CapturesGameplay)
        {
            HandleMenuInput(input);
            return;
        }
        if (input.WasPressed(GameControls.Interact) && TinyFarmNaturalist.NearRowan(State))
        {
            OpenAlmanac();
            GuideIndex = 0;
            return;
        }
        if (input.WasPressed(GameControls.Interact) && (TryOpenNursery() || TryGuildAction() || TryHunt() || TryOpenWool() || TryOpenBarn() || TryOpenPasture()))
        {
            return;
        }
        if (TinyFarmCellar.Enabled(State) && (input.WasPressed(GameControls.Cellar)
            || input.WasPressed(GameControls.Interact) && (NearbyCrock is not null || NearbyTree is not null || AtPress || VaultStation is not null
                || NearbyWorkbench is not null || NearbyDairy is not null)))
        {
            OpenCellar();
            if (input.WasPressed(GameControls.Interact) && NearbyDairy is int station)
            {
                OpenDairy();
                DairyStation = station;
            }
            return;
        }
        if (TinyFarmFeast.Enabled(State) && (input.WasPressed(GameControls.Feast)
            || input.WasPressed(GameControls.Interact) && AtSupperTable))
        {
            OpenFeast();
            return;
        }
        if (TinyFarmGlass.Enabled(State) && (input.WasPressed(GameControls.Glass)
            || input.WasPressed(GameControls.Interact) && AtGlassDoor))
        {
            OpenGlass();
            return;
        }
        if (TinyFarmExchange.Enabled(State) && input.WasPressed(GameControls.Almanac))
        {
            OpenAlmanac();
            return;
        }
        if (TinyFarmFerry.Enabled(State) && (input.WasPressed(GameControls.Ferry)
            || input.WasPressed(GameControls.Interact) && TinyFarmFerry.AtPier(State)))
        {
            // Interact again to skip the first approach and meet the pilot.
            FerryApproach = 0;
            OpenFerry();
            return;
        }
        if (input.WasPressed(GameControls.Lane) && TinyFarmLane.Enabled(State))
        {
            OpenLane();
            return;
        }
        if (input.WasPressed(GameControls.Trade) && TinyFarmCommerce.Enabled(State))
        {
            OpenTrade();
            return;
        }
        if (input.WasPressed(GameControls.Friends) && Chapter == TinyFarmChapter.Village)
        {
            OpenFriends();
            return;
        }
        if (input.WasPressed(GameControls.Fair) && State.Slice?.Fair is not null
            && (State.CurrentScene == TinyFarmSceneIds.Farm || TinyFarmFestival.InSquare(State)
                || Definitions.Contests.Events.Any(row => row.Event.Venue == State.CurrentScene)))
        {
            OpenFair();
            return;
        }
        if (input.WasPressed(GameControls.Giants) && State.Version >= TinyFarmState.GiantSaveVersion
            && State.CurrentScene == TinyFarmSceneIds.Farm)
        {
            OpenGiants();
            return;
        }
        if (HandleFieldControls(input))
        {
            return;
        }
        if (input.WasPressed(GameControls.CycleSeed))
        {
            CycleSeed();
        }
        UpdateGardenCursor(input);
        foreach (TinyFarmInputCommand command in controls.Map(input))
        {
            switch (command)
            {
                // Movement is sampled below and reduced at the host's fixed cadence.
                case SubmitGameIntent { Intent: SpatialMoveIntent }:
                    break;
                case SubmitGameIntent submit:
                    Execute(ApplyGardenCursor(submit.Intent));
                    break;
                case TogglePauseCommand:
                    OpenPause();
                    break;
                case ToggleInventoryCommand:
                    OpenInventory(false);
                    break;
                case ToggleStatsCommand:
                    OpenStats(false);
                    break;
            }
            if (CapturesGameplay)
            {
                break;
            }
        }
        if (!CapturesGameplay)
        {
            var direction = input.GetAxis2(GameControls.Move);
            if (input.WasPressed(GameControls.Sword))
            {
                Execute(new SwordIntent());
            }
            if (input.WasPressed(GameControls.Dodge))
            {
                Execute(new DodgeIntent(Math.Sign(direction.X), -Math.Sign(direction.Y)));
            }
            if (input.WasPressed(GameControls.Eat))
            {
                Execute(QuickMeal());
            }
            if (input.WasPressed(GameControls.Sleep))
            {
                Execute(new SleepIntent());
            }
        }
    }

    public void Advance(TimeSpan elapsed, InputFrame input, bool focused)
    {
        CompletePendingPersistence();
        bool playing = !CapturesGameplay && focused;
        if (playing && FerryApproach > 0)
        {
            // The last minute of a sailing must not expire during the docking shot.
            FerryApproach = Math.Max(0, FerryApproach - elapsed.TotalSeconds);
            playing = false;
            if (FerryApproach == 0 && State.Minute % 1440 == TinyFarmFerry.Departure - 1)
            {
                OpenFerry();
            }
        }
        if (!playing)
        {
            ChargeSeconds = 0;
        }
        Host.Execute(new SetSimulationModeCommand(playing ? TinyFarmSimulationMode.Playing : TinyFarmSimulationMode.Paused));
        var move = input.GetAxis2(GameControls.Move);
        int x = playing ? Math.Sign(move.X) : 0;
        int y = playing ? -Math.Sign(move.Y) : 0;
        Host.SetPlayerMovement(x, y);
        TinyFarmHostAdvanceResult advanced = Host.AdvanceHostTime(elapsed);
        SynchronizeScene();
        if (playing)
        {
            IntentResult[] feedback = advanced.Results.Where(result =>
                (result.Envelope.Intent is not SliceTickIntent || result.Events.Count > 0) && (result.Envelope.Intent is not SpatialMoveIntent
                || result.Envelope.Actor == TinyFarmIds.Player
                && result.Envelope.Sequence % 12 == 0)).ToArray();
            ProjectFeedback(feedback);
            if (Chapter == TinyFarmChapter.Village && advanced.WorldMinutesAdvanced > 0)
            {
                RingChapelBell(advanced.WorldMinutesAdvanced);
            }
            Effects.Update(elapsed);
            if (Remark is not null)
            {
                remarkSeconds -= elapsed.TotalSeconds;
                var speaker = State.ActorScene(Remark.Speaker);
                var player = State.ActorScene(TinyFarmIds.Player);
                const long range = 3L * ScenePosition.UnitsPerTile;
                if (remarkSeconds <= 0 || speaker.Scene != player.Scene
                    || speaker.WorldPosition.SquaredDistance(player.WorldPosition) > range * range)
                {
                    Remark = null;
                }
            }
            if (State.Slice is not null && advanced.Results.Any(result => result.Events.Any(item => item.Kind == GameEventKind.PlayerReturnedForRest)))
            {
                if (Save())
                {
                    Status = ArrivalNews() ?? "Night brought you home. Rested, saved, and ready for a new morning.";
                }
            }
            else if (advanced.WorldMinutesAdvanced > 0 && TinyFarmFeast.DueToday(State)
                && State.Minute % 1440 - advanced.WorldMinutesAdvanced < TinyFarmFeast.Closes
                && State.Minute % 1440 >= TinyFarmFeast.Closes)
            {
                Status = $"Bram saved your places for {TinyFarmCalendar.Date(TinyFarmFeast.Next(State))}.   /   Z   Invitation";
            }
            else if (State.Slice is not null && State.Minute % 1440 == 1290
                && advanced.WorldMinutesAdvanced > 0)
            {
                Status = "Evening is settling. At 22:00 you will return home for rest.";
            }
        }
        CheckCompletion();
    }

    private string? ArrivalNews()
    {
        if (State.Slice?.Pasture is { Gate: 0 } yard && yard.Visit == TinyFarmCommerce.Today(State))
        {
            return "Hilda brought a hinge!   /   Meet her at the old gate on the west side of the farm.";
        }
        if (TinyFarmFeast.DueToday(State))
        {
            return "The guests arrive today!   /   Z   Light the lanterns in Willowmere Square from 16:00 until 21:00.";
        }
        if (State.Slice?.Lane is not LaneProgress lane)
        {
            return NurseryNews() ?? GuildNews() ?? CellarNews() ?? WoolNews() ?? CoopNews();
        }
        int today = TinyFarmCommerce.Today(State);
        bool iona = lane.Orchard?.Opens == today;
        bool corin = lane.Harbour?.Opens == today;
        if (!iona && !corin)
        {
            return NurseryNews() ?? GuildNews() ?? CellarNews() ?? WoolNews() ?? CoopNews();
        }
        string names = iona ? "Iona" : "Corin";
        if (iona && corin)
        {
            names = "Iona and Corin";
        }
        return $"{names} moved into East Lane! Visit Willowmere. Progress saved.";
    }

    public TinyFarmStepResult Execute(GameIntent intent)
    {
        if (intent is SelectHotbarSlotIntent or SelectSeedIntent or PlantIntent or HarvestIntent or WaterIntent or SowGiantIntent)
        {
            selectedBed = null;
        }
        int rank = TinyFarmFields.Skill(State).Rank;
        var previousFriends = State.Slice?.Friends;
        var previousFerry = State.Slice?.Ferry;
        TinyFarmStepResult step = Host.ExecuteIntent(intent);
        SynchronizeScene();
        ProjectFeedback(step.Results);
        IntentResult result = step.Results.First();
        if (result.Status == IntentResultStatus.Rejected)
        {
            RejectedActions++;
        }
        else
        {
            AcceptedActions++;
        }
        Remark = null;
        Dialogue.TryBeginFrom(step);
        Status = DescribeResult(intent, result, previousFriends);
        FerryConversation(previousFerry);
        if (State.Slice is not null && result.Status == IntentResultStatus.Accepted
            && result.Events.Any(item => item.Kind == GameEventKind.DayStarted))
        {
            if (Save())
            {
                Status = ArrivalNews() ?? (result.Events.Any(item => item.Kind == GameEventKind.CropAdvanced)
                    ? "Your garden grew overnight. Rest saved your progress."
                    : "A new morning. Rest saved your progress.");
            }
        }
        ApplyCraftingFeedback(intent, result);
        if (State.Slice?.Fields is not null && TinyFarmFields.Skill(State).Rank > rank)
        {
            Status = (rank + 1) switch
            {
                1 when State.Version >= TinyFarmState.GiantSaveVersion => "Farming 1! Hold G for a row of three. Press V to breed giant seeds.",
                1 => "Farming 1! Hold G for a row of three. Use 1 to water or 2 to till.",
                3 => "Farming 3! Hold G for a full second to reach a 3 x 3 area.",
                5 => "Farming 5! Charged tools now cost 1 less SP.",
                _ => $"Farming {rank + 1}! " + Status
            };
        }
        ApplyContainerFeedback(result);
        CheckCompletion();
        return step;
    }

    public void ApplyDialogue(TinyFarmDialogueAction action)
    {
        bool wasTalking = Dialogue.IsActive;
        Dialogue.Apply(action);
        if (Chapter == TinyFarmChapter.Village && wasTalking && !Dialogue.IsActive
            && action != TinyFarmDialogueAction.Cancel)
        {
            // Keep the quest and fair dialogue intact. Show personal news on the way out.
            Remark = RememberedGreeting(TinyFarmIds.Mara);
            remarkSeconds = 7;
            Status = FriendshipHint(TinyFarmIds.Mara);
        }
        CheckCompletion();
    }

    private string DescribeResult(GameIntent intent, IntentResult result, IReadOnlyList<Friendship>? previousFriends)
    {
        if (result.Status == IntentResultStatus.Rejected)
        {
            return result.Reason switch
            {
                IntentReason.NoToolTargets => "No targets. Face clear grass with 2 or dry planted beds with 1.",
                IntentReason.SoilResting => "Clover is restoring this bed. Check F for the return date.",
                IntentReason.InsufficientSpirit when intent is ChargeIntent or FieldIntent => "Eat or rest to recover SP.",
                IntentReason.FieldUnavailable => "Check the field journal with F for the requirements.",
                IntentReason.UncultivableGround => "Find clear grass south of the path or west of the house. Face a green square and use K.",
                IntentReason.PlotOccupied when State.SelectedHotbarSlot == TinyFarmCultivation.HoeSlot
                    => "A plant is growing here. Harvest the whole bed before lifting it.",
                IntentReason.PlotOccupied => "No room there. Try another spot or till a bed with 2 + K.",
                IntentReason.MissingIngredient => "Broth needs one turnip. Harvest the cream bulb in your garden.",
                IntentReason.WrongWeapon or IntentReason.MissingSword => "Equip your sword in I / Equipment before striking. Finish an active dodge first.",
                IntentReason.MissingAxe => "Equip your axe in I / Equipment, then use tool 3 beside a tree.",
                IntentReason.WrongLocation when TinyFarmLane.Enabled(State) && State.CurrentScene == TinyFarmSceneIds.Town
                    => "Cottage closed. Press L to check East Lane projects and move-in dates.",
                IntentReason.WrongLocation when intent is SleepIntent => "Rest beside your bed at home.",
                IntentReason.WrongLocation => "This road is closed for now. Follow the woodland path east.",
                IntentReason.SupperNotReady => "A few supper jobs remain. Your journal shows what is missing.",
                IntentReason.InventoryFull => "Your pockets are full. Leave goods at the shipping chest, then try again.",
                IntentReason.ItemNotOwned when intent is PlantIntent => "Out of seeds. Visit the shipping chest beside the fence to get more.",
                IntentReason.SelectedBindingUnavailable when State.SelectedHotbarSlot == 1 && TinyFarmSupper.IsAuthored(Definitions)
                    => "Out of seeds. Visit the shipping chest beside the fence to get more.",
                _ => "Move closer and face the object. E interacts; K uses your selected tool.",
            };
        }
        if (intent is SleepIntent)
        {
            return "Morning. Watered crops have grown. Your garden is waiting.";
        }
        if (intent is EatIntent && result.Status == IntentResultStatus.Accepted)
        {
            if (result.Events.FirstOrDefault()?.Product is ProductId food)
            {
                int guard = TinyFarmGuild.Progress(State).Guard;
                string extra = guard == 0 ? "" : $"   /   Guard {guard}";
                return Definitions.Item(food).Name + " eaten." + extra;
            }
            return "Warm broth restores health. Ready for another try.";
        }
        if (result.Events.Any(item => item.Kind == GameEventKind.RecipeLearned && item.Recipe == TinyFarmIds.SauteedHenOfTheWoodsRecipe))
        {
            return "Supper with Mara: the river road is open. Mushrooms, mint and a seed for tomorrow.";
        }
        GameEvent? last = result.Events.LastOrDefault();
        if (Chapter == TinyFarmChapter.Village && !Dialogue.IsActive
            && last?.Kind == GameEventKind.Conversation && last.Target is ActorId speaker)
        {
            bool alreadyTalked = previousFriends?.Any(row => row.Villager == speaker
                && row.TalkDay == TinyFarmFriendships.Today(State)) == true;
            Remark = alreadyTalked || TinyFarmFestival.Playing(State)
                ? Greet(speaker) : RememberedGreeting(speaker) ?? Greet(speaker);
            remarkSeconds = 7;
            if (Remark is not null && speaker != TinyFarmIds.Sela)
            {
                return FriendshipHint(speaker);
            }
        }
        if (last?.Kind == GameEventKind.RibbonAwarded)
        {
            return $"{State.Slice!.Fair!.Last!.Ribbon} ribbon! The village paid {last.Amount}c for your giant.";
        }
        if (last?.Kind == GameEventKind.RequestFilled)
        {
            return $"Request delivered to {State.Actor(last.Target!.Value).Name}. You earned {last.Amount}c.";
        }
        if (intent is DisplayGiantIntent display)
        {
            return display.Show ? "On the fair stand. Protected from shipping." : "Taken off the stand. Still safe from shipping.";
        }
        if (last?.Kind == GameEventKind.Conversation && last.Target == TinyFarmIds.Sela
            && State.CurrentScene == TinyFarmSceneIds.GeneralStore)
        {
            return "Sela   /   M for today's shelves and produce prices.";
        }
        if (last?.Kind == GameEventKind.Conversation && last.Target == TinyFarmIds.Sela
            && State.Slice?.Fair is not null && State.CurrentScene == TinyFarmSceneIds.Farm)
        {
            return SelaGreeting();
        }
        if (last?.Kind == GameEventKind.GiantHarvested && last.Item is ItemId id)
        {
            return $"{State.Item(id).Name} weighs {TinyFarmGiants.Weight(last.Amount)}! Safe in storage. V to inspect.";
        }
        if (intent is SowGiantIntent sow)
        {
            return $"Giant {sow.Crop.Value} planted. E waters the whole bed. V tracks its growth.";
        }
        if (intent is BreedGiantIntent breed)
        {
            return $"One giant {breed.Crop.Value} seed is ready. Sow it in an empty bed.";
        }
        if (intent is MarkSpecimenIntent mark)
        {
            return mark.Ship ? "Marked for sale. Only specimens in the chest sell at 09:00." : "Protected from sale, even in the chest.";
        }
        GameEvent? picked = result.Events.FirstOrDefault(item => item.Kind == GameEventKind.CropHarvested);
        if (picked?.Crop is CropId harvested && (harvested != TinyFarmIds.TurnipCrop || picked.Amount > 2))
        {
            CropDefinition crop = Definitions.Crop(harvested);
            int price = TinyFarmMarket.NextPrice(State, Definitions.Item(crop.HarvestItemId));
            string message = $"{CropName(harvested)} x{picked.Amount}. Ships for {price * picked.Amount}c.";
            if (picked.Cell is int cell && State.FarmPlots.Single(bed => bed.Id == picked.Plot).PlantAt(cell) is FarmPlant plant)
            {
                message += $" {crop.Picks - plant.Harvests} more to grow.";
            }
            if (TinyFarmExchange.Imported(harvested))
            {
                message += " U to save seed.";
            }
            if (last?.Kind == GameEventKind.RecipeLearned && last.Recipe is CookingRecipeId recipe)
            {
                message += $" Learned {Definitions.Item(Definitions.CookingRecipe(recipe).OutputProduct).Name}.";
            }
            return message;
        }
        if (last?.Kind == GameEventKind.SeedSelected && Packet.Seasons is CropSeasons seasons)
        {
            string fast = seasons.AlsoFavoured is FarmSeason second ? $"{seasons.Favoured} & {second}" : seasons.Favoured.ToString();
            return $"{CropName(Packet.Id)}  /  {Packet.GrowthDays} base days  /  +50% {fast}  /  -33% {seasons.Slow}";
        }
        return last?.Kind switch
        {
            GameEventKind.DayStarted => "Morning. Watered crops have grown. Your garden is waiting.",
            GameEventKind.HotbarSlotSelected when State.SelectedHotbarSlot == TinyFarmCultivation.HoeSlot
                => "Face a dot south of the path or west of home. K tills or lifts an empty bed.",
            GameEventKind.HotbarSlotSelected when State.SelectedHotbarSlot == 1
                => "K fills the next spot. Choose a specific spot with Q or a right stick click.",
            GameEventKind.BedTilled => "Four spots ready. Select seeds with 1, then press K for each planting.",
            GameEventKind.BedLifted => "Bed lifted. You can till the grass here again.",
            GameEventKind.ToolCharged => $"Charged tool reached {last.Amount} beds.",
            GameEventKind.FieldTended when intent is FieldIntent field => FieldFeedback(field.Action),
            GameEventKind.PlotWatered => "All four spots are watered for today. Sleep at home to grow your crops.",
            GameEventKind.SceneEntered => OpeningSceneStatus(),
            GameEventKind.CropPlanted => PlantingFeedback(result.Events.Last().Plot),
            GameEventKind.CropHarvested when TinyFarmSupper.IsComplete(State) => "Two turnips. Cook soup at home or ship them in the chest by the fence.",
            GameEventKind.CropHarvested when State.Slice?.OwnHarvest == true => $"A turnip of your own. Cook {TurnipDishName} at home.",
            GameEventKind.CropHarvested => $"Starter turnip harvested. Bring it to the house stove for {TurnipDishName}.",
            GameEventKind.RecipeCooked => "One turnip, one broth. R eats it when you need health.",
            GameEventKind.EnemyDefeated => "Old Burrow is quiet again. One fewer uninvited dinner guest.",
            _ => Status,
        };
    }

    private string OpeningSceneStatus()
    {
        if (State.CurrentScene == TinyFarmNursery.Common)
        {
            return "Willow Common   /   E   Nursery and family register     South   Old Pasture";
        }
        if (State.CurrentScene == TinyFarmWoodland.Wood)
        {
            if (TinyFarmWild.OnFoot(State))
            {
                return "Whisper Wood   /   E to gather   /   South to the glade. Bring a hog from Spinner's Green for truffles.";
            }
            return "Whisper Wood   /   E near a mound to read the scent. E again to dig once. South to return.";
        }
        if (State.CurrentScene == TinyFarmWild.Glade)
        {
            return "E by Rowan to study   /   U   Field guide   /   North to Whisper Wood   /   South to Riverside";
        }
        if (State.CurrentScene == TinyFarmWool.Green)
        {
            return "E   Animal book   /   East basket   Hunt with your hog   /   South path home";
        }
        if (State.CurrentScene == TinyFarmBarn.Yard)
        {
            return "Barnyard   /   E   Stall book     X inside for paddocks   /   South path home";
        }
        if (State.CurrentScene == TinyFarmPasture.Meadow)
        {
            return State.Slice?.Pasture is { Coop: > 0 }
                ? "NW   Lamb for nursery   /   West   Wheel   /   E   Henhouse   /   East   Barnyard"
                : "The Old Pasture   /   E   Repair the henhouse   /   South path home";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Farm && State.Slice?.Pasture is { Gate: 0 })
        {
            return "Hilda is waiting at the west gate.   /   E   Meet her there with 1 wood or 4 coins.";
        }
        if (State.CurrentScene == TinyFarmVine.Room)
        {
            return "The Orchard   /   E beside a planting spot   /   TAB   Fruit book   /   Gate to farm";
        }
        if (State.CurrentScene == TinyFarmBrewing.Room)
        {
            return "E   Press on the left   /   Vats   /   Purple door on the right for barrels and racks";
        }
        if (State.CurrentScene == TinyFarmVault.Room)
        {
            return "Reserve vault   /   E beside a rack or barrel   /   TAB   Vault book   /   Stairs to vats";
        }
        if (State.CurrentScene == TinyFarmCellar.Room)
        {
            if (NearbyDairy is not null)
            {
                return "E   Milk & Rennet   /   Culture pots on the left, cheese press on the right";
            }
            return "Cellar   /   Snowflake door on the left   /   E at a crock   /   Wheat door for brewing";
        }
        if (State.CurrentScene == TinyFarmMaster.Room)
        {
            return "Cool chamber   /   E at the bench, tools or bath   /   TAB   Cellarmaster   /   Stairs out";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Residence && TinyFarmCellar.Enabled(State))
        {
            return "B by the bed   /   E at the stove or the east hatch   /   TAB   Cellar book";
        }
        if (TinyFarmFeast.Ready(State) && State.Slice!.Feast is not { Hosted: > 0 }
            && (State.CurrentScene == TinyFarmSceneIds.Farm || State.CurrentScene == TinyFarmSceneIds.Town))
        {
            return State.Slice.Feast is null
                ? "Bram saved you a seat.   /   Z   Plan a feast   /   O   Glass Gardens"
                : $"Z   Supper in Willowmere Square   /   {TinyFarmCalendar.Date(TinyFarmFeast.Next(State))}   16:00 - 21:00";
        }
        if (TinyFarmGlass.Invited(State) && State.CurrentScene == TinyFarmSceneIds.Farm)
        {
            return State.Slice?.Glass is null
                ? "A crate from Fern Isle!   /   O   Read Nima's plans for the Glass Gardens."
                : "O   Glass Gardens and curing tray   /   U   Almanac   /   F   Fields";
        }
        if (State.CurrentScene == TinyFarmFerry.Landing)
        {
            if (State.Slice?.Exchange?.Pending is { } parcel && TinyFarmExchange.Ready(State, parcel))
            {
                return "Willow Landing   /   A letter from Amaru is waiting. Press U at the pier.";
            }
            if (TinyFarmFerry.AtPier(State) && TinyFarmHarbour.Unlocked(State))
            {
                return "Willow Landing   /   TAB   Cellar orders     U   Amaru     E   Ferry trade";
            }
            if (TinyFarmExchange.Visiting(State))
            {
                return "Willow Landing   /   U   Meet Amaru by the pier     E   Trade with Zora";
            }
            return "Willow Landing   /   E by the pier. Y for the ferry log. West to East Lane.";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Town)
        {
            if (TinyFarmFestival.Playing(State))
            {
                return $"{TinyFarmFestival.Season(State).Title}   /   H   Activities   /   H then X   Livestock     TAB   Grand Vintage";
            }
            return "Willowmere   /   M  Jobs    L  East Lane    Y  Ferry    Butcher by south gate    Farm west";
        }
        if (State.CurrentScene == TinyFarmGuild.Yard)
        {
            return "Smoke yard   /   E   Check both fires and pack rations     South   Shop";
        }
        if (State.CurrentScene == TinyFarmProvisioner.Shop)
        {
            return "M   Butcher or Guild   /   P   Visit Hilda   /   East banner   Smoke yard   /   Open 08:00 - 18:00";
        }
        if (State.CurrentScene == TinyFarmLane.Orchard.Home)
        {
            return "Orchard Cottage   /   Iona keeps her seed books by the window.";
        }
        if (State.CurrentScene == TinyFarmLane.Harbour.Home)
        {
            return "Harbour Cottage   /   Corin's old cabin door is a workbench now.";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Tavern)
        {
            if (TinyFarmKitchen.Open(State))
            {
                return "Copper Kettle   /   TAB   Host tasting     U   Table with Bram     M   Menu     P   Gifts";
            }
            return "Copper Kettle   /   TAB   Host tasting     M   Tavern menu     P   Gifts";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Chapel)
        {
            return "Bell Chapel   /   Three candles burn beneath the blue glass.";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Mill)
        {
            return "Willow Mill   /   M for milling and Ada's forge. Wheat at Sela's.";
        }
        if (State.CurrentScene == TinyFarmSceneIds.GeneralStore)
        {
            return "Sela's Store   /   M to buy supplies or sell produce. Seed orders at home, too.";
        }
        if (State.CurrentScene == TinyFarmSceneIds.DungeonEntrance)
        {
            if (TinyFarmGuild.Enabled(State))
            {
                return "Old Burrow   /   J   Sword     Space   Dodge     E   Bell and pheasant trap after clearing";
            }
            return "Watch the amber jump line. Dodge sideways; strike while the slime recovers.";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Overworld)
        {
            return TinyFarmSupper.IsRequested(State)
                ? "Cross the bridge. Follow the lower path to the blue wave sign for Riverside."
                : "Follow the path across the bridge, then north to Old Burrow.";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Riverside)
        {
            if (TinyFarmWild.Enabled(State))
            {
                return TinyFarmSupper.IsComplete(State)
                    ? "E to gather   /   North to Bramble Glade. Rested patches give double after rain."
                    : "E for mint and hen-of-the-woods. North sign to Bramble Glade and Whisper Wood.";
            }
            return TinyFarmSupper.IsComplete(State)
                ? "Pick hen-of-the-woods by the water. It grows back each morning."
                : "Hen-of-the-woods grows by the water. Gather wild mint on the bank with E.";
        }
        if (State.CurrentScene == TinyFarmSceneIds.Residence)
        {
            return State.Version >= TinyFarmState.CraftingSaveVersion
                ? "Your bed is on the rug. Use E at the stove or B beside your bed."
                : "The stove cooks broth. Your bed is beside the south wall.";
        }
        if (TinyFarmSupper.CanRequest(State, Definitions))
        {
            return $"Talk to Mara about supper. Find her at {MaraLocation}.";
        }
        return TinyFarmSpring.IsRestored(State)
            ? SpringWaterHint()
            : "Home again. Watered crops grow after a night's rest.";
    }

    /// <summary>
    /// When hosted by the game shell, checkpoint saves (sleeping, being brought home at night) are handed to the shell
    /// instead of TinyFarm's own save slots. Return true when the checkpoint was accepted.
    /// </summary>
    public Func<bool>? CheckpointHost { get; set; }

    public bool Save(string? slot = null)
    {
        if (Host.Session.HasActiveCombat)
        {
            Status = "Finish the swing before saving.";
            return false;
        }
        if (CheckpointHost is not null && slot is null)
        {
            return CheckpointHost();
        }
        try
        {
            // Sleep checkpoints must follow any earlier background manual save to this slot.
            Task? earlierSave = pendingSave;
            pendingSave = null;
            earlierSave?.GetAwaiter().GetResult();
            string targetSlot = slot ?? SaveSlot;
            Persistence.Deliverance.SaveAsync(targetSlot, Persistence.CaptureSave(targetSlot)).GetAwaiter().GetResult();
            MenuSaveAvailable = HasSave;
            Status = "Saved. N continues your garden and adventure from here.";
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Status = "Could not save: " + error.Message;
            return false;
        }
    }

    public bool BeginSave()
    {
        if (Host.Session.HasActiveCombat)
        {
            Status = "Finish the swing before saving.";
            return false;
        }
        if (pendingSave is not null || pendingLoad is not null)
        {
            Status = "A persistence operation is already in progress.";
            return false;
        }
        try
        {
            TinyFarmSemanticSaveSnapshot snapshot = Persistence.CaptureSnapshot();
            pendingSave = Task.Run(async () =>
            {
                SaveRequest request = Persistence.CreateSaveRequest(SaveSlot, snapshot);
                await Persistence.Deliverance.SaveAsync(SaveSlot, request).ConfigureAwait(false);
            });
            Status = "Saving in the background...";
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Status = "Could not save: " + error.Message;
            return false;
        }
    }

    public bool Load(string? slot = null)
    {
        try
        {
            string targetSlot = slot ?? SaveSlot;
            LoadedSaveCandidate candidate = Persistence.Deliverance.LoadAsync(targetSlot,
                Persistence.GetLoadDefinitions(targetSlot), Persistence.GetLoadCompatibility(targetSlot)).GetAwaiter().GetResult();
            Persistence.CommitLoadedCandidate(targetSlot, candidate);
            AfterRestore();
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Status = "Could not continue: " + error.Message;
            return false;
        }
    }

    public bool BeginLoad()
    {
        if (pendingLoad is not null || pendingSave is not null)
        {
            Status = "A persistence operation is already in progress.";
            return false;
        }
        try
        {
            pendingLoad = Persistence.Deliverance.LoadAsync(
                SaveSlot,
                Persistence.GetLoadDefinitions(SaveSlot),
                Persistence.GetLoadCompatibility(SaveSlot));
            Status = "Loading in the background...";
            return true;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Status = "Could not continue: " + error.Message;
            return false;
        }
    }

    private void CompletePendingPersistence()
    {
        if (pendingSave?.IsCompleted == true)
        {
            try
            {
                pendingSave.GetAwaiter().GetResult();
                MenuSaveAvailable = true;
                Status = "Saved. Your garden, world and conversation are safe. N continues from here.";
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Status = "Could not save: " + error.Message;
            }
            pendingSave = null;
        }

        if (pendingLoad?.IsCompleted == true)
        {
            try
            {
                LoadedSaveCandidate candidate = pendingLoad.GetAwaiter().GetResult();
                Persistence.CommitLoadedCandidate(SaveSlot, candidate);
                AfterRestore();
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                Status = "Could not continue: " + error.Message;
            }
            pendingLoad = null;
        }
    }

    /// <summary>Reset presentation after the world was replaced by a save (TinyFarm's own or the shell's).</summary>
    public void AfterRestore()
    {
        Remark = null;
        uiFlow.Reset(TinyFarmScreen.Playing);
        FerryApproach = 0;
        inspectedPatch = null;
        completionShown = State.Slice?.LoopComplete == true;
        supperShown = TinyFarmSupper.IsComplete(State);
        effectsScene = null;
        FeedbackEpoch++;
        selectedBed = null;
        Effects = NewEffects();
        PendingAudio.Clear();
        Status = "Welcome back. Everything is just where you left it.";
        SynchronizeScene();
        RestoreContainerPresentation();
    }

    private void CheckCompletion()
    {
        if (TinyFarmSupper.IsComplete(State) && !Dialogue.IsActive && !supperShown)
        {
            supperShown = true;
            Status = "Supper with Mara. Pack food for the spring crew in the chest by the fence.";
            return;
        }
        if (State.Slice is { LoopComplete: true } && !completionShown && !TinyFarmSupper.IsAuthored(Definitions))
        {
            completionShown = true;
            Status = "Home, garden, adventure. Opening loop complete. Stay a little longer.";
        }
    }

    private static TinyFarmDefinitions LoadDefinitions(TinyFarmChapter chapter) => chapter switch
    {
        TinyFarmChapter.Opening => TinyFarmSliceContent.Load(),
        TinyFarmChapter.Crafting => TinyFarmCraftingContent.Load(),
        TinyFarmChapter.Shipping => TinyFarmShippingContent.Load(),
        TinyFarmChapter.Supper => TinyFarmSupperContent.Load(),
        TinyFarmChapter.Calendar => TinyFarmCalendarContent.Load(),
        TinyFarmChapter.Economy => TinyFarmEconomyContent.Load(),
        TinyFarmChapter.Fields => TinyFarmFieldContent.Load(),
        TinyFarmChapter.Giants => TinyFarmGiantContent.Load(),
        TinyFarmChapter.Fair => TinyFarmFairContent.Load(),
        TinyFarmChapter.Village => TinyFarmWildContent.Load(),
        _ => throw new ArgumentOutOfRangeException(nameof(chapter)),
    };

    private static TinyFarmState StartState(TinyFarmChapter chapter, TinyFarmDefinitions definitions) => chapter switch
    {
        TinyFarmChapter.Opening => TinyFarmSliceContent.Start(definitions),
        TinyFarmChapter.Crafting => TinyFarmCraftingContent.Start(definitions),
        TinyFarmChapter.Shipping => TinyFarmShippingContent.Start(definitions),
        TinyFarmChapter.Supper => TinyFarmSupperContent.Start(definitions),
        TinyFarmChapter.Calendar => TinyFarmCalendarContent.Start(definitions),
        TinyFarmChapter.Economy => TinyFarmEconomyContent.Start(definitions),
        TinyFarmChapter.Fields => TinyFarmFieldContent.Start(definitions),
        TinyFarmChapter.Giants => TinyFarmGiantContent.Start(definitions),
        TinyFarmChapter.Fair => TinyFarmFairContent.Start(definitions),
        TinyFarmChapter.Village => TinyFarmVillageLife.Start(definitions),
        _ => throw new ArgumentOutOfRangeException(nameof(chapter)),
    };

    private void SynchronizeScene()
    {
        SceneId scene = State.ActorScene(TinyFarmIds.Player).Scene;
        if (effectsScene == scene)
        {
            return;
        }
        effectsScene = scene;
        Effects = NewEffects();
        if (scene != TinyFarmSceneIds.Town)
        {
            Effects.TryEmit(effectProjector.ProjectAmbience(scene), out _);
        }
    }

    private void RingChapelBell(int minutes)
    {
        var place = State.CurrentScene;
        if (place != TinyFarmSceneIds.Town && place != TinyFarmSceneIds.Farm
            && (place is not SceneId scene || !TinyFarmSceneIds.IsVillageInterior(scene)))
        {
            return;
        }
        var nell = State.ActorScene(TinyFarmVillageLife.Nell);
        var bells = Definitions.Scenes.GetAnchor(new SceneAnchorId("nell.bells"));
        if (nell.Scene != bells.Scene || nell.WorldPosition.SquaredDistance(bells.Position)
            > (long)bells.ArrivalRadiusUnits * bells.ArrivalRadiusUnits)
        {
            return;
        }
        int now = State.Minute % 1440;
        ReadOnlySpan<int> peals = [420, 720, 1080];
        foreach (int minute in peals)
        {
            if (now - minutes < minute && minute <= now)
            {
                float gain = place == TinyFarmSceneIds.Chapel ? .85f : .45f;
                var eventId = new AudioEventId($"{FeedbackEpoch}:chapel:{State.Day}:{minute}");
                PendingAudio.Enqueue(new AudioCue(eventId, TinyFarmAudioAssets.ChapelBell, AudioBusId.Sfx, Volume: gain));
                AudioEvents++;
            }
        }
    }

    private void ProjectFeedback(IReadOnlyList<IntentResult> results)
    {
        if (results.Any(result => result.Events.Any(item => item.Kind == GameEventKind.PlayerRescued)))
        {
            Status = "Caught your breath at the entrance. Try again, or retreat home for rest.";
        }
        else if (TinyFarmGuild.Enabled(State) && State.CurrentScene == TinyFarmSceneIds.DungeonEntrance)
        {
            foreach (var result in results)
            {
                foreach (var effect in result.Events)
                {
                    Status = effect.Kind switch
                    {
                        GameEventKind.GuardBlocked => TinyFarmGuild.Progress(State).Guard > 0
                            ? "Guard caught the blow. One block left."
                            : "Guard caught the blow. Dodge the next one!",
                        GameEventKind.PlayerHurt => "Slime hit!   -2 HP   /   Space to dodge",
                        GameEventKind.EnemyDefeated => "Burrow clear. Take the gel by the crystal bell and check the basket.",
                        _ => Status
                    };
                }
            }
        }
        foreach (IntentResult result in results.Where(result => result.Events.Any(item => item.Kind == GameEventKind.ShipmentCollected)))
        {
            ApplyContainerFeedback(result);
        }
        foreach (VisualEffectEvent effect in effectProjector.Project(results, State, Definitions))
        {
            if (Effects.TryEmit(effect, out _))
            {
                EffectEvents++;
            }
        }
        foreach (AudioCue cue in audioProjector.Project(results))
        {
            if (PendingAudio.Count >= 32)
            {
                PendingAudio.Dequeue();
            }
            PendingAudio.Enqueue(cue with { EventId = new AudioEventId($"{FeedbackEpoch}:{cue.EventId.Value}") });
            AudioEvents++;
        }
    }

    private static EffectRuntime NewEffects() => new(EffectCatalog.CreateSmallGameDefaults(), 256, 32);
}
