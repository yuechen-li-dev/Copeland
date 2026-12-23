using System.Text.Json;

namespace Aurelian.NetworkLab;

internal sealed record Trial(string Link, int Entities, int Players, int Ticks, int Hz, int Workers,
    bool Dense, Scheduling Schedule, bool Deltas);

internal sealed class ViewWorker : IDisposable, IPublicationShard
{
    private readonly int start;
    private readonly ViewChannel channel;
    private readonly Priorities priorities;
    private readonly byte[][] packets;
    private readonly int[] lengths;
    private readonly bool deltas;
    private readonly int[] before;
    private readonly int[] age;
    private int initialCalls;
    private int initialEvents;
    public long Records { get; private set; }
    public long Inspected { get; private set; }
    public long Bytes { get; private set; }
    public int Keys { get; private set; }
    public int Events => priorities.Events - initialEvents;
    public int Decisions => priorities.Calls - initialCalls;
    public ulong Digest { get; private set; }
    public int[] Modes { get; } = new int[4];
    public int MaxAge { get; private set; }
    public int[] Ages => age;
    public int[] Totals => channel.Readers.Select((reader, i) => reader.Received - before[i]).ToArray();
    public int MissingKeys => channel.Readers.Sum(r => r.MissingKey);
    public int Stale => channel.Readers.Sum(r => r.Stale);

    public ViewWorker(Trial trial, int first, int count)
    {
        start = first;
        deltas = trial.Deltas;
        priorities = new Priorities(count, trial.Schedule);
        lengths = new int[count];
        before = new int[count];
        age = new int[trial.Ticks + 1];
        packets = Enumerable.Range(0, count).Select(_ => new byte[801]).ToArray();
        channel = trial.Link switch
        {
            "memory" => new MemoryViews(first, count),
            "sockets" => new SocketViews(first, count),
            "lite" => new LiteViews(first, count),
            _ => throw new ArgumentException("Expected memory, sockets or lite"),
        };
    }

    public void Open() => channel.Open();

    public void Reset()
    {
        Records = Inspected = Bytes = 0;
        Keys = MaxAge = 0;
        Digest = 0;
        Array.Clear(Modes);
        Array.Clear(age);
        initialEvents = priorities.Events;
        initialCalls = priorities.Calls;
        for (int i = 0; i < before.Length; i++) before[i] = channel.Readers[i].Received;
    }

    public void Build(ReplicaWorld world, int tick)
    {
        Span<Entity> view = stackalloc Entity[64];
        for (int i = 0; i < packets.Length; i++)
        {
            int observer = start + i;
            var priority = priorities.Update(i, world.Observe(observer, tick), tick);
            Modes[(int)priority]++;
            int count = world.Select(observer, priority, view, out int inspected);
            lengths[i] = channel.Writers[i].Write(observer, tick, view[..count], packets[i],
                deltas, out bool key, out uint digest);
            if (lengths[i] > 33 + ReplicaWorld.Slots(priority) * 12)
                throw new InvalidDataException("View exceeded the assigned budget");
            Digest = unchecked((Digest ^ digest ^ (uint)priority) * 1099511628211);
            Records += count;
            Inspected += inspected;
            Bytes += lengths[i];
            if (key) Keys++;
        }
    }

    public void Publish(int tick, float milliseconds)
    {
        for (int i = 0; i < packets.Length; i++)
            channel.Send(i, packets[i].AsSpan(0, lengths[i]));
        channel.Pump(milliseconds);
        MeasureAge(tick);
    }

    public int Count => packets.Length;

    public void PublishBatch(int first, int end)
    {
        var sockets = (SocketViews)channel;
        for (int i = first; i < end; i++)
            sockets.Send(i, packets[i].AsSpan(0, lengths[i]));
        sockets.ReceiveRange(first, end);
    }

    public void CommitBatches(int tick)
    {
        ((SocketViews)channel).DrainAcks();
        MeasureAge(tick);
    }

    private void MeasureAge(int tick)
    {
        foreach (var reader in channel.Readers)
        {
            int lag = tick - reader.LastTick;
            MaxAge = Math.Max(MaxAge, lag);
            age[Math.Min(lag, age.Length - 1)]++;
        }
    }

    public void Drain() => channel.Pump(0);
    public void Dispose() => channel.Dispose();
}

internal static class ReplicationLab
{
    public static int Run(string[] args)
    {
        if (args.Length is not (11 or 13) || args[7] is not ("dense" or "sparse") || args[9] is not ("delta" or "full"))
            throw new ArgumentException("replicate <link> <entities> <players> <ticks> <hz or 0> <workers> " +
                "<dense|sparse> <Direct|Individual|Grouped> <delta|full> <output.json> [cpu|gpu|verify batch-size]");
        string routing = args.Length == 13 ? args[11] : "cpu";
        int batchSize = args.Length == 13 ? int.Parse(args[12]) : 0;
        if (routing is not ("cpu" or "gpu" or "verify") || batchSize is < 0 or > 10000 ||
            (batchSize > 0 && args[1] != "sockets"))
            throw new ArgumentException("Only sockets support publication batches. Use zero for the N2 schedule.");
        var trial = new Trial(args[1], int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4]),
            int.Parse(args[5]), int.Parse(args[6]), args[7] == "dense", Enum.Parse<Scheduling>(args[8]),
            args[9] == "delta");
        if (trial.Entities is < 1 or > 1_000_000 || trial.Players is < 1 or > 10000 ||
            trial.Entities < trial.Players || trial.Workers is < 1 or > 32 || trial.Workers > trial.Players ||
            trial.Ticks is < 1 or > 2000 || trial.Hz is < 0 or > 120 || !Enum.IsDefined(trial.Schedule))
            throw new ArgumentOutOfRangeException(nameof(args));
        if (!BitConverter.IsLittleEndian) throw new PlatformNotSupportedException("Little endian lab codec");

        using var process = Process.GetCurrentProcess();
        using var timer = new Pacer();
        var world = new ReplicaWorld(trial.Entities, trial.Players, trial.Dense);
        using var gpu = routing == "cpu" ? null : new GpuRoutes(trial, routing == "verify");
        var workers = new ViewWorker[trial.Workers];
        var options = new ParallelOptions { MaxDegreeOfParallelism = workers.Length };
        void Each(Action<ViewWorker> action) => Parallel.ForEach(workers, options, action);
        var setup = Stopwatch.StartNew();
        try
        {
            for (int i = 0; i < workers.Length; i++)
            {
                int first = i * trial.Players / workers.Length;
                int end = (i + 1) * trial.Players / workers.Length;
                workers[i] = new ViewWorker(trial, first, end - first);
            }
            Each(worker => worker.Open());
            var batches = batchSize == 0 ? null : new PublicationBatches(workers, batchSize, options);
            void Publish(int tick, float milliseconds)
            {
                if (batches == null) Each(worker => worker.Publish(tick, milliseconds));
                else batches.Publish(tick);
            }
            double openMs = setup.Elapsed.TotalMilliseconds;
            Console.WriteLine($"{trial.Link}: {trial.Players} clients ready in {openMs:F1} ms");
            const int warm = 8;
            int ticks = trial.Ticks;
            float stepMs = trial.Hz == 0 ? 50 : 1000f / trial.Hz;
            for (int tick = 0; tick < warm; tick++)
            {
                world.Advance(tick);
                gpu?.Prepare(world);
                Each(worker => worker.Build(world, tick));
                Publish(tick, stepMs);
            }
            Each(worker => worker.Drain());
            Each(worker => worker.Reset());

            var indexTime = new long[ticks];
            var routeTime = new long[ticks];
            var kernelTime = new long[ticks];
            var delay = new long[ticks];
            var completion = new long[ticks];
            var buildTime = new long[ticks];
            var publishTime = new long[ticks];
            var totalTime = new long[ticks];
            var retained = GC.GetTotalMemory(true);
            process.Refresh();
            long resident = process.WorkingSet64;
            int gc = GC.CollectionCount(0);
            long cycles = PolicyReplay.CycleCount(process);
            long allocated = GC.GetTotalAllocatedBytes(true);
            long start = Stopwatch.GetTimestamp();
            int overdue = 0;
            for (int i = 0; i < ticks; i++)
            {
                int tick = i + warm;
                long target = trial.Hz == 0 ? 0 : start + i * Stopwatch.Frequency / trial.Hz;
                if (trial.Hz != 0) timer.WaitUntil(target);
                long begin = Stopwatch.GetTimestamp();
                world.Advance(tick);
                long indexed = Stopwatch.GetTimestamp();
                if (gpu != null) kernelTime[i] = gpu.Prepare(world);
                long routed = gpu == null ? indexed : Stopwatch.GetTimestamp();
                Each(worker => worker.Build(world, tick));
                long built = Stopwatch.GetTimestamp();
                Publish(tick, stepMs);
                long end = Stopwatch.GetTimestamp();
                delay[i] = trial.Hz == 0 ? 0 : begin - target;
                completion[i] = delay[i] + end - begin;
                indexTime[i] = indexed - begin;
                routeTime[i] = routed - indexed;
                buildTime[i] = built - routed;
                publishTime[i] = end - built;
                totalTime[i] = end - begin;
                if (trial.Hz != 0 && end > start + (i + 1L) * Stopwatch.Frequency / trial.Hz) overdue++;
            }
            if (trial.Hz != 0) timer.WaitUntil(start + ticks * Stopwatch.Frequency / trial.Hz);
            long elapsed = Stopwatch.GetTimestamp() - start;
            allocated = GC.GetTotalAllocatedBytes(true) - allocated;
            cycles = PolicyReplay.CycleCount(process) - cycles;
            gc = GC.CollectionCount(0) - gc;
            Each(worker => worker.Drain());
            var delivered = workers.SelectMany(w => w.Totals).ToArray();
            int expected = trial.Players * ticks;
            int received = delivered.Sum();
            long bytes = workers.Sum(w => w.Bytes);
            long records = workers.Sum(w => w.Records);
            double seconds = elapsed / (double)Stopwatch.Frequency;
            var result = new
            {
                Trial = trial, Schedule = trial.Schedule.ToString(), OpenMs = openMs,
                Routing = routing, BatchSize = batchSize,
                GpuKernelMs = Distribution.Measure(kernelTime), RouteServiceMs = Distribution.Measure(routeTime),
                StartDelayMs = Distribution.Measure(delay), CompletionMs = Distribution.Measure(completion),
                WorkOverBudget = totalTime.Count(time => time * trial.Hz > Stopwatch.Frequency),
                PublishOverBudget = publishTime.Count(time => time * trial.Hz > Stopwatch.Frequency),
                BuildWithRoutesMs = Distribution.Measure(buildTime.Zip(routeTime, (build, route) => build + route)),
                ElapsedSeconds = seconds, ActualHz = ticks / seconds, Overdue = overdue,
                IndexMs = Distribution.Measure(indexTime), SelectEncodeMs = Distribution.Measure(buildTime),
                PublishDecodeMs = Distribution.Measure(publishTime), TickMs = Distribution.Measure(totalTime),
                ProcessCycles = cycles, Allocated = allocated, Gc0 = gc, Retained = retained, WorkingSet = resident,
                Expected = expected, Received = received, MinPerPlayer = delivered.Min(),
                VerifiedPlayers = delivered.Count(n => n > 0), CompletePlayers = delivered.Count(n => n == ticks),
                Stale = workers.Sum(w => w.Stale), MissingKeys = workers.Sum(w => w.MissingKeys),
                Current = workers.Sum(w => w.Ages[0]), MaxAgeTicks = workers.Max(w => w.MaxAge),
                ApplicationBytes = bytes, FullBytes = records * 12 + 17L * expected,
                PayloadMbps = bytes * 8 / seconds / 1e6,
                Keyframes = workers.Sum(w => w.Keys), Records = records, Inspected = workers.Sum(w => w.Inspected),
                Events = workers.Sum(w => w.Events), Decisions = workers.Sum(w => w.Decisions),
                Priorities = Enum.GetValues<Priority>().ToDictionary(p => p.ToString(), p => workers.Sum(w => w.Modes[(int)p])),
                WorldViews = string.Join("-", workers.Select(w => w.Digest.ToString("x16"))),
            };
            File.WriteAllText(args[10], JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }) + "\n");
            Console.WriteLine($"{received}/{expected} decoded, {result.VerifiedPlayers} players, {result.ActualHz:F2} Hz, " +
                $"tick p50 {result.TickMs.P50:F2}, p99 {result.TickMs.P99:F2} ms, {overdue} overdue");
            return result.VerifiedPlayers == trial.Players && received == expected && result.MissingKeys == 0 ? 0 : 1;
        }
        finally
        {
            foreach (var worker in workers) worker?.Dispose();
        }
    }
}
