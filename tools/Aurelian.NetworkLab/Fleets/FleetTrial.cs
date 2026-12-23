using System.Text.Json;

namespace Aurelian.NetworkLab;

internal static class FleetTrial
{
    private static double Percentile(double[] values, double q)
    {
        var ordered = values.Order().ToArray();
        return Math.Round(ordered[(int)Math.Ceiling(ordered.Length * q) - 1], 3);
    }

    public static int Run(string[] args)
    {
        if (args.Length != 11 || args[9] is not ("json" or "packed"))
            throw new ArgumentException("fleets <players> <ships/fleet> <systems> <lanes> <Hz or 0> <ticks> <open|fixed|adaptive> <bytes/player> <json|packed> <output.json>");
        int players = int.Parse(args[1]);
        int size = int.Parse(args[2]);
        int systems = int.Parse(args[3]);
        int workers = int.Parse(args[4]);
        int hz = int.Parse(args[5]);
        int ticks = int.Parse(args[6]);
        string mode = args[7];
        int budget = int.Parse(args[8]);
        if (workers < 1 || workers > Math.Min(players, 64) || hz is < 0 or > 120 || ticks is < 3 or > 3600 ||
            budget < 0 || mode is not ("open" or "fixed" or "adaptive") || (mode == "open") != (budget == 0))
            throw new ArgumentException("Invalid fleet trial.");
        var battle = new FleetBattle(players, size, systems);
        var lanes = new List<FleetLane>();
        using var process = Process.GetCurrentProcess();
        using var pacer = new Pacer();
        var timer = Stopwatch.StartNew();
        try
        {
            for (int i = 0; i < workers; i++)
            {
                int first = i * players / workers;
                lanes.Add(new(battle, first, (i + 1) * players / workers - first, args[9] == "packed"));
            }
            for (int attempt = 0; ; attempt++)
            {
                int connected = lanes.Count(lane => lane.Connect());
                if (connected == workers) break;
                if (attempt == 60) throw new TimeoutException("Fleet handshake failed.");
                Thread.Sleep(10);
            }
            double setup = timer.Elapsed.TotalSeconds;
            var options = new ParallelOptions { MaxDegreeOfParallelism = workers };
            void Each(Action<FleetLane> work) => Parallel.ForEach(lanes, options, work);
            var elapsed = new double[ticks];
            var input = new double[ticks];
            var step = new double[ticks];
            var publish = new double[ticks];
            var receive = new double[ticks];
            int tick = 0;
            void Advance(int index, int allowance)
            {
                long start = Stopwatch.GetTimestamp();
                Each(lane => lane.SendOrders());
                long staged = Stopwatch.GetTimestamp();
                battle.Step(tick++);
                long committed = Stopwatch.GetTimestamp();
                Each(lane => lane.Publish(allowance, mode == "adaptive"));
                long sent = Stopwatch.GetTimestamp();
                Each(lane => lane.ReceiveViews());
                long done = Stopwatch.GetTimestamp();
                if (index < 0) return;
                elapsed[index] = Stopwatch.GetElapsedTime(start, done).TotalMilliseconds;
                input[index] = Stopwatch.GetElapsedTime(start, staged).TotalMilliseconds;
                step[index] = Stopwatch.GetElapsedTime(staged, committed).TotalMilliseconds;
                publish[index] = Stopwatch.GetElapsedTime(committed, sent).TotalMilliseconds;
                receive[index] = Stopwatch.GetElapsedTime(sent, done).TotalMilliseconds;
            }
            for (int i = 0; i < 10; i++) Advance(-1, 0);
            foreach (var lane in lanes) lane.ResetCounters();
            Array.Clear(battle.Accepted);
            long shots = battle.Shots;
            long losses = battle.Losses;
            long respawns = battle.Reinforcements;
            long bytes = lanes.Sum(lane => lane.Host.ScheduledViewBytes);
            int events = lanes.Sum(lane => lane.Host.PriorityEvents);
            int calls = lanes.Sum(lane => lane.Host.PriorityDecisions);
            int dropped = lanes.Sum(lane => lane.Host.DroppedSends);
            long rejected = lanes.Sum(lane => lane.Host.RejectedPackets);
            long retained = GC.GetTotalMemory(true);
            long allocated = GC.GetTotalAllocatedBytes(true);
            var cpu = process.TotalProcessorTime;
            long started = Stopwatch.GetTimestamp();
            var phases = new List<object>();
            int previousViews = 0;
            long previousBytes = bytes;
            int previousTick = 0;
            int lateTicks = 0;
            for (int i = 0; i < ticks; i++)
            {
                if (hz > 0) pacer.WaitUntil(started + i * Stopwatch.Frequency / hz);
                bool congested = i >= ticks / 3 && i < 2 * ticks / 3;
                Advance(i, congested ? budget : 0);
                if (hz > 0 && Stopwatch.GetTimestamp() > started + (i + 1) * Stopwatch.Frequency / hz)
                    lateTicks++;
                if (i + 1 == ticks / 3 || i + 1 == 2 * ticks / 3 || i + 1 == ticks)
                {
                    int views = lanes.Sum(lane => lane.Views);
                    long scheduled = lanes.Sum(lane => lane.Host.ScheduledViewBytes);
                    phases.Add(new
                    {
                        Ticks = i + 1 - previousTick, Budget = congested ? budget : 0,
                        Views = views - previousViews, ViewBytes = scheduled - previousBytes,
                    });
                    previousViews = views;
                    previousBytes = scheduled;
                    previousTick = i + 1;
                }
            }
            if (hz > 0) pacer.WaitUntil(started + ticks * Stopwatch.Frequency / hz);
            double seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
            double cpuSeconds = (process.TotalProcessorTime - cpu).TotalSeconds;
            long allocations = GC.GetTotalAllocatedBytes(true) - allocated;
            long expected = (long)players * ticks;
            int orders = battle.Accepted.Sum();
            double deadline = 1000d / (hz == 0 ? 20 : hz);
            var result = new
            {
                Players = players, Ships = battle.Population, Systems = systems, battle.ShipsPerSystem,
                Codec = args[9], ServerGC = System.Runtime.GCSettings.IsServerGC,
                Lanes = workers, TargetHz = hz, Ticks = ticks, Mode = mode, SetupSeconds = setup,
                Seconds = seconds, AchievedHz = ticks / seconds, CoreSeconds = cpuSeconds,
                RetainedMB = retained / 1e6, AllocatedMB = allocations / 1e6,
                TickP50 = Percentile(elapsed, .5), TickP95 = Percentile(elapsed, .95),
                TickP99 = Percentile(elapsed, .99), Worst = elapsed.Max(),
                DeadlineMs = deadline, OverBudget = elapsed.Count(value => value > deadline),
                LateTicks = hz > 0 ? (int?)lateTicks : null,
                InputP50 = Percentile(input, .5), WorldP50 = Percentile(step, .5),
                PublishP50 = Percentile(publish, .5), ReceiveP50 = Percentile(receive, .5),
                Attempted = expected, Accepted = orders, MinOrders = battle.Accepted.Min(),
                ActivePlayers = battle.Accepted.Count(count => count > 0),
                Views = previousViews, Echoes = lanes.Sum(lane => lane.Echoes),
                MinViews = lanes.Min(lane => lane.MinViews), MaxViews = lanes.Max(lane => lane.MaxViews),
                WorstAge = lanes.Max(lane => lane.WorstAge), Records = lanes.Sum(lane => lane.Records),
                SampleEnemyCoverage = lanes[0].DistinctEnemiesSeenByFirstPlayer,
                AvailableEnemies = battle.ShipsPerSystem / 2,
                ViewMbps = (previousBytes - bytes) * 8 / seconds / 1e6,
                Throttled = lanes.Sum(lane => lane.Host.ThrottledViews),
                ConservativeLaneTicks = lanes.Sum(lane => lane.LimitedTicks),
                SendFailures = lanes.Sum(lane => lane.Host.DroppedSends) - dropped,
                Rejected = lanes.Sum(lane => lane.Host.RejectedPackets) - rejected,
                PriorityEvents = lanes.Sum(lane => lane.Host.PriorityEvents) - events,
                PriorityCalls = lanes.Sum(lane => lane.Host.PriorityDecisions) - calls,
                Shots = battle.Shots - shots, Losses = battle.Losses - losses,
                Reinforcements = battle.Reinforcements - respawns, Phases = phases,
            };
            string json = JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true });
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[10]))!);
            File.WriteAllText(args[10], json + Environment.NewLine);
            Console.WriteLine(json);
            // A shaped run may deliberately omit views. Any other gap fails
            // the delivery check, independently of the timing measurements.
            bool complete = result.MinOrders == ticks && result.MinViews > 0 && result.Shots > 0 &&
                result.Views + result.Throttled == expected && result.Echoes == result.Views &&
                result.SendFailures == 0 && result.Rejected == 0;
            return complete ? 0 : 1;
        }
        finally
        {
            foreach (var lane in lanes) lane.Dispose();
        }
    }
}
