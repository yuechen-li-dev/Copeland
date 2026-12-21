using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmCommerce;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmTableTests
{
    private readonly TinyFarmDefinitions definitions = TinyFarmGrandContent.Load();
    private static readonly ActorId Player = TinyFarmIds.Player;
    private static readonly CropId Potato = TinyFarmExchange.Potato;
    private static readonly CropId Tomato = TinyFarmExchange.Tomato;
    private static readonly ProductId Fruit = new("tomato");

    [Theory]
    [InlineData("potato", TableAction.First, HouseRecipe.Chowder)]
    [InlineData("potato", TableAction.Second, HouseRecipe.Skillet)]
    [InlineData("tomato", TableAction.First, HouseRecipe.Simmer)]
    [InlineData("tomato", TableAction.Second, HouseRecipe.Fresh)]
    public void BramNeedsANightAndARealBatchBeforeHeCanSellTheChosenDish(
        string name, TableAction choice, HouseRecipe recipe)
    {
        var state = Visit();
        var crop = new CropId(name);
        var produce = new ProductId(name);
        var taste = new TableIntent(crop, TableAction.Taste, 17);
        var batch = new TableIntent(crop, choice, 18);
        Act(state, taste, IntentReason.MissingIngredient);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, produce, 3));
        state = RoundTrip(Act(state, taste));
        Assert.Equal(2, state.ProductCount(Player, produce));
        Assert.Equal(17, TinyFarmTable.Line(state, crop).Tasted);
        Act(state, batch with { Day = 17 }, IntentReason.TableUnavailable);
        Act(state, new OfferGiftIntent(TinyFarmFestival.Bram, produce), IntentReason.GiftAlreadyOffered);
        state.Minute += 1440;
        Act(state, taste, IntentReason.TableUnavailable);
        state = RoundTrip(Act(state, batch));
        Assert.Equal(0, state.ProductCount(Player, produce));
        Assert.Empty(TinyFarmTable.OnMenu(state));
        Assert.Equal(recipe, TinyFarmTable.Line(state, crop).Recipe);
        state.Minute += 1440;
        Act(state, batch with { Day = 19 }, IntentReason.TableUnavailable);
        var special = Assert.Single(TinyFarmTable.OnMenu(state));
        var offer = Assert.Single(Offers(state, definitions, TradePage.Tavern),
            row => row.Intent.Action == TradeAction.HouseMeal);
        Assert.Equal(special.Item, offer.Output);
        Assert.Equal(recipe, special.Recipe);
        state = Act(state, offer.Intent);
        Assert.Equal(1, state.ProductCount(Player, special.Item));
        Assert.Equal(40 - special.Price, state.Actor(Player).Money);
        Assert.True(TinyFarmFriendships.CanOffer(definitions, special.Item));
        Assert.True(TinyFarmTable.Meal(definitions, special.Item, crop));
        Assert.Equal(0, Act(state, new EatIntent(special.Item)).ProductCount(Player, special.Item));
    }

    [Fact]
    public void NellReturnsTheFruitUntilSheHasEatenTomatoFans()
    {
        var state = Visit("chapel");
        var nell = TinyFarmFestival.Nell;
        var fans = new ProductId("salted-fans");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Fruit, 1));
        state.MutableInventoryStacks.Add(new InventoryStack(Player, fans, 1));
        var offer = new OfferGiftIntent(nell, Fruit);
        state = Act(state, offer);
        Assert.Equal(1, state.ProductCount(Player, Fruit));
        Assert.Empty(TinyFarmTable.Guests(state, definitions, Tomato));
        state.Minute += 1440;
        state = RoundTrip(Act(state, new OfferGiftIntent(nell, fans)));
        Assert.Equal(GiftTaste.Loves, TinyFarmFriendships.Taste(state, definitions, nell, fans));
        Assert.Equal(GiftTaste.Likes, TinyFarmFriendships.Taste(state, definitions, nell, Fruit));
        Assert.Equal(nell, Assert.Single(TinyFarmTable.Guests(state, definitions, Tomato)));
        state.Minute += 1440;
        state = Act(state, offer);
        Assert.Equal(0, state.ProductCount(Player, Fruit));
        Assert.Single(TinyFarmTable.Guests(state, definitions, Tomato));
    }

    [Fact]
    public void AGuestCountsOncePerCropAndStockGoesOnSaleTheFollowingMorning()
    {
        var state = Visit("store");
        var stock = definitions.Crop(Potato).SeedItemId;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, stock, 1));
        state.Slice = state.Slice! with
        {
            Table = new TableHistory(new(10, HouseRecipe.Chowder, 11), new()),
            Friends =
            [
                new(TinyFarmFestival.Bram, 6, 0, 12, new("quay-chowder"), [new("potato"), new("quay-chowder")]),
                new(TinyFarmFestival.Ada, 6, 0, 13, new("ferry-stew"), [new("potato-cakes"), new("ferry-stew")])
            ]
        };
        var share = new TableIntent(Potato, TableAction.Share, 17);
        Act(state, share, IntentReason.TableUnavailable);
        Assert.Single(TinyFarmTable.Guests(state, definitions, Potato));
        Assert.Single(TinyFarmTable.Guests(state, definitions, Tomato));
        state.Slice = state.Slice with
        {
            Friends = [.. state.Slice.Friends!, new(TinyFarmFestival.Nell, 3, 0, 15,
                new("hill-dumplings"), [new("hill-dumplings")])]
        };
        state = RoundTrip(Act(state, share));
        Assert.Equal(0, state.ProductCount(Player, stock));
        Assert.DoesNotContain(Offers(state, definitions, TradePage.Shelves), row => row.Output == stock);
        state.Minute += 1440;
        var offer = Assert.Single(Offers(state, definitions, TradePage.Shelves), row => row.Output == stock);
        state = Act(state, offer.Intent);
        Assert.Equal(1, state.ProductCount(Player, stock));
        Assert.Equal(Adoption.Established, TinyFarmTable.Stage(state, definitions, Potato));
        Assert.Equal(Adoption.Understood, TinyFarmTable.Stage(state, definitions, Tomato));
        Assert.Contains("Quay Chowder", TinyFarmFestival.Season(state).Supper);
        var corrupt = state.Slice!.Table!;
        state.Slice = state.Slice with { Table = corrupt with { Potato = corrupt.Potato with { Recipe = HouseRecipe.Fresh } } };
        Assert.Throws<InvalidDataException>(() => TinyFarmTable.Validate(state, definitions));
    }

    [Fact]
    public void SimultaneousOrdersAreStaggeredAndAnAcceptedOrderKeepsItsOriginalDish()
    {
        var state = Visit();
        state.Slice = state.Slice! with
        {
            Table = new TableHistory(new(10, HouseRecipe.Skillet, 11, 12), new(14, HouseRecipe.Simmer, 15, 16))
        };
        Assert.Contains("Copper Crisps", Commission(state, definitions).Request);
        state.Minute += 1440;
        Assert.Contains("Slow Ribbons", Commission(state, definitions).Request);
        state.Slice = state.Slice with { Commerce = new CommerceProgress(AcceptedDay: 17) };
        Assert.Contains("Copper Crisps", Commission(state, definitions).Request);
    }

    private TinyFarmState Visit(string interior = "tavern")
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        game.Execute(new WaitIntent(interior == "tavern" ? 65 : 180));
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("village-lane");
        walk.Portal(interior + "-entrance");
        if (interior != "store")
        {
            var speaker = interior == "tavern" ? TinyFarmFestival.Bram : TinyFarmFestival.Nell;
            walk.Approach(game.State.ActorScene(speaker).WorldPosition);
        }
        var state = game.State.DeepCopy();
        state.Minute = 16 * 1440 + 540;
        var letter = new SeedShipment(TinyFarmIds.TurnipCrop, 1, 6, Tomato);
        state.Slice = state.Slice! with
        {
            Ferry = new FerryProgress(1, true, true, 1, 2, 3),
            Exchange = new ExchangeLedger([new(Potato, 6, 10, 2), new(Tomato, 9, 15, 2)], Letter: letter)
        };
        var player = state.Actor(Player);
        var known = player.Rpg!.Crafting!.KnownRecipes.ToList();
        foreach (var recipe in definitions.CookingRecipes.Where(row => row.Note is not null))
        {
            known.Add(new TinyFarmRecipeKnowledge(recipe.Id, "Kitchen"));
        }
        state.MutableActors[state.MutableActors.IndexOf(player)] = player with
        {
            Money = 40,
            Rpg = player.Rpg with { Crafting = new TinyFarmCraftingProgress(known), SpiritCurrent = 1 }
        };
        return state;
    }

    private TinyFarmState Act(TinyFarmState state, GameIntent action, IntentReason reason = IntentReason.None)
    {
        var envelope = new IntentEnvelope(Player, action, state.Minute, 0, IntentSourceKind.Human);
        var batch = new TinyFarmResolver(definitions).Resolve(state, [envelope]);
        var result = Assert.Single(batch.Results);
        Assert.Equal(reason, result.Reason);
        if (reason != IntentReason.None)
        {
            Assert.Equal(IntentResultStatus.Rejected, result.Status);
            Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(batch.State));
        }
        else
        {
            Assert.Equal(IntentResultStatus.Accepted, result.Status);
        }
        return batch.State;
    }

    private TinyFarmState RoundTrip(TinyFarmState state)
    {
        var bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        var loaded = TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(loaded));
        return loaded;
    }
}
