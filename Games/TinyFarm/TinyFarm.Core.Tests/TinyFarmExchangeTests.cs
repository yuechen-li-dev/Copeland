using static TinyFarm.Core.TinyFarmExchange;
using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmFerry;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmExchangeTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private readonly TinyFarmDefinitions definitions = TinyFarmFeastContent.Load();

    private static readonly SeedExchangeIntent Gift = new(ExchangeAction.Meet, Potato, 6);
    private static readonly SeedExchangeIntent Send = new(ExchangeAction.Send, TinyFarmIds.TurnipCrop, 6);
    private static readonly SeedExchangeIntent Collect = new(ExchangeAction.Collect, Tomato, 9);

    [Fact]
    public void TheFirstBoatAndOrdinaryCommerceCannotIntroduceCrops()
    {
        var state = LandingDay(3);
        Assert.Equal(6, NextAmaru(state));
        Act(state, Gift with { Day = 3 }, IntentReason.ExchangeUnavailable);
        foreach (var id in new[] { Potato, Tomato })
        {
            Act(state, new SelectSeedIntent(id), IntentReason.UnknownCrop);
            Act(state, new BreedGiantIntent(id), IntentReason.UnknownCrop);
            Act(state, new SowGiantIntent(state.FarmPlots[0].Id, id), IntentReason.UnknownCrop);
            var crop = definitions.Crop(id);
            for (int day = 1; day <= 14; day++)
            {
                state.Minute = (day - 1) * 1440 + Arrival;
                var offers = TinyFarmCommerce.Offers(state, definitions, TradePage.Shelves);
                Assert.DoesNotContain(offers, row => row.Output == crop.SeedItemId);
            }
        }
    }

    [Fact]
    public void PresenceTimeAndCrewMatterEvenWithAnOpenLog()
    {
        var state = LandingDay(6);
        var position = state.ActorScene(Player);
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = position with
        {
            WorldPosition = ScenePosition.FromGrid(new GridPosition(1, 7))
        };
        Act(state, Gift, IntentReason.WrongLocation);
        AtBell(state);
        state.Minute--;
        Act(state, Gift, IntentReason.ExchangeUnavailable);
        state.Minute++;
        Act(state, Gift with { Day = 5 }, IntentReason.ExchangeUnavailable);
        Act(state, Send, IntentReason.ExchangeUnavailable);
        state = Act(state, Gift);
        Assert.Equal(3, state.ProductCount(Player, definitions.Crop(Potato).SeedItemId));
        Assert.Equal(Potato, state.SelectedCrop);
        Assert.False(Known(state, Tomato));
        Act(state, Gift, IntentReason.ExchangeUnavailable);
        Act(state, Send with { Crop = Potato }, IntentReason.ExchangeUnavailable);
        Act(state, Send with { Crop = new CropId("spinach") }, IntentReason.MissingIngredient);
        state.Minute = 5 * 1440 + Departure;
        Assert.Equal(12, NextAmaru(state));
        Act(state, Send, IntentReason.ExchangeUnavailable);
    }

    [Fact]
    public void LetterRemembersTheDonatedLineAndWaitsThroughWinter()
    {
        var state = Act(LandingDay(6), Gift);
        var turnip = TinyFarmIds.TurnipCrop;
        state.Slice = state.Slice! with { Fields = state.Slice.Fields!.Register(turnip, 4) };
        int start = state.ProductCount(Player, TinyFarmIds.TurnipSeed);
        state = RoundTrip(Act(state, Send));
        Assert.Equal(start - 1, state.ProductCount(Player, TinyFarmIds.TurnipSeed));
        Act(state, Send, IntentReason.ExchangeUnavailable);
        state.Slice = state.Slice! with { Fields = state.Slice.Fields!.Register(turnip, 5) };
        state.Minute = 8 * 1440 + Arrival - 1;
        Act(state, Collect, IntentReason.ExchangeUnavailable);
        state.Minute++;
        Act(state, Collect with { Crop = Potato }, IntentReason.ExchangeUnavailable);
        state.Minute = 114 * 1440 + Departure;
        Assert.Null(Visitor(state));
        var late = Collect with { Day = 115 };
        state = RoundTrip(Act(state, late));
        Assert.Equal(115, Entry(state, Tomato).Arrived);
        Assert.Equal(4, state.Slice!.Exchange!.Letter!.Level);
        Assert.Equal(2, state.ProductCount(Player, definitions.Crop(Tomato).SeedItemId));
        Act(state, late, IntentReason.ExchangeUnavailable);
        state.Minute = 116 * 1440 + Arrival;
        state = Act(state, Send with { Day = 117 });
        Assert.Equal(5, state.Slice!.Exchange!.Pending!.Level);
        state.Minute = 119 * 1440 + Arrival;
        state = RoundTrip(Act(state, new SeedExchangeIntent(ExchangeAction.Collect, Potato, 120)));
        Assert.Equal(6, Entry(state, Potato).Arrived);
        Assert.Equal(5, state.ProductCount(Player, definitions.Crop(Potato).SeedItemId));
    }

    [Fact]
    public void RecoveryRequiresExhaustingBothBagsAndTakesOneVisit()
    {
        var state = Act(LandingDay(6), Gift);
        var crop = definitions.Crop(Potato);
        var replace = new SeedExchangeIntent(ExchangeAction.Replace, Potato, 6);
        Act(state, replace, IntentReason.ExchangeUnavailable);
        state.MutableInventoryStacks.RemoveAll(stack => stack.Product == crop.SeedItemId);
        state.MutableInventoryStacks.Add(new InventoryStack(TinyFarmIds.ShippingChest, crop.HarvestItemId, 1));
        Act(state, replace, IntentReason.ExchangeUnavailable);
        state.MutableInventoryStacks.RemoveAll(stack => stack.Product == crop.HarvestItemId);
        state = RoundTrip(Act(state, replace));
        Assert.Equal(1, state.ProductCount(Player, crop.SeedItemId));
        state.MutableInventoryStacks.RemoveAll(stack => stack.Product == crop.SeedItemId);
        Act(state, replace, IntentReason.ExchangeUnavailable);
        state.Minute = 11 * 1440 + Arrival;
        state = Act(state, replace with { Day = 12 });
        Assert.Equal(12, Entry(state, Potato).Replaced);
    }

    [Fact]
    public void FullBagKeepsTheParcelAndSavingSeedCanReuseAFreedSlot()
    {
        var state = Act(Act(LandingDay(6), Gift), Send);
        state.Minute = 8 * 1440 + Arrival;
        state.MutableInventoryStacks.RemoveAll(stack => stack.Actor == Player);
        foreach (var item in definitions.Items.Where(item => item.Id != definitions.Crop(Tomato).SeedItemId)
            .Take(TinyFarmCrafting.BagSlots))
        {
            state.MutableInventoryStacks.Add(new InventoryStack(Player, item.Id, 1));
        }
        Act(state, Collect, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAll(stack => stack.Actor == Player);
        state = Act(state, Collect);
        var crop = definitions.Crop(Tomato);
        state.MutableInventoryStacks.RemoveAll(stack => stack.Actor == Player);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, crop.HarvestItemId, 1));
        foreach (var item in definitions.Items.Where(item => item.Id != crop.SeedItemId && item.Id != crop.HarvestItemId)
            .Take(TinyFarmCrafting.BagSlots - 1))
        {
            state.MutableInventoryStacks.Add(new InventoryStack(Player, item.Id, 1));
        }
        var save = new SeedExchangeIntent(ExchangeAction.SaveSeed, Tomato, 9);
        state = Act(state, save);
        Assert.Equal(2, state.ProductCount(Player, crop.SeedItemId));
        Assert.Equal(0, state.ProductCount(Player, crop.HarvestItemId));
        Act(state, save, IntentReason.MissingIngredient);
    }

    [Fact]
    public void InvalidArrivalDatesAndForgedLettersCannotLoad()
    {
        var state = Act(Act(LandingDay(6), Gift), Send);
        var log = state.Slice!.Exchange!;
        state.Slice = state.Slice with { Exchange = log.Update(new AlmanacEntry(Potato, 3)) };
        Assert.Throws<InvalidDataException>(() => Validate(state, definitions));
        state.Slice = state.Slice with { Exchange = log with { Pending = log.Pending! with { Level = 11 } } };
        Assert.Throws<InvalidDataException>(() => Validate(state, definitions));
        state.Slice = state.Slice with { Exchange = log.Update(new AlmanacEntry(Tomato, 6)) };
        Assert.Throws<InvalidDataException>(() => Validate(state, definitions));
    }

    [Fact]
    public void OpeningTheExchangeReplaysFromSerializedIntents()
    {
        var start = LandingDay(6);
        var state = start;
        var records = new List<TinyFarmReplayRecord>();
        foreach (var intent in new[] { Gift, Send })
        {
            var envelope = new IntentEnvelope(Player, intent, state.Minute, records.Count, IntentSourceKind.Human);
            state = Act(state, intent);
            records.Add(new TinyFarmReplayRecord(records.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        var replay = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village", records);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);
    }

    private static TinyFarmState LandingDay(int day)
    {
        var state = Bank();
        AtBell(state);
        state.Minute = (day - 1) * 1440 + Arrival;
        state.Slice = state.Slice! with { Ferry = new FerryProgress(1, true, true, 1, 2, 3) };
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
