using Xunit;
using static TinyFarm.Core.TinyFarmBrewing;
using static TinyFarm.Core.BrewAction;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmBrewingTests : TinyFarmTrialFarm
{
    [Theory]
    [InlineData(Brew.Wheat, 4)]
    [InlineData(Brew.Brown, 4)]
    [InlineData(Brew.Maize, 5)]
    [InlineData(Brew.Mead, 6)]
    public void EachVatConsumesOnceAndKeepsItsBottleAcrossAYear(Brew recipe, int duration)
    {
        var state = Farm("brewhouse");
        var row = Recipes[(int)recipe];
        int cost = 0;
        foreach (var input in row.Inputs)
        {
            state.MutableInventoryStacks.Add(new InventoryStack(Player, input.Product, input.Count));
            cost += definitions.Item(input.Product).SellPrice * input.Count;
        }
        Assert.True(row.Drink.SellPrice > cost);
        Assert.True(row.Price > row.Drink.SellPrice);
        var fill = new BrewIntent(Fill, 1, recipe, 36, 1);
        state = RoundTrip(Act(state, fill));
        Assert.All(row.Inputs, input => Assert.Equal(0, state.ProductCount(Player, input.Product)));
        Assert.Equal(36 + duration, Due(Progress(state).Middle!));
        Act(state, fill, IntentReason.CellarUnavailable);
        state.Minute += (duration - 1) * 1440;
        var early = fill with { Action = Bottle, Day = 35 + duration };
        Act(state, early, IntentReason.CellarUnavailable);
        state.Minute += 1440;
        var lift = early with { Day = 36 + duration };
        Act(state, lift with { Number = 2 }, IntentReason.CellarUnavailable);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, row.Drink.Id, TinyFarmCrafting.StackLimit));
        Act(state, lift, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAt(state.MutableInventoryStacks.Count - 1);
        state.Minute += TinyFarmCalendar.YearLength * 1440;
        lift = lift with { Day = TinyFarmCommerce.Today(state) };
        state = RoundTrip(Act(state, lift));
        Assert.Null(Progress(state).Middle);
        Assert.Equal(1, state.ProductCount(Player, row.Drink.Id));
        Assert.Equal(recipe, Assert.Single(Progress(state).Log).Batch.Recipe);
        Assert.Equal(3, TinyFarmCultures.Experience(state));
        Act(state, lift, IntentReason.CellarUnavailable);
    }

    [Fact]
    public void PartialSuppliesUnknownMethodsAndWrongRoomsAreAtomic()
    {
        var start = new BrewIntent(Fill, 0, Brew.Brown, 36, 1);
        Act(Farm("cellar"), start, IntentReason.WrongLocation);
        var state = Farm("brewhouse");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmCommerce.Wheat, 1));
        Act(state, start, IntentReason.MissingIngredient);
        Act(state, start with { Style = CellarStyle.Quick }, IntentReason.CellarUnavailable);
        Act(state, start with { Culture = JarCulture.Abbey }, IntentReason.CellarUnavailable);
        Act(state, start with { Vat = -1 }, IntentReason.CellarUnavailable);
        Act(state, start with { Recipe = (Brew)22 }, IntentReason.CellarUnavailable);
        Act(state, start with { Day = 37 }, IntentReason.CellarUnavailable);
        Act(state, start with { Number = 0 }, IntentReason.CellarUnavailable);
    }

    [Fact]
    public void APrimeEarAndAnImportedStarterChangeFlavourAndTiming()
    {
        var state = Farm("brewhouse");
        var maize = new ProductId("maize");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, maize, 2, Prime: 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmProcessing.Meal, 2));
        var first = new BrewIntent(Fill, 0, Brew.Maize, 36, 1, JarCulture.Mountain);
        state = Act(state, first);
        state = RoundTrip(Act(state, first with { Vat = 2, Number = 2, Culture = JarCulture.House }));
        var book = Progress(state);
        Assert.Equal(ProduceGrade.Prime, book.West!.Grade);
        Assert.Equal(new Flavour(5, 2, 4, 3), Profile(book.West));
        Assert.Equal(new Flavour(3, 2, 2, 2), Profile(book.East!));
        Assert.Equal(42, Due(book.West));
        Assert.Equal(41, Due(book.East!));
        Assert.Equal(VatStage.Ready, Stage(book.East, 41));
        Assert.Equal(VatStage.Brewing, Stage(book.West, 41));
    }

    [Fact]
    public void BrewingAndPicklingShareSkillButPreserveSeparateHistory()
    {
        var state = Farm("brewhouse");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmCommerce.Wheat, 2));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmCommerce.Flour, 1));
        var start = new BrewIntent(Fill, 0, Brew.Brown, 36, 1, JarCulture.Mountain);
        state = Act(state, start);
        state.Minute += 5 * 1440;
        state = RoundTrip(Act(state, start with { Action = Bottle, Day = 41 }));
        Assert.Equal(43, state.Actor(Player).Money);
        Assert.Equal(4, TinyFarmCultures.Experience(state));
        Assert.False(TinyFarmCultures.Known(state, JarCulture.Abbey));
        var quick = new BrewIntent(Fill, 0, Brew.Wheat, 41, 2, Style: CellarStyle.Quick);
        state = RoundTrip(Act(state, quick));
        Assert.Equal(44, Due(Progress(state).West!));
        Assert.Null(state.Slice!.Cellar);
        Assert.True(TinyFarmCultures.Allowed(state, JarCulture.House, CellarStyle.Quick));
    }

    [Fact]
    public void InvalidBottlesCannotGrantExperienceOrDuplicateAnActiveVat()
    {
        var state = Farm("brewhouse");
        var batch = Plan(state, Brew.Wheat, JarCulture.House, CellarStyle.Classic);
        var book = new BreweryProgress(1, 0, [], West: batch);
        foreach (var invalid in new[]
        {
            book with { Middle = batch },
            book with { West = batch with { Grade = ProduceGrade.Choice } },
            book with { West = batch with { Filled = 37 } },
            book with { Experience = 1 },
            book with { TavernDay = 35, TavernOrders = 1 },
            book with { West = null, Log = [new BrewNote(batch, 36)], Experience = 3 }
        })
        {
            state.Slice = state.Slice! with { Brewery = invalid };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }
    }
}
