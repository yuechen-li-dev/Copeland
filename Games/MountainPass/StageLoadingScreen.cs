using System.Diagnostics;
using System.Runtime.InteropServices;
using Silk.NET.Windowing;
using SkiaSharp;

// Paint the game window while the Vulkan presenter itself is still being built.
// The first swapchain present takes ownership of the client area for the race.
internal sealed class StageLoadingScreen : IDisposable
{
    private readonly IWindow window;
    private readonly string route;
    private readonly SKBitmap card = new(1280, 720, SKColorType.Bgra8888, SKAlphaType.Opaque);
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private long lastPaint = -100;
    private string phase = "";
    private int shaders;
    private bool painted;
    public sealed class ClosedException : OperationCanceledException { }

    public StageLoadingScreen(IWindow window, string route)
    {
        this.window = window;
        this.route = route;
        Show("Building the stage");
    }

    public void Shader(string name)
    {
        shaders++;
        string shader = name.Replace(".v.ts", "", StringComparison.Ordinal);
        Show($"Preparing shaders   /   {shaders:D2}   {shader}", shaderStep: true);
    }

    public void Show(string message) => Show(message, shaderStep: false);

    private void Show(string message, bool shaderStep)
    {
        if (phase != message)
        {
            phase = message;
            window.Title = $"Aurelian | {route}   /   {phase}";
            if (!shaderStep)
            {
                Console.WriteLine($"Loading {clock.Elapsed.TotalSeconds:F2}s   {phase}");
                lastPaint = -100;
            }
        }
        Paint();
        if (window.IsClosing) throw new ClosedException();
    }

    public void Save(string directory)
    {
        if (!painted) return;
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, "loading.png"));
        card.Encode(file, SKEncodedImageFormat.Png, 100);
    }

    private void Paint()
    {
        window.DoEvents();
        if (window.IsClosing || clock.ElapsedMilliseconds - lastPaint < 80) return;
        lastPaint = clock.ElapsedMilliseconds;
        // Other platforms still get phase updates in the title and console.
        if (!OperatingSystem.IsWindows() || window.Native?.Win32 is not { } native) return;
        var size = window.FramebufferSize;
        if (size.X <= 0 || size.Y <= 0) return;
        Draw();
        var info = new BitmapHeader { Size = 40, Width = card.Width, Height = -card.Height, Planes = 1, Bits = 32 };
        nint dc = GetDC(native.Hwnd);
        if (dc == 0) return;
        try
        {
            const uint sourceCopy = 0xCC0020;
            int lines = StretchDIBits(dc, 0, 0, size.X, size.Y, 0, 0, card.Width, card.Height,
                card.GetPixels(), ref info, 0, sourceCopy);
            painted = lines > 0;
        }
        finally
        {
            ReleaseDC(native.Hwnd, dc);
        }
    }

    private void Draw()
    {
        using var canvas = new SKCanvas(card);
        using var brush = new SKPaint { IsAntialias = true };
        var gold = new SKColor(255, 185, 74);
        var paper = new SKColor(255, 249, 232);
        canvas.Clear(new SKColor(34, 75, 83));
        brush.Color = gold;
        canvas.DrawCircle(968, 252, 99, brush);
        // Layer the ridgelines from the sunlit pass down to the tree line.
        void Ridge(SKColor color, float[] heights)
        {
            brush.Color = color;
            using var path = new SKPath();
            path.MoveTo(0, 720);
            for (int i = 0; i < heights.Length; i++)
                path.LineTo(i * 1280f / (heights.Length - 1), heights[i]);
            path.LineTo(1280, 720);
            path.Close();
            canvas.DrawPath(path, brush);
        }
        Ridge(new(92, 143, 140), [378, 332, 361, 323, 397, 350, 374, 263, 281, 189, 242, 310, 275, 307, 244, 291, 216]);
        Ridge(new(29, 63, 70), [320, 347, 401, 379, 351, 416, 443, 409, 383, 333, 308, 343, 392, 354, 324, 266, 280]);
        Ridge(new(12, 31, 37), [382, 404, 422, 454, 478, 492, 512, 502, 473, 464, 448, 404, 397, 364, 342, 368, 340]);
        using var heavy = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        using var regular = SKTypeface.FromFamilyName("Segoe UI");
        brush.Typeface = heavy;
        brush.TextSize = 21;
        brush.Color = gold;
        canvas.DrawText("AURELIAN   /   MOUNTAIN PASS", 84, 123, brush);
        brush.TextSize = 84;
        brush.Color = paper;
        canvas.DrawText(route, 78, 220, brush);
        brush.Typeface = regular;
        brush.TextSize = 23;
        canvas.DrawText(phase, 84, 603, brush);
        brush.TextAlign = SKTextAlign.Right;
        canvas.DrawText($"{clock.Elapsed.TotalSeconds:F1} s", 1196, 603, brush);
        brush.Color = new SKColor(56, 82, 85);
        canvas.DrawRect(84, 629, 1112, 4, brush);
        brush.Color = gold;
        float phaseX = (float)(clock.Elapsed.TotalSeconds % 2.4 / 2.4);
        canvas.DrawRect(84 + 980 * (1 - MathF.Abs(phaseX * 2 - 1)), 629, 132, 4, brush);
    }

    public void Dispose() => card.Dispose();

    [StructLayout(LayoutKind.Sequential, Size = 40)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort Bits;
    }

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32.dll")]
    private static extern int StretchDIBits(nint dc, int x, int y, int width, int height, int sx, int sy,
        int sw, int sh, nint pixels, ref BitmapHeader header, uint usage, uint operation);
}
