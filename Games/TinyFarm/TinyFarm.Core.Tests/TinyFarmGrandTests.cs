using InputMan.Core;
using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmGrand;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmGrandTests : TinyFarmTrialFarm
{
    private const IntentReason Locked = IntentReason.CellarUnavailable;
    private static readonly ProductId Apple = new("apple-juice");
    private static readonly ProductId Cider = new("apple-cider");

    private static GrandIntent Choose(TinyFarmState state, GrandAction action, ProductId? item = null,
        int lot = 0, HarbourRoute route = HarbourRoute.Growers) =>
        new(action, TinyFarmCommerce.Today(state), Progress(state).Revision, TinyFarmVault.Progress(state).Revision,
            item, lot, route);

    [Fact]
    public void TwoIndependentCupsRememberGradedJuiceAndSpendOnlyTheChosenLot()
    {
        var state = Farm("square");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Apple, 1, Choice: 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Cider, 2));
        Act(state, Choose(state, GrandAction.Garden, Apple), Locked);
        state.Minute = 48 * 1440 + 720;
        var garden = Choose(state, GrandAction.Garden, Apple);
        Act(state, garden with { Product = Cider, Lot = 1 }, IntentReason.MissingIngredient);
        state = RoundTrip(Act(state, garden));
        var record = Assert.Single(Progress(state).Album);
        Assert.Equal(4, record.Entry.Sample.Profile.Aroma);
        Assert.Equal(0, state.ProductCount(Player, Apple));
        Assert.Equal(40 + record.Coins, state.Actor(Player).Money);
        Act(state, garden, Locked);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Apple, 1));
        Act(state, Choose(state, GrandAction.Garden, Apple), Locked);
        var cellar = Choose(state, GrandAction.Cellar, Cider, 2);
        Act(state, cellar with { VaultRevision = 1 }, Locked);
        state = RoundTrip(Act(state, cellar));
        Assert.Equal(1, Assert.Single(TinyFarmVault.Progress(state).Bottles).Lot);
        Assert.Equal(2, Progress(state).Ribbons);
        Assert.Equal(2, Progress(state).Album[0].Entry.Bottle!.Lot);
        Act(state, Choose(state, GrandAction.Cellar, Cider, 1), Locked);
        state.Slice = state.Slice! with { Grand = Progress(state) with { Album = [record, record] } };
        Assert.Throws<InvalidDataException>(() => Validate(state, definitions));
    }

    [Theory]
    [InlineData(21, "bell-cooler")]
    [InlineData(49, "rose-wheels")]
    [InlineData(77, "garnet-ice")]
    [InlineData(105, "golden-pot")]
    public void EverySeasonHasAWinnableDryCup(int day, string dish)
    {
        var state = Farm("square");
        var sample = TinyFarmCircle.Sample(state, new ProductId(dish));
        var entry = new GrandEntry(sample, null);
        Assert.Equal(FairRibbon.Gold, Medal(entry, day));
        Assert.Equal(Medal(entry, day), Medal(entry, day + TinyFarmCalendar.YearLength));
        Assert.Equal(FairRibbon.Bronze, Medal(new GrandEntry(sample with { Profile = new(1, 1, 1, 1) }, null), day));
    }

    [Fact]
    public void SignAlongsideOrdinaryTradeThenShipAndCollectOnceOnSeparateCrossings()
    {
        var state = Farm("pier");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Apple, 2));
        state = Act(state, new HarbourIntent(HarbourAction.Sign, HarbourRoute.Cooks, 36));
        var ordinary = state.Slice!.Harbour!.Order;
        state = RoundTrip(Act(state, Choose(state, GrandAction.Sign)));
        Act(state, Choose(state, GrandAction.Sign), Locked);
        var send = Choose(state, GrandAction.Dispatch, Apple);
        Act(state, send with { Route = HarbourRoute.Merchants }, Locked);
        state = RoundTrip(Act(state, send));
        Assert.Equal(1, state.ProductCount(Player, Apple));
        Assert.Equal(40, state.Actor(Player).Money);
        Act(state, Choose(state, GrandAction.Collect), Locked);
        Act(state, Choose(state, GrandAction.Dispatch, Apple), Locked);
        state.Minute += 1440;
        Act(state, Choose(state, GrandAction.Collect), Locked);
        state.Minute += 8 * 1440;
        var collect = Choose(state, GrandAction.Collect);
        state = RoundTrip(Act(state, collect));
        Assert.Equal(40 + definitions.Item(Apple).SellPrice + 8 + 2 * 4, state.Actor(Player).Money);
        Assert.Equal(ordinary, state.Slice!.Harbour!.Order);
        Assert.Equal(1, Progress(state).Delivered);
        Act(state, collect, Locked);
        Act(state, Choose(state, GrandAction.Collect), Locked);
        var page = Assert.Single(Progress(state).Album);
        state.Slice = state.Slice with { Grand = Progress(state) with { Album = [page with { Coins = 999 }] } };
        Assert.Throws<InvalidDataException>(() => Validate(state, definitions));
    }

    [Fact]
    public void ClosingThePierExpiresOnlyAnUnsentOrderAndNewSignaturesUseTheCurrentCharter()
    {
        var state = Farm("pier", wave: 2);
        Act(state, Choose(state, GrandAction.Sign), Locked);
        state = Farm("pier");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Apple, 1));
        state = Act(state, Choose(state, GrandAction.Sign, route: HarbourRoute.Merchants));
        Act(state, Choose(state, GrandAction.Dispatch, Apple, route: HarbourRoute.Merchants), Locked);
        state.Minute += 6 * 1440;
        Assert.NotNull(Progress(state).Order);
        state.Minute += 8 * 60;
        Assert.Null(Progress(state).Order);
        state = RoundTrip(state);
        state.Slice = state.Slice! with { Harbour = new HarbourProgress(Completed: 1, Paid: 39,
            Charter: HarbourRoute.Merchants, Chartered: 40) };
        state = RoundTrip(Act(state, Choose(state, GrandAction.Sign)));
        Assert.Equal(6, Progress(state).Order!.Bonus);
        Assert.Equal(1, state.ProductCount(Player, Apple));
    }

    [Fact]
    public void OldLabelOutlivesTheBottleAndRecordsTheFarmBeforeItChanged()
    {
        var state = Farm("square");
        var batch = TinyFarmBrewing.Plan(state, Brew.Cider, JarCulture.House, CellarStyle.Classic);
        var origin = batch.Origin!;
        Assert.Equal(TinyFarmFestival.Ada, origin.Friend);
        Assert.Null(origin.Charter);
        var cider = new Vintage(Brew.Cider, batch, Drawn: 41, Sealed: 41, Producer: Player);
        state.Minute = 48 * 1440 + 720;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Cider, 1));
        state.Slice = state.Slice! with
        {
            Harbour = new HarbourProgress(Completed: 1, Paid: 39, Charter: HarbourRoute.Merchants, Chartered: 40),
            Brewery = new BreweryProgress(1, TinyFarmBrewing.Award(batch), [new BrewNote(batch, 41)]),
            Vault = new VaultProgress(1, 1, [new WineBottle(1, cider)])
        };
        state = new TinyFarmSession(state, definitions).Step(new WaitIntent(180)).State;
        state = Act(state, new FestivalIntent(49, FestivalActivity.Table, "ada"));
        Act(state, Choose(state, GrandAction.Toast, Cider, 1), Locked);
        state.Minute = 132 * 1440 + 720;
        Act(state, Choose(state, GrandAction.Toast, Cider, 1), Locked);
        state = new TinyFarmSession(state, definitions).Step(new WaitIntent(180)).State;
        state = Act(state, new FestivalIntent(133, FestivalActivity.Table, "ada"));
        int before = TinyFarmFriendships.Get(state, TinyFarmFestival.Ada).Points;
        state = RoundTrip(Act(state, Choose(state, GrandAction.Toast, Cider, 1)));
        var toast = Assert.Single(Progress(state).Album);
        Assert.Equal(origin, toast.Entry.Bottle!.First.Batch!.Origin);
        Assert.Equal(3, origin.Points);
        Assert.Equal(before + toast.Gain, TinyFarmFriendships.Get(state, toast.Guest!.Value).Points);
        Assert.Empty(TinyFarmVault.Progress(state).Bottles);
        Assert.Equal(0, state.ProductCount(Player, Cider));
        Assert.False(ValidOrigin(state, batch with { Origin = origin with { Charter = HarbourRoute.Merchants } }));
    }

    [Fact]
    public void SigningPreservesTheSelectedLotOnTheKeyboard()
    {
        var state = Farm("pier");
        var wine = new ProductId("pineapple-wine");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, wine, 2));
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

        Press(KeyboardKey.Tab);
        Assert.Equal(GrandPage.Letters, game.GrandTab);
        Press(KeyboardKey.ArrowRight);
        Assert.Equal(2, game.GrandSelection!.Sample.Lot);
        Press(KeyboardKey.Enter);
        Assert.Equal(2, game.GrandSelection!.Sample.Lot);
        Assert.Equal(2, game.State.ProductCount(Player, wine));
        Press(KeyboardKey.Enter);
        Assert.Equal(2, Progress(game.State).Order!.Cargo!.Sample.Lot);
        Assert.Equal(1, Assert.Single(TinyFarmVault.Progress(game.State).Bottles).Lot);
        RoundTrip(game.State);
    }

    [Fact]
    public void BothLabelsMustQualifyEvenIfOneHasSpentAYearInOak()
    {
        var state = Farm("square");
        var batch = TinyFarmBrewing.Plan(state, Brew.Grape, JarCulture.House, CellarStyle.Classic);
        var first = new Vintage(Brew.Grape, batch, Wood: Cask.Oak, Drawn: 43, Sealed: 155);
        var second = new Vintage(Brew.Grape, batch with { Filled = 148 }, Drawn: 155, Sealed: 155);
        var bottle = new WineBottle(1, first, second, 155);
        var blend = new GrandEntry(TinyFarmCircle.Sample(state, bottle.Product, bottle), bottle);
        Assert.False(Mature(blend, 161));
        Assert.True(Mature(blend, 225));
        var unmarked = new WineBottle(2, new Vintage(Brew.Grape));
        Assert.False(Mature(new GrandEntry(TinyFarmCircle.Sample(state, unmarked.Product, unmarked), unmarked), 225));
    }
}
