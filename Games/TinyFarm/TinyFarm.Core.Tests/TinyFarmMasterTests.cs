using Xunit;
using static TinyFarm.Core.MasterAction;
using static TinyFarm.Core.TinyFarmMaster;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmMasterTests : TinyFarmTrialFarm
{
    private const IntentReason Locked = IntentReason.CellarUnavailable;

    private TinyFarmState Workshop()
    {
        var state = Farm(Room.Value);
        var notes = new List<BrewNote>();
        for (int i = 4; i >= 1; i--)
        {
            var batch = new VatBatch(i, Brew.Wheat, 5 * i, JarCulture.House, CellarStyle.Classic, ProduceGrade.Standard);
            notes.Add(new BrewNote(batch, batch.Filled + 4));
        }
        state.Slice = state.Slice! with { Brewery = new BreweryProgress(4, 12, notes) };
        return RoundTrip(state);
    }

    private static void At(TinyFarmState state, SceneId room)
    {
        state.MutableActorScenes[state.ActorSceneIndex(Player)] =
            new ActorSceneState(Player, room, ScenePosition.FromGrid(new GridPosition(7, 5)), ActorFacing.Down);
    }

    private static MasterIntent Work(TinyFarmState state, MasterAction action, int choice = 0) =>
        new(action, TinyFarmCommerce.Today(state), Progress(state).Revision, choice, TinyFarmVault.Progress(state).Revision);

    [Fact]
    public void WorkshopChecksLocationExperienceRevisionAndCostBeforeCharging()
    {
        var start = Farm(Room.Value);
        Act(start, Work(start, Found), Locked);
        Act(start, Work(start, Install), Locked);
        Act(start, Work(start, Specialize, (int)CellarTrade.Brewer), Locked);
        var state = Workshop();
        var weights = Work(state, Install);
        At(state, TinyFarmCellar.Room);
        Act(state, weights, IntentReason.WrongLocation);
        At(state, Room);
        Act(state, Work(state, Specialize, (int)CellarTrade.Vintner), Locked);
        state = Act(state, weights);
        Act(state, weights, Locked);
        Act(state, Work(state, Install), Locked);
        state = RoundTrip(Act(state, Work(state, Install, (int)CellarTool.Coil)));
        Assert.Equal(12, state.Actor(Player).Money);
        Act(state, Work(state, Install, (int)CellarTool.Bath), IntentReason.InsufficientFunds);
        state = Act(state, Work(state, Specialize, (int)CellarTrade.Brewer));
        state.Minute += 6 * 1440;
        Act(state, Work(state, Specialize, (int)CellarTrade.Pickler), Locked);
        state.Minute += 1440;
        state = RoundTrip(Act(state, Work(state, Specialize, (int)CellarTrade.Pickler)));
        Assert.Equal(4, state.Actor(Player).Money);
    }

    [Fact]
    public void NineHouseJarsTeachThreeTraitsAndKeepEveryEarlierGeneration()
    {
        var state = Workshop();
        state = Act(state, Work(state, Found, 1));
        Act(state, Work(state, Found, 2), Locked);
        state = Act(state, Work(state, Install));
        state = Act(state, Work(state, Specialize, (int)CellarTrade.Pickler));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 9));
        for (int i = 1; i <= 9; i++)
        {
            var line = Progress(state).Line!;
            var trait = (CultureTrait)(line.Generation + 1);
            Act(state, Work(state, Train, (int)trait), Locked);
            At(state, TinyFarmCellar.Room);
            int day = TinyFarmCommerce.Today(state);
            var pack = new CellarIntent(CellarAction.Pack, 0, Pickle.Turnip, day, i, JarCulture.Farm);
            state = Act(state, pack);
            var batch = TinyFarmCellar.Progress(state).West!;
            Assert.Equal(line, batch.Craft!.Line);
            Assert.Equal(2, TinyFarmCultures.MatureDay(batch));
            Assert.Equal(CrockStage.Young, TinyFarmCellar.Stage(batch, day + 1));
            var young = TinyFarmCultures.Taste(batch, day + 1);
            Assert.Equal(3, young.Profile.Body);
            Assert.Equal(0, young.Tip);
            int coins = state.Actor(Player).Money;
            state.Minute += 2 * 1440;
            var lift = pack with { Action = CellarAction.Lift, Day = day + 2 };
            state = Act(state, lift);
            Act(state, lift, Locked);
            Assert.Equal(coins + 2, state.Actor(Player).Money);
            Assert.Equal(i, Progress(state).Batches);
            At(state, Room);
            if (i == Next(line))
            {
                state = RoundTrip(Act(state, Work(state, Train, (int)trait)));
                Act(state, Work(state, Train, (int)trait), Locked);
            }
        }
        Assert.Equal(new Flavour(1, 1, 1, 1), Progress(state).Line!.Change());
        Assert.Equal(0, Next(Progress(state).Line!));
        Assert.Equal(0, state.Slice!.Cellar!.Book!.Notes.Last().Batch.Craft!.Line!.Generation);
        Act(state, Work(state, Train, (int)CultureTrait.Aroma), Locked);
        state.Slice = state.Slice with { Master = Progress(state) with { Batches = 10 } };
        Assert.Throws<InvalidDataException>(() => Validate(state));
    }

    [Fact]
    public void ATradeChangeLeavesTheVatIntactAndTheBarrelOnlyCountsOnce()
    {
        var state = Workshop();
        state = Act(state, Work(state, Found, 2));
        state = Act(state, Work(state, Install, (int)CellarTool.Coil));
        state = Act(state, Work(state, Specialize, (int)CellarTrade.Brewer));
        At(state, TinyFarmBrewing.Room);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmCommerce.Wheat, 1));
        var fill = new BrewIntent(BrewAction.Fill, 0, Brew.Wheat, 36, 5, JarCulture.Farm, CellarStyle.Quick);
        state = RoundTrip(Act(state, fill));
        var vat = TinyFarmBrewing.Progress(state).West!;
        Assert.Equal(38, TinyFarmBrewing.Due(vat));
        Assert.Equal(2, TinyFarmBrewing.Profile(vat).Body);
        state.Minute += 7 * 1440;
        At(state, Room);
        state = Act(state, Work(state, Specialize, (int)CellarTrade.Pickler));
        At(state, TinyFarmVault.Room);
        var draw = new VaultIntent(VaultAction.Draw, 43, 0, 0, 5, Cask.Oak);
        state = RoundTrip(Act(state, draw));
        Assert.Equal(16, state.Actor(Player).Money);
        Assert.Equal(1, Progress(state).Batches);
        state = RoundTrip(Act(state, new VaultIntent(VaultAction.Bottle, 43, 1, 0, Wood: Cask.Oak)));
        Assert.Equal(1, Progress(state).Batches);
        Assert.Equal(vat, Assert.Single(TinyFarmVault.Progress(state).Bottles).First.Batch);
    }

    [Theory]
    [InlineData(false, 6, 25)]
    [InlineData(true, 3, 28)]
    public void IceProtectsOneBottleAndWorksOnceEvenWithReload(bool specialist, int days, int price)
    {
        var state = Workshop();
        var cider = TinyFarmBrewing.Recipes[(int)Brew.Cider].Drink.Id;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, cider, TinyFarmCrafting.StackLimit));
        state = Act(state, Work(state, Install, (int)CellarTool.Bath));
        if (specialist)
        {
            state = Act(state, Work(state, Specialize, (int)CellarTrade.Vintner));
        }
        var chill = Work(state, Chill);
        Act(state, chill with { VaultRevision = 99 }, Locked);
        state = RoundTrip(Act(state, chill));
        Assert.Equal(36 + days, Progress(state).Cooling!.Due);
        Assert.Equal(TinyFarmCrafting.StackLimit - 1, state.ProductCount(Player, cider));
        Act(state, Work(state, Chill, 1), Locked);
        state.Minute = (35 + days) * 1440 + TinyFarmCalendar.Dawn - 1;
        Act(state, Work(state, Collect), Locked);
        state.Minute++;
        state = RoundTrip(state);
        var packed = state.DeepCopy();
        int slot = packed.MutableInventoryStacks.FindIndex(row => row.Product == cider);
        packed.MutableInventoryStacks[slot] = new InventoryStack(Player, cider, TinyFarmCrafting.StackLimit);
        var vault = TinyFarmVault.Progress(packed);
        var spare = new WineBottle(vault.Serial + 1, new Vintage(Brew.Cider));
        packed.Slice = packed.Slice! with
        {
            Vault = vault with { Serial = spare.Lot, Bottles = vault.Bottles.Append(spare).ToArray() }
        };
        Act(RoundTrip(packed), Work(packed, Collect), IntentReason.InventoryFull);
        var collect = Work(state, Collect);
        state = RoundTrip(Act(state, collect));
        Act(state, collect, Locked);
        Act(state, Work(state, Chill), Locked);
        var first = TinyFarmVault.Progress(state).Bottles[0];
        Assert.Equal(BottleStore.Bag, first.Store);
        Assert.Equal(3, TinyFarmVault.Taste(first).Aroma);
        Assert.Equal(price, first.Price);
        Assert.Null(first.First.Batch);
        At(state, TinyFarmVault.Room);
        var blend = new VaultIntent(VaultAction.Blend, 36 + days, TinyFarmVault.Progress(state).Revision, 0, 1);
        state = RoundTrip(Act(state, blend));
        var mixed = TinyFarmVault.Progress(state).Bottles.Last();
        Assert.Equal(first.First, mixed.First);
        Assert.False(Eligible(mixed));
    }

    [Fact]
    public void ForecastUsesCurrentGradeAndActualFillRulesForEveryRecipe()
    {
        var state = Workshop();
        state = Act(state, Work(state, Found, 1));
        state = Act(state, Work(state, Install));
        state = Act(state, Work(state, Install, (int)CellarTool.Coil));
        state = Act(state, Work(state, Specialize, (int)CellarTrade.Brewer));
        for (int i = 0; i < TinyFarmCellar.Recipes.Count; i++)
        {
            var trial = state.DeepCopy();
            At(trial, TinyFarmCellar.Room);
            foreach (var input in TinyFarmCellar.Recipes[i].Inputs)
            {
                trial.MutableInventoryStacks.Add(new InventoryStack(Player, input.Product, input.Count, Choice: input.Count));
            }
            var plan = TinyFarmForecast.Best(trial, i);
            Assert.Equal(ProduceGrade.Choice, plan.Grade);
            var pack = new CellarIntent(CellarAction.Pack, 0, (Pickle)i, 36, 1, plan.Culture, plan.Method);
            var jar = TinyFarmCellar.Progress(Act(trial, pack)).West!;
            var result = TinyFarmCultures.Taste(jar, 36 + plan.Days);
            Assert.Equal(result.Profile, plan.Taste);
            Assert.Equal(result.Tip, plan.Coins);
            Assert.Equal(TinyFarmCellar.Ready(jar, 36 + plan.Days)!.Name, plan.Product);
        }
        foreach (var brew in Enum.GetValues<Brew>())
        {
            var trial = state.DeepCopy();
            At(trial, TinyFarmBrewing.Room);
            foreach (var input in TinyFarmBrewing.Recipes[(int)brew].Inputs)
            {
                trial.MutableInventoryStacks.Add(new InventoryStack(Player, input.Product, input.Count));
            }
            var plan = TinyFarmForecast.Best(trial, TinyFarmCellar.Recipes.Count + (int)brew);
            var fill = new BrewIntent(BrewAction.Fill, 0, brew, 36, 5, plan.Culture, plan.Method);
            var vat = TinyFarmBrewing.Progress(Act(trial, fill)).West!;
            Assert.Equal(TinyFarmBrewing.Due(vat), 36 + plan.Days);
            Assert.Equal(TinyFarmBrewing.Profile(vat), plan.Taste);
            Assert.Equal(TinyFarmBrewing.Tip(vat), plan.Coins);
        }
    }
}
