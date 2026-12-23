namespace Aurelian.NetworkLab;

internal readonly record struct Frame(Traffic Lane, int Tick, byte[] Data);

internal sealed class Workload(int seconds, int width)
{
    public const int TickHz = 120;

    public Frame[] Build(int seed, bool spread = false)
    {
        var frames = new List<Frame>();
        var random = new Random(seed);
        void Add(int tick, Traffic lane, int size)
        {
            var data = new byte[size];
            random.NextBytes(data);
            BinaryPrimitives.WriteInt32LittleEndian(data, size);
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), frames.Count);
            data[8] = (byte)lane;
            frames.Add(new(lane, tick, data));
        }

        for (int tick = 0; tick < seconds * TickHz; tick++)
        {
            for (int i = 0; i < width; i++)
            {
                Add(tick, Traffic.Input, 32);
                if (tick % 6 == 0) Add(tick, Traffic.Snapshot, 800);
                if (tick % 12 == 0) Add(tick, Traffic.Command, 64);
            }
        }
        if (!spread) return frames.ToArray();

        // Keep the same per-lane payloads. Only submission tick and global ID change.
        int[] counts = new int[3];
        int[] periods = [1, 6, 12];
        var uniform = new Frame[frames.Count];
        for (int i = 0; i < frames.Count; i++)
        {
            int lane = (int)frames[i].Lane;
            int tick = counts[lane]++ * periods[lane] / width;
            uniform[i] = frames[i] with { Tick = tick };
        }
        uniform = uniform.OrderBy(frame => frame.Tick).ToArray();
        for (int i = 0; i < uniform.Length; i++)
            BinaryPrimitives.WriteInt32LittleEndian(uniform[i].Data.AsSpan(4), i);
        return uniform;
    }
}

internal sealed record Distribution(int Samples, double P50, double P95, double P99, double P999, double Max)
{
    public static Distribution Measure(IEnumerable<long> ticks)
    {
        var sorted = ticks.Order().ToArray();
        double Percentile(double fraction)
        {
            if (sorted.Length == 0) return 0;
            int index = (int)Math.Ceiling(fraction * sorted.Length) - 1;
            return Math.Round(sorted[index] * 1000d / Stopwatch.Frequency, 5);
        }
        return new(sorted.Length, Percentile(.5), Percentile(.95), Percentile(.99), Percentile(.999), Percentile(1));
    }
}

internal sealed record LaneResult(int Offered, int Lost, int Reordered, Distribution TransportMs,
    Distribution FromTickMs, int LateTicks);

internal sealed record FreshnessResult(int MissingAtStart, Distribution AgeMs);

internal sealed class Samples(Frame[] frames)
{
    private readonly long[] sent = new long[frames.Length];
    private readonly long[] received = new long[frames.Length];
    private int duplicates;
    private int corrupt;
    private int delivered;
    public int Delivered => Volatile.Read(ref delivered);
    public int Corrupt => corrupt;
    public int Duplicates => duplicates;
    public long Start { get; set; }

    public void Record(int index) => Volatile.Write(ref sent[index], Stopwatch.GetTimestamp());

    public void Accept(ReadOnlySpan<byte> data)
    {
        long arrival = Stopwatch.GetTimestamp();
        if (data.Length < 12)
        {
            Interlocked.Increment(ref corrupt);
            return;
        }
        int i = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        if (i == -1) return; // warm-up
        if ((uint)i >= frames.Length || !data.SequenceEqual(frames[i].Data))
        {
            Interlocked.Increment(ref corrupt);
            return;
        }
        if (Interlocked.CompareExchange(ref received[i], arrival, 0) == 0)
            Interlocked.Increment(ref delivered);
        else Interlocked.Increment(ref duplicates);
    }

    private long Due(int tick) => Start + tick * Stopwatch.Frequency / Workload.TickHz;

    public LaneResult Lane(Traffic? lane)
    {
        var offered = Enumerable.Range(0, frames.Length).Where(i => lane == null || frames[i].Lane == lane).ToArray();
        var arrived = offered.Where(i => received[i] != 0).ToArray();
        int obsolete = 0;
        int latest = -1;
        foreach (int i in arrived.OrderBy(i => received[i]))
        {
            if (i < latest) obsolete++;
            else latest = i;
        }
        return new LaneResult(offered.Length, offered.Length - arrived.Length, obsolete,
            Distribution.Measure(arrived.Select(i => received[i] - sent[i])),
            Distribution.Measure(arrived.Select(i => received[i] - Due(frames[i].Tick))),
            arrived.Count(i => received[i] > Due(frames[i].Tick + 1)));
    }

    // Sample the age of the newest available snapshot each simulation tick, ignoring stale arrivals.
    public FreshnessResult Freshness(int ticks)
    {
        var snapshots = Enumerable.Range(0, frames.Length)
            .Where(i => frames[i].Lane == Traffic.Snapshot && received[i] > 0)
            .OrderBy(i => received[i]).ToArray();
        int cursor = 0;
        int latest = -1;
        List<long> ages = [];
        for (int tick = 1; tick <= ticks; tick++)
        {
            while (cursor < snapshots.Length && received[snapshots[cursor]] <= Due(tick))
            {
                latest = Math.Max(latest, frames[snapshots[cursor++]].Tick);
            }
            if (latest >= 0) ages.Add(Due(tick) - Due(latest));
        }
        return new(ticks - ages.Count, Distribution.Measure(ages));
    }
}
