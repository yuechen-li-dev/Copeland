using System.Globalization;
using System.Numerics;
using Aurelian.Games;

namespace Dominatus.Game;

internal sealed partial class FleetGame
{
    private FleetStudy? study;

    private void TrackCommand(GameFrame frame)
    {
        float t = (battle.Tick - Lag) / Battle.Rate;
        float dive = Smooth((t - 8) / 10) - Smooth((t - 21) / 10);
        float chase = Smooth((t - 34) / 15);
        camera.Yaw = -1.25f + 1.8f * Smooth((t - 4) / 18) - 1.6f * Smooth((t - 25) / 27);
        camera.Distance = 394 - dive * 234 - chase * 153;
        camera.Pitch = -1.32f + dive * .92f + chase * .45f;

        // Zoom toward the chosen flank, then follow the surviving enemy
        // formation. The spectator camera has no input into the simulation.
        if (battle.Tick == 0 || battle.Collective == 0) return;
        Vector2 center = default;
        foreach (var ship in battle.Ships)
        {
            if (!ship.Alive || ship.Blue) continue;
            center += new Vector2(ship.Position.X, ship.Position.Z);
        }
        center /= battle.Collective;
        float flank = battle.Staff!.Red!.Flank;
        Vector2 focus = Vector2.Lerp(center * Smooth(t / 18), new Vector2(42, flank * 111), dive);
        camera.Center = Vector2.Lerp(camera.Center, focus, 1 - MathF.Exp(-(float)frame.Elapsed.TotalSeconds));
    }

    private void TrackBattle(GameFrame frame)
    {
        float t = (battle.Tick - Lag) / Battle.Rate;
        float push = Smooth((t - 1) / 9);
        float pull = Smooth((t - 16) / 10);
        float orbit = Smooth((t - 5) / 21);
        camera.Yaw = -.69f + 1.11f * push - 1.31f * orbit;
        camera.Distance = 428 - 311 * push + 231 * pull;
        camera.Pitch = -1.24f + .66f * push - .48f * pull;

        // Follow the firing line, easing back out as the front breaks up.
        float x = camera.Center.X;
        if (battle.Shots.Count > 0)
        {
            float sum = 0;
            foreach (var shot in battle.Shots)
                sum += (shot.From.X + shot.To.X) * .5f;
            x += (sum / battle.Shots.Count - x) * (1 - MathF.Exp(-(float)frame.Elapsed.TotalSeconds));
        }
        camera.Center = new Vector2(x, (push - pull) * 75);
    }

    private void TrackCrossing()
    {
        // The camera follows the battle clock. Only the pilots fly the ships.
        float time = (battle.Tick - Lag) / Battle.Rate;
        if (battle.LargeFleet)
        {
            float dive = Smooth((time - 2) / 10) - Smooth((time - 19) / 13);
            float sweep = Smooth((time - 8) / 17);
            camera.Pitch = -1.24f + dive * 1.06f;
            camera.Distance = 445 - dive * 367;
            camera.Yaw = (.46f - .94f * sweep) * Smooth(time / 8) * (1 - Smooth((time - 27) / 10));
            camera.Center = new Vector2(0, dive * 119);
            return;
        }
        float approach = Smooth(time / 5);
        float depart = Smooth((time - 7) / 6);
        float close = approach - depart;
        camera.Pitch = -1.16f + approach * 1.02f - depart * .8f;
        camera.Distance = 139 - close * 68;
        camera.Yaw = .54f * MathF.Sin(time * .41f);
        camera.Center = new Vector2(0, close * 21);
    }

    private static float Smooth(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public void StartStudy(GameSession session)
    {
        study = new FleetStudy(session, () =>
        {
            session.NewGame();
            planning = false;
        });
    }
}

// The interactive host supplies actual frame intervals. Scripted playtest
// clocks are synthetic, and PNG capture stalls the render thread.
internal sealed class FleetStudy(GameSession session, Action deploy)
{
    private readonly List<double> intervals = [];
    private double seconds;
    private double finishedSeconds;
    private int titleFrames;
    private double startupWorst;
    private long allocated;
    private TimeSpan gcStart;
    private TimeSpan previousPause;
    private readonly List<string> outliers = [];

    public void Sample(GameFrame frame, Battle battle)
    {
        // Include startup in the report, separately from the playable battle.
        if (titleFrames < 60)
        {
            startupWorst = Math.Max(startupWorst, frame.Elapsed.TotalMilliseconds);
            if (++titleFrames == 60)
            {
                Console.WriteLine(FormattableString.Invariant($"DOMINATUS_TITLE frames=60 worst_ms={startupWorst:F2}"));
                deploy();
                allocated = GC.GetTotalAllocatedBytes();
                gcStart = previousPause = GC.GetTotalPauseDuration();
            }
            return;
        }
        if (!frame.Playing)
        {
            Console.WriteLine("Battle study interrupted by pause or focus change.");
            Finish();
            return;
        }
        seconds += frame.Elapsed.TotalSeconds;
        var pauses = GC.GetTotalPauseDuration();
        if (frame.Elapsed.TotalMilliseconds > 25 && outliers.Count < 10)
        {
            outliers.Add(FormattableString.Invariant(
                $"frame={intervals.Count + 1} step={battle.Tick} elapsed_ms={frame.Elapsed.TotalMilliseconds:F2} gc_ms={(pauses - previousPause).TotalMilliseconds:F2}"));
        }
        previousPause = pauses;
        if (frame.Elapsed > TimeSpan.Zero)
            intervals.Add(frame.Elapsed.TotalMilliseconds);
        double duration = battle.Exercise ? 15 : 18;
        if (battle.MassTransit) duration = 41;
        if (battle.LiveFleet)
        {
            if (battle.Outcome != Result.Fighting)
                finishedSeconds += frame.Elapsed.TotalSeconds;
            double timeout = battle.ArmedCrossing ? 41 : 75;
            if (seconds < timeout && finishedSeconds < 2) return;
            Console.WriteLine(FormattableString.Invariant(
                $"DOMINATUS_WAR outcome={battle.Outcome} shots={battle.Volleys} min_gap={battle.MinimumClearance:F4}"));
        }
        else if (seconds < duration) return;
        if (battle.Exercise)
        {
            int arrived = battle.Ships.Count(s => s.Order.Kind == OrderKind.Hold);
            float error = battle.Ships.Max(s => Vector3.Distance(s.Position, s.Order.Point));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"DOMINATUS_CROSSING arrived={arrived} min_gap={battle.MinimumClearance:F3} " +
                $"peak_altitude={battle.PeakAltitude:F3} max_error={error:F4} visits={battle.NeighborVisits}"));
        }

        var sorted = intervals.Order().ToArray();
        double allocatedMB = (GC.GetTotalAllocatedBytes() - allocated) / 1e6;
        Console.WriteLine(FormattableString.Invariant(
            $"DOMINATUS_MEMORY allocated_mb={allocatedMB:F2} gc_pause_ms={(pauses - gcStart).TotalMilliseconds:F2}"));
        foreach (var row in outliers)
            Console.WriteLine(row);
        double Percentile(double fraction) => sorted[(int)Math.Ceiling(fraction * sorted.Length) - 1];
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"DOMINATUS_BATTLE frames={sorted.Length} seconds={seconds:F3} fps={sorted.Length / seconds:F2} " +
            $"p50_ms={Percentile(.50):F2} p95_ms={Percentile(.95):F2} p99_ms={Percentile(.99):F2} " +
            $"worst_ms={sorted[^1]:F2} worst_frame={intervals.IndexOf(sorted[^1]) + 1} " +
            $"over_25ms={sorted.Count(x => x > 25)} steps={battle.Tick} ships={battle.Dominion}+{battle.Collective}"));
        Finish();
    }

    private void Finish()
    {
        session.ReturnToTitle();
        session.Activate("quit");
    }
}
