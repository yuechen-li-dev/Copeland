using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Use the same deadline grid across frames. A late wake never shifts the grid
// and a long interruption cannot accumulate a queue of catch-up frames.
internal sealed class FramePacer : IDisposable
{
    private sealed class TimerHandle : WaitHandle
    {
        public TimerHandle(SafeWaitHandle handle)
        {
            SafeWaitHandle = handle;
        }
    }

    private readonly TimerHandle? timer;
    private readonly long period = (long)Math.Round(Stopwatch.Frequency / 60d);
    private readonly bool prediction;
    private long next;
    private long release;

    public FramePacer(bool prediction = false)
    {
        this.prediction = prediction;
        if (!OperatingSystem.IsWindows()) return;
        const uint highResolution = 2;
        const uint access = 0x00100002; // SYNCHRONIZE | TIMER_MODIFY_STATE
        var handle = CreateWaitableTimerExW(0, 0, highResolution, access);
        if (handle.IsInvalid)
        {
            handle.Dispose();
            return;
        }
        timer = new TimerHandle(handle);
    }

    public void Reset()
    {
        next = 0;
        release = 0;
    }

    // The grid is already on screen. Place the next copy one period after it.
    public void StartAfterPresent()
    {
        next = Stopwatch.GetTimestamp() + period - CopyOffset(period, prediction);
    }

    public void Begin()
    {
        long now = Stopwatch.GetTimestamp();
        var schedule = Schedule(now, next, period, prediction);
        next = schedule.Next;
        release = schedule.Release;
        WaitUntil(schedule.Start);
    }

    // Normal CPU preparation takes about 3.5 ms at 1080p. The renderer already
    // submits the world and HUD asynchronously. Buffer only the remaining time
    // until the scheduled swapchain copy, never an extra frame of input.
    // At 150 ms RTT two rounds of physics replay can take another 7 ms
    // before world submission. Only the final copy waits for this phase.
    private static long CopyOffset(long period, bool prediction) => prediction ? period * 3 / 4 : period / 3;

    internal static (long Start, long Release, long Next) Schedule(long now, long next, long period, bool prediction = false)
    {
        if (next == 0 || now - next >= period) next = now;
        return (next, next + CopyOffset(period, prediction), next + period);
    }

    public void Release() => WaitUntil(release);

    private void WaitUntil(long deadline)
    {
        long now = Stopwatch.GetTimestamp();
        while (now < deadline)
        {
            long remaining = deadline - now;
            long sleep = remaining - Stopwatch.Frequency / 4000;
            if (sleep > 0 && timer != null)
            {
                long due = -Math.Max(1, sleep * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
                if (SetWaitableTimer(timer.SafeWaitHandle, ref due, 0, 0, 0, false))
                    timer.WaitOne();
                else
                    Thread.Yield();
            }
            else if (sleep > Stopwatch.Frequency / 500)
            {
                if (OperatingSystem.IsWindows()) Thread.Yield();
                else Thread.Sleep(1);
            }
            else
            {
                Thread.SpinWait(32);
            }
            now = Stopwatch.GetTimestamp();
        }
    }

    public void Dispose() => timer?.Dispose();

    [DllImport("kernel32.dll")]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(SafeWaitHandle handle, ref long dueTime, int period,
        nint callback, nint argument, bool resume);
}
