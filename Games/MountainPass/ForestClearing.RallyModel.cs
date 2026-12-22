using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Physics3D;
using Aurelian.Rendering.Contracts.Models;
using SkiaSharp;

internal static partial class ForestClearing
{
    private sealed class RallyModel
    {
        private sealed record Part(int Wheel, NativeModel3DVertex[] Local, NativeModel3DBatch Batch);
        private readonly List<Part> parts = [];
        public NativeModel3DBatch[] Batches { get; }

        public RallyModel(StaticModel source)
        {
            // tevy v1 faces +Z and the axle midpoint lies 45 mm behind its origin.
            var align = Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(0, 0, -.045f);
            var tail = Finish("rally.hatch", glass: false);
            var window = Finish("rally.window", glass: true);
            foreach (var occurrence in source.Occurrences)
            {
                var primitive = occurrence.Primitive;
                var material = primitive.Material;
                bool hatch = occurrence.Id.StartsWith("node-5/", StringComparison.Ordinal);
                if (hatch && material.Slot == "paint_body")
                    material = material with { Slot = "hatch", BaseColorTexture = tail };
                if (hatch && material.Slot == "backlight_body")
                    material = material with { BaseColorTexture = window, BaseColor = Vector4.One, Roughness = .27f, Metallic = .34f };
                var frame = occurrence.Transform * align;
                int wheel = occurrence.Id.Split('/')[0] switch
                {
                    "node-35" => 0,
                    "node-36" => 1,
                    "node-38" => 2,
                    "node-39" => 3,
                    _ => -1,
                };
                if (wheel >= 0)
                {
                    frame.Translation -= new Vector3(wheel % 2 == 0 ? -.77f : .77f, .315f, wheel < 2 ? -1.25f : 1.25f);
                }
                var local = new NativeModel3DVertex[primitive.Indices.Length];
                for (int i = 0; i < local.Length; i++)
                {
                    var v = primitive.Vertices[primitive.Indices[i]];
                    var normal = Vector3.Normalize(Vector3.TransformNormal(v.Normal, frame));
                    var axis = MathF.Abs(normal.Y) > .9f ? Vector3.UnitZ : Vector3.UnitY;
                    var tangent = Vector3.Normalize(Vector3.Cross(axis, normal));
                    var position = Vector3.Transform(v.Position, frame);
                    var uv = hatch ? new Vector2(.5f + position.X / 1.28f, 1.45f - position.Y) : v.Uv;
                    local[i] = new(position, normal, v.Color, uv, new(tangent, 1));
                }
                var batch = new NativeModel3DBatch(new NativeModel3DVertex[local.Length], material)
                {
                    TemporalIdentity = "rally/" + occurrence.Id,
                };
                parts.Add(new(wheel, local, batch));
            }
            if (parts.Where(p => p.Wheel >= 0).Select(p => p.Wheel).Distinct().Count() != 4)
                throw new InvalidDataException("The expected four rally wheel nodes are missing.");
            Batches = parts.Select(p => p.Batch).ToArray();
        }

        // Project artwork onto the imported tailgate in body space, at 800 texels per metre.
        private static ModelTextureBinding Finish(string name, bool glass)
        {
            using var bitmap = new SKBitmap(new SKImageInfo(1024, 800, SKColorType.Rgba8888, SKAlphaType.Opaque));
            using var canvas = new SKCanvas(bitmap);
            using var paint = new SKPaint { IsAntialias = true };
            using var face = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
            using var font = new SKFont(face, 70);
            if (glass)
            {
                canvas.Clear(new SKColor(32, 46, 56));
                paint.Color = new SKColor(62, 77, 82);
                for (int y = 89; y < 345; y += 24) canvas.DrawRect(0, y, 1024, 2, paint);
                paint.Color = new SKColor(255, 183, 34);
                canvas.DrawText("03", 750, 192, font, paint);
            }
            else
            {
                canvas.Clear(SKColors.White);
                paint.Color = new SKColor(19, 48, 132);
                canvas.DrawRect(0, 405, 1024, 87, paint);
                paint.Color = new SKColor(246, 150, 32);
                canvas.DrawRect(0, 498, 1024, 14, paint);
                paint.Color = new SKColor(19, 24, 31);
                canvas.DrawRoundRect(new SKRect(305, 469, 719, 582), 9, 9, paint);
                paint.Color = new SKColor(253, 194, 66);
                canvas.DrawRoundRect(new SKRect(314, 478, 710, 573), 6, 6, paint);
                paint.Color = new SKColor(14, 24, 39);
                canvas.DrawText("AUR  003", 366, 550, font, paint);
            }
            return new(new(name, bitmap.Width, bitmap.Height, [.. bitmap.Bytes]), new());
        }

        public void Pose(PhysicsPose3D pose, RaycastCar3D car)
        {
            var chassis = Matrix4x4.CreateTranslation(0, -car.RideHeight, 0) * pose.Matrix;
            foreach (var part in parts)
            {
                var matrix = chassis;
                if (part.Wheel >= 0)
                {
                    var wheel = car.Wheels[part.Wheel];
                    matrix = Matrix4x4.CreateRotationX(wheel.Spin) * Matrix4x4.CreateRotationY(wheel.Steering)
                        * Matrix4x4.CreateTranslation(wheel.Center) * pose.Matrix;
                }
                for (int i = 0; i < part.Local.Length; i++)
                {
                    var point = part.Local[i];
                    var tangent = new Vector3(point.Tangent.X, point.Tangent.Y, point.Tangent.Z);
                    part.Batch.Vertices[i] = point with
                    {
                        Position = Vector3.Transform(point.Position, matrix),
                        Normal = Vector3.TransformNormal(point.Normal, matrix),
                        Tangent = new(Vector3.TransformNormal(tangent, matrix), point.Tangent.W),
                    };
                }
            }
        }
    }
}
