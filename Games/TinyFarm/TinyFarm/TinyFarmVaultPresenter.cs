using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private string BarrelArt(Vintage? wine)
    {
        if (wine is null)
        {
            return "cask-0";
        }
        int age = TinyFarmCommerce.Today(game.State) - wine.Drawn;
        return age >= TinyFarmCalendar.SeasonLength ? "cask-2" : "cask-1";
    }

    private static string RackArt(BottleStore place) => place == BottleStore.Reserve ? "cabinet" : "rack";

    // The shelf positions are relative to the painted rack, shared by both views.
    private static IEnumerable<(WineBottle Bottle, double X, double Y)> Shelf(VaultProgress book, BottleStore place)
    {
        int slot = 0;
        foreach (var bottle in book.Bottles)
        {
            if (bottle.Store != place)
            {
                continue;
            }
            double x = .5 + (slot % 3 - 1) * .22;
            double y = .399 + slot / 3 * .213;
            yield return (bottle, x, y);
            slot++;
        }
    }

    private static string BottleArt(WineBottle bottle) =>
        bottle.Second is null ? "bottle-" + bottle.First.Recipe : "decanter";

    private void AddVault(TimeSpan elapsed)
    {
        var book = TinyFarmVault.Progress(game.State);
        DrawRack(0, BottleStore.West);
        DrawBarrel(1, book.Oak);
        DrawRack(2, BottleStore.Reserve);
        DrawBarrel(3, book.Mulberry);
        DrawRack(4, BottleStore.East);

        void DrawRack(int index, BottleStore place)
        {
            double x = TinyFarmVault.Column(index) + .5;
            VillageProp("vault-" + index, RackArt(place), x, 7.97, elapsed, depth: 7.52);
            if (place == BottleStore.Reserve)
            {
                return;
            }
            int slot = 0;
            foreach (var (bottle, across, down) in Shelf(book, place))
            {
                double size = bottle.Second is null ? .57 : .48;
                VillageProp($"slot-{index}-{slot++}", BottleArt(bottle), x + (across - .5) * 2,
                    7.97 - (1 - down) * 2.38, elapsed, depth: 7.55, size: size);
            }
        }

        void DrawBarrel(int index, Vintage? wine)
        {
            double x = TinyFarmVault.Column(index) + .5;
            VillageProp("vault-" + index, BarrelArt(wine), x, 7.97, elapsed, depth: 7.52);
            if (wine is not null)
            {
                VillageProp("sample-" + index, "bottle-" + wine.Recipe, x + .66, 8.1, elapsed, depth: 7.55);
            }
        }
    }

    private void VaultLights(VulkanOrderedQuadRenderer pass, float time)
    {
        foreach (float x in new[] { 5.42f, 9.58f })
        {
            Pool(pass, x, 1.57f, 2.7f, 3.2f, new Native2DTint(1, .64f, .16f, .24f + .04f * MathF.Sin(time * 4 + x)));
        }
        var book = TinyFarmVault.Progress(game.State);
        if (book.Count(BottleStore.Reserve) > 0)
        {
            Pool(pass, 7.5f, 6.6f, .82f, .82f, new Native2DTint(1, .85f, .3f, .55f + .24f * MathF.Sin(time * 3)));
        }
    }

    private void PresentVault(NativeLayerFrameContext context)
    {
        var book = TinyFarmVault.Progress(game.State);
        var (index, other) = game.Selection(book);
        var bottle = book.Bottles.ElementAtOrDefault(index);
        var partner = book.Bottles.ElementAtOrDefault(other);
        LogIllustration(context, "vault-hall", new Native2DRect(69, 170, 658, 337));
        if (game.Wood != Cask.None)
        {
            var wine = book.Get(game.Wood);
            var vat = TinyFarmBrewing.Progress(game.State).Get(game.DrawVat);
            Draw(BarrelArt(wine), 390, 246, 248);
            if ((wine?.Recipe ?? vat?.Recipe) is Brew recipe)
            {
                Draw("bottle-" + recipe, 538, 129, 139);
            }
        }
        else if (game.Station == CellarButton.Blend)
        {
            Draw("decanter", 399, 195, 242);
            if (bottle is not null)
            {
                Draw(BottleArt(bottle), 228, 139, 157);
            }
            if (partner is not null)
            {
                Draw(BottleArt(partner), 564, 139, 157);
            }
        }
        else
        {
            Draw(RackArt(game.Rack), 347, 211, 252);
            if (game.Rack != BottleStore.Reserve)
            {
                foreach (var (stored, across, down) in Shelf(book, game.Rack))
                {
                    int x = 242 + (int)(211 * across);
                    int y = 227 + (int)(252 * down);
                    LogIllustration(context, BottleArt(stored), new Native2DRect(x - 21, y - 43, 42, 43));
                }
            }
            if (bottle is not null)
            {
                Draw(BottleArt(bottle), 529, 156, 175);
            }
        }

        void Draw(string sprite, int x, int width, int height)
        {
            BenchShadow(context, x, 468, width);
            LogIllustration(context, sprite, new Native2DRect(x - width / 2, 479 - height, width, height));
        }
    }
}
