using Xunit;
using static TinyFarm.Core.TinyFarmVault;
using static TinyFarm.Core.VaultAction;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmVaultTests : TinyFarmTrialFarm
{
    private TinyFarmState Ready(params Brew[] drinks)
    {
        var state = Farm(Room.Value);
        var brewery = new BreweryProgress(drinks.Length, 0, []);
        for (int i = 0; i < drinks.Length; i++)
        {
            var batch = new VatBatch(i + 1, drinks[i], 29, JarCulture.House, CellarStyle.Classic, ProduceGrade.Standard);
            brewery = brewery.Set(i, batch);
        }
        state.Slice = state.Slice! with { Brewery = brewery };
        return RoundTrip(state);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(6, 0)]
    [InlineData(7, 5)]
    [InlineData(27, 5)]
    [InlineData(28, 14)]
    [InlineData(111, 14)]
    [InlineData(112, 25)]
    [InlineData(375, 25)]
    public void AgeBeginsWhenDrawnAndStopsWhenBottled(int age, int premium)
    {
        var state = Ready(Brew.Grape);
        state.Minute += 15 * 1440;
        var draw = new VaultIntent(Draw, 51, 0, 0, 1, Cask.Oak);
        state = RoundTrip(Act(state, draw));
        Assert.Null(TinyFarmBrewing.Progress(state).West);
        Assert.Empty(Progress(state).Bottles);
        Assert.Equal(3, TinyFarmCultures.Experience(state));
        Act(state, draw, IntentReason.CellarUnavailable);
        state.Minute += age * 1440;
        var seal = new VaultIntent(Bottle, 51 + age, 1, 0, Wood: Cask.Oak);
        state = RoundTrip(Act(state, seal));
        Act(state, seal, IntentReason.CellarUnavailable);
        state.Minute += TinyFarmCalendar.YearLength * 1440;
        state = RoundTrip(state);
        var bottle = Assert.Single(Progress(state).Bottles);
        Assert.Equal(26 + premium, bottle.Price);
        Assert.Equal(age, bottle.First.Age);
        Assert.Equal("Y1", bottle.First.Year);
        Assert.Equal(Player, bottle.First.Producer);
        Assert.Equal(29, bottle.First.Batch!.Filled);
        Assert.Equal(age >= 7 ? 4 : 3, Taste(bottle).Body);
        Assert.Equal(age >= 28 ? 1 : 2, Taste(bottle).Acidity);
        Assert.Equal(3, TinyFarmCultures.Experience(state));
        var store = new VaultIntent(Deposit, TinyFarmCommerce.Today(state), 2, 0, Store: BottleStore.Reserve);
        Act(state, store, age < 28 ? IntentReason.CellarUnavailable : IntentReason.None);
    }

    [Fact]
    public void TwoVintagesMakeExactlyTwoBottlesWithBothLabelsAndOneLot()
    {
        var state = Ready(Brew.Grape, Brew.Pear);
        state = Act(state, new VaultIntent(Draw, 36, 0, 0, 1, Cask.Oak));
        state = Act(state, new VaultIntent(Draw, 36, 1, 1, 2, Cask.Mulberry));
        state.Minute += 28 * 1440;
        state = Act(state, new VaultIntent(Bottle, 64, 2, 0, Wood: Cask.Oak));
        state = RoundTrip(Act(state, new VaultIntent(Bottle, 64, 3, 0, Wood: Cask.Mulberry)));
        var blend = new VaultIntent(VaultAction.Blend, 64, 4, 0, 1);
        Act(state, blend with { Other = 0 }, IntentReason.CellarUnavailable);
        state = RoundTrip(Act(state, blend));
        Act(state, blend with { Revision = 5 }, IntentReason.CellarUnavailable);
        Assert.Equal(2, state.ProductCount(Player, TinyFarmVault.Blend));
        Assert.Equal(2, Progress(state).Bottles.Count);
        var first = Progress(state).Bottles[0];
        Assert.Equal(3, first.Lot);
        Assert.Equal("Velvet Bell", first.Name);
        Assert.Equal(43, first.Price);
        Assert.Equal(new Flavour(3, 1, 3, 3), Taste(first));
        var tended = first.First.Batch! with { Grade = ProduceGrade.Choice };
        var choice = first with { First = first.First with { Batch = tended } };
        Assert.Equal(new Flavour(3, 1, 3, 4), Taste(choice));
        Assert.Equal(4, Profile(first.Second!).Sweetness);
        Assert.Equal(1, first.Second!.Vat);
        Assert.True(first.Reserve);
        state = RoundTrip(Act(state, new VaultIntent(Deposit, 64, 5, 1, Store: BottleStore.Reserve)));
        Assert.Equal(1, state.ProductCount(Player, TinyFarmVault.Blend));
        Assert.Equal(1, Progress(state).Count(BottleStore.Reserve));
        var retrieve = new VaultIntent(Retrieve, 64, 6, 1, Store: BottleStore.East);
        Act(state, retrieve, IntentReason.CellarUnavailable);
        state = RoundTrip(Act(state, retrieve with { Store = BottleStore.Reserve }));
        Assert.All(Progress(state).Bottles, copy => Assert.Equal(first, copy));
    }

    [Fact]
    public void RacksAreIndependentAndHoldOldBottlesWithoutInventingVintages()
    {
        var state = Farm(Room.Value);
        var drink = TinyFarmBrewing.Recipes[(int)Brew.Cider].Drink.Id;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, drink, RackSize + 1));
        for (int i = 0; i < RackSize; i++)
        {
            state = Act(state, new VaultIntent(Deposit, 36, i, i, Store: BottleStore.West));
        }
        state = RoundTrip(state);
        var deposit = new VaultIntent(Deposit, 36, RackSize, RackSize, Store: BottleStore.West);
        Act(state, deposit, IntentReason.InventoryFull);
        state = RoundTrip(Act(state, deposit with { Store = BottleStore.East }));
        Assert.Equal(0, state.ProductCount(Player, drink));
        Assert.Equal(1, Progress(state).Count(BottleStore.East));
        Assert.All(Progress(state).Bottles, bottle => Assert.Null(bottle.First.Batch));
        var fetch = new VaultIntent(Retrieve, 36, RackSize + 1, 0, Store: BottleStore.West);
        Act(state, fetch with { Store = BottleStore.Chest }, IntentReason.CellarUnavailable);
        state = RoundTrip(Act(state, fetch));
        Assert.Equal(1, state.ProductCount(Player, drink));
        Assert.Equal(RackSize - 1, Progress(state).Count(BottleStore.West));
    }

    [Fact]
    public void NoEarlyFillsOverwritesOrLossToAFullBag()
    {
        var state = Ready(Brew.Pear, Brew.Grape);
        var draw = new VaultIntent(Draw, 36, 0, 0, 1, Cask.Oak);
        Act(Farm("brewhouse"), draw, IntentReason.WrongLocation);
        state.Minute -= 1440;
        Act(state, draw with { Day = 35 }, IntentReason.CellarUnavailable);
        state.Minute += 1440;
        var pear = TinyFarmBrewing.Recipes[(int)Brew.Pear].Drink.Id;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, pear, TinyFarmCrafting.StackLimit));
        state = RoundTrip(Act(state, draw));
        Act(state, draw with { Index = 1, Other = 2, Revision = 1 }, IntentReason.CellarUnavailable);
        var bottle = new VaultIntent(Bottle, 36, 1, 0, Wood: Cask.Oak);
        Act(state, bottle, IntentReason.InventoryFull);
        state = Act(state, new VaultIntent(Deposit, 36, 1, 0, Store: BottleStore.West));
        state = RoundTrip(Act(state, bottle with { Revision = 2 }));
        Act(state, new VaultIntent(Retrieve, 36, 3, 0, Store: BottleStore.West), IntentReason.InventoryFull);
        Assert.Equal(TinyFarmCrafting.StackLimit, state.ProductCount(Player, pear));
    }

    [Fact]
    public void ImpossibleProvenanceAndDuplicateBottlesAreRejected()
    {
        var state = Ready(Brew.Grape);
        state = Act(state, new VaultIntent(Draw, 36, 0, 0, 1, Cask.Oak));
        state = Act(state, new VaultIntent(Bottle, 36, 1, 0, Wood: Cask.Oak));
        var book = Progress(state);
        var wine = Assert.Single(book.Bottles);
        foreach (var invalid in new VaultProgress[]
        {
            book with { Oak = wine.First with { Sealed = 0 } },
            book with { Bottles = [wine, wine] },
            book with { Bottles = [] },
            book with { Bottles = [wine with { First = wine.First with { Producer = TinyFarmIds.Sela } }] },
            book with { Bottles = [wine with { First = wine.First with { Sealed = 37 } }] },
            book with { Bottles = [wine with { Store = BottleStore.Reserve }] }
        })
        {
            state.Slice = state.Slice! with { Vault = invalid };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }
    }
}
