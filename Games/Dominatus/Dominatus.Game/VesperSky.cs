using System.Numerics;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Rendering.Contracts.Models;
using static System.MathF;

namespace Dominatus.Game;

// A distant, unlit backdrop. Generate the nebula and gas giant once, without
// including sky detail in any tactical projection or picking query.
internal sealed class VesperSky
{
    private const int Width = 2048;
    private const int Height = 1280;
    private readonly ModelMaterial material = CreateMaterial();

    private static ModelMaterial CreateMaterial()
    {
        var pixels = new byte[Width * Height * 4];
        Parallel.For(0, Height, y =>
        {
            for (int x = 0; x < Width; x++)
            {
                Vector3 color = Sample(x, y);
                int index = (y * Width + x) * 4;
                pixels[index] = Channel(color.X);
                pixels[index + 1] = Channel(color.Y);
                pixels[index + 2] = Channel(color.Z);
                pixels[index + 3] = 255;
            }
        });
        var stars = new Random(783);
        for (int i = 0; i < 5400; i++)
        {
            int x = stars.Next(4, Width - 4);
            int y = stars.Next(4, Height - 4);
            if (Planet(x, y).LengthSquared() < 1) continue;
            float strength = .14f + Pow(stars.NextSingle(), 7) * 1.2f;
            int radius = strength > .9f ? 3 : 1;
            for (int u = -radius; u <= radius; u++)
            for (int v = -radius; v <= radius; v++)
            {
                float light = strength / (1 + (u * u + v * v) * 2);
                int index = ((y + v) * Width + x + u) * 4;
                for (int c = 0; c < 3; c++)
                    pixels[index + c] = Channel(pixels[index + c] / 255f + light * (.8f + c * .1f));
            }
        }
        var texture = new ModelTexture("vesper", Width, Height, [.. pixels]);
        return new ModelMaterial("vesper")
        {
            Unlit = true, DoubleSided = true, Metallic = 0,
            BaseColorTexture = new(texture, new ModelSampler(WrapU: TextureWrap.Clamp, WrapV: TextureWrap.Clamp))
        };
    }

    private static byte Channel(float intensity) => (byte)Math.Clamp(intensity * 255, 0, 255);
    private static Vector2 Planet(int x, int y) => new((x - 326) / 753f, (y + 399) / 753f);

    private static float Hash(int x, int y)
    {
        uint n = unchecked((uint)x * 1597334677u + (uint)y * 3812015801u);
        n = (n ^ (n >> 16)) * 2246822519u;
        return (n ^ (n >> 13)) / (float)uint.MaxValue;
    }

    private static float Noise(float x, float y)
    {
        int i = (int)Floor(x);
        int j = (int)Floor(y);
        float u = x - i;
        float v = y - j;
        u *= u * (3 - 2 * u);
        v *= v * (3 - 2 * v);
        return float.Lerp(float.Lerp(Hash(i, j), Hash(i + 1, j), u),
            float.Lerp(Hash(i, j + 1), Hash(i + 1, j + 1), u), v);
    }

    private static Vector3 Sample(int x, int y)
    {
        float cloud = 0;
        float scale = 360;
        float opacity = .5f;
        for (int octave = 0; octave < 8; octave++)
        {
            cloud += opacity * Noise(x / scale, y / scale);
            scale *= .48f;
            opacity *= .58f;
        }
        float band = (y + .46f * x - 1360) / 285 + 3.2f * (cloud - .5f);
        float mist = Exp(-band * band) * cloud * cloud;
        var sky = new Vector3(.026f, .043f, .087f) + new Vector3(.043f, .067f, .1f) * cloud;
        sky += Vector3.Lerp(new(.06f, .29f, .38f), new(.32f, .12f, .38f), x / (float)Width) * mist;
        var p = Planet(x, y);
        float r = p.Length();
        var air = new Vector3(.25f, .65f, 1);
        if (r < 1)
        {
            float z = Sqrt(1 - r * r);
            float light = Max(0, p.X * .92f + p.Y * .36f - z * .6f);
            float lat = p.Y + p.X * .32f + z * .23f + .018f * cloud;
            float storm = Noise(lat * 87, cloud * 4) + .5f * Noise(lat * 350, cloud * 6);
            sky = new Vector3(.03f, .047f, .085f) + new Vector3(.24f, .44f, .68f) * light * (.5f + .48f * storm);
        }
        float rim = Exp(-Abs(r - 1) * 48) * .34f + Exp(-Abs(r - 1) * 320) * .66f;
        sky += air * rim * (.26f + Max(p.X + .45f, 0));
        return sky + new Vector3(.018f * (Hash(x, y) - .5f));
    }

    public NativeModel3DBatch Draw(TacticalCamera camera, float aspect)
    {
        var right = Vector3.Normalize(Vector3.Cross(camera.Direction, Vector3.UnitY));
        var up = Vector3.Cross(right, camera.Direction);
        float distance = camera.Bounds == Battle.Strait ? 350 : 1450;
        var center = camera.Eye + camera.Direction * distance;
        float halfHeight = distance * Tan(PI / 6);
        NativeModel3DVertex Corner(float x, float y)
        {
            var p = center + halfHeight * (x * aspect * right - y * up);
            return new(p, -camera.Direction, Vector4.One, new((x + 1) / 2, (y + 1) / 2), new(right, 1));
        }
        var a = Corner(-1, -1);
        var b = Corner(1, -1);
        var c = Corner(1, 1);
        var d = Corner(-1, 1);
        return new NativeModel3DBatch([a, c, b, a, d, c], material);
    }
}
