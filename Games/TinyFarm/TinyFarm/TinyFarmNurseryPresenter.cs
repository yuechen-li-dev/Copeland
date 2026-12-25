using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using static TinyFarm.Core.TinyFarmNursery;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private string? CoatFrame(AnimalHome home, bool adult)
    {
        if (game.State.Slice?.Nursery is null)
        {
            return null;
        }
        var coat = Line(game.State, home).Coat;
        return coat == Marking.Native ? null : FamilyFrame(home, adult, coat);
    }

    private static string FamilyFrame(AnimalHome home, bool adult, Marking coat)
    {
        if (coat != Marking.Native)
        {
            string sheet = adult ? "coats" : "babies";
            return $"{sheet}-{Species(home)}-{coat}";
        }
        if (Hen(home))
        {
            if (!adult)
            {
                return "bird-0";
            }
            return home == AnimalHome.HenTwo ? "bird-8" : "bird-4";
        }
        if (home is AnimalHome.Cow or AnimalHome.Goat)
        {
            int start = home == AnimalHome.Goat ? 8 : 0;
            return "dairy-" + (start + (adult ? 4 : 0));
        }
        int first = 3 * (home - AnimalHome.Duck);
        return "wool-" + (first + (adult ? 1 : 0));
    }

    private void PresentNursery(NativeLayerFrameContext context)
    {
        var state = game.State;
        var book = Book(state);
        if (game.TreeOpen)
        {
            int start = game.TreeStart;
            for (int i = start; i < Math.Min(start + 4, game.FamilyTree.Length); i++)
            {
                var row = game.FamilyTree[i];
                string image = FamilyFrame(row.Animal.Home, row.Animal.Adult, row.Line.Coat);
                Draw(image, 204 + (i - start) * 286, 297, 129);
            }
            return;
        }
        if (game.RegisterOpen && book.Retired.Count == 0)
        {
            Draw("babies-Sheep-Chestnut", 238, 352, 208);
            return;
        }
        var animal = game.RegisterOpen ? book.Retired[game.FamilyIndex].Animal : game.FamilyAnimal;
        var line = Line(state, animal.Home, animal.HomeDay);
        Draw(FamilyFrame(animal.Home, animal.Adult, line.Coat), 239, 273, 167);
        if (!game.RegisterOpen && (book.Pending is null || book.Pending.Home == animal.Home))
        {
            var child = Child(line, game.Partner);
            Draw(FamilyFrame(animal.Home, false, child.Coat), 1070, 404, 186);
        }

        void Draw(string image, float x, float y, float size)
        {
            var frame = village.Frame(image);
            float fit = size / Math.Max(frame.Width, frame.Height);
            float width = frame.Width * fit;
            float height = frame.Height * fit;
            LogIllustration(context, image, new Native2DRect(x - width / 2, y - height / 2, width, height));
        }
    }

    private void AddCommon(TimeSpan elapsed)
    {
        var state = game.State;
        var book = Book(state);
        if (book.Pending is { } pair && Due(pair) <= TinyFarmCommerce.Today(state))
        {
            var child = Child(Line(state, pair.Home), pair.Mate);
            double hop = Math.Max(0, Math.Sin(elapsed.TotalSeconds * 3)) * .08;
            VillageProp("nursery", FamilyFrame(pair.Home, false, child.Coat), 8.83, 3.42 - hop, elapsed);
        }

        int count = book.Retired.Count;
        if (count == 0)
        {
            return;
        }
        int first = game.VisitingElder >= 0 && game.VisitingElder < count ? game.VisitingElder : count - 1;
        for (int i = 0; i < Math.Min(count, 6); i++)
        {
            int index = (first - i + count) % count;
            var elder = book.Retired[index].Animal;
            var coat = Line(state, elder.Home, elder.HomeDay).Coat;
            double phase = elapsed.TotalSeconds * .56 + index * 2.64;
            double x = 3.6 + i % 3 * 4.31 + Math.Sin(phase) * .91;
            double y = 5.14 + i / 3 * 2.26 + Math.Cos(phase * .56) * .34;
            y -= .046 * Math.Abs(Math.Sin(phase * 8));
            if (TinyFarmShow.Titles(state, elder) > 0)
            {
                VillageProp("champion-" + index, "show-Gold", x + .58, y + .04, elapsed, depth: y + .07, size: .62);
            }
            VillageProp("elder-" + index, FamilyFrame(elder.Home, true, coat), x, y, elapsed,
                mirror: Math.Cos(phase) > 0);
        }
    }
}
