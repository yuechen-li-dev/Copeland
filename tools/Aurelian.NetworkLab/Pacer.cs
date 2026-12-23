using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Aurelian.NetworkLab;

// No global timer-resolution change. Block between deadlines instead of burning a sender core.
internal sealed class Pacer : IDisposable
{
    private readonly SafeWaitHandle? timer;

    public Pacer()
    {
        if (OperatingSystem.IsWindows())
        {
            timer = CreateWaitableTimerExW(0, 0, 2, 0x00100002);
            if (timer.IsInvalid) throw new IOException("Cannot create high-resolution timer.");
        }
    }

    public void WaitUntil(long deadline)
    {
        long remaining = deadline - Stopwatch.GetTimestamp();
        if (remaining <= 0) return;
        if (timer == null)
        {
            while (Stopwatch.GetTimestamp() < deadline)
            {
                if (deadline - Stopwatch.GetTimestamp() > Stopwatch.Frequency / 500) Thread.Sleep(1);
                else Thread.SpinWait(32);
            }
            return;
        }
        long relative = -Math.Max(1, remaining * TimeSpan.TicksPerSecond / Stopwatch.Frequency);
        if (!SetWaitableTimer(timer, ref relative, 0, 0, 0, false) ||
            WaitForSingleObject(timer, uint.MaxValue) != 0)
            throw new IOException("Deadline timer failed.");
    }

    public void Dispose() => timer?.Dispose();

    [DllImport("kernel32.dll")]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [DllImport("kernel32.dll")]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long due, int period,
        nint callback, nint context, bool resume);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeWaitHandle handle, uint milliseconds);
}
