using System.Numerics;
using System.Text.Json;
using Aurelian.Games;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.NativeComposition;
using Aurelian.Rendering.Contracts.Models;
using Silk.NET.Windowing;

internal static partial class ForestClearing
{
    private enum Brush { Raise, Lower, Grade, Soil, Leaves, Clear, Grow }

    private sealed class Editor
    {
        private readonly NaturePatch3D plants;
        private readonly ModelMaterial ground;
        private readonly List<TerrainBrush3D> strokes;
        private readonly int initialCount;
        public TerrainField3D Field { get; private set; }
        public Native3DScene Scene { get; private set; }
        public Brush Tool { get; set; }
        public float Radius { get; set; } = 1.3f;
        public string Title => $"Aurelian | {Tool} {Radius:F1} m   •   1–7 brush   •   Wheel size   •   Click paint   •   Z undo   •   P save";

        public Editor(string directory, string recipe, bool wind)
        {
            strokes = LoadBrushes(recipe);
            initialCount = strokes.Count;
            Field = AuthorTerrain(strokes);
            plants = LoadPlants(directory, wind);
            ground = Ground(directory);
            Scene = Compose(plants, ground, Field);
        }

        public bool Undo()
        {
            if (strokes.Count == initialCount) return false;
            strokes.RemoveAt(strokes.Count - 1);
            Field = AuthorTerrain(strokes);
            Scene = Compose(plants, ground, Field);
            return true;
        }

        public string Save(string output)
        {
            Directory.CreateDirectory(output);
            string path = Path.Combine(output, $"terrain-{DateTime.UtcNow:yyyyMMdd-HHmmss-fffffff}.json");
            using var file = new FileStream(path, FileMode.CreateNew);
            JsonSerializer.Serialize(file, strokes, new JsonSerializerOptions { WriteIndented = true });
            return path;
        }

        // Pick the terrain through foliage, using the unjittered Vulkan projection.
        public bool Paint(Vector2 cursor, Matrix4x4 camera, Vector3 eye)
        {
            if (!Matrix4x4.Invert(camera, out var inverse)) return false;
            var far = Vector4.Transform(new Vector4(cursor * 2 - Vector2.One, 1, 1), inverse);
            var direction = Vector3.Normalize(new Vector3(far.X, far.Y, far.Z) / far.W - eye);
            float step = Field.Spacing * .25f;
            for (float distance = step; distance < 55; distance += step)
            {
                var point = eye + direction * distance;
                if (point.X < Field.Origin.X || point.Z < Field.Origin.Y
                    || point.X > Field.Origin.X + Field.Columns * Field.Spacing
                    || point.Z > Field.Origin.Y + Field.Rows * Field.Spacing) return false;
                if (point.Y > Field.Height(point.X, point.Z)) continue;
                float low = distance - step;
                float high = distance;
                for (int i = 0; i < 10; i++)
                {
                    float mid = (low + high) * .5f;
                    point = eye + direction * mid;
                    if (point.Y > Field.Height(point.X, point.Z)) low = mid;
                    else high = mid;
                }
                Stamp(point.X, point.Z);
                return true;
            }
            return false;
        }

        private void Stamp(float x, float z)
        {
            var stamp = new TerrainBrush3D(x, z, Radius);
            var brush = Tool switch
            {
                Brush.Raise => stamp with { Raise = .22f },
                Brush.Lower => stamp with { Raise = -.22f },
                Brush.Grade => stamp with { Grade = Field.Height(x, z), Hardness = .55f },
                Brush.Soil => stamp with { Blend = 0 },
                Brush.Leaves => stamp with { Blend = 1 },
                Brush.Clear => stamp with { Density = 0, Hardness = .55f },
                Brush.Grow => stamp with { Density = 1 },
                _ => throw new ArgumentOutOfRangeException(),
            };
            strokes.Add(brush);
            Field.Stamp(brush);
            Scene = Compose(plants, ground, Field);
        }
    }

    private static void CheckEditor(IWindow window, NativeGameGraphics graphics, Editor editor, string output)
    {
        Directory.CreateDirectory(output);
        var view = Views[0];
        var camera = Camera(graphics, view);
        ulong frame = 0;
        string CaptureEdit(string name)
        {
            graphics.Renderer.ResetTemporalHistory();
            for (int i = 0; i < 16; i++)
            {
                window.DoEvents();
                var result = graphics.Render(editor.Scene, camera, view.Eye, i == 15);
                if (!graphics.Present(++frame)) throw new InvalidOperationException("Forest swapchain lost.");
                if (i == 15)
                {
                    NativeGameGraphics.WritePng(Path.Combine(output, name + ".png"), graphics.Width, graphics.Height, result.Pixels!);
                    return result.PixelSha256!;
                }
            }
            throw new InvalidOperationException("Missing editor capture.");
        }

        var original = CaptureEdit("original");
        int count = editor.Scene.Instances.Count;
        var cursor = new Vector2(.48f, .83f);
        void Paint(Brush tool)
        {
            editor.Tool = tool;
            if (!editor.Paint(cursor, camera, view.Eye)) throw new InvalidOperationException("Ground pick missed.");
        }
        Paint(Brush.Leaves);
        string painted = CaptureEdit("leaves");
        if (painted == original || editor.Scene.Instances.Count != count)
            throw new InvalidOperationException("Layer painting must change pixels and preserve planting.");
        Paint(Brush.Raise);
        if (CaptureEdit("raised") == painted) throw new InvalidOperationException("Raise did not change the terrain.");
        Paint(Brush.Clear);
        if (editor.Scene.Instances.Count >= count) throw new InvalidOperationException("Foliage clearing had no effect.");
        string path = editor.Save(output);
        var restored = AuthorTerrain(LoadBrushes(path));
        if (!restored.Mesh("restored", 2.65f).Vertices.SequenceEqual(editor.Field.Mesh("current", 2.65f).Vertices))
            throw new InvalidOperationException("Terrain save and replay differ.");
        if (!editor.Undo() || !editor.Undo() || !editor.Undo() || editor.Undo() || CaptureEdit("undo") != original)
            throw new InvalidOperationException("Terrain undo did not reproduce the original scene.");
        Console.WriteLine($"Verified painting, raising, clearing, saving and undo. Recipe: {path}");
    }
}
