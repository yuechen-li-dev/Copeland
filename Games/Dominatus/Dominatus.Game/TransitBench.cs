using System.Diagnostics;
using System.Numerics;

namespace Dominatus.Game;

internal static class TransitBench
{
    public static void Run(bool exhaustive)
    {
        var battle = Battle.Crossing(large: true, exhaustive: exhaustive);
        var times = new List<double>();
        var peaks = new float[battle.Ships.Length];
        long startBytes = GC.GetTotalAllocatedBytes();
        int arrivedAt = 0;
        for (int frame = 1; frame <= 42 * Battle.Rate; frame++)
        {
            long start = Stopwatch.GetTimestamp();
            battle.Step();
            times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            foreach (var ship in battle.Ships)
                peaks[ship.Id] = Math.Max(peaks[ship.Id], Math.Abs(ship.Position.Y));
            if (arrivedAt == 0 && Array.TrueForAll(battle.Ships, s => s.Order.Kind == OrderKind.Hold))
                arrivedAt = frame;
            if (frame % (3 * Battle.Rate) == 0)
            {
                int holding = battle.Ships.Count(s => s.Order.Kind == OrderKind.Hold);
                int crossed = battle.Ships.Count(s => s.Blue == (s.Position.X > 0));
                Console.WriteLine($"t={frame / Battle.Rate} crossed={crossed} holding={holding} minGap={battle.MinimumClearance:F4} peak={peaks.Max():F2} ms={times.TakeLast(90).Average():F3}");
            }
        }
        var sorted = times.Order().ToArray();
        double allocated = (GC.GetTotalAllocatedBytes() - startBytes) / 1e6;
        float error = battle.Ships.Max(s => Vector3.Distance(s.Position, s.Order.Point));
        long possible = (long)battle.Tick * battle.Ships.Length * (battle.Ships.Length - 1);
        Console.WriteLine($"exhaustive={exhaustive} visits={battle.NeighborVisits}/{possible} arrived_step={arrivedAt}");
        Console.WriteLine($"steps={times.Count} mean_ms={times.Average():F3} p99_ms={sorted[(int)(sorted.Length * .99)]:F3} max_ms={sorted[^1]:F3} mb={allocated:F1} minPeak={peaks.Min():F2} error={error:F4}");
        if (exhaustive != (battle.NeighborVisits == possible))
            throw new InvalidOperationException("Unexpected neighbor enumeration mode.");
        if (arrivedAt == 0 || battle.MinimumClearance <= 0 || error > .01f || peaks.Min() < 1)
            throw new InvalidOperationException("Fleet transit failed clearance, vertical maneuver or arrival.");
    }
}
