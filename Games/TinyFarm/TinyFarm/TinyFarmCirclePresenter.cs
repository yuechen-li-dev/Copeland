using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void PresentCircle(NativeLayerFrameContext context)
    {
        LogIllustration(context, "tasting-table", new Native2DRect(69, 170, 658, 348));
        int center = 398;
        ProductId? product = game.SelectionSample?.Product;
        if (game.CircleTab is CellarButton.Together or CellarButton.Palates)
        {
            center = 490;
            var partner = game.Coauthor;
            if (game.CircleTab == CellarButton.Together)
            {
                product = partner.Dish.Id;
            }
            else
            {
                product = game.SharedTaste?.Product ?? TinyFarmCircle.Book(game.State, partner.Guest).Gift?.Sample.Product;
            }
        }
        int size = center == 398 ? 142 : 184;
        BenchShadow(context, center, 479, size);
        string image = product is { } item ? ServingArt(item) : "invitation";
        LogIllustration(context, image, new Native2DRect(center - size / 2, 493 - size, size, size));
    }

    private static string ServingArt(ProductId product)
    {
        if (product == TinyFarmVault.Blend)
        {
            return "decanter";
        }
        foreach (var brew in Enum.GetValues<Brew>())
        {
            if (TinyFarmBrewing.Recipes[(int)brew].Drink.Id == product)
            {
                return "bottle-" + brew;
            }
        }
        for (int i = 0; i < TinyFarmVine.Fruits.Count; i++)
        {
            if (TinyFarmVine.Fruits[i].Juice.Id == product)
            {
                return "juice-" + i;
            }
        }
        for (int i = 0; i < TinyFarmCellar.Recipes.Count; i++)
        {
            var row = TinyFarmCellar.Recipes[i];
            if (row.Young.Id == product || row.Mature.Id == product)
            {
                return "pickle-" + i;
            }
        }
        return "joint-" + TinyFarmCircle.Partners.TakeWhile(row => row.Dish.Id != product).Count();
    }
}
