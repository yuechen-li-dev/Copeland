using TinyFarm.InputMan;
using Xunit;
using static TinyFarm.Core.TinyFarmCultures;
using static TinyFarm.Core.TinyFarmCellar;
using static TinyFarm.Core.CellarAction;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmCultureTests : TinyFarmTrialFarm
{
    [Fact]
    public void BothHarvestAndSeedLevelMatterAndTiredSoilWins()
    {
        var state = Farm("cellar");
        var bed = TinyFarmIds.PlotTwo;
        var soil = state.Slice!.Fields!.Soil(bed);
        var root = new FarmPlant(TinyFarmIds.TurnipCrop, 20, 100, true);
        var selected = root with { SeedLevel = 2 };
        Assert.Equal(default, ProduceCounts.Harvest(state, bed, root, 2));
        Assert.Equal(new ProduceCounts(2, 0), ProduceCounts.Harvest(state, bed, selected, 2));
        Assert.Equal(new ProduceCounts(0, 2), ProduceCounts.Harvest(state, bed, root with { SeedLevel = 5 }, 2));
        SetSoil(soil with { Fertility = 90, Health = 80 });
        Assert.Equal(new ProduceCounts(2, 0), ProduceCounts.Harvest(state, bed, root, 2));
        Assert.Equal(new ProduceCounts(0, 2), ProduceCounts.Harvest(state, bed, selected, 2));
        SetSoil(soil with { Fertility = 100, Health = 39 });
        Assert.Equal(default, ProduceCounts.Harvest(state, bed, selected, 2));

        void SetSoil(SoilSite next)
        {
            state.Slice = state.Slice! with { Fields = state.Slice!.Fields!.Update(next) };
        }
    }

    [Theory]
    [InlineData(Pickle.Turnip)]
    [InlineData(Pickle.Radish)]
    [InlineData(Pickle.Carrot)]
    [InlineData(Pickle.Cabbage)]
    [InlineData(Pickle.Beans)]
    [InlineData(Pickle.Peppers)]
    public void EveryTargetIsReachableAndNoCombinationSkipsTheYoungJar(Pickle recipe)
    {
        int young = Recipes[(int)recipe].YoungDay;
        bool classicMatch = false;
        bool primeHelps = false;
        foreach (var culture in Enum.GetValues<JarCulture>())
        {
            foreach (var method in Enum.GetValues<CellarStyle>())
            {
                var trial = new CrockBatch(1, recipe, 1, culture, method);
                int mature = MatureDay(trial);
                Assert.True(mature > young);
                foreach (var grade in Enum.GetValues<ProduceGrade>())
                {
                    var batch = trial with { Grade = grade };
                    Assert.Equal(CrockStage.Young, Stage(batch, 1 + young));
                    Assert.Equal(CrockStage.Young, Stage(batch, mature));
                    Assert.Equal(CrockStage.Mature, Stage(batch, 1 + mature));
                    foreach (int age in new[] { young, mature })
                    {
                        var taste = Taste(batch, 1 + age);
                        var standard = Taste(trial, 1 + age);
                        Assert.All(taste.Profile.Scores(), value => Assert.InRange(value, 1, 5));
                        Assert.True(taste.Profile.Meets(standard.Profile));
                        if (grade == ProduceGrade.Prime && taste.Profile.Sweetness > standard.Profile.Sweetness)
                        {
                            primeHelps = true;
                        }
                        if (method == CellarStyle.Classic && taste.Tip == Reward)
                        {
                            classicMatch = true;
                        }
                    }
                }
            }
        }
        Assert.True(classicMatch);
        Assert.True(primeHelps);
    }

    [Fact]
    public void StorageTransfersTheActualGradesAndProtectsTheBest()
    {
        using var game = new TinyFarmGame(new TinyFarmMemorySaveStore(), TinyFarmChapter.Village);
        game.Start();
        var state = game.State.DeepCopy();
        var chest = TinyFarmIds.ShippingChest;
        state.MutableActorScenes[state.ActorSceneIndex(Player)] = state.ActorScene(Player) with
        {
            WorldPosition = new ScenePosition(7680, 6100),
            Facing = ActorFacing.Up
        };
        var lot = new InventoryStack(Player, TinyFarmIds.Turnip, 4, Choice: 2, Prime: 1);
        state.MutableInventoryStacks.Add(lot);
        state = Act(state, new OpenContainerIntent(chest));
        var transfer = new TransferContainerIntent(chest, true, 3, Product: lot.Product);
        state = Act(state, transfer);
        Assert.Contains(lot with { Count = 1, Choice = 0 }, state.InventoryStacks);
        Assert.Contains(lot with { Actor = chest, Count = 3, Prime = 0 }, state.InventoryStacks);
        state = Act(state, transfer with { Deposit = false });
        state = RoundTrip(Act(state, new CloseContainerIntent(chest)));
        Assert.Contains(lot, state.InventoryStacks);
    }

    [Fact]
    public void ABlendUsesEveryUnitAndTheSavedGradeSurvivesReload()
    {
        var state = Farm("cellar");
        var beans = new InventoryStack(Player, new("beans"), 4, Choice: 1, Prime: 1);
        state.MutableInventoryStacks.Add(beans);
        var pack = new CellarIntent(Pack, 0, Pickle.Beans, 36, 1, SaveBest: true);
        var first = RoundTrip(Act(state, pack));
        Assert.Equal(ProduceGrade.Standard, Progress(first).West!.Grade);
        Assert.Contains(beans with { Count = 2 }, first.InventoryStacks);
        var second = RoundTrip(Act(first, pack with { Vessel = 1, Batch = 2 }));
        Assert.Equal(ProduceGrade.Prime, Progress(second).Middle!.Grade);
        Assert.Equal(0, second.ProductCount(Player, beans.Product));
        var best = Act(state, pack with { SaveBest = false });
        Assert.Equal(ProduceGrade.Prime, Progress(best).West!.Grade);
        Assert.Contains(new InventoryStack(Player, beans.Product, 2), best.InventoryStacks);

        var peppers = Farm("cellar");
        peppers.MutableInventoryStacks.Add(new InventoryStack(Player, new("chili"), 1, Prime: 1));
        peppers.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmKitchen.Pepper, 1));
        var mixed = RoundTrip(Act(peppers, pack with { Recipe = Pickle.Peppers }));
        Assert.Equal(ProduceGrade.Choice, Progress(mixed).West!.Grade);
    }

    [Fact]
    public void HouseAndAbbeyTurnipsShareAJarButDifferInTimeAndTaste()
    {
        var state = Farm("cellar");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 3));
        var pack = new CellarIntent(Pack, 0, Pickle.Turnip, 36, 1);
        Act(state, pack with { Culture = JarCulture.Abbey }, IntentReason.CellarUnavailable);
        Act(state, pack with { Culture = (JarCulture)70 }, IntentReason.CellarUnavailable);
        Act(state, pack with { Style = CellarStyle.Quick }, IntentReason.CellarUnavailable);
        state = Act(state, pack);
        state.Minute += 1440;
        state = Act(state, new CellarIntent(Lift, 0, Pickle.Turnip, 37, 1));
        Assert.True(Known(state, JarCulture.Abbey));
        state = Act(state, pack with { Day = 37, Batch = 2 });
        state = Act(state, pack with { Day = 37, Batch = 3, Vessel = 1, Culture = JarCulture.Abbey });
        state.Minute += 3 * 1440;
        Assert.Equal(CrockStage.Mature, Stage(Progress(state).West, 40));
        Assert.Equal(CrockStage.Young, Stage(Progress(state).Middle, 40));
        state = Act(state, new CellarIntent(Lift, 0, Pickle.Turnip, 40, 2));
        Assert.Equal(2, Level(Experience(state)));
        state.Minute += 1440;
        var take = new CellarIntent(Lift, 1, Pickle.Turnip, 41, 3);
        var final = RoundTrip(Act(state, take));
        var notes = Progress(final).Book!.Notes;
        Assert.Equal(new Flavour(1, 2, 4, 4), notes[0].Profile);
        Assert.Equal(new Flavour(1, 2, 3, 2), notes[1].Profile);
        Assert.Equal(2, final.ProductCount(Player, Recipes[0].Mature.Id));
        Assert.Equal(43, final.Actor(Player).Money);
        Act(final, take, IntentReason.CellarUnavailable);
    }

    [Fact]
    public void PriorContactsUnlockStartersAndAnEarlyLiftCanWin()
    {
        var state = Farm("cellar");
        Assert.True(Known(state, JarCulture.Mountain));
        Assert.False(Known(state, JarCulture.Ember));
        state.Slice = state.Slice! with
        {
            Lane = new LaneProgress(new Restoration(LaneProject.Market, 10)),
            Harbour = new HarbourProgress(Contacts: 7)
        };
        Assert.False(Known(state, JarCulture.Farm));
        foreach (var id in Enum.GetValues<JarCulture>().Where(id => id is not (JarCulture.Abbey or JarCulture.Farm)))
        {
            Assert.True(Known(state, id));
        }
        var batch = new CrockBatch(1, Pickle.Peppers, 36, JarCulture.Fern);
        Assert.Equal(Reward, Taste(batch, 38).Tip);
        Assert.Equal(0, Taste(batch, 42).Tip);
    }

    [Fact]
    public void SkillUnlocksAreOptionalAndNeverEraseTheYoungWindow()
    {
        var state = Farm("cellar");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, 6));
        for (int i = 1; i <= 5; i++)
        {
            int day = TinyFarmCommerce.Today(state);
            var start = new CellarIntent(Pack, 0, Pickle.Turnip, day, i);
            Act(state, start with { Style = CellarStyle.Slow }, IntentReason.CellarUnavailable);
            state = Act(state, start);
            state.Minute += 1440;
            state = Act(state, start with { Action = Lift, Day = day + 1 });
        }
        Assert.Equal(10, Experience(state));
        Assert.Equal(3, Level(Experience(state)));
        var choice = new CellarIntent(Pack, 0, Pickle.Turnip, 41, 6);
        var quick = Progress(RoundTrip(Act(state, choice with { Style = CellarStyle.Quick }))).West!;
        var slow = Progress(RoundTrip(Act(state, choice with { Style = CellarStyle.Slow }))).West!;
        Assert.Equal(2, MatureDay(quick));
        Assert.Equal(4, MatureDay(slow));
        Assert.Equal(new Flavour(2, 2, 1, 2), Taste(quick, 42).Profile);
        Assert.Equal(new Flavour(3, 1, 2, 3), Taste(slow, 42).Profile);
        Assert.Equal(2, MatureDay(quick with { Culture = JarCulture.Strait }));
    }

    [Fact]
    public void JournalRetainsItsLatestPagesAndRejectsInventedTips()
    {
        var state = Farm("cellar");
        state.MutableInventoryStacks.Add(new InventoryStack(Player, TinyFarmIds.Turnip, Pages + 1));
        for (int i = 0; i <= Pages; i++)
        {
            var start = new CellarIntent(Pack, 0, Pickle.Turnip, 36 + i, i + 1);
            state = Act(state, start);
            state.Minute += 1440;
            state = Act(state, start with { Day = 37 + i, Action = Lift });
        }
        state = RoundTrip(state);
        var cellar = Progress(state);
        var book = cellar.Book!;
        Assert.Equal(Pages, book.Notes.Count);
        Assert.Equal(2, book.Notes.Last().Batch.Number);
        Assert.Equal(2 * (Pages + 1), book.Experience);
        var forged = book.Notes.ToArray();
        forged[0] = forged[0] with { Tip = Reward };
        state.Slice = state.Slice! with { Cellar = cellar with { Book = book with { Notes = forged } } };
        Assert.Throws<InvalidDataException>(() => TinyFarmCellar.Validate(state));
    }
}
