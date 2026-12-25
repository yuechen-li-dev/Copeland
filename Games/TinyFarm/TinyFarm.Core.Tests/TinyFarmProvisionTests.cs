using Xunit;
using static TinyFarm.Core.TinyFarmProvisioner;
using static TinyFarm.Core.TinyFarmCommerce;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmProvisionTests : TinyFarmTrialFarm
{
    [Theory]
    [InlineData(0, 0, 2)]
    [InlineData(1, 1, 2)]
    [InlineData(1, 2, 5)]
    public void MillRespectsIntroductionsAndReturnsFeedOnce(int wave, int index, int portions)
    {
        var state = Farm("mill", wave);
        var recipe = Feeds[index];
        var grind = new TradeIntent(TradeAction.Grind, 36, recipe.Output);
        if (wave == 0)
        {
            Act(state, grind with { Product = Feeds[1].Output }, IntentReason.TradeUnavailable);
            Act(state, grind with { Product = Feeds[2].Output }, IntentReason.TradeUnavailable);
        }
        Act(state, grind, IntentReason.MissingIngredient);
        foreach (var ingredient in recipe.Ingredients)
        {
            state.MutableInventoryStacks.Add(new InventoryStack(Player, ingredient.Product, 1));
        }
        state = RoundTrip(Act(state, grind));
        Assert.Equal(40, state.Actor(Player).Money);
        foreach (var ingredient in recipe.Ingredients)
        {
            Assert.Equal(0, state.ProductCount(Player, ingredient.Product));
        }
        var pickup = Assert.Single(Offers(state, definitions, TradePage.Mill));
        Assert.Equal(portions, pickup.Quantity);
        Act(state, new TradeIntent(TradeAction.Grind, 36), IntentReason.TradeUnavailable);
        Act(state, pickup.Intent, IntentReason.TradeUnavailable);
        state.Minute += GrindTime(state);
        state = RoundTrip(Act(state, pickup.Intent));
        Assert.Equal(portions, state.ProductCount(Player, recipe.Output));
        Act(state, pickup.Intent, IntentReason.TradeUnavailable);
    }

    [Fact]
    public void AllShelvesAcceptCoinsOrFeedAtTheListedPrice()
    {
        var start = Farm("butcher");
        start.MutableInventoryStacks.Add(new InventoryStack(Player, Feeds[0].Output, 9));
        Assert.Equal(12, Stock.Count);
        foreach (var item in Stock)
        {
            var buy = new TradeIntent(TradeAction.Provision, 36, item.Product);
            var paid = Act(start, buy);
            Assert.Equal(1, paid.ProductCount(Player, item.Product));
            Assert.Equal(40 - item.Price, paid.Actor(Player).Money);
            Assert.Equal(9, FeedCount(paid));
            Assert.Null(paid.Slice!.Wagon);
            var traded = Act(start, buy with { Action = TradeAction.Barter });
            Assert.Equal(1, traded.ProductCount(Player, item.Product));
            Assert.Equal(40, traded.Actor(Player).Money);
            Assert.Equal(9 - item.Feed, FeedCount(traded));
            Assert.Equal(item.Feed, Ledger(traded).Portions);
            Assert.Equal(item.Id is "bacon" or "egg", traded.Actor(Player).Rpg!.Crafting!.Knows(Breakfast));
        }
    }

    [Fact]
    public void MixedBarterRewardsOncePerDayAndDiscountsOnlyTheFollowingWeek()
    {
        var state = Farm("butcher");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Feeds[0].Output, 2));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Feeds[1].Output, 2));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Feeds[2].Output, 5));
        var egg = new TradeIntent(TradeAction.Barter, 36, new("egg"));
        var bacon = egg with { Product = new("bacon") };
        state = RoundTrip(Act(state, bacon));
        Assert.Equal(2, FeedCount(state));
        Assert.Equal(2, state.ProductCount(Player, Feeds[2].Output));
        Act(state, bacon, IntentReason.TradeUnavailable);
        state = RoundTrip(Act(state, egg));
        Assert.Equal(0, FeedCount(state));
        Assert.Equal(1, TinyFarmFriendships.Get(state, Hilda).Points);
        Assert.Equal(9, Ledger(state).Lifetime);
        var purchase = egg with { Action = TradeAction.Provision };
        Assert.Equal(35, Act(state, purchase).Actor(Player).Money);
        state.Minute += 7 * 1440;
        Assert.Equal(9, Ledger(state).Previous);
        Assert.Equal(0, Ledger(state).Portions);
        state = RoundTrip(Act(state, purchase with { Day = 43 }));
        Assert.Equal(36, state.Actor(Player).Money);
        state.Minute += 7 * 1440;
        Assert.Equal(0, Ledger(state).Previous);
        Assert.Equal(31, Act(state, purchase with { Day = 50 }).Actor(Player).Money);
    }

    [Fact]
    public void InvalidOrdersDoNotChargeCoinsConsumeFeedOrTeachRecipes()
    {
        var buy = new TradeIntent(TradeAction.Provision, 36, new("egg"));
        var barter = buy with { Action = TradeAction.Barter };
        Act(Farm("square"), buy, IntentReason.StoreClosed);
        var state = Farm("butcher");
        Act(state, barter, IntentReason.TradeUnavailable);
        Act(state, buy with { Product = Beans }, IntentReason.TradeUnavailable);
        Act(state, buy with { Day = 35 }, IntentReason.TradeUnavailable);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Feeds[0].Output, 3));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new("egg"), TinyFarmCrafting.StackLimit));
        Act(state, buy, IntentReason.InventoryFull);
        Act(state, barter, IntentReason.InventoryFull);
        state.Minute = 35 * 1440 + TinyFarmProvisioner.Counter.Closes;
        Act(state, buy, IntentReason.StoreClosed);
        Act(state, barter, IntentReason.StoreClosed);
    }
}
