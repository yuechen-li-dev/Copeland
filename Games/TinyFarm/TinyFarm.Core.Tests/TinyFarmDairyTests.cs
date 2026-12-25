using InputMan.Core;
using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.DairyAction;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmDairyTests : TinyFarmTrialFarm
{
    private static DairyProgress Book(TinyFarmState state) => TinyFarmDairy.Progress(state);

    private static DairyIntent Order(TinyFarmState state, DairyAction action, int slot = 0,
        DairyRecipe recipe = DairyRecipe.Yogurt, DairyCulture culture = DairyCulture.Hearth, MilkOrigin? source = null)
    {
        return new DairyIntent(action, TinyFarmCommerce.Today(state), Book(state).Revision, slot, recipe, culture, source);
    }

    private TinyFarmState Cellar(int bottles)
    {
        var state = Farm("cellar");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmBarn.Milk, bottles));
        return state;
    }

    [Theory]
    [InlineData(DairyCulture.Hearth, DairyRecipe.Yogurt, 1, "yogurt")]
    [InlineData(DairyCulture.Hearth, DairyRecipe.Butter, 2, "butter")]
    [InlineData(DairyCulture.Brook, DairyRecipe.Yogurt, 2, "yogurt")]
    [InlineData(DairyCulture.Brook, DairyRecipe.Butter, 1, "butter")]
    [InlineData(DairyCulture.Brook, DairyRecipe.Curd, 2, "cheese")]
    public void PlainMilkCanBeSetAndCollectedExactlyOnce(DairyCulture culture, DairyRecipe recipe, int days, string id)
    {
        var state = Cellar(2);
        var order = Order(state, Set, 0, recipe, culture);
        state = RoundTrip(Act(state, order));
        Assert.Equal(2 - TinyFarmDairy.Bottles(recipe), state.ProductCount(Player, TinyFarmBarn.Milk));
        Act(state, order, IntentReason.DairyUnavailable);
        Act(state, Order(state, Collect), IntentReason.DairyUnavailable);
        state.Minute += 1440 * days;
        var take = Order(state, Collect);
        state = RoundTrip(Act(state, take));
        Act(state, take, IntentReason.DairyUnavailable);
        Assert.Equal(1, state.ProductCount(Player, new ProductId(id)));
        Assert.Equal(2, Book(state).Generation(culture));
        Assert.Equal(2, TinyFarmCultures.Experience(state));
        Assert.Null(Assert.Single(Book(state).Journal).Batch.Source);
    }

    [Fact]
    public void NoRemoteWorkNoPhantomMilkAndNoLossOnFullStack()
    {
        var away = Farm("residence");
        away.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmBarn.Milk, 2));
        Act(away, Order(away, Set), IntentReason.DairyUnavailable);
        var state = Cellar(1);
        Act(state, Order(state, Set, 2), IntentReason.DairyUnavailable);
        Act(state, Order(state, Set, recipe: DairyRecipe.Curd), IntentReason.DairyUnavailable);
        var fake = new MilkOrigin("Hazel", DairyKind.Cow, 36, "Hay", true);
        Act(state, Order(state, Set, source: fake), IntentReason.DairyUnavailable);
        state = Act(state, Order(state, Set));
        state.Minute += 1440;
        var stack = new InventoryStack(Player, TinyFarmDairy.Yogurt.Id, TinyFarmCrafting.StackLimit);
        state.MutableInventoryStacks.Add(stack);
        Act(state, Order(state, Collect), IntentReason.InventoryFull);
        Act(state, Order(state, Press), IntentReason.DairyUnavailable);
        Assert.Equal(1, Book(state).Generation(DairyCulture.Hearth));
        Assert.NotNull(Book(state).Left);
        state.MutableInventoryStacks.Remove(stack);
        state = RoundTrip(Act(state, Order(state, Collect)));
        Assert.Null(Book(state).Left);
    }

    [Fact]
    public void PressOccupiesOneNightAndTwoShelvesCanHoldDifferentVintages()
    {
        var state = Cellar(6);
        state = Act(state, Order(state, Set, 0, DairyRecipe.Curd));
        state = Act(state, Order(state, Set, 1, DairyRecipe.Curd));
        state.Minute += 2880;
        state = RoundTrip(Act(state, Order(state, Press)));
        Act(state, Order(state, Press, 1), IntentReason.DairyUnavailable);
        state.Minute += 1440;
        state = RoundTrip(Act(state, Order(state, Press, 1)));
        Assert.Equal(3, Book(state).Generation(DairyCulture.Hearth));
        state = Act(state, Order(state, Set, recipe: DairyRecipe.Curd));
        Assert.Equal(40, Book(state).Left!.Due);
        state.Minute += 1440;
        Act(state, Order(state, Press), IntentReason.DairyUnavailable);
        state = Act(state, Order(state, Collect));
        state.Minute += 5 * 1440;
        Act(state, Order(state, Cut, 1), IntentReason.DairyUnavailable);
        state = RoundTrip(Act(state, Order(state, Cut)));
        Assert.NotNull(Book(state).Lower);
        Assert.Equal(TinyFarmDairy.Young.Id, Book(state).Journal[0].Product);
    }

    [Theory]
    [InlineData(7, "young-wheel", 21)]
    [InlineData(27, "young-wheel", 21)]
    [InlineData(28, "aged-wheel", 38)]
    [InlineData(111, "aged-wheel", 38)]
    [InlineData(112, "reserve-wheel", 74)]
    public void AgeLocksOnCutAndNeverChangesInStorage(int age, string id, int price)
    {
        var state = Cellar(2);
        state = Act(state, Order(state, Set, recipe: DairyRecipe.Curd));
        state.Minute += 2880;
        state = Act(state, Order(state, Press));
        state.Minute += age * 1440;
        state = Act(state, Order(state, Cut));
        state.Minute += 112 * 1440;
        state = RoundTrip(state);
        var note = Assert.Single(Book(state).Journal);
        Assert.Equal(id, note.Product.Value);
        Assert.Equal(price, definitions.Item(note.Product).SellPrice);
        Assert.Equal(age, note.Batch.Age(note.Finished));
        Assert.Equal(1, state.ProductCount(Player, note.Product));
    }

    [Fact]
    public void PartialTransfersUsePlainMilkFirstAndNamedBottlesSurviveTheRoundTrip()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var state = game.State.DeepCopy();
        state.Minute = 12 * 1440 + TinyFarmCalendar.Dawn;
        var cow = new DairyAnimal(DairyKind.Cow, "Maple", 8, [], Growth: 4, MilkDay: 13, Since: state.Minute, MilkDiet: "Clover");
        state.Slice = state.Slice! with
        {
            Wagon = new WagonLedger(1, 8, 0, 8, 1),
            Pasture = new PastureProgress(2, Gate: 2, Coop: 2, Birds: [new Chicken("Pip", 2, 3, Laid: 1)]),
            Barn = new BarnProgress(8, 1, [cow with { Milked = 13, MilkDay = 0, MilkDiet = null, Bottles = 2 }])
        };
        var chest = TinyFarmIds.ShippingChest;
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            WorldPosition = new ScenePosition(7680, 6100),
            Facing = ActorFacing.Up
        };
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmBarn.Milk, 3));
        TinyFarmDairy.Bottle(state, cow, 2);
        state = Act(state, new OpenContainerIntent(chest));
        var transfer = new TransferContainerIntent(chest, true, 2, Product: TinyFarmBarn.Milk);
        state = Act(state, transfer);
        Assert.Equal(1, Assert.Single(TinyFarmDairy.Choices(state)).Count);
        Assert.Single(TinyFarmDairy.Stack(Book(state), chest, TinyFarmBarn.Milk));
        state = Act(state, transfer with { Deposit = false });
        state = RoundTrip(Act(state, new CloseContainerIntent(chest)));
        var choices = TinyFarmDairy.Choices(state);
        Assert.Equal(2, choices[0].Count);
        Assert.Equal("Clover", choices[0].Source!.Diet);
        Assert.Null(choices[1].Source);
    }

    [Fact]
    public void AShortJournalNeverErasesOlderFoodLabels()
    {
        var state = Cellar(13);
        for (int i = 0; i < 13; i++)
        {
            state = Act(state, Order(state, Set));
            state.Minute += 1440;
            state = Act(state, Order(state, Collect));
        }
        state = RoundTrip(state);
        Assert.Equal(13, Book(state).Labels.Count);
        Assert.Equal(12, Book(state).Journal.Count);
        Assert.Equal(2, Book(state).Journal.Last().Batch.Number);
        var book = Book(state);
        var label = book.Labels[0];
        state.Slice = state.Slice! with { Dairy = book with { Labels = [.. book.Labels, label] } };
        Assert.Throws<InvalidDataException>(() => TinyFarmDairy.Validate(state));
    }

    [Theory]
    [InlineData(4, 0)]
    [InlineData(5, 1)]
    [InlineData(9, 2)]
    [InlineData(10, 3)]
    public void TheWorktablesOpenTheirOwnStation(int column, int station)
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, Cellar(1)));
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Walk(new GridPosition(column, 5));
        var input = new InputManEngine(GameControls.CreateProfile());
        input.SetMaps(game.Contexts);
        input.Tick(new InputSnapshot(new Dictionary<ControlKey, bool>
        {
            [Controls.Key(KeyboardKey.E)] = true
        }, new Dictionary<ControlKey, float>()), 1, 0);
        game.Handle(input.CurrentFrame);
        Assert.Equal(CellarPage.Dairy, game.BookPage);
        Assert.Equal(station, game.DairyStation);
    }

    [Fact]
    public void ALabelRemembersTheDietAtProductionAndRichMilkPaysAtPickup()
    {
        var state = Cellar(3);
        var adult = new DairyAnimal(DairyKind.Cow, "Maple", 8, [], Growth: 4, Brushed: 34, Trust: 4,
            Since: state.Minute);
        var held = adult.Wake(35, new PastureMeal(PaddockSide.West, ForageCrop.Alfalfa));
        var cow = held.Wake(36, new PastureMeal());
        Assert.Equal("Alfalfa", cow.MilkDiet);
        Assert.True(cow.Rich);
        state.Slice = state.Slice! with
        {
            Wagon = new WagonLedger(1, 8, 0, 8, 1),
            Pasture = new PastureProgress(2, Gate: 2, Coop: 2, Birds: [new Chicken("Pip", 2, 3, Laid: 1)]),
            Barn = new BarnProgress(8, 1, [cow with
            {
                Milked = 36, MilkDay = 0, MilkDiet = null, Rich = false, Bottles = 2
            }], new GrazingProgress(8, new Paddock(ForageCrop.Alfalfa, 3), new Paddock(), Feeder: SiloMode.Auto))
        };
        TinyFarmDairy.Bottle(state, cow, 2);
        var milk = TinyFarmDairy.Choices(state)[0].Source!;
        state = Act(state, Order(state, Set, recipe: DairyRecipe.Curd, source: milk));
        Assert.Null(Assert.Single(TinyFarmDairy.Choices(state)).Source);
        state.Minute += 2880;
        state = RoundTrip(Act(state, Order(state, Collect)));
        var note = Assert.Single(Book(state).Journal);
        Assert.Equal(milk, note.Batch.Source);
        Assert.Equal(2, note.Bonus);

        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village,
            new TinyFarmAuthoredWorld(definitions, state));
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("cellar-exit");
        walk.Portal("residence-exit");
        state = game.State.DeepCopy();
        var chest = TinyFarmIds.ShippingChest;
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            WorldPosition = new ScenePosition(7680, 6100),
            Facing = ActorFacing.Up
        };
        state = Act(state, new OpenContainerIntent(chest));
        state = Act(state, new TransferContainerIntent(chest, true, 1, Product: note.Product));
        state = RoundTrip(Act(state, new CloseContainerIntent(chest)));
        Assert.Equal(chest, Assert.Single(Book(state).Labels).Owner);
        var row = TinyFarmInventory.Project(state, definitions, chest).Single(item => item.Product == note.Product);
        Assert.Equal(12, TinyFarmContainers.ShipmentValue(row, state, definitions));
        int coins = state.Actor(Player).Money;
        state.Minute = (state.Day - 1) * 1440 + 1319;
        state = Act(state, new WaitIntent(1));
        state = RoundTrip(Act(state, new WaitIntent(180)));
        Assert.Equal(coins + 12, state.Actor(Player).Money);
        Assert.Empty(Book(state).Labels);
        Assert.Equal(note, Assert.Single(Book(state).Journal));
    }

    [Fact]
    public void ReplayKeepsStarterAndWheelChoices()
    {
        var start = Cellar(6);
        start = Act(start, Order(start, Set, 0, DairyRecipe.Curd, DairyCulture.Brook));
        start = Act(start, Order(start, Set, 1, DairyRecipe.Butter, DairyCulture.Brook));
        start.Minute += 2880;
        var state = start;
        var records = new List<TinyFarmReplayRecord>();
        Record(Order(state, Press));
        Record(Order(state, Collect, 1));
        Record(Order(state, Set, 0, DairyRecipe.Curd, DairyCulture.Brook));
        var tape = TinyFarmSemanticReplay.Create(start, definitions.Identity, "village", records);
        var decoded = TinyFarmSemanticReplay.Deserialize(TinyFarmSemanticReplay.Serialize(tape));
        var result = TinyFarmSemanticReplay.Replay(decoded, definitions, "village");
        Assert.Equal(TinyFarmSemanticHash.Compute(state), result.FinalHash);

        void Record(GameIntent intent)
        {
            var envelope = new IntentEnvelope(Player, intent, state.Minute, records.Count, IntentSourceKind.Human);
            state = Act(state, intent);
            records.Add(new TinyFarmReplayRecord(records.Count, envelope, TinyFarmSemanticHash.Compute(state)));
        }
    }
}
