using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void AddVats(TimeSpan elapsed)
    {
        var book = TinyFarmBrewing.Progress(game.State);
        for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
        {
            double x = TinyFarmCellar.Column(i) + .5;
            var batch = book.Get(i);
            string pose = "vat-" + TinyFarmBrewing.Stage(batch, TinyFarmCommerce.Today(game.State));
            VillageProp("vat-" + i, pose, x, 7.92, elapsed, depth: 7.53);
            if (batch is not null)
            {
                VillageProp("yeast-" + i, StarterArt(batch.Culture), x - .73, 8.02, elapsed, depth: 7.54);
                VillageProp("drink-" + i, "bottle-" + batch.Recipe, x + .72, 8.02, elapsed, depth: 7.54);
            }
        }
    }

    private void BrewhouseLights(VulkanOrderedQuadRenderer pass, float time)
    {
        Pool(pass, 7.6f, 1.6f, 3, 3, new Native2DTint(1, .64f, .16f, .19f + .03f * MathF.Sin(time * 5)));
        var book = TinyFarmBrewing.Progress(game.State);
        for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
        {
            var stage = TinyFarmBrewing.Stage(book.Get(i), TinyFarmCommerce.Today(game.State));
            if (stage == VatStage.Empty)
            {
                continue;
            }
            for (int j = 0; j < 6; j++)
            {
                float rise = (time * .4f + .17f * j) % 1;
                float x = TinyFarmCellar.Column(i) + .5f + .42f * MathF.Sin(j * 3.8f + rise + i);
                float y = 6.8f - rise * .91f;
                float glow = MathF.Sin(rise * MathF.PI);
                if (stage == VatStage.Brewing)
                {
                    Pool(pass, x, y, .13f, .13f, new Native2DTint(1, .86f, .56f, glow));
                }
                else
                {
                    var tint = new Native2DTint(.76f, 1, .51f, glow);
                    Pool(pass, x, y, .32f, .06f, tint);
                    Pool(pass, x, y, .06f, .32f, tint);
                }
            }
        }
    }

    private void PresentBrews(NativeLayerFrameContext context)
    {
        var plan = game.BrewPreview;
        if (game.ReadingBrews)
        {
            LogIllustration(context, "culture-shelf", new Native2DRect(69, 170, 688, 340));
            LogIllustration(context, "culture-7", new Native2DRect(411, 249, 212, 212));
            if (game.BrewRecord is not null)
            {
                BenchShadow(context, 285, 445, 175);
                BenchShadow(context, 403, 460, 167);
                LogIllustration(context, StarterArt(plan.Culture), new Native2DRect(204, 284, 168, 168));
                LogIllustration(context, "bottle-" + plan.Recipe, new Native2DRect(307, 264, 190, 206));
            }
            return;
        }
        LogIllustration(context, "brewhouse", new Native2DRect(69, 170, 688, 340));
        var book = TinyFarmBrewing.Progress(game.State);
        for (int i = 0; i < TinyFarmBrewing.Capacity; i++)
        {
            var batch = book.Get(i);
            var stage = TinyFarmBrewing.Stage(batch, TinyFarmCommerce.Today(game.State));
            int x = 180 + i * 232;
            int width = i == game.Vessel ? 197 : 158;
            int height = width * 9 / 10;
            BenchShadow(context, x, 468, width + 8);
            LogIllustration(context, "vat-" + stage, new Native2DRect(x - width / 2, 476 - height, width, height));
            if (batch is not null || i == game.Vessel)
            {
                var preview = batch ?? plan;
                LogIllustration(context, StarterArt(preview.Culture), new Native2DRect(x - 98, 421, 64, 64));
                LogIllustration(context, "bottle-" + preview.Recipe, new Native2DRect(x + 36, 406, 74, 81));
            }
        }
        LogIllustration(context, "bottle-" + plan.Recipe, new Native2DRect(1096, 126, 78, 86));
    }
}
