using System.Diagnostics;
using Aurelian.Games;
using Aurelian.Graphics.Vulkan.Native3D;
using Silk.NET.Windowing;

internal static partial class ForestClearing
{
    internal readonly record struct PacingOptions(bool Enabled, bool Study, bool SwitchVisibility);

    private sealed partial class ForestDrive
    {
        private static double? GpuEndMilliseconds(Native3DCompletedGpuFrame? gpu)
        {
            if (gpu == null) return null;
            return gpu.EndTicks * (double)gpu.NanosecondsPerTick / 1e6;
        }

        private readonly record struct DrawCosts(double Prepare, double Slot, double Hud, double Buffered, Native3DCompletedGpuFrame? Gpu);

        private sealed class RacePacingLog(bool enabled)
        {
            private const int Frames = 1800;
            private long previous = Stopwatch.GetTimestamp();
            private TimeSpan previousPause = GC.GetTotalPauseDuration();
            private readonly List<string> rows = new(Frames + 1)
            {
                "utc,frame,mode,tick,station_m,gap_m,ready,lagging,interval_ms,buffer_ms,slot_ms," +
                "prepare_ms,hud_ms,present_ms,gpu_sequence,gpu_ms,gpu_end_ms,contact,gc_pause_ms," +
                "poll_ms,simulation_ms,work_ms",
            };
            private readonly Dictionary<string, (double Total, int Count)> passTimes = [];

            public bool Record(Duel duel, float station, DrawCosts costs, double present,
                long start, long simulationStart, long simulationEnd)
            {
                long end = Stopwatch.GetTimestamp();
                if (costs.Gpu != null)
                {
                    foreach (var pass in costs.Gpu.PassTimes)
                    {
                        passTimes.TryGetValue(pass.Pass, out var sample);
                        passTimes[pass.Pass] = (sample.Total + pass.Milliseconds, sample.Count + 1);
                    }
                }
                double poll = Stopwatch.GetElapsedTime(start, simulationStart).TotalMilliseconds;
                double simulation = Stopwatch.GetElapsedTime(simulationStart, simulationEnd).TotalMilliseconds;
                double work = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds - costs.Buffered - present;
                double interval = Stopwatch.GetElapsedTime(previous, end).TotalMilliseconds;
                previous = end;
                var pause = GC.GetTotalPauseDuration();
                double pauseMs = (pause - previousPause).TotalMilliseconds;
                previousPause = pause;
                string mode = enabled ? "jit" : "normal";
                rows.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                    $"{DateTime.UtcNow:O},{rows.Count - 1},{mode},{duel.Ticks},{station:F2}," +
                    $"{duel.Gap:F2},{!duel.Waiting},{duel.Lagging},{interval:F3},{costs.Buffered:F3}," +
                    $"{costs.Slot:F3},{costs.Prepare:F3},{costs.Hud:F3},{present:F3},{costs.Gpu?.Sequence}," +
                    $"{costs.Gpu?.ElapsedMilliseconds:F3},{GpuEndMilliseconds(costs.Gpu):F3}," +
                    $"{duel.Contact},{pauseMs:F3},{poll:F3},{simulation:F3},{work:F3}"));
                return rows.Count > Frames;
            }

            public void Save(string output)
            {
                Directory.CreateDirectory(output);
                File.WriteAllLines(Path.Combine(output, "race-frames.csv"), rows);
                foreach (var (name, sample) in passTimes.OrderByDescending(pair => pair.Value.Total))
                {
                    if (sample.Total > 0)
                        Console.WriteLine($"GPU {name} mean {sample.Total / sample.Count:F3} ms");
                }
                Console.WriteLine($"Recorded {rows.Count - 1} live race frames.");
            }
        }

        private void StudyPacing(IWindow window, NativeGameGraphics graphics, string output, bool visibilityStudy,
            Func<FramePacer?, bool, DrawCosts> draw)
        {
            Directory.CreateDirectory(output);
            using var pacer = new FramePacer();
            var presenter = graphics.Presenter;
            Console.WriteLine($"Pacing {graphics.Width}x{graphics.Height} {presenter.PresentMode} " +
                $"images={presenter.SwapchainImageCount} visible={window.IsVisible}");
            var samples = new List<string>
            {
                "utc,pass,mode,frame,station_m,interval_ms,wait_ms,poll_ms,work_ms,prepare_ms,slot_ms,hud_ms," +
                "acquire_ms,copy_ms,present_ms,gpu_sequence,gpu_ms,shadow_ms,geometry_ms,gc_pause_ms,buffer_ms,gpu_end_ms,visible",
            };
            for (int i = 0; i < 12; i++) draw(null, false);
            int pass = 0;
            string[] modes = ["normal", "paced", "jit", "jit", "paced", "normal"];
            int passes = visibilityStudy ? modes.Length * 3 : modes.Length;
            while (pass < passes)
            {
                string mode = modes[pass % modes.Length];
                graphics.Renderer.WaitForPendingFrames();
                if (visibilityStudy && pass % modes.Length == 0)
                {
                    window.IsVisible = pass != modes.Length;
                    window.DoEvents();
                }
                bool visible = window.IsVisible;
                pass++;
                graphics.Renderer.ResetTemporalHistory();
                Reset(Math.Min(214, road.Length * .25f));
                chase = default;
                pacer.Reset();
                long previous = Stopwatch.GetTimestamp();
                for (int frame = 0; frame < 420; frame++)
                {
                    if (window.IsClosing) throw new OperationCanceledException("Pacing study interrupted.");
                    long start = Stopwatch.GetTimestamp();
                    var gc = GC.GetTotalPauseDuration();
                    if (mode is "paced" or "jit") pacer.Begin();
                    long woke = Stopwatch.GetTimestamp();
                    if (mode == "jit") presenter.PollImage();
                    long polled = Stopwatch.GetTimestamp();
                    Step(TestDriver());
                    Step(TestDriver());
                    var costs = draw(mode == "jit" ? pacer : null, frame == 0);
                    long end = Stopwatch.GetTimestamp();
                    double interval = Stopwatch.GetElapsedTime(previous, end).TotalMilliseconds;
                    previous = end;
                    double wait = Stopwatch.GetElapsedTime(start, woke).TotalMilliseconds;
                    double poll = Stopwatch.GetElapsedTime(woke, polled).TotalMilliseconds;
                    double work = Stopwatch.GetElapsedTime(woke, end).TotalMilliseconds;
                    var present = presenter.LastTimings!;
                    var gpu = costs.Gpu;
                    double? gpuEnd = GpuEndMilliseconds(gpu);
                    double? shadow = gpu?.PassTimes.FirstOrDefault(p => p.Pass == "directional-shadow")?.Milliseconds;
                    double? geometry = gpu?.PassTimes.FirstOrDefault(p => p.Pass == "linear-lighting")?.Milliseconds;
                    double pause = (GC.GetTotalPauseDuration() - gc).TotalMilliseconds;
                    samples.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                        $"{DateTime.UtcNow:O},{pass},{mode},{frame},{progress:F2},{interval:F3},{wait:F3},{poll:F3}," +
                        $"{work:F3},{costs.Prepare:F3},{costs.Slot:F3},{costs.Hud:F3},{present.AcquireMilliseconds:F3}," +
                        $"{present.CopyMilliseconds:F3},{present.PresentMilliseconds:F3},{gpu?.Sequence}," +
                        $"{gpu?.ElapsedMilliseconds:F3},{shadow:F3},{geometry:F3},{pause:F3},{costs.Buffered:F3},{gpuEnd:F3},{visible}"));
                }
                Console.WriteLine($"Pass {pass} {mode} visible={visible} at {progress:F1} m");
                File.WriteAllLines(Path.Combine(output, "pacing.csv"), samples);
            }
        }
    }
}
