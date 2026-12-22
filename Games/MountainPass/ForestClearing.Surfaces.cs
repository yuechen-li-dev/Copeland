using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aurelian.NativeComposition;
using Aurelian.Physics3D;
using Aurelian.Rendering.Contracts.Models;
using static System.MathF;

internal static partial class ForestClearing
{
    private enum SurfaceKind { Asphalt, Gravel, Grass, Dirt }

    private sealed partial class StageForest
    {
        private readonly record struct SurfaceRun(
            [property: JsonRequired] int Start,
            [property: JsonRequired] SurfaceKind Surface);
        private readonly SurfaceRun[] runs;
        public bool Mixed => runs.Length != 0;

        private static SurfaceRun[] LoadRuns(string? file, float length)
        {
            if (file is null) return [];
            var options = new JsonSerializerOptions
            {
                Converters = { new JsonStringEnumConverter<SurfaceKind>(allowIntegerValues: false) },
            };
            var route = JsonSerializer.Deserialize<SurfaceRun[]>(File.ReadAllText(file), options);
            if (route is not { Length: > 0 } || route[0].Start != 0)
                throw new InvalidDataException("Surface runs must start at zero.");
            int last = -1;
            foreach (var run in route)
            {
                if (run.Start <= last || run.Start >= length || run.Start % SectionLength != 0)
                    throw new InvalidDataException($"Use increasing surface stations on {SectionLength} m section boundaries.");
                last = run.Start;
            }
            return route;
        }

        private int IndexAt(float station)
        {
            int index = runs.Length - 1;
            while (index > 0 && runs[index].Start > station) index--;
            return index;
        }

        public SurfaceKind Kind(float station) => Mixed ? runs[IndexAt(station)].Surface : SurfaceKind.Gravel;

        public (SurfaceKind Kind, int Station)? Next(float station)
        {
            int next = IndexAt(station) + 1;
            if (next >= runs.Length) return null;
            return (runs[next].Surface, runs[next].Start);
        }

        private Dictionary<SurfaceKind, ModelMaterial> LoadSurfaces(string directory)
        {
            if (!Mixed) return new() { [SurfaceKind.Gravel] = Ground(directory, gravel: true) };
            var verge = GroundLayer(directory, "grass_");
            var soil = GroundLayer(directory, "");
            var result = new Dictionary<SurfaceKind, ModelMaterial>();
            foreach (var kind in runs.Select(run => run.Surface).Distinct())
            {
                var baseLayer = kind switch
                {
                    SurfaceKind.Asphalt => GroundLayer(directory, "asphalt_"),
                    SurfaceKind.Gravel => GroundLayer(directory, "gravel_"),
                    _ => soil,
                };
                result.Add(kind, TerrainMaterial3D.Blend($"road.{kind}", baseLayer, verge) with
                {
                    NormalScale = kind == SurfaceKind.Asphalt ? .46f : .74f,
                });
            }
            return result;
        }

        private float Edge(SurfaceKind kind, float station, float distance)
        {
            float wobble = kind == SurfaceKind.Asphalt ? .025f : .14f;
            float width = kind == SurfaceKind.Asphalt ? .32f : 1;
            return (distance - Half + wobble * Sin(1.3f * station + distance)) / width;
        }

        public SurfaceKind SurfaceAt(RoadSample3D sample, Vector3 point)
        {
            var kind = Kind(sample.Station);
            return VergeBlend(kind, sample, point) >= .5f ? SurfaceKind.Grass : kind;
        }

        private float VergeBlend(SurfaceKind kind, RoadSample3D sample, Vector3 point)
        {
            // Past the timing lines the staging and runout strips follow the end tangents.
            float distance = sample.Distance;
            if (sample.Station <= 0 || sample.Station >= road.Length)
            {
                var right = Vector3.Normalize(Vector3.Cross(sample.Forward, Vector3.UnitY));
                distance = Abs(Vector3.Dot(point - sample.Center, right));
            }
            return Edge(kind, sample.Station, distance);
        }

        public TireSurface3D Contact(Vector3 point)
        {
            var sample = road.Nearest(point.X, point.Z);
            var kind = Kind(sample.Station);
            return TireSurface3D.Blend(Surface(kind), TireSurface3D.Grass, VergeBlend(kind, sample, point));
        }

        public static TireSurface3D Surface(SurfaceKind kind)
        {
            return kind switch
            {
                SurfaceKind.Asphalt => TireSurface3D.Asphalt,
                SurfaceKind.Gravel => TireSurface3D.Gravel,
                SurfaceKind.Dirt => TireSurface3D.Dirt,
                _ => TireSurface3D.Grass,
            };
        }

        private float Ruts(float station, float offset)
        {
            if (!Mixed) return 0;
            int index = IndexAt(station);
            float strength = runs[index].Surface switch
            {
                SurfaceKind.Dirt => 1,
                SurfaceKind.Grass => .43f,
                SurfaceKind.Gravel => .09f,
                _ => 0,
            };
            // Taper before material cuts so adjacent mesh rows and their normals agree.
            float end = index + 1 == runs.Length ? road.Length : runs[index + 1].Start;
            float fade = Clamp01(Min(station - runs[index].Start, end - station) / 8);
            float wave = .064f * Sin(.47f * station + .36f * offset)
                + .026f * Sin(.81f * station - .85f * offset);
            float track = (Abs(offset) - .82f) / .38f;
            float groove = .042f * Exp(-track * track);
            return strength * fade * Clamp01(Half + 1 - Abs(offset)) * (wave - groove);
        }

        private Vector4 RoadColor(SurfaceKind kind, float station, float offset, float blend, float wear)
        {
            Vector3 verge = new(.66f, .79f, .51f);
            if (pack is not null) verge = new Vector3(pack.GrassColor);
            Vector3 tint;
            switch (kind)
            {
                case SurfaceKind.Asphalt:
                    tint = new Vector3(.52f, .55f, .6f) * (.65f + .35f * wear);
                    break;
                case SurfaceKind.Grass:
                    float cover = .87f + .1f * Sin(.73f * station + offset * 2) - 2.5f * (1 - wear);
                    blend = Max(blend, Clamp01(cover));
                    tint = new(.77f, .58f, .4f);
                    break;
                case SurfaceKind.Dirt:
                    tint = new Vector3(.92f, .61f, .36f) * wear;
                    break;
                default:
                    tint = new Vector3(.69f, .66f, .6f) * wear;
                    break;
            }
            return new(Vector3.Lerp(tint, verge, blend), blend);
        }
    }
}
