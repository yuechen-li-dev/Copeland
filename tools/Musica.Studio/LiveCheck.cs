using System.Diagnostics;
using Aurelian.Audio.Live;
using NAudio.Wave;

namespace Musica.Studio;

/// <summary>Run in a separate process so the measured GC counters exclude the editor and its UI.</summary>
internal sealed class LiveCheck : ISampleProvider
{
    private readonly LiveMixer mixer;
    private readonly long[] ticks = new long[65536];
    private readonly int[] sizes = new int[65536];
    private int callbacks;
    private long allocated;
    private int armed;
    private int done;
    private int frames;
    private long last;
    private long maxGap;
    private float peak;

    private LiveCheck(Session session)
    {
        var sources = session.Tracks.Select(t => (ReadOnlyMemory<float>)t.Samples).ToArray();
        mixer = new LiveMixer(Session.Rate, sources, edgeFadeFrames: Session.Rate / 250);
        // Drive the actual sample paths and touch every page before opening the device.
        float[] scratch = new float[480];
        mixer.TryPlay();
        while (mixer.RenderedFrames < session.Frames)
        {
            mixer.Render(scratch);
        }
        mixer = new LiveMixer(Session.Rate, sources, edgeFadeFrames: Session.Rate / 250);
        mixer.TryPlay();
    }

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(Session.Rate, 2);

    public static void Run()
    {
        var session = Session.Load(1);
        foreach (bool guarded in new[] { false, true })
        {
            var probe = new LiveCheck(session);
            probe.Measure(session, guarded);
        }
    }

    private void Measure(Session session, bool guarded)
    {
        using var device = new WaveOutEvent { DesiredLatency = 60, NumberOfBuffers = 3 };
        device.Init(this.ToWaveProvider());
        device.Play();
        Thread.Sleep(600);
        long before = device.GetPosition();
        Console.WriteLine($"Warmup: {before / WaveFormat.BlockAlign} frames in 600 ms");
        if (before <= 0)
        {
            throw new InvalidOperationException("WaveOut failed to advance during warmup.");
        }

        var controls = new TrackMix[session.Tracks.Length];
        Console.WriteLine($"Market Day Reel, {controls.Length} stems, {Session.Rate} Hz. No-GC region: {guarded}");
        if (guarded && !GC.TryStartNoGCRegion(16 * 1024 * 1024, disallowFullBlockingGC: true))
        {
            throw new InvalidOperationException("Runtime declined the 16 MiB no-GC budget.");
        }
        long processBytes;
        TimeSpan pauses;
        int gen0, gen1, gen2;
        TimeSpan elapsed;
        try
        {
            gen0 = GC.CollectionCount(0);
            gen1 = GC.CollectionCount(1);
            gen2 = GC.CollectionCount(2);
            pauses = GC.GetTotalPauseDuration();
            processBytes = GC.GetTotalAllocatedBytes(precise: true);
            long start = Stopwatch.GetTimestamp();
            long timeout = start + Stopwatch.Frequency * 60;
            Volatile.Write(ref armed, 1);

            // One producer submits a full mix every eighth, four eighths ahead.
            int change = 1;
            while (Volatile.Read(ref done) == 0)
            {
                if (Stopwatch.GetTimestamp() > timeout)
                {
                    throw new TimeoutException($"WaveOut {device.PlaybackState}, {callbacks} callbacks, " +
                        $"{mixer.RenderedFrames} rendered, device bytes {device.GetPosition() - before}, " +
                        $"{mixer.Applied} commands and {mixer.LateCommands} late.");
                }
                long next = session.Frame(change * .5);
                if (next < session.Frames && next <= mixer.RenderedFrames + session.Frame(2))
                {
                    float pan = .45f * MathF.Sin(change * .15f);
                    controls[0] = new TrackMix(-1, pan);
                    controls[2] = new TrackMix(-2, -pan);
                    controls[^1] = new TrackMix(Muted: change % 32 is 30 or 31);
                    if (!mixer.TryMix(controls, Session.Rate / 100, next))
                    {
                        throw new InvalidOperationException("Automation queue full.");
                    }
                    change++;
                }
                Thread.Sleep(1);
            }
            elapsed = Stopwatch.GetElapsedTime(start);
            processBytes = GC.GetTotalAllocatedBytes(precise: true) - processBytes;
            pauses = GC.GetTotalPauseDuration() - pauses;
            gen0 = GC.CollectionCount(0) - gen0;
            gen1 = GC.CollectionCount(1) - gen1;
            gen2 = GC.CollectionCount(2) - gen2;
        }
        finally
        {
            if (guarded)
            {
                GC.EndNoGCRegion();
            }
        }

        long deviceFrames = (device.GetPosition() - before) / WaveFormat.BlockAlign;
        // Let already-submitted buffers reach the device before stopping.
        Thread.Sleep(device.DesiredLatency + 30);
        device.Stop();
        int over = 0;
        for (int i = 0; i < callbacks; i++)
        {
            if (ticks[i] * Session.Rate > sizes[i] * Stopwatch.Frequency)
            {
                over++;
            }
        }
        Array.Sort(ticks, 0, callbacks);
        double Ms(long value) => 1000d * value / Stopwatch.Frequency;
        double expectedSeconds = session.Frames / (double)Session.Rate;
        Console.WriteLine($"Wall time {elapsed.TotalSeconds:F3}s for {expectedSeconds:F3}s of music");
        Console.WriteLine($"{callbacks} callbacks, {sizes[0]} frames ({sizes[0] * 1000d / Session.Rate:F2} ms), " +
            $"device advanced {deviceFrames} frames, peak {peak:F3}");
        Console.WriteLine($"Render p99 {Ms(ticks[callbacks * 99 / 100]):F4} ms, max {Ms(ticks[callbacks - 1]):F4} ms, " +
            $"over budget {over}, max callback start gap {Ms(maxGap):F2} ms");
        Console.WriteLine($"Applied {mixer.Applied - 1} mix changes, late {mixer.LateCommands}, " +
            $"mixer allocated {allocated} B, process allocated {processBytes} B");
        Console.WriteLine($"GC counts {gen0}/{gen1}/{gen2}, GC pause {pauses.TotalMilliseconds:F4} ms");
        if (Math.Abs(elapsed.TotalSeconds - expectedSeconds) > .25 || over != 0 ||
            allocated != 0 || mixer.LateCommands != 0 || mixer.Applied != session.Music.Length.ToBeats() * 2 || peak <= 0 ||
            deviceFrames < session.Frames - Session.Rate / 10 || (guarded && (gen0 + gen1 + gen2 != 0 || pauses != TimeSpan.Zero)))
        {
            throw new InvalidOperationException("Live playback checks failed.");
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        Span<float> samples = buffer.AsSpan(offset, count);
        if (Volatile.Read(ref armed) == 0 || done != 0)
        {
            samples.Clear();
            return count;
        }
        long start = Stopwatch.GetTimestamp();
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        mixer.Render(samples);
        if (frames + count / 2 > mixer.SourceFrames)
        {
            samples[((mixer.SourceFrames - frames) * 2)..].Clear();
        }
        allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
        ticks[callbacks] = Stopwatch.GetTimestamp() - start;
        sizes[callbacks++] = samples.Length / 2;
        if (last != 0)
        {
            maxGap = Math.Max(maxGap, start - last);
        }
        last = start;
        foreach (float sample in samples)
        {
            peak = Math.Max(peak, Math.Abs(sample));
        }
        frames += samples.Length / 2;
        if (frames >= mixer.SourceFrames)
        {
            Volatile.Write(ref done, 1);
        }
        return count;
    }
}
