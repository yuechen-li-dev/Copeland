using Xunit;
using static TinyFarm.Core.TinyFarmFeast;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmFeastTests : TinyFarmTrialFarm
{
    private static readonly FeastMenu Plan = new(TinyFarmIds.TurnipCrop, new("three-treasures"),
        HouseRecipe.Chowder, TinyFarmGlass.Chocolate, TinyFarmFestival.Nell, HarbourRoute.Cooks);

    private TinyFarmState Winter(string location = "square")
    {
        var state = Farm(location);
        state.Minute = 100 * 1440 + 540;
        state.Slice = state.Slice! with
        {
            Exchange = state.Slice.Exchange!.Update(new(TinyFarmIds.TurnipCrop, First: 3, Picks: 5)),
            Harbour = new HarbourProgress(Completed: 2, Paid: 36, Bartered: 36),
            Glass = new GlassGarden(36, new GlassPlant(37, 44, Picks: 1), FirstSweet: 49)
        };
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmGlass.Chocolate, 1));
        return state;
    }

    [Fact]
    public void PaymentAndGuestMemorySurviveMissedEveningFairAndNewYear()
    {
        var invite = new FeastIntent(Plan, 101, false);
        var state = RoundTrip(Act(Winter(), invite));
        Assert.Equal(22, state.Actor(Player).Money);
        Assert.Equal(0, state.ProductCount(Player, Plan.Dessert));
        Assert.Equal(102, Next(state));
        Assert.Equal(new ProductId("hill-dumplings"), state.Slice!.Feast!.Gift);
        Act(state, invite, IntentReason.FeastUnavailable);
        Act(state, invite with { Host = true }, IntentReason.FeastUnavailable);
        state.Minute = 101 * 1440 + Closes;
        Assert.True(DueToday(state));
        Assert.False(SetUp(state));
        Assert.Equal(108, Next(state)); // 105 is the winter fair.
        Act(state, new FeastIntent(Plan, 102, true), IntentReason.FeastUnavailable);
        state.Minute = 113 * 1440 + Opens;
        state = RoundTrip(state);
        Assert.Equal(114, Next(state));
        var host = new FeastIntent(Plan, 114, true);
        Act(state, host with { Menu = Plan with { Friend = TinyFarmFestival.Ada } }, IntentReason.FeastUnavailable);
        state = RoundTrip(Act(state, host));
        Assert.True(SetUp(state));
        Assert.Equal(5, TinyFarmFriendships.Get(state, Plan.Friend).Points);
        Assert.Equal(3, state.Slice!.Feast!.Points);
        Act(state, host, IntentReason.FeastUnavailable);
        state.Minute += 1440;
        Assert.False(SetUp(state));
        Assert.Equal(114, Next(state));
        state = RoundTrip(Act(state, new HarbourIntent(HarbourAction.Sign, HarbourRoute.Merchants, 115)));
        Assert.NotNull(state.Slice!.Harbour!.Order);
    }

    [Fact]
    public void NellRaisesAnAlcoholFreeToastAtTheHostedFeast()
    {
        var state = Act(Winter(), new FeastIntent(Plan, 101, false));
        state.Minute = 101 * 1440 + Opens;
        var dish = TinyFarmCircle.Partner(Plan.Friend).Dish.Id;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, dish, 2));
        var toast = new GrandIntent(GrandAction.Toast, 102, 0, 0, dish);
        Act(state, toast, IntentReason.CellarUnavailable);
        state = Act(state, new FeastIntent(Plan, 102, true));
        Assert.Equal(Plan.Friend, TinyFarmGrand.Guest(state));
        state = RoundTrip(Act(state, toast));
        Assert.Equal(1, state.ProductCount(Player, dish));
        Assert.Equal(Plan.Friend, TinyFarmGrand.Progress(state).Album[0].Guest);
        Act(state, toast with { Revision = 1 }, IntentReason.CellarUnavailable);
    }

    [Fact]
    public void NoUnpickedCropsUnlearnedDishesStrangersOrUnvisitedPorts()
    {
        var state = Winter();
        void Reject(FeastMenu menu) => Act(state, new FeastIntent(menu, 101, false), IntentReason.FeastUnavailable);
        Reject(Plan with { Heritage = new("radish") });
        Reject(Plan with { Discovery = TinyFarmKitchen.Sauce });
        Reject(Plan with { Local = HouseRecipe.Fresh });
        Reject(Plan with { Friend = TinyFarmIds.Mara });
        Reject(Plan with { Speaker = HarbourRoute.Growers });
        Reject(Plan with { Dessert = TinyFarmHarbour.Cake });
        var player = state.Actor(Player);
        var known = player.Rpg!.Crafting!.KnownRecipes.Where(entry => entry.Recipe.Value != "three-treasures").ToList();
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with
        {
            Rpg = player.Rpg with { Crafting = new TinyFarmCraftingProgress(known) }
        };
        Reject(Plan);
    }

    [Fact]
    public void TwoFavouriteCoursesEarnAnExtraTwoPoints()
    {
        var state = Winter();
        var ada = Plan with { Friend = TinyFarmFestival.Ada, Discovery = new("hill-dumplings") };
        Assert.Equal(2, Favourites(definitions, ada).Length);
        state = Act(state, new FeastIntent(ada, 101, false));
        state.Minute = 101 * 1440 + Opens;
        state = RoundTrip(Act(state, new FeastIntent(ada, 102, true)));
        Assert.Equal(7, TinyFarmFriendships.Get(state, ada.Friend).Points);
    }

    [Fact]
    public void BookingIsAtomicAndSupperNeedsTheSquare()
    {
        var state = Winter("residence");
        var invite = new FeastIntent(Plan, 101, false);
        Act(state, invite with { Menu = Plan with { Dessert = new("dipped-rings") } }, IntentReason.MissingIngredient);
        var player = state.Actor(Player);
        int index = state.MutableActors.IndexOf(player);
        state.MutableActors[index] = player with { Money = 17 };
        Act(state, invite, IntentReason.InsufficientFunds);
        state.MutableActors[index] = player;
        state = Act(state, invite);
        state.Minute = 101 * 1440 + Opens;
        Act(state, new FeastIntent(Plan, 102, true), IntentReason.FeastUnavailable);
        var record = state.Slice!.Feast!;
        foreach (var bad in new[] { record with { Hosted = 105 }, record with { Ports = 7 },
            record with { Picks = 9 }, record with { Hosted = 101 }, record with { Points = 22 } })
        {
            state.Slice = state.Slice with { Feast = bad };
            Assert.Throws<InvalidDataException>(() => Validate(state, definitions));
        }
    }
}
