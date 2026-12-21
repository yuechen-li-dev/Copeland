using Deliverance.Core.Storage;
using TinyFarm.InputMan;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmVillageTests
{
    [Fact]
    public void WalkBothRoadsAndAllDoorsWithSaveAndReplay()
    {
        var store = new FileSaveStore(Path.Combine(Path.GetTempPath(), "tinyfarm-village", Guid.NewGuid().ToString("N")));
        var game = new TinyFarmGame(store, TinyFarmChapter.Fair);
        game.Start();
        var tour = new TinyFarmWalkthrough(game);
        tour.Portal("village-lane");
        Assert.Equal(TinyFarmSceneIds.Town, game.State.CurrentScene);
        Assert.False(TinyFarmOpeningRoutes.IsOpen(game.State, TinyFarmSceneIds.Riverside));

        foreach (string door in new[] { "tavern", "chapel", "store", "mill" })
        {
            var entrance = game.Definitions.Scenes.Get(TinyFarmSceneIds.Town)
                .Placement(new SceneObjectId(door + "-entrance"));
            if (door == "mill")
            {
                // Walk down mill lane, west of the wheel.
                tour.Walk(new GridPosition(13, 6));
                tour.Walk(new GridPosition(13, 12));
            }
            tour.Portal(door + "-entrance");
            Assert.True(TinyFarmSceneIds.IsVillageInterior(game.State.CurrentScene));
            Assert.True(game.Save());
            var loaded = new TinyFarmGame(store, TinyFarmChapter.Fair);
            Assert.True(loaded.Load());
            Assert.Equal(TinyFarmSemanticHash.Compute(game.State), TinyFarmSemanticHash.Compute(loaded.State));
            new TinyFarmWalkthrough(loaded).Portal(door + "-exit");
            tour.Portal(door + "-exit");
            Assert.Equal(TinyFarmSceneIds.Town, loaded.State.CurrentScene);
            Assert.Equal(new GridPosition(entrance.X, entrance.Y + 1), game.State.ActorScene(TinyFarmIds.Player).Position);
            Assert.Equal(TinyFarmSemanticHash.Compute(game.State), TinyFarmSemanticHash.Compute(loaded.State));
        }

        tour.Portal("town-exit");
        Assert.Equal(TinyFarmSceneIds.Overworld, game.State.CurrentScene);
        tour.Portal("town-entrance");
        tour.Portal("farm-lane");
        Assert.Equal(TinyFarmSceneIds.Farm, game.State.CurrentScene);
        Assert.Equal(TinyFarmSceneIds.GeneralStore, game.State.ActorScene(TinyFarmIds.Sela).Scene);
        Assert.Equal(TinyFarmSemanticHash.Compute(game.State), tour.Replay().FinalHash);
    }

    [Fact]
    public void LateEveningInTheTavernReturnsThePlayerToHearthHouse()
    {
        var store = new FileSaveStore(Path.Combine(Path.GetTempPath(), "tinyfarm-village", Guid.NewGuid().ToString("N")));
        var game = new TinyFarmGame(store, TinyFarmChapter.Fair);
        game.Start();
        var walk = new TinyFarmWalkthrough(game);
        walk.Portal("village-lane");
        walk.Portal("tavern-entrance");
        Assert.Equal(TinyFarmSceneIds.Tavern, game.State.CurrentScene);
        for (int i = 0; i < 4; i++)
        {
            var step = game.Execute(new WaitIntent(240));
            Assert.Equal(IntentResultStatus.Accepted, step.Results[0].Status);
        }
        Assert.Equal(TinyFarmSceneIds.Residence, game.State.CurrentScene);
        Assert.Equal(2, game.State.Day);
        Assert.Equal(TinyFarmCalendar.Dawn, game.State.Minute % 1440);
        Assert.True(new TinyFarmGame(store, TinyFarmChapter.Fair).Load());
    }

    [Fact]
    public void SquareHasSolidWallsAndClearThresholds()
    {
        var definitions = TinyFarmFairContent.Load();
        var town = definitions.Scenes.Get(TinyFarmSceneIds.Town);
        Assert.True(TinyFarmScenes.IsBlocked(town, new GridPosition(10, 7)));
        Assert.True(TinyFarmScenes.IsBlocked(town, new GridPosition(4, 9)));
        Assert.True(TinyFarmScenes.IsBlocked(town, new GridPosition(5, 12)));
        foreach (var route in town.Routes.Where(route => TinyFarmSceneIds.IsVillageInterior(route.TargetScene)))
        {
            var door = town.Placement(route.TriggerObject);
            Assert.True(TinyFarmScenes.IsBlocked(town, new GridPosition(door.X, door.Y - 1)));
            Assert.False(TinyFarmScenes.IsBlocked(town, new GridPosition(door.X, door.Y)));
            Assert.False(TinyFarmScenes.IsBlocked(town, new GridPosition(door.X, door.Y + 1)));
        }
    }
}
