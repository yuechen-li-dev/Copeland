using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmBreakfastTests : TinyFarmTrialFarm
{
    private static readonly SceneObjectId Stove = TinyFarmIds.HearthHouseKitchen;

    [Fact]
    public void EveryCombinationHasOnePlateAndSpendsExactlyTheSubstitutes()
    {
        var state = AtStove();
        var summer = Farm("residence");
        state.Minute = summer.Minute;
        state.Slice = summer.Slice! with { Glass = new GlassGarden(34) };
        var found = new HashSet<ProductId>();
        int total = 0;
        foreach (var page in TinyFarmBreakfast.Pages)
        {
            var combinations = from first in page.Choices(state, 0)
                               from second in page.Choices(state, 1)
                               from last in page.Choices(state, 2)
                               select new[] { last, first, second }.OfType<CookingRecipeInput>().ToArray();
            foreach (var inputs in combinations)
            {
                var plate = Assert.Single(TinyFarmBreakfast.Plates, candidate => candidate.Matches(inputs));
                Assert.Contains(plate, page.Plates);
                var stocked = state.DeepCopy();
                foreach (var input in inputs.Where(row => row.Product.Value != "water"))
                {
                    stocked.MutableInventoryStacks.Add(new InventoryStack(Player, input.Product, input.Count));
                }
                var quote = TinyFarmCrafting.Quote(stocked, definitions, Player, inputs);
                Assert.Equal(plate.Recipe, quote.Recipe?.Id);
                Assert.Equal(plate.Product, quote.Output);
                Assert.True(quote.IngredientsAvailable);
                Assert.False(quote.Known);
                var cooked = Act(stocked, new CraftIntent(Stove, inputs));
                Assert.Equal(1, cooked.ProductCount(Player, plate.Product));
                Assert.Equal(20 - quote.SpiritCost, cooked.Actor(Player).Rpg!.SpiritCurrent);
                Assert.True(cooked.Actor(Player).Rpg!.Crafting!.Knows(plate.Recipe));
                Assert.All(inputs, input => Assert.Equal(0, cooked.ProductCount(Player, input.Product)));
                Assert.True(TinyFarmFriendships.CanOffer(cooked, definitions, plate.Product));
                Assert.Equal(plate, TinyFarmBreakfast.Special(cooked));
                found.Add(plate.Product);
                total++;
            }
        }
        Assert.Equal(212, total);
        Assert.Equal(12, found.Count);
    }

    [Fact]
    public void TheEarlyPantryHidesImportsAndKeepsTheFreeTap()
    {
        var state = AtStove();
        var all = TinyFarmBreakfast.Pages.SelectMany(page =>
            Enumerable.Range(0, 3).SelectMany(slot => page.Choices(state, slot)))
            .OfType<CookingRecipeInput>().Select(input => input.Product.Value).ToHashSet();
        Assert.Contains("water", all);
        Assert.Contains("soybean", all);
        Assert.Contains("pear", all);
        foreach (string late in new[] { "tomato", "potato", "bell-pepper", "beans", "squash",
            "sweet-potato", "pineapple", "cured-vanilla", "blossom-honey" })
        {
            Assert.DoesNotContain(late, all);
        }
        Assert.Null(Quote(state, "egg", "milk", "tomato").Recipe);
        Assert.Null(Quote(state, "egg", "milk", "blossom-honey").Recipe);
        Assert.Null(Quote(state, "egg", "milk", "cream").Recipe);
        Assert.Null(Quote(state, "egg", "egg", "spinach").Recipe);
        Assert.Null(Quote(state, "egg", "water").Recipe);
        Assert.Null(TinyFarmBreakfast.Special(state));
    }

    [Fact]
    public void RicherBatterChangesCostAndExtraEggChangesTheDiscovery()
    {
        var state = AtStove();
        Stock(state, "egg", 3);
        Stock(state, "cream");
        Stock(state, "spinach", 2);
        var light = Quote(state, "egg", "water", "spinach");
        var milk = Quote(state, "milk", "spinach", "egg");
        var cream = Quote(state, "spinach", "egg", "cream");
        Assert.Equal(5, light.SpiritCost);
        Assert.Equal(4, milk.SpiritCost);
        Assert.Equal(3, cream.SpiritCost);
        Assert.Equal(light.Output, milk.Output);
        Assert.Equal(light.Output, cream.Output);
        Assert.False(milk.IngredientsAvailable);
        Assert.True(light.IngredientsAvailable);
        var pan = new CraftIntent(Stove, Inputs("egg", "cream", "spinach"));
        Act(state, pan with { Recipe = cream.Recipe!.Id }, IntentReason.RecipeNotKnown);
        state = RoundTrip(Act(state, pan));
        Assert.Equal(2, state.ProductCount(Player, new("egg")));
        Assert.Equal(0, state.ProductCount(Player, new("cream")));
        Assert.Equal(3, Quote(state, "egg", "water", "spinach").SpiritCost);
        var cloud = Inputs("egg", "water", "spinach");
        cloud[0] = cloud[0] with { Count = 2 };
        Act(state, new CraftIntent(Stove, cloud, cream.Recipe.Id), IntentReason.InvalidCraftInputs);
        state = RoundTrip(Act(state, new CraftIntent(Stove, cloud)));
        Assert.Equal(0, state.ProductCount(Player, new("egg")));
        Assert.Equal(1, state.ProductCount(Player, new("cloud-omelette")));
        Assert.Equal(1, state.ProductCount(Player, new("garden-omelette")));
        Assert.Equal("garden-omelette", TinyFarmBreakfast.Special(state)!.Id);
        state.Minute += 1440;
        Assert.Equal("cloud-omelette", TinyFarmBreakfast.Special(state)!.Id);
    }

    [Fact]
    public void FullStacksMissingIngredientsAndWrongMethodsCannotCreateBreakfast()
    {
        var state = AtStove();
        var attempt = new CraftIntent(Stove, Inputs("milk", "egg"));
        Act(state, attempt, IntentReason.MissingIngredient);
        Stock(state, "milk");
        Stock(state, "egg");
        Stock(state, "baked-custard", TinyFarmCrafting.StackLimit);
        Act(state, attempt, IntentReason.InventoryFull);
        Act(state, new CraftIntent(Stove, Inputs("egg", "egg", "milk")), IntentReason.InvalidCraftInputs);
        Assert.Null(TinyFarmCrafting.Quote(state, definitions, Player, attempt.Inputs, KitchenTechnique.Oven).Recipe);
        Assert.Null(TinyFarmBreakfast.Special(state));
    }

    private TinyFarmCraftQuote Quote(TinyFarmState state, params string[] ids) =>
        TinyFarmCrafting.Quote(state, definitions, Player, Inputs(ids));

    private static CookingRecipeInput[] Inputs(params string[] ids) =>
        ids.Select(id => new CookingRecipeInput(new ProductId(id), 1)).ToArray();

    private static void Stock(TinyFarmState state, string id, int count = 1) =>
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId(id), count));

    private static TinyFarmState AtStove()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("residence-entrance");
        walk.ApproachObject(SceneObjectKind.CookingStation);
        return game.State.DeepCopy();
    }
}
