using Aurelian.NativeComposition;
using SkiaSharp;

internal static partial class ForestClearing
{
    private sealed record StageProfile(float Ascent, float Descent, float Low, float High, float MinGrade, float MaxGrade)
    {
        public static StageProfile Write(RoadPath3D road, string output, float seconds, IReadOnlyList<float> splits, StageForest stage)
        {
            int count = (int)MathF.Ceiling(road.Length);
            var samples = Enumerable.Range(0, count + 1).Select(i => road.At(Math.Min(i, road.Length))).ToArray();
            float ascent = 0;
            float descent = 0;
            float minGrade = float.PositiveInfinity;
            float maxGrade = float.NegativeInfinity;
            for (int i = 1; i < samples.Length; i++)
            {
                float delta = samples[i].Center.Y - samples[i - 1].Center.Y;
                float grade = 100 * delta / (samples[i].Station - samples[i - 1].Station);
                ascent += Math.Max(delta, 0);
                descent += Math.Max(-delta, 0);
                minGrade = Math.Min(minGrade, grade);
                maxGrade = Math.Max(maxGrade, grade);
            }
            var profile = new StageProfile(ascent, descent, samples.Min(p => p.Center.Y), samples.Max(p => p.Center.Y),
                minGrade, maxGrade);
            profile.Draw(samples, output, seconds, splits, stage);
            return profile;
        }

        private void Draw(RoadSample3D[] route, string output, float seconds, IReadOnlyList<float> splits, StageForest stage)
        {
            using var bitmap = new SKBitmap(1500, 660);
            using var canvas = new SKCanvas(bitmap);
            using var face = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
            using var font = new SKFont(face, 22);
            using var ink = new SKPaint { IsAntialias = true };
            var white = new SKColor(246, 245, 226);
            var muted = new SKColor(158, 190, 180);
            var gold = new SKColor(255, 189, 62);
            var green = new SKColor(96, 219, 164);
            var grid = new SKColor(54, 82, 76);
            canvas.Clear(new SKColor(15, 36, 35));
            void Label(string text, float x, float y, float size, SKColor color, SKTextAlign align = SKTextAlign.Left)
            {
                ink.Color = color;
                ink.TextAlign = align;
                ink.Style = SKPaintStyle.Fill;
                font.Size = size;
                canvas.DrawText(text, x, y, font, ink);
            }

            float length = route[^1].Station;
            string title = stage.Name?.ToUpperInvariant() ?? "AURELIAN   /   FOREST RALLY";
            Label(title, 48, 59, 24, gold);
            string kind = stage.Mixed ? "MIXED" : "GRAVEL";
            Label($"{length / 1000:F2} km   •   {kind}", 48, 104, 32, white);
            float west = route.Min(p => p.Center.X);
            float east = route.Max(p => p.Center.X);
            float north = route.Min(p => p.Center.Z);
            float south = route.Max(p => p.Center.Z);
            float scale = Math.Min(390 / Math.Max(1, east - west), 412 / Math.Max(1, south - north));
            SKPoint Map(RoadSample3D p) => new(250 + (p.Center.X - (west + east) * .5f) * scale,
                358 + (p.Center.Z - (north + south) * .5f) * scale);
            float bottom = MathF.Floor(MathF.Round(Low, 2) / 10) * 10;
            float step = Math.Max(10, MathF.Ceiling((High - bottom) / 40) * 10);
            float X(float s) => 600 + 830 * s / length;
            float Y(float h) => 423 - 64 * (h - bottom) / step;

            Label("ELEVATION", 540, 59, 24, gold);
            Label($"+{Ascent:F0} m up     −{Descent:F0} m down", 540, 104, 32, white);
            Label($"Grades   {MinGrade:F1}%  to  +{MaxGrade:F1}%", 1430, 103, 23, muted, SKTextAlign.Right);
            for (int i = 0; i <= 4; i++)
            {
                float height = bottom + i * step;
                ink.Color = grid;
                ink.StrokeWidth = 2;
                canvas.DrawLine(600, Y(height), 1430, Y(height), ink);
                Label($"{height:F0} m", 580, Y(height) + 6, 18, muted, SKTextAlign.Right);
            }

            SKColor Color(SurfaceKind surface) => surface switch
            {
                SurfaceKind.Asphalt => new SKColor(112, 194, 255),
                SurfaceKind.Gravel when stage.Mixed => gold,
                SurfaceKind.Dirt => new SKColor(250, 131, 99),
                _ => green,
            };
            if (stage.Mixed)
            {
                int left = 45;
                foreach (var surface in Enum.GetValues<SurfaceKind>())
                {
                    ink.Color = Color(surface);
                    canvas.DrawCircle(left, 625, 6, ink);
                    Label(surface.ToString(), left + 14, 631, 18, white);
                    left += 118;
                }
            }
            int first = 0;
            while (first < route.Length - 1)
            {
                var surface = stage.Kind(route[first].Station);
                using var trace = new SKPath();
                using var profile = new SKPath();
                trace.MoveTo(Map(route[first]));
                profile.MoveTo(X(route[first].Station), Y(route[first].Center.Y));
                int last = first;
                do
                {
                    var point = route[++last];
                    trace.LineTo(Map(point));
                    profile.LineTo(X(point.Station), Y(point.Center.Y));
                }
                while (last < route.Length - 1 && stage.Kind(route[last].Station) == surface);
                ink.Style = SKPaintStyle.Stroke;
                ink.StrokeWidth = 6;
                ink.Color = Color(surface);
                canvas.DrawPath(trace, ink);
                canvas.DrawPath(profile, ink);
                profile.LineTo(X(route[last].Station), 423);
                profile.LineTo(X(route[first].Station), 423);
                profile.Close();
                ink.Style = SKPaintStyle.Fill;
                ink.Color = Color(surface).WithAlpha(42);
                canvas.DrawPath(profile, ink);
                first = last;
            }

            void Marker(int index, string text, SKColor color)
            {
                var point = Map(route[index]);
                float x = X(route[index].Station);
                ink.Color = color;
                canvas.DrawCircle(point, 9, ink);
                canvas.DrawCircle(x, Y(route[index].Center.Y), 8, ink);
                Label(text, x, 465, 19, color, SKTextAlign.Center);
            }
            Marker(0, "Start", gold);
            Marker(route.Length - 1, "Finish", gold);
            var start = Map(route[0]);
            var finish = Map(route[^1]);
            Label("Start", start.X, start.Y + 34, 20, gold, SKTextAlign.Center);
            Label("Finish", finish.X, finish.Y + 34, 20, gold, SKTextAlign.Center);
            for (int i = 1; i * 1000 < length; i++) Marker(i * 1000, $"{i} km", white);
            Label("AUTO DRIVER    /    ELAPSED TIME", 540, 537, 19, muted);
            for (int i = 0; i <= splits.Count; i++)
            {
                bool final = i == splits.Count;
                float x = 540 + 900f * i / (splits.Count + 1);
                var time = TimeSpan.FromSeconds(final ? seconds : splits[i]);
                string label = final ? "Finish" : $"{i + 1} km";
                Label($"{label}   {time:mm\\:ss\\.fff}", x, 588, 22, final ? gold : white);
            }
            using var image = SKImage.FromBitmap(bitmap);
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(output, "profile.png"), png.ToArray());
        }
    }
}
