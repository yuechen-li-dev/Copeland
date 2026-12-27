using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private (double X, double Y) hogPosition;
    private TimeSpan lastHuntFrame;

    private void AddWildPatches(SceneId scene, TimeSpan elapsed)
    {
        if (scene == TinyFarmSceneIds.Riverside)
        {
            VillageProp("bramble-path", "sign", 4.4, 2.93, elapsed);
        }
        else if (scene == TinyFarmWild.Glade)
        {
            var camp = TinyFarmNaturalist.Camp;
            VillageProp("rowan", "rowan", camp.X + .5, camp.Y + .9, elapsed);
            VillageProp("oak-trail", "sign", 8.9, 1.97, elapsed);
            VillageProp("river-trail", "hunt-basket", 7.51, 9.7, elapsed, size: .8);
        }
        else if (scene == TinyFarmWoodland.Wood && TinyFarmWild.OnFoot(game.State))
        {
            VillageProp("glade-trail", "sign", 7.55, 9.74, elapsed, mirror: true, size: .82);
        }
        foreach (var patch in TinyFarmWild.Patches)
        {
            var node = patch.Node;
            if (node.Scene != scene)
            {
                continue;
            }
            var tile = node.Position.Tile;
            double x = tile.X + .5;
            double y = tile.Y + .93;
            var growth = WildGrowth.Observe(game.State, patch);
            if (growth.Stage == WildStage.Flush)
            {
                VillageProp(node.Id.Value + "-extra", node.Id.Value, x + .31, y - .13, elapsed, mirror: true, size: .78);
                VillageProp(node.Id.Value, node.Id.Value, x - .19, y, elapsed);
            }
            else if (growth.Stage == WildStage.Ready)
            {
                double size = growth.Pressure > 0 ? .8 : 1;
                VillageProp(node.Id.Value, node.Id.Value, x, y, elapsed, size: size);
            }
            else
            {
                string ground = growth.Stage switch
                {
                    WildStage.Dry or WildStage.Hot => "patch-dry",
                    WildStage.Resting when growth.Pressure == WildGrowth.PickCost => "patch-sprout",
                    WildStage.Resting => "patch-cut",
                    _ => "patch-asleep"
                };
                VillageProp(node.Id.Value, ground, x, y - .1, elapsed);
            }
        }
    }

    private void AddWoodland(TimeSpan elapsed)
    {
        var state = game.State;
        var book = TinyFarmWool.Progress(state);
        int day = TinyFarmCommerce.Today(state);
        bool dug = book.Hunt?.Day == day;
        var trail = TinyFarmWoodland.Trail(day);
        foreach (var site in Enum.GetValues<RootSite>())
        {
            var tile = TinyFarmWoodland.Position(site);
            double x = tile.X + .5;
            double y = tile.Y + .93;
            VillageProp("earth-" + site, "root-patch", x, y, elapsed);
            if (dug && book.Hunt!.Site == site)
            {
                double lift = 1.09 + .06 * Math.Sin(elapsed.TotalSeconds * 3);
                VillageProp("harvest", "find-" + book.Hunt.Find, x, y - lift, elapsed, depth: y + 2, size: 1.24);
            }
            else if (!dug && TinyFarmWoodland.FindAt(book, day, site) == WoodlandFind.Ivory)
            {
                double bob = .045 * Math.Sin(elapsed.TotalSeconds * 4);
                VillageProp("glimmer", "find-Ivory", x, y - .8 + bob, elapsed, depth: y + 2, size: .5);
            }
        }

        var destination = dug ? book.Hunt!.Site : game.InspectedSite ?? trail;
        var patch = TinyFarmWoodland.Position(destination);
        bool left = patch.X >= 8;
        double time = elapsed.TotalSeconds;
        double sniff = dug ? 0 : .13 * Math.Sin(time * 2.5);
        double offset = (left ? 1 : -1) * (1.14 + sniff);
        string pose = "wool-14";
        if (dug)
        {
            pose = "hog-proud";
        }
        else if (Math.Cos(time * 1.4) > .6)
        {
            pose = "wool-13";
        }
        double targetX = patch.X + .5 + offset;
        double targetY = patch.Y + .84;
        double seconds = (elapsed - lastHuntFrame).TotalSeconds;
        if (seconds > .5 || seconds < 0 || lastHuntFrame == default)
        {
            hogPosition = (targetX, targetY);
        }
        lastHuntFrame = elapsed;
        double dx = targetX - hogPosition.X;
        double dy = targetY - hogPosition.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        double bounce = 0;
        if (distance > .15)
        {
            double step = Math.Min(1, seconds * 6 / distance);
            hogPosition = (hogPosition.X + dx * step, hogPosition.Y + dy * step);
            pose = "wool-13";
            left = dx < 0;
            bounce = .095 * Math.Abs(Math.Sin(time * 9));
        }
        else
        {
            hogPosition = (targetX, targetY);
        }
        string? coat = CoatFrame(AnimalHome.Pig, true);
        string image = coat ?? (left ? pose + "-left" : pose);
        VillageProp("hog", image, hogPosition.X, hogPosition.Y - bounce, elapsed, mirror: coat is not null && !left);
        VillageProp("home", "hunt-basket", 7.32, 9.73, elapsed, size: .79);
    }
}
