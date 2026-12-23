using System.Runtime.InteropServices;

namespace Aurelian.NetworkLab;

// Isolate policy cost from socket scheduling. Every peer crosses all feedback
// combinations twice in ten simulated seconds, with staggered transition times.
internal static class PolicyReplay
{
    private const int Steps = 10 * Workload.TickHz;

    internal static Feedback Observe(int tick, int peer)
    {
        int phase = (tick + peer * 37) % (Steps / 2);
        bool slow = phase is >= 120 and < 360;
        bool loss = phase is >= 240 and < 264 or >= 480 and < 504;
        return new Feedback(slow, loss);
    }

    private sealed class Fleet
    {
        private readonly PolicyMode mode;
        private readonly RetryPolicy[] policies;
        private readonly TickDecisions<Health>? grouped;
        private readonly Feedback[] previous;
        private readonly Health[] selected;
        private int transitions;

        public int Calls => grouped?.Calls ?? policies.Sum(p => p.Calls);
        public int Transitions => grouped == null ? policies.Sum(p => p.Transitions) : transitions;
        public Health State(int peer) => grouped == null ? policies[peer].State : selected[peer];

        public Fleet(PolicyMode mode, int count)
        {
            this.mode = mode;
            if (mode == PolicyMode.Grouped)
            {
                policies = [new RetryPolicy(PolicyMode.Tick)];
                previous = new Feedback[count];
                selected = new Health[count];
                grouped = new TickDecisions<Health>(4, Select);
            }
            else
            {
                previous = [];
                selected = [];
                policies = Enumerable.Range(0, count).Select(_ => new RetryPolicy(mode)).ToArray();
            }
        }

        private Health Select(int input, int tick)
        {
            policies[0].Evaluate(new Feedback((input & 1) != 0, (input & 2) != 0), tick);
            return policies[0].State;
        }

        public void Step(int tick)
        {
            if (grouped != null)
            {
                for (int peer = 0; peer < previous.Length; peer++)
                {
                    var feedback = Observe(tick, peer);
                    if (tick != 0 && previous[peer] == feedback) continue;
                    previous[peer] = feedback;
                    int input = (feedback.HighRtt ? 1 : 0) | (feedback.RecentTimeout ? 2 : 0);
                    Health result = grouped.Resolve(input, tick);
                    if (selected[peer] != result) transitions++;
                    selected[peer] = result;
                }
                return;
            }
            int messages = 1;
            if (tick % 6 == 0) messages++;
            if (tick % 12 == 0) messages++;
            int calls = mode == PolicyMode.Frame ? messages : 1;
            for (int peer = 0; peer < policies.Length; peer++)
            {
                var feedback = Observe(tick, peer);
                for (int sample = 0; sample < calls; sample++)
                    policies[peer].Evaluate(feedback, tick);
            }
        }
    }

    public static object Measure(PolicyMode mode, int count)
    {
        if (!Enum.IsDefined(mode) || count is < 1 or > 10000)
            throw new ArgumentException("Invalid policy workload");
        using var process = Process.GetCurrentProcess();
        var warmup = new Fleet(mode, 1);
        for (int tick = 0; tick < Steps; tick++) warmup.Step(tick);
        var reference = new RetryPolicy(PolicyMode.Direct);
        long before = GC.GetTotalMemory(true);
        var fleet = new Fleet(mode, count);
        fleet.Step(0);
        long retained = GC.GetTotalMemory(true) - before;
        int initialCalls = fleet.Calls;
        int initialTransitions = fleet.Transitions;
        var times = new long[Steps];
        long cycles = CycleCount(process);
        long bytes = GC.GetTotalAllocatedBytes(true);
        for (int tick = 1; tick <= Steps; tick++)
        {
            long start = Stopwatch.GetTimestamp();
            fleet.Step(tick);
            times[tick - 1] = Stopwatch.GetTimestamp() - start;
        }
        long allocated = GC.GetTotalAllocatedBytes(true) - bytes;
        long measured = CycleCount(process) - cycles;
        int calls = fleet.Calls - initialCalls;
        int changes = fleet.Transitions - initialTransitions;

        // Verify the same complete replay outside the measured section.
        for (int tick = Steps + 1; tick <= Steps * 2; tick++)
        {
            fleet.Step(tick);
            for (int i = 0; i < count; i++)
            {
                reference.Evaluate(Observe(tick, i), tick);
                if (fleet.State(i) != reference.State ||
                    RetryPolicy.TimeoutMs(fleet.State(i), 20, 4) != reference.TimeoutMs(20, 4))
                    throw new InvalidOperationException($"Policy mismatch for peer {i}, tick {tick}");
            }
        }
        return new
        {
            Mode = mode.ToString(), Peers = count, Ticks = Steps, Calls = calls, Changes = changes,
            ProcessCycles = measured, AllocatedBytes = allocated, RetainedBytes = retained,
            StepMs = Distribution.Measure(times), Verified = Steps * count,
        };
    }

    internal static long CycleCount(Process process)
    {
        if (!OperatingSystem.IsWindows()) return 0;
        if (!QueryProcessCycleTime(process.Handle, out long cycles)) throw new IOException("Cannot measure CPU cycles.");
        return cycles;
    }

    [DllImport("kernel32.dll")]
    private static extern bool QueryProcessCycleTime(nint process, out long cycles);
}
