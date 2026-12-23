using Valve.Sockets;

namespace Aurelian.NetworkLab;

// One poll writer and one sender. Count gaps in microsecond bins so the spin
// control doesn't allocate a sample for every iteration.
internal sealed class ValveProbe
{
    private readonly int[] gaps = new int[100_001];
    private readonly List<long> queues = new(14400);
    private readonly List<int> pending = new(14400);
    private long previous;
    private volatile bool measuring;

    public void Start() => measuring = true;

    public void Poll()
    {
        if (!measuring) return;
        long now = Stopwatch.GetTimestamp();
        if (previous != 0)
        {
            long microseconds = (now - previous) * 1_000_000 / Stopwatch.Frequency;
            gaps[Math.Min(microseconds, gaps.Length - 1)]++;
        }
        previous = now;
    }

    public void Sample(NetworkingSockets sockets, uint client, int rate)
    {
        if (!measuring) return;
        ConnectionStatus status = default;
        if (sockets.GetConnectionStatus(client, ref status) != Result.OK)
            throw new IOException("Valve status unavailable");
        if (status.sendRateBytesPerSecond != rate)
            throw new IOException($"Expected {rate} B/s, got {status.sendRateBytesPerSecond}");
        queues.Add(status.queueTime);
        pending.Add(status.pendingReliable + status.pendingUnreliable);
    }

    public object Report()
    {
        measuring = false;
        int count = gaps.Sum();
        int Gap(double percentile)
        {
            long cumulative = 0;
            for (int i = 0; i < gaps.Length; i++)
            {
                cumulative += gaps[i];
                if (cumulative >= count * percentile) return i;
            }
            return gaps.Length - 1;
        }
        return new
        {
            Polls = count,
            PollP50Us = Gap(.50),
            PollP99Us = Gap(.99),
            QueueP99Us = queues.Order().ElementAt((int)Math.Ceiling(.99 * queues.Count) - 1),
            PendingP99 = pending.Order().ElementAt((int)Math.Ceiling(.99 * pending.Count) - 1),
            Samples = pending.Count,
        };
    }
}
