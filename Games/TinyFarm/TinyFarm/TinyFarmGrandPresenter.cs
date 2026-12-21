using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void PresentGrand(NativeLayerFrameContext context)
    {
        var page = game.Keepsake?.Page ?? game.GrandTab;
        string scene = page == GrandPage.Toast ? "dusk" : "pavilion";
        LogIllustration(context, scene, new Native2DRect(69, 170, 658, 348));

        var entry = game.GrandSelection;
        int emblem = 4;
        int center = 398;
        if (game.GrandLetter is { } letter)
        {
            LogIllustration(context, "portrait-" + (int)letter.Route, new Native2DRect(100, 202, 239, 239));
            center = 432;
            emblem = 3;
        }
        else if (page == GrandPage.Toast)
        {
            center = 425;
            emblem = 5;
        }
        else if (entry is not null)
        {
            int day = game.Keepsake?.Day ?? TinyFarmFair.NextShow(game.State);
            emblem = (int)TinyFarmGrand.Medal(entry, day) - 1;
            center = 331;
        }
        if (entry is not null)
        {
            BenchShadow(context, center, 475, 158);
            LogIllustration(context, ServingArt(entry.Sample.Product), new Native2DRect(center - 85, 321, 170, 170));
            center += 145;
        }
        BenchShadow(context, center, 473, 133);
        LogIllustration(context, "prize-" + emblem, new Native2DRect(center - 76, 336, 152, 152));
    }
}
