using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.KitchenTechnique;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmKitchenTests
{
    private readonly TinyFarmDefinitions definitions = TinyFarmFeastContent.Load();
    private static readonly ActorId Player = TinyFarmIds.Player;
    private static readonly SceneObjectId Stove = TinyFarmIds.HearthHouseKitchen;

    [Fact]
    public void MailOpensTheNotebookInTwoWavesAndUnlocksTheImport()
    {
        var state = AtStove();
        var complete = state.Slice!.Exchange!;
        state.Slice = state.Slice with { Exchange = null };
        Assert.Empty(TinyFarmKitchen.Pages(state, definitions));
        Assert.Equal(IntentReason.InvalidCraftInputs, Resolve(state, Trial(Oven, "potato")).Results[0].Reason);
        state.Slice = state.Slice with { Exchange = new ExchangeLedger([complete.Entries[0]]) };
        Assert.Equal(3, TinyFarmKitchen.Pages(state, definitions).Length);
        Assert.DoesNotContain(TinyFarmCommerce.Offers(state, definitions, TradePage.Shelves),
            row => row.Intent.Action == TradeAction.Pepper);
        state.Slice = state.Slice with { Exchange = complete };
        var pages = TinyFarmKitchen.Pages(state, definitions);
        Assert.Equal(Enumerable.Range(0, 9), pages.Select(recipe => recipe.Note!.Illustration));
        var pepper = Assert.Single(TinyFarmCommerce.Offers(state, definitions, TradePage.Shelves),
            row => row.Intent.Action == TradeAction.Pepper);
        Assert.Equal(-5, pepper.Coins);
        Assert.Equal(TinyFarmKitchen.Pepper, pepper.Output);
        Assert.False(TinyFarmCrafting.IsSupplied(definitions, TinyFarmKitchen.Pepper));
    }

    [Fact]
    public void WrongHeatKeepsTheHarvestAndGivesAnActionableHint()
    {
        var state = AtStove();
        Stock(state, "potato", 2);
        var attempt = Trial(Hearth, "potato");
        var failed = Resolve(state, attempt);
        Assert.Equal(IntentReason.ExperimentFailed, failed.Results[0].Reason);
        Assert.Equal(18, failed.State.Actor(Player).Rpg!.SpiritCurrent);
        Assert.Equal(2, Count(failed.State, "potato"));
        Assert.Contains("Oven", TinyFarmKitchen.Advice(state, definitions, Hearth, attempt.Inputs, null));
        Assert.False(Knows(failed.State, "ember-potato"));
        var success = Resolve(failed.State, attempt with { Technique = Oven });
        Assert.True(Knows(success.State, "ember-potato"));
        Assert.Equal(1, Count(success.State, "potato"));
        Assert.Equal(1, Count(success.State, "ember-potato"));
        Assert.Equal(13, success.State.Actor(Player).Rpg!.SpiritCurrent);
        var repeat = Resolve(Reload(success.State), new CookIntent(Stove, new CookingRecipeId("ember-potato")));
        Assert.Equal(10, repeat.State.Actor(Player).Rpg!.SpiritCurrent);
        Assert.Equal(2, Count(repeat.State, "ember-potato"));
        Assert.DoesNotContain(repeat.Results[0].Events, item => item.Kind == GameEventKind.RecipeLearned);
    }

    [Fact]
    public void ThreeTreasuresNeedsAllThreeVegetablesInAnyOrder()
    {
        var state = AtStove();
        state.Minute = 84 * 1440 + 600;
        var id = new CookingRecipeId("three-treasures");
        Stock(state, "potato");
        Stock(state, "eggplant");
        Assert.Equal(IntentReason.RecipeNotKnown, Resolve(state, new CookIntent(Stove, id)).Results[0].Reason);
        var two = Trial(Pan, "eggplant", "potato");
        var failed = Resolve(state, two);
        Assert.Equal(IntentReason.ExperimentFailed, failed.Results[0].Reason);
        Assert.Contains("bell pepper", TinyFarmKitchen.Advice(failed.State, definitions, Pan, two.Inputs, id));
        var three = Trial(Pan, "eggplant", "potato", "bell-pepper");
        var shortfall = Resolve(failed.State, three);
        Assert.Equal(IntentReason.MissingIngredient, shortfall.Results[0].Reason);
        Assert.Equal(18, shortfall.State.Actor(Player).Rpg!.SpiritCurrent);
        Stock(shortfall.State, "bell-pepper");
        var cooked = Resolve(shortfall.State, three);
        Assert.Equal(1, Count(cooked.State, "three-treasures"));
        Assert.True(Knows(cooked.State, "three-treasures"));
        foreach (var ingredient in three.Inputs)
        {
            Assert.Equal(0, cooked.State.ProductCount(Player, ingredient.Product));
        }
        var eaten = Resolve(cooked.State, new EatIntent(new ProductId("three-treasures")));
        Assert.Equal(0, Count(eaten.State, "three-treasures"));
        Assert.Equal(20, eaten.State.Actor(Player).Rpg!.SpiritCurrent);
    }

    [Fact]
    public void SauceIsAnIngredientAndTheOvenNeedsAnActualJar()
    {
        var state = AtStove();
        Stock(state, "tomato");
        Stock(state, "eggplant");
        var bake = Trial(Oven, "eggplant", "tomato-sauce");
        Assert.Equal(IntentReason.MissingIngredient, Resolve(state, bake).Results[0].Reason);
        var simmer = Resolve(state, Trial(Hearth, "tomato"));
        Assert.Equal(1, Count(simmer.State, "tomato-sauce"));
        Assert.Equal(IntentReason.MissingIngredient,
            Resolve(simmer.State, new EatIntent(TinyFarmKitchen.Sauce)).Results[0].Reason);
        var baked = Resolve(Reload(simmer.State), bake);
        Assert.Equal(0, Count(baked.State, "tomato-sauce"));
        Assert.Equal(1, Count(baked.State, "garden-bake"));
        Assert.True(Knows(baked.State, "tomato-sauce"));
        Assert.True(Knows(baked.State, "garden-bake"));
    }

    [Fact]
    public void InvalidTechniqueAndFullStacksSpendNothing()
    {
        var state = AtStove();
        Stock(state, "potato");
        Stock(state, "ember-potato", TinyFarmCrafting.StackLimit);
        var attempt = Trial(Oven, "potato");
        var invalid = Resolve(state, attempt with { Technique = (KitchenTechnique)125 });
        Assert.Equal(IntentReason.InvalidCraftInputs, invalid.Results[0].Reason);
        var full = Resolve(state, attempt);
        Assert.Equal(IntentReason.InventoryFull, full.Results[0].Reason);
        Assert.Equal(TinyFarmSemanticHash.Compute(state), TinyFarmSemanticHash.Compute(full.State));
        Assert.False(Knows(full.State, "ember-potato"));
    }

    [Fact]
    public void EveryDiscoveryHasOneMethodAndReplaysDeterministically()
    {
        var start = AtStove();
        foreach (var page in TinyFarmKitchen.Pages(start, definitions))
        {
            var quote = TinyFarmCrafting.Quote(start, definitions, Player, page.Inputs, page.Note!.Technique);
            Assert.Equal(page.Id, quote.Recipe?.Id);
            Assert.InRange(quote.SpiritCost, 3, 12);
            foreach (var other in Enum.GetValues<KitchenTechnique>().Where(method => method != page.Note.Technique))
            {
                Assert.Null(TinyFarmCrafting.Quote(start, definitions, Player, page.Inputs, other).Recipe);
            }
        }
        Stock(start, "potato");
        var state = start;
        var records = new List<TinyFarmReplayRecord>();
        foreach (var trial in new[] { Trial(Board, "potato"), Trial(Oven, "potato") })
        {
            var envelope = new IntentEnvelope(Player, trial, state.Minute, records.Count, IntentSourceKind.Human);
            state = new TinyFarmResolver(definitions).Resolve(state, [envelope]).State;
            records.Add(new TinyFarmReplayRecord(records.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        var replay = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village", records);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);
    }

    private static TinyFarmState AtStove()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("residence-entrance");
        walk.ApproachObject(SceneObjectKind.CookingStation);
        var state = game.State.DeepCopy();
        state.Minute = 8 * 1440 + 600;
        var letter = new SeedShipment(TinyFarmIds.TurnipCrop, 1, 6, TinyFarmExchange.Tomato);
        state.Slice = state.Slice! with
        {
            Ferry = new FerryProgress(1, true, true, 1, 2, 3),
            Exchange = new ExchangeLedger([new(TinyFarmExchange.Potato, 6), new(TinyFarmExchange.Tomato, 9)],
                Letter: letter)
        };
        return state;
    }

    private static CraftIntent Trial(KitchenTechnique method, params string[] items) =>
        new(Stove, items.Select(id => new CookingRecipeInput(new ProductId(id), 1)).ToArray(), Technique: method);

    private static bool Knows(TinyFarmState state, string id) =>
        state.Actor(Player).Rpg!.Crafting!.Knows(new CookingRecipeId(id));

    private static int Count(TinyFarmState state, string item) => state.ProductCount(Player, new ProductId(item));

    private static void Stock(TinyFarmState state, string item, int count = 1) =>
        state.MutableInventoryStacks.Add(new InventoryStack(Player, new ProductId(item), count));

    private ResolutionBatchResult Resolve(TinyFarmState state, GameIntent intent) =>
        new TinyFarmResolver(definitions).Resolve(state,
            [new IntentEnvelope(Player, intent, state.Minute, 0, IntentSourceKind.Human)]);

    private TinyFarmState Reload(TinyFarmState state)
    {
        var bytes = TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions);
        return TinyFarmChunkedSaveCodec.Read(bytes, definitions).State;
    }
}
