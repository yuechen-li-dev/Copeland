using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void PresentGlass(NativeLayerFrameContext context)
    {
        if (!TinyFarmGlass.Open(game.State))
        {
            LogIllustration(context, "glasshouse", new Native2DRect(113, 142, 600, 400));
            return;
        }

        LogIllustration(context, "glass-bench", new Native2DRect(69, 170, 688, 387));
        foreach (var crop in Enum.GetValues<GlassCrop>())
        {
            int column = (int)crop;
            int center = 185 + column * 228;
            if (game.GlassPage == GlassButton.Garden)
            {
                var stage = TinyFarmGlass.Stage(game.State, crop);
                if (stage == GlassStage.Empty)
                {
                    continue;
                }
                int art = stage switch
                {
                    GlassStage.Rooting => 0,
                    GlassStage.Growing => 1,
                    GlassStage.Ripe => 3,
                    _ => 2
                };
                BenchShadow(context, center, 486, 153);
                LogIllustration(context, $"glass-pot-{column}-{art}", new Native2DRect(center - 115, 262, 230, 230));
                continue;
            }
            int row = game.GlassPage == GlassButton.Curing ? 1 : 2;
            int size = game.GlassSelection == crop ? 208 : 145;
            BenchShadow(context, center, 495, size);
            LogIllustration(context, $"glass-food-{row}-{column}",
                new Native2DRect(center - size / 2, 504 - size, size, size));
        }
        if (game.GlassPage == GlassButton.Curing)
        {
            LogIllustration(context, $"glass-food-0-{(int)game.GlassSelection}", new Native2DRect(1082, 128, 90, 90));
        }
    }

    private void BenchShadow(NativeLayerFrameContext context, float center, float y, float width)
    {
        var rect = getLayout().UiRect(new Native2DRect(center - width / 2, y - 17, width, 34));
        context.Present(atmosphere, pass =>
            Paint(pass, Brush.Soft, rect, new Native2DTint(.23f, .09f, .04f, .69f)));
    }
}
