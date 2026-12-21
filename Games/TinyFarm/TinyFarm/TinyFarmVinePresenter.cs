using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void AddOrchard(TimeSpan elapsed)
    {
        var orchard = TinyFarmVine.Progress(game.State);
        int day = TinyFarmCommerce.Today(game.State);
        for (int i = 0; i < TinyFarmVine.Sites; i++)
        {
            double x = TinyFarmVine.Column(i) + .5;
            var stage = TinyFarmVine.Stage((Fruit)i, orchard.Get((Fruit)i), day);
            if (stage == FruitStage.Empty)
            {
                VillageProp("stake-" + i, "sign", x, 8.94, elapsed, size: .74);
                VillageProp("marker-" + i, "fresh-" + i, x, 8.4, elapsed, depth: 8.95);
                continue;
            }
            VillageProp("orchard-" + i, $"tree-{i}-{stage}", x, 8.92, elapsed, depth: 8.51);
            AddTuft("roots-" + i, x - .42, 8.96, elapsed, .77, false);
            AddTuft("roots-east-" + i, x + .46, 8.97, elapsed, .59, true);
        }
    }

    private void PresentFruit(NativeLayerFrameContext context)
    {
        int index = (int)game.SelectedFruit;
        string raw = game.SelectedFruit == Fruit.Pineapple ? "glass-food-0-2" : "fresh-" + index;
        string bottle = "bottle-" + TinyFarmVine.Fruits[index].Brew;
        var table = new Native2DRect(69, 170, 688, 387);
        if (game.FruitMode == CellarButton.Orchard && game.SelectedFruit != Fruit.Pineapple)
        {
            LogIllustration(context, "orchard", table);
            var tree = TinyFarmVine.Progress(game.State).Get(game.SelectedFruit);
            var stage = TinyFarmVine.Stage(game.SelectedFruit, tree, TinyFarmCommerce.Today(game.State));
            var first = tree is { Picks: > 0 } ? FruitStage.Regrowing : FruitStage.Young;
            FruitStage[] stages = [first, FruitStage.Bloom, FruitStage.Ripe];
            for (int i = 0; i < stages.Length; i++)
            {
                int x = 181 + 223 * i;
                int size = stage == stages[i] ? 235 : 183;
                int width = stages[i] == FruitStage.Young ? size * 3 / 4 : size;
                BenchShadow(context, x, 511, width - 13);
                LogIllustration(context, $"tree-{index}-{stages[i]}",
                    new Native2DRect(x - width / 2, 514 - size, width, size));
            }
        }
        else
        {
            LogIllustration(context, "culture-shelf", table);
            string left = raw;
            string middle = "fruit-press";
            string right = "juice-" + index;
            if (game.FruitMode == CellarButton.Vinegar)
            {
                left = bottle;
                middle = "vinegar";
                right = "slaw";
            }
            if (game.FruitMode == CellarButton.Orchard)
            {
                middle = "glass-pot-2-3";
                right = bottle;
            }
            BenchShadow(context, 395, 478, 229);
            BenchShadow(context, 219, 492, 158);
            BenchShadow(context, 573, 502, 160);
            LogIllustration(context, middle, new Native2DRect(273, 230, 246, 254));
            LogIllustration(context, left, new Native2DRect(136, 333, 166, 170));
            LogIllustration(context, right, new Native2DRect(489, 327, 172, 182));
        }
        LogIllustration(context, raw, new Native2DRect(1082, 130, 92, 86));
    }
}
