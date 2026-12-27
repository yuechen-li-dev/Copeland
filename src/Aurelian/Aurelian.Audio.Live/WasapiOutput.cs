using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static Aurelian.Audio.Live.WindowsAudio;

namespace Aurelian.Audio.Live;

public delegate void StereoRenderer(Span<float> samples);

/// <summary>One submitted packet. Timestamps are Stopwatch ticks except the paired WASAPI clock reading.</summary>
public readonly record struct OutputPacket(long FirstFrame, int Frames, int Padding, long Start, long Submitted,
    long AllocatedBytes, ulong ClockPosition, ulong ClockFrequency, ulong ClockTime100ns)
{
    /// <summary>Estimate when the stream clock will reach this packet. Excludes downstream acoustic delay.</summary>
    public double FirstSampleMilliseconds(long since, int sampleRate)
    {
        double streamMs = FirstFrame * 1000d / sampleRate - ClockPosition * 1000d / ClockFrequency;
        return streamMs + (ClockTime100ns / 10000d - since * 1000d / Stopwatch.Frequency);
    }
}

/// <summary>
/// Dedicated Windows render thread for stereo 48 kHz sources. Shared uses the endpoint's minimum
/// engine period. Exclusive is opt-in and holds the device until disposed. Open before posting Play.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WasapiOutput : IDisposable
{
    public const int SampleRate = 48000;
    private const int ExclusiveTarget = 224; // 4.67 ms, including the next refill interval.
    private readonly StereoRenderer render;
    private readonly Action<OutputPacket>? observe;
    private readonly Thread worker;
    private readonly ManualResetEventSlim ready = new();
    private volatile bool stopping;
    private volatile Exception? failure;

    public WasapiOutput(StereoRenderer render, bool exclusive = false, Action<OutputPacket>? observe = null)
    {
        this.render = render ?? throw new ArgumentNullException(nameof(render));
        this.observe = observe;
        Exclusive = exclusive;
        worker = new Thread(Run) { Name = "Aurelian WASAPI", IsBackground = true };
        worker.Start();
        ready.Wait();
        if (failure is { } error)
        {
            Dispose();
            ExceptionDispatchInfo.Throw(error);
        }
    }

    public bool Exclusive { get; }
    public int PeriodFrames { get; private set; }
    public int CapacityFrames { get; private set; }
    public int TargetFrames { get; private set; }
    public Exception? Failure => failure;

    public void Dispose()
    {
        if (Thread.CurrentThread == worker)
        {
            throw new InvalidOperationException("Dispose playback from the owning thread, outside the callback.");
        }
        stopping = true;
        worker.Join();
        ready.Dispose();
    }

    private void Run()
    {
        try
        {
            var client = OpenDefault();
            try
            {
                using WaitHandle wake = Exclusive ? new RefillTimer() : new AutoResetEvent(false);
                Configure(client, wake);
                client.GetService(typeof(IRenderClient).GUID, out object output);
                try
                {
                    client.GetService(typeof(IClock).GUID, out object clock);
                    try
                    {
                        Stream(client, (IRenderClient)output, (IClock)clock, wake);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(clock);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(output);
                }
            }
            finally
            {
                Marshal.ReleaseComObject(client);
            }
        }
        catch (Exception error)
        {
            failure = error;
        }
        finally
        {
            ready.Set();
        }
    }

    private void Configure(IAudioClient3 client, WaitHandle wake)
    {
        client.GetMixFormat(out nint format);
        try
        {
            if (Exclusive)
            {
                // WAVEFORMATEX, signed PCM32. Ask the driver to admit the exact source rate.
                Marshal.WriteInt16(format, 0, 1);
                Marshal.WriteInt16(format, 2, 2);
                Marshal.WriteInt32(format, 4, SampleRate);
                Marshal.WriteInt32(format, 8, SampleRate * 8);
                Marshal.WriteInt16(format, 12, 8);
                Marshal.WriteInt16(format, 14, 32);
                Marshal.WriteInt16(format, 16, 0);
                client.GetDevicePeriod(out _, out long minimum);
                client.Initialize(1, 0, minimum * 2, minimum, format, 0);
                PeriodFrames = (int)Math.Round(minimum * SampleRate / 10000000d);
            }
            else
            {
                ValidateMixFormat(format);
                client.GetSharedModeEnginePeriod(format, out _, out _, out int minimum, out _);
                client.InitializeSharedAudioStream(EventCallback, minimum, format, 0);
                client.GetCurrentSharedModeEnginePeriod(out nint actual, out int period);
                Marshal.FreeCoTaskMem(actual);
                PeriodFrames = period;
                client.SetEventHandle(wake.SafeWaitHandle.DangerousGetHandle());
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(format);
        }
        client.GetBufferSize(out int capacity);
        CapacityFrames = capacity;
        TargetFrames = Exclusive ? ExclusiveTarget : PeriodFrames;
        if (TargetFrames <= 0 || TargetFrames > capacity)
        {
            throw new NotSupportedException($"Endpoint capacity {capacity} cannot support {TargetFrames} frames.");
        }
    }

    private static void ValidateMixFormat(nint format)
    {
        int tag = Marshal.ReadInt16(format);
        bool floating = tag == 3 || (tag == -2 && Marshal.ReadInt16(format, 16) >= 22 &&
            Marshal.PtrToStructure<Guid>(format + 24) == new Guid("00000003-0000-0010-8000-00AA00389B71"));
        if (!floating || Marshal.ReadInt16(format, 2) != 2 || Marshal.ReadInt32(format, 4) != SampleRate ||
            Marshal.ReadInt16(format, 12) != 8 || Marshal.ReadInt16(format, 14) != 32)
        {
            throw new NotSupportedException("Shared WASAPI requires a 48 kHz stereo float mix format.");
        }
    }

    private void Stream(IAudioClient3 client, IRenderClient output, IClock clock, WaitHandle wake)
    {
        var samples = new float[2 * TargetFrames];
        int[] pcm = Exclusive ? new int[samples.Length] : [];
        clock.GetFrequency(out ulong frequency);
        output.GetBuffer(TargetFrames, out _);
        output.ReleaseBuffer(TargetFrames, Silent);
        long written = TargetFrames;
        int task = 0;
        nint priority = AvSetMmThreadCharacteristics("Pro Audio", ref task);
        if (priority == 0)
        {
            throw new Win32Exception();
        }
        try
        {
            if (!AvSetMmThreadPriority(priority, 1)) // AVRT_PRIORITY_HIGH
            {
                throw new Win32Exception();
            }
            client.Start();
            try
            {
                ready.Set();
                while (!stopping)
                {
                    long bytes = GC.GetAllocatedBytesForCurrentThread();
                    if (Exclusive && !ArmTimer(wake.SafeWaitHandle, -7500L, 0, 0, 0, false))
                    {
                        throw new Win32Exception();
                    }
                    if (!wake.WaitOne(500))
                    {
                        throw new TimeoutException("WASAPI render thread missed its wakeup.");
                    }
                    long start = Stopwatch.GetTimestamp();
                    client.GetCurrentPadding(out int padding);
                    int frames = TargetFrames - padding;
                    if (frames <= 0)
                    {
                        continue;
                    }
                    var block = samples.AsSpan(0, frames * 2);
                    render(block);
                    if (Exclusive)
                    {
                        ConvertToPcm(block, pcm);
                    }
                    output.GetBuffer(frames, out nint address);
                    if (Exclusive)
                    {
                        Marshal.Copy(pcm, 0, address, block.Length);
                    }
                    else
                    {
                        Marshal.Copy(samples, 0, address, block.Length);
                    }
                    output.ReleaseBuffer(frames, 0);
                    if (observe != null)
                    {
                        long submitted = Stopwatch.GetTimestamp();
                        int result = clock.GetPosition(out ulong position, out ulong timestamp);
                        Marshal.ThrowExceptionForHR(result);
                        long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
                        observe(new OutputPacket(written, frames, padding, start, submitted, allocated,
                            position, frequency, result == 0 ? timestamp : 0));
                    }
                    written += frames;
                }
            }
            finally
            {
                client.Stop();
            }
        }
        finally
        {
            AvRevertMmThreadCharacteristics(priority);
        }
    }

    private static void ConvertToPcm(ReadOnlySpan<float> samples, Span<int> destination)
    {
        for (int i = 0; i < samples.Length; i++)
        {
            destination[i] = (int)(Math.Clamp(samples[i], -1f, 1f) * (double)int.MaxValue);
        }
    }
}
