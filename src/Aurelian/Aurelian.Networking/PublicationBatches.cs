namespace Aurelian.Networking;

internal interface IPublicationShard
{
    int Count { get; }
    void PublishBatch(int first, int end);
    void CommitBatches(int tick);
}

// Use the same sockets, clients, priorities and encoded buffers as the N2
// schedule. A ticket owns disjoint clients until its reads and ACK sends finish.
internal sealed class PublicationBatches
{
    private readonly record struct Batch(IPublicationShard Owner, int First, int End);

    private readonly IPublicationShard[] workers;
    private readonly ParallelOptions options;
    private readonly Batch[] batches;

    public PublicationBatches(IPublicationShard[] workers, int size, ParallelOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        this.workers = workers;
        this.options = options;
        var plan = new List<Batch>();
        // Stripe across sockets before coming back to the next slice of a shard.
        int largest = workers.Max(w => w.Count);
        for (int first = 0; first < largest; first += size)
        {
            foreach (var worker in workers)
            {
                if (first < worker.Count)
                    plan.Add(new Batch(worker, first, Math.Min(first + size, worker.Count)));
            }
        }
        batches = plan.ToArray();
    }

    public void Publish(int tick)
    {
        if (batches.Length == 1)
        {
            var single = batches[0];
            single.Owner.PublishBatch(single.First, single.End);
            single.Owner.CommitBatches(tick);
            return;
        }
        int next = -1;
        int concurrency = options.MaxDegreeOfParallelism > 0 ? options.MaxDegreeOfParallelism : Environment.ProcessorCount;
        Parallel.For(0, Math.Min(batches.Length, concurrency), options, _ =>
        {
            while (true)
            {
                int index = Interlocked.Increment(ref next);
                if (index >= batches.Length) break;
                var batch = batches[index];
                batch.Owner.PublishBatch(batch.First, batch.End);
            }
        });
        // Only the owning shard touches the ACK source address and baselines.
        // Join every reader before accounting for age or advancing the world.
        Parallel.ForEach(workers, options, worker => worker.CommitBatches(tick));
    }
}
