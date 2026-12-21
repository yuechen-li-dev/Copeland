using System.Text.Json;
using InputMan.Core;
using Machina.Runtime.Input;
using TinyFarm.Runtime;
using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmLifeTests
{
    private readonly TinyFarmDefinitions definitions = TinyFarmVillageLife.Load();

    [Fact]
    public void RainOutweighsStayingPutButNeverOverridesTheFair()
    {
        var nell = TinyFarmVillageLife.Nell;
        var dry = TinyFarmNpcSchedule.Decide(definitions.Schedules, nell, 800, includeTrace: true);
        var wet = TinyFarmNpcSchedule.Decide(definitions.Schedules, nell, 1440 + 800, dry.SelectedAnchor, true);
        Assert.Equal("nell.fountain", dry.SelectedAnchor.Value);
        Assert.Equal("nell.tea", wet.SelectedAnchor.Value);
        Assert.True(wet.UtilityScores.Single(score => score.Selected).WeatherContribution > 0);
        var fair = TinyFarmNpcSchedule.Decide(definitions.Schedules, nell, 20 * 1440 + 800);
        Assert.Equal("nell.fair", fair.SelectedAnchor.Value);
        Assert.Equal(TinyFarmScheduleRegime.Required, fair.Regime);
    }

    [Fact]
    public void ErrandsContinueOffscreenAndAcrossDoors()
    {
        var host = Start();
        var ada = TinyFarmVillageLife.Ada;
        ActorSceneState At() => host.Session.State.ActorScene(ada);
        var before = At();
        Tick(host, 21);
        Assert.Equal(TinyFarmSceneIds.Town, At().Scene);
        Assert.NotEqual(before.WorldPosition, At().WorldPosition);
        Tick(host, 16);
        AssertAtStop(host, ada);
        Assert.Equal(TinyFarmSceneIds.Tavern, At().Scene);
        AssertAtStop(host, TinyFarmVillageLife.Bram);
        Tick(host, 35);
        AssertAtStop(host, ada);
        Assert.Equal(TinyFarmSceneIds.Mill, At().Scene);
        AssertAtStop(host, TinyFarmVillageLife.Nell);
    }

    [Fact]
    public void BlockedDeliveryRetriesWithoutTeleporting()
    {
        var planner = new ClosedDoor();
        var host = Start(planner);
        var ada = TinyFarmVillageLife.Ada;
        var start = host.Session.State.ActorScene(ada).WorldPosition;
        Tick(host, 22);
        Assert.Equal(start, host.Session.State.ActorScene(ada).WorldPosition);
        Assert.InRange(planner.Failures, 1, 4);
        planner.Open = true;
        Tick(host, 10);
        AssertAtStop(host, ada);
    }

    [Fact]
    public void SavingAnErrandKeepsTheTravellerAndTheirDestination()
    {
        var store = new TinyFarmMemorySaveStore();
        using var game = new TinyFarmGame(store, TinyFarmChapter.Village);
        game.Start();
        new TinyFarmWalkthrough(game).Portal("village-lane");
        game.Host.Execute(new SetSimulationModeCommand(TinyFarmSimulationMode.Playing));
        Tick(game.Host, 21);
        Assert.True(game.Save());
        using var loaded = new TinyFarmGame(store, TinyFarmChapter.Village);
        Assert.True(loaded.Load());
        Assert.Equal(TinyFarmSemanticHash.Compute(game.State), TinyFarmSemanticHash.Compute(loaded.State));
        var ada = TinyFarmVillageLife.Ada;
        Assert.Equal(new SceneAnchorId("ada.pantry"), game.Host.Session.NavigationTargetFor(ada));
        Assert.Equal(game.Host.Session.NavigationTargetFor(ada), loaded.Host.Session.NavigationTargetFor(ada));
        loaded.Host.Execute(new SetSimulationModeCommand(TinyFarmSimulationMode.Playing));
        Tick(loaded.Host, 10);
        AssertAtStop(loaded.Host, ada);
    }

    [Fact]
    public void WalkEveryShiftForThreeDays()
    {
        var host = Start();
        var actors = host.Session.State.Actors.Where(TinyFarmAgentPolicy.IsScheduled).Select(a => a.Id).ToArray();
        var missed = new HashSet<string>();
        var previous = new Dictionary<ActorId, SceneAnchorId>();
        var departures = new Dictionary<ActorId, int>();
        for (int elapsed = 0; elapsed < 2800 && host.Session.State.Day <= 3; elapsed++)
        {
            Tick(host, 1);
            var world = host.Session.State;
            if (world.Minute % 5 != 0)
            {
                continue;
            }
            foreach (var id in actors)
            {
                var decision = TinyFarmNpcSchedule.Decide(definitions.Schedules, id, world.Minute,
                    TinyFarmNpcController.CurrentAnchor(world, world.Actor(id), definitions.Scenes, definitions.Schedules),
                    energy: world.EnergyFor(id).Energy);
                // A higher priority visit may have just ended inside a much longer shift.
                if (!previous.TryGetValue(id, out var target) || target != decision.SelectedAnchor)
                {
                    previous[id] = decision.SelectedAnchor;
                    departures[id] = world.Minute;
                }
                if (world.Minute - departures[id] < 25)
                {
                    continue;
                }
                var stop = definitions.Scenes.GetAnchor(decision.SelectedAnchor);
                var actor = world.ActorScene(id);
                if (actor.Scene != stop.Scene || actor.WorldPosition.SquaredDistance(stop.Position)
                    > (long)stop.ArrivalRadiusUnits * stop.ArrivalRadiusUnits)
                {
                    missed.Add($"{id} heading to {stop.Id} from {actor.Scene} {actor.Position}");
                }
            }
        }
        Assert.Equal(4, host.Session.State.Day);
        Assert.True(missed.Count == 0, string.Join(Environment.NewLine, missed.Take(30)));
    }

    [Fact]
    public void NoonBellRequiresTheKeeperAndRingsOnce()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        var input = new InputManEngine(GameControls.CreateProfile());
        game.Start();
        input.SetMaps(game.Contexts);
        input.Tick(new InputSnapshot(new Dictionary<ControlKey, bool>(), new Dictionary<ControlKey, float>()), 1, 0);
        game.Execute(new WaitIntent(239));
        game.Advance(TimeSpan.FromSeconds(1), input.CurrentFrame, true);
        game.Advance(TimeSpan.FromSeconds(1), input.CurrentFrame, true);
        Assert.Single(game.PendingAudio, cue => cue.Asset == TinyFarmAudioAssets.ChapelBell);

        new TinyFarmWalkthrough(game).Portal("residence-entrance");
        new TinyFarmWalkthrough(game).ApproachObject(SceneObjectKind.Bed, "player-bed");
        for (int day = 2; day <= 21; day++)
        {
            game.Execute(new SleepIntent());
        }
        Assert.Equal(21, game.State.Day);
        new TinyFarmWalkthrough(game).Portal("residence-exit");
        game.Execute(new WaitIntent(240));
        game.Execute(new WaitIntent(119));
        Assert.Equal(TinyFarmSceneIds.Town, game.State.ActorScene(TinyFarmVillageLife.Nell).Scene);
        game.PendingAudio.Clear();
        game.Advance(TimeSpan.FromSeconds(1), input.CurrentFrame, true);
        Assert.DoesNotContain(game.PendingAudio, cue => cue.Asset == TinyFarmAudioAssets.ChapelBell);
    }

    [Fact]
    public void FairUpgradeKeepsThePlayerAndAddsJustThreeResidents()
    {
        using var old = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Fair);
        old.Start();
        var walk = new TinyFarmWalkthrough(old);
        walk.Portal("village-lane");
        walk.Portal("chapel-entrance");
        var schema = TinyFarmDeliverancePersistence.SnapshotJson;
        var node = JsonSerializer.SerializeToNode(old.Persistence.CaptureSnapshot(), schema)!;
        var updated = TinyFarmChapterUpgrade.AddResidents(node, definitions);
        var snapshot = updated.Deserialize(schema)!;
        Assert.Equal(definitions.Identity, snapshot.DefinitionHash);
        Assert.Equal(old.State.Slice!.Fair, snapshot.World.Slice!.Fair);
        Assert.Equal(old.State.ActorScene(TinyFarmIds.Player), snapshot.World.ActorScene(TinyFarmIds.Player));
        Assert.Equal(old.State.Actors.Count + 3, snapshot.World.Actors.Count);
        Assert.Throws<InvalidDataException>(() => TinyFarmChapterUpgrade.AddResidents(updated, definitions));
    }

    [Fact]
    public void ReplayIncludesTheExpandedCast()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("village-lane");
        walk.Portal("tavern-entrance");
        walk.Portal("tavern-exit");
        walk.Portal("farm-lane");
        Assert.Equal(TinyFarmSemanticHash.Compute(game.State), walk.Replay().FinalHash);
    }

    private TinyFarmSimulationHost Start(INavigationPlanner? planner = null)
    {
        var world = TinyFarmVillageLife.Start(definitions);
        var session = planner is null
            ? new TinyFarmSession(world, definitions)
            : new TinyFarmSession(world, definitions, planner);
        return new TinyFarmSimulationHost(session, definitions, TinyFarmSimulationMode.Playing,
            new TinyFarmSimulationRates(NormalRealSecondsPerGameMinute: 1));
    }

    private static void Tick(TinyFarmSimulationHost host, int minutes)
    {
        for (int i = 0; i < minutes; i++)
        {
            host.AdvanceHostTime(TimeSpan.FromSeconds(1));
        }
    }

    private void AssertAtStop(TinyFarmSimulationHost host, ActorId id)
    {
        var world = host.Session.State;
        var decision = TinyFarmNpcSchedule.Decide(definitions.Schedules, id, world.Minute);
        var stop = definitions.Scenes.GetAnchor(decision.SelectedAnchor);
        var actor = world.ActorScene(id);
        Assert.True(actor.Scene == stop.Scene && actor.WorldPosition.SquaredDistance(stop.Position)
            <= (long)stop.ArrivalRadiusUnits * stop.ArrivalRadiusUnits,
            $"{id} at {world.Minute} in {actor.Scene} {actor.WorldPosition}, expected {stop.Id} {stop.Scene} {stop.Position}");
    }

    private sealed class ClosedDoor : INavigationPlanner
    {
        private readonly DotRecastNavigationPlanner planner = new(followTileCenters: true);
        public bool Open { get; set; }
        public int Failures { get; private set; }

        public NavigationPath FindPath(SceneDefinition scene, ScenePosition start, ScenePosition goal)
        {
            if (!Open && scene.Id == TinyFarmSceneIds.Town)
            {
                Failures++;
                return new NavigationPath(scene.Id, [], NavigationFailure.NoPath, 0, 0, "Market gate closed");
            }
            return planner.FindPath(scene, start, goal);
        }
    }
}
