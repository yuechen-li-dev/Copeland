using Aurelian.Games;
using Aurelian.Playtesting;
using InputMan.Core;
using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

/// <summary>TinyFarm hosted by the Aurelian game shell, driven headlessly through the shell's own input path.</summary>
public sealed class TinyFarmShellTests
{
    private static readonly TimeSpan Tick = TimeSpan.FromTicks(166667);

    [Fact]
    public void AimAtTheBedBesideTheChestAndUseDeliberatePurchaseControls()
    {
        using GameSession session = Start(out TinyFarmApp app);
        TinyFarmState state = app.Game.State;
        int index = state.MutableActorScenes.FindIndex(actor => actor.Actor == TinyFarmIds.Player);
        // Just inside row five, the chest on row four is also within the interaction cone.
        state.MutableActorScenes[index] = state.MutableActorScenes[index] with
        {
            WorldPosition = new ScenePosition(8 * 1024 + 512, 5 * 1024 + 48),
            Facing = ActorFacing.Left
        };
        var target = new GamePlaytestTarget(session);
        Assert.Contains("Harvest", target.Observe()["tinyfarm.prompt"]);
        int before = state.ProductCount(TinyFarmIds.Player, TinyFarmIds.Turnip);
        Tap(session, KeyboardKey.E);
        Assert.True(app.Game.State.ProductCount(TinyFarmIds.Player, TinyFarmIds.Turnip) > before);
        Assert.True(app.Command("walk chest"));
        Assert.Contains("Shipping Chest", target.Observe()["tinyfarm.prompt"]);
        Tap(session, KeyboardKey.E);
        Tap(session, KeyboardKey.W);
        Tap(session, KeyboardKey.E);
        Assert.Equal(-1, app.Game.ContainerSelection);
        Assert.Equal("12", target.Observe()["tinyfarm.coins"]);
        Tap(session, KeyboardKey.Enter);
        Assert.Equal("10", target.Observe()["tinyfarm.coins"]);
    }

    [Fact]
    public void FirstSoupCostsTheDisplayedDiscoveryPriceAndThenBecomesCheaper()
    {
        using GameSession session = Start(out TinyFarmApp app);
        var target = new GamePlaytestTarget(session);
        Assert.True(app.Command("walk plot-1"));
        Tap(session, KeyboardKey.E);
        Assert.True(app.Command("walk stove"));
        Tap(session, KeyboardKey.E);
        Assert.Equal("0", target.Observe()["tinyfarm.craft-cost"]);
        Click(session, target, "add:turnip");
        Assert.Null(app.Game.CraftQuote.Recipe);
        Click(session, target, "add:water");
        Assert.Equal("6", target.Observe()["tinyfarm.craft-cost"]);
        int before = app.Game.State.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent;
        int quoted = app.Game.CraftQuote.SpiritCost;
        Tap(session, KeyboardKey.Enter);
        Assert.Equal(before - quoted, app.Game.State.Actor(TinyFarmIds.Player).Rpg!.SpiritCurrent);
        Assert.Equal(1, app.Game.State.ProductCount(TinyFarmIds.Player, TinyFarmIds.TurnipSoup));
        Assert.True(app.Game.CraftQuote.Known);
        Assert.Equal(4, app.Game.CraftQuote.SpiritCost);
    }

    [Fact]
    public void InteractiveErrorsLeaveTheUnsavedSessionAvailableAndBatchErrorsStillThrow()
    {
        using GameSession session = Start(out TinyFarmApp app);
        var target = new GamePlaytestTarget(session);
        using var runner = new PlaytestRunner<SortedDictionary<string, string>>(target, session.SaveDirectory,
            GameShellJsonContext.Default.SortedDictionaryStringString);
        using var input = new StringReader("walk plot-1\napproach missing\nhold D nonsense\nwait-seconds 0.05\nexit");
        using var output = new StringWriter();
        PlaytestConsole.Shell(runner, input, output);
        string[] responses = output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(4, responses.Length);
        Assert.Contains("\"error\"", responses[1]);
        Assert.Contains("\"error\"", responses[2]);
        Assert.Contains("Harvest", responses[3]);
        var facts = target.Observe();
        Assert.Equal("7", facts["tinyfarm.player-x"]);
        Assert.Equal("6", facts["tinyfarm.player-y"]);
        Assert.Equal("up", facts["tinyfarm.facing"]);
        Assert.Throws<InvalidOperationException>(() => runner.ExecuteLine("approach missing"));
    }

    [Fact]
    public void NewGameStartsTheOpeningAndWalkingMovesThePlayer()
    {
        using GameSession session = Start(out TinyFarmApp app);
        Assert.Equal(TinyFarmScreen.Playing, app.Game.Screen);
        Assert.StartsWith("A turnip is ready", app.Game.Status, StringComparison.Ordinal);
        ScenePosition before = app.Game.State.ActorScene(TinyFarmIds.Player).WorldPosition;
        Hold(session, KeyboardKey.D, 40);
        Assert.NotEqual(before, app.Game.State.ActorScene(TinyFarmIds.Player).WorldPosition);
    }

    [Fact]
    public void EscapeClosesPocketsBeforeItPausesTheGame()
    {
        using GameSession session = Start(out TinyFarmApp app);
        Tap(session, KeyboardKey.I);
        Assert.Equal(TinyFarmScreen.Inventory, app.Game.Screen);
        Assert.Equal([TinyFarmShellInput.Menu], app.InputContexts);

        Tap(session, KeyboardKey.Escape);
        Assert.Equal(TinyFarmScreen.Playing, app.Game.Screen);
        Assert.Equal("playing", session.Screen);

        Tap(session, KeyboardKey.Escape);
        Assert.Equal("pause", session.Screen);
    }

    [Fact]
    public async Task ShellSavesRoundTripTheSemanticWorld()
    {
        string directory = Path.Combine(Path.GetTempPath(), "tinyfarm-shell-tests", Guid.NewGuid().ToString("N"));
        string saved;
        using (GameSession session = Start(out TinyFarmApp app, directory))
        {
            Hold(session, KeyboardKey.D, 30);
            saved = TinyFarmSemanticHash.Compute(app.Game.State);
            await session.SaveAsync(GameSession.QuickSlot);
            Hold(session, KeyboardKey.S, 30);
            Assert.NotEqual(saved, TinyFarmSemanticHash.Compute(app.Game.State));
        }
        using var reopened = new GameSession(new TinyFarmApp(legacySaveDirectory: NoLegacySaves), directory);
        await reopened.LoadAsync(GameSession.QuickSlot);
        var restored = (TinyFarmApp)reopened.Game;
        Assert.Equal(saved, TinyFarmSemanticHash.Compute(restored.Game.State));
        Assert.Equal(TinyFarmScreen.Playing, restored.Game.Screen);
    }

    [Fact]
    public void SleepCheckpointsGoToTheShell()
    {
        using GameSession session = Start(out TinyFarmApp app);
        bool accepted = app.Game.CheckpointHost!();
        // Requested outside a tick, the save is captured right after the next one.
        session.Advance(Tick);
        session.FlushCheckpoint();
        Assert.True(accepted);
        Assert.Null(session.PersistenceError);
        Assert.Equal(1, session.Checkpoints);
    }

    [Fact]
    public void ClickingPocketsFiltersAndClosesThroughTheShellPointer()
    {
        using GameSession session = Start(out TinyFarmApp app);
        var target = new GamePlaytestTarget(session);
        Tap(session, KeyboardKey.I);
        Assert.Equal(TinyFarmScreen.Inventory, app.Game.Screen);

        Click(session, target, "equipment");
        Assert.True(app.Game.Menus.EquipmentOnly);
        Click(session, target, "bag");
        Assert.False(app.Game.Menus.EquipmentOnly);

        Click(session, target, "close");
        Assert.Equal(TinyFarmScreen.Playing, app.Game.Screen);
        Assert.Equal("playing", session.Screen);
    }

    [Fact]
    public void TheSearchBoxTakesTypingUntilEnterAndLettersDoNotLeakIntoPlay()
    {
        using GameSession session = Start(out TinyFarmApp app);
        var target = new GamePlaytestTarget(session);
        Tap(session, KeyboardKey.I);
        Click(session, target, "search");
        Assert.True(app.Game.Menus.SearchFocused);
        Assert.Equal([TinyFarmShellInput.Text], app.InputContexts);

        // I would close the pockets and E would interact; while searching they are just letters.
        session.Input.EnterText("swie");
        session.Input.EditText(GameTextEdit.Backspace);
        Tap(session, KeyboardKey.I);
        Tap(session, KeyboardKey.E);
        Assert.Equal("swi", app.Game.Menus.Search);
        Assert.Equal(TinyFarmScreen.Inventory, app.Game.Screen);

        Tap(session, KeyboardKey.Enter);
        Assert.False(app.Game.Menus.SearchFocused);
        Assert.Equal([TinyFarmShellInput.Menu], app.InputContexts);
        Assert.Equal("swi", app.Game.Menus.Search);
    }

    [Fact]
    public void TheWheelStepsToolsAndAClickAdvancesDialogue()
    {
        using GameSession session = Start(out TinyFarmApp app);
        int before = app.Game.State.SelectedHotbarSlot;
        session.Input.Adapter.RecordPointerPosition(new System.Numerics.Vector2(480, 300));
        session.Input.Adapter.RecordAxis(Controls.Mouse(MouseAxis.WheelY), -1);
        session.Advance(Tick);
        Assert.Equal(before % 4 + 1, app.Game.State.SelectedHotbarSlot);

        // Clicking Mara walks over to her (through ordinary movement ticks) and talks.
        Assert.True(app.WalkTo(app.Game.State.ActorScene(TinyFarmIds.Mara).WorldPosition));
        for (int tick = 0; tick < 600 && !app.Game.Dialogue.IsActive; tick++)
        {
            session.Advance(Tick);
        }
        Assert.True(app.Game.Dialogue.IsActive);
        Assert.False(app.Walking);
        string? line = app.Game.Dialogue.Presentation?.OperationId;
        MouseClick(session, MouseButton.Primary);
        Assert.NotEqual(line, app.Game.Dialogue.Presentation?.OperationId);
    }

    [Fact]
    public void ClickToGoWalksToAPointAndKeysCancelIt()
    {
        using GameSession session = Start(out TinyFarmApp app);
        var goal = ScenePosition.FromGrid(new GridPosition(14, 9));
        Assert.True(app.WalkTo(goal));
        for (int tick = 0; tick < 900 && app.Walking; tick++)
        {
            session.Advance(Tick);
        }
        ScenePosition reached = app.Game.State.ActorScene(TinyFarmIds.Player).WorldPosition;
        Assert.False(app.Walking);
        Assert.InRange(Math.Abs(reached.XUnits - goal.XUnits) + Math.Abs(reached.YUnits - goal.YUnits), 0, 512);

        Assert.True(app.WalkTo(ScenePosition.FromGrid(new GridPosition(3, 9))));
        session.Advance(Tick);
        Hold(session, KeyboardKey.W, 2);
        Assert.False(app.Walking);
    }

    [Fact]
    public void AGamepadWalksTalksAndOpensPockets()
    {
        using GameSession session = Start(out TinyFarmApp app);
        session.Input.Adapter.ConnectGamepad(0);
        ScenePosition before = app.Game.State.ActorScene(TinyFarmIds.Player).WorldPosition;
        session.Input.Adapter.RecordAxis(Controls.Gamepad(GamepadAxis.LeftX), 1);
        for (int tick = 0; tick < 30; tick++)
        {
            session.Advance(Tick);
        }
        session.Input.Adapter.RecordAxis(Controls.Gamepad(GamepadAxis.LeftX), 0);
        Assert.True(app.Game.State.ActorScene(TinyFarmIds.Player).WorldPosition.XUnits > before.XUnits);

        Pad(session, GamepadButton.Back);
        Assert.Equal(TinyFarmScreen.Inventory, app.Game.Screen);
        Pad(session, GamepadButton.East);
        Assert.Equal(TinyFarmScreen.Playing, app.Game.Screen);

        var walkthrough = new TinyFarm.InputMan.TinyFarmWalkthrough(app.Game);
        walkthrough.Approach(app.Game.State.ActorScene(TinyFarmIds.Mara).WorldPosition);
        Pad(session, GamepadButton.South);
        Assert.True(app.Game.Dialogue.IsActive);
    }

    [Fact]
    public async Task ThePreShellSaveIsImportedIntoTheEmptyMenuSlotOnce()
    {
        string legacy = Path.Combine(Path.GetTempPath(), "tinyfarm-legacy", Guid.NewGuid().ToString("N"));
        var old = new TinyFarmGame(new Deliverance.Core.Storage.FileSaveStore(legacy), TinyFarmChapter.Shipping);
        old.Start();
        old.Execute(new SpatialMoveIntent(1, 0, 512));
        Assert.True(old.Save("sleeping-spring-a3"));
        ScenePosition oldPosition = old.State.ActorScene(TinyFarmIds.Player).WorldPosition;

        string shell = Path.Combine(Path.GetTempPath(), "tinyfarm-shell-tests", Guid.NewGuid().ToString("N"));
        using (var session = new GameSession(new TinyFarmApp(Path.Combine(AppContext.BaseDirectory, "Assets"), legacy), shell))
        {
            Assert.True(session.ImportedLegacySave, session.PersistenceError?.ToString());
            Assert.Null(session.PersistenceError);
            await session.LoadAsync(GameSession.QuickSlot);
            var app = (TinyFarmApp)session.Game;
            Assert.Equal(oldPosition, app.Game.State.ActorScene(TinyFarmIds.Player).WorldPosition);
            Assert.Equal(TinyFarmChapter.Village, app.Game.Chapter);
            Assert.Equal("Ada", app.Game.State.Actor(TinyFarmVillageLife.Ada).Name);
        }
        // Once the slot exists, the old save is left alone.
        using var again = new GameSession(new TinyFarmApp(Path.Combine(AppContext.BaseDirectory, "Assets"), legacy), shell);
        Assert.False(again.ImportedLegacySave);
    }

    [Fact]
    public void ChapterUpgradesOnlyMoveForward()
    {
        var shipping = new TinyFarmGame(new Deliverance.Core.Storage.FileSaveStore(NoLegacySaves), TinyFarmChapter.Shipping);
        TinyFarmDefinitions supper = TinyFarmSupperContent.Load();
        TinyFarmSemanticSaveSnapshot upgraded = TinyFarmChapterUpgrade.Upgrade(shipping.Persistence.CaptureSnapshot(),
            shipping.Definitions.Identity, supper.Identity);
        Assert.Equal(supper.Identity, upgraded.DefinitionHash);
        Assert.Throws<InvalidDataException>(() => TinyFarmChapterUpgrade.Upgrade(upgraded, supper.Identity, shipping.Definitions.Identity));
    }

    private static string NoLegacySaves => Path.Combine(Path.GetTempPath(), "tinyfarm-no-legacy", Guid.NewGuid().ToString("N"));

    [Fact]
    public void ManualSpotChoiceCanWaterBesideARipeTurnipAndResetsAfterUse()
    {
        using GameSession session = Start(out TinyFarmApp app);
        session.Input.Adapter.ConnectGamepad(0);
        Assert.True(app.Command("walk plot-1"));
        Tap(session, KeyboardKey.Q);
        Tap(session, KeyboardKey.Q);
        Pad(session, GamepadButton.RightStick);
        Assert.Equal(2, app.Game.SelectedCell(TinyFarmIds.PlotOne));
        Pad(session, GamepadButton.North);
        Assert.Null(app.Game.SelectedCell(TinyFarmIds.PlotOne));
        Assert.NotNull(app.Game.State.FarmPlots[0].SouthWest);
        for (int i = 0; i < 3; i++)
        {
            Tap(session, KeyboardKey.Q);
        }
        Tap(session, KeyboardKey.E);
        Assert.True(app.Game.State.FarmPlots[0].WateredToday);
        Assert.Equal(2, app.Game.State.FarmPlots[0].Count);
        Tap(session, KeyboardKey.E);
        Assert.Null(app.Game.State.FarmPlots[0].Crop);
        Assert.True(app.Game.State.FarmPlots[0].WateredToday);
        Assert.False(app.Game.State.Slice!.OwnHarvest);
    }

    [Fact]
    public void GamepadTillsAndClickToGoPicksTheExactSpotInTheNewBed()
    {
        using GameSession session = Start(out TinyFarmApp app);
        session.Input.Adapter.ConnectGamepad(0);
        Assert.True(app.Command("walk meadow"));
        Pad(session, GamepadButton.DpadRight);
        Pad(session, GamepadButton.North);
        Assert.Equal(3, app.Game.State.FarmPlots.Count);
        Pad(session, GamepadButton.DpadUp);

        void ClickSouthEast()
        {
            Assert.True(app.WalkTo(new ScenePosition(8 * 1024 + 768, 8 * 1024 + 768)));
            for (int tick = 0; tick < 600 && app.Walking; tick++)
            {
                session.Advance(Tick);
            }
            Assert.False(app.Walking);
        }

        ClickSouthEast();
        Assert.NotNull(app.Game.State.FarmPlots.Last().SouthEast);
        Assert.Null(app.Game.State.FarmPlots.Last().Crop);
        Pad(session, GamepadButton.North);
        Pad(session, GamepadButton.South);
        Assert.True(app.Game.State.FarmPlots.Last().WateredToday);
        Assert.True(app.Command("walk bed"));
        Tap(session, KeyboardKey.B);
        Assert.Equal(9, app.Game.State.FarmPlots.Last().GrowthStage);
        Assert.True(app.Game.State.FarmPlots.Last().WateredToday);
        Tap(session, KeyboardKey.B);
        Assert.True(app.Command("walk outside"));
        ClickSouthEast();
        FarmPlotState bed = app.Game.State.FarmPlots.Last();
        Assert.Null(bed.SouthEast);
        Assert.Equal(18, bed.GrowthStage);
        Assert.Equal(2, app.Game.State.ProductCount(TinyFarmIds.Player, TinyFarmIds.Turnip));
    }

    [Fact]
    public void PacketClickSelectsWithoutPlantingAndStickCyclesBackToTurnip()
    {
        using GameSession session = Start(out TinyFarmApp app);
        session.Input.Adapter.ConnectGamepad(0);
        Assert.True(app.Command("walk plot-2"));
        Assert.True(app.Game.ShowPackets);
        // The headless 960 x 600 surface centres a 960 x 540 HUD, leaving 30 px above it.
        session.Input.Adapter.RecordPointerPosition(new System.Numerics.Vector2(190, 151));
        MouseClick(session, MouseButton.Primary);
        Assert.Equal("eggplant", app.Game.State.SelectedCrop.Value);
        Assert.Equal(0, app.Game.State.FarmPlots[1].Count);
        Pad(session, GamepadButton.LeftStick);
        Assert.Equal(TinyFarmProvisioner.Soy, app.Game.State.SelectedCrop);
        Pad(session, GamepadButton.LeftStick);
        Assert.Equal(TinyFarmIds.TurnipCrop, app.Game.State.SelectedCrop);
        Pad(session, GamepadButton.North);
        Assert.Equal(1, app.Game.State.FarmPlots[1].Count);
    }

    [Fact]
    public void CollectingLocalSeedsKeepsOrdersAndSoupWithinReach()
    {
        using GameSession session = Start(out TinyFarmApp app);
        var target = new GamePlaytestTarget(session);
        TinyFarmGame game = app.Game;
        Assert.True(app.Command("walk plot-1"));
        Tap(session, KeyboardKey.E);
        Assert.True(app.Command("walk chest"));
        Tap(session, KeyboardKey.E);
        Assert.Equal(7, game.KnownCropCount);
        foreach (var crop in game.Definitions.Crops.Where(row => TinyFarmExchange.Imported(row.Id)))
        {
            Assert.Equal(0, game.State.ProductCount(TinyFarmIds.ShippingChest, crop.SeedItemId));
            Assert.DoesNotContain(game.State.ShopStock, stock => stock.Product == crop.SeedItemId);
        }
        foreach (var crop in TinyFarmExchange.LocalCrops(game.Definitions).Where(row => row.Id != TinyFarmIds.TurnipCrop))
        {
            Click(session, target, "withdraw:product:" + crop.SeedItemId.Value);
        }
        Assert.True(game.ContainerRows(true).Count > TinyFarmGame.ContainerPageSize);
        for (int row = 0; row < TinyFarmGame.ContainerPageSize; row++)
        {
            Tap(session, KeyboardKey.ArrowDown);
        }
        Assert.Equal(TinyFarmGame.ContainerPageSize, game.ContainerPlayerOffset);
        for (int row = 0; row <= TinyFarmGame.ContainerPageSize; row++)
        {
            Tap(session, KeyboardKey.ArrowUp);
        }
        Assert.Equal(0, game.ContainerPlayerOffset);
        Assert.Equal(-1, game.ContainerSelection);
        Tap(session, KeyboardKey.ArrowUp);
        Assert.Equal("radish", game.State.SelectedCrop.Value);
        ItemDefinition[] ingredients = game.StoveIngredients();
        Assert.Contains(ingredients, item => item.Id == TinyFarmIds.Turnip);
        Assert.Contains(ingredients, item => item.Id == TinyFarmCraftingContent.Water);
        Assert.DoesNotContain(ingredients, item => game.Definitions.Crops.Any(crop => crop.SeedItemId == item.Id));
    }

    [Fact]
    public void TheCatalogueBuysOneBedAndReturnsToShippingWithTheGamepad()
    {
        using GameSession session = Start(out TinyFarmApp app);
        session.Input.Adapter.ConnectGamepad(0);
        Assert.True(app.Command("walk chest"));
        Pad(session, GamepadButton.South);
        Pad(session, GamepadButton.DpadUp);
        Pad(session, GamepadButton.DpadLeft);
        Assert.True(app.Game.CatalogueOpen);
        Pad(session, GamepadButton.DpadDown);
        Pad(session, GamepadButton.DpadRight);
        Pad(session, GamepadButton.South);
        Assert.Equal(4, app.Game.State.ProductCount(TinyFarmIds.Player, new ProductId("radish-seed")));
        Assert.Equal(4, app.Game.State.Actor(TinyFarmIds.Player).Money);
        Pad(session, GamepadButton.East);
        Assert.False(app.Game.CatalogueOpen);
        Assert.Equal(TinyFarmScreen.Container, app.Game.Screen);
        Pad(session, GamepadButton.East);
        Assert.Equal(TinyFarmScreen.Playing, app.Game.Screen);
    }

    [Fact]
    public void GamepadCanMakeSoupAndOrderSeedsWithoutPointerInput()
    {
        using GameSession session = Start(out TinyFarmApp app);
        session.Input.Adapter.ConnectGamepad(0);
        TinyFarmGame game = app.Game;
        Assert.True(app.Command("walk plot-1"));
        Pad(session, GamepadButton.South);
        Assert.Equal(2, game.State.ProductCount(TinyFarmIds.Player, TinyFarmIds.Turnip));
        Assert.True(app.Command("walk stove"));
        Pad(session, GamepadButton.South);
        Assert.Equal(TinyFarmScreen.Crafting, game.Screen);
        foreach (ItemDefinition item in game.StoveIngredients())
        {
            Pad(session, GamepadButton.DpadDown);
            if (item.Id == TinyFarmCraftingContent.Water || item.Id == TinyFarmIds.Turnip)
            {
                Pad(session, GamepadButton.DpadRight);
            }
        }
        Pad(session, GamepadButton.South);
        Assert.True(game.State.Slice!.CookedBroth);
        Assert.Equal(1, game.State.ProductCount(TinyFarmIds.Player, TinyFarmIds.TurnipSoup));
        Assert.Equal(1, game.State.Day);
        Assert.True(game.State.Minute < TinyFarmContainers.CollectionMinute);
        Pad(session, GamepadButton.East);
        Assert.True(app.Command("walk outside"));
        ActorSceneState arrival = game.State.ActorScene(TinyFarmIds.Player);
        Assert.Equal(new GridPosition(4, 5), arrival.Position);
        Assert.Equal(ActorFacing.Down, arrival.Facing);
        Assert.NotEqual(game.State.ActorScene(TinyFarmIds.Mara).WorldPosition, arrival.WorldPosition);
        Assert.True(app.Command("walk chest"));
        Pad(session, GamepadButton.South);
        Assert.Equal(TinyFarmScreen.Container, game.Screen);
        Pad(session, GamepadButton.DpadUp);
        Pad(session, GamepadButton.South);
        Assert.Equal(7, game.State.ProductCount(TinyFarmIds.Player, TinyFarmIds.TurnipSeed));
        Assert.Equal(10, game.State.Actor(TinyFarmIds.Player).Money);
        Assert.Equal(1, game.State.SelectedHotbarSlot);
    }

    private static void Pad(GameSession session, GamepadButton button)
    {
        session.Input.Adapter.RecordButton(Controls.Gamepad(button), true);
        session.Advance(TimeSpan.Zero);
        session.Input.Adapter.RecordButton(Controls.Gamepad(button), false);
        session.Advance(Tick);
        session.Advance(Tick);
    }

    private static void Click(GameSession session, GamePlaytestTarget target, string action)
    {
        (double x, double y) = target.ActionPoint(action);
        target.Pointer(x, y, true);
        target.Frame(TimeSpan.Zero);
        target.Pointer(x, y, false);
        target.Frame(Tick);
        session.Advance(Tick);
    }

    private static void MouseClick(GameSession session, MouseButton button)
    {
        session.Input.Adapter.RecordButton(Controls.Mouse(button), true);
        session.Advance(TimeSpan.Zero);
        session.Input.Adapter.RecordButton(Controls.Mouse(button), false);
        session.Advance(Tick);
        session.Advance(Tick);
    }

    private static GameSession Start(out TinyFarmApp app, string? directory = null)
    {
        app = new TinyFarmApp(Path.Combine(AppContext.BaseDirectory, "Assets"), NoLegacySaves);
        var session = new GameSession(app, directory ?? Path.Combine(Path.GetTempPath(), "tinyfarm-shell-tests", Guid.NewGuid().ToString("N")));
        session.Activate("start");
        return session;
    }

    private static void Hold(GameSession session, KeyboardKey key, int ticks)
    {
        session.Input.Adapter.RecordButton(Controls.Key(key), true);
        for (int index = 0; index < ticks; index++)
        {
            session.Advance(Tick);
        }
        session.Input.Adapter.RecordButton(Controls.Key(key), false);
        session.Advance(Tick);
    }

    private static void Tap(GameSession session, KeyboardKey key)
    {
        session.Input.Adapter.RecordButton(Controls.Key(key), true);
        session.Advance(TimeSpan.Zero);
        session.Input.Adapter.RecordButton(Controls.Key(key), false);
        session.Advance(Tick);
        session.Advance(Tick);
    }
}
