using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private static int WoolPose(FibreKind kind, FibreAnimal? animal)
    {
        int first = 3 * (int)kind;
        if (animal is not { Adult: true })
        {
            return first;
        }
        if (kind is not (FibreKind.Duck or FibreKind.Pig) && !animal.Ready)
        {
            return first + 2;
        }
        return first + 1;
    }

    private void PresentWool(NativeLayerFrameContext context)
    {
        string pose;
        string? detail = null;
        if (game.WoolPage == WoolButton.Pens)
        {
            pose = CoatFrame(TinyFarmNursery.Home(game.Pen), game.Resident?.Adult == true)
                ?? "wool-" + WoolPose(game.Pen, game.Resident);
            if (game.Pen == FibreKind.Alpaca && !TinyFarmWoodland.Introduced(game.State))
            {
                detail = "Amaru-face";
            }
            else if (game.Resident is null)
            {
                detail = "wool-" + ((int)game.Pen * 3 + 1);
            }
            else if (game.Resident.Ready)
            {
                detail = game.Pen is FibreKind.Sheep or FibreKind.Alpaca ? "shears" : "raw-" + game.Pen;
            }
        }
        else if (game.WoolPage == WoolButton.Wheel)
        {
            pose = game.Pen == FibreKind.Pig ? "hog-brush" : "spinner";
            detail = "raw-" + game.Pen;
        }
        else
        {
            var stage = game.WoolPage == WoolButton.Samples
                ? game.Thread?.Stage ?? YarnStage.Natural : TinyFarmWool.Colour(game.DyeChoice);
            pose = "yarn-" + stage;
            detail = "dyepot";
            if (game.WoolPage == WoolButton.Samples)
            {
                detail = game.Thread is { } sample ? "raw-" + sample.Kind : "spinner";
            }
        }
        if (detail is not null)
        {
            Draw(detail, 319, 244, 126);
        }
        Draw(pose, detail is null ? 240 : 195, 254, 193);

        void Draw(string image, float center, float top, float size)
        {
            var frame = village.Frame(image);
            float fit = size / Math.Max(frame.Width, frame.Height);
            float width = frame.Width * fit;
            float height = frame.Height * fit;
            LogIllustration(context, image, new Native2DRect(center - width / 2, top + size - height, width, height));
        }
    }

    private void AddGreen(TimeSpan elapsed)
    {
        var book = TinyFarmWool.Progress(game.State);
        VillageProp("wood-path", "hunt-basket", 14.43, 6.98, elapsed);
        if (book.Brush)
        {
            VillageProp("packed-brush", "hog-brush", 13.99, 7.15, elapsed);
        }
        VillageProp("wheel", "spinner", 11.19, 4.76, elapsed);
        VillageProp("vat", "dyepot", 12.95, 4.81, elapsed);
        string rack = book.Animals.Any(row => row.Rack.Count > 0) ? "manger" : "bird-12";
        VillageProp("green-rack", rack, 5.59, 4.69, elapsed);
        if (book.Bath is { } bath)
        {
            VillageProp("dye-yarn", "yarn-" + bath.Stage, 13.51, 4.98, elapsed);
        }
        foreach (var animal in book.Animals)
        {
            var start = WoolStop(animal.Kind, animal.From);
            var end = WoolStop(animal.Kind, animal.Goal);
            int ticks = 60 * game.Host.Rates.NormalRealSecondsPerGameMinute;
            double fraction = (game.Host.FieldStepsAdvanced % ticks) / (double)ticks;
            double t = Math.Clamp((game.State.Minute - animal.Since + fraction) / TinyFarmBarn.TravelMinutes, 0, 1);
            double x = start.X + (end.X - start.X) * t;
            double y = start.Y + (end.Y - start.Y) * t;
            double phase = elapsed.TotalSeconds + (int)animal.Kind * 1.52;
            bool moving = t < 1 && start != end;
            bool mirror = moving ? end.X < start.X : x > 8;
            int pose = WoolPose(animal.Kind, animal);
            if (moving)
            {
                y -= Math.Abs(Math.Sin(phase * 7)) * .11;
            }
            else if (animal.Goal == WoolGoal.Pond)
            {
                x += Math.Sin(phase * .52) * .42;
                y += Math.Sin(phase * 2.6) * .055;
                if (animal.Adult && Math.Cos(phase * 1.5) < -.45)
                {
                    pose++;
                }
            }
            else if (animal.Goal == WoolGoal.Meadow)
            {
                x += Math.Sin(phase * .59) * .44;
                if (animal.Kind == FibreKind.Rabbit)
                {
                    y -= Math.Max(0, Math.Sin(phase * 3)) * .13;
                }
            }
            double size = animal.Adult ? 1 : 1 + animal.Growth * .056;
            string frame = "wool-" + pose;
            if (animal.Adult && animal.Goal == WoolGoal.Rooting)
            {
                frame = "wool-14";
                x += Math.Sin(phase * 2) * .15;
            }
            if (animal.Ready && animal.Goal == WoolGoal.Ridge && Math.Sin(phase) < .1)
            {
                frame = "alpaca-graze";
            }
            if (mirror && animal.Kind is FibreKind.Pig or FibreKind.Alpaca)
            {
                frame += "-left";
            }
            string? coat = CoatFrame(TinyFarmNursery.Home(animal.Kind), animal.Adult);
            VillageProp("flock-" + animal.Kind, coat ?? frame, x, y, elapsed, mirror: coat is not null && !mirror, size: size);
        }
    }

    private static (double X, double Y) WoolStop(FibreKind kind, WoolGoal goal)
    {
        if (kind == FibreKind.Pig)
        {
            return goal switch
            {
                WoolGoal.Nest or WoolGoal.Shelter => (6.37, 6.32),
                WoolGoal.Trough => (4.67, 6.98),
                WoolGoal.Rooting => (9.65, 8.11),
                _ => (4.45, 8.48)
            };
        }
        if (kind == FibreKind.Alpaca)
        {
            return goal switch
            {
                WoolGoal.Nest or WoolGoal.Shelter => (10.26, 6.64),
                WoolGoal.Trough => (9.43, 5.81),
                WoolGoal.Ridge => (12.87, 8.14),
                _ => (9.19, 7.23)
            };
        }
        double index = (int)kind;
        return goal switch
        {
            WoolGoal.Nest => (6.84 + index * 1.31, 4.14),
            WoolGoal.Pond => (2.63, 5.66),
            WoolGoal.Shelter => (6.85 + index * 1.37, 5.11),
            WoolGoal.Trough => (4.84 + index * 1.41, 5.73),
            _ when kind == FibreKind.Duck => (3.43, 7.42),
            _ when kind == FibreKind.Rabbit => (5.86, 7.19),
            _ => (11.42, 7.34)
        };
    }
}
