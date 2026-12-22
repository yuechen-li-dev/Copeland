using System.Text.Json;
using Aurelian.Games;
using Aurelian.Graphics.Vulkan.Native3D;
using Silk.NET.Windowing;

internal static partial class ForestClearing
{
    private static void WindStudy(IWindow window, NativeGameGraphics graphics, Native3DScene scene,
        string output, bool sequence)
    {
        Directory.CreateDirectory(output);
        ulong frame = 0;
        var view = Views[0];
        var camera = Camera(graphics, view);
        var renderer = graphics.Renderer;
        var observations = new List<object>();

        Native3DFrameResult Render(float time, bool capture)
        {
            window.DoEvents();
            renderer.Wind = Breeze(time);
            var result = graphics.Render(scene, camera, view.Eye, capture);
            if (!graphics.Present(++frame)) throw new InvalidOperationException("Forest swapchain lost.");
            return result;
        }

        long Submit(float budget)
        {
            renderer.LodPixelError = budget;
            renderer.ResetTemporalHistory();
            for (int i = 0; i < 16; i++) Render(0, false);
            var pixels = Render(0, true).Pixels!;
            var reads = renderer.ReadVisibilityForQualification();
            long triangles = reads.Sum(group => group.SubmittedTriangles);
            var levels = reads.SelectMany(group => group.SelectedLods.Where((_, i) => (group.Ranks[i] & 255) > 0))
                .GroupBy(level => level).ToDictionary(group => group.Key, group => group.Count());
            Console.WriteLine($"Budget {budget} submitted {triangles} triangles, levels {JsonSerializer.Serialize(levels)}");
            observations.Add(new { budget, triangles, levels });
            string name = budget == 0 ? "full" : "lod";
            NativeGameGraphics.WritePng(Path.Combine(output, name + ".png"), graphics.Width, graphics.Height, pixels);
            return triangles;
        }

        long full = Submit(0);
        long reduced = Submit(LodBudget);
        if (reduced <= 0 || reduced >= full)
        {
            throw new InvalidOperationException("Expected GPU foliage LODs to reduce visible triangles.");
        }
        // Compare two fully converged poses at identical jitter phases to isolate actual motion.
        byte[] Pose(float time)
        {
            renderer.ResetTemporalHistory();
            for (int i = 0; i < 31; i++) Render(time, false);
            return Render(time, true).Pixels!;
        }

        var initial = Pose(0);
        var gust = Pose(1.1f);
        foreach (var region in Regions)
        {
            double change = Rms(Luminance(initial, graphics.Width, region, 0),
                Luminance(gust, graphics.Width, region, 0));
            Console.WriteLine($"Wind pose difference {region.Name} {change:F2}");
            observations.Add(new { region.Name, change });
            if (region.Name != "bark" && change < 2)
            {
                throw new InvalidOperationException($"Wind produced no significant motion in {region.Name}.");
            }
        }

        renderer.ResetTemporalHistory();
        var times = new List<double>();
        for (int i = -32; i < 96; i++)
        {
            var result = Render(i / 60f, false);
            if (i >= 0 && result.CompletedGpuFrame is { } gpu) times.Add(gpu.ElapsedMilliseconds);
        }
        times.Sort();
        if (times.Count > 0)
        {
            var median = times[times.Count / 2];
            Console.WriteLine($"Moving foliage GPU median {median:F2} ms");
            observations.Add(new { WindGpuMs = median, Samples = times.Count });
        }
        File.WriteAllText(Path.Combine(output, "wind.json"),
            JsonSerializer.Serialize(observations, new JsonSerializerOptions { WriteIndented = true }));
        if (sequence)
        {
            using var stream = File.Create(Path.Combine(output, "wind.rgba"));
            for (int i = 0; i < 120; i++)
            {
                var result = Render((96 + i * 2) / 60f, true);
                stream.Write(result.Pixels!);
            }
        }
    }
}
