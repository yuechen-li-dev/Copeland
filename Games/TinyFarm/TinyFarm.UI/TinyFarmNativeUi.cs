using Aurelian.GameWorld2D;
using Machina.Core.Authoring;
using Machina.Core.Actions;
using Machina.Core.Nodes;
using Machina.Core.Styling;
using Machina.Pipeline;
using Machina.Presentation;
using Machina.Runtime.Input;
using Machina.Runtime.State;
using Machina.Standard.Authoring;
using Machina.Standard.Text;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed class TinyFarmNativeUi(TinyFarmGame game)
{
    private enum ViewLayer
    {
        Base,
        Clock,
        Prompt,
        Inspector,
    }

    private static readonly UiIdFamily<ViewLayer> CacheIds = new("presentation", value => value.ToString());
    private static readonly UiStateKey<UiPointerActivation> PointerKey = new("input.pointer", UiStateLifetime.Activation);
    private static readonly UiStateKey<UiState<ScrollbarInteractionState>> DragKey = new("input.stats-drag", UiStateLifetime.Activation);

    private IMachinaTextMeasurer textMeasurer = MachinaTextMeasurers.Deterministic;
    public int Rebuilds { get; private set; }

    private UiPointerActivation PressState => game.UiScope.GetOrCreate(PointerKey,
        () => new UiPointerActivation());
    private UiState<ScrollbarInteractionState> StatsDrag => game.UiScope.GetOrCreate(DragKey,
        () => new UiState<ScrollbarInteractionState>(ScrollbarInteractionState.Default));

    public void SetTextMeasurer(IMachinaTextMeasurer measurer)
    {
        ArgumentNullException.ThrowIfNull(measurer);
        textMeasurer = measurer;
        Cache(ViewLayer.Base).Invalidate();
    }

    public MachinaPresentationFrame Resource(TinyFarmFrame frame)
    {
        return PrepareBase(frame).PresentationFrame;
    }

    private MachinaPreparedPresentation PrepareBase(TinyFarmFrame frame)
    {
        MachinaPresentationCache cache = Cache(ViewLayer.Base);
        int before = cache.Preparations;
        MachinaPreparedPresentation prepared = cache.Prepare(Build(frame), 1280, 720);
        Rebuilds += cache.Preparations - before;
        return prepared;
    }

    private MachinaPresentationCache Cache(ViewLayer layer)
    {
        return game.UiScope.GetOrCreate(new UiStateKey<MachinaPresentationCache>(CacheIds[layer]), () => new MachinaPresentationCache());
    }

    public void Pointer(TinyFarmFrame frame, PointerPoint point, bool down)
    {
        if (ScrollStats(new UiPointerButtonChanged(point, UiPointerButton.Primary, down, UiModifiers.None)))
        {
            PressState.Reset();
            return;
        }
        MachinaPreparedPresentation prepared = PrepareBase(frame);
        UiHitTestResult? hit = prepared.HitTest.HitTest(point);
        UiPointerActivation press = PressState;
        if (down)
        {
            press.Press(hit);
            return;
        }
        if (press.Release(hit) is { } action)
        {
            game.TryDispatchMenu(action);
        }
    }

    public void ResetPointer()
    {
        PressState.Reset();
        StatsDrag.Value = ScrollbarInteractionState.Default;
    }

    internal bool ScrollStats(UiInputEvent input)
    {
        if (game.Screen != TinyFarmScreen.Stats)
        {
            return false;
        }
        int count = game.Menus.PropertyRows(game.State, game.Definitions).Count;
        var geometry = TinyFarmStatsScrollbar.Geometry(count, game.Menus.StatsOffset);
        var interaction = new ScrollbarInteractionGeometry(geometry.TrackRect, geometry.ThumbRect,
            geometry.IsVisible, geometry.ScrollOffset, geometry.MaxScrollOffset);
        ScrollbarHitPart hit = ScrollbarHitPart.None;
        if (input.TryGetPointerPosition(out PointerPoint point))
        {
            if (Contains(geometry.ThumbRect, point))
            {
                hit = ScrollbarHitPart.Thumb;
            }
            else if (Contains(geometry.TrackRect, point))
            {
                hit = ScrollbarHitPart.Track;
            }
            else if (point.X >= 234 && point.X < 1164 && point.Y >= 254 && point.Y < 594)
            {
                hit = ScrollbarHitPart.Viewport;
            }
        }
        ScrollbarInteractionResult result = ScrollbarInteraction.Reduce(StatsDrag.Value,
            new ScrollbarInteractionContext(new ScrollbarInteractionTarget("agent-properties"), interaction,
                TinyFarmStatsScrollbar.ViewportHeight, WheelMultiplier: TinyFarmStatsScrollbar.RowHeight * 3), hit, input);
        StatsDrag.Value = result.State;
        if (result.RequestedScrollOffset is double requested)
        {
            int row = (int)Math.Round(requested / TinyFarmStatsScrollbar.RowHeight);
            game.Menus.ScrollStats(row - game.Menus.StatsOffset, count);
        }
        return result.Consumed;
    }

    private static bool Contains(Machina.Layout.Geometry.Rect rect, PointerPoint point)
    {
        return point.X >= rect.X && point.X < rect.X + rect.Width
            && point.Y >= rect.Y && point.Y < rect.Y + rect.Height;
    }

    public PointerPoint ActionCenter(TinyFarmFrame frame, UiAction action)
    {
        MachinaPreparedPresentation prepared = PrepareBase(frame);
        if (prepared.TryGetActionCenter(action, out PointerPoint point))
        {
            return point;
        }
        throw new ArgumentException($"No visible action '{action.Name}'.", nameof(action));
    }

    public bool TryActionCenter(TinyFarmFrame frame, string alias, out PointerPoint point)
    {
        if (string.IsNullOrWhiteSpace(alias))
        {
            point = default;
            return false;
        }
        return PrepareBase(frame).TryGetActionCenter(new UiActionId(alias), out point);
    }

    public TinyFarmUiResources Resources(TinyFarmFrame frame)
    {
        string? prompt = InteractionPrompt();
        int width = prompt is null ? 0 : Math.Clamp(prompt.Length * 11 + 24, 100, 710);
        return new TinyFarmUiResources(Resource(frame), ClockResource(frame), PromptResource(prompt, width), width);
    }

    public MachinaPresentationFrame InspectorResource(TinyFarmPresentationLayout layout)
    {
        string viewportText = $"{layout.Width}x{layout.Height} | world {layout.WorldScale:0.0} px/m | HUD {game.Presentation.HudVisible}";
        var nodes = new List<UiNode>();
        nodes.Add(StandardUI.Panel(0, 0, 760, 184, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Inspector], style: TinyFarmUiTheme.Panel(0x102D25EE)));
        nodes.Add(StandardUI.Label("OBLIVION / PRESENTATION / F10", 14, 10, 720,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.InspectTitle], color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Label(viewportText, 14, 38, 720,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.InspectViewport], color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Label(game.LiveInspection.Presentation?.Sampling ?? "No sampler facts", 14, 66, 730,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.InspectSampling], color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Label("World projection independent of HUD / semantic state untouched", 14, 94, 730,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.InspectAuthority], color: TinyFarmUiTheme.Text));
        string[] detail = (game.LiveInspection.Presentation?.Detail ?? "No native detail facts").Split("; ");
        for (int line = 0; line < detail.Length; line++)
        {
            nodes.Add(StandardUI.Label(detail[line], 14, 122 + line * 28, 730,
                id: TinyFarmUiIds.InspectorDetails[line], color: TinyFarmUiTheme.Text));
        }
        var node = UI.Surface(id: TinyFarmUiIds.Nodes[TinyFarmUiNode.PresentationInspector], width: 760, height: 184, children: nodes);
        return Cache(ViewLayer.Inspector).Prepare(node, 760, 184).PresentationFrame;
    }

    private MachinaPresentationFrame ClockResource(TinyFarmFrame frame)
    {
        string time = $"Day {game.State.Day}  /  {frame.Time}  /  {frame.CurrentLocationName}";
        if (game.State.Version >= TinyFarmState.CalendarSaveVersion)
        {
            int day = TinyFarmCalendar.FarmDay(game.State.Minute);
            FarmDate date = TinyFarmCalendar.Date(day);
            string sky = WeatherName(day);
            time = $"Y{date.Year}  {date}  /  {frame.Time}  /  {sky}";
        }
        double width = Math.Min(400, time.Length * 10 + 28);
        UiNode clock = StandardUI.Panel(400 - width, 0, width, 36,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Clock], style: TinyFarmUiTheme.Panel(), children:
        [
            StandardUI.Label(time, 14, 9, width - 24,
                id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Clock].Child("time"), color: TinyFarmUiTheme.Text)
        ]);
        return Cache(ViewLayer.Clock).Prepare(
            UI.Surface(id: TinyFarmUiIds.Nodes[TinyFarmUiNode.ClockSurface], width: 400, height: 36, children: [clock]), 400, 36).PresentationFrame;
    }

    public string? InteractionPrompt()
    {
        if (game.Remark is not null)
        {
            return null;
        }
        InteractionTarget? target = TinyFarmSpatialQueries.SelectInteractionTarget(
            game.State,
            TinyFarmIds.Player,
            game.Definitions.Scenes);
        string? prompt = target is null || game.CapturesGameplay
            ? null
            : target.Kind switch
            {
                InteractionTargetKind.Actor => "E  Talk to " + game.State.Actor(target.Actor!.Value).Name
                    + (game.Chapter == TinyFarmChapter.Village ? "   P Friends   M Trade   L Lane" : ""),
                InteractionTargetKind.Plot => PlotPrompt(target),
                InteractionTargetKind.Enemy => "J sword   /   SPACE dodge",
                InteractionTargetKind.Tree => "3 + K  Chop firewood",
                InteractionTargetKind.GroundItem => "E  Pick up " + game.State.Item(target.Item!.Value).Name,
                InteractionTargetKind.ForageNode => "E  Gather " + TinyFarmNaturalist.Name(game.State,
                    game.Definitions.Item(game.Definitions.ForageNode(target.ForageNode!.Value).Product)),
                InteractionTargetKind.Container => "E  Open " + game.State.Actor(target.Actor!.Value).Name,
                InteractionTargetKind.CookingStation => game.State.Version >= TinyFarmState.CraftingSaveVersion ? "E  Open stove" : "E  Cook turnip broth",
                InteractionTargetKind.Bed => "E  Sleep until morning",
                InteractionTargetKind.Portal => PortalPrompt(target),
                _ => "E  Interact",
            };
        if (!game.CapturesGameplay && TinyFarmNaturalist.NearRowan(game.State))
        {
            prompt = "E  Study with Rowan";
        }
        if (!game.CapturesGameplay && game.State.CurrentScene == TinyFarmSceneIds.Farm
            && game.State.SelectedHotbarSlot == TinyFarmCultivation.HoeSlot)
        {
            HoePreview preview = TinyFarmCultivation.Preview(game.State, game.Definitions.Scenes);
            prompt = preview.Action switch
            {
                HoeAction.Till => "K  Till a 2 x 2 bed",
                HoeAction.Lift => "K  Lift empty bed   /   1  Seeds",
                HoeAction.Occupied => PlotPrompt(target) + "  /  In use",
                _ => "Hoe the grass south or west of home"
            };
        }
        if (!game.CapturesGameplay && game.NearbyCrock is int vessel)
        {
            prompt = $"E  Inspect crock {vessel + 1}";
        }
        if (!game.CapturesGameplay && game.AtSupperTable)
        {
            prompt = "E  A Place at the Table";
        }
        if (!game.CapturesGameplay && game.AtGlassDoor)
        {
            prompt = "E  Enter Glass Gardens";
        }
        return game.ChargeSeconds > 0 ? null : prompt;
    }

    private MachinaPresentationFrame? PromptResource(string? prompt, int width)
    {
        if (prompt is null)
        {
            return null;
        }
        var nodes = new List<UiNode>();
        nodes.Add(StandardUI.Panel(0, 0, width, 32, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Prompt], style: TinyFarmUiTheme.Panel(0x203D32EE)));
        nodes.Add(StandardUI.Label(prompt, 12, 6, width - 24,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.PromptText], color: ColorToken.Hex(0xFFF0BEFF)));
        return Cache(ViewLayer.Prompt).Prepare(
            UI.Surface(id: TinyFarmUiIds.Nodes[TinyFarmUiNode.PromptSurface], width: 710, height: 38, children: nodes), 710, 38).PresentationFrame;
    }

    private string PlotPrompt(InteractionTarget? target)
    {
        if (target?.Plot is null)
        {
            return "Harvest before lifting";
        }
        FarmPlotState plot = game.State.FarmPlots.Single(candidate => candidate.Id == target.Plot);
        if (TinyFarmFields.Covered(game.State, plot.Id))
        {
            return "Resting under clover  /  F  Details";
        }
        if (plot.Giant is GiantCare giant)
        {
            string verb = plot.WateredToday ? "Watered" : "E  Water";
            if (plot.FirstRipe(game.Definitions) >= 0)
            {
                verb = "E  Harvest";
            }
            return $"Giant #{giant.Number}   {verb}  /  V  Details";
        }
        if (game.SelectedCell(plot.Id) is int cell)
        {
            FarmPlant? plant = plot.PlantAt(cell);
            string action;
            if (plant is null)
            {
                action = "K  Plant";
            }
            else if (plant.GrowthStage >= game.Definitions.Crop(plant.Crop).RequiredGrowth)
            {
                action = "E  Harvest";
            }
            else
            {
                action = plot.WateredToday ? "Watered" : "E  Water bed";
            }
            return $"Spot {cell + 1}   {action}   /   Q  Next";
        }
        string count = $"{plot.Count}/4";
        if (plot.FirstRipe(game.Definitions) >= 0)
        {
            return $"{count}   E  Harvest   /   Q  Spot";
        }
        if (plot.Count == 0)
        {
            if (game.State.ProductCount(TinyFarmIds.Player, game.Packet.SeedItemId) == 0)
            {
                return "Get seeds at the shipping chest";
            }
            return $"0/4   1 + K  {game.Packet.Id.Value}   /   Q  Spot";
        }
        string water = plot.WateredToday ? "Watered" : "E  Water bed";
        if (plot.Count < FarmPlotState.Capacity && game.State.SelectedHotbarSlot == 1
            && game.State.ProductCount(TinyFarmIds.Player, game.Packet.SeedItemId) > 0)
        {
            return $"{count}   K  Plant   /   {water}";
        }
        return $"{count}   {water}";
    }

    private string? PortalPrompt(InteractionTarget target)
    {
        SceneDefinition scene = game.Definitions.Scenes.Get(game.State.ActorScene(TinyFarmIds.Player).Scene);
        SceneRoute? route = TinyFarmOpeningRoutes.AtPortal(game.State, scene, target.SceneObject);
        if (route is null)
        {
            return null;
        }
        if (!TinyFarmOpeningRoutes.IsOpen(game.State, route.TargetScene))
        {
            return route.TargetScene == TinyFarmSceneIds.Riverside
                ? "The river road / Mara knows the way"
                : "Unfinished road / closed in this slice";
        }
        return "E  " + route.InteractionLabel;
    }

    private UiNode Build(TinyFarmFrame frame)
    {
        if (game.Screen is TinyFarmScreen.Cellar or TinyFarmScreen.Feast or TinyFarmScreen.Nursery or TinyFarmScreen.Wool or TinyFarmScreen.Barn or TinyFarmScreen.Pasture or TinyFarmScreen.Glass or TinyFarmScreen.Almanac or TinyFarmScreen.Ferry or TinyFarmScreen.Lane or TinyFarmScreen.Trade or TinyFarmScreen.Friends or TinyFarmScreen.Fair or TinyFarmScreen.Giants or TinyFarmScreen.Fields or TinyFarmScreen.Inventory or TinyFarmScreen.Stats or TinyFarmScreen.Crafting or TinyFarmScreen.Container or TinyFarmScreen.Paused or TinyFarmScreen.Title)
        {
            return TinyFarmMenuPresentation.Build(game, textMeasurer);
        }
        return BuildHud();
    }

    /// <summary>Play: health and tool, the journal, the status line and Mara's dialogue beside her portrait.</summary>
    private UiNode BuildHud()
    {
        var nodes = new List<UiNode>();
        int health = game.State.Slice?.Health ?? 0;
        ActorState player = game.State.Actor(TinyFarmIds.Player);
        int seeds = game.State.ProductCount(TinyFarmIds.Player, game.Packet.SeedItemId);
        string tool = game.State.SelectedHotbarSlot switch
        {
            1 when game.ShowPackets => "T Seed / K Sow / 2 Hoe",
            1 when seeds == 0 => "Seeds at the chest",
            1 => "K Plant  /  2 Hoe",
            2 => "K Hoe  /  1 Seeds",
            3 => "Chop wood / 3 + K",
            4 => "Swing sword / J",
            _ => "Turnip / 2"
        };
        var vitals = new List<UiNode>();
        Meter(vitals, "HP", 14, health, 12, 0xF18F71FF);
        Meter(vitals, "SP", 132, player.Rpg?.SpiritCurrent ?? 0, player.Rpg?.SpiritMaximum ?? 0, 0x87D8BBFF);
        string seedLabel = seeds == 1 ? "seed" : "seeds";
        string supplies = $"{player.Money} coins  /  {seeds} {seedLabel}";
        if (game.ShowPackets)
        {
            supplies = $"{player.Money}c  /  {game.CropName(game.Packet.Id)} x{seeds}";
        }
        vitals.Add(StandardUI.Label(supplies, 14, 53, 225,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Supplies], color: TinyFarmUiTheme.Accent));
        vitals.Add(StandardUI.Label(tool, 14, 80, 225,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.SelectedTool], color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Panel(24, 24, 248, 110, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Health],
            style: TinyFarmUiTheme.Panel(0x172F27EE), children: vitals));
        if (game.ShowPackets)
        {
            GardenForecast(nodes);
        }
        if (game.State.Slice?.Fields is not null && game.State.CurrentScene == TinyFarmSceneIds.Farm && !game.CapturesGameplay)
        {
            FieldHud(nodes);
        }
        if (TinyFarmFestival.Playing(game.State) && !game.CapturesGameplay)
        {
            var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.Health].Child("festival");
            nodes.Add(StandardUI.Panel(24, 144, 248, 63, id: key, style: TinyFarmUiTheme.Panel(0x172F27E8), children:
            [
                StandardUI.Label(game.SeasonFair.Title, 12, 10, 226, id: key.Child("title"), color: TinyFarmUiTheme.Accent),
                StandardUI.Label("H  Join / Until 22:00", 12, 35, 226, id: key.Child("time"), color: TinyFarmUiTheme.Text)
            ]));
        }
        Journal(nodes);
        nodes.Add(StandardUI.Panel(24, 662, 910, 36, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.SliceStatus], style: TinyFarmUiTheme.Panel(), children:
        [
            StandardUI.Label(game.Status, 12, 10, 890, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.SliceStatusText],
                color: TinyFarmUiTheme.Text),
        ]));
        if (game.Dialogue.Presentation is { } dialogue)
        {
            // Keep the panel's bottom fixed; measured body and choices determine its height.
            string speaker = game.Dialogue.SpeakingActor is ActorId actor ? game.State.Actor(actor).Name : string.Empty;
            if (game.ShowingSupper)
            {
                nodes.Clear();
                speaker += "   /   That evening";
            }
            RectNode body = StandardUI.Paragraph(dialogue.Text, 790, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.DialogueBody],
                foreground: TinyFarmUiTheme.Text, measurer: textMeasurer);
            var children = new List<UiNode>
            {
                StandardUI.Label(speaker.ToUpperInvariant(), 28, 16, 780, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Speaker],
                    color: TinyFarmUiTheme.Accent),
                StandardUI.Place(body, 28, 48),
            };
            double nextY = 48 + body.Height!.Value + 8;
            for (int index = 0; index < dialogue.Choices.Count; index++)
            {
                bool selected = dialogue.SelectedChoiceIndex == index;
                children.Add(StandardUI.Label((selected ? ">  " : "    ") + dialogue.Choices[index].Text,
                    46, nextY, 760, height: 28, id: TinyFarmUiIds.Choices[dialogue.Choices[index].Id],
                    color: ColorToken.Hex(selected ? 0xFFF0BEFFu : 0xCEDCCFFFu)));
                nextY += 28;
            }
            double panelHeight = Math.Max(172, nextY + 48);
            children.Add(StandardUI.Label("CLICK or SPACE next   /   UP-DOWN choose   /   ESC leave",
                28, panelHeight - 32, 790, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.DialogueHint], color: TinyFarmUiTheme.Text));
            double bottom = game.ShowingSupper ? 700 : 622;
            nodes.Add(StandardUI.Panel(game.ShowingSupper ? 215 : 250, bottom - panelHeight, 850, panelHeight,
                id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Dialogue], children: children, style: TinyFarmUiTheme.Panel(0x19362BF5)));
        }
        else if (game.Remark is { } remark)
        {
            string name = game.State.Actor(remark.Speaker).Name;
            RectNode body = StandardUI.Paragraph(remark.Text, 790, id: TinyFarmUiIds.Nodes[TinyFarmUiNode.DialogueBody],
                foreground: TinyFarmUiTheme.Text, measurer: textMeasurer);
            double height = Math.Max(136, 74 + body.Height!.Value);
            nodes.Add(StandardUI.Panel(250, 622 - height, 850, height,
                id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Dialogue], style: TinyFarmUiTheme.Panel(0x19362BF5),
                children:
                [
                    StandardUI.Label($"{name.ToUpperInvariant()}   /   {remark.Role}", 28, 16, 780,
                        id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Speaker], color: TinyFarmUiTheme.Accent),
                    StandardUI.Place(body, 28, 48)
                ]));
        }
        return UI.Surface(id: TinyFarmUiIds.Nodes[TinyFarmUiNode.OpeningSlice], width: 1280, height: 720, children: nodes);
    }

    private void FieldHud(List<UiNode> nodes)
    {
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.Health].Child("fields");
        int rank = TinyFarmFields.Skill(game.State).Rank;
        bool giants = game.State.Version >= TinyFarmState.GiantSaveVersion;
        string title = giants ? $"F Farm {rank}  /  V Giants" : $"F  Fields   /   Farm {rank}";
        string info = rank == 0 ? "Rank 1 unlocks G" : "Hold G  /  1 Wet  2 Hoe";
        if (game.FieldBed is FarmPlotState bed)
        {
            SoilSite soil = game.State.Slice!.Fields!.Soil(bed.Id);
            title = giants ? $"F Soil {soil.Level}  /  V Giants" : $"F  Soil {soil.Level}   /   Farm {rank}";
            info = $"Fert {soil.Fertility}   HP {soil.Health}";
            if (soil.CloverUntil > 0)
            {
                info = $"Rest to {TinyFarmCalendar.Date(soil.CloverUntil)}";
            }
            else if (soil.Tired)
            {
                info += "  Slow";
            }
        }
        if (game.ChargeSeconds > 0)
        {
            int tier = game.ChargeTier;
            int count = TinyFarmFields.Targets(game.State, game.Definitions.Scenes, tier).Count();
            string tool = game.State.SelectedHotbarSlot == 2 ? "Till" : "Water";
            title = $"{tool} {count}  /  {TinyFarmFields.ChargeCost(tier, rank, game.State.Slice?.Commerce?.Forged == true)} SP";
            info = game.ChargeSeconds >= .45 ? "Release G to use" : "Charging...";
        }
        int y = game.ShowPackets ? 286 : 144;
        nodes.Add(StandardUI.Panel(24, y, 248, 64, id: key, style: TinyFarmUiTheme.Panel(0x172F27E8), children:
        [
            StandardUI.Label(title, 12, 10, 226, id: key.Child("title"), color: TinyFarmUiTheme.Accent),
            StandardUI.Label(info, 12, 36, 226, id: key.Child("info"), color: TinyFarmUiTheme.Text)
        ]));
        if (game.State.Slice?.Fair is FairProgress fair && game.State.CurrentScene == TinyFarmSceneIds.Farm)
        {
            string notice = $"H Fair / {TinyFarmCalendar.Date(TinyFarmFair.NextShow(game.State))}";
            if (TinyFarmFair.Open(game.State))
            {
                notice = fair.Last?.Day == TinyFarmFair.Today(game.State)
                    ? $"H Fair / {fair.Last.Ribbon} ribbon" : "H   Willowmere Fair";
                if (TinyFarmShow.Programme.Event.Open(game.State) && TinyFarmShow.Enabled(game.State))
                {
                    notice = "H   X   Livestock";
                }
            }
            nodes.Add(StandardUI.Panel(24, y + 70, 248, 34, id: key.Child("fair"),
                style: TinyFarmUiTheme.Panel(0x172F27E8), children:
                [StandardUI.Label(notice, 12, 8, 226, id: key.Child("show"), color: TinyFarmUiTheme.Accent)]));
        }
    }

    private static string WeatherName(int day)
    {
        if (!TinyFarmCalendar.Rains(day))
        {
            return "Clear";
        }
        return TinyFarmCalendar.Date(day).Season == FarmSeason.Winter ? "Snow" : "Rain";
    }

    private void GardenForecast(List<UiNode> nodes)
    {
        int day = TinyFarmCalendar.FarmDay(game.State.Minute);
        string sky = WeatherName(day + 1);
        string title = $"Sow now  /  {game.CropName(game.Packet.Id)}";
        if (game.State.Slice?.Fields is not null)
        {
            title = $"{game.CropName(game.Packet.Id)} Lv{TinyFarmFields.Level(game.State, game.Packet.Id)}  / Sow";
        }
        string forecast = game.PacketForecast();
        string hint = $"Tomorrow  /  {sky}";
        InteractionTarget? target = TinyFarmSpatialQueries.SelectInteractionTarget(game.State, TinyFarmIds.Player,
            game.Definitions.Scenes);
        if (target?.Plot is FarmPlotId id)
        {
            FarmPlotState bed = game.State.FarmPlots.Single(plot => plot.Id == id);
            int? selected = game.SelectedCell(id);
            int ripe = bed.FirstRipe(game.Definitions);
            if (selected is null && ripe >= 0)
            {
                selected = ripe;
            }
            FarmPlant? plant = selected.HasValue ? bed.PlantAt(selected.Value) : bed.Plants().FirstOrDefault();
            if (TinyFarmFields.Covered(game.State, bed.Id))
            {
                title = "Clover cover";
                forecast = "Resting two dawns";
                hint = "F  Soil details";
            }
            else if (plant is not null)
            {
                CropDefinition crop = bed.GrowthCrop(game.Definitions, plant);
                int start = plant.Harvests == 0 ? 0 : crop.RegrowthStart;
                int percent = (plant.GrowthStage - start) * 100 / (crop.RequiredGrowth - start);
                title = $"{game.CropName(crop.Id)}  /  {percent}%";
                if (crop.Picks > 1)
                {
                    title = $"{game.CropName(crop.Id)} {plant.Harvests + 1}/{crop.Picks}   {percent}%";
                }
                if (bed.Giant is not null)
                {
                    title = $"Giant {game.CropName(crop.Id)} {percent}%";
                }
                else if (plant.SeedLevel > 1)
                {
                    title += $" L{plant.SeedLevel}";
                }
                int mixed = TinyFarmGold.CompanionBonus(bed, plant.Crop);
                int harvest = TinyFarmCalendar.HarvestDay(crop, plant.GrowthStage, day,
                    TinyFarmFields.Bonus(game.State, bed.Id, plant.SeedLevel) + mixed);
                forecast = percent == 100 ? "Ready to pick" : $"Pick {TinyFarmCalendar.Date(harvest)} if wet";
                hint = mixed > 0 ? $"Q Spot  /  Bed +{mixed} growth" : $"Q Spot  /  {sky} next";
                if (bed.Giant is GiantCare care)
                {
                    hint = $"Lv{plant.SeedLevel}  {care.Wet} wet  {care.Dry} dry";
                    if (percent == 100)
                    {
                        forecast = TinyFarmGiants.Weight(TinyFarmGiants.Grams(plant.Crop, care, plant.SeedLevel)) + "  /  Ready";
                    }
                }
            }
        }
        var key = TinyFarmUiIds.Nodes[TinyFarmUiNode.Health].Child("garden");
        nodes.Add(StandardUI.Panel(24, 188, 248, 90, id: key, style: TinyFarmUiTheme.Panel(0x172F27E8), children:
        [
            StandardUI.Label(title, 12, 10, 226, id: key.Child("crop"), color: TinyFarmUiTheme.Accent),
            StandardUI.Label(forecast, 12, 36, 226, id: key.Child("harvest"), size: TextSize.Md, color: TinyFarmUiTheme.Text),
            StandardUI.Label(hint, 12, 62, 226, id: key.Child("sky"), size: TextSize.Sm, color: TinyFarmUiTheme.Text)
        ]));
    }

    private static void Meter(List<UiNode> nodes, string name, int x, int value, int maximum, uint color)
    {
        var id = TinyFarmUiIds.Nodes[TinyFarmUiNode.HealthText].Child(name);
        nodes.Add(StandardUI.Label($"{name} {value}/{maximum}", x, 11, 108, id: id, color: TinyFarmUiTheme.Text));
        nodes.Add(StandardUI.Panel(x, 35, 102, 6, id: id.Child("track"),
            style: TinyFarmUiTheme.Panel(0x0D201DFF) with { CornerRadius = 3, BorderThickness = 0 }));
        if (value > 0 && maximum > 0)
        {
            nodes.Add(StandardUI.Panel(x, 35, 102.0 * value / maximum, 6, id: id.Child("fill"),
                style: TinyFarmUiTheme.Panel(color) with { CornerRadius = 3, BorderThickness = 0 }));
        }
    }

    private void Journal(List<UiNode> nodes)
    {
        JournalEntry[] objectives = game.JournalEntries();
        if (objectives.Length == 0 || game.Dialogue.IsActive)
        {
            return;
        }
        int total = objectives.Count(entry => entry.Progress != JournalProgress.Note);
        int completed = objectives.Count(entry => entry.Progress == JournalProgress.Done);
        var title = TinyFarmUiIds.Nodes[TinyFarmUiNode.JournalTitle];
        var children = new List<UiNode>
        {
            StandardUI.Label(game.JournalTitle, 16, 13, 254, id: title,
                color: TinyFarmUiTheme.Accent),
            StandardUI.Panel(16, 40, 312, 1, id: title.Child("divider"),
                style: TinyFarmUiTheme.Panel(0xEFD1A45A) with { BorderThickness = 0, CornerRadius = 0 }),
        };
        if (total > 0)
        {
            children.Add(StandardUI.Label($"{completed}/{total}", 296, 13, 38,
                id: title.Child("progress"), color: TinyFarmUiTheme.Accent));
        }
        double nextY = 53;
        for (int index = 0; index < objectives.Length; index++)
        {
            JournalEntry entry = objectives[index];
            var id = TinyFarmUiIds.Objectives[index];
            bool task = entry.Progress != JournalProgress.Note;
            if (task)
            {
                uint fill = entry.Progress switch
                {
                    JournalProgress.Done => 0x8DE4B2FF,
                    JournalProgress.Packed => 0xF1C274FF,
                    _ => 0x0D201DFF
                };
                children.Add(StandardUI.Panel(16, nextY + 3, 10, 10, id: id.Child("mark"),
                    style: TinyFarmUiTheme.Panel(fill) with { CornerRadius = 5 }));
            }
            string text = entry.Progress == JournalProgress.Packed ? entry.Text + " (packed)" : entry.Text;
            ColorToken color = entry.Progress switch
            {
                JournalProgress.Done => ColorToken.Hex(0xA4D7B7FF),
                JournalProgress.Packed => TinyFarmUiTheme.Accent,
                _ => TinyFarmUiTheme.Text
            };
            RectNode paragraph = StandardUI.Paragraph(text, task ? 292 : 312, id: id,
                variant: MachinaTextVariant.Caption, foreground: color, measurer: textMeasurer);
            children.Add(StandardUI.Place(paragraph, task ? 36 : 16, nextY));
            nextY += paragraph.Height!.Value + 10;
        }
        // Keep the panel away from both the burrow and the return road on the west bank.
        bool eastBank = game.State.CurrentScene == TinyFarmSceneIds.Overworld
            && game.State.ActorScene(TinyFarmIds.Player).Position.X >= 12;
        int journalX = eastBank ? 24 : 912;
        int journalY = eastBank ? 218 : 72;
        nodes.Add(StandardUI.Panel(journalX, journalY, 344, nextY + 6,
            id: TinyFarmUiIds.Nodes[TinyFarmUiNode.Journal], children: children, style: TinyFarmUiTheme.Panel(0x172F27EE)));
    }

}

internal readonly record struct TinyFarmUiResources(
    MachinaPresentationFrame Base,
    MachinaPresentationFrame Clock,
    MachinaPresentationFrame? Prompt,
    int PromptWidth);
