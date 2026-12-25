using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmGuild;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmGuildTests : TinyFarmTrialFarm
{
    private TinyFarmState Burrow(string landmark, bool clear = true)
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        if (clear)
        {
            walk.ClearOldBurrow();
            walk.Walk(new GridPosition(8, 7));
        }
        walk.Portal("farm-exit");
        walk.Walk(new GridPosition(13, 8));
        walk.Walk(new GridPosition(16, 8));
        walk.Walk(new GridPosition(19, 4));
        walk.Portal("dungeon-entrance");
        walk.ApproachObject(SceneObjectKind.Landmark, "guild-" + landmark);
        return RoundTrip(game.State);
    }

    [Fact]
    public void OnlyClearedGroundYieldsGameAndOneCatchWaitsSafelyAcrossSeveralDawns()
    {
        var set = new BurrowIntent(BurrowAction.SetTrap, 1);
        Act(Burrow("trap", clear: false), set, IntentReason.BurrowUnavailable);
        var state = Burrow("trap");
        Act(state, new BurrowIntent(BurrowAction.TakeSample, 1), IntentReason.WrongLocation);
        state = RoundTrip(Act(state, set));
        Act(state, set, IntentReason.BurrowUnavailable);
        var check = new BurrowIntent(BurrowAction.CheckTrap, 1);
        Act(state, check, IntentReason.BurrowUnavailable);
        state.Minute += 5 * 1440;
        Act(state, check, IntentReason.BurrowUnavailable);
        check = check with { Day = 6 };
        var full = state.DeepCopy();
        full.MutableInventoryStacks.Add(new InventoryStack(Player, Pheasant, TinyFarmCrafting.StackLimit));
        Act(full, check, IntentReason.InventoryFull);
        state = RoundTrip(Act(state, check));
        Assert.Equal(1, state.ProductCount(Player, Pheasant));
        Assert.Equal(1, Progress(state).Caught);
        Act(state, check, IntentReason.BurrowUnavailable);
        state = Act(state, set with { Day = 6 });
        Act(state, check, IntentReason.BurrowUnavailable);
    }

    [Fact]
    public void OneSamplePerKillAndTheNextFightDoesNotUndoMarasChapter()
    {
        var start = Burrow("bell");
        Assert.True(Progress(start).SampleWaiting);
        var take = new BurrowIntent(BurrowAction.TakeSample, 1);
        var ring = new BurrowIntent(BurrowAction.Ring, 1);
        var tomorrow = start.DeepCopy();
        tomorrow.Minute += 1440;
        Act(tomorrow, ring with { Day = 2 }, IntentReason.BurrowUnavailable);
        var state = RoundTrip(Act(start, take));
        var tape = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village",
            [new TinyFarmReplayRecord(0, new IntentEnvelope(Player, take, start.Minute, 0, IntentSourceKind.Human),
                TinyFarmSemanticHash.Compute(state))]);
        var replay = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(tape));
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticReplay.Replay(replay, definitions, "village").FinalHash);
        Assert.Equal(1, state.ProductCount(Player, Sample));
        Act(state, take, IntentReason.BurrowUnavailable);
        Act(state, ring, IntentReason.BurrowUnavailable);
        state.Minute += 1440;
        state = RoundTrip(Act(state, ring with { Day = 2 }));
        Assert.False(TinyFarmSupper.BurrowCleared(state));
        Assert.True(TinyFarmSupper.HasClearedBurrow(state));
        Assert.Equal(4, state.Enemy(TinyFarmIds.DungeonSlime).CurrentHealth);
        Act(state, ring with { Day = 2 }, IntentReason.BurrowUnavailable);
    }

    [Fact]
    public void CounterRequiresHildaAndOnlyBuysWildGameAndIdentifiedJelly()
    {
        var state = Farm("butcher");
        state.Slice = state.Slice! with { Guild = new GuildProgress(Caught: 2, Slain: 35), Defeats = 1 };
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Pheasant, 2));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Sample, 1));
        Assert.True(definitions.Item(Sample).IsKeyItem);
        Assert.False(TinyFarmFriendships.CanOffer(state, definitions, Sample));
        Act(state, new EatIntent(Sample), IntentReason.MissingIngredient);
        var sale = new TradeIntent(TradeAction.GuildSale, 36, Pheasant);
        foreach (var other in new[] { Sample, Cut, new ProductId("pork"), new ProductId("pig"), new ProductId("bristle-fibre") })
        {
            Act(state, sale with { Product = other }, IntentReason.TradeUnavailable);
        }
        Act(state, sale with { Day = 35 }, IntentReason.TradeUnavailable);
        Act(Farm("square"), sale, IntentReason.StoreClosed);
        state.Minute += 9 * 60;
        Act(state, sale, IntentReason.StoreClosed);
        state.Minute -= 9 * 60;
        state = Act(state, sale);
        state = Act(state, new TradeIntent(TradeAction.DressGame, 36, Cut));
        Assert.Equal(1, state.ProductCount(Player, Cut));
        Act(state, sale, IntentReason.MissingIngredient);
        var identify = new TradeIntent(TradeAction.Identify, 36, Jelly);
        state = RoundTrip(Act(state, identify));
        Act(state, identify, IntentReason.MissingIngredient);
        state = RoundTrip(Act(state, sale with { Product = Jelly }));
        Assert.Equal(62, state.Actor(Player).Money);
        Assert.Equal(2, Progress(state).Sales);
        Assert.Equal(0, state.ProductCount(Player, Sample));
    }

    [Fact]
    public void FiresRunIndependentlyAndAFullBagLeavesTheBatchOnTheRack()
    {
        var state = Farm("butcher");
        var light = new TradeIntent(TradeAction.Smoke, 36, Smoked);
        Act(state, light, IntentReason.StoreClosed);
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        new TinyFarmWalkthrough(game).Portal("smoke-door");
        state = game.State.DeepCopy();
        state.Minute = 35 * 1440 + 20 * 60;
        state.Slice = state.Slice! with
        {
            Guild = new GuildProgress(Caught: 1, Slain: 35, Dressed: 1, Identified: 1),
            Defeats = 1
        };
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Cut, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Jelly, 1));
        state = Act(state, light);
        Act(state, light, IntentReason.TradeUnavailable);
        var oak = light with { Product = Glazed };
        Act(state, oak, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId("pork"), 1));
        state = RoundTrip(Act(state, oak));
        Assert.Equal(0, state.ProductCount(Player, Jelly));
        var collect = new TradeIntent(TradeAction.Unrack, 36, Smoked);
        Act(state, collect, IntentReason.TradeUnavailable);
        state.Minute += 1440;
        collect = collect with { Day = 37 };
        Act(state, collect with { Product = Glazed }, IntentReason.TradeUnavailable);
        var full = state.DeepCopy();
        full.MutableInventoryStacks.Add(new InventoryStack(Player, Smoked, TinyFarmCrafting.StackLimit));
        Act(full, collect, IntentReason.InventoryFull);
        state = Act(state, collect);
        Act(state, collect, IntentReason.TradeUnavailable);
        state = Act(state, new TradeIntent(TradeAction.PackRation, 37, Roll));
        state.Minute += 4 * 1440;
        state = RoundTrip(Act(state, collect with { Day = 41, Product = Glazed }));
        state = RoundTrip(Act(state, new TradeIntent(TradeAction.PackRation, 41, Pie)));
        Assert.Equal(1, state.ProductCount(Player, Pie));
        Assert.Equal(1, state.ProductCount(Player, Roll));
        Assert.Equal(35, state.Actor(Player).Money);
        Assert.Equal(0, Progress(state).Oak);
        Assert.Equal(0, Progress(state).Alder);
    }

    [Fact]
    public void PatrolAndSurveyShareOneDailyDispatchAndBuildTrust()
    {
        var state = Farm("butcher");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Roll, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Pie, 1));
        var dispatch = new TradeIntent(TradeAction.Outfit, 36, Pie);
        state = RoundTrip(Act(state, dispatch));
        Assert.Equal(83, state.Actor(Player).Money);
        Assert.Equal(2, TinyFarmFriendships.Get(state, TinyFarmProvisioner.Hilda).Points);
        var patrol = dispatch with { Product = Roll };
        Act(state, patrol, IntentReason.TradeUnavailable);
        state.Minute += 1440;
        state = RoundTrip(Act(state, patrol with { Day = 37 }));
        Assert.Equal(104, state.Actor(Player).Money);
        Assert.Equal(2, Progress(state).Trips);
        Assert.Equal(4, TinyFarmFriendships.Get(state, TinyFarmProvisioner.Hilda).Points);
    }

    [Theory]
    [InlineData("trail-roll", 1)]
    [InlineData("warden-pie", 2)]
    public void FullHealthRationsBlockExactlyTheirPromisedHits(string item, int charges)
    {
        var state = Burrow("bell", clear: false);
        var product = new ProductId(item);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, product, 2));
        state = RoundTrip(Act(state, new EatIntent(product)));
        Assert.Equal(charges, Progress(state).Guard);
        Assert.Equal(1, state.ProductCount(Player, product));
        for (int hit = 1; hit <= charges + 1; hit++)
        {
            state.Slice = state.Slice! with
            {
                SlimePosition = state.ActorScene(Player).WorldPosition,
                SlimePhase = SlimePhase.Lunge,
                SlimeTicks = 10,
                SlimeDirection = default,
                HurtTicks = 0
            };
            state = Act(state, new SliceTickIntent());
            Assert.Equal(Math.Max(0, charges - hit), Progress(state).Guard);
            Assert.Equal(hit > charges ? 10 : 12, state.Slice!.Health);
        }
    }

    [Fact]
    public void InvalidDatesPhantomSamplesAndInflatedGuardsAreRejected()
    {
        var state = Farm("butcher");
        foreach (var invalid in new GuildProgress[]
        {
            new(Sales: 1), new(Trapped: 37), new(SampleWaiting: true), new(Identified: 1), new(Guard: 3),
            new(Caught: 1, Dressed: 2), new(Alder: 10), new(Oak: 10), new(Delivered: 1, Trips: 2)
        })
        {
            state.Slice = state.Slice! with { Guild = invalid };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }
    }
}
