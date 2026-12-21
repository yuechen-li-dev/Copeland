using Xunit;
using static TinyFarm.Core.TinyFarmGlass;
using static TinyFarm.Core.GlassAction;
using static TinyFarm.Core.GlassCrop;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmGlassTests : TinyFarmTrialFarm
{
    private TinyFarmState InvitedFarm(string location = "residence", int coins = 70)
    {
        var state = Farm(location);
        var player = state.Actor(Player);
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with
        {
            Money = coins,
            Rpg = player.Rpg! with { SpiritCurrent = 20 }
        };
        state.Slice = state.Slice! with { Harbour = new HarbourProgress(Completed: 2, Paid: 36) };
        return state;
    }

    private TinyFarmState Greenhouse()
    {
        var state = RoundTrip(Work(InvitedFarm(), Build));
        state.Minute += 1440;
        return state;
    }

    private TinyFarmState Work(TinyFarmState state, GlassAction action, GlassCrop crop = Cacao,
        IntentReason reason = IntentReason.None) =>
        Act(state, new GlassIntent(action, crop, TinyFarmCommerce.Today(state)), reason);

    [Fact]
    public void PlansNeedTwoPaymentsAndOneNightButNoCharter()
    {
        Work(Farm("residence"), Build, reason: IntentReason.GlassUnavailable);
        Work(InvitedFarm("pier"), Build, reason: IntentReason.WrongLocation);
        Work(InvitedFarm(coins: 47), Build, reason: IntentReason.InsufficientFunds);
        var state = Work(InvitedFarm(), Build);
        Assert.Equal(22, state.Actor(Player).Money);
        Work(state, Build, reason: IntentReason.GlassUnavailable);
        Work(state, Plant, reason: IntentReason.GlassUnavailable);
        Assert.Equal(28, TinyFarmCrafting.Slots(state));
        state.Minute += 1440;
        Assert.Equal(36, TinyFarmCrafting.Slots(state));
        Assert.Null(state.Slice!.Harbour!.Charter);
        Act(state, new GlassIntent(Plant, Cacao, 36), IntentReason.GlassUnavailable);
        Work(state, Plant, (GlassCrop)99, IntentReason.GlassUnavailable);
    }

    [Theory]
    [InlineData(Cacao, 2, 4)]
    [InlineData(Vanilla, 3, 3)]
    [InlineData(Pineapple, 1, 1)]
    public void SpecialCareCostsSuppliesOrExtraSpiritAndLastsForOneHarvest(
        GlassCrop crop, int count, int days)
    {
        var state = Work(Greenhouse(), Plant, crop);
        var variety = Plants[(int)crop];
        var treatment = Treatments[(int)crop];
        Work(state, SpecialCare, crop, IntentReason.GlassUnavailable);
        state.Minute += variety.Bloom * 1440;
        if (treatment.Supply is ProductId item)
        {
            Work(state, SpecialCare, crop, IntentReason.MissingIngredient);
            state.MutableInventoryStacks.Add(new InventoryStack(Player, item, 1));
        }
        var player = state.Actor(Player);
        int slot = state.MutableActors.IndexOf(player);
        state.MutableActors[slot] = player with { Rpg = player.Rpg! with { SpiritCurrent = 1 } };
        Work(state, SpecialCare, crop, IntentReason.InsufficientSpirit);
        state.MutableActors[slot] = player;
        state = RoundTrip(Work(state, SpecialCare, crop));
        Assert.Equal(player.Rpg!.SpiritCurrent - treatment.Spirit, state.Actor(Player).Rpg!.SpiritCurrent);
        if (treatment.Supply is ProductId used)
        {
            Assert.Equal(0, state.ProductCount(Player, used));
        }
        Work(state, Tend, crop, IntentReason.GlassUnavailable);
        state.Minute += days * 1440;
        state = RoundTrip(Work(state, Pick, crop));
        Assert.Equal(count, state.ProductCount(Player, variety.Raw));
        state.Minute += variety.Repeat * 1440;
        state = Work(state, Tend, crop);
        state.Minute += variety.Ripen * 1440;
        state = RoundTrip(Work(state, Pick, crop));
        Assert.Equal(count + variety.Yield, state.ProductCount(Player, variety.Raw));
    }

    [Fact]
    public void OneMirrorPerDayAndNoGrowthPastUnattendedFlowers()
    {
        var state = Work(Work(Greenhouse(), Plant), Plant, Vanilla);
        state = RoundTrip(Work(state, Sun));
        Work(state, Sun, Vanilla, IntentReason.GlassUnavailable);
        Work(state, Tend, reason: IntentReason.GlassUnavailable);
        state.Minute += 1440;
        state = RoundTrip(Work(state, Sun));
        Assert.Equal(GlassStage.Growing, Stage(state, Cacao));
        state.Minute += 1440;
        Assert.Equal(GlassStage.Flowering, Stage(state, Cacao));
        Assert.Equal(GlassStage.Growing, Stage(state, Vanilla));
        state = Work(state, Sun, Vanilla);
        Assert.Equal(GlassStage.Flowering, Stage(state, Vanilla));
        state.Minute += TinyFarmCalendar.YearLength * 1440;
        state = RoundTrip(state);
        Assert.Equal(GlassStage.Flowering, Stage(state, Vanilla));
        Work(state, Pick, Vanilla, IntentReason.GlassUnavailable);
        state = Work(state, Tend, Vanilla);
        Assert.Equal(GlassStage.Setting, Stage(state, Vanilla));
        Work(state, Tend, Vanilla, IntentReason.GlassUnavailable);
    }

    [Theory]
    [InlineData(Cacao)]
    [InlineData(Vanilla)]
    [InlineData(Pineapple)]
    public void WinterHarvestAndRepeatingCycleSurviveSave(GlassCrop crop)
    {
        var state = Greenhouse();
        state.Minute = 84 * 1440 + TinyFarmCalendar.Dawn;
        var variety = Plants[(int)crop];
        state = Work(state, Plant, crop);
        Work(state, Plant, crop, IntentReason.GlassUnavailable);
        for (int pick = 1; pick <= 2; pick++)
        {
            state.Minute += (pick == 1 ? variety.Bloom : variety.Repeat) * 1440;
            state = RoundTrip(Work(state, Tend, crop));
            state.Minute += variety.Ripen * 1440;
            Assert.Equal(GlassStage.Ripe, Stage(state, crop));
            state = RoundTrip(Work(state, Pick, crop));
            Assert.Equal(pick * variety.Yield, state.ProductCount(Player, variety.Raw));
            Assert.Equal(GlassStage.Growing, Stage(state, crop));
            Work(state, Pick, crop, IntentReason.GlassUnavailable);
        }
    }

    [Theory]
    [InlineData(Cacao)]
    [InlineData(Vanilla)]
    [InlineData(Pineapple)]
    public void TrayWaitsForTheRightBatchAndCanBeCollectedOnlyOnce(GlassCrop crop)
    {
        var state = Greenhouse();
        var variety = Plants[(int)crop];
        var cure = Cures[(int)crop];
        Work(state, Prepare, crop, IntentReason.MissingIngredient);
        state = Work(state, Plant, crop);
        state.Minute += variety.Bloom * 1440;
        state = Work(state, Tend, crop);
        state.Minute += variety.Ripen * 1440;
        state = Work(state, Pick, crop);
        state = RoundTrip(Work(state, Prepare, crop));
        Assert.Equal(variety.Yield - 1, state.ProductCount(Player, variety.Raw));
        Work(state, Prepare, crop, IntentReason.GlassUnavailable);
        Work(state, Collect, crop, IntentReason.GlassUnavailable);
        Work(state, Turn, crop, IntentReason.GlassUnavailable);
        state.Minute += 12 * 1440;
        if (cure.Finish > 0)
        {
            Work(state, Collect, crop, IntentReason.GlassUnavailable);
            state = RoundTrip(Work(state, Turn, crop));
            Work(state, Turn, crop, IntentReason.GlassUnavailable);
            Work(state, Collect, crop, IntentReason.GlassUnavailable);
            state.Minute += cure.Finish * 1440;
        }
        Work(state, Collect, (GlassCrop)(((int)crop + 1) % 3), IntentReason.GlassUnavailable);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, cure.Output, TinyFarmCrafting.StackLimit));
        Work(state, Collect, crop, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAt(state.MutableInventoryStacks.Count - 1);
        state = RoundTrip(Work(state, Collect, crop));
        Assert.Equal(cure.Count, state.ProductCount(Player, cure.Output));
        Work(state, Collect, crop, IntentReason.GlassUnavailable);
    }

    [Fact]
    public void ConfectionsUseActualInventoryAndBramPaysAboveShipping()
    {
        var state = Work(Greenhouse(), Plant);
        state.Minute += 4 * 1440;
        state = Work(state, Tend);
        state.Minute += 3 * 1440;
        state = Work(Work(state, Pick), Prepare);
        state.Minute += 2 * 1440;
        state = Work(state, Turn);
        state.Minute += 1440;
        state = Work(state, Collect);
        state = RoundTrip(Work(state, Make));
        Assert.Equal(2, state.ProductCount(Player, Cures[0].Output));
        Assert.Equal(1, state.ProductCount(Player, Chocolate));
        Work(state, Make, Vanilla, IntentReason.MissingIngredient);
        int first = state.Slice!.Glass!.FirstSweet;
        Assert.Null(Order(state, first));
        Assert.Equal(GiftTaste.Loves, TinyFarmFriendships.Taste(TinyFarmFestival.Bram, Chocolate));
        state.Slice = state.Slice with { Harbour = state.Slice.Harbour! with { Charter = HarbourRoute.Cooks, Chartered = 36 } };
        for (int i = 0; i < 3; i++)
        {
            var sweet = Sweets[i];
            var order = Order(state, first + 1 + i * 6)!;
            Assert.Equal(sweet.Output, order.Product);
            int shipping = TinyFarmMarket.NextPrice(state, definitions.Item(sweet.Output));
            Assert.Equal(sweet.Value + 5, shipping);
            Assert.True(order.Reward > shipping);
            Assert.True(TinyFarmFriendships.CanOffer(state, definitions, sweet.Output));
        }
    }

    [Fact]
    public void ImpossibleCareAndTrayDatesAreRejected()
    {
        var state = Greenhouse();
        var garden = state.Slice!.Glass!;
        void Invalid(GlassGarden bad)
        {
            state.Slice = state.Slice! with { Glass = bad };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }

        Invalid(garden with { Built = 38 });
        Invalid(garden with { Vanilla = new GlassPlant(37, 37, Tended: 37) });
        Invalid(garden with { Pineapple = new GlassPlant(37, 37, Picks: 1) });
        Invalid(garden with { Cacao = new GlassPlant(37, 37, Light: 2), SunDay = 37 });
        Invalid(garden with { Tray = new CuringTray(Cacao, 37) });
        Invalid(garden with { FirstSweet = 37 });
    }
}
