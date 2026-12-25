using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void PresentDairy(NativeLayerFrameContext context)
    {
        var batch = game.MilkBatch;
        int day = TinyFarmCommerce.Today(game.State);
        int station = game.DairyStation;
        if (station == 4 && game.SelectedNote is { } note)
        {
            day = note.Finished;
        }
        string pose = "milk-" + (batch?.Recipe ?? game.MilkRecipe);
        string side = "milk-pot";
        if (batch?.Pressed > 0)
        {
            pose = batch.Age(day) >= 28 ? "milk-aged" : "milk-wheel";
            side = "milk-press";
        }
        else if (batch is null && station >= 2)
        {
            pose = "milk-press";
            side = "milk-wheel";
        }
        else if (pose == "milk-Curd")
        {
            side = "milk-rennet";
        }
        else if (batch is null)
        {
            side = "milk-bottle";
        }
        LogIllustration(context, side, new Native2DRect(244, 236, 121, 151));
        LogIllustration(context, pose, new Native2DRect(97, 272, 209, 186));
    }

    private void AddDairy(TimeSpan elapsed)
    {
        if (!TinyFarmDairy.Enabled(game.State))
        {
            return;
        }
        var book = TinyFarmDairy.Progress(game.State);
        int day = TinyFarmCommerce.Today(game.State);
        VillageProp("cheese-press", "milk-press", 10.68, 4.07, elapsed);
        VillageProp("milk-table", "stand", 4.71, 4.19, elapsed, size: .97);
        VillageProp("cheese-table", "stand", 9.18, 4.19, elapsed, size: .88);
        for (int i = 0; i < 2; i++)
        {
            var pot = book.Pot(i);
            string pose = pot is not null && day >= pot.Due ? "milk-" + pot.Recipe : "milk-pot";
            double x = 4.19 + i * 1.02;
            VillageProp("dairy-pot-" + i, pose, x, 3.78, elapsed, depth: 4.21);
            if (pot is not null && day < pot.Due)
            {
                string marker = pot.Recipe == DairyRecipe.Curd ? "milk-rennet" : "milk-bottle";
                VillageProp("setting-" + i, marker, x + .32, 3.91, elapsed, depth: 4.22, size: .66);
            }
            if (book.Shelf(i) is { } wheel)
            {
                string rind = wheel.Age(day) >= 28 ? "milk-aged" : "milk-wheel";
                VillageProp("dairy-wheel-" + i, rind, 8.78 + i * .83, 3.83, elapsed, depth: 4.21, size: .83);
            }
        }
    }
}
