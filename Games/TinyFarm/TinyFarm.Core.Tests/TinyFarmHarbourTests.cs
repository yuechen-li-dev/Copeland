using InputMan.Core;
using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmHarbour;
using static TinyFarm.Core.HarbourAction;
using static TinyFarm.Core.HarbourRoute;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmHarbourTests : TinyFarmTrialFarm
{
    [Fact]
    public void AllTwelveLettersAskForRealGoodsAndPayAboveBase()
    {
        var state = Farm("pier");
        HashSet<ProductId> requests = [];
        foreach (var route in Enum.GetValues<HarbourRoute>())
        {
            for (int day = 1; day <= TinyFarmCalendar.YearLength; day += TinyFarmCalendar.SeasonLength)
            {
                var letter = Letter(state, route, day);
                var item = definitions.Item(letter.Cargo);
                Assert.True(requests.Add(item.Id));
                Assert.True(letter.Quantity > 0 && item.SellPrice > 0);
                Assert.True(letter.Price > letter.Quantity * item.SellPrice);
            }
        }
    }

    [Fact]
    public void LettersNeedTrialsAndDispatchNeedsTheRightOrderCargoAndBoat()
    {
        var sign = new HarbourIntent(Sign, Growers, 36);
        Act(Farm("pier", 2), sign, IntentReason.HarbourUnavailable);
        var away = Act(Farm("mill"), sign);
        Act(away, sign with { Action = Dispatch }, IntentReason.WrongLocation);
        var state = Farm("pier");
        Act(state, sign with { Day = 35 }, IntentReason.HarbourUnavailable);
        Act(state, sign with { Action = Charter }, IntentReason.HarbourUnavailable);
        state = RoundTrip(Act(state, sign));
        Act(state, sign, IntentReason.HarbourUnavailable);
        Act(state, sign with { Action = Dispatch, Route = Cooks }, IntentReason.HarbourUnavailable);
        Act(state, sign with { Action = Dispatch }, IntentReason.MissingIngredient);
        state.Minute += 1440;
        Act(state, new HarbourIntent(Dispatch, Growers, 37), IntentReason.HarbourUnavailable);
        state.Minute += 5 * 1440 + 480;
        Assert.Null(Progress(state).Order);
        state = Act(state, new HarbourIntent(Sign, Merchants, 42));
        Assert.Equal(Merchants, Progress(state).Order!.Route);
    }

    [Fact]
    public void SummerTermsSurviveAutumnAndLatePickupButNeverPayTwice()
    {
        var state = Farm("pier");
        state.Minute = 55 * 1440 + 540;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new("maize"), 3));
        state = RoundTrip(Act(state, new HarbourIntent(Sign, Growers, 56)));
        Assert.Equal(60, Deadline(state, 56));
        state.Minute += 1440;
        var send = new HarbourIntent(Dispatch, Growers, 57);
        state = RoundTrip(Act(state, send));
        Assert.Equal(0, state.ProductCount(Player, new("maize")));
        Assert.Equal(40, state.Actor(Player).Money);
        Act(state, send, IntentReason.HarbourUnavailable);
        Act(state, send with { Action = Collect }, IntentReason.HarbourUnavailable);
        state.Minute += 9 * 1440;
        var collect = new HarbourIntent(Collect, Growers, 66);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Shell, TinyFarmCrafting.StackLimit));
        Act(state, collect, IntentReason.InventoryFull);
        state.MutableInventoryStacks.RemoveAt(state.MutableInventoryStacks.Count - 1);
        state = RoundTrip(Act(state, collect));
        Assert.Equal(1, TinyFarmFeast.Contacts(state));
        Assert.Equal(68, state.Actor(Player).Money);
        Assert.Equal(1, state.ProductCount(Player, Shell));
        Act(state, collect, IntentReason.HarbourUnavailable);
        state.Minute += 1440;
        var charter = new HarbourIntent(Charter, Merchants, 67);
        state = RoundTrip(Act(state, charter));
        Act(state, charter with { Route = Cooks }, IntentReason.HarbourUnavailable);
        Assert.Equal(3, TinyFarmFeast.Invitations(state));
        Assert.Equal(38, Letter(state, Growers, 67).Price);
        Assert.Equal(32, Letter(state, Growers, 66).Price);
    }

    [Fact]
    public void SpecialistsRotateEvenAfterMissedDaysAndOnlyTradeOnce()
    {
        var state = Farm("pier");
        Assert.Equal(Cooks, Passenger(state, 36));
        var barter = new HarbourIntent(Barter, Cooks, 36);
        Act(state, barter, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmProcessing.Meal, 2));
        Act(state, barter with { Route = Merchants }, IntentReason.HarbourUnavailable);
        state = RoundTrip(Act(state, barter));
        Assert.Equal(36, state.Actor(Player).Money);
        Assert.Equal(1, state.ProductCount(Player, Honey));
        Act(state, barter, IntentReason.HarbourUnavailable);
        state.Minute += 6 * 1440;
        Assert.Equal(Merchants, Passenger(state, 42));
        state.Minute += 3 * 1440;
        state = RoundTrip(Act(state, barter with { Day = 45 }));
        Assert.Equal(2, state.ProductCount(Player, Honey));
    }

    [Theory]
    [InlineData(Growers, 7, 4, 3, 21, 35)]
    [InlineData(Merchants, 9, 6, 2, 21, 41)]
    [InlineData(Cooks, 9, 4, 2, 26, 35)]
    public void CharterChangesTheCounterAndPickupQuotesWithoutLosingAnyImports(
        HarbourRoute route, int packet, int cash, int saved, int jam, int contract)
    {
        var state = Farm("pier");
        state.Slice = state.Slice! with { Harbour = new HarbourProgress(Completed: 1, Paid: 36) };
        state = RoundTrip(Act(state, new HarbourIntent(Charter, route, 36)));
        var shop = TinyFarmCommerce.Offers(state, definitions, TradePage.Shelves);
        var scales = TinyFarmCommerce.Offers(state, definitions, TradePage.Scales);
        var meals = TinyFarmCommerce.Offers(state, definitions, TradePage.Tavern);
        Assert.Equal(-packet, shop.Single(row => row.Output == new ProductId("maize-seed")
            && row.Intent.Action == TradeAction.LocalSeed).Coins);
        Assert.Equal(cash, scales.Single(row => row.Intent.Product == new ProductId("maize")).Coins);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new("maize"), 1));
        state = RoundTrip(Act(state, new SeedExchangeIntent(ExchangeAction.SaveSeed, TinyFarmGold.Maize, 36)));
        Assert.Equal(0, state.ProductCount(Player, new("maize")));
        Assert.Equal(saved, state.ProductCount(Player, new("maize-seed")));
        Assert.Equal(jam, TinyFarmMarket.NextPrice(state, definitions.Item(new("purple-jam"))));
        Assert.Equal(contract, Letter(state, Cooks, 36).Price);
        Assert.Contains(shop, row => row.Intent.Action == TradeAction.Nursery);
        Assert.Contains(scales, row => row.Intent.Action == TradeAction.Parcel);
        Assert.Contains(meals, row => row.Intent.Action == TradeAction.HoneyCake);
    }

    [Fact]
    public void CountersRespectExistingImprovementsAndNeverPayForFlippingShopStock()
    {
        var state = Farm("pier");
        state.Slice = state.Slice! with
        {
            Lane = new LaneProgress(new(LaneProject.Market, 30), new(LaneProject.Post, 35)),
            Harbour = new HarbourProgress(Completed: 1, Paid: 36, Charter: Merchants, Chartered: 36)
        };
        Assert.Equal(34, Letter(state, Growers, 36).Price);
        Assert.Equal(37, Letter(state, Growers, 37).Price);
        var scales = TinyFarmCommerce.Offers(state, definitions, TradePage.Scales);
        var pepper = definitions.Item(TinyFarmKitchen.Pepper);
        Assert.True(scales.Single(row => row.Intent.Product == pepper.Id).Coins <= pepper.BuyPrice);
        state.Slice = state.Slice with { Harbour = state.Slice.Harbour! with { Charter = Cooks } };
        var menu = TinyFarmCommerce.Offers(state, definitions, TradePage.Tavern);
        var house = menu.Single(row => row.Intent.Action == TradeAction.HouseMeal);
        Assert.True(-house.Coins > TinyFarmMarket.NextPrice(state, definitions.Item(house.Output!.Value)));
        Assert.Equal(-1, menu.Single(row => row.Intent.Action == TradeAction.HarvestBowl).Coins);
    }

    [Fact]
    public void KeyboardCanBrowseAndCancelACharterBeforeConfirming()
    {
        var state = Farm("pier");
        state.Slice = state.Slice! with { Harbour = new HarbourProgress(Completed: 1, Paid: 36) };
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var input = new InputManEngine(GameControls.CreateProfile());
        int frame = 0;
        void Press(KeyboardKey key)
        {
            input.SetMaps(game.Contexts);
            input.Tick(new InputSnapshot(new Dictionary<ControlKey, bool>
            {
                [Controls.Key(key)] = true
            }, new Dictionary<ControlKey, float>()), ++frame, 0);
            game.Handle(input.CurrentFrame);
            input.Tick(new InputSnapshot(new Dictionary<ControlKey, bool>(),
                new Dictionary<ControlKey, float>()), ++frame, 0);
        }

        Press(KeyboardKey.Y);
        Press(KeyboardKey.ArrowLeft);
        Assert.True(game.HarbourOpen);
        Press(KeyboardKey.ArrowLeft);
        Assert.Equal(HarbourButton.Charter, game.HarbourPage);
        Press(KeyboardKey.Enter);
        Assert.True(game.ConfirmCharter);
        Press(KeyboardKey.ArrowDown);
        Assert.False(game.ConfirmCharter);
        Assert.Null(Progress(game.State).Charter);
        Press(KeyboardKey.Enter);
        Press(KeyboardKey.Enter);
        Assert.Equal(Merchants, Progress(game.State).Charter);
    }

    [Fact]
    public void ImpossibleDatesAndInventedRoutesCannotLoad()
    {
        var state = Farm("pier");
        void Invalid(HarbourProgress log)
        {
            state.Slice = state.Slice! with { Harbour = log };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }

        Invalid(new(Bartered: 35));
        Invalid(new(Completed: 2, Paid: 33));
        Invalid(new(Charter: Cooks, Chartered: 36));
        Invalid(new(new OverseasOrder((HarbourRoute)10, 36)));
        Invalid(new(new OverseasOrder(Merchants, 35, 33)));
    }
}
