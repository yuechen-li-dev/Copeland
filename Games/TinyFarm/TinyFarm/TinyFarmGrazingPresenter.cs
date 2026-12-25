using Aurelian.GameWorld2D;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void PresentPaddocks(NativeLayerFrameContext context)
    {
        if (game.State.Slice?.Barn?.Grazing is not { } land)
        {
            LogIllustration(context, "ley-silo", new Native2DRect(134, 161, 239, 326));
            LogIllustration(context, "ley-bale", new Native2DRect(253, 404, 144, 127));
            return;
        }
        Show(land.West, 82);
        Show(land.East, 655);
        LogIllustration(context, "ley-" + game.ForageSelection, new Native2DRect(84, 292, 77, 67));
        LogIllustration(context, "ley-silo", new Native2DRect(91, 441, 74, 102));
        LogIllustration(context, "ley-heap", new Native2DRect(653, 445, 88, 94));

        void Show(Paddock plot, int x)
        {
            string image = plot.Crop is null ? "ley-stubble" : "ley-" + plot.Crop;
            LogIllustration(context, image, new Native2DRect(x, 133, 135, 116));
        }
    }

    private void AddPaddocks(GrazingProgress land, TimeSpan elapsed)
    {
        VillageProp("silo", "ley-silo", 3.25, 3.88, elapsed);
        VillageProp("heap", "ley-heap", 12.36, 3.68, elapsed);
        for (int i = 0; i < Math.Min(3, (land.Hay + 15) / 16); i++)
        {
            VillageProp("bale-" + i, "ley-bale", 4.19 + i * .73, 4.06, elapsed, i % 2 == 0);
        }
        AddForage(land.West, "west", 3.85, elapsed);
        AddForage(land.East, "east", 12.29, elapsed);
    }

    private void AddForage(Paddock plot, string id, double center, TimeSpan elapsed)
    {
        // Two staggered rows leave the central path and each gate clear.
        bool dormant = light.Snow && plot.Crop != ForageCrop.WinterRye;
        double cover = 0;
        if (plot.Crop is ForageCrop crop && !dormant)
        {
            cover = (double)plot.Portions / TinyFarmGrazing.Profile(crop).Limit;
        }
        for (int i = 0; i < 10; i++)
        {
            int row = i / 5;
            double x = center + (i % 5 - 2) * .89 + row * .25;
            double y = 6.65 + row * 1.03 + .13 * Math.Sin(i * 2);
            bool sprouted = (i * 7 % 10) < cover * 10;
            if (dormant)
            {
                continue;
            }
            string pose = sprouted ? "ley-" + plot.Crop : "ley-stubble";
            double scale = sprouted ? .7 + cover * .42 : .77;
            VillageProp(id + "-forage-" + i, pose, x, y, elapsed, i % 2 == 0, depth: 5.71, size: scale);
        }
        for (int i = -1; i <= 1; i++)
        {
            double x = center + i * 1.38;
            worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId(id + "-hurdle-" + i),
                new WorldPoint2(x, 8.56), sliceArt.Props.Id, "3", null, elapsed, false, .91,
                Native2DTint.White, WorldSpriteLayer.Actors, 8.56, false));
        }
    }
}
