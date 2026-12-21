using Xunit;
using static TinyFarm.Core.TinyFarmCircle;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmCircleTests : TinyFarmTrialFarm
{
    private static readonly ActorId Mara = TinyFarmIds.Mara;
    private static readonly ActorId Ada = TinyFarmFestival.Ada;
    private static readonly ActorId Bram = TinyFarmFestival.Bram;
    private static readonly ProductId Apple = new("apple-juice");
    private static readonly ProductId Grape = new("grape-juice");
    private const IntentReason Locked = IntentReason.CellarUnavailable;

    private static HostTastingIntent Invite(TinyFarmState state, ProductId product, int lot = 0) =>
        new(TinyFarmCommerce.Today(state), Progress(state).Revision, Mara, Ada, product, lot,
            TinyFarmVault.Progress(state).Revision);

    private static CookTogetherIntent Cook(TinyFarmState state, ActorId id) =>
        new(TinyFarmCommerce.Today(state), Progress(state).Revision, id);

    private static void Meet(TinyFarmState state, ActorId guest)
    {
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(guest) with { Actor = Player };
        int index = state.MutableActors.FindIndex(row => row.Id == Player);
        state.MutableActors[index] = state.Actor(Player) with { Location = state.Actor(guest).Location };
    }

    [Fact]
    public void OneServingTwoVerdictsAndAnAcquiredTasteAcrossDawns()
    {
        var state = Farm("tavern");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Apple, 14));
        var invite = Invite(state, Apple);
        Act(state, invite with { Right = Mara }, Locked);
        Act(state, invite with { Left = TinyFarmLane.Orchard.Resident }, Locked);
        Act(state, invite with { Product = Grape }, IntentReason.MissingIngredient);
        Act(Farm("residence"), invite, Locked);
        state.Minute += 12 * 60;
        Act(state, invite, Locked);
        state.Minute -= 12 * 60;
        for (int i = 0; i < 14; i++)
        {
            if (i > 0)
            {
                state.Minute += 1440;
            }
            state = Act(state, Invite(state, Apple));
            Act(state, Invite(state, Apple), Locked);
            var sitting = Progress(state).History[0];
            var expected = i switch
            {
                < 2 => GiftTaste.Dislikes,
                < 4 => GiftTaste.Accepts,
                _ => GiftTaste.Likes
            };
            Assert.Equal(expected, sitting.Left.Taste);
            Assert.Equal(GiftTaste.Loves, sitting.Right.Taste);
            Assert.Equal(i >= 2, sitting.Left.Familiar);
            Assert.Equal(13 - i, state.ProductCount(Player, Apple));
            Assert.Equal(i + 1, Days(Book(state, Mara), Apple));
        }
        state = RoundTrip(state);
        Assert.Equal(Pages, Progress(state).History.Count);
        Assert.Equal(GiftTaste.Accepts, Progress(state).History.Last().Left.Taste);
        Assert.Equal(TinyFarmFriendships.Maximum, TinyFarmFriendships.Get(state, Ada).Points);
        Assert.False(CanCook(Book(state, Mara)));
    }

    [Fact]
    public void AGiftCanCompleteAnIdeaButCannotTrainTwiceOnTheSameDay()
    {
        var state = Farm("tavern");
        Meet(state, Bram);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Grape, 2));
        var pear = new ProductId("pear-juice");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, pear, 1));
        var invitation = Invite(state, Grape) with { Left = Bram };
        state = Act(state, invitation);
        var gift = new OfferGiftIntent(Bram, Grape);
        state = RoundTrip(Act(state, gift));
        Act(state, gift, IntentReason.GiftAlreadyOffered);
        Assert.Equal(1, Days(Book(state, Bram), Grape));
        Assert.False(CanCook(Book(state, Bram)));
        state.Minute += 1440;
        state = RoundTrip(Act(state, gift with { Product = pear }));
        Assert.True(CanCook(Book(state, Bram)));
        Assert.Equal(pear, Book(state, Bram).Gift!.Sample.Product);
        Act(state, Cook(state, Bram), IntentReason.MissingIngredient);
        state.Minute += 1440;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 1));
        state = RoundTrip(Act(state, gift with { Product = TinyFarmIds.Turnip }));
        Assert.Equal(pear, Book(state, Bram).Gift!.Sample.Product);
        Assert.Equal(TinyFarmIds.Turnip, TinyFarmFriendships.Get(state, Bram).LastOffer);
    }

    [Fact]
    public void DeclinesKeepTheGiftAndTheMemoryButGrantNoPractice()
    {
        var state = Farm("tavern");
        Meet(state, Mara);
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Apple, 1));
        state = RoundTrip(Act(state, new OfferGiftIntent(Mara, Apple)));
        Assert.Equal(GiftTaste.Dislikes, Book(state, Mara).Gift!.Reaction);
        Assert.Equal(1, state.ProductCount(Player, Apple));
        Assert.Empty(Book(state, Mara).Tried);
    }

    [Fact]
    public void AlcoholFreeGuestsNeverCostABottleAndAChosenVintageLeavesExactlyOnce()
    {
        var state = Farm("tavern");
        var cider = TinyFarmBrewing.Recipes[(int)Brew.Cider].Drink.Id;
        state.MutableInventoryStacks.Add(new InventoryStack(Player, cider, 3));
        var bottles = TinyFarmVault.Progress(state).Bottles.ToArray();
        bottles[1] = bottles[1] with { Store = BottleStore.West };
        int index = state.MutableInventoryStacks.FindIndex(row => row.Product == cider);
        state.MutableInventoryStacks[index] = new InventoryStack(Player, cider, 2);
        state.Slice = state.Slice! with { Vault = new VaultProgress(1, 3, bottles) };
        state = RoundTrip(state);
        var serve = Invite(state, cider, 3);
        foreach (var guest in Partners.Where(row => row.Dry))
        {
            Act(state, serve with { Left = guest.Guest }, IntentReason.UnsuitableGift);
            var visit = state.DeepCopy();
            Meet(visit, guest.Guest);
            Act(visit, new OfferGiftIntent(guest.Guest, cider), IntentReason.UnsuitableGift);
        }
        Act(state, serve with { Lot = 2 }, IntentReason.MissingIngredient);
        Act(state, serve with { VaultRevision = 0 }, Locked);
        state = RoundTrip(Act(state, serve));
        Assert.Equal(3, Assert.Single(Progress(state).History).Sample.Lot);
        Assert.Equal(1, state.ProductCount(Player, cider));
        Assert.Equal(bottles.Take(2), TinyFarmVault.Progress(state).Bottles);
        Meet(state, Bram);
        state = RoundTrip(Act(state, new OfferGiftIntent(Bram, cider)));
        Assert.Equal(1, Book(state, Bram).Gift!.Sample.Lot);
        Assert.Equal(bottles[1], Assert.Single(TinyFarmVault.Progress(state).Bottles));
    }

    [Fact]
    public void EveryResidentCanCollaborateWithoutAlcoholAndTeachARepeatableMeal()
    {
        var town = Farm("square");
        town.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 2));
        town.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmCommerce.Flour, 1));
        town = Act(town, new RestoreCottageIntent(LaneProject.Market, 36));
        town = Act(town, new RestoreCottageIntent(LaneProject.Post, 36));
        for (int i = 0; i < 2; i++)
        {
            town.Minute = (35 + i) * 1440 + TinyFarmCalendar.Bedtime - 1;
            town = Act(town, new WaitIntent(1));
        }
        town.Minute += 180;
        var tavern = Farm("tavern");
        foreach (var person in new[] { Bram, Player })
        {
            town.MutableActorScenes[town.ActorSceneIndex(person)] = tavern.ActorScene(person);
            int index = town.MutableActors.FindIndex(row => row.Id == person);
            town.MutableActors[index] = town.Actor(person) with { Location = tavern.Actor(person).Location };
        }
        Assert.Null(Closed(town));
        foreach (var partner in Partners)
        {
            var state = town.DeepCopy();
            var id = partner.Guest;
            var other = id == Mara ? Ada : Mara;
            Act(state, Cook(state, id), Locked);
            foreach (var sample in new[] { Apple, Grape })
            {
                state.MutableInventoryStacks.Add(new InventoryStack(Player, sample, 1));
                var invite = Invite(state, sample) with { Left = id, Right = other };
                state = Act(state, invite);
                state.Minute += 1440;
            }
            Assert.True(CanCook(Book(state, id)));
            var recipe = Cook(state, id);
            Act(state, recipe, IntentReason.MissingIngredient);
            foreach (var input in partner.Ingredients)
            {
                state.MutableInventoryStacks.Add(new InventoryStack(Player, input.Product, 2));
            }
            var output = partner.Dish.Id;
            var full = state.DeepCopy();
            full.MutableInventoryStacks.Add(new InventoryStack(Player, output, TinyFarmCrafting.StackLimit));
            Act(full, recipe, IntentReason.InventoryFull);
            int points = TinyFarmFriendships.Get(state, id).Points;
            state = RoundTrip(Act(state, recipe));
            Act(state, recipe, Locked);
            Assert.Equal(points + 2, TinyFarmFriendships.Get(state, id).Points);
            Assert.Equal(1, state.ProductCount(Player, output));
            Assert.Equal(GiftTaste.Loves, TinyFarmFriendships.Taste(state, definitions, id, output));
            Assert.True(TinyFarmFriendships.CanOffer(state, definitions, output));
            Assert.True(partner.Dish.SellPrice > partner.Ingredients.Sum(row => definitions.Item(row.Product).SellPrice));
            state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
            {
                Scene = TinyFarmSceneIds.Residence,
                WorldPosition = ScenePosition.FromGrid(new GridPosition(5, 5))
            };
            state = Act(state, Cook(state, id));
            Assert.Equal(2, state.ProductCount(Player, output));
            Assert.Equal(points + 2, TinyFarmFriendships.Get(state, id).Points);
            var player = state.Actor(Player);
            state.MutableActors[state.MutableActors.IndexOf(player)] = player with
            {
                Rpg = player.Rpg! with { SpiritCurrent = 1 }
            };
            state = Act(state, new EatIntent(output));
            Assert.Equal(1, state.ProductCount(Player, output));
        }
    }

    [Fact]
    public void ImpossibleHistoryAndGuestRecordsCannotBeLoaded()
    {
        var state = Farm("tavern");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, Grape, 1));
        state = RoundTrip(Act(state, Invite(state, Grape)));
        var ledger = Progress(state);
        var party = ledger.History.Single();
        var guest = ledger.Guests[0];
        foreach (var invalid in new CircleProgress[]
        {
            ledger with { History = [party, party] },
            ledger with { History = [party with { Left = party.Right }] },
            ledger with { History = [party with { Sample = party.Sample with { Lot = 1 } }] },
            ledger with { Guests = [guest, guest] },
            ledger with { Guests = [guest with { Cooked = 36 }, ledger.Guests[1]] },
            ledger with { Guests = [guest with { Tried = [] }, ledger.Guests[1]] }
        })
        {
            state.Slice = state.Slice! with { Circle = invalid };
            Assert.Throws<InvalidDataException>(() => Validate(state));
        }
    }
}
