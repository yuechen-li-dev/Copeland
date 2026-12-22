using SkiaSharp;

// Poly Haven supplies separate opacity maps alongside the glTF JPEG channels.
internal static class ForestTexturePack
{
    public static void Pack(string source)
    {
        foreach (var asset in new[] { "fern_02", "flower_empodium", "shrub_sorrel_01" })
        {
            string directory = Path.Combine(source, asset);
            string maskPath = Path.Combine(directory, "alpha.png");
            string albedo = Path.Combine(directory, "textures", $"{asset}_diff_1k.jpg");
            using var color = SKBitmap.Decode(albedo);
            using var mask = SKBitmap.Decode(maskPath);
            if (color.Width != mask.Width || color.Height != mask.Height)
            {
                throw new InvalidDataException($"Opacity dimensions differ for {albedo}.");
            }
            using var packed = new SKBitmap(color.Width, color.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
            var pixels = color.Pixels;
            var coverage = mask.Pixels;
            for (int index = 0; index < pixels.Length; index++)
            {
                pixels[index] = pixels[index].WithAlpha(coverage[index].Red);
            }
            packed.Pixels = pixels;
            using var bytes = packed.Encode(SKEncodedImageFormat.Png, 100);
            using var output = File.Create(Path.Combine(directory, "rgba.png"));
            bytes.SaveTo(output);
        }
    }
}
