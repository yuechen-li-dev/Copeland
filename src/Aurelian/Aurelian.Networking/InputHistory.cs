using Aurelian.World.Agents;

namespace Aurelian.Networking;

/// <summary>Fixed-size history for one lease's latest-input stream. The game owns
/// the checkpoint and replay step. Ordered commands never enter this history.</summary>
public sealed class InputHistory<T>
{
    private readonly SeatLease seat;
    private readonly T[] samples;
    private long submitted;
    private long acknowledged;
    private long snapshot = -1;

    public InputHistory(SeatLease seat, int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        this.seat = seat;
        samples = new T[capacity];
    }

    public int Count { get; private set; }
    public bool Overflowed { get; private set; }

    public void Append(long sequence, T input)
    {
        if (sequence != submitted + 1)
            throw new ArgumentException("Record every latest input in submission order.", nameof(sequence));
        if (Count == samples.Length) Overflowed = true;
        else Count++;
        samples[submitted % samples.Length] = input;
        submitted = sequence;
    }

    // Acknowledging N retires every earlier sample, including packet gaps.
    // The caller must hard-reset presentation if a checkpoint predates retained history.
    public bool Accept(SeatLease lease, long tick, long applied)
    {
        if (lease != seat || tick <= snapshot || applied < acknowledged || applied > submitted)
            return false;
        snapshot = tick;
        acknowledged = applied;
        Overflowed = submitted - applied > Count;
        if (!Overflowed) Count = (int)(submitted - applied);
        return true;
    }

    public T this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            return samples[(submitted - Count + index) % samples.Length];
        }
    }
}
