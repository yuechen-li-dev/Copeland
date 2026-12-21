using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmFriendshipTests
{
    private readonly TinyFarmDefinitions definitions = TinyFarmVillageLife.Load();
    private static readonly ActorId Player = TinyFarmIds.Player;

    [Fact]
    public void ADeclinedTurnipCanGoToTheCookAndBothRemember()
    {
        var state = TinyFarmVillageLife.Start(definitions);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 1));
        var ada = TinyFarmVillageLife.Ada;
        var bram = TinyFarmVillageLife.Bram;
        var offer = new OfferGiftIntent(ada, TinyFarmIds.Turnip);
        Act(state, offer, IntentReason.TargetAbsent);
        Act(state, new OfferGiftIntent(TinyFarmIds.ShippingChest, TinyFarmIds.Turnip), IntentReason.TargetAbsent);
        Meet(state, ada);
        Act(state, new OfferGiftIntent(ada, TinyFarmIds.TurnipSeed), IntentReason.UnsuitableGift);
        Act(state, new OfferGiftIntent(ada, TinyFarmIds.SauteedHenOfTheWoods), IntentReason.UnsuitableGift);
        Act(state, new OfferGiftIntent(ada, new ProductId("carrot")), IntentReason.MissingIngredient);
        state = Act(state, offer);
        Assert.Equal(1, state.ProductCount(Player, TinyFarmIds.Turnip));
        Act(state, offer, IntentReason.GiftAlreadyOffered);

        Meet(state, bram);
        state = RoundTrip(Act(state, new OfferGiftIntent(bram, TinyFarmIds.Turnip)));
        Assert.Equal(0, state.ProductCount(Player, TinyFarmIds.Turnip));
        Assert.Equal(0, TinyFarmFriendships.Get(state, ada).Points);
        Assert.Equal(5, TinyFarmFriendships.Get(state, bram).Points);
        foreach (var id in new[] { ada, bram })
        {
            var bond = TinyFarmFriendships.Get(state, id);
            Assert.Equal(TinyFarmIds.Turnip, bond.LastOffer);
            Assert.Equal(TinyFarmIds.Turnip, Assert.Single(bond.Discoveries));
            Assert.Equal(1, bond.OfferDay);
        }
        Act(state, new OfferGiftIntent(bram, TinyFarmIds.Turnip), IntentReason.GiftAlreadyOffered);
        state.Minute += 1440;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 1));
        state = Act(state, new OfferGiftIntent(bram, TinyFarmIds.Turnip));
        Assert.Equal(10, TinyFarmFriendships.Get(state, bram).Points);
        Assert.Single(TinyFarmFriendships.Get(state, bram).Discoveries);
    }

    [Fact]
    public void AllSixStoriesHaveTwoPermanentEndingsAndASharedMemory()
    {
        Assert.Equal(6, TinyFarmStories.Original.Select(row => row.Speaker).Distinct().Count());
        Assert.Equal(6, TinyFarmStories.Original.Select(row => row.Confidant).Distinct().Count());
        foreach (var story in TinyFarmStories.Original)
        {
            var state = TinyFarmVillageLife.Start(definitions);
            Meet(state, story.Speaker);
            var talk = new TalkIntent(story.Speaker);
            for (int day = 1; day <= 4; day++)
            {
                state.Minute = (day - 1) * 1440 + 480;
                state = Act(state, talk);
                state = Act(state, talk);
                Assert.Equal(2 * day, TinyFarmFriendships.Get(state, story.Speaker).Points);
                if (day < 4)
                {
                    Act(state, new ShareMemoryIntent(story.Speaker, MemoryChoice.First), IntentReason.MemoryUnavailable);
                }
            }
            Act(state, new ShareMemoryIntent(story.Speaker, MemoryChoice.None), IntentReason.MemoryUnavailable);
            foreach (var answer in new[] { MemoryChoice.First, MemoryChoice.Second })
            {
                var choice = new ShareMemoryIntent(story.Speaker, answer);
                var saved = RoundTrip(Act(state, choice));
                var bond = TinyFarmFriendships.Get(saved, story.Speaker);
                Assert.Equal(10, bond.Points);
                Assert.Equal(answer, bond.Choice);
                Assert.Null(TinyFarmStories.Echo(saved, story.Confidant));
                saved.Minute += 1440;
                Assert.Equal(story.Ending(answer).Echo, TinyFarmStories.Echo(saved, story.Confidant));
                Act(saved, choice, IntentReason.MemoryUnavailable);
            }
        }
    }

    [Fact]
    public void FarmAndKitchenEachOfferFavouritesAndEveryVillagerHasARefusal()
    {
        foreach (var story in TinyFarmStories.Original)
        {
            GiftTaste Taste(ProductId item) => TinyFarmFriendships.Taste(story.Speaker, item);
            Assert.Contains(definitions.Crops, crop => Taste(crop.HarvestItemId) == GiftTaste.Loves);
            var dishes = definitions.CookingRecipes.Select(recipe => recipe.OutputProduct)
                .Concat(definitions.CookingRecipes.SelectMany(recipe => recipe.Crafting?.Modifiers ?? [])
                    .Select(modifier => modifier.Output));
            Assert.Contains(dishes, dish => TinyFarmFriendships.CanOffer(definitions, dish) && Taste(dish) == GiftTaste.Loves);
            Assert.Contains(definitions.Items, item => Taste(item.Id) == GiftTaste.Dislikes);
        }
    }

    [Fact]
    public void NellLovesTheSaltedRecipeVariant()
    {
        var state = TinyFarmVillageLife.Start(definitions);
        var nell = TinyFarmVillageLife.Nell;
        Meet(state, nell);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.SaltedTurnipSoup, 1));
        var after = RoundTrip(Act(state, new OfferGiftIntent(nell, TinyFarmIds.SaltedTurnipSoup)));
        Assert.Equal(0, after.ProductCount(Player, TinyFarmIds.SaltedTurnipSoup));
        Assert.Equal(5, TinyFarmFriendships.Get(after, nell).Points);
    }

    [Fact]
    public void FriendlyVisitsAndGiftsReplayFromAnOlderBlankJournal()
    {
        var initial = RoundTrip(TinyFarmVillageLife.Start(definitions));
        Assert.Null(initial.Slice!.Friends);
        var id = TinyFarmIds.Mara;
        Meet(initial, id);
        initial.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 1));
        initial.Minute += 1440;
        initial = Act(initial, new TalkIntent(id));
        initial.Minute += 1440;
        var state = initial;
        var tape = new List<TinyFarmReplayRecord>();
        GameIntent[] actions = [new TalkIntent(id), new OfferGiftIntent(id, TinyFarmIds.Turnip),
            new ShareMemoryIntent(id, MemoryChoice.Second)];
        foreach (var action in actions)
        {
            var envelope = new IntentEnvelope(Player, action, state.Minute, tape.Count, IntentSourceKind.Human);
            state = Act(state, action);
            tape.Add(new TinyFarmReplayRecord(tape.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
        var replay = TinyFarmSemanticReplay.Create(initial, definitions.Identity, "village", tape);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(replay));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);
    }

    [Fact]
    public void InvalidMemoriesAreRejectedAndTalkStopsAtTheCap()
    {
        var state = TinyFarmVillageLife.Start(definitions);
        var id = TinyFarmIds.Mara;
        Meet(state, id);
        for (int day = 1; day <= 14; day++)
        {
            state = Act(state, new TalkIntent(id));
            state.Minute += 1440;
        }
        var bond = TinyFarmFriendships.Get(state, id);
        Assert.Equal(TinyFarmFriendships.Maximum, bond.Points);
        foreach (var invalid in new[] { bond with { Points = -1 }, bond with { Choice = MemoryChoice.Second },
            bond with { TalkDay = state.Day + 1 }, bond with { Villager = Player } })
        {
            state.Slice = state.Slice! with { Friends = [invalid] };
            Assert.Throws<InvalidDataException>(() => TinyFarmChunkedSaveCodec.Write(new TinyFarmSession(state, definitions), definitions));
        }
    }

    private static void Meet(TinyFarmState state, ActorId id)
    {
        var person = state.ActorScene(id);
        int index = state.MutableActorScenes.FindIndex(row => row.Actor == Player);
        state.MutableActorScenes[index] = person with { Actor = Player };
        int player = state.MutableActors.FindIndex(row => row.Id == Player);
        state.MutableActors[player] = state.Actor(Player) with { Location = state.Actor(id).Location };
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
