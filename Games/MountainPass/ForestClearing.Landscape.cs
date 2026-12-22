using System.Numerics;
using Aurelian.NativeComposition;
using Aurelian.Rendering.Contracts.Models;
using static System.MathF;

internal static partial class ForestClearing
{
    private sealed partial class StageForest
    {
        // One permanent terrain mesh behind the detailed, collidable road sections.
        // Keep it below the road at every crossing, even on opposing switchbacks.
        private void Landscape(NaturePatch3D patch, RoutePack route)
        {
            var samples = new List<Vector3>();
            for (float s = 0; s < road.Length; s += 12) samples.Add(road.At(s).Center);
            samples.Add(road.At(road.Length).Center);
            Vector3 low = samples.Aggregate(Vector3.Min);
            Vector3 high = samples.Aggregate(Vector3.Max);
            var center = (low + high) * .5f;
            int columns = MaxCells(high.X - low.X);
            int rows = MaxCells(high.Z - low.Z);
            const float step = 8;
            var origin = new Vector2(center.X - columns * step / 2, center.Z - rows * step / 2);
            var random = new Random(route.Seed);
            float[] noise = Enumerable.Range(0, 256 * 256).Select(_ => random.NextSingle()).ToArray();
            var terrain = new TerrainField3D(origin, columns, rows, step, Sample);
            float Detail(Vector2 point) => .57f + .72f * Noise(point.X / 12, point.Y / 12);
            var stone = ground.GetValueOrDefault(SurfaceKind.Gravel);
            patch.Register("range", terrain.Mesh("range", 56, Tint, Detail), new ModelMaterial("range")
            {
                Roughness = .98f,
                Metallic = 0,
                BaseColorTexture = stone?.BaseColorTexture,
                NormalTexture = stone?.NormalTexture,
                NormalScale = .38f,
            });
            patch.PlantAt("range", Vector3.Zero);

            // The pass can be seen across the valley, outside the seven detailed
            // sections. A recessed road bed and skirts join the banks to the valley.
            float BedHeight(float station, float lateral)
            {
                float distance = Abs(lateral);
                var sample = road.At(station);
                // A fixed drop below a high switchback can stop in midair above
                // a lower road. Terminate below the lowest possible valley floor.
                float floor = low.Y - 40 - sample.Center.Y;
                if (distance >= 32) return floor;
                float recess = .64f + .42f * Min(9, Max(0, distance - Half));
                float surface = Rise(station, lateral) - recess;
                var right = Vector3.Normalize(Vector3.Cross(sample.Forward, Vector3.UnitY));
                var point = sample.Center + lateral * right;
                float valley = terrain.Height(point.X, point.Z) - sample.Center.Y - 2;
                float slope = Clamp01((distance - 10) / 20);
                float bank = float.Lerp(surface, Min(surface, valley), slope);
                float end = Max(-station, station - road.Length);
                return float.Lerp(bank, floor, Clamp01((end - 28) / 20));
            }
            Vector4 BedColor(float station, float lateral)
            {
                if (Abs(lateral) <= Half)
                {
                    if (Kind(station) == SurfaceKind.Asphalt) return new(.11f, .11f, .13f, 1);
                    return new(.36f, .28f, .16f, 1);
                }
                float variation = .09f + .12f * Noise(station / 14, lateral / 6);
                return new(new Vector3(route.GrassColor) * variation, 1);
            }
            float[] bed = [-32, -31, -24, -16, -11, -8, -6, -Half, 0, Half, 6, 8, 11, 16, 24, 31, 32];
            var distant = new RoadCorridor3D(road, bed, BedHeight);
            var mesh = distant.Mesh("valley", -48, 120 + (int)Ceiling(road.Length), 16, BedColor);
            patch.Register("valley", mesh, new ModelMaterial("valley") { Metallic = 0, Roughness = 1 });
            patch.PlantAt("valley", Vector3.Zero);

            static int MaxCells(float span) => Math.Max(256, (int)Ceiling((span + 1240) / step));

            float Noise(float x, float z)
            {
                int i = (int)Floor(x);
                int j = (int)Floor(z);
                float u = x - i;
                float v = z - j;
                float Corner(int a, int b) => noise[(a & 255) + ((b & 255) << 8)];
                return float.Lerp(float.Lerp(Corner(i, j), Corner(i + 1, j), u),
                    float.Lerp(Corner(i, j + 1), Corner(i + 1, j + 1), u), v);
            }

            TerrainSample3D Sample(float x, float z)
            {
                float nearest = float.MaxValue;
                float gradeLimit = float.MaxValue;
                float weightedHeight = 0;
                float weights = 0;
                foreach (var point in samples)
                {
                    float dx = point.X - x;
                    float dz = point.Z - z;
                    float distance = Sqrt(dx * dx + dz * dz);
                    nearest = Min(distance, nearest);
                    float weight = 1 / (distance * distance + 400);
                    weightedHeight += point.Y * weight * weight;
                    weights += weight * weight;
                    gradeLimit = Min(gradeLimit, point.Y + .85f * Max(0, distance - 16));
                }
                float ridges = 0;
                float amplitude = .56f;
                float u = x / 340;
                float v = z / 340;
                for (int i = 0; i < 6; i++)
                {
                    float fold = 1 - Abs(Noise(u, v) * 2 - 1);
                    ridges += amplitude * fold * fold;
                    amplitude *= .5f;
                    (u, v) = (1.7f * u + 1.1f * v, 1.7f * v - 1.1f * u);
                }
                float lift = Clamp01((nearest - 95) / 670);
                float hills = route.RidgeHeight * lift * (.06f + .98f * ridges);
                // Interpolate the road elevations across the valley. The grade
                // limit keeps a high traverse from lifting the floor through a lower one.
                float baseHeight = Min(gradeLimit, weightedHeight / weights);
                float height = baseHeight - 14 + .05f * nearest + hills;
                return new(height, 0, Clamp01(nearest / 870));
            }

            Vector3 Tint(TerrainSample3D sample, Vector3 normal)
            {
                float cliff = Clamp01((.93f - normal.Y) * 2.4f);
                Vector3 foothill = new Vector3(route.GrassColor) * .18f;
                var rock = Vector3.Lerp(foothill, new(.14f, .15f, .17f), cliff);
                float snow = Clamp01((sample.Height - route.SnowLine) / 45 - cliff * 1.65f);
                var color = Vector3.Lerp(rock, new(.9f, .93f, .99f), snow);
                // Neutralize the warm gravel scan on the rock and snow faces.
                Vector3 albedoScale = stone is null ? Vector3.One : new(2.7f, 5.3f, 10.2f);
                return Vector3.Lerp(color, new(.15f, .24f, .39f), sample.Density * .33f) * albedoScale;
            }
        }
    }
}
