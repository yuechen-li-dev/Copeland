using Xunit;
using static TinyFarm.Core.TinyFarmVine;
using static TinyFarm.Core.FruitAction;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmVineTests : TinyFarmTrialFarm
{
    [Fact]
    public void SeasonalGrowthCrossesDawnsWithoutRoundingAwayProgress()
    {
        // Two ordinary dawns and three summer dawns supply 39 of the 36 units required.
        Assert.Equal(31, Due(Fruit.Grape, new FruitPlant(26, 26)));
        Assert.Equal(32, Due(Fruit.Grape, new FruitPlant(28, 28)));
        Assert.Equal(37, Due(Fruit.Pear, new FruitPlant(28, 28)));
        Assert.Equal(7, Due(Fruit.Pear, new FruitPlant(1, 1)));
        Assert.Equal(97, Due(Fruit.Apple, new FruitPlant(85, 85)));
        Assert.Equal(118, Due(Fruit.Pear, new FruitPlant(111, 111)));
    }

    [Theory]
    [InlineData(Fruit.Grape)]
    [InlineData(Fruit.Apple)]
    [InlineData(Fruit.Pear)]
    public void TendingIsOptionalAndEachNewFlushHasItsOwnCareWindow(Fruit fruit)
    {
        var state = Farm("orchard");
        var plant = new FruitIntent(Plant, fruit, 36, 0);
        int coins = state.Actor(Player).Money;
        state = RoundTrip(Act(state, plant));
        Assert.Equal(coins - Price, state.Actor(Player).Money);
        Act(state, plant, IntentReason.CellarUnavailable);
        var tree = Progress(state).Get(fruit)!;
        int bloom = Due(fruit, tree, bloom: true);
        var care = new FruitIntent(Tend, fruit, bloom, 1);
        Act(state, care with { Day = 36 }, IntentReason.CellarUnavailable);
        state.Minute += (bloom - 36) * 1440;
        Act(state, care, IntentReason.InsufficientSpirit);
        var farmer = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(farmer)] = farmer with
        {
            Rpg = farmer.Rpg! with { SpiritCurrent = 10 }
        };
        state = RoundTrip(Act(state, care));
        Act(state, care with { Revision = 2 }, IntentReason.CellarUnavailable);
        Assert.Equal(8, state.Actor(Player).Rpg!.SpiritCurrent);
        int ripe = Due(fruit, tree);
        state.Minute += (ripe - bloom) * 1440;
        var pick = new FruitIntent(Pick, fruit, ripe, 2);
        state = RoundTrip(Act(state, pick));
        var raw = Fruits[(int)fruit].Raw.Id;
        Assert.Contains(new InventoryStack(Player, raw, 2, Choice: 2), state.InventoryStacks);
        Act(state, pick with { Revision = 3 }, IntentReason.CellarUnavailable);
        var next = Progress(state).Get(fruit)!;
        Assert.Equal(FruitStage.Regrowing, Stage(fruit, next, ripe));
        Assert.Equal(0, next.Tended);
        Assert.Equal(36, next.Planted);
        state.Minute += TinyFarmCalendar.YearLength * 1440;
        state = RoundTrip(Act(state, pick with { Day = TinyFarmCommerce.Today(state), Revision = 3 }));
        Assert.Contains(new InventoryStack(Player, raw, 4, Choice: 2), state.InventoryStacks);
        Assert.Equal(2, Progress(state).Get(fruit)!.Picks);
    }

    [Theory]
    [InlineData(Fruit.Grape, 7)]
    [InlineData(Fruit.Apple, 4)]
    [InlineData(Fruit.Pear, 7)]
    [InlineData(Fruit.Pineapple, 7)]
    public void FromPressToVatToVinegarCarriesTheRightGradeAndKeepsTheRecipe(Fruit fruit, int days)
    {
        var state = Farm("brewhouse");
        var row = Fruits[(int)fruit];
        int choice = fruit == Fruit.Pineapple ? 0 : 1;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, row.Raw.Id, 2, Choice: choice));
        var press = new FruitIntent(Press, fruit, 36, 0);
        state = RoundTrip(Act(state, press));
        Assert.Contains(new InventoryStack(Player, row.Raw.Id, 1), state.InventoryStacks);
        Assert.Contains(new InventoryStack(Player, row.Juice.Id, 1, Choice: choice), state.InventoryStacks);
        Act(state, press, IntentReason.CellarUnavailable);
        var fill = new BrewIntent(BrewAction.Fill, 2, row.Brew, 36, 1);
        state = RoundTrip(Act(state, fill));
        Assert.Equal(0, state.ProductCount(Player, row.Juice.Id));
        var batch = TinyFarmBrewing.Progress(state).East!;
        Assert.Equal((ProduceGrade)choice, batch.Grade);
        Assert.Equal(36 + days, TinyFarmBrewing.Due(batch));
        state.Minute += days * 1440;
        state = RoundTrip(Act(state, fill with { Action = BrewAction.Bottle, Day = 36 + days }));
        Assert.Equal(1, state.ProductCount(Player, Bottle(fruit).Id));
        var sour = new FruitIntent(Sour, fruit, 36 + days, 1);
        state = RoundTrip(Act(state, sour));
        Assert.Equal(0, state.ProductCount(Player, Bottle(fruit).Id));
        Act(state, sour with { Revision = 2 }, IntentReason.CellarUnavailable);
        var collect = new FruitIntent(Decant, fruit, 36 + days, 2);
        Act(state, collect, IntentReason.CellarUnavailable);
        state.Minute += SourDays * 1440;
        collect = collect with { Day = collect.Day + SourDays };
        Act(state, collect with { Fruit = (Fruit)(((int)fruit + 1) % 4) }, IntentReason.CellarUnavailable);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Vinegar, TinyFarmCrafting.StackLimit - 1));
        Act(state, collect, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAll(stack => stack.Product == Vinegar);
        state = RoundTrip(Act(state, collect));
        Assert.Equal(2, state.ProductCount(Player, Vinegar));
        Assert.True(state.Actor(Player).Rpg!.Crafting!.Knows(Slaw));
        Assert.Null(Progress(state).Jar);
        Act(state, collect, IntentReason.CellarUnavailable);
    }

    [Fact]
    public void WrongRoomsMissingInputsAndOverfullStacksLeaveTheFarmAlone()
    {
        var orchard = Farm("orchard");
        var press = new FruitIntent(Press, Fruit.Apple, 36, 0);
        Act(orchard, press, IntentReason.WrongLocation);
        Act(orchard, press with { Action = Plant, Fruit = Fruit.Pineapple }, IntentReason.CellarUnavailable);
        var state = Farm("brewhouse");
        Act(state, press, IntentReason.MissingIngredient);
        Act(state, press with { Action = Sour }, IntentReason.MissingIngredient);
        var row = Fruits[(int)Fruit.Apple];
        state.MutableInventoryStacks.Add(new InventoryStack(Player, row.Raw.Id, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, row.Juice.Id, TinyFarmCrafting.StackLimit));
        Act(state, press, IntentReason.InventoryFull);
    }

    [Fact]
    public void FruitAndJuiceAreEarlyGiftsAndBottleGiftsBeginAtTheTastingTable()
    {
        var previous = TinyFarmMasterContent.Load();
        foreach (var row in Fruits)
        {
            Assert.True(TinyFarmFriendships.CanOffer(definitions, row.Raw.Id));
            Assert.True(TinyFarmFriendships.CanOffer(definitions, row.Juice.Id));
            var drink = TinyFarmBrewing.Recipes[(int)row.Brew].Drink.Id;
            Assert.False(TinyFarmFriendships.CanOffer(previous, drink));
            Assert.True(TinyFarmFriendships.CanOffer(definitions, drink));
        }
        Assert.Equal(GiftTaste.Loves, TinyFarmFriendships.Taste(new ActorId("ada"), new ProductId("grape-juice")));
    }

    [Fact]
    public void InvalidTimelinesFailValidation()
    {
        var state = Farm("orchard");
        foreach (var bad in new OrchardProgress[]
        {
            new(1, Apple: new FruitPlant(37, 37)),
            new(4, Grape: new FruitPlant(30, 34, Picks: 2)),
            new(1, Grape: new FruitPlant(36, 36, Tended: 36)),
            new(1, Pear: new FruitPlant(33, 34, Picks: 1)),
            new(1, Jar: new VinegarJar(Fruit.Apple, 37)),
            new(1, Jar: new VinegarJar((Fruit)45, 1))
        })
        {
            state.Slice = state.Slice! with { Orchard = bad };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }
    }
}
