using Aurelian.GameWorld2D;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.Spatial2D;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void AddTuft(string id, double x, double y, TimeSpan elapsed, double size, bool mirror)
    {
        worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId(id), new WorldPoint2(x, y),
            sliceArt.Tufts.Id, ((int)light.Season).ToString(), null, elapsed, mirror, size,
            Native2DTint.White, WorldSpriteLayer.Ground, y, false));
    }

    private void AddGrove(TinyFarmFrame frame, TimeSpan elapsed)
    {
        // Alternate deep and shallow rows along the boundary rather than a line of identical crowns.
        for (int i = 0; i * 2 <= frame.SceneWidth + 2; i++)
        {
            double x = i * 2 + .44 * Math.Sin(i * 14.1);
            double size = .89 + .17 * Math.Cos(i * 10.6);
            double depth = .52 * Math.Sin(i * 4.3);
            if (frame.ActiveScene == TinyFarmSceneIds.Overworld && x is > 13 and < 17
                || frame.ActiveScene == TinyFarmSceneIds.Riverside && TinyFarmLandscape.IsRiver(x, 0))
            {
                continue;
            }
            AddTree("grove-north-" + i, x, -.54 + depth, elapsed, size);
            if (frame.ActiveScene != TinyFarmSceneIds.Town || x is < 7 or > 13)
            {
                AddTree("grove-south-" + i, x, frame.SceneHeight + 2.44 + depth, elapsed, size);
            }
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Farm)
        {
            AddTree("grove-west-high", -.93, 3.6, elapsed, 1.11);
            AddTree("grove-west-low", -1.15, 6.96, elapsed, 1.02);
            AddTree("grove-corner", .08, 12.75, elapsed, 1.02);
            AddTree("grove-east-high", 18.97, 4.02, elapsed, 1.13);
            AddTree("grove-east-low", 19.53, 12.94, elapsed, .87);
            AddTree("grove-east-corner", 16.43, 14.68, elapsed, .91);
        }
    }

    private void AddLandscapeClutter(TinyFarmFrame frame, TimeSpan elapsed)
    {
        if (frame.ActiveScene == TinyFarmSceneIds.Farm || frame.ActiveScene == TinyFarmSceneIds.Overworld
            || frame.ActiveScene == TinyFarmSceneIds.Riverside)
        {
            // Low flowers on the verges. Keep the entire tillable meadow and river clear.
            for (int i = 0; i < 48; i++)
            {
                double x = (i * .75487766 % 1) * (frame.SceneWidth + 4) - 2;
                double y = (i * .56984029 % 1) * (frame.SceneHeight + 2) - 1;
                if (frame.ActiveScene == TinyFarmSceneIds.Farm && x is > .6 and < 13.3 && y is > 3 and < 11.4
                    || frame.ActiveScene == TinyFarmSceneIds.Riverside && TinyFarmLandscape.RiverDistance(x, y) < .9
                    || frame.ActiveScene == TinyFarmSceneIds.Overworld && x is > 13 and < 17)
                {
                    continue;
                }
                double size = .55 + .22 * (i % 5);
                AddTuft("verge-" + i, x, y, elapsed, size, i % 2 == 0);
                if (i % 3 == 0)
                {
                    AddTuft("verge-pair-" + i, x + .55, y + .13, elapsed, .61, i % 2 != 0);
                    AddTuft("verge-edge-" + i, x - .47, y + .31, elapsed, .45, i % 2 == 0);
                }
            }
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Riverside)
        {
            double[] groups = [.25, 1.65, 3.8, 5.45, 7.65, 9.7];
            for (int index = 0; index < groups.Length; index++)
            {
                double y = groups[index];
                ShoreGroup(index, y, east: false, elapsed);
                ShoreGroup(index + 10, y + .65, east: true, elapsed);
            }
            AddSlot("river-path-grass-a", "prop.bank-grass", 2.4, 6.55, elapsed, .9);
            AddSlot("river-path-grass-b", "prop.bank-grass", 4.65, 7.5, elapsed, .85, mirror: true);
            AddSlot("river-path-grass-c", "prop.bank-grass", 6.25, 8.65, elapsed, 1.05);
            AddSlot("river-path-rocks", "prop.bank-rocks", 5.1, 8.7, elapsed, .7);
        }
        else if (frame.ActiveScene == TinyFarmSceneIds.Overworld)
        {
            // Leave gaps between the outcrops so the bank reads as one continuous edge.
            BridgeBank("northwest", 13.92, 4.52, 1.21, false, elapsed);
            BridgeBank("west", 13.81, 5.01, .69, false, elapsed);
            BridgeBank("northeast", 16.05, 2.31, 1.34, true, elapsed);
            BridgeBank("east", 16.12, 6.65, .89, true, elapsed);
            BridgeBank("southwest", 13.96, 9.95, 1.12, false, elapsed);
            BridgeBank("southeast", 16.09, 11.56, 1.31, true, elapsed);
            BridgeBank("south", 15.98, 12.13, .8, true, elapsed);
        }
        else if (frame.ActiveScene == TinyFarmSceneIds.Farm)
        {
            AddTuft("garden-left", 1.87, 4.22, elapsed, 1.62, true);
            AddTuft("garden-side", 2.41, 3.88, elapsed, 1.41, false);
            AddTuft("spring-bank", 9.62, 4.16, elapsed, .69, true);
            AddTuft("path-bank", 13.68, 6.1, elapsed, 1.23, true);
            AddTuft("path-edge", 14.29, 6.27, elapsed, .8, false);
            AddTuft("garden-wall", 3.06, 4.36, elapsed, 1.26, false);
            AddTuft("doorstep", 5.84, 4.35, elapsed, .97, true);
            AddTuft("garden-gate", 7.31, 4.12, elapsed, .75, true);
            AddTuft("fence-flowers", 10.75, 4.06, elapsed, 1.16, false);
            AddTuft("orchard", 12.17, 6.12, elapsed, 1.12, false);
            var road = TinyFarmLandscape.FarmRoads[0];
            for (int index = 12; index < road.Centerline.Count - 6; index += 7)
            {
                var at = road.Centerline[index];
                var next = road.Centerline[index + 1];
                double dx = next.X - at.X;
                double dy = next.Y - at.Y;
                double length = Math.Sqrt(dx * dx + dy * dy);
                double side = index % 2 == 0 ? .68 : -.68;
                double x = at.X - dy / length * side;
                double y = at.Y + dx / length * side + .12;
                AddSlot("farm-path-grass-" + index, "prop.bank-grass", x, y, elapsed,
                    .65 + (index % 3) * .15, mirror: index % 2 == 0);
            }
            AddSlot("farm-path-stones", "prop.bank-rocks", 12.65, 7.6, elapsed, .6);
        }
    }

    private void BridgeBank(string name, double x, double y, double size, bool east, TimeSpan elapsed)
    {
        double offset = east ? .42 : -.42;
        AddSlot("bank-" + name, "prop.bank-rocks", x, y, elapsed, size, east);
        AddTuft("sprig-" + name, x + offset, y + .13, elapsed, size, !east);
        if (!light.Snow && size > 1)
        {
            AddSlot("rushes-" + name, "object.reeds", x + offset * .5, y - .19, elapsed, .79, east);
        }
    }

    private void ShoreGroup(int index, double y, bool east, TimeSpan elapsed)
    {
        double x = east ? TinyFarmLandscape.EastBank(y) : TinyFarmLandscape.WestBank(y);
        double drySide = east ? 1 : -1;
        string id = "shore-cluster-" + index;
        AddSlot(id + "-stones", "prop.bank-rocks", x - drySide * .06, y + .2, elapsed,
            .8 + (index % 3) * .16, mirror: index % 2 == 0);
        AddSlot(id + "-grass", "prop.bank-grass", x + drySide * .42, y + .36, elapsed,
            1 + (index % 3) * .14, mirror: index % 2 != 0);
        if (index % 3 != 1)
        {
            AddSlot(id + "-reeds", "object.reeds", x + drySide * .16, y + .12, elapsed,
                .74 + (index % 3) * .12, mirror: east);
        }
    }
}
