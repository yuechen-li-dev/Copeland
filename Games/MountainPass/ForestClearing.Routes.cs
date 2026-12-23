using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Aurelian.Games;

internal static partial class ForestClearing
{
    internal sealed record RoutePack(
        string Name, int Number, string Road, string Surfaces, string? Next,
        int Seed, string[] Trees, float Density, float[][] Clearings, float RockScale,
        float RidgeHeight, float SnowLine, float[] Sun, float[] SunColor, float[] Sky,
        float[] LeafColor, float[] GrassColor, float Mist, float Wind, string? TreeCatalog = null)
    {
        public static RoutePack Load(string file)
        {
            var options = new JsonSerializerOptions
            {
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                RespectRequiredConstructorParameters = true,
                RespectNullableAnnotations = true,
            };
            var pack = JsonSerializer.Deserialize<RoutePack>(File.ReadAllText(file), options)
                ?? throw new InvalidDataException($"Missing route in {file}.");
            if (string.IsNullOrWhiteSpace(pack.Name) || pack.Name.Length > 26 || pack.Name.Any(c => c < ' ' || c > '~')
                || pack.Number is < 1 or > 99)
                throw new InvalidDataException("Use a printable ASCII name up to 26 characters and a stage number from 1 to 99.");
            if (pack.Trees.Length == 0 || pack.Trees.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("A route needs at least one tree asset ID.");
            if (pack.TreeCatalog is null && pack.Trees.Any(t => t is not ("pine" or "cedar" or "fir_far" or "maple" or "fir")))
                throw new InvalidDataException("Choose at least one tree from pine, cedar, fir_far, maple and fir.");
            if (pack.Density is < 0 or > 1 || pack.RockScale is < 0 or > 5 || pack.RidgeHeight is < 0 or > 700
                || pack.Wind is < 0 or > 3 || pack.Mist is < 0 or > .03f)
                throw new InvalidDataException("Invalid tree density, rock scale, ridge height, wind or mist.");
            foreach (var range in pack.Clearings)
            {
                if (range is not { Length: 2 } || range[0] < 0 || range[1] <= range[0])
                    throw new InvalidDataException("A clearing needs a start and a later end in metres.");
            }
            if (pack.Sun.Length != 3 || pack.Sun[1] <= 0 || !float.IsFinite(new Vector3(pack.Sun).LengthSquared()))
                throw new InvalidDataException("Use a 3D sun direction above the horizon.");
            foreach (var color in new[] { pack.Sky, pack.SunColor, pack.LeafColor, pack.GrassColor })
            {
                if (color.Length != 3 || color.Any(x => !float.IsFinite(x) || x < 0 || x > 5))
                    throw new InvalidDataException("Use three nonnegative color factors up to five.");
            }
            string folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
            string Relative(string path)
            {
                if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path))
                    throw new InvalidDataException("Use file paths relative to the route definition.");
                return Path.GetFullPath(path, folder);
            }
            return pack with
            {
                Road = Relative(pack.Road),
                Surfaces = Relative(pack.Surfaces),
                Next = pack.Next is null ? null : Relative(pack.Next),
                TreeCatalog = pack.TreeCatalog is null ? null : Relative(pack.TreeCatalog),
            };
        }

        public float Opening(float station)
        {
            float strength = 0;
            foreach (var range in Clearings)
            {
                float distance = Math.Min(station - range[0], range[1] - station);
                strength = Math.Max(strength, Clamp01((distance + 42) / 42));
            }
            return strength;
        }

        public void Light(NativeGameGraphics graphics)
        {
            graphics.Clear = new(Sky[0], Sky[1], Sky[2], 1);
            var settings = graphics.Settings;
            graphics.Settings = settings with
            {
                SunDirection = Vector3.Normalize(new Vector3(Sun)),
                SunColor = new Vector3(SunColor),
                Fog = settings.Fog with { Density = Mist, HeightFalloff = .0004f, MaximumDistance = 160 },
                Volumetrics = settings.Volumetrics with { MaximumDistance = 160 },
            };
        }
    }

    public static void Start(string directory, string output, string[] args, string file)
    {
        var pack = RoutePack.Load(file);
        Run(directory, output, args, "", pack.Road, pack.Surfaces, pack);
    }

    // Keep one window and swapchain when changing routes. Dispose the old physics
    // world before assembling the next one. Drive data and timers never cross stages.
    private sealed class DriveSession(string directory, bool wind, Pilot driver, bool race) : IDisposable
    {
        private ForestDrive? current;

        public ForestDrive Open(string terrain, string road, bool stage, string? surfaces, RoutePack? pack,
            Action<string>? progress = null)
        {
            current?.Dispose();
            current = new ForestDrive(directory, terrain, road, wind, stage, surfaces, pack, race, progress) { Driver = driver };
            return current;
        }

        public void Dispose() => current?.Dispose();
    }
}
