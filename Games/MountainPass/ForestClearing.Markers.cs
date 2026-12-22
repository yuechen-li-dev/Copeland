using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.NativeComposition;
using Aurelian.Rendering.Contracts.Models;
using SkiaSharp;

internal static partial class ForestClearing
{
    private sealed partial class StageForest
    {
        private void Markers(NaturePatch3D patch)
        {
            void Gate(float station, string label, bool split)
            {
                var sample = road.At(station);
                var right = Vector3.Normalize(Vector3.Cross(sample.Forward, Vector3.UnitY));
                var facing = Vector3.Cross(right, Vector3.UnitY);
                float width = Half + .92f;
                var vertices = new List<NativeModel3DVertex>();
                var indices = new List<uint>();
                void Panel(float left, float bottom, float length, float height, bool post)
                {
                    uint first = (uint)vertices.Count;
                    void Corner(float u, float v)
                    {
                        var p = sample.Center + right * (left + u * length) + Vector3.UnitY * (bottom + v * height);
                        var uv = post ? new Vector2(.49f, .955f) : new Vector2(u, 1 - v);
                        vertices.Add(new(p, facing, Vector4.One, uv, new(right, -1)));
                    }
                    Corner(0, 0);
                    Corner(1, 0);
                    Corner(1, 1);
                    Corner(0, 1);
                    indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
                }
                foreach (int side in new[] { -1, 1 })
                {
                    Panel(side * width - .08f, -.5f, .16f, split ? 1.85f : 4.32f, true);
                    if (split) Panel(side * width - .85f, 1.18f, 1.7f, .7f, false);
                }
                if (!split) Panel(-width - .08f, 3.08f, 2 * width + .16f, 1.27f, false);
                var material = new ModelMaterial(label)
                {
                    BaseColorTexture = Banner(label, split),
                    Metallic = 0,
                    DoubleSided = true,
                };
                patch.Register(label, new NativeMesh3D(label, vertices, indices), material);
                patch.PlantAt(label, Vector3.Zero);
            }

            Gate(0, "START", false);
            for (int km = 1; km * 1000 < road.Length; km++) Gate(km * 1000, $"{km} KM", true);
            Gate(road.Length, "FINISH", false);
        }

        private static ModelTextureBinding Banner(string label, bool split)
        {
            int width = split ? 640 : 1664;
            using var bitmap = new SKBitmap(new SKImageInfo(width, 256, SKColorType.Rgba8888, SKAlphaType.Opaque));
            using var canvas = new SKCanvas(bitmap);
            using var paint = new SKPaint { IsAntialias = true };
            using var face = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
            using var font = new SKFont(face, split ? 166 : 176);
            canvas.Clear(new SKColor(18, 34, 56));
            paint.Color = new SKColor(255, 174, 28);
            canvas.DrawRect(0, 0, width, 14, paint);
            canvas.DrawRect(0, 236, width, 20, paint);
            paint.Color = SKColors.White;
            if (!split)
            {
                for (int col = 0; col < 6; col++)
                {
                    for (int row = 0; row < 4; row++)
                    {
                        if ((col + row) % 2 != 0) continue;
                        canvas.DrawRect(col * 56, 14 + row * 56, 56, 56, paint);
                        canvas.DrawRect(width - (col + 1) * 56, 14 + row * 56, 56, 56, paint);
                    }
                }
            }
            paint.TextAlign = SKTextAlign.Center;
            canvas.DrawText(label, width * .5f, 187, font, paint);
            return new(new(label, width, 256, [.. bitmap.Bytes]), new());
        }
    }
}
