using System.Diagnostics;
using System.Runtime.Versioning;
using Aurelian.Audio.Live;

namespace Musica.Studio;

/// <summary>Untimed controls, one producer, one WASAPI consumer. All analysis runs after playback.</summary>
[SupportedOSPlatform("windows")]
internal sealed class LatencyCheck
{
    private readonly record struct Sample(OutputPacket Packet, long Applied, int FirstSignal);
    private readonly Sample[] samples = new Sample[131072];
    private readonly long[] requests = new long[8192];
    private readonly LiveMixer mixer;
    private int count;
    private long acknowledged;
    private float peak;
    private int firstSignal;

    private static bool IsPause(long index) => index % 8 == 6;
    private static bool IsPlay(long index) => index % 8 == 7;

    private LatencyCheck(Session session)
    {
        var sources = session.Tracks.Select(t => (ReadOnlyMemory<float>)t.Samples).ToArray();
        mixer = new LiveMixer(Session.Rate, sources, edgeFadeFrames: Session.Rate / 250);
        mixer.TryPlay();
        Span<float> scratch = stackalloc float[480];
        while (mixer.RenderedFrames < session.Frames)
        {
            mixer.Render(scratch);
        }
        mixer.TryLocate(0);
    }

    public static void Run(bool exclusive)
    {
        var session = Session.Load(1);
        Console.WriteLine($"Market Day Reel, {session.Tracks.Length} stems, {Session.Rate} Hz, exclusive={exclusive}");
        foreach (bool guarded in new[] { false, true })
        {
            new LatencyCheck(session).Measure(session, exclusive, guarded);
        }
    }

    private void Render(Span<float> stereo)
    {
        mixer.Render(stereo);
        firstSignal = -1;
        for (int i = 0; i < stereo.Length; i++)
        {
            if (firstSignal < 0 && Math.Abs(stereo[i]) > .00001f)
            {
                firstSignal = i / 2;
            }
            peak = Math.Max(peak, Math.Abs(stereo[i]));
            stereo[i] *= .015625f; // Keep the probe quiet even when bypassing the Windows mixer.
        }
    }

    private void Observe(OutputPacket packet)
    {
        if (count == samples.Length)
        {
            throw new InvalidOperationException("WASAPI trace exhausted.");
        }
        long applied = mixer.Applied;
        samples[count++] = new Sample(packet, applied, firstSignal);
        Volatile.Write(ref acknowledged, applied);
    }

    private void Measure(Session session, bool exclusive, bool guarded)
    {
        var controls = new TrackMix[session.Tracks.Length];
        void Post(int index)
        {
            float pan = .45f * MathF.Sin(index * .17f);
            controls[0] = new TrackMix(-1, pan);
            controls[2] = new TrackMix(-2, -pan);
            requests[index] = Stopwatch.GetTimestamp();
            bool accepted;
            if (IsPause(index) || IsPlay(index))
            {
                accepted = mixer.TryPlay(IsPlay(index));
            }
            else
            {
                accepted = mixer.TryMix(controls, Session.Rate / 500);
            }
            if (!accepted)
            {
                throw new InvalidOperationException("Automation queue full.");
            }
        }

        using var output = new WasapiOutput(Render, exclusive, Observe);
        Console.WriteLine($"Period {output.PeriodFrames}, capacity {output.CapacityFrames}, target {output.TargetFrames}, guarded={guarded}");
        Post(0);
        Thread.Sleep(750);
        if (output.Failure != null || Volatile.Read(ref acknowledged) != mixer.Posted)
        {
            throw new InvalidOperationException("Output failed to warm up.", output.Failure);
        }

        long initial = mixer.Posted;
        int changes = 0;
        if (guarded && !GC.TryStartNoGCRegion(16 * 1024 * 1024, disallowFullBlockingGC: true))
        {
            throw new InvalidOperationException("Runtime declined the no-GC region.");
        }
        long start, end, bytes;
        TimeSpan pause;
        int collections;
        try
        {
            bytes = GC.GetTotalAllocatedBytes(true);
            pause = GC.GetTotalPauseDuration();
            collections = GC.CollectionCount(0);
            start = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(start).TotalSeconds < 10 && output.Failure == null)
            {
                Post(++changes);
                Thread.Sleep(7 + changes % 9);
            }
            while (Volatile.Read(ref acknowledged) < mixer.Posted && output.Failure == null)
            {
                if (Stopwatch.GetElapsedTime(start).TotalSeconds > 11)
                {
                    throw new TimeoutException("Controls did not reach the output thread.");
                }
                Thread.Sleep(1);
            }
            end = Stopwatch.GetTimestamp();
            collections = GC.CollectionCount(0) - collections;
            pause = GC.GetTotalPauseDuration() - pause;
            bytes = GC.GetTotalAllocatedBytes(true) - bytes;
        }
        finally
        {
            if (guarded)
            {
                GC.EndNoGCRegion();
            }
        }

        output.Dispose();
        if (output.Failure != null)
        {
            throw new InvalidOperationException("WASAPI playback failed.", output.Failure);
        }
        Console.WriteLine($"Wall {Stopwatch.GetElapsedTime(start, end).TotalSeconds:F3}s, peak (before attenuation) {peak:F3}, " +
            $"process {bytes} B, collections {collections}, GC pause {pause.TotalMilliseconds:F4} ms");
        Report(output, initial, changes, start, end);
        if (peak <= 0 || (guarded && (collections != 0 || pause != TimeSpan.Zero)))
        {
            throw new InvalidOperationException("Live audio or GC verification failed.");
        }
    }

    private void Report(WasapiOutput output, long initial, int changes, long start, long end)
    {
        var render = new List<double>();
        var gaps = new List<double>();
        var submission = new List<double>();
        var device = new List<double>();
        var play = new List<double>();
        var ahead = new List<double>();
        int empty = 0;
        int invalid = 0;
        int missed = 0;
        long allocated = 0;
        long applied = initial;
        int first = Array.FindIndex(samples, s => s.Packet.Submitted >= start);
        if (first < 1)
        {
            throw new InvalidOperationException("Missing warm-up or output packets.");
        }
        int last = first;
        for (int i = first; i < count && samples[i].Packet.Start <= end; i++)
        {
            last = i;
            var packet = samples[i].Packet;
            double cost = Ms(packet.Submitted - packet.Start);
            render.Add(cost);
            gaps.Add(Ms(packet.Start - samples[i - 1].Packet.Start));
            allocated += packet.AllocatedBytes;
            if (output.Exclusive && packet.Padding == 0)
            {
                empty++;
            }
            int budget = output.Exclusive ? packet.Padding : output.PeriodFrames;
            if (cost >= budget * 1000d / Session.Rate)
            {
                missed++;
            }
            if (packet.ClockTime100ns == 0)
            {
                invalid++;
            }
            else
            {
                ahead.Add(packet.FirstSampleMilliseconds(packet.Submitted, Session.Rate));
            }
            if (samples[i].Applied - applied > 1)
            {
                throw new InvalidOperationException("Two controls collapsed into a single output packet.");
            }
            if (applied < samples[i].Applied)
            {
                applied++;
                long request = requests[applied - initial];
                submission.Add(Ms(packet.Submitted - request));
                if (packet.ClockTime100ns != 0)
                {
                    double delay = packet.FirstSampleMilliseconds(request, Session.Rate);
                    device.Add(delay);
                    if (IsPlay(applied - initial))
                    {
                        if (samples[i].FirstSignal < 0 || samples[i - 1].FirstSignal >= 0)
                        {
                            throw new InvalidOperationException("Expected silence followed by a sounding play command.");
                        }
                        play.Add(delay + samples[i].FirstSignal * 1000d / Session.Rate);
                    }
                }
            }
        }
        var beginning = samples[first].Packet;
        var ending = samples[last].Packet;
        double frameMs = (ending.FirstFrame - beginning.FirstFrame) * 1000d / Session.Rate;
        double clockMs = (ending.ClockPosition - beginning.ClockPosition) * 1000d / ending.ClockFrequency;
        double wallMs = Ms(ending.Start - beginning.Start);
        Console.WriteLine($"Submitted span {frameMs:F3} ms, device {clockMs:F3} ms, wall {wallMs:F3} ms");
        Console.WriteLine($"Render thread {allocated} B, empty exclusive queues {empty}, over budget {missed}, invalid clocks {invalid}");
        Print("Render + submit", render);
        Print("Wake gap", gaps);
        Print("Queued at submit", ahead);
        Print("Control to submit", submission);
        Print("Control to device clock (estimate)", device);
        Print("Play to first signal at clock (estimate)", play);
        if (output.Exclusive && (device.Max() > 5 || play.Max() > 5))
        {
            throw new InvalidOperationException("Exclusive response exceeded the 5 ms target.");
        }
        if (submission.Count != changes || device.Count != changes || device.Min() < 0 || mixer.LateCommands != 0 ||
            invalid > 0 || ahead.Min() < 0 ||
            allocated != 0 || missed > 0 || empty > 0 || Math.Abs(frameMs - wallMs) > 5 || Math.Abs(clockMs - wallMs) > 5)
        {
            throw new InvalidOperationException("Control, clock, allocation or refill checks failed.");
        }
    }

    private static double Ms(long ticks) => ticks * 1000d / Stopwatch.Frequency;

    private static void Print(string name, List<double> times)
    {
        if (times.Count == 0)
        {
            throw new InvalidOperationException($"No observations for {name}.");
        }
        times.Sort();
        Console.WriteLine($"{name} ({times.Count}) ms: min {times[0]:F4}, p50 {times[times.Count / 2]:F4}, " +
            $"p99 {times[times.Count * 99 / 100]:F4}, max {times[^1]:F4}, above 5 ms {times.Count(t => t > 5)}");
    }
}
