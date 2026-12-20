using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aurelian.Simulation;
using Copeland.TS.Tson;

namespace TinyFarm.Core;

public enum TinyFarmSimulationMode
{
    Paused,
    Playing,
    FastForward
}

public sealed record TinyFarmSimulationRates(
    int NormalRealSecondsPerGameMinute = 5,
    int FastForwardMultiplier = 10,
    int LocomotionHz = 60,
    int MaximumHostDeltaSeconds = 5)
{
    public static TinyFarmSimulationRates Default { get; } = new();
}

public abstract record TinyFarmSimulationCommand;

public sealed record SetSimulationModeCommand(TinyFarmSimulationMode Mode) : TinyFarmSimulationCommand;

public sealed record AdvanceMinutesCommand(int Minutes) : TinyFarmSimulationCommand;

public readonly record struct TinyFarmHostAdvanceResult(
    long HostTicksAccepted,
    long HostTicksDiscarded,
    int WorldMinutesAdvanced,
    long LocomotionStepsAdvanced,
    IReadOnlyList<IntentResult> Results,
    IReadOnlyList<NarrativeLine> Narrative);

public sealed class TinyFarmSimulationHost
{
    private readonly TinyFarmDefinitions definitions;
    private readonly TinyFarmSimulationRates rates;
    private readonly CadenceScheduler cadenceScheduler;
    private static readonly CadenceId LocomotionCadence = new("tiny-farm.locomotion");
    private static readonly CadenceId FieldCadence = new("tiny-farm.semantic-field");
    private static readonly CadenceId WorldCadence = new("tiny-farm.world-minute");
    private int playerMovementX;
    private int playerMovementY;

    public TinyFarmSimulationHost(
        TinyFarmSession session,
        TinyFarmDefinitions definitions,
        TinyFarmSimulationMode initialMode = TinyFarmSimulationMode.Paused,
        TinyFarmSimulationRates? rates = null)
    {
        Session = session ?? throw new ArgumentNullException(nameof(session));
        this.definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        this.rates = rates ?? TinyFarmSimulationRates.Default;
        ValidateRates(this.rates);
        cadenceScheduler = new CadenceScheduler(
        [
            new CadenceDefinition(
                FieldCadence,
                RationalRate.PerSecond(60),
                Order: 0),
            new CadenceDefinition(
                LocomotionCadence,
                RationalRate.PerSecond(this.rates.LocomotionHz),
                Order: 1),
            new CadenceDefinition(
                WorldCadence,
                RationalRate.EverySeconds(this.rates.NormalRealSecondsPerGameMinute),
                Order: 2)
        ], TimeSpan.FromSeconds(this.rates.MaximumHostDeltaSeconds));
        Session.EnableFixedNpcLocomotion();
        Mode = initialMode;
    }

    public TinyFarmSession Session { get; private set; }

    public TinyFarmSimulationMode Mode { get; private set; }

    public TinyFarmSimulationRates Rates => rates;
    public string CadenceConfigurationIdentity => cadenceScheduler.ConfigurationIdentity;

    public long HostUpdates { get; private set; }

    public long RenderFramesObserved { get; private set; }

    public long WorldMinutesAdvanced { get; private set; }

    public long LocomotionStepsAdvanced { get; private set; }
    public long FieldStepsAdvanced { get; private set; }
    public long PlayerLocomotionReductions { get; private set; }
    public long NpcLocomotionReductions => Session.NpcLocomotionReductionCount;
    public long AnchorArrivals => Session.AnchorArrivalCount;

    public void ObserveRenderFrame()
    {
        RenderFramesObserved++;
    }

    public void SetPlayerMovement(int deltaX, int deltaY)
    {
        if (deltaX == 0 && deltaY == 0)
        {
            playerMovementX = 0;
            playerMovementY = 0;
            return;
        }
        if (Math.Abs(deltaX) > 1 || Math.Abs(deltaY) > 1
            || Session.State.Slice is null && Math.Abs(deltaX) + Math.Abs(deltaY) != 1)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaX), "Movement must be one cardinal direction or zero.");
        }
        playerMovementX = deltaX;
        playerMovementY = deltaY;
    }

    public void CommitLoadedSession(TinyFarmSession candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        Session = candidate;
        Session.EnableFixedNpcLocomotion();
        playerMovementX = 0;
        playerMovementY = 0;
        cadenceScheduler.Reset();
    }

    public void Execute(TinyFarmSimulationCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        switch (command)
        {
            case SetSimulationModeCommand setMode:
                Mode = setMode.Mode;
                break;
            case AdvanceMinutesCommand advance:
                AdvanceMinutes(advance.Minutes);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown TinyFarm simulation command.");
        }
    }

    public TinyFarmStepResult ExecuteIntent(GameIntent intent)
    {
        if (Session.State.Slice is not null && (intent is AttackIntent
            || intent is UseSelectedIntent && Session.State.SelectedHotbarSlot == 4))
        {
            return Session.Step(new SwordIntent(), evaluateNpcDecisions: false);
        }
        if (intent is AttackIntent attack)
        {
            return Session.BeginCombatAttack(attack);
        }
        if (intent is UseSelectedIntent
            && Session.State.SelectedHotbarSlot == 4
            && TinyFarmSpatialQueries.SelectInteractionTarget(
                Session.State,
                TinyFarmIds.Player,
                definitions.Scenes)?.Enemy is EnemyId enemy)
        {
            return Session.BeginCombatAttack(new AttackIntent(enemy));
        }
        if (intent is UseSelectedIntent
            && Session.State.SelectedHotbarSlot == 4)
        {
            ActorSceneState player = Session.State.ActorScene(TinyFarmIds.Player);
            if (Session.Field.Contains(player.Scene, player.WorldPosition))
            {
                return Session.BeginEnvironmentalSwordSwing();
            }
        }
        bool evaluateNpcDecisions = intent is not SpatialMoveIntent
            and not SelectHotbarSlotIntent
            and not SetEquipmentIntent
            and not EatIntent;
        return Session.Step(intent, evaluateNpcDecisions);
    }

    public TinyFarmHostAdvanceResult AdvanceHostTime(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsed), "Host elapsed time cannot be negative.");
        }

        HostUpdates++;
        if (Mode == TinyFarmSimulationMode.Paused || elapsed == TimeSpan.Zero)
        {
            return new TinyFarmHostAdvanceResult(0, 0, 0, 0, [], []);
        }

        SimulationExecutionRate executionRate = Mode switch
        {
            TinyFarmSimulationMode.Paused => SimulationExecutionRate.Paused,
            TinyFarmSimulationMode.Playing => SimulationExecutionRate.Normal,
            TinyFarmSimulationMode.FastForward => SimulationExecutionRate.FastForward(rates.FastForwardMultiplier),
            _ => throw new InvalidOperationException($"Unknown TinyFarm simulation mode '{Mode}'.")
        };
        CadenceAdvanceResult schedule = cadenceScheduler.Advance(elapsed, executionRate);
        long locomotionBefore = LocomotionStepsAdvanced;
        int minutesBefore = checked((int)WorldMinutesAdvanced);
        var results = new List<IntentResult>();
        var narrative = new List<NarrativeLine>();

        foreach (DueWorkFact due in schedule.DueWork)
        {
            if (due.Cadence == FieldCadence)
            {
                TinyFarmStepResult? combat = Session.AdvanceFieldTick();
                FieldStepsAdvanced++;
                if (combat is not null)
                {
                    results.AddRange(combat.Results);
                    narrative.AddRange(combat.Narrative);
                }
                continue;
            }
            if (due.Cadence == LocomotionCadence)
            {
                AdvanceLocomotion(results, narrative);
                continue;
            }
            if (due.Cadence == WorldCadence)
            {
                if (Session.State.Slice is not null && Session.State.CurrentScene == TinyFarmSceneIds.DungeonEntrance)
                {
                    continue;
                }
                TinyFarmHostAdvanceResult minute = AdvanceMinutes(1);
                results.AddRange(minute.Results);
                narrative.AddRange(minute.Narrative);
                continue;
            }

            throw new InvalidOperationException($"Unknown TinyFarm cadence '{due.Cadence}'.");
        }

        return new TinyFarmHostAdvanceResult(
            schedule.HostTicksAccepted,
            schedule.HostTicksDiscarded,
            checked((int)WorldMinutesAdvanced - minutesBefore),
            LocomotionStepsAdvanced - locomotionBefore,
            results,
            narrative);
    }

    public TinyFarmHostAdvanceResult AdvanceMinutes(int minutes)
    {
        if (minutes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(minutes));
        }

        var results = new List<IntentResult>();
        var narrative = new List<NarrativeLine>();
        for (int remaining = minutes; remaining > 0; remaining--)
        {
            TinyFarmStepResult step;
            try
            {
                step = Session.Step(new WaitIntent(1));
            }
            catch (InvalidOperationException exception)
            {
                throw new InvalidOperationException(
                    $"TinyFarm simulation failed while advancing authoritative minute {Session.State.Minute + 1}.",
                    exception);
            }
            results.AddRange(step.Results);
            narrative.AddRange(step.Narrative);
        }

        WorldMinutesAdvanced += minutes;
        return new TinyFarmHostAdvanceResult(0, 0, minutes, 0, results, narrative);
    }

    public void ReplaceSession(TinyFarmSession session)
    {
        Session = session ?? throw new ArgumentNullException(nameof(session));
        Session.EnableFixedNpcLocomotion();
        cadenceScheduler.Reset();
    }

    private void AdvanceLocomotion(List<IntentResult> results, List<NarrativeLine> narrative)
    {
        LocomotionStepsAdvanced++;
        if ((playerMovementX != 0 || playerMovementY != 0)
            && (Session.State.Slice is null || Session.State.Slice.DodgeTicks == 0))
        {
            TinyFarmStepResult player = Session.AdvancePlayerLocomotion(
                playerMovementX,
                playerMovementY,
                Session.State.Slice is null ? ScenePosition.UnitsPerTile / 8 : ScenePosition.UnitsPerTile / 20);
            PlayerLocomotionReductions++;
            results.AddRange(player.Results);
            narrative.AddRange(player.Narrative);
        }

        if (Session.HasActiveNpcNavigation)
        {
            TinyFarmStepResult npc = Session.AdvanceActiveNpcLocomotionWithoutStateSnapshot();
            results.AddRange(npc.Results);
            narrative.AddRange(npc.Narrative);
        }
    }

    public TinyFarmSimulationSnapshot Snapshot()
    {
        return TinyFarmSimulationSnapshotProjector.Project(Session, definitions, Mode);
    }

    private static void ValidateRates(TinyFarmSimulationRates rates)
    {
        if (rates.NormalRealSecondsPerGameMinute <= 0
            || rates.FastForwardMultiplier <= 0
            || rates.LocomotionHz <= 0
            || rates.MaximumHostDeltaSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rates), "Simulation rates must be positive.");
        }
    }
}

public sealed record TinyFarmSimulationActorSnapshot(
    ActorId Id,
    SceneId Scene,
    ScenePosition Position,
    int Energy,
    bool IsResting,
    TinyFarmScheduleRegime Regime,
    SceneAnchorId Goal);

public sealed record TinyFarmSimulationSnapshot(
    string Version,
    TinyFarmSimulationMode SimulationMode,
    int Day,
    int Minute,
    SceneId? ActiveScene,
    IReadOnlyList<TinyFarmSimulationActorSnapshot> Actors,
    string StateHash,
    TinyFarmPlayerUiView? PlayerUi = null,
    IReadOnlyList<string>? GroundItems = null,
    string? InteractionTarget = null,
    IReadOnlyList<string>? Plots = null,
    IReadOnlyList<string>? ForageNodes = null,
    IReadOnlyList<string>? Trees = null,
    IReadOnlyList<string>? Enemies = null);

public static class TinyFarmSimulationSnapshotProjector
{
    public static TinyFarmSimulationSnapshot Project(
        TinyFarmSession session,
        TinyFarmDefinitions definitions,
        TinyFarmSimulationMode mode)
    {
        TinyFarmState state = session.State;
        TinyFarmSimulationActorSnapshot[] actors = state.Actors
            .Where(actor => !actor.IsPlayer)
            .OrderBy(actor => actor.Id.Value, StringComparer.Ordinal)
            .Select(actor =>
            {
                ActorEnergyState energy = state.EnergyFor(actor.Id);
                TinyFarmScheduleDecision decision = TinyFarmNpcSchedule.Decide(
                    definitions.Schedules,
                    actor.Id,
                    state.Minute,
                    TinyFarmNpcController.CurrentAnchor(state, actor, definitions.Scenes, definitions.Schedules),
                    energy: energy.Energy);
                ActorSceneState placement = state.ActorScene(actor.Id);
                SceneAnchorId goal = placement.Scene == state.CurrentScene
                    ? session.NavigationTargetFor(actor.Id) ?? decision.SelectedAnchor
                    : decision.SelectedAnchor;
                return new TinyFarmSimulationActorSnapshot(
                    actor.Id,
                    placement.Scene,
                    placement.WorldPosition,
                    energy.Energy,
                    energy.IsResting,
                    decision.Regime,
                    goal);
            })
            .ToArray();
        TinyFarmPlayerUiView? playerUi = state.Version >= TinyFarmState.PlayerUiSaveVersion
            ? TinyFarmPlayerUiProjector.Project(state, definitions)
            : null;
        bool hasItemActions = state.Version >= TinyFarmState.ItemActionSaveVersion;
        InteractionTarget? target = hasItemActions
            ? TinyFarmSpatialQueries.SelectInteractionTarget(state, TinyFarmIds.Player, definitions.Scenes)
            : null;
        IReadOnlyList<string>? groundItems = hasItemActions
            ? state.Items
                .Where(item => item.Owner is null && item.GroundScene is not null && item.GroundPosition is not null)
                .OrderBy(item => item.Id.Value, StringComparer.Ordinal)
                .Select(item => $"{item.Id.Value}:{item.GroundScene!.Value.Value}:{item.GroundPosition!.Value.XUnits}:{item.GroundPosition.Value.YUnits}")
                .ToArray()
            : null;
        IReadOnlyList<string>? plots = hasItemActions
            ? state.FarmPlots
                .OrderBy(plot => plot.Id.Value, StringComparer.Ordinal)
                .Select(plot => state.Slice is null
                    ? $"{plot.Id.Value}:{plot.Crop?.Value ?? string.Empty}:{plot.GrowthStage}"
                    : TinyFarmTextProjection.DescribeBed(plot))
                .ToArray()
            : null;
        IReadOnlyList<string>? forageNodes = state.Version >= TinyFarmState.ForageSaveVersion
            ? definitions.ForageNodes
                .OrderBy(node => node.Id.Value, StringComparer.Ordinal)
                .Select(node =>
                {
                    ForageNodeAvailability availability = state.ForageNode(node.Id).Availability;
                    return $"{node.Id.Value}:{node.Scene.Value}:{node.Product.Value}:{availability}:{node.Position.XUnits}:{node.Position.YUnits}";
                })
                .ToArray()
            : null;
        IReadOnlyList<string>? trees = state.Version >= TinyFarmState.WoodcuttingSaveVersion
            ? definitions.Trees
                .OrderBy(tree => tree.Id.Value, StringComparer.Ordinal)
                .Select(tree =>
                {
                    TreeAvailability availability = state.Tree(tree.Id).Availability;
                    return $"{tree.Id.Value}:{tree.Scene.Value}:{tree.YieldProduct.Value}:{availability}:{tree.Position.XUnits}:{tree.Position.YUnits}";
                })
                .ToArray()
            : null;
        IReadOnlyList<string>? enemies = state.Version >= TinyFarmState.DungeonCombatSaveVersion
            ? definitions.Enemies
                .OrderBy(enemy => enemy.Id.Value, StringComparer.Ordinal)
                .Select(enemy =>
                {
                    EnemyState enemyState = state.Enemy(enemy.Id);
                    return $"{enemy.Id.Value}:{enemy.Kind}:{enemy.Scene.Value}:{enemy.SpawnPosition.XUnits}:{enemy.SpawnPosition.YUnits}:{enemyState.CurrentHealth}:{enemy.MaxHealth}:{enemyState.Lifecycle}";
                })
                .ToArray()
            : null;
        return new TinyFarmSimulationSnapshot(
            enemies is not null
                ? "tiny-farm-simulation@6"
                : trees is not null
                ? "tiny-farm-simulation@5"
                : forageNodes is not null
                ? "tiny-farm-simulation@4"
                : hasItemActions
                ? "tiny-farm-simulation@3"
                : playerUi is null ? "tiny-farm-simulation@1" : "tiny-farm-simulation@2",
            mode,
            state.Day,
            state.Minute,
            state.CurrentScene,
            actors,
            TinyFarmSemanticHash.Compute(state),
            playerUi,
            groundItems,
            target?.StableId,
            plots,
            forageNodes,
            trees,
            enemies);
    }

    public static string WriteCanonicalTson(TinyFarmSimulationSnapshot snapshot)
    {
        var text = new StringBuilder();
        string schemaVersion = snapshot.Enemies is not null
            ? "v6"
            : snapshot.Trees is not null
            ? "v5"
            : snapshot.ForageNodes is not null
            ? "v4"
            : snapshot.GroundItems is not null
            ? "v3"
            : snapshot.PlayerUi is null ? "v1" : "v2";
        text.Append($"const $schema: string = \"copeland://tiny-farm/simulation-snapshot/{schemaVersion}\";").Append(TinyFarmCanonicalText.NewLine);
        text.Append(TinyFarmCanonicalText.NewLine);
        text.Append("record ActorId { value: string; }").Append(TinyFarmCanonicalText.NewLine);
        text.Append("record SceneId { value: string; }").Append(TinyFarmCanonicalText.NewLine);
        text.Append("record SceneAnchorId { value: string; }").Append(TinyFarmCanonicalText.NewLine);
        text.Append("enum SimulationMode { Paused, Playing, FastForward, }").Append(TinyFarmCanonicalText.NewLine);
        text.Append("enum ScheduleRegime { Required, Open, }").Append(TinyFarmCanonicalText.NewLine);
        text.Append(TinyFarmCanonicalText.NewLine);
        text.Append("record ActorSnapshot {").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    id: ActorId;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    scene: SceneId;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    xUnits: number;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    yUnits: number;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    energy: number;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    isResting: boolean;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    regime: ScheduleRegime;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    goal: SceneAnchorId;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("}").Append(TinyFarmCanonicalText.NewLine);
        text.Append(TinyFarmCanonicalText.NewLine);
        text.Append("record SimulationSnapshot {").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    version: string;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    simulationMode: SimulationMode;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    day: number;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    minute: number;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    activeScene: string;").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    actors: ActorSnapshot[];").Append(TinyFarmCanonicalText.NewLine);
        text.Append("    stateHash: string;").Append(TinyFarmCanonicalText.NewLine);
        if (snapshot.PlayerUi is not null)
        {
            text.Append("    money: number;").Append(TinyFarmCanonicalText.NewLine);
            text.Append("    selectedHotbarSlot: number;").Append(TinyFarmCanonicalText.NewLine);
            text.Append("    selectedSemanticId: string;").Append(TinyFarmCanonicalText.NewLine);
            text.Append("    inventorySummary: string[];").Append(TinyFarmCanonicalText.NewLine);
            text.Append("    hotbarSummary: string[];").Append(TinyFarmCanonicalText.NewLine);
            if (snapshot.GroundItems is not null)
            {
                text.Append("    groundItemSummary: string[];").Append(TinyFarmCanonicalText.NewLine);
                text.Append("    interactionTarget: string;").Append(TinyFarmCanonicalText.NewLine);
                text.Append("    plotSummary: string[];").Append(TinyFarmCanonicalText.NewLine);
                if (snapshot.ForageNodes is not null)
                {
                    text.Append("    forageSummary: string[];").Append(TinyFarmCanonicalText.NewLine);
                    if (snapshot.Trees is not null)
                    {
                        text.Append("    treeSummary: string[];").Append(TinyFarmCanonicalText.NewLine);
                        if (snapshot.Enemies is not null)
                        {
                            text.Append("    enemySummary: string[];").Append(TinyFarmCanonicalText.NewLine);
                        }
                    }
                }
            }
        }
        text.Append("}").Append(TinyFarmCanonicalText.NewLine);
        text.Append(TinyFarmCanonicalText.NewLine);
        text.Append("const $value = $record.SimulationSnapshot({").Append(TinyFarmCanonicalText.NewLine);
        AppendString(text, "version", snapshot.Version, 1);
        text.Append($"    \"simulationMode\": SimulationMode.{snapshot.SimulationMode},").Append(TinyFarmCanonicalText.NewLine);
        AppendNumber(text, "day", snapshot.Day, 1);
        AppendNumber(text, "minute", snapshot.Minute, 1);
        AppendString(text, "activeScene", snapshot.ActiveScene?.Value ?? string.Empty, 1);
        text.Append("    \"actors\": [").Append(TinyFarmCanonicalText.NewLine);
        foreach (TinyFarmSimulationActorSnapshot actor in snapshot.Actors)
        {
            text.Append("        $record.ActorSnapshot({").Append(TinyFarmCanonicalText.NewLine);
            AppendIdentity(text, "id", "ActorId", actor.Id.Value, 3);
            AppendIdentity(text, "scene", "SceneId", actor.Scene.Value, 3);
            AppendNumber(text, "xUnits", actor.Position.XUnits, 3);
            AppendNumber(text, "yUnits", actor.Position.YUnits, 3);
            AppendNumber(text, "energy", actor.Energy, 3);
            text.Append($"            \"isResting\": {actor.IsResting.ToString().ToLowerInvariant()},").Append(TinyFarmCanonicalText.NewLine);
            text.Append($"            \"regime\": ScheduleRegime.{actor.Regime},").Append(TinyFarmCanonicalText.NewLine);
            AppendIdentity(text, "goal", "SceneAnchorId", actor.Goal.Value, 3);
            text.Append("        }),").Append(TinyFarmCanonicalText.NewLine);
        }
        text.Append("    ],").Append(TinyFarmCanonicalText.NewLine);
        AppendString(text, "stateHash", snapshot.StateHash, 1);
        if (snapshot.PlayerUi is TinyFarmPlayerUiView playerUi)
        {
            AppendNumber(text, "money", playerUi.Money, 1);
            AppendNumber(text, "selectedHotbarSlot", playerUi.SelectedSlot.Value, 1);
            AppendString(text, "selectedSemanticId", playerUi.SelectedSemanticId ?? string.Empty, 1);
            AppendStringArray(
                text,
                "inventorySummary",
                playerUi.Inventory.Select(item => $"{item.SemanticId}:{item.Count}"),
                1);
            AppendStringArray(
                text,
                "hotbarSummary",
                playerUi.Hotbar.Select(slot => $"{slot.Slot.Value}:{slot.SemanticId ?? string.Empty}:{slot.Count}"),
                1);
            if (snapshot.GroundItems is not null)
            {
                AppendStringArray(text, "groundItemSummary", snapshot.GroundItems, 1);
                AppendString(text, "interactionTarget", snapshot.InteractionTarget ?? string.Empty, 1);
                AppendStringArray(text, "plotSummary", snapshot.Plots ?? [], 1);
                if (snapshot.ForageNodes is not null)
                {
                    AppendStringArray(text, "forageSummary", snapshot.ForageNodes, 1);
                    if (snapshot.Trees is not null)
                    {
                        AppendStringArray(text, "treeSummary", snapshot.Trees, 1);
                        if (snapshot.Enemies is not null)
                        {
                            AppendStringArray(text, "enemySummary", snapshot.Enemies, 1);
                        }
                    }
                }
            }
        }
        text.Append("});").Append(TinyFarmCanonicalText.NewLine);
        string authored = text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        TsonReadResult read = TsonDocumentReader.ReadSelfDescribed(
            authored,
            TsonDocumentProfile.ObjectTypeScript);
        if (!read.Success || read.Document is null)
        {
            string diagnostics = string.Join("; ", read.SyntaxDiagnostics
                .Select(item => item.ToString())
                .Concat(read.Diagnostics.Select(item => $"{item.Code}: {item.Message}")));
            throw new InvalidOperationException($"TinyFarm simulation snapshot TSON is invalid: {diagnostics}");
        }
        return TsonCanonicalPrinter.Print(read.Document);
    }

    public static string ComputeTsonHash(TinyFarmSimulationSnapshot snapshot)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(WriteCanonicalTson(snapshot))))
            .ToLowerInvariant();
    }

    private static void AppendString(StringBuilder text, string name, string value, int indentation)
    {
        string escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        text.Append(' ', indentation * 4).Append('"').Append(name).Append("\": \"").Append(escaped).Append("\",").Append(TinyFarmCanonicalText.NewLine);
    }

    private static void AppendNumber(StringBuilder text, string name, int value, int indentation)
    {
        string bits = BitConverter.DoubleToInt64Bits(value).ToString("X16", CultureInfo.InvariantCulture);
        text.Append(' ', indentation * 4).Append('"').Append(name).Append("\": $number(\"").Append(bits).Append("\"),").Append(TinyFarmCanonicalText.NewLine);
    }

    private static void AppendStringArray(
        StringBuilder text,
        string name,
        IEnumerable<string> values,
        int indentation)
    {
        text.Append(' ', indentation * 4).Append('"').Append(name).Append("\": [").Append(TinyFarmCanonicalText.NewLine);
        foreach (string value in values)
        {
            string escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("\"", "\\\"", StringComparison.Ordinal);
            text.Append(' ', (indentation + 1) * 4).Append('"').Append(escaped).Append("\",").Append(TinyFarmCanonicalText.NewLine);
        }
        text.Append(' ', indentation * 4).Append("],").Append(TinyFarmCanonicalText.NewLine);
    }

    private static void AppendIdentity(
        StringBuilder text,
        string name,
        string type,
        string value,
        int indentation)
    {
        string escaped = value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        text.Append(' ', indentation * 4).Append('"').Append(name).Append("\": $record.").Append(type).Append("({").Append(TinyFarmCanonicalText.NewLine);
        text.Append(' ', (indentation + 1) * 4).Append("\"value\": \"").Append(escaped).Append("\",").Append(TinyFarmCanonicalText.NewLine);
        text.Append(' ', indentation * 4).Append("}),").Append(TinyFarmCanonicalText.NewLine);
    }
}

public static class TinyFarmSimulationCommandParser
{
    public static TinyFarmSimulationCommand Parse(string command)
    {
        string[] parts = command.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1 && parts[0].Equals("pause", StringComparison.OrdinalIgnoreCase))
        {
            return new SetSimulationModeCommand(TinyFarmSimulationMode.Paused);
        }
        if (parts.Length == 1 && parts[0].Equals("play", StringComparison.OrdinalIgnoreCase))
        {
            return new SetSimulationModeCommand(TinyFarmSimulationMode.Playing);
        }
        if (parts.Length == 1 && parts[0].Equals("fast-forward", StringComparison.OrdinalIgnoreCase))
        {
            return new SetSimulationModeCommand(TinyFarmSimulationMode.FastForward);
        }
        if (parts.Length == 2
            && parts[0].Equals("advance", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
            && minutes >= 0)
        {
            return new AdvanceMinutesCommand(minutes);
        }
        throw new FormatException("Expected pause, play, fast-forward, or advance <minutes>.");
    }
}
