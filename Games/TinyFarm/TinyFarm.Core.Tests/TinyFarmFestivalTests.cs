using System.Text.Json;
using TinyFarm.InputMan;
using TinyFarm.Runtime;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmFestivalTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private readonly TinyFarmDefinitions definitions = TinyFarmFestivalContent.Load();

    [Theory]
    [InlineData(21, "LHHL")]
    [InlineData(49, "HLLH")]
    [InlineData(77, "LLHH")]
    [InlineData(105, "HLHL")]
    [InlineData(133, "LHHL")]
    public void EachSeasonBringsSixResidentsAndANewCall(int show, string peal)
    {
        var state = Square(show);
        Assert.True(TinyFarmFestival.Playing(state));
        Assert.Equal(peal, TinyFarmFestival.Season(state).Peal);
        foreach (int time in new[] { 360, 719, 720, 1079, 1080, 1319 })
        {
            var stations = new HashSet<ScenePosition>();
            foreach (var resident in TinyFarmStories.Original)
            {
                int minute = (show - 1) * 1440 + time;
                var decision = TinyFarmNpcSchedule.Decide(definitions.Schedules, resident.Speaker, minute);
                var anchor = definitions.Scenes.GetAnchor(decision.SelectedAnchor);
                Assert.Equal(TinyFarmSceneIds.Town, anchor.Scene);
                Assert.True(stations.Add(anchor.Position));
            }
            Assert.Equal(6, stations.Count);
        }
        var ring = new FestivalIntent(show, FestivalActivity.Bells, peal);
        var result = RoundTrip(Act(state, ring));
        Assert.True(TinyFarmFestival.Today(result).Rang);
        result.Minute += 1440;
        Assert.False(TinyFarmFestival.Today(result).Rang);
        Assert.False(TinyFarmFestival.Playing(result));
        Act(result, ring, IntentReason.FairClosed);
    }

    [Fact]
    public void BellsRequireTheRightAnswerAndLunchAndLanternsRespectTheClock()
    {
        var state = Square(21);
        var bells = new FestivalIntent(21, FestivalActivity.Bells, "LHHL");
        Act(state, bells with { Answer = "LLHH" }, IntentReason.InvalidFestivalChoice);
        Act(state, bells with { Day = 49 }, IntentReason.FairClosed);
        Act(state, bells with { Activity = (FestivalActivity)99 }, IntentReason.FairClosed);
        state = Act(state, bells);
        Act(state, bells, IntentReason.AlreadyEntered);
        var meal = new FestivalIntent(21, FestivalActivity.Table, "ada");
        state.Minute = 20 * 1440 + 719;
        Act(state, meal, IntentReason.FairClosed);
        state.Minute++;
        Act(state, meal with { Answer = "stranger" }, IntentReason.InvalidFestivalChoice);
        var player = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with
        {
            Rpg = player.Rpg! with { SpiritCurrent = 1 }
        };
        state = RoundTrip(Act(state, meal));
        Assert.Equal(7, state.Actor(Player).Rpg!.SpiritCurrent);
        Assert.Equal(2, TinyFarmFriendships.Get(state, TinyFarmVillageLife.Ada).Points);
        Act(state, meal with { Answer = "bram" }, IntentReason.AlreadyEntered);
        var boat = new FestivalIntent(21, FestivalActivity.Lanterns, "river");
        state.Minute = 20 * 1440 + 1079;
        Act(state, boat, IntentReason.FairClosed);
        state.Minute++;
        state = RoundTrip(Act(state, boat));
        Assert.Equal(new FestivalDay(21, true, "ada", "river"), TinyFarmFestival.Today(state));
        Assert.Equal(2, TinyFarmFriendships.Get(state, TinyFarmIds.Elias).Points);
        Assert.Equal(2, TinyFarmFriendships.Get(state, TinyFarmVillageLife.Nell).Points);
        Assert.Equal(player.Money, state.Actor(Player).Money);
        Assert.Equal(0, state.Slice!.Fair!.Ribbons);
        Act(state, boat with { Answer = "home" }, IntentReason.AlreadyEntered);
        state.Minute = 20 * 1440 + 1320;
        Act(state, boat, IntentReason.FairClosed);
    }

    [Fact]
    public void TheFarmCannotJudgeAndTheSquareCannotAcceptMissingEntries()
    {
        var state = TinyFarmVillageLife.Start(definitions);
        state.Minute = 20 * 1440 + 510;
        var entry = new EnterFairIntent(TinyFarmGiants.Id(1));
        Assert.True(TinyFarmFair.Open(state));
        Act(state, entry, IntentReason.FairClosed);
        Act(state, new FestivalIntent(21, FestivalActivity.Bells, "LHHL"), IntentReason.FairClosed);
        Act(Square(21), entry, IntentReason.ItemNotOwned);
    }

    [Fact]
    public void OrdersAndFriendsSurviveTheMoveAndInvalidActivitiesCannotBeSaved()
    {
        var previous = TinyFarmCommerceContent.Load();
        var world = TinyFarmVillageLife.Start(previous);
        var commerce = new CommerceProgress(1, Forged: true, AcceptedDay: 1);
        world.Slice = world.Slice! with
        {
            Fair = new FairProgress(DeliveryDay: 1),
            Commerce = commerce,
            Friends = [new Friendship(TinyFarmVillageLife.Nell, 5, 1, 0, null, [])]
        };
        using var old = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(previous, world));
        var schema = TinyFarmDeliverancePersistence.SnapshotJson;
        var node = JsonSerializer.SerializeToNode(old.Persistence.CaptureSnapshot(), schema)!;
        var upgraded = TinyFarmChapterUpgrade.AddFestival(node, definitions);
        var saved = RoundTrip(upgraded.Deserialize(schema)!.World);
        Assert.Equal(world.Slice.Fair, saved.Slice!.Fair);
        Assert.Equal(commerce, saved.Slice.Commerce);
        Assert.Equal(5, TinyFarmFriendships.Get(saved, TinyFarmVillageLife.Nell).Points);
        Assert.Throws<InvalidDataException>(() => TinyFarmChapterUpgrade.AddFestival(upgraded, definitions));
        var state = Square(21);
        foreach (var invalid in new[] { new FestivalDay(20, true), new FestivalDay(49, true),
            new FestivalDay(21, Guest: "ada"), new FestivalDay(21, Wish: "river"), new FestivalDay(21) })
        {
            state.Slice = state.Slice! with { Fair = state.Slice.Fair! with { Festival = invalid } };
            Assert.Throws<InvalidDataException>(() => TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions));
        }
    }

    [Fact]
    public void AWholeEveningReplaysWithTheSameGuestWishAndBonds()
    {
        var initial = Square(21);
        initial.Minute = 20 * 1440 + 1100;
        var state = initial;
        var tape = new List<TinyFarmReplayRecord>();
        FestivalIntent[] actions =
        [
            new(21, FestivalActivity.Bells, "LHHL"),
            new(21, FestivalActivity.Table, "sela"),
            new(21, FestivalActivity.Lanterns, "roots")
        ];
        foreach (var action in actions)
        {
            var envelope = new IntentEnvelope(Player, action, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Act(state, action);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        var replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "village", tape);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);
    }

    private TinyFarmState Square(int day)
    {
        var world = TinyFarmVillageLife.Start(definitions);
        world.Minute = (day - 1) * 1440 + 360;
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, world));
        game.Start();
        game.Execute(new WaitIntent(150));
        new TinyFarmWalkthrough(game).Portal("village-lane");
        return game.State.DeepCopy();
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
