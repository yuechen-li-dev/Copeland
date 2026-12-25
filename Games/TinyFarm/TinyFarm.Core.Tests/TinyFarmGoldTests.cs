using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmGold;
using static TinyFarm.Core.TinyFarmCommerce;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmGoldTests : TinyFarmTrialFarm
{
    [Fact]
    public void TrialsRequireTheRightBoatAndCannotBeTakenTwiceOrSkipped()
    {
        var state = Farm("pier", 0);
        var first = new SeedExchangeIntent(ExchangeAction.Trial, Maize, 36);
        Act(state, first with { Crop = Beans }, IntentReason.ExchangeUnavailable);
        state.Minute -= 3 * 1440;
        Act(state, first with { Day = 33 }, IntentReason.ExchangeUnavailable);
        state.Minute += 3 * 1440;
        var history = state.Slice!.Table;
        state.Slice = state.Slice with { Table = null };
        Act(state, first, IntentReason.ExchangeUnavailable);
        state.Slice = state.Slice with { Table = history };
        state = RoundTrip(Act(state, first));
        Assert.Equal(1, Wave(state));
        Assert.Equal(20, TinyFarmCrafting.Slots(state));
        Assert.Equal(2, state.ProductCount(Player, definitions.Crop(Maize).SeedItemId));
        Assert.Equal(2, state.ProductCount(Player, definitions.Crop(Squash).SeedItemId));
        Act(state, first, IntentReason.ExchangeUnavailable);
        Act(state, first with { Crop = Beans }, IntentReason.ExchangeUnavailable);
        Act(state, new SelectSeedIntent(Chili), IntentReason.UnknownCrop);
        Act(state, new TableIntent(Maize, TableAction.Taste, 36), IntentReason.TableUnavailable);
        Assert.Equal(HouseRecipe.Chowder, state.Slice!.Table!.Potato.Recipe);
    }

    [Fact]
    public void TheFourthSpotTradesFasterRunnersForAnotherPlant()
    {
        var bed = new FarmPlotState(new("bed"), new("farm"), Squash, 1, 0, true);
        Assert.Equal(2, CompanionBonus(bed, Squash));
        bed = bed.WithPlant(1, new FarmPlant(Beans, 1, 0, true));
        Assert.Equal(0, CompanionBonus(bed, Beans));
        bed = bed.WithPlant(2, new FarmPlant(Maize, 1, 0, true));
        Assert.Equal(3, CompanionBonus(bed, Beans));
        Assert.Equal(3, CompanionBonus(bed, Maize));
        Assert.Equal(3, CompanionBonus(bed, Squash));
        var full = bed.WithPlant(3, new FarmPlant(Chili, 1, 0, true));
        Assert.Equal(1, CompanionBonus(full, Squash));
        Assert.Equal(0, CompanionBonus(full, Chili));
        Assert.Equal(0, CompanionBonus(bed with { Giant = new GiantCare(1, 0) }, Squash));
        Assert.Equal(2, CompanionBonus(bed.WithPlant(0, null), Maize));
        Assert.Equal(0, CompanionBonus(bed.WithPlant(1, null), Maize));
        var maize = definitions.Crop(Maize);
        int alone = TinyFarmCalendar.HarvestDay(maize, 0, 29);
        int together = TinyFarmCalendar.HarvestDay(maize, 0, 29, CompanionBonus(bed, Maize));
        Assert.Equal(1, alone - together);
    }

    [Theory]
    [InlineData("cornmeal", "maize", 1, 2)]
    [InlineData("peanut-butter", "peanut", 2, 1)]
    [InlineData("sunflower-oil", "sunflower", 1, 1)]
    public void MillReservesTheStonesAndReturnsTheCorrectProductAfterReload(
        string item, string input, int needed, int yieldCount)
    {
        var state = Farm("mill");
        var output = new ProductId(item);
        var grind = Offers(state, definitions, TradePage.Mill).Single(row => row.Intent.Product == output);
        Act(state, grind.Intent, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new(input), needed));
        state = RoundTrip(Act(state, grind.Intent));
        Assert.Equal(38, state.Actor(Player).Money);
        Assert.Equal(0, state.ProductCount(Player, new(input)));
        var pickup = Assert.Single(Offers(state, definitions, TradePage.Mill));
        Act(state, pickup.Intent, IntentReason.TradeUnavailable);
        Act(state, new TradeIntent(TradeAction.Grind, 36), IntentReason.TradeUnavailable);
        state.Minute += 1440;
        var collect = pickup.Intent with { Day = 37 };
        Act(state, collect with { Product = null }, IntentReason.TradeUnavailable);
        state = RoundTrip(Act(state, collect));
        Assert.Equal(yieldCount, state.ProductCount(Player, output));
        Assert.Equal(0, TinyFarmCommerce.Progress(state).MillReady);
        Assert.Null(state.Slice!.Gold!.MillProduct);
        Act(state, collect, IntentReason.TradeUnavailable);
    }

    [Fact]
    public void CrockKeepsTheJarThroughDawnAndAFullStack()
    {
        var state = Farm("residence");
        var pack = Offers(state, definitions, TradePage.Crock).Single(row => row.Label == "Peppers in oil");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmKitchen.Pepper, 2));
        Act(state, pack.Intent, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmProcessing.Oil, 1));
        state = RoundTrip(Act(state, pack.Intent));
        var sealedJar = Assert.Single(Offers(state, definitions, TradePage.Crock));
        Assert.Equal(0, state.ProductCount(Player, TinyFarmKitchen.Pepper));
        Assert.Equal(0, state.ProductCount(Player, TinyFarmProcessing.Oil));
        Act(state, sealedJar.Intent, IntentReason.TradeUnavailable);
        Act(state, pack.Intent, IntentReason.TradeUnavailable);
        state.Minute = 36 * 1440 + TinyFarmCalendar.Dawn - 1;
        Act(state, sealedJar.Intent, IntentReason.TradeUnavailable);
        state.Minute++;
        var jar = Assert.Single(Offers(state, definitions, TradePage.Crock));
        var product = jar.Output!.Value;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, product, TinyFarmCrafting.StackLimit));
        Act(state, jar.Intent, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAll(row => row.Product == product);
        state = RoundTrip(Act(state, jar.Intent));
        Assert.Equal(1, state.ProductCount(Player, product));
        Assert.Null(state.Slice!.Gold!.Crock);
        Act(state, jar.Intent, IntentReason.TradeUnavailable);
    }

    [Fact]
    public void GrowingAndProcessingAreProfitableAndGiantsHaveTheirOwnWeights()
    {
        foreach (var crop in Crops)
        {
            var variety = definitions.Crop(crop.Id);
            Assert.True(TinyFarmMarket.Forecast(definitions, variety, 29).NetCoins > 0);
            Assert.True(TinyFarmGiants.StandardGrams(crop.Id, 1) > 0);
            Assert.Equal(0, definitions.Item(variety.SeedItemId).SellPrice);
        }
        foreach (var batch in TinyFarmProcessing.Batches)
        {
            int cost = batch.Ingredients.Sum(input => input.Count * definitions.Item(input.Product).SellPrice);
            int fee = batch.Action switch
            {
                TradeAction.HarvestBowl => 3,
                TradeAction.Grind => 2,
                _ => 0
            };
            Assert.True(batch.Count * batch.Value > cost + fee);
        }
    }

    [Fact]
    public void CorruptTrialDatesAndImpossibleJobsAreRejected()
    {
        var state = Farm("residence");
        var slice = state.Slice!;
        state.Slice = slice with { Exchange = slice.Exchange!.Update(new AlmanacEntry(Maize, 19)) };
        Assert.Throws<InvalidDataException>(() => TinyFarmGold.Validate(state));
        state.Slice = slice with { Gold = slice.Gold! with { MillProduct = TinyFarmProcessing.Meal } };
        Assert.Throws<InvalidDataException>(() => TinyFarmGold.Validate(state));
        state.Slice = slice with { Gold = slice.Gold! with { Crock = TinyFarmProcessing.Oil, Packed = 36 } };
        Assert.Throws<InvalidDataException>(() => TinyFarmGold.Validate(state));
    }
}

public abstract class TinyFarmTrialFarm
{
    protected static readonly ActorId Player = TinyFarmIds.Player;
    protected readonly TinyFarmDefinitions definitions = TinyFarmShowContent.Load();

    protected TinyFarmState Farm(string location, int wave = 3)
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        game.Execute(new WaitIntent(location == "tavern" ? 65 : 180));
        var walk = new TinyFarmWalkthrough(game);
        if (location == "orchard")
        {
            walk.Walk(new GridPosition(8, 7));
            walk.Walk(new GridPosition(13, 8));
            walk.Portal("orchard-gate");
        }
        else if (location is "residence" or "cellar" or "brewhouse" or "reserve-vault" or "cool-chamber")
        {
            walk.Portal("residence-entrance");
            if (location is "cellar" or "brewhouse" or "reserve-vault" or "cool-chamber")
            {
                walk.Portal("cellar-hatch");
            }
            if (location == "cool-chamber")
            {
                walk.Portal("ice-door");
            }
            if (location is "brewhouse" or "reserve-vault")
            {
                walk.Portal("brew-door");
                if (location == "reserve-vault")
                {
                    walk.Portal("vault-door");
                }
            }
        }
        else
        {
            walk.Portal("village-lane");
            walk.Walk(new GridPosition(8, 6));
            if (location == "pier")
            {
                walk.Walk(new GridPosition(20, 7));
                walk.Walk(new GridPosition(27, 7));
                walk.Portal("ferry-path");
                walk.Approach(ScenePosition.FromGrid(new GridPosition(8, 6)));
            }
            else if (location == "tavern")
            {
                walk.Portal("tavern-entrance");
            }
            else if (location == "butcher")
            {
                walk.Portal("cleaver-entrance");
            }
            else if (location != "square")
            {
                walk.Portal("mill-entrance");
            }
        }
        var state = game.State.DeepCopy();
        state.Minute = 35 * 1440 + 540;
        var potato = TinyFarmExchange.Potato;
        var tomato = TinyFarmExchange.Tomato;
        var letter = new SeedShipment(TinyFarmIds.TurnipCrop, 1, 6, tomato);
        var log = new ExchangeLedger([new(potato, 6, 10, 2), new(tomato, 9, 15, 2)], Letter: letter);
        for (int i = 0; i < wave; i++)
        {
            var trial = Trials[i];
            int arrival = 18 + 6 * i;
            foreach (var row in Crops.Skip(trial.Start).Take(trial.Count))
            {
                log = log.Update(new AlmanacEntry(row.Id, arrival, arrival + 5, 1));
            }
        }
        state.Slice = state.Slice! with
        {
            Ferry = new FerryProgress(1, true, true, 1, 2, 3),
            Exchange = log,
            Gold = wave == 0 ? null : new GoldProgress(MealDay: 24, FirstJar: 25),
            Table = new TableHistory(new(10, HouseRecipe.Chowder, 11, 13), new()),
            Friends =
            [
                new(TinyFarmFestival.Bram, 3, 0, 10, new("potato"), [new("potato")]),
                new(TinyFarmFestival.Nell, 3, 0, 12, new("hill-dumplings"), [new("hill-dumplings")]),
                new(TinyFarmFestival.Ada, 3, 0, 12, new("potato-cakes"), [new("potato-cakes")])
            ]
        };
        var player = state.Actor(Player);
        var known = player.Rpg!.Crafting!.KnownRecipes.ToList();
        foreach (var recipe in definitions.CookingRecipes.Where(row => row.Note is not null))
        {
            known.Add(new TinyFarmRecipeKnowledge(recipe.Id, "Kitchen"));
        }
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with
        {
            Money = 40,
            Rpg = player.Rpg with { Crafting = new TinyFarmCraftingProgress(known), SpiritCurrent = 1 }
        };
        return state;
    }

    protected TinyFarmState Act(TinyFarmState state, GameIntent action, IntentReason reason = IntentReason.None)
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

    protected TinyFarmState RoundTrip(TinyFarmState state)
    {
        var bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        var loaded = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(loaded));
        return loaded;
    }
}
