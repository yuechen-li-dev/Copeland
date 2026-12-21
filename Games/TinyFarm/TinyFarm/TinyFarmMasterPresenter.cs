using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private string StarterArt(JarCulture culture)
    {
        if (culture == JarCulture.Farm && game.State.Slice?.Master?.Line is { } line)
        {
            return "line-" + line.Root;
        }
        return "culture-" + (int)culture;
    }

    private void AddWorkshop(TimeSpan elapsed)
    {
        var book = TinyFarmMaster.Progress(game.State);
        VillageProp("bench", "ice-bench", 3.5, 8, elapsed, depth: 7.52);
        if (book.Line is not null)
        {
            VillageProp("line", "line-" + book.Line.Root, 3.26, 7.12, elapsed, depth: 7.55);
        }
        VillageProp("scales", "ice-scale", 7.5, 7.95, elapsed, depth: 7.52);
        if (book.Weights > 0)
        {
            VillageProp("press-stones", "weights", 6.67, 8.08, elapsed, depth: 7.55, size: .72);
        }
        if (book.Coil > 0)
        {
            VillageProp("copper", "coil", 8.25, 8.11, elapsed, depth: 7.57, size: .8);
        }
        if (book.Bath == 0)
        {
            VillageProp("ice-sign", "sign", 11.5, 7.99, elapsed);
            return;
        }
        VillageProp("tub", "bath", 11.5, 8, elapsed, depth: 7.52);
        if (book.Cooling is not null)
        {
            var bottle = TinyFarmVault.Progress(game.State).Bottles.Single(row => row.Store == BottleStore.Cold);
            VillageProp("chilled", BottleArt(bottle), 11.5, 7.13, elapsed, depth: 7.56, size: 1.38);
        }
    }

    private void ChamberLights(VulkanOrderedQuadRenderer pass, float time)
    {
        Pool(pass, 7.5f, 2.1f, 4, 4, new Native2DTint(1, .59f, .16f, .15f));
        Pool(pass, 4.2f, 6.36f, 2, 2, new Native2DTint(1, .67f, .24f, .22f + .05f * MathF.Sin(5 * time)));
        var book = TinyFarmMaster.Progress(game.State);
        if (book.Bath == 0)
        {
            return;
        }
        bool ready = book.Cooling?.Due <= TinyFarmCommerce.Today(game.State);
        for (int i = 0; i < 12; i++)
        {
            float phase = (time * .28f + i * .618f) % 1;
            float x = 11.5f + .81f * MathF.Sin(time + i * 1.9f);
            float y = 6.68f - phase * 1.52f;
            float glow = MathF.Sin(phase * MathF.PI);
            Pool(pass, x, y, .61f, .25f, new Native2DTint(.39f, .97f, 1, glow * .2f));
            if (ready)
            {
                var flash = new Native2DTint(1, 1, .72f, glow);
                Pool(pass, x, y, .28f, .045f, flash);
                Pool(pass, x, y, .045f, .28f, flash);
            }
        }
    }

    private void PresentMaster(NativeLayerFrameContext context)
    {
        int index = game.MasterIndex;
        var state = game.State;
        var book = TinyFarmMaster.Progress(state);
        LogIllustration(context, "ice-room", new Native2DRect(69, 170, 658, 337));
        switch (game.MasterTab)
        {
            case CellarButton.House:
                Draw("ice-bench", 310, 237, 246);
                Draw("line-" + (book.Line?.Root ?? index), 497, 190, 187);
                break;
            case CellarButton.Equipment:
            case CellarButton.Trade:
                string[] pieces = ["weights", "coil", "bath"];
                for (int i = 0; i < pieces.Length; i++)
                {
                    int size = index == i ? 218 : 124;
                    Draw(pieces[i], 205 + 191 * i, size, size);
                }
                break;
            case CellarButton.Ice:
                Draw("bath", 357, 256, 237);
                var vault = TinyFarmVault.Progress(state);
                int[] choices = game.ColdChoices(vault);
                if (index < choices.Length)
                {
                    Draw(BottleArt(vault.Bottles[choices[index]]), 530, 134, 146);
                }
                break;
            case CellarButton.Forecast:
                Draw("ice-scale", 404, 223, 229);
                if (game.Forecast is { } forecast)
                {
                    int offset = index - TinyFarmCellar.Recipes.Count;
                    string drink = offset < 0 ? "pickle-" + index : "bottle-" + (Brew)offset;
                    Draw(drink, 549, 135, 144);
                    Draw(StarterArt(forecast.Culture), 244, 127, 132);
                }
                break;
        }

        void Draw(string sprite, int x, int width, int height)
        {
            BenchShadow(context, x, 468, width);
            LogIllustration(context, sprite, new Native2DRect(x - width / 2, 479 - height, width, height));
        }
    }
}
