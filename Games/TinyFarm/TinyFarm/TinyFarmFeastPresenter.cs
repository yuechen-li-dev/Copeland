using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void PresentFeast(NativeLayerFrameContext context)
    {
        var scene = new Native2DRect(69, 170, 688, 387);
        if (game.FeastPage == FeastButton.Toast && game.State.Slice!.Feast is { Hosted: > 0 })
        {
            LogIllustration(context, "cheers", scene);
            return;
        }
        int day = game.Supper is null ? TinyFarmCommerce.Today(game.State) : TinyFarmFeast.Next(game.State);
        bool snow = TinyFarmCalendar.Date(day).Season == FarmSeason.Winter;
        LogIllustration(context, snow ? "solstice" : "dusk", scene);
        if (game.Supper is not { } menu)
        {
            return;
        }
        string? speaker = game.FeastPage switch
        {
            FeastButton.Kitchen => "Amaru-face",
            FeastButton.Sweets when game.LaleAttends => "portrait-2",
            FeastButton.Toast when menu.Speaker is { } guest => "portrait-" + (int)guest,
            FeastButton.Toast => "Amaru-face",
            _ => null
        };
        if (speaker is not null)
        {
            LogIllustration(context, speaker, new Native2DRect(318, 214, 190, 190));
        }

        for (int i = 0; i < 4; i++)
        {
            int size = (int)game.FeastPage == i ? 148 : 112;
            int center = 206 + i * 138;
            var rect = new Native2DRect(center - size / 2, 463 - size / 2, size, size);
            BenchShadow(context, center, 498, size);
            switch ((FeastButton)i)
            {
                case FeastButton.Roots:
                    int root = game.Definitions.Crop(menu.Heritage).Seasons!.ArtRow;
                    LogIllustration(context, "heritage-" + root, rect);
                    break;
                case FeastButton.Kitchen:
                    var page = game.Definitions.CookingRecipes.Single(row => row.OutputProduct == menu.Discovery);
                    int index = page.Note!.Illustration;
                    float u = index % 3 / 3f;
                    float v = index / 3 / 3f;
                    var uv = new Native2DUvRect(u, v, u + 1f / 3, v + 1f / 3);
                    context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                        getLayout().UiRect(rect), uv, painterlyResources.Get(sliceArt.Discoveries.Id), Native2DTint.White)));
                    break;
                case FeastButton.Tavern:
                    PresentHouseDish(context, getLayout().UiRect(rect), menu.Local);
                    break;
                case FeastButton.Sweets:
                    int sweet = TinyFarmGlass.Sweets.TakeWhile(row => row.Output != menu.Dessert).Count();
                    LogIllustration(context, "glass-food-2-" + sweet, rect);
                    break;
            }
        }
    }
}
