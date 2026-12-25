using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.WoolAction;
using static TinyFarm.Core.FibreKind;

namespace TinyFarm.Core.Tests;

public sealed partial class TinyFarmWoolTests
{
    private TinyFarmState RaisePig(int mornings)
    {
        var state = Green();
        state = Act(state, Order(state, Welcome, Pig));
        for (int i = 0; i < mornings; i++)
        {
            state = Act(state, Order(state, Tend, Pig));
            state = NextDay(state);
        }
        return state;
    }

    private TinyFarmState WalkToPatch(TinyFarmState state, RootSite site)
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("wood-path");
        walk.ApproachObject(SceneObjectKind.Landmark, "roots-" + site.ToString().ToLowerInvariant());
        Assert.Equal(site, TinyFarmWoodland.Nearby(game.State));
        return RoundTrip(game.State);
    }

    [Fact]
    public void BristlesGrowAtHomeAndBindingConsumesOnlyOneLabel()
    {
        var state = RaisePig(5);
        Act(state, Order(state, Feed, Pig, feed: WoolFeed.Hay), IntentReason.WoolUnavailable);
        Assert.Null(Book(state).Hunt);
        Assert.All(TinyFarmWoodland.Finds, item => Assert.Equal(0, state.ProductCount(Player, item.Id)));
        state = RoundTrip(Act(state, Order(state, Gather, Pig)));
        var bundle = Assert.Single(Book(state).Labels).Lot;
        Assert.Equal("Pipkin", bundle.Producer);
        Assert.Equal("bristle-fibre", bundle.Product.Value);
        Act(state, Order(state, Spin, Pig), IntentReason.WoolUnavailable);
        Act(state, Order(state, Dye, Pig), IntentReason.WoolUnavailable);
        Act(state, Order(state, Bind, Pig) with { Lot = 0 }, IntentReason.WoolUnavailable);
        state = RoundTrip(Act(state, Order(state, Bind, Pig)));
        Assert.True(Book(state).Brush);
        Assert.Empty(Book(state).Labels);
        state = NextDay(NextDay(state));
        state = Act(state, Order(state, Gather, Pig));
        Act(state, Order(state, Bind, Pig), IntentReason.WoolUnavailable);
        Assert.Equal(1, state.ProductCount(Player, bundle.Product));
        Assert.Null(Book(state).Hunt);
    }

    [Fact]
    public void OnlyAFedAdultCanTakeTheTrailBeforeDusk()
    {
        var state = RaisePig(2);
        Assert.False(TinyFarmOpeningRoutes.IsOpen(state, TinyFarmWoodland.Wood));
        state = NextDay(state);
        Assert.True(TinyFarmOpeningRoutes.IsOpen(state, TinyFarmWoodland.Wood));
        var hog = Book(state).Find(Pig)!;
        state = Act(state, new WaitIntent(120));
        Assert.Equal(WoolGoal.Shelter, Book(state).Find(Pig)!.Goal);
        state.Minute = 9 * 1440 + 18 * 60;
        Assert.False(TinyFarmOpeningRoutes.IsOpen(state, TinyFarmWoodland.Wood));
        state.Minute -= 60;
        state.Slice = state.Slice! with { Wool = Book(state) with { Animals = [hog with { Meal = null }] } };
        Assert.False(TinyFarmOpeningRoutes.IsOpen(state, TinyFarmWoodland.Wood));
    }

    [Fact]
    public void OneBlackTruffleRequiresAVisitAndLeavesBristleGrowthUntouched()
    {
        var state = RaisePig(4);
        var site = TinyFarmWoodland.Trail(11);
        var order = new DigIntent(site, 11, Book(state).Revision);
        Act(state, order, IntentReason.WrongLocation);
        state = WalkToPatch(state, site);
        var before = Book(state).Find(Pig);
        order = order with { Revision = Book(state).Revision };
        Act(state, order with { Site = (RootSite)(((int)site + 1) % 3) }, IntentReason.WrongLocation);
        Act(state, order with { Day = 10 }, IntentReason.WoolUnavailable);
        Act(state, order with { Revision = 0 }, IntentReason.WoolUnavailable);
        var start = state;
        state = Act(state, order);
        var tape = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village",
            [new TinyFarmReplayRecord(0, new IntentEnvelope(Player, order, start.Minute, 0, IntentSourceKind.Human),
                TinyFarmSemanticHash.Compute(state))]);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(tape));
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticReplay.Replay(decoded, definitions, "village").FinalHash);
        state = RoundTrip(state);
        Assert.Equal(before!.Coat, Book(state).Find(Pig)!.Coat);
        Assert.Equal(1, state.ProductCount(Player, new ProductId("black-truffle")));
        Assert.Equal(1, Book(state).Hunt!.Black);
        Assert.False(TinyFarmOpeningRoutes.IsOpen(state, TinyFarmWoodland.Wood));
        Act(state, order with { Revision = Book(state).Revision }, IntentReason.WoolUnavailable);
        Assert.True(TinyFarmOpeningRoutes.IsOpen(state, TinyFarmWool.Green));
    }

    [Fact]
    public void IvoryNeedsAFreshTrailBrushTrustAndTodaysCare()
    {
        var state = RaisePig(5);
        state = Act(state, Order(state, Gather, Pig));
        state = Act(state, Order(state, Bind, Pig));
        var book = Book(state);
        var sites = Enum.GetValues<RootSite>();
        Assert.DoesNotContain(sites, site => TinyFarmWoodland.FindAt(book, 12, site) == WoodlandFind.Ivory);
        state = Act(state, Order(state, Tend, Pig));
        book = Book(state);
        var site = Assert.Single(sites, s => TinyFarmWoodland.FindAt(book, 12, s) == WoodlandFind.Ivory);
        Assert.Equal(WoodlandFind.Chanterelle, TinyFarmWoodland.FindAt(book with { Brush = false }, 12, site));
        var shy = book.Find(Pig)! with { Trust = 4 };
        Assert.Equal(WoodlandFind.Chanterelle, TinyFarmWoodland.FindAt(book with { Animals = [shy] }, 12, site));
        Assert.False(TinyFarmWoodland.Bloom(11));
        Assert.False(TinyFarmWoodland.Bloom(13));
        Assert.True(TinyFarmWoodland.Bloom(89));

        state = WalkToPatch(state, site);
        var dig = new DigIntent(site, 12, Book(state).Revision);
        var ivory = new ProductId("ivory-truffle");
        var full = new InventoryStack(Player, ivory, 99);
        state.MutableInventoryStacks.Add(full);
        Act(state, dig, IntentReason.InventoryFull);
        state.MutableInventoryStacks.Remove(full);
        state = RoundTrip(Act(state, dig));
        Assert.Equal(1, state.ProductCount(Player, ivory));
        Assert.Equal(1, Book(state).Hunt!.Ivory);
        Assert.True(TinyFarmFriendships.CanOffer(definitions, ivory));
        Assert.Equal(GiftTaste.Loves, TinyFarmFriendships.Taste(TinyFarmFestival.Bram, ivory));
        state.Slice = state.Slice! with { Wool = Book(state) with { Brush = false } };
        Assert.Throws<InvalidDataException>(() => TinyFarmWool.Validate(state));
    }

    [Fact]
    public void AmaruIntroducesTheAlpacaAndHerFleeceUsesTheWheelAndBath()
    {
        var state = Green();
        Act(state, Order(state, Welcome, Alpaca), IntentReason.WoolUnavailable);
        state.Slice = state.Slice! with
        {
            Ferry = new FerryProgress(1, true, true, 1, 2, 3),
            Exchange = new ExchangeLedger([new AlmanacEntry(TinyFarmExchange.Potato, 6)])
        };
        state = RoundTrip(Act(state, Order(state, Welcome, Alpaca)));
        for (int i = 0; i < 8; i++)
        {
            state = NextDay(state);
            if (i == 4)
            {
                state = Act(state, new WaitIntent(240));
                Assert.Equal(WoolGoal.Ridge, Book(state).Find(Alpaca)!.Goal);
            }
        }
        Act(state, Order(state, Gather, Alpaca), IntentReason.WoolUnavailable);
        state = Act(state, Order(state, Tend, Alpaca));
        state = Act(state, Order(state, Gather, Alpaca));
        Assert.Equal(2, Book(state).Labels.Count);
        state = Act(state, Order(state, Spin, Alpaca));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId("radish"), 1));
        state = RoundTrip(Act(state, Order(state, Dye, Alpaca)));
        state = NextDay(state);
        state = RoundTrip(Act(state, Order(state, Lift, Alpaca)));
        Assert.Equal("Canela", Assert.Single(Book(state).Samples).Producer);
        Assert.Equal(1, state.ProductCount(Player, new ProductId("alpaca-rose")));
        Assert.Equal(1, state.ProductCount(Player, new ProductId("alpaca-fibre")));
    }
}
