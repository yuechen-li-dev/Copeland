using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private static int DairyPose(DairyAnimal animal)
    {
        int young = animal.Kind == DairyKind.Cow ? 0 : 8;
        return animal.Adult ? young + 4 : young;
    }

    private static (double X, double Y) BarnStop(BarnGoal goal, DairyKind kind)
    {
        double side = kind == DairyKind.Cow ? -1 : 1;
        return goal switch
        {
            BarnGoal.Manger => (4.36 + side * 1.36, 5.52),
            BarnGoal.Graze => (4.8 + side * 1.48, 7.4),
            BarnGoal.Browse => (12.5 + side * 1.25, 6.51),
            BarnGoal.Company => (8 + side * 1.09, 7.05),
            _ => (8 + side * .94, 4.94)
        };
    }

    private void AddBarnyard(TimeSpan elapsed)
    {
        if (game.State.Slice?.Barn is not { } barn)
        {
            VillageProp("old-barn", "barn-ruin", 8, 4.79, elapsed);
            return;
        }
        VillageProp("dairy", "barn", 8, 4.84, elapsed);
        if (barn.Grazing is { } land)
        {
            AddPaddocks(land, elapsed);
        }
        string manger = barn.Herd.All(animal => animal.Meals.Count == 0) ? "bird-12" : "manger";
        VillageProp("manger", manger, 4.36, 5.26, elapsed);
        foreach (var animal in barn.Herd)
        {
            AddDairyAnimal(animal, elapsed);
        }
    }

    private void AddDairyAnimal(DairyAnimal animal, TimeSpan elapsed)
    {
        var start = BarnStop(animal.From, animal.Kind);
        var end = BarnStop(animal.Goal, animal.Kind);
        int ticks = 60 * game.Host.Rates.NormalRealSecondsPerGameMinute;
        double fraction = (game.Host.FieldStepsAdvanced % ticks) / (double)ticks;
        double minutes = game.State.Minute - animal.Since + fraction;
        double t = Math.Clamp(minutes / TinyFarmBarn.TravelMinutes, 0, 1);
        double x = start.X + (end.X - start.X) * t;
        double y = start.Y + (end.Y - start.Y) * t;
        int pose = DairyPose(animal);
        bool mirror = animal.Kind == DairyKind.Goat;
        double phase = elapsed.TotalSeconds + (mirror ? 1.2 : 0);
        if (t < 1 && start != end)
        {
            mirror = end.X < start.X;
            if (Math.Sin(phase * 10) > 0)
            {
                pose++;
            }
            y -= Math.Abs(Math.Sin(phase * 5)) * .079;
        }
        else if (animal.Goal == BarnGoal.Sleep)
        {
            pose += 3;
        }
        else if (animal.Goal is BarnGoal.Browse or BarnGoal.Graze or BarnGoal.Manger)
        {
            if (animal.Goal == BarnGoal.Browse)
            {
                mirror = false;
            }
            if (Math.Sin(phase * 1.44) > -.25)
            {
                pose += 2;
            }
            x += Math.Sin(phase * .49) * .12;
        }
        double size = animal.Adult ? 1 : 1 + animal.Growth * .066;
        string frame = CoatFrame(TinyFarmNursery.Home(animal.Kind), animal.Adult) ?? "dairy-" + pose;
        VillageProp("dairy-" + animal.Kind, frame, x, y, elapsed, mirror, size: size);
    }
}
