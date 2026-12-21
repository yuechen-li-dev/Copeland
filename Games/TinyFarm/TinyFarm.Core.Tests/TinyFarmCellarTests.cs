using Xunit;
using static TinyFarm.Core.TinyFarmCellar;
using static TinyFarm.Core.CellarAction;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmCellarTests : TinyFarmTrialFarm
{
    [Theory]
    [InlineData(Pickle.Turnip)]
    [InlineData(Pickle.Radish)]
    [InlineData(Pickle.Carrot)]
    [InlineData(Pickle.Cabbage)]
    [InlineData(Pickle.Beans)]
    [InlineData(Pickle.Peppers)]
    public void OneBatchCanBeLiftedYoungOrLeftUntilMature(Pickle kind)
    {
        var state = Farm("cellar");
        var recipe = Recipes[(int)kind];
        int value = 0;
        foreach (var input in recipe.Inputs)
        {
            state.MutableInventoryStacks.Add(new InventoryStack(Player, input.Product, input.Count));
            value += input.Count * definitions.Item(input.Product).SellPrice;
        }
        Assert.True(recipe.Young.SellPrice > value, $"Raw inputs worth {value}c");
        Assert.True(recipe.Mature.SellPrice > recipe.Young.SellPrice);
        var pack = new CellarIntent(Pack, 2, kind, 36, 1);
        var lift = pack with { Action = Lift };
        state = RoundTrip(Act(state, pack));
        Assert.All(recipe.Inputs, row => Assert.Equal(0, state.ProductCount(Player, row.Product)));
        Act(state, pack, IntentReason.CellarUnavailable);
        Act(state, lift, IntentReason.CellarUnavailable);
        var batch = Progress(state).Get(2);
        Assert.Equal(CrockStage.Working, Stage(batch, 36 + recipe.YoungDay - 1));

        state.Minute += recipe.YoungDay * 1440;
        Assert.Equal(CrockStage.Young, Stage(batch, TinyFarmCommerce.Today(state)));
        var take = lift with { Day = 36 + recipe.YoungDay };
        var early = RoundTrip(Act(state, take));
        Assert.Equal(1, early.ProductCount(Player, recipe.Young.Id));
        Assert.Null(Progress(early).East);
        Act(early, take, IntentReason.CellarUnavailable);

        state.Minute += (recipe.MatureDay - recipe.YoungDay) * 1440;
        Assert.Equal(CrockStage.Mature, Stage(batch, TinyFarmCommerce.Today(state)));
        Act(state, take, IntentReason.CellarUnavailable);
        state.Minute += TinyFarmCalendar.YearLength * 1440;
        var late = RoundTrip(Act(state, lift with { Day = TinyFarmCommerce.Today(state) }));
        Assert.Equal(1, late.ProductCount(Player, recipe.Mature.Id));
        Assert.Equal(0, late.ProductCount(Player, recipe.Young.Id));
        Assert.True(TinyFarmFriendships.CanOffer(late, definitions, recipe.Mature.Id));
        late.Slice = late.Slice! with { Harbour = new HarbourProgress(Completed: 1, Paid: 36,
            Charter: HarbourRoute.Cooks, Chartered: 36) };
        Assert.Equal(recipe.Mature.SellPrice + 5, TinyFarmMarket.NextPrice(late, recipe.Mature));
        var fed = Act(late, new EatIntent(recipe.Mature.Id));
        Assert.Equal(0, fed.ProductCount(Player, recipe.Mature.Id));
    }

    [Fact]
    public void StaleOrPartialRequestsCannotConsumeAnyIngredient()
    {
        var pack = new CellarIntent(Pack, 0, Pickle.Peppers, 36, 1);
        Act(Farm("residence"), pack, IntentReason.WrongLocation);
        var state = Farm("cellar");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new("chili"), 1));
        Act(state, pack, IntentReason.MissingIngredient);
        Act(state, pack with { Recipe = (Pickle)10 }, IntentReason.CellarUnavailable);
        Act(state, pack with { Vessel = 3 }, IntentReason.CellarUnavailable);
        Act(state, pack with { Batch = 2 }, IntentReason.CellarUnavailable);
        Act(state, pack with { Day = 35 }, IntentReason.CellarUnavailable);
    }

    [Fact]
    public void ParallelCrocksKeepTheirDatesAndAFullBagLeavesTheJarInPlace()
    {
        var state = Farm("cellar");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 3));
        var pack = new CellarIntent(Pack, 0, Pickle.Turnip, 36, 1);
        state = Act(state, pack);
        state.Minute += 1440;
        state = RoundTrip(Act(state, pack with { Vessel = 1, Batch = 2, Day = 37 }));
        Assert.Equal(CrockStage.Young, Stage(Progress(state).West, 37));
        Assert.Equal(CrockStage.Working, Stage(Progress(state).Middle, 37));
        var lift = new CellarIntent(Lift, 0, Pickle.Turnip, 37, 1);
        Act(state, lift with { Batch = 2 }, IntentReason.CellarUnavailable);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Recipes[0].Young.Id, TinyFarmCrafting.StackLimit));
        Act(state, lift, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAt(state.MutableInventoryStacks.Count - 1);
        state = Act(state, lift);
        state = RoundTrip(Act(state, pack with { Batch = 3, Day = 37 }));
        Assert.Equal(3, Progress(state).West!.Number);
        Assert.Equal(2, Progress(state).Middle!.Number);
        Act(state, lift, IntentReason.CellarUnavailable);
    }

    [Fact]
    public void BeanJarCountsForAmaruWithoutEmptyingTheKitchenCrock()
    {
        var state = Farm("cellar", 2);
        var relish = new ProductId("squash-relish");
        state.Slice = state.Slice! with { Gold = new GoldProgress(MealDay: 24, Crock: relish, Packed: 35) };
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new("beans"), 2));
        state = RoundTrip(Act(state, new CellarIntent(Pack, 1, Pickle.Beans, 36, 1)));
        Assert.False(TinyFarmGold.Qualified(state, 2, 36));
        state.Minute += 1440;
        state = RoundTrip(Act(state, new CellarIntent(Lift, 1, Pickle.Beans, 37, 1)));
        Assert.True(TinyFarmGold.Qualified(state, 2, 37));
        Assert.Equal(relish, state.Slice!.Gold!.Crock);
        var letter = TinyFarmHarbour.Letter(state, HarbourRoute.Cooks, 37);
        Assert.Equal(1, state.ProductCount(Player, letter.Cargo));
    }

    [Fact]
    public void InvalidNumbersDuplicateBatchesAndFutureDatesFailSaveValidation()
    {
        var state = Farm("cellar");
        var batch = new CrockBatch(1, Pickle.Radish, 36);
        foreach (var bad in new[] { new CellarProgress(2, batch, batch),
            new CellarProgress(1, batch with { Number = 2 }),
            new CellarProgress(1, batch with { Packed = 37 }),
            new CellarProgress(1, batch with { Recipe = (Pickle)(-1) }) })
        {
            state.Slice = state.Slice! with { Cellar = bad };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }
    }
}
