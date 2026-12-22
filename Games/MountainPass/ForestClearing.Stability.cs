using System.Numerics;
using System.Text.Json;
using Aurelian.Games;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Rendering.Contracts.Models;
using Silk.NET.Windowing;

internal static partial class ForestClearing
{
    private sealed record Region(string Name, int X, int Y, int Width, int Height);
    private sealed record Measurement(string Path, string Name, double Rms, double Detail, double? GpuMs);

    private static readonly Region[] Regions =
    [
        new("grass", 285, 741, 490, 300),
        new("leaves", 692, 60, 450, 335),
        new("bark", 30, 320, 87, 360),
    ];

    private static float[] Luminance(byte[] pixels, int width, Region area, int offset)
    {
        var values = new float[area.Width * area.Height];
        for (int y = 0; y < area.Height; y++)
        {
            for (int x = 0; x < area.Width; x++)
            {
                int i = 4 * ((area.Y + y) * width + area.X + x + offset);
                values[y * area.Width + x] = .2126f * pixels[i] + .7152f * pixels[i + 1] + .0722f * pixels[i + 2];
            }
        }
        return values;
    }

    private static double Rms(float[] a, float[] b)
    {
        double sum = 0;
        for (int i = 0; i < a.Length; i++)
        {
            double difference = a[i] - b[i];
            sum += difference * difference;
        }
        return Math.Sqrt(sum / a.Length);
    }

    // Contrast of the temporal mean avoids rewarding sharpness from flickering pixels.
    private static double Detail(float[] mean, int width)
    {
        double sum = 0;
        for (int i = 0; i < mean.Length - width; i++)
        {
            if ((i + 1) % width == 0) continue;
            sum += Math.Abs(mean[i + 1] - mean[i]) + Math.Abs(mean[i + width] - mean[i]);
        }
        return sum / (2 * (mean.Length / width - 1) * (width - 1));
    }

    private static void CheckStability(IWindow window, NativeGameGraphics graphics, Native3DScene scene,
        string output, bool saveCrops)
    {
        var stabilized = graphics.Settings;
        if (graphics.Width != 1920 || graphics.Height != 1080 || !stabilized.StabilizeStaticCoverage)
        {
            throw new ArgumentException("Run --stability with the default 1920x1080 morning profile.");
        }
        ulong frame = 0;
        graphics.Settings = stabilized with
        {
            StabilizeStaticCoverage = false,
            TemporalHistoryWeight = Graphics3DSettings.Default.TemporalHistoryWeight,
        };
        Console.WriteLine("Standard temporal AA");
        var baseline = MeasureStability(window, graphics, scene, Path.Combine(output, "standard"), saveCrops, ref frame);
        graphics.Settings = stabilized;
        Console.WriteLine("Static coverage");
        var candidate = MeasureStability(window, graphics, scene, Path.Combine(output, "coverage"), saveCrops, ref frame);
        foreach (var before in baseline.Where(item => item.Name != "bark"))
        {
            var after = candidate.Single(item => item.Path == before.Path && item.Name == before.Name);
            double maximumRatio = before.Path switch
            {
                "still" => .25,
                "pan" => .55,
                _ => .9,
            };
            if (before.Rms <= 0 || after.Rms > before.Rms * maximumRatio || after.Detail < .75 * before.Detail)
            {
                throw new InvalidOperationException($"Forest stability regression in {before.Path} {before.Name}. " +
                    $"RMS {before.Rms:F2} -> {after.Rms:F2}, detail {before.Detail:F2} -> {after.Detail:F2}.");
            }
        }
    }

    // Export unaligned, display-resolution crops for visual review of the motion.
    private static void SaveCrops(string file, byte[] pixels, int width)
    {
        const int cropWidth = 512;
        const int rows = 320;
        const int stride = cropWidth * 4;
        var crops = new byte[2 * rows * stride];
        for (int y = 0; y < rows; y++)
        {
            Buffer.BlockCopy(pixels, ((60 + y) * width + 692) * 4, crops, y * stride, stride);
            Buffer.BlockCopy(pixels, ((741 + y) * width + 285) * 4, crops, (rows + y) * stride, stride);
        }
        NativeGameGraphics.WritePng(file, cropWidth, rows * 2, crops);
    }

    private static List<Measurement> MeasureStability(IWindow window, NativeGameGraphics graphics,
        Native3DScene scene, string output, bool saveCrops, ref ulong frame)
    {
        Directory.CreateDirectory(output);
        var view = Views[0];
        var camera = Camera(graphics, view);
        var results = new List<Measurement>();
        foreach (var path in new[] { "still", "pan", "walk", "wind" })
        {
            graphics.Renderer.Wind = default;
            bool paired = path is "walk" or "wind";
            graphics.Renderer.ResetTemporalHistory();
            var samples = Regions.ToDictionary(r => r, _ => new List<float[]>());
            var times = new List<double>();
            // The projected pan is 1.5 pixels/frame. Every second frame aligns exactly
            // without resampling, so the metric does not count intended motion as noise.
            for (int i = -48; i < 32; i++)
            {
                window.DoEvents();
                var eye = view.Eye;
                var clip = camera;
                float shift = 0;
                float step = Math.Max(0, Math.Min(i, 32 - i));
                if (path == "wind")
                {
                    graphics.Renderer.Wind = Breeze(step / 60);
                }
                if (path == "pan")
                {
                    shift = i * 1.5f;
                    clip *= Matrix4x4.CreateTranslation(2 * shift / graphics.Width, 0, 0);
                }
                if (path == "walk")
                {
                    // Visit the same eye positions in both directions to reveal trails.
                    var delta = new Vector3(step * .028f, 0, -step * .021f);
                    eye += delta;
                    clip = Camera(graphics, view with { Eye = eye, Target = view.Target + delta });
                }
                bool capture = i >= 0 && (saveCrops || path != "pan" || i % 2 == 0);
                var result = graphics.Render(scene, clip, eye, capture);
                if (!graphics.Present(++frame)) throw new InvalidOperationException("Forest swapchain lost.");
                if (!paired && i >= -32 && i < 0 && result.CompletedGpuFrame is { } gpu)
                {
                    times.Add(gpu.ElapsedMilliseconds);
                }
                if (!capture) continue;
                if (saveCrops)
                {
                    SaveCrops(Path.Combine(output, "crops", $"{path}-{i:D2}.png"), result.Pixels!, graphics.Width);
                }
                if (path == "pan" && i % 2 != 0) continue;
                foreach (Region region in Regions)
                {
                    samples[region].Add(Luminance(result.Pixels!, graphics.Width, region, (int)shift));
                }
                if (i == 8)
                {
                    NativeGameGraphics.WritePng(Path.Combine(output, path + ".png"), graphics.Width, graphics.Height, result.Pixels!);
                }
            }
            times.Sort();
            foreach (Region region in Regions)
            {
                var frames = samples[region];
                var errors = new List<double>();
                var pairDetails = new List<double>();
                var mean = new float[frames[0].Length];
                for (int i = 0; i < frames.Count; i++)
                {
                    if (paired)
                    {
                        if (i == 0 || i >= 16) continue;
                        var returning = frames[32 - i];
                        errors.Add(Rms(frames[i], returning));
                        for (int j = 0; j < mean.Length; j++)
                        {
                            mean[j] = (frames[i][j] + returning[j]) * .5f;
                        }
                        pairDetails.Add(Detail(mean, region.Width));
                        continue;
                    }
                    if (i > 0) errors.Add(Rms(frames[i], frames[i - 1]));
                    for (int j = 0; j < mean.Length; j++)
                    {
                        mean[j] += frames[i][j] / frames.Count;
                    }
                }
                double detail = paired ? pairDetails.Average() : Detail(mean, region.Width);
                double? median = times.Count == 0 ? null : times[times.Count / 2];
                results.Add(new(path, region.Name, errors.Average(), detail, median));
                string timing = median.HasValue ? $" GPU {median:F2} ms" : "";
                Console.WriteLine($"{path} {region.Name} RMS {errors.Average():F3} detail {detail:F3}{timing}");
            }
        }
        File.WriteAllText(Path.Combine(output, "stability.json"),
            JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        return results;
    }
}
