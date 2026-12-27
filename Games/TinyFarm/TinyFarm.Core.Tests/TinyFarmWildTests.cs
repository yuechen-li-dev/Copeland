using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmWildTests(Xunit.Abstractions.ITestOutputHelper output) : TinyFarmTrialFarm
{
    private static TinyFarmGame AtRiver()
    {
        var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.TalkToMara();
        walk.FinishDialogue();
        walk.ClearOldBurrow();
        walk.TalkToMara();
        walk.FinishDialogue();
        walk.PlantForTomorrow();
        walk.GoToRiverside();
        return game;
    }

    [Fact]
    public void GatherSpringOpeningOnFootAndReturnForSupper()
    {
        using var game = AtRiver();
        var patches = TinyFarmWild.Patches;
        Assert.Equal(12, patches.Select(p => p.Item.Id).Distinct().Count());
        Assert.Equal(21, patches.Sum(p => TinyFarmMarket.NextPrice(game.State, p.Item)));
        var gathered = new List<WildPatch>();

        void GatherHere()
        {
            var local = patches.Where(p => p.Node.Scene == game.State.CurrentScene).ToList();
            Assert.Equal(4, local.Count);
            foreach (var patch in local)
            {
                Assert.True(TinyFarmFriendships.CanOffer(definitions, patch.Item.Id));
                Assert.Equal(GiftTaste.Likes, TinyFarmFriendships.Taste(game.State, definitions, patch.Favourite, patch.Item.Id));
                if (patch.Item.Id.Value is "porcini" or "morel" or "blackberry" or "hazelnut")
                {
                    Act(game.State, new GatherIntent(patch.Node.Id), IntentReason.AlreadyDepleted);
                    continue;
                }
                new TinyFarmWalkthrough(game).Approach(patch.Node.Position);
                var result = game.Execute(new InteractIntent()).Results[0];
                Assert.Contains(result.Events, e => e.Kind == GameEventKind.ForageGathered && e.Product == patch.Item.Id);
                Assert.Equal(1, game.State.ProductCount(Player, patch.Item.Id));
                gathered.Add(patch);
                Act(game.State, new GatherIntent(patch.Node.Id), IntentReason.AlreadyDepleted);
            }
        }

        GatherHere();
        new TinyFarmWalkthrough(game).Portal("bramble-path");
        Assert.Equal(TinyFarmWild.Glade, RoundTrip(game.State).CurrentScene);
        GatherHere();
        new TinyFarmWalkthrough(game).Portal("oak-trail");
        Assert.True(TinyFarmWild.OnFoot(game.State));
        Assert.False(TinyFarmOpeningRoutes.IsOpen(game.State, TinyFarmWool.Green));
        GatherHere();
        var loaded = RoundTrip(game.State);
        Assert.True(TinyFarmWild.OnFoot(loaded));
        Assert.All(patches, p => Assert.Equal(ForageNodeAvailability.Depleted, loaded.ForageNode(p.Node.Id).Availability));
        Assert.Null(loaded.Slice!.Wool);
        new TinyFarmWalkthrough(game).ApproachObject(SceneObjectKind.Landmark, "roots-oak");
        Act(game.State, new DigIntent(RootSite.Oak, 1, 0), IntentReason.WrongLocation);

        var walk = new TinyFarmWalkthrough(game);
        walk.ApproachObject(SceneObjectKind.Portal, "wood-exit");
        Assert.Equal("E  Return to Bramble Glade", new TinyFarm.Native.TinyFarmNativeUi(game).InteractionPrompt());
        walk.Portal("wood-exit");
        Assert.Equal(TinyFarmWild.Glade, game.State.CurrentScene);
        Assert.False(TinyFarmWild.OnFoot(game.State));
        walk.Portal("glade-exit");
        walk.GatherAndReturnHome();
        walk.CookAtHome();
        Assert.True(TinyFarmSupper.IsReady(RoundTrip(game.State)));
        var inventory = TinyFarmInventory.Project(game.State, definitions);
        Assert.Equal(8, gathered.Count);
        foreach (var patch in gathered)
        {
            var row = Assert.Single(inventory, row => row.Product == patch.Item.Id);
            Assert.Contains("Unidentified", row.Description);
            Assert.False(TinyFarmFriendships.CanOffer(game.State, definitions, patch.Item.Id));
            Assert.Equal(patch.Item.SellPrice, TinyFarmContainers.SaleValue(row, game.State, definitions));
        }

        var chest = TinyFarmIds.ShippingChest;
        walk.Approach(game.State.ActorScene(chest).WorldPosition);
        var packed = Act(game.State, new OpenContainerIntent(chest));
        // The starter seed packets also use chest space. Trade a packet back into
        // the newly freed pocket each time the chest reaches its limit.
        foreach (var patch in gathered)
        {
            var deposit = new TransferContainerIntent(chest, true, Product: patch.Item.Id);
            var stored = packed.InventoryStacks.Where(stack => stack.Actor == chest).ToArray();
            if (stored.Length == TinyFarmCrafting.Slots(packed))
            {
                Act(packed, deposit, IntentReason.InventoryFull);
                var seed = stored.First(row => definitions.Crops.Any(crop => crop.SeedItemId == row.Product));
                packed = Act(packed, new TransferContainerIntent(chest, false, seed.Count, Product: seed.Product));
            }
            packed = Act(packed, deposit);
        }
        var closed = Act(packed, new CloseContainerIntent(chest));
        int coins = closed.Actor(Player).Money;
        var paid = RoundTrip(Act(closed, new WaitIntent(60)));
        Assert.Equal(coins + 11, paid.Actor(Player).Money);
        Assert.All(patches, p => Assert.Equal(0, paid.ProductCount(chest, p.Item.Id)));

        loaded.Minute = TinyFarmCalendar.Bedtime - 1;
        var next = RoundTrip(Act(loaded, new WaitIntent(1)));
        Assert.Equal(TinyFarmSceneIds.Residence, next.CurrentScene);
        Assert.False(TinyFarmWild.OnFoot(next));
        Assert.Equal(9, patches.Count(p => next.ForageNode(p.Node.Id).Availability == ForageNodeAvailability.Available));
        Assert.All(gathered, p => Assert.Equal(2, next.ForageNode(p.Node.Id).Pressure));
    }

    private static WildPatch Find(string id) => TinyFarmWild.Patches.Single(p => p.Item.Id.Value == id);

    [Fact]
    public void WeatherWindowsReflectShadeSummerHeatAndWinterThaw()
    {
        WildStage Stage(string id, int day) => WildGrowth.At(Find(id), day, 0).Stage;
        Assert.Equal(WildStage.Dry, Stage("morel", 1));
        Assert.Equal(WildStage.Ready, Stage("morel", 2));
        Assert.Equal(WildStage.Flush, Stage("morel", 3));
        Assert.Equal(WildStage.Dry, Stage("morel", 4));
        Assert.Equal(WildStage.Dormant, Stage("morel", 29));
        Assert.Equal(WildStage.Dry, Stage("wild-strawberry", 29));
        Assert.Equal(WildStage.Hot, Stage("sorrel", 29));
        Assert.Equal(WildStage.Ready, Stage("watercress", 29));
        Assert.Equal(WildStage.Ready, Stage("sorrel", 33));
        Assert.Equal(WildStage.Flush, Stage("wild-strawberry", 34));
        Assert.Equal(WildStage.Dry, Stage("wild-strawberry", 35));
        Assert.Equal(WildStage.Flush, Stage("porcini", 61));
        Assert.Equal(WildStage.Ready, Stage("porcini", 62));
        Assert.Equal(WildStage.Dry, Stage("porcini", 63));
        Assert.Equal(WildStage.Frozen, Stage("hazelnut", 88));
        Assert.Equal(WildStage.Flush, Stage("hazelnut", 89));
        Assert.Equal(WildStage.Dormant, Stage("hazelnut", 113));
        Assert.Equal(WildStage.Ready, Stage("fiddlehead", 113));
    }

    [Fact]
    public void BackToBackPicksRestLocallyAndDoubleHarvestNeedsTwoSpaces()
    {
        using var game = AtRiver();
        var fern = Find("fiddlehead");
        var cress = Find("watercress");
        new TinyFarmWalkthrough(game).Approach(fern.Node.Position);
        var pick = new GatherIntent(fern.Node.Id);
        var first = Act(game.State, pick);
        var rain = NextMorning(first);
        Visit(rain, fern);
        var cut = RoundTrip(Act(rain, pick));
        Assert.Equal(5, cut.ForageNode(fern.Node.Id).Pressure);
        var after = RoundTrip(NextMorning(cut));
        Visit(after, fern);
        Act(after, pick, IntentReason.AlreadyDepleted);
        Assert.Equal(WildStage.Resting, WildGrowth.Observe(after, fern).Stage);
        Assert.Equal(WildStage.Flush, WildGrowth.Observe(after, cress).Stage);
        Visit(after, cress);
        var nearFull = new InventoryStack(Player, cress.Item.Id, TinyFarmCrafting.StackLimit - 1);
        after.MutableInventoryStacks.Add(nearFull);
        Act(after, new GatherIntent(cress.Node.Id), IntentReason.InventoryFull);
        after.MutableInventoryStacks.Remove(nearFull);
        var picked = Act(after, new GatherIntent(cress.Node.Id));
        Assert.Equal(2, picked.ProductCount(Player, cress.Item.Id));
        var next = NextMorning(picked);
        Assert.Equal(WildStage.Resting, WildGrowth.Observe(next, fern).Stage);
        var recovered = NextMorning(next);
        Assert.Equal(WildStage.Ready, WildGrowth.Observe(recovered, fern).Stage);
        var rested = NextMorning(NextMorning(recovered));
        Assert.Equal(WildStage.Flush, WildGrowth.Observe(rested, fern).Stage);
        Assert.Equal(0, rested.ForageNode(fern.Node.Id).Pressure);
    }

    // Skip travel in the balance trials. Each harvest still goes through the real
    // spatial check, inventory transfer and pressure update. Rest beside the bed.
    private static void Visit(TinyFarmState state, WildPatch patch)
    {
        int index = state.ActorSceneIndex(Player);
        int actor = state.MutableActors.FindIndex(row => row.Id == Player);
        state.MutableActors[actor] = state.Actor(Player) with { Location = TinyFarmScenes.LocationForScene(patch.Node.Scene) };
        var plant = patch.Node.Position;
        state.MutableActorScenes[index] = state.ActorScene(Player) with
        {
            Scene = patch.Node.Scene,
            WorldPosition = new ScenePosition(plant.XUnits, plant.YUnits + ScenePosition.UnitsPerTile),
            Facing = ActorFacing.Up
        };
    }

    private TinyFarmState NextMorning(TinyFarmState state)
    {
        state.Minute = (state.Day - 1) * 1440 + TinyFarmCalendar.Bedtime - 1;
        return Act(state, new WaitIntent(1));
    }

    [Fact]
    public void AYearOfPickingVersusLeavingThinPatches()
    {
        using var game = AtRiver();
        var walk = new TinyFarmWalkthrough(game);
        walk.GatherAndReturnHome();
        walk.Portal("residence-entrance");
        walk.ApproachObject(SceneObjectKind.Bed, "player-bed");
        var start = game.State.DeepCopy();
        (int Picks, int Items, int Coins) Season(ref TinyFarmState state, bool restThin, bool readJournal)
        {
            int picks = 0;
            int items = 0;
            int coins = 0;
            for (int i = 0; i < TinyFarmCalendar.SeasonLength; i++)
            {
                var bed = state.ActorScene(Player);
                foreach (var patch in TinyFarmWild.Patches)
                {
                    var growth = WildGrowth.Observe(state, patch);
                    Assert.Equal(growth.Availability, state.ForageNode(patch.Node.Id).Availability);
                    bool wait = readJournal ? growth.DoublesTomorrow(patch, state.Day)
                        : TinyFarmCalendar.Rains(state.Day) && growth.Stage != WildStage.Flush;
                    if (growth.Yield == 0 || restThin && (growth.Pressure > 0 || wait))
                    {
                        continue;
                    }
                    Visit(state, patch);
                    state = Act(state, new GatherIntent(patch.Node.Id));
                    int count = state.ProductCount(Player, patch.Item.Id);
                    Assert.Equal(growth.Yield, count);
                    picks++;
                    items += count;
                    coins += count * patch.Item.SellPrice;
                    state.MutableInventoryStacks.RemoveAll(stack => stack.Actor == Player && stack.Product == patch.Item.Id);
                }
                state.MutableActorScenes[state.ActorSceneIndex(Player)] = bed;
                int actor = state.MutableActors.FindIndex(row => row.Id == Player);
                state.MutableActors[actor] = state.Actor(Player) with { Location = TinyFarmIds.Farmhouse };
                state = Act(state, new SleepIntent());
            }
            return (picks, items, coins);
        }
        var daily = start.DeepCopy();
        var gentle = start.DeepCopy();
        var informed = start.DeepCopy();
        foreach (var season in Enum.GetValues<FarmSeason>())
        {
            var all = Season(ref daily, restThin: false, readJournal: false);
            var rested = Season(ref gentle, restThin: true, readJournal: false);
            var guided = Season(ref informed, restThin: true, readJournal: true);
            output.WriteLine($"{season} picks/items/coins   daily {all}   selective {rested}   journal {guided}");
            Assert.True(rested.Picks < all.Picks);
            Assert.True(rested.Items * all.Picks > all.Items * rested.Picks);
            if (season == FarmSeason.Summer)
            {
                Assert.True(guided.Coins > rested.Coins);
            }
            daily = RoundTrip(daily);
            gentle = RoundTrip(gentle);
            informed = RoundTrip(informed);
        }
        for (int i = 0; i < WildGrowth.MaxPressure; i++)
        {
            daily = Act(daily, new SleepIntent());
            gentle = Act(gentle, new SleepIntent());
            informed = Act(informed, new SleepIntent());
        }
        Assert.Equal(daily.ForageNodes.ToArray(), gentle.ForageNodes.ToArray());
        Assert.Equal(daily.ForageNodes.ToArray(), informed.ForageNodes.ToArray());
    }

    [Fact]
    public void AStoredSketchSurvivesSaleAndUnknownBerriesStayOutOfMeals()
    {
        using var game = AtRiver();
        var walk = new TinyFarmWalkthrough(game);
        var berry = Find("wild-strawberry");
        var id = berry.Item.Id;
        var meet = new StudyIntent(StudyAction.Meet);
        var study = new StudyIntent(StudyAction.AskRowan, id);
        Act(game.State, meet, IntentReason.WrongLocation);
        walk.Portal("bramble-path");
        walk.Approach(berry.Node.Position);
        var gathered = Act(game.State, new GatherIntent(berry.Node.Id));
        gathered.Slice = gathered.Slice! with { Health = 8 };
        Assert.True(TinyFarmNaturalist.Unknown(gathered, id));
        Assert.False(TinyFarmCrafting.Quote(gathered, definitions, Player, [new(id, 1)]).IngredientsAvailable);
        Act(gathered, new EatIntent(id), IntentReason.MissingIngredient);
        Act(gathered, new EatIntent(), IntentReason.MissingIngredient);
        Act(gathered, study, IntentReason.WrongLocation);
        Assert.False(TinyFarmFriendships.CanOffer(gathered, definitions, id));

        walk.ApproachObject(SceneObjectKind.Landmark, "rowan");
        gathered.MutableActorScenes[gathered.ActorSceneIndex(Player)] = game.State.ActorScene(Player);
        var signed = RoundTrip(Act(gathered, meet));
        Act(signed, meet, IntentReason.StudyUnavailable);
        Act(signed, new StudyIntent(StudyAction.AskRowan, Find("morel").Item.Id), IntentReason.StudyUnavailable);
        Act(signed, new StudyIntent(StudyAction.SecondMark, id), IntentReason.StudyUnavailable);
        var checkedFruit = RoundTrip(Act(signed, study));
        Act(checkedFruit, study, IntentReason.StudyUnavailable);
        Assert.True(TinyFarmCrafting.Quote(checkedFruit, definitions, Player, [new(id, 1)]).IngredientsAvailable);
        Assert.True(TinyFarmFriendships.CanOffer(checkedFruit, definitions, id));
        Assert.Equal(9, Act(checkedFruit, new EatIntent()).Slice!.Health);
        // Lose the physical fruit and use only the retained sketch.
        signed.MutableInventoryStacks.RemoveAll(row => row.Product == id);
        var sold = RoundTrip(Act(signed, study));
        Assert.Equal(0, sold.ProductCount(Player, id));
        Assert.Equal(1, TinyFarmNaturalist.Book(sold).Identified);
        var entry = Assert.Single(sold.Slice!.Guide!.Entries);
        foreach (var invalid in new[] { entry with { First = 2 }, entry with { Verified = 3 },
            entry with { Gathered = 4 }, entry with { LastGrade = ProduceGrade.Prime } })
        {
            var bad = sold.DeepCopy();
            bad.Slice = bad.Slice! with { Guide = new FieldBook(1, [invalid]) };
            Assert.Throws<InvalidDataException>(() => RoundTrip(bad));
        }
    }

    [Fact]
    public void CompleteTheSurveyOverThreeSeasonsAndShipGradedPairs()
    {
        using var game = AtRiver();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("bramble-path");
        walk.ApproachObject(SceneObjectKind.Landmark, "rowan");
        var state = Act(game.State, new StudyIntent(StudyAction.Meet));
        var camp = state.ActorScene(Player);
        walk.Portal("glade-exit");
        walk.GatherAndReturnHome();
        var chest = TinyFarmIds.ShippingChest;
        walk.Approach(game.State.ActorScene(chest).WorldPosition);
        var shipping = game.State.ActorScene(Player);

        void StandAt(ActorSceneState placement)
        {
            state.MutableActorScenes[state.ActorSceneIndex(Player)] = placement;
            int index = state.MutableActors.FindIndex(row => row.Id == Player);
            state.MutableActors[index] = state.Actor(Player) with { Location = TinyFarmScenes.LocationForScene(placement.Scene) };
        }

        void Pick(string name, ProduceGrade grade, bool newEntry = true)
        {
            var patch = Find(name);
            var id = patch.Item.Id;
            Visit(state, patch);
            state = Act(state, new GatherIntent(patch.Node.Id));
            Assert.Equal(grade, TinyFarmNaturalist.Book(state).Find(id)!.Best);
            if (!newEntry)
            {
                return;
            }
            var answer = TinyFarmNaturalist.Notes(id).Match;
            if (TinyFarmNaturalist.Book(state).Rank < 2)
            {
                StandAt(camp);
                answer = StudyAction.AskRowan;
            }
            else
            {
                var wrong = answer == StudyAction.FirstMark ? StudyAction.SecondMark : StudyAction.FirstMark;
                Act(state, new StudyIntent(wrong, id), IntentReason.MarkMismatch);
            }
            state = Act(state, new StudyIntent(answer, id));
            Act(state, new StudyIntent(answer, id), IntentReason.StudyUnavailable);
        }

        Pick("watercress", ProduceGrade.Standard);
        Pick("wild-garlic", ProduceGrade.Standard);
        Pick("sorrel", ProduceGrade.Choice);
        Pick("fiddlehead", ProduceGrade.Choice);
        Assert.Equal(2, TinyFarmNaturalist.Book(state).Rank);
        Pick("wild-strawberry", ProduceGrade.Choice);
        Pick("elderflower", ProduceGrade.Choice);
        Pick("wild-thyme", ProduceGrade.Choice);
        Pick("oyster-mushroom", ProduceGrade.Choice);
        Assert.Equal(3, TinyFarmNaturalist.Book(state).Rank);
        state = RoundTrip(NextMorning(state));
        Pick("watercress", ProduceGrade.Standard, newEntry: false);
        state = NextMorning(state);
        Pick("morel", ProduceGrade.Prime);
        StandAt(shipping);
        var morel = Find("morel").Item.Id;
        var sorrel = Find("sorrel").Item.Id;
        state = Act(state, new OpenContainerIntent(chest));
        state = Act(state, new TransferContainerIntent(chest, true, 2, Product: morel));
        state = Act(state, new TransferContainerIntent(chest, false, 1, Product: morel));
        state = Act(state, new TransferContainerIntent(chest, true, 1, Product: sorrel));
        state = RoundTrip(Act(state, new CloseContainerIntent(chest)));
        Assert.Equal(1, state.InventoryStacks.Single(s => s.Actor == Player && s.Product == morel).Prime);
        int coins = state.Actor(Player).Money;
        state = Act(state, new WaitIntent(180));
        Assert.Equal(coins + 7, state.Actor(Player).Money);
        state = NextMorning(state);
        while (state.Day < 29)
        {
            state = Act(state, new SleepIntent());
        }
        Pick("blackberry", ProduceGrade.Choice);
        state = NextMorning(state);
        while (state.Day < 57)
        {
            state = Act(state, new SleepIntent());
        }
        Pick("hazelnut", ProduceGrade.Choice);
        state = NextMorning(state);
        state = Act(state, new SleepIntent());
        Pick("porcini", ProduceGrade.Choice);
        Assert.Equal(4, TinyFarmNaturalist.Book(state).Rank);
        Pick("watercress", ProduceGrade.Prime, newEntry: false);
        var finished = TinyFarmNaturalist.Book(RoundTrip(state));
        Assert.Equal(12, finished.Identified);
        var cress = finished.Find(Find("watercress").Item.Id)!;
        Assert.Equal((1, 59, 3), (cress.First, cress.Last, cress.Gathered));
    }

    [Fact]
    public void FullStackAndInvalidGatherLeaveThePlantAvailable()
    {
        using var game = AtRiver();
        var patch = TinyFarmWild.Patches.Single(p => p.Item.Id.Value == "wild-garlic");
        var remote = TinyFarmWild.Patches.First(p => p.Node.Scene == TinyFarmWild.Glade);
        Act(game.State, new GatherIntent(remote.Node.Id), IntentReason.ForageWrongScene);
        var gather = new GatherIntent(patch.Node.Id);
        Act(game.State, gather, IntentReason.ForageOutOfRange);
        new TinyFarmWalkthrough(game).Approach(patch.Node.Position);
        var full = new InventoryStack(Player, patch.Item.Id, TinyFarmCrafting.StackLimit);
        game.State.MutableInventoryStacks.Add(full);
        Act(game.State, gather, IntentReason.InventoryFull);
        game.State.MutableInventoryStacks.Remove(full);
        Assert.Equal(1, Act(game.State, gather).ProductCount(Player, patch.Item.Id));
    }
}
