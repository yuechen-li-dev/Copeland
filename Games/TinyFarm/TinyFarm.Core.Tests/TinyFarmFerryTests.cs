using InputMan.Core;
using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmFerry;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmFerryTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private readonly TinyFarmDefinitions definitions = TinyFarmGrandContent.Load();

    [Fact]
    public void RestoreFromTheShoreWithSalvageAndTwoRealConversations()
    {
        var state = Bank();
        var inspect = new FerryIntent(FerryAction.Inspect, 1);
        Act(state, inspect, IntentReason.WrongLocation);
        AtBell(state);
        var shore = state.ActorScene(Player);
        state = Act(state, inspect);
        Act(state, inspect, IntentReason.FerryUnavailable);
        Meet(state, TinyFarmIds.Elias);
        state = Act(state, new TalkIntent(TinyFarmIds.Elias));
        Assert.True(state.Slice!.Ferry!.Chart);
        Assert.False(state.Slice.Ferry.Call);
        AtBell(state);
        var buy = new FerryIntent(FerryAction.Salvage, 1);
        Act(state, buy, IntentReason.FerryUnavailable);
        Meet(state, TinyFarmFestival.Nell);
        state = RoundTrip(Act(state, new TalkIntent(TinyFarmFestival.Nell)));
        Assert.Equal(LandingStage.Beam, Stage(state));
        AtBell(state);
        Assert.Equal(shore, state.ActorScene(Player));
        Act(state, buy with { Action = FerryAction.Timber }, IntentReason.MissingIngredient);
        Act(state, buy with { Day = 2 }, IntentReason.FerryUnavailable);
        state = RoundTrip(Act(state, buy));
        Act(state, buy, IntentReason.FerryUnavailable);
        Assert.Equal(6, state.Actor(Player).Money);
        var supper = new FerryIntent(FerryAction.Provision, 1);
        Act(state, supper, IntentReason.FerryUnavailable);
        state.Minute += 1440;
        supper = supper with { Day = 2 };
        Act(state, supper, IntentReason.InsufficientFunds);
        SetMoney(state, 8);
        Act(state, supper, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 2));
        state = RoundTrip(Act(state, supper));
        Assert.Equal(0, state.Actor(Player).Money);
        Assert.Equal(0, state.ProductCount(Player, TinyFarmIds.Turnip));
        Assert.Equal(LandingStage.Decking, Stage(state));
        Act(state, new FerryIntent(FerryAction.Ring, 2), IntentReason.FerryUnavailable);
    }

    [Fact]
    public void LastMinuteCallLetsThePilotDockBeforeTheClockResumes()
    {
        var state = Repaired();
        state.Minute = 2 * 1440 + Departure - 1;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 1));
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var input = new InputManEngine(GameControls.CreateProfile());
        input.SetMaps(game.Contexts);
        input.Tick(new InputSnapshot(new Dictionary<ControlKey, bool>
        {
            [Controls.Key(KeyboardKey.E)] = true
        }, new Dictionary<ControlKey, float>()), 1, 0);
        game.Handle(input.CurrentFrame);
        Assert.Equal(TinyFarmScreen.Ferry, game.Screen);
        game.DispatchMenu(TinyFarmUiActions.Ferry[FerryAction.Ring]);
        Assert.Equal(LandingStage.Bell, Stage(game.State));
        game.DispatchMenu(TinyFarmUiActions.Ferry[FerryAction.Ring]);
        Assert.Equal(TinyFarmScreen.Playing, game.Screen);
        for (int i = 0; i < 4; i++)
        {
            game.Advance(TimeSpan.FromSeconds(1), input.CurrentFrame, true);
        }
        Assert.Equal(Departure - 1, game.State.Minute % 1440);
        Assert.Equal(TinyFarmScreen.Ferry, game.Screen);
        game.DispatchMenu(TinyFarmUiActions.Ferry[FerryAction.Exchange]);
        Assert.Equal(3, game.State.Slice!.Ferry!.Exchanged);
        game.DispatchMenu(TinyFarmUiActions.Close);
        game.Advance(TimeSpan.FromSeconds(1), input.CurrentFrame, true);
        Assert.Null(Visitor(game.State));
    }

    [Theory]
    [InlineData(539, false)]
    [InlineData(540, true)]
    [InlineData(1019, true)]
    [InlineData(1020, false)]
    public void PilotOnlyRespondsInDaylight(int minute, bool available)
    {
        var state = Repaired();
        state.Minute = 2 * 1440 + minute;
        var ring = new FerryIntent(FerryAction.Ring, 3);
        if (!available)
        {
            Act(state, ring, IntentReason.FerryUnavailable);
            Assert.Null(Visitor(state));
            return;
        }
        state = RoundTrip(Act(state, ring));
        Act(state, ring, IntentReason.FerryUnavailable);
        Assert.Equal(RiverVisitor.Tavi, Visitor(state));
        state.Minute = 2 * 1440 + Departure;
        Assert.Null(Visitor(state));
        Assert.Equal(6, NextVisit(state));
        Act(state, new FerryIntent(FerryAction.Exchange, 3), IntentReason.FerryUnavailable);
        Meet(state, TinyFarmFestival.Nell);
        state = RoundTrip(Act(state, new TalkIntent(TinyFarmFestival.Nell)));
        Assert.True(state.Slice!.Ferry!.ToldNell);
    }

    [Fact]
    public void MissedBoatsStayOnScheduleAndFullSaltStackLeavesTheOrderOpen()
    {
        var state = Act(Repaired(), new FerryIntent(FerryAction.Ring, 3));
        var trade = new FerryIntent(FerryAction.Exchange, 3);
        Act(state, trade, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 2));
        state = RoundTrip(Act(state, trade));
        Assert.Equal(20, state.Actor(Player).Money);
        Act(state, trade, IntentReason.FerryUnavailable);
        state.Minute += 1440;
        Assert.Null(Visitor(state));
        Act(state, trade with { Day = 4 }, IntentReason.FerryUnavailable);

        state.Minute = 113 * 1440 + Arrival;
        Assert.Equal(RiverVisitor.Zora, Visitor(state));
        Act(state, trade, IntentReason.FerryUnavailable);
        trade = trade with { Day = 114 };
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmCommerce.Flour, 2));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Salt, TinyFarmCrafting.StackLimit - 1));
        Act(state, trade, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAll(row => row.Actor == Player && row.Product == Salt);
        state = RoundTrip(Act(state, trade));
        Assert.Equal(27, state.Actor(Player).Money);
        Assert.Equal(1, state.ProductCount(Player, TinyFarmCommerce.Flour));
        Assert.Equal(2, state.ProductCount(Player, Salt));
        Act(state, trade, IntentReason.FerryUnavailable);
    }

    [Fact]
    public void InvalidOrderOfRepairsOrOffScheduleCargoCannotBeSaved()
    {
        var state = Act(Repaired(), new FerryIntent(FerryAction.Ring, 3));
        var log = state.Slice!.Ferry!;
        state.Minute += 1440;
        foreach (var bad in new[] { log with { Found = 0 }, log with { Call = false }, log with { Chart = false },
            log with { Frame = 2 }, log with { Supper = 1 }, log with { Opened = 2 }, log with { Exchanged = 4 },
            log with { Opened = 0, ToldNell = true } })
        {
            state.Slice = state.Slice with { Ferry = bad };
            Assert.Throws<InvalidDataException>(() => TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions));
        }
    }

    [Fact]
    public void FirstCallAndCargoReplayFromTheSamePier()
    {
        var start = Repaired();
        start.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 1));
        var state = start;
        var records = new List<TinyFarmReplayRecord>();
        foreach (var action in new[] { FerryAction.Ring, FerryAction.Exchange })
        {
            var intent = new FerryIntent(action, 3);
            var envelope = new IntentEnvelope(Player, intent, state.Minute, records.Count, IntentSourceKind.Human);
            state = Act(state, intent);
            records.Add(new TinyFarmReplayRecord(records.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        var replay = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village", records);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);
    }

    private TinyFarmState Repaired()
    {
        var state = Bank();
        AtBell(state);
        state.Slice = state.Slice! with { Ferry = new FerryProgress(1, true, true, 1, 2) };
        state.Minute = 2 * 1440 + Arrival;
        return state;
    }

    private static TinyFarmState Bank()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("village-lane");
        walk.Walk(new GridPosition(8, 6));
        walk.Walk(new GridPosition(20, 7));
        walk.Walk(new GridPosition(27, 7));
        walk.Portal("ferry-path");
        return game.State.DeepCopy();
    }

    private static void AtBell(TinyFarmState state)
    {
        var tile = ScenePosition.FromGrid(new GridPosition(8, 7));
        int index = state.ActorSceneIndex(Player);
        state.MutableActorScenes[index] = new ActorSceneState(Player, Landing, tile, ActorFacing.Up);
        int player = state.MutableActors.FindIndex(row => row.Id == Player);
        state.MutableActors[player] = state.Actor(Player) with { Location = TinyFarmIds.TownSquare };
    }

    private static void Meet(TinyFarmState state, ActorId id)
    {
        var person = state.ActorScene(id);
        int index = state.MutableActorScenes.FindIndex(row => row.Actor == Player);
        state.MutableActorScenes[index] = person with { Actor = Player };
        int player = state.MutableActors.FindIndex(row => row.Id == Player);
        state.MutableActors[player] = state.Actor(Player) with { Location = state.Actor(id).Location };
    }

    private static void SetMoney(TinyFarmState state, int money)
    {
        var player = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with { Money = money };
    }

    private TinyFarmState Act(TinyFarmState state, GameIntent action, IntentReason reason = IntentReason.None)
    {
        var envelope = new IntentEnvelope(Player, action, state.Minute, 0, IntentSourceKind.Human);
        var batch = new TinyFarmResolver(definitions).Resolve(state, [envelope]);
        var result = Assert.Single(batch.Results);
        Assert.Equal(reason, result.Reason);
        if (reason != IntentReason.None)
        {
            Assert.Equal(IntentResultStatus.Rejected, result.Status);
            Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(batch.State));
        }
        else
        {
            Assert.Equal(IntentResultStatus.Accepted, result.Status);
        }
        return batch.State;
    }

    private TinyFarmState RoundTrip(TinyFarmState state)
    {
        var bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        var loaded = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(loaded));
        return loaded;
    }
}
