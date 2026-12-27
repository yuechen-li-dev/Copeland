using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmCommerce;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmLaneTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private readonly TinyFarmDefinitions definitions = TinyFarmShowContent.Load();

    [Theory]
    [InlineData(LaneProject.Glasshouse, LaneProject.Post)]
    [InlineData(LaneProject.Wheel, LaneProject.Market)]
    public void MusicFollowsMoveInDawnsAndRestoringEarlierSaves(LaneProject first, LaneProject second)
    {
        var state = Visit();
        var square = state.ActorScene(Player);
        SetMoney(state, 45);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Flour, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 2));
        state = Act(state, new RestoreCottageIntent(first, 1));
        var building = RoundTrip(state);
        Assert.Equal(Households.None, VillageSound.Observe(state, false).Residents);
        state = Dawn(state);
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = square;
        int index = state.MutableActors.FindIndex(actor => actor.Id == Player);
        state.MutableActors[index] = state.Actor(Player) with { Location = TinyFarmIds.TownSquare };
        state.Minute += 190;
        state = Act(state, new RestoreCottageIntent(second, 2));
        Assert.Equal(Households.None, VillageSound.Observe(state, false).Residents);

        var one = RoundTrip(Dawn(state));
        var firstVoice = TinyFarmLane.House(first) == TinyFarmLane.Orchard ? Households.Iona : Households.Corin;
        Assert.Equal(firstVoice, VillageSound.Observe(one, false).Residents);
        var both = RoundTrip(Dawn(one.DeepCopy()));
        Assert.Equal(Households.Both, VillageSound.Observe(both, false).Residents);
        Assert.Equal(Households.None, VillageSound.Observe(both, true).Residents);
        Assert.Equal(firstVoice, VillageSound.Observe(RoundTrip(one), false).Residents);
        Assert.Equal(Households.None, VillageSound.Observe(RoundTrip(building), false).Residents);
    }

    [Fact]
    public void PaymentIsAtomicAndOnlyTheChosenHouseOpensAfterTwoDawns()
    {
        var state = Visit();
        var house = TinyFarmLane.Orchard;
        var build = new RestoreCottageIntent(LaneProject.Glasshouse, 1);
        Act(state, build, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, house.Supply, 2));
        Act(state, build with { Day = 2 }, IntentReason.ProjectUnavailable);
        Act(state, build with { Project = (LaneProject)77 }, IntentReason.ProjectUnavailable);
        Act(state, new RestoreCottageIntent(LaneProject.Post, 1), IntentReason.InsufficientFunds);
        state = RoundTrip(Act(state, build));
        Assert.Equal(2, state.Actor(Player).Money);
        Assert.Equal(0, state.ProductCount(Player, house.Supply));
        Act(state, build, IntentReason.ProjectUnavailable);
        Act(state, build with { Project = LaneProject.Market }, IntentReason.ProjectUnavailable);
        Act(state, new CollectPacketIntent(1), IntentReason.ProjectUnavailable);
        state = RoundTrip(Dawn(state));
        Assert.False(TinyFarmOpeningRoutes.IsOpen(state, house.Home));
        Assert.False(TinyFarmFriendships.IsResident(state, house.Resident));
        state = RoundTrip(Dawn(state));
        Assert.True(TinyFarmOpeningRoutes.IsOpen(state, house.Home));
        Assert.False(TinyFarmOpeningRoutes.IsOpen(state, TinyFarmLane.Harbour.Home));
        Assert.Equal(house.Home, state.ActorScene(house.Resident).Scene);
        Assert.True(TinyFarmFriendships.IsResident(state, house.Resident));
        Assert.False(TinyFarmLane.Built(state, LaneProject.Market));
        Act(state, new CollectPacketIntent(3), IntentReason.WrongLocation);
        state.Slice = state.Slice! with { Lane = null };
        Assert.Throws<InvalidDataException>(() => TinyFarmLane.Validate(state));
    }

    [Fact]
    public void GlasshouseRotatesAtDawnAndAFullStackDoesNotWasteTheDailyPacket()
    {
        var state = Finish(LaneProject.Glasshouse, LaneProject.Wheel);
        var seed = TinyFarmLane.Packet(state, definitions);
        var take = new CollectPacketIntent(3);
        Act(state, take with { Day = 2 }, IntentReason.ProjectUnavailable);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, seed, TinyFarmCrafting.StackLimit));
        Act(state, take, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAll(stack => stack.Product == seed && stack.Actor == Player);
        state = RoundTrip(Act(state, take));
        Assert.Equal(1, state.ProductCount(Player, seed));
        Act(state, take, IntentReason.ProjectUnavailable);
        state.Minute += 1440;
        var next = TinyFarmLane.Packet(state, definitions);
        Assert.NotEqual(seed, next);
        Assert.Equal(1, Act(state, new CollectPacketIntent(4)).ProductCount(Player, next));
    }

    [Fact]
    public void UpgradedMillChargesOneCoinAndDeliversInThirtyMinutes()
    {
        var state = Finish(LaneProject.Glasshouse, LaneProject.Wheel);
        var mill = Visit("mill");
        foreach (var id in new[] { Player, TinyFarmVillageLife.Ada })
        {
            state.MutableActorScenes[state.ActorSceneIndex(id)] = mill.ActorScene(id);
            int i = state.MutableActors.FindIndex(actor => actor.Id == id);
            state.MutableActors[i] = state.Actor(id) with { Location = mill.Actor(id).Location };
        }
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Wheat, 1));
        int coins = state.Actor(Player).Money;
        state = RoundTrip(Act(state, new TradeIntent(TradeAction.Grind, 3)));
        Assert.Equal(coins - 1, state.Actor(Player).Money);
        var collect = new TradeIntent(TradeAction.Collect, 3);
        state.Minute += 29;
        Act(state, collect, IntentReason.TradeUnavailable);
        state.Minute++;
        Assert.Equal(2, Act(state, collect).ProductCount(Player, Flour));
    }

    [Fact]
    public void MarketRaisesAllSixQuotesAndPostHonoursAnExistingContract()
    {
        var state = Finish(LaneProject.Market, LaneProject.Post, accept: true);
        Assert.Equal(2, MillFee(state));
        Assert.Equal(60, GrindTime(state));
        foreach (var row in Offers(state, definitions, TradePage.Scales))
        {
            Assert.Equal(definitions.Item(row.Inputs.Single().Product).SellPrice, row.Coins);
        }
        Assert.Equal(8, Commission(state, definitions).Reward);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Flour, 1));
        state = RoundTrip(Act(state, new TradeIntent(TradeAction.Deliver, 3, Flour)));
        Assert.Equal(8, Commission(state, definitions).Reward);
        state.Minute += 1440;
        var ordinary = Visit();
        ordinary.Minute = state.Minute;
        Assert.Equal(Commission(ordinary, definitions).Reward + 3, Commission(state, definitions).Reward);
        Act(state, new CollectPacketIntent(4), IntentReason.ProjectUnavailable);
    }

    [Theory]
    [InlineData("iona", "turnip", MemoryChoice.First)]
    [InlineData("corin", "mill-pie", MemoryChoice.Second)]
    public void NeighboursRememberGiftsAndTellEachOtherAboutThePlayer(string name, string gift, MemoryChoice choice)
    {
        var state = Finish(LaneProject.Glasshouse, LaneProject.Post);
        var story = TinyFarmStories.All.Single(entry => entry.Speaker.Value == name);
        Meet(state, story.Speaker);
        var product = new ProductId(gift);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, product, 2));
        for (int day = 0; day < 2; day++)
        {
            state = Act(state, new OfferGiftIntent(story.Speaker, product));
            state.Minute += 1440;
        }
        Assert.Equal(10, TinyFarmFriendships.Get(state, story.Speaker).Points);
        state = RoundTrip(Act(state, new ShareMemoryIntent(story.Speaker, choice)));
        Assert.Null(TinyFarmStories.Echo(state, story.Confidant));
        state.Minute += 1440;
        Assert.Equal(story.Ending(choice).Echo, TinyFarmStories.Echo(state, story.Confidant));
    }

    [Fact]
    public void EightDistinctStationsAtTheFairAndNoDuplicateArrivals()
    {
        var state = Finish(LaneProject.Market, LaneProject.Wheel);
        state.Minute = 19 * 1440 + 500;
        state = RoundTrip(Dawn(state));
        foreach (int minute in new[] { 360, 720, 1080 })
        {
            var stations = new HashSet<ScenePosition>();
            foreach (var story in TinyFarmStories.All)
            {
                Assert.True(TinyFarmFriendships.IsResident(state, story.Speaker));
                var decision = TinyFarmNpcSchedule.Decide(definitions.Schedules, story.Speaker, 20 * 1440 + minute);
                var stop = definitions.Scenes.GetAnchor(decision.SelectedAnchor);
                Assert.Equal(TinyFarmSceneIds.Town, stop.Scene);
                Assert.True(stations.Add(stop.Position));
            }
            Assert.Equal(9, stations.Count);
        }
    }

    private TinyFarmState Finish(LaneProject orchard, LaneProject harbour, bool accept = false)
    {
        var state = Visit();
        var square = state.ActorScene(Player);
        SetMoney(state, 45);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Flour, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 2));
        if (accept)
        {
            state = Act(state, new TradeIntent(TradeAction.Accept, 1, Flour));
        }
        state = Act(state, new RestoreCottageIntent(harbour, 1));
        state = Act(state, new RestoreCottageIntent(orchard, 1));
        Assert.Equal(2, MillFee(state));
        state = RoundTrip(Dawn(Dawn(state)));
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = square;
        int index = state.MutableActors.FindIndex(actor => actor.Id == Player);
        state.MutableActors[index] = state.Actor(Player) with { Location = TinyFarmIds.TownSquare };
        state.Minute += 190;
        return state;
    }

    private TinyFarmState Dawn(TinyFarmState state)
    {
        state.Minute = (Today(state) - 1) * 1440 + TinyFarmCalendar.Bedtime - 1;
        return Act(state, new WaitIntent(1));
    }

    private static void Meet(TinyFarmState state, ActorId id)
    {
        var person = state.ActorScene(id);
        int index = state.MutableActorScenes.FindIndex(row => row.Actor == Player);
        state.MutableActorScenes[index] = person with { Actor = Player };
        int player = state.MutableActors.FindIndex(row => row.Id == Player);
        state.MutableActors[player] = state.Actor(Player) with { Location = state.Actor(id).Location };
    }

    private static TinyFarmState Visit(string? interior = null)
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        game.Execute(new WaitIntent(65));
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("village-lane");
        if (interior is not null)
        {
            walk.Portal(interior + "-entrance");
        }
        return game.State.DeepCopy();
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
