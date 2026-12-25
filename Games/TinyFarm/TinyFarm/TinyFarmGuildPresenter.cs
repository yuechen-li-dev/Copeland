using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void AddGuildSprites(SceneId? scene, TimeSpan elapsed)
    {
        var book = TinyFarmGuild.Progress(game.State);
        int day = TinyFarmCommerce.Today(game.State);
        if (scene == TinyFarmSceneIds.DungeonEntrance)
        {
            bool ready = book.Trapped > 0 && day > book.Trapped;
            var trap = TinyFarmGuild.Trap;
            var bell = TinyFarmGuild.Bell;
            VillageProp("pheasant", ready ? "guild-catch" : "guild-trap", trap.X + .5, trap.Y + 1, elapsed);
            VillageProp("rally", "guild-bell", bell.X + .5, bell.Y + 1, elapsed);
            if (book.SampleWaiting)
            {
                double bob = Math.Sin(elapsed.TotalSeconds * 3) * .05;
                VillageProp("sample", "burrow-sample", bell.X + 1.29, bell.Y + .4 + bob, elapsed, depth: bell.Y + 1.1);
            }
        }
        if (scene == TinyFarmProvisioner.Shop)
        {
            VillageProp("guild", "guild-banner", 9.52, 4.94, elapsed);
            VillageProp("scales", "guild-scales", 1.46, 3.12, elapsed);
        }
        if (scene == TinyFarmGuild.Yard)
        {
            House("alder", 4, book.Alder, 1, TinyFarmGuild.Smoked);
            House("oak", 12, book.Oak, 2, TinyFarmGuild.Glazed);
            VillageProp("supply", "guild-pack", 8.69, 3.19, elapsed);
        }

        void House(string name, double x, int started, int nights, ProductId product)
        {
            bool ready = started > 0 && day >= started + nights;
            string pose = started == 0 || ready ? "smoke-idle" : "smoke-lit";
            VillageProp(name, pose, x, 6.04, elapsed);
            if (ready)
            {
                double bob = Math.Sin(elapsed.TotalSeconds * 2.9) * .07;
                VillageProp(name + "-done", product.Value, x, 5.76 + bob, elapsed, depth: 6.09, size: 1.3);
            }
        }
    }
}
