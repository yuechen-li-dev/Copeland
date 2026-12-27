using System.Text.Json;
using TinyFarm.InputMan;
using TinyFarm.Runtime;
using Xunit;
using static TinyFarm.Core.TinyFarmCommerce;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmCommerceTests
{
    private static readonly ActorId Player = TinyFarmIds.Player;
    private readonly TinyFarmDefinitions definitions = TinyFarmWildContent.Load();

    [Fact]
    public void StoreChecksVenueHoursAndClerkAndReservesTheSamePacketsAsHome()
    {
        var trade = new TradeIntent(TradeAction.Wheat, 1);
        var state = Visit("store");
        var seed = TinyFarmIds.TurnipSeed;
        int stock = state.ShopStock.Single(entry => entry.Product == seed).Count;
        state = Act(state, new TradeIntent(TradeAction.Seed, 1, seed));
        state = Act(state, new TradeIntent(TradeAction.Bundle, 1, seed));
        Assert.Equal(stock - 1, state.ShopStock.Single(entry => entry.Product == seed).Count);
        Assert.Equal(7, state.Actor(Player).Money);
        Act(state, new TradeIntent(TradeAction.Bundle, 1, seed), IntentReason.TradeUnavailable);
        Act(state, new TradeIntent(TradeAction.Bundle, 1, Pie), IntentReason.TradeUnavailable);
        state = Act(state, trade);
        Act(state, trade, IntentReason.InsufficientFunds);
        state.Minute = 1080;
        Act(state, trade, IntentReason.StoreClosed);
        state.Minute = 600;
        int index = state.ActorSceneIndex(TinyFarmIds.Sela);
        state.MutableActorScenes[index] = state.ActorScene(TinyFarmIds.Sela) with { Scene = TinyFarmSceneIds.Town };
        Act(state, trade, IntentReason.StoreClosed);
        Act(Visit(), trade, IntentReason.StoreClosed);
    }

    [Fact]
    public void LimitedStockResetsAtDawnAndRejectsOldQuotes()
    {
        var state = Visit("store");
        var buy = new TradeIntent(TradeAction.Wheat, 1);
        state = RoundTrip(Act(Act(state, buy), buy));
        Act(state, buy, IntentReason.TradeUnavailable);
        Assert.Equal(2, state.ProductCount(Player, Wheat));
        state.Minute = 1440 + 359;
        Assert.Equal(2, Progress(state).Sacks);
        state.Minute++;
        Assert.Equal(0, Progress(state).Sacks);
        Act(state, buy, IntentReason.TradeUnavailable);
        Act(state, new TradeIntent((TradeAction)99, 2), IntentReason.TradeUnavailable);
    }

    [Fact]
    public void MillKeepsAnUnclaimedBatchThroughClosingDawnAndAFullBag()
    {
        var state = Visit("mill");
        var grind = new TradeIntent(TradeAction.Grind, 1);
        Act(state, grind, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Wheat, 2));
        state = RoundTrip(Act(state, grind));
        Assert.Equal(10, state.Actor(Player).Money);
        Act(state, grind, IntentReason.TradeUnavailable);
        state.Minute += 59;
        var collect = new TradeIntent(TradeAction.Collect, 1);
        Act(state, collect, IntentReason.TradeUnavailable);
        state.Minute++;
        Assert.Equal(2, Act(state, collect).ProductCount(Player, Flour));

        state.Minute = 1440 + 360;
        collect = collect with { Day = 2 };
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Flour, TinyFarmCrafting.StackLimit - 1));
        Act(state, collect, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAll(stack => stack.Product == Flour);
        state = Act(state, collect);
        Assert.Equal(2, state.ProductCount(Player, Flour));
        Assert.Equal(0, Progress(state).MillReady);
        Act(state, collect, IntentReason.TradeUnavailable);
    }

    [Fact]
    public void TavernBakesRealFoodAndRotatesOneSpecialPerDay()
    {
        var state = Visit("tavern");
        var special = Offers(state, definitions, TradePage.Tavern).Single(row => row.Intent.Action == TradeAction.Special);
        SetMoney(state, 100);
        state = Act(state, special.Intent);
        Act(state, special.Intent, IntentReason.TradeUnavailable);
        var bake = new TradeIntent(TradeAction.Bake, 1);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Flour, 1));
        Act(state, bake, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 1));
        state = RoundTrip(Act(state, bake));
        Assert.Equal(0, state.ProductCount(Player, Flour));
        Assert.Equal(0, state.ProductCount(Player, TinyFarmIds.Turnip));
        Assert.Equal(1, state.ProductCount(Player, Pie));
        Assert.True(TinyFarmFriendships.CanOffer(definitions, Pie));
        state.Slice = state.Slice! with { Health = 1 };
        var player = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with { Rpg = player.Rpg! with { SpiritCurrent = 0 } };
        state = Act(state, new EatIntent(Pie));
        Assert.Equal(8, state.Slice!.Health);
        Assert.Equal(16, state.Actor(Player).Rpg!.SpiritCurrent);
        Assert.Equal(0, state.ProductCount(Player, Pie));
        state.Minute += 1440;
        Assert.False(Progress(state).Special);
        var next = Offers(state, definitions, TradePage.Tavern).Single(row => row.Intent.Action == TradeAction.Special);
        Assert.NotEqual(special.Output, next.Output);
        Act(state, special.Intent with { Day = 2 }, IntentReason.TradeUnavailable);
    }

    [Fact]
    public void CommissionIsLockedForThreeDaysAndPaysExactlyOnce()
    {
        var state = Visit();
        var accept = new TradeIntent(TradeAction.Accept, 1, Flour);
        state = RoundTrip(Act(state, accept));
        Act(state, accept, IntentReason.TradeUnavailable);
        var expired = state.DeepCopy();
        expired.Minute += 3 * 1440;
        Assert.Equal(0, Progress(expired).AcceptedDay);
        Assert.Equal(TinyFarmIds.Mara, Commission(expired, definitions).Client);
        Act(expired, new TradeIntent(TradeAction.Deliver, 4, Flour), IntentReason.TradeUnavailable);
        state.Minute += 2 * 1440;
        Assert.Equal(TinyFarmVillageLife.Bram, Commission(state, definitions).Client);
        var deliver = new TradeIntent(TradeAction.Deliver, 3, Flour);
        Act(state, deliver, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Flour, 2));
        state = RoundTrip(Act(state, deliver));
        Assert.Equal(1, state.ProductCount(Player, Flour));
        Assert.Equal(20, state.Actor(Player).Money);
        Assert.Equal(2, TinyFarmFriendships.Get(state, TinyFarmVillageLife.Bram).Points);
        Assert.Equal(1, Progress(state).Completed);
        Assert.Equal(TinyFarmVillageLife.Bram, Commission(state, definitions).Client);
        var morning = state.DeepCopy();
        morning.Minute += 1440;
        Assert.Equal(TinyFarmIds.Mara, Commission(morning, definitions).Client);
        Act(state, deliver, IntentReason.TradeUnavailable);
        Act(state, new TradeIntent(TradeAction.Accept, 3, Pie), IntentReason.TradeUnavailable);
    }

    [Fact]
    public void TemperedFittingsSurviveReloadAndReduceTheCostOfARealCharge()
    {
        var state = Visit("mill");
        var forge = new TradeIntent(TradeAction.Forge, 1);
        Act(state, forge, IntentReason.InsufficientFunds);
        SetMoney(state, 48);
        state = RoundTrip(Act(state, forge));
        Act(state, forge, IntentReason.TradeUnavailable);
        Assert.Equal(24, state.Actor(Player).Money);
        var player = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with
        {
            Location = TinyFarmScenes.LocationForScene(TinyFarmSceneIds.Farm),
            Rpg = player.Rpg! with { Skills = [new(TinyFarmSkill.Farming, 1)] }
        };
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = new ActorSceneState(Player,
            TinyFarmSceneIds.Farm, new GridPosition(8, 7));
        state = Act(state, new SelectHotbarSlotIntent(new HotbarSlotId(2)));
        state = Act(state, new ChargeIntent(1));
        Assert.Equal(player.Rpg!.SpiritCurrent - 2, state.Actor(Player).Rpg!.SpiritCurrent);
    }

    [Fact]
    public void CashNeverBeatsShippingAndPurchasedFoodNeverResellsAtAProfit()
    {
        var state = Visit("store");
        for (int i = 0; i < TinyFarmCalendar.YearLength; i++)
        {
            foreach (var row in Offers(state, definitions, TradePage.Scales))
            {
                int price = TinyFarmMarket.NextPrice(state, definitions.Item(row.Intent.Product!.Value));
                Assert.InRange(row.Coins, 1, price - 1);
            }
            foreach (var row in Offers(state, definitions, TradePage.Tavern))
            {
                if (row.Inputs.Count == 0)
                {
                    Assert.True(-row.Coins > definitions.Item(row.Output!.Value).SellPrice);
                }
            }
            state.Minute += 1440;
        }
        Assert.True(definitions.Item(Wheat).BuyPrice + 2 > 2 * definitions.Item(Flour).SellPrice);
    }

    [Fact]
    public void APreviousVillageSaveKeepsItsFriendshipsAndRejectsInvalidLedgers()
    {
        var previous = TinyFarmVillageLife.Load();
        var world = TinyFarmVillageLife.Start(previous);
        world.Slice = world.Slice! with { Friends = [new Friendship(TinyFarmVillageLife.Nell, 5, 1, 0, null, [])] };
        using var old = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(previous, world));
        var schema = TinyFarmDeliverancePersistence.SnapshotJson;
        var node = JsonSerializer.SerializeToNode(old.Persistence.CaptureSnapshot(), schema)!;
        var market = TinyFarmChapterUpgrade.AddCommerce(node, TinyFarmCommerceContent.Load());
        var square = TinyFarmChapterUpgrade.AddFestival(market, TinyFarmFestivalContent.Load());
        var lane = TinyFarmChapterUpgrade.AddLane(square, TinyFarmLaneContent.Load());
        var ferry = TinyFarmChapterUpgrade.AddFerry(lane, TinyFarmFerryContent.Load());
        var exchange = TinyFarmChapterUpgrade.AddExchange(ferry, TinyFarmExchangeContent.Load());
        var kitchen = TinyFarmChapterUpgrade.AddKitchen(exchange, TinyFarmKitchenContent.Load());
        var table = TinyFarmChapterUpgrade.AddTable(kitchen, TinyFarmTableContent.Load());
        var gold = TinyFarmChapterUpgrade.AddGold(table, TinyFarmGoldContent.Load());
        var harbour = TinyFarmChapterUpgrade.AddHarbour(gold, TinyFarmHarbourContent.Load());
        var glass = TinyFarmChapterUpgrade.AddGlass(harbour, TinyFarmGlassContent.Load());
        var feast = TinyFarmChapterUpgrade.AddFeast(glass, TinyFarmFeastContent.Load());
        var cellar = TinyFarmChapterUpgrade.AddCellar(feast, TinyFarmCellarContent.Load());
        var cultures = TinyFarmChapterUpgrade.AddCultures(cellar, TinyFarmCulturesContent.Load());
        var brewing = TinyFarmChapterUpgrade.AddBrewing(cultures, TinyFarmBrewingContent.Load());
        var vine = TinyFarmChapterUpgrade.AddVine(brewing, TinyFarmVineContent.Load());
        var vault = TinyFarmChapterUpgrade.AddVault(vine, TinyFarmVaultContent.Load());
        var master = TinyFarmChapterUpgrade.AddMaster(vault, TinyFarmMasterContent.Load());
        var circle = TinyFarmChapterUpgrade.AddCircle(master, TinyFarmCircleContent.Load());
        var grand = TinyFarmChapterUpgrade.AddGrand(circle, TinyFarmGrandContent.Load());
        var wagon = TinyFarmChapterUpgrade.AddProvisioner(grand, TinyFarmProvisionContent.Load());
        var breakfast = TinyFarmChapterUpgrade.AddBreakfast(wagon, TinyFarmBreakfastContent.Load());
        var pasture = TinyFarmChapterUpgrade.AddPasture(breakfast, TinyFarmPastureContent.Load());
        var barn = TinyFarmChapterUpgrade.AddBarn(pasture, TinyFarmBarnContent.Load());
        var paddocks = TinyFarmChapterUpgrade.AddGrazing(barn, TinyFarmBarnContent.WithPaddocks());
        var dairy = TinyFarmChapterUpgrade.AddDairy(paddocks, TinyFarmBarnContent.WithDairy());
        var green = TinyFarmChapterUpgrade.AddWool(dairy, TinyFarmWoolContent.BeforeWoodland());
        var wood = TinyFarmChapterUpgrade.AddWoodland(green, TinyFarmWoolContent.Load());
        var guild = TinyFarmChapterUpgrade.AddGuild(wood, TinyFarmGuildContent.Load());
        var nursery = TinyFarmChapterUpgrade.AddNursery(guild, TinyFarmNurseryContent.Load());
        var show = TinyFarmChapterUpgrade.AddShow(nursery, TinyFarmShowContent.Load());
        var wild = TinyFarmChapterUpgrade.AddWild(show, definitions);
        var updated = TinyFarmChapterUpgrade.AddRain(wild);
        var state = RoundTrip(updated.Deserialize(schema)!.World);
        Assert.Equal(5, TinyFarmFriendships.Get(state, TinyFarmVillageLife.Nell).Points);
        Assert.Null(state.Slice!.Commerce);
        Assert.Throws<InvalidDataException>(() => TinyFarmChapterUpgrade.AddCommerce(updated, definitions));
        var book = Progress(state);
        foreach (var invalid in new[] { book with { Sacks = 3 }, book with { MillReady = state.Minute + 61 },
            book with { PaidDay = 1 }, book with { AcceptedDay = 2 }, book with { Completed = -1 } })
        {
            state.Slice = state.Slice! with { Commerce = invalid };
            Assert.Throws<InvalidDataException>(() => TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions));
        }
    }

    [Fact]
    public void PurchasesReplayWithDailyStockAndIdenticalBalances()
    {
        var initial = Visit("store");
        var state = initial;
        var tape = new List<TinyFarmReplayRecord>();
        foreach (var row in Offers(initial, definitions, TradePage.Shelves).Take(3))
        {
            var envelope = new IntentEnvelope(Player, row.Intent, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Act(state, row.Intent);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        var replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "village", tape);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);
    }

    [Theory]
    [InlineData("mill", Brew.Wheat, Brew.Maize)]
    [InlineData("tavern", Brew.Brown, Brew.Mead)]
    public void BrewOrdersShareADailyLimitPerKeeperAndLeaveTheBoardFree(string venue, Brew first, Brew second)
    {
        var state = Visit(venue);
        var one = TinyFarmBrewing.Recipes[(int)first];
        var two = TinyFarmBrewing.Recipes[(int)second];
        var keeper = Counter(Page(one.Order!.Value))!.Keeper;
        state.Minute += 10 * 1440;
        var delivery = new TradeIntent(one.Order!.Value, 11, one.Drink.Id);
        Act(state, delivery, IntentReason.TradeUnavailable);

        var a = new VatBatch(1, first, 1, JarCulture.House, CellarStyle.Classic, ProduceGrade.Standard);
        var b = a with { Number = 2, Recipe = second };
        state.Slice = state.Slice! with
        {
            Brewery = new BreweryProgress(2, 6, [new BrewNote(b, 10), new BrewNote(a, 10)])
        };
        Act(state, delivery, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, one.Drink.Id, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, two.Drink.Id, 1));
        int coins = state.Actor(Player).Money;
        int points = TinyFarmFriendships.Get(state, keeper).Points;
        int before = state.Minute;
        state.Minute = 10 * 1440 + 1300;
        Act(state, delivery, IntentReason.StoreClosed);
        state.Minute = before;
        state = RoundTrip(Act(state, delivery));
        Assert.Equal(coins + one.Price, state.Actor(Player).Money);
        Assert.Equal(points + 2, TinyFarmFriendships.Get(state, keeper).Points);
        Assert.Equal(0, Progress(state).Completed);
        Act(state, delivery, IntentReason.TradeUnavailable);
        var another = delivery with { Product = two.Drink.Id };
        Act(state, another, IntentReason.TradeUnavailable);
        state.Minute += 1440;
        Act(state, another, IntentReason.TradeUnavailable);
        state = RoundTrip(Act(state, another with { Day = 12 }));
        Assert.Equal(coins + one.Price + two.Price, state.Actor(Player).Money);
        Assert.Equal(0, state.ProductCount(Player, two.Drink.Id));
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
