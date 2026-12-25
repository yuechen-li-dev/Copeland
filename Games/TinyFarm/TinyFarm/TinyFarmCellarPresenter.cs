using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void AddCrocks(TimeSpan elapsed)
    {
        AddDairy(elapsed);
        int day = TinyFarmCommerce.Today(game.State);
        var cellar = TinyFarmCellar.Progress(game.State);
        for (int i = 0; i < TinyFarmCellar.Capacity; i++)
        {
            double x = TinyFarmCellar.Column(i) + .5;
            var batch = cellar.Get(i);
            string pose = "crock-" + TinyFarmCellar.Stage(batch, day);
            VillageProp("stand-" + i, "stand", x, 8.15, elapsed, depth: 7.51);
            VillageProp("crock-" + i, pose, x, 7.7, elapsed, depth: 7.52);
            if (batch is not null)
            {
                VillageProp("starter-" + i, StarterArt(batch.Culture), x - .62, 7.94, elapsed, depth: 7.53);
                VillageProp("sample-" + i, "pickle-" + (int)batch.Recipe, x + .67, 7.94, elapsed, depth: 7.53);
            }
        }
    }

    private void CellarLights(VulkanOrderedQuadRenderer pass, float time)
    {
        float flicker = .23f + .038f * MathF.Sin(6 * time) + .02f * MathF.Sin(17 * time);
        Pool(pass, 5.8f, 1.6f, 3.2f, 3.2f, new Native2DTint(1, .54f, .11f, flicker));
        Pool(pass, 9.2f, 1.6f, 3.2f, 3.2f, new Native2DTint(1, .54f, .11f, flicker));
        var cellar = TinyFarmCellar.Progress(game.State);
        for (int i = 0; i < TinyFarmCellar.Capacity; i++)
        {
            var stage = TinyFarmCellar.Stage(cellar.Get(i), TinyFarmCommerce.Today(game.State));
            if (stage == CrockStage.Empty)
            {
                continue;
            }
            float x = TinyFarmCellar.Column(i) + .5f;
            for (int j = 0; j < 5; j++)
            {
                float phase = (time * .54f + i * .32f + j * .21f) % 1;
                float offset = .36f * MathF.Sin(i + j * 4.2f + phase * 2);
                float glow = MathF.Sin(MathF.PI * phase);
                float y = 6.55f - .68f * phase;
                if (stage == CrockStage.Working)
                {
                    Pool(pass, x + offset, y, .11f, .13f, new Native2DTint(.85f, .98f, 1, glow));
                }
                else
                {
                    Pool(pass, x + offset, y, .25f, .046f, new Native2DTint(1, .87f, .29f, glow));
                    Pool(pass, x + offset, y, .046f, .24f, new Native2DTint(1, .96f, .62f, glow));
                }
            }
        }
    }

    private void PresentTastingTable(NativeLayerFrameContext context)
    {
        LogIllustration(context, "culture-shelf", new Native2DRect(69, 170, 688, 387));
        bool journal = game.BookPage == CellarPage.Journal;
        var note = game.CurrentNote;
        var culture = journal ? note?.Batch.Culture ?? JarCulture.House : game.ViewedStarter;
        int size = journal ? 146 : 215;
        int x = journal ? 193 : 225;
        BenchShadow(context, x + size / 2, 475, size);
        LogIllustration(context, StarterArt(culture), new Native2DRect(x, 478 - size, size, size));
        if (journal)
        {
            BenchShadow(context, 533, 473, 198);
            LogIllustration(context, "culture-7", new Native2DRect(434, 287, 202, 202));
        }
        if (!journal || note is not null)
        {
            int center = journal ? 395 : 488;
            var recipe = journal ? note!.Batch.Recipe : game.Pickling;
            BenchShadow(context, center, 501, 180);
            LogIllustration(context, "pickle-" + (int)recipe, new Native2DRect(center - 91, 328, 182, 182));
        }
        if (note?.Tip > 0 && journal)
        {
            LogIllustration(context, "culture-8", new Native2DRect(534, 419, 99, 99));
        }
    }

    private void PresentCellar(NativeLayerFrameContext context)
    {
        if (game.BookPage == CellarPage.Dairy)
        {
            PresentDairy(context);
            return;
        }
        if (game.BookPage == CellarPage.Grand)
        {
            PresentGrand(context);
            return;
        }
        if (game.BookPage == CellarPage.Circle)
        {
            PresentCircle(context);
            return;
        }
        if (game.BookPage == CellarPage.Master)
        {
            PresentMaster(context);
            return;
        }
        if (game.BookPage == CellarPage.Vault)
        {
            PresentVault(context);
            return;
        }
        if (game.BookPage == CellarPage.Fruit)
        {
            PresentFruit(context);
            return;
        }
        if (game.BookPage == CellarPage.Brews)
        {
            PresentBrews(context);
            return;
        }
        if (game.BookPage != CellarPage.Crocks)
        {
            PresentTastingTable(context);
            return;
        }
        LogIllustration(context, "cellar-room", new Native2DRect(69, 170, 688, 387));
        var cellar = TinyFarmCellar.Progress(game.State);
        int day = TinyFarmCommerce.Today(game.State);
        for (int i = 0; i < TinyFarmCellar.Capacity; i++)
        {
            int center = 180 + i * 232;
            int width = game.Vessel == i ? 173 : 141;
            int height = width * 2 / 3;
            var batch = cellar.Get(i);
            BenchShadow(context, center, 521, width + 22);
            LogIllustration(context, "stand", new Native2DRect(center - width / 2, 530 - height, width, height));
            int size = width - 15;
            int baseY = 530 - height / 3;
            var rect = new Native2DRect(center - size / 2, baseY - size, size, size);
            LogIllustration(context, "crock-" + TinyFarmCellar.Stage(batch, day), rect);
            if (batch is not null)
            {
                LogIllustration(context, StarterArt(batch.Culture), new Native2DRect(center - 93, 454, 62, 62));
                LogIllustration(context, "pickle-" + (int)batch.Recipe, new Native2DRect(center + 29, 447, 71, 71));
            }
        }
        LogIllustration(context, "pickle-" + (int)game.Pickling, new Native2DRect(1080, 128, 99, 99));
    }
}
