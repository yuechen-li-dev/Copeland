using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private static int HenPose(int index, Chicken bird)
    {
        if (!bird.Adult)
        {
            return 0;
        }
        return index == 1 ? 8 : 4;
    }

    private void AddPasture(TimeSpan elapsed)
    {
        var yard = game.State.Slice!.Pasture!;
        if (yard.Coop == 0)
        {
            VillageProp("henhouse", "coop-ruin", 8, 4.35, elapsed);
            return;
        }
        if (TinyFarmNursery.Enabled(game.State))
        {
            VillageProp("common-path", "babies-Sheep-Chestnut", 3.5, 3.94, elapsed, size: 1.28);
        }
        if (TinyFarmWool.Enabled(game.State))
        {
            VillageProp("wool-path", "spinner", 2.5, 6.97, elapsed, size: .84);
        }
        if (TinyFarmBarn.Enabled(game.State))
        {
            VillageProp("barn-path", "cow-sign", 13.5, 6.93, elapsed);
        }
        VillageProp("henhouse", "coop", 8, 4.52, elapsed);
        VillageProp("feeder", yard.Feed.Count > 0 ? "bird-13" : "bird-12", 4.95, 4.93, elapsed);
        VillageProp("nest", yard.Eggs > 0 ? "bird-15" : "bird-14", 11.05, 4.93, elapsed);
        bool roosting = game.State.Minute % 1440 is >= 1140 or < 360;
        for (int i = 0; i < yard.Flock.Count; i++)
        {
            var bird = yard.Flock[i];
            int pose = HenPose(i, bird);
            var coat = CoatFrame((AnimalHome)i, bird.Adult);
            if (roosting)
            {
                double perch = 8 + (i - (yard.Flock.Count - 1) * .5) * .84;
                VillageProp("hen-" + i, coat ?? "bird-" + (pose + 3), perch, 4.07, elapsed, depth: 4.53, size: .82);
                continue;
            }

            double phase = elapsed.TotalSeconds * .68 + i * 2.35;
            double speed = Math.Cos(phase);
            double center = i switch { 1 => 11, 2 => 5, _ => 8 };
            double x = center + Math.Sin(phase) * 1.16;
            double y = 6.22 + Math.Cos(phase * .67) * .52 + i * .36;
            if (Math.Abs(speed) < .36)
            {
                if (Math.Sin(phase * 13) > -.4)
                {
                    pose += 2;
                }
            }
            else if (Math.Sin(phase * 15) > 0)
            {
                pose++;
                y -= .055;
            }
            VillageProp("hen-" + i, coat ?? "bird-" + pose, x, y, elapsed, mirror: speed < 0,
                size: 1.12 + bird.Growth * .05);
        }
    }
}
