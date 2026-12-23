using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Aurelian.Games;
using Aurelian.Graphics.Vulkan.Native3D;
using Aurelian.Rendering.Contracts.Models;
using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.Windowing;

internal static partial class ForestClearing
{
    private sealed record View(string Name, Vector3 Eye, Vector3 Target, float Fov);
    private static readonly View[] Views =
    [
        new("clearing", new(.16f, 1.36f, 6.65f), new(0, 1.61f, -2), .912f),
        new("floor", new(-.38f, .86f, 2.75f), new(-2.3f, .85f, -.24f), .85f),
        new("canopy", new(.31f, 1.63f, 3.4f), new(-3.66f, 7.55f, -3.2f), 1.07f),
    ];
    private static readonly Vector3[] SunAngles =
    [
        new(.68f, .69f, -1), new(.62f, .86f, -1), new(.45f, 1.2f, -1), new(.62f, 1.7f, -1),
        new(.83f, .91f, -1), new(.94f, .6f, -1), new(1.2f, .86f, -1), new(.21f, .81f, -1),
    ];
    private const int DefaultAngle = 2;

    private const float LodBudget = 5.5f;
    private static FoliageWind3D Breeze(float time) => new(new(.78f, -.34f), time);

    public static void Run(string directory, string output, string[] args, string recipe, string road, string? surfaces)
        => Run(directory, output, args, recipe, road, surfaces, null);

    private static void Run(string directory, string output, string[] args, string recipe, string road,
        string? surfaces, RoutePack? pack)
    {
        bool play = args.Contains("--play");
        bool pacingStudy = args.Contains("--pacing-study");
        bool visibilityStudy = args.Contains("--switch-visibility");
        bool race = args.Contains("--race");
        var prediction = PredictionOptions.Parse(args);
        if (visibilityStudy && (!pacingStudy || play))
            throw new ArgumentException("Use --switch-visibility with --capture --pacing-study.");
        bool study = args.Contains("--stream-study");
        bool visible = play || visibilityStudy || (pacingStudy || study) && args.Contains("--visible");
        bool pace = pack != null && visible && (play || study) && !args.Contains("--unpaced");
        bool sync = visible && !args.Contains("--no-vsync");
        if (pacingStudy && (play != race || pack is null || args.Any(option => option is "--camera-study"
            or "--physics-only" or "--stream-study" or "--playtest" or "--sequence" or "--tour" or "--highlights")))
            throw new ArgumentException("Use --capture --pacing-study or --race --pacing-study on one route.");
        bool control = args.Contains("--control");
        bool cutouts = !control && !args.Contains("--no-cutout-shadows");
        bool stage = args.Contains("--stage");
        bool driving = stage || args.Contains("--drive");
        if (driving && (args.Contains("--stability") || args.Contains("--sun-study")
            || args.Contains("--terrain-study") || args.Contains("--wind-study")))
        {
            throw new ArgumentException("Run the clearing studies separately from --drive.");
        }
        if (surfaces is not null && !stage) throw new ArgumentException("--mixed requires --stage.");
        int option = Array.IndexOf(args, "--playtest");
        var driver = Pilot.Auto;
        if (option >= 0)
        {
            if (play || pack is null || option + 1 >= args.Length)
                throw new ArgumentException("Use --capture --playtest with a Mountain Pass pilot.");
            driver = args[option + 1] switch
            {
                "keyboard" => Pilot.Keyboard,
                "gamepad" => Pilot.Gamepad,
                "variable" => Pilot.Variable,
                "piper" => Pilot.Piper,
                "piper-pad" => Pilot.PiperPad,
                _ => throw new ArgumentException("Expected keyboard, variable, gamepad, piper or piper-pad."),
            };
        }
        bool cameraStudy = args.Contains("--camera-study");
        if (cameraStudy && (play || pack is null || race || option >= 0 || args.Contains("--sequence")
            || args.Contains("--tour") || args.Contains("--stream-study") || args.Contains("--physics-only")
            || args.Contains("--highlights") || args.Contains("--full-detail")))
            throw new ArgumentException("Use --capture --camera-study on a single Mountain Pass stage.");
        bool contactCheck = args.Contains("--contact-check");
        if (race && (pack is null || !stage || option >= 0 || args.Contains("--tour") ||
            args.Contains("--stream-study") || args.Contains("--highlights")))
            throw new ArgumentException("Use --race with one Mountain Pass route.");
        if (contactCheck && (!race || play))
            throw new ArgumentException("Use --contact-check only with --race --capture or --physics-only.");
        var loadClock = Stopwatch.StartNew();
        var options = WindowOptions.DefaultVulkan;
        bool sweep = args.Contains("--sun-study");
        options.Size = sweep ? new Vector2D<int>(640, 360) : new Vector2D<int>(1920, 1080);
        options.Title = pack is null ? "Aurelian | Forest clearing" : "Aurelian | Mountain Pass";
        options.IsVisible = visible;
        options.VSync = sync;
        using var window = driving && args.Contains("--physics-only") ? null : Window.Create(options);
        window?.Initialize();
        using var loading = play && pack != null && window != null
            ? new StageLoadingScreen(window, pack.Name)
            : null;
        using var session = new DriveSession(directory, cutouts, driver, race);
        Action<string>? progress = loading == null ? null : loading.Show;
        var drive = driving ? session.Open(recipe, road, stage, surfaces, pack, progress) : null;
        if (prediction != null) drive!.EnablePrediction(prediction);
        bool tour = args.Contains("--tour");
        bool highlights = args.Contains("--highlights");
        if (tour && (pack?.Next is null || play))
            throw new ArgumentException("Use --capture --tour with two linked stages.");
        if (highlights && (pack is null || play || args.Contains("--physics-only") || args.Contains("--sequence")))
            throw new ArgumentException("Use --capture --highlights on a Mountain Pass stage.");
        if (window == null)
        {
            ArgumentNullException.ThrowIfNull(drive);
            if (race)
            {
                if (prediction != null) drive.CheckPrediction(output);
                else drive.CheckDuel(output, contactCheck);
                return;
            }
            drive.VerifyLap(tour ? Path.Combine(output, "stage-1") : output);
            if (tour)
            {
                var second = RoutePack.Load(pack!.Next!);
                session.Open("", second.Road, true, second.Surfaces, second).VerifyLap(Path.Combine(output, "stage-2"));
            }
            return;
        }
        var editor = driving ? null : new Editor(directory, recipe, cutouts);
        var scene = drive?.Scene ?? editor!.Scene;
        Console.WriteLine($"Prepared {scene.Instances.Count} instances.");
        Console.WriteLine($"Stage and window {loadClock.Elapsed.TotalSeconds:F2}s");
        loading?.Show("Starting Vulkan");
        var shaders = pack != null && !args.Contains("--no-shader-cache")
            ? GameAssets.WithShaderCache(Path.Combine("artifacts", "local", "forest", "shader-cache"))
            : new GameAssets();
        if (loading != null) shaders.ShaderProgress = loading.Shader;
        bool validate = pack is null || (!play && !study && !pacingStudy) || args.Contains("--validate");
        Console.WriteLine($"Vulkan validation requested = {validate}");
        using var graphics = new NativeGameGraphics(window, options.Title, visible, shaders, vSync: sync,
            enableCutoutShadows: cutouts, enableValidation: validate);
        using var validation = validate ? new RenderingR0Validation(graphics.Plant) : null;
        Console.WriteLine($"Renderer {loadClock.Elapsed.TotalSeconds:F2}s");
        graphics.EnableAdaptiveVisibility = false;
        graphics.Renderer.VisibilityMode = ClusterVisibilityMode.ClusterAndCone;
        graphics.Renderer.LodPixelError = args.Contains("--full-detail") ? 0 : LodBudget;
        bool wind = cutouts && !args.Contains("--calm") && !args.Contains("--stability");
        if (wind) graphics.Renderer.Wind = Breeze(0);
        graphics.Clear = new(.39f, .61f, .93f, 1);
        if (!control)
        {
            var sky = new EnvironmentRadiance3D(1, 2, [.27f, .355f, .48f, 1, .074f, .081f, .049f, 1]);
            graphics.Environment = VulkanEnvironmentCompiler.Compile(graphics.Plant,
                shaders.Shader("EnvironmentCompile3D.v.ts"), sky);
        }
        graphics.Settings = control ? Graphics3DSettings.Default : Morning();
        if (stage && !control)
        {
            graphics.Settings = graphics.Settings with
            {
                Fog = graphics.Settings.Fog with { Density = .011f, HeightFalloff = .0015f },
                SunColor = new(1, .856f, .62f),
            };
        }
        if (!control && !args.Contains("--standard-taa"))
        {
            graphics.Settings = graphics.Settings with { StabilizeStaticCoverage = true, TemporalHistoryWeight = .95f };
        }
        if (drive is not null)
        {
            shaders.ShaderProgress = null;
            loading?.Show("Preparing cars and audio");
            using var outputDevice = play && pack is not null && !args.Contains("--mute")
                ? GameApp.CreateAudioBackend(new GameLaunchOptions()) : null;
            if (outputDevice is not null) Console.WriteLine($"Audio output = {outputDevice.Name}");
            bool muted = args.Contains("--mute");
            Console.WriteLine($"Assets {loadClock.Elapsed.TotalSeconds:F2}s, {shaders.ShaderCacheHits} shaders reused, {shaders.ShaderCompilations} compiled");
            int visit = 0;
            var startup = loading;
            while (true)
            {
                pack?.Light(graphics);
                string folder = tour ? Path.Combine(output, $"stage-{++visit}") : output;
                var sound = pack is null ? null : new RallySound(outputDevice) { Muted = muted };
                drive.Run(window, graphics, folder, play, wind, args.Contains("--sequence") || highlights,
                    study, highlights, sound, contactCheck, cameraStudy, new(pace, pacingStudy, visibilityStudy), startup);
                startup = null;
                muted = sound?.Muted ?? muted;
                if (pack?.Next is null || !(drive.ChangeRoute || tour && visit < 2)) break;
                graphics.Renderer.WaitForPendingFrames();
                graphics.Renderer.ResetTemporalHistory();
                pack = RoutePack.Load(pack.Next);
                drive = session.Open("", pack.Road, true, pack.Surfaces, pack);
                if (prediction != null) drive.EnablePrediction(prediction);
            }
        }
        else if (args.Contains("--stability"))
        {
            CheckStability(window, graphics, scene, output, args.Contains("--save-crops"));
        }
        else if (sweep)
        {
            for (int i = 0; i < SunAngles.Length; i++)
            {
                graphics.Settings = graphics.Settings with { SunDirection = Vector3.Normalize(SunAngles[i]) };
                Capture(window, graphics, scene, Path.Combine(output, $"sun-{i}"), true, control, cutouts);
            }
        }
        else if (args.Contains("--terrain-study"))
        {
            CheckEditor(window, graphics, editor!, output);
        }
        else if (args.Contains("--wind-study"))
        {
            WindStudy(window, graphics, scene, output, args.Contains("--sequence"));
        }
        else if (play)
        {
            Walk(window, graphics, editor!, output, wind, cutouts);
        }
        else
        {
            Capture(window, graphics, scene, output, args.Contains("--quick"), control, cutouts);
        }
        graphics.Renderer.WaitForPendingFrames();
        validation?.RequireClean();
        Console.WriteLine("AURELIAN_FOREST_PASSED");
    }

    private static Graphics3DSettings Morning() => Graphics3DSettings.Default with
    {
        SunDirection = Vector3.Normalize(SunAngles[DefaultAngle]),
        SunColor = new(1, .81f, .52f),
        SunIntensity = 8.4f,
        GroundAmbient = new(.13f, .12f, .077f),
        SkyAmbient = new(.32f, .39f, .48f),
        Exposure = 1.1f,
        ShadowDistance = 53,
        ShadowWorldBias = .008f,
        AmbientOcclusionStrength = 1.04f,
        AmbientOcclusionRadius = .78f,
        ToneMapColorRetention = .52f,
        ToneMapGamutCompression = true,
        BloomIntensity = .09f,
        Fog = new() { Density = .017f, HeightFalloff = .062f, StartDistance = 1.6f, MaximumDistance = 55 },
        Volumetrics = new()
        {
            Enabled = true, PixelSize = 6, DepthSlices = 56, MaximumDistance = 55,
            Anisotropy = .45f, AmbientRadiance = new(.068f, .121f, .173f),
        },
    };

    private static Matrix4x4 Camera(NativeGameGraphics graphics, View view, float far = 92)
    {
        // Deferred lighting reconstructs the receiver from depth. A 6.5 cm near plane
        // on the 3.2 km projection loses more precision than the shadow bias allows.
        float near = .065f;
        if (far > 100)
            near = view.Name == "hood" ? .35f : .75f;
        var projection = Matrix4x4.CreatePerspectiveFieldOfView(view.Fov,
            (float)graphics.Width / graphics.Height, near, far);
        projection.M22 *= -1;
        return Matrix4x4.CreateLookAt(view.Eye, view.Target, Vector3.UnitY) * projection;
    }

    private static void Walk(IWindow window, NativeGameGraphics graphics, Editor editor,
        string output, bool wind, bool cutouts)
    {
        using var input = window.CreateInput();
        var clock = Stopwatch.StartNew();
        ulong frame = 0;
        var eye = Views[0].Eye;
        var forward = Vector3.Normalize(Views[0].Target - eye);
        float yaw = MathF.Atan2(forward.X, -forward.Z);
        float pitch = MathF.Asin(forward.Y);
        float offset = eye.Y - editor.Field.Height(eye.X, eye.Z);
        float time = 0;
        float budget = graphics.Renderer.LodPixelError;
        int angle = DefaultAngle;
        var original = graphics.Settings;
        window.Title = editor.Title;
        foreach (var mouse in input.Mice)
        {
            mouse.Scroll += (_, wheel) =>
            {
                editor.Radius = Math.Clamp(editor.Radius + wheel.Y * .2f, .4f, 6);
                window.Title = editor.Title;
            };
            mouse.MouseDown += (source, button) =>
            {
                if (button != MouseButton.Left || window.Size.X <= 0 || window.Size.Y <= 0) return;
                var cursor = source.Position / new Vector2(window.Size.X, window.Size.Y);
                var look = Vector3.Transform(-Vector3.UnitZ, Matrix4x4.CreateFromYawPitchRoll(-yaw, pitch, 0));
                var camera = Camera(graphics, Views[0] with { Eye = eye, Target = eye + look });
                if (editor.Paint(cursor, camera, eye))
                {
                    graphics.Renderer.ResetTemporalHistory();
                    window.Title = editor.Title;
                }
            };
        }
        Console.WriteLine("WASD move, arrows look, L sun, B breeze, F full detail/LOD, R reset, Esc close.");
        foreach (var keyboard in input.Keyboards)
        {
            keyboard.KeyDown += (_, key, _) =>
            {
                if (key is >= Key.Number1 and <= Key.Number7)
                {
                    editor.Tool = (Brush)(key - Key.Number1);
                    window.Title = editor.Title;
                    return;
                }
                if (key == Key.P)
                {
                    string saved = editor.Save(output);
                    Console.WriteLine($"Saved {saved}");
                    window.Title = $"Saved {Path.GetFileName(saved)}  |  {editor.Title}";
                    return;
                }
                if (key == Key.Z)
                {
                    if (!editor.Undo()) return;
                    window.Title = editor.Title;
                }
                else if (key == Key.B && cutouts)
                {
                    wind = !wind;
                }
                else if (key == Key.F)
                {
                    budget = budget > 0 ? 0 : LodBudget;
                }
                else if (key == Key.L)
                {
                    angle = (angle + 1) % SunAngles.Length;
                    graphics.Settings = original with { SunDirection = Vector3.Normalize(SunAngles[angle]) };
                }
                else if (key == Key.R)
                {
                    angle = DefaultAngle;
                    time = 0;
                    graphics.Settings = original;
                    eye = Views[0].Eye;
                    yaw = MathF.Atan2(forward.X, -forward.Z);
                    pitch = MathF.Asin(forward.Y);
                }
                else
                {
                    return;
                }
                graphics.Renderer.ResetTemporalHistory();
            };
        }
        while (!window.IsClosing)
        {
            window.DoEvents();
            if (window.IsClosing) break;
            float dt = Math.Min(.08f, (float)clock.Elapsed.TotalSeconds);
            clock.Restart();
            foreach (var keyboard in input.Keyboards)
            {
                if (keyboard.IsKeyPressed(Key.Escape)) return;
                int Axis(Key positive, Key negative)
                {
                    int value = keyboard.IsKeyPressed(positive) ? 1 : 0;
                    if (keyboard.IsKeyPressed(negative)) value--;
                    return value;
                }
                yaw += Axis(Key.Right, Key.Left) * dt * 1.3f;
                pitch = Math.Clamp(pitch + Axis(Key.Up, Key.Down) * dt, -1.42f, 1.42f);
                var movement = new Vector3(Axis(Key.D, Key.A), 0, Axis(Key.S, Key.W));
                eye += Vector3.Transform(movement, Matrix4x4.CreateRotationY(-yaw)) * (dt * 2.5f);
            }
            eye.X = Math.Clamp(eye.X, -10, 10);
            eye.Z = Math.Clamp(eye.Z, -10, 8);
            eye.Y = editor.Field.Height(eye.X, eye.Z) + offset;
            var direction = Vector3.Transform(-Vector3.UnitZ, Matrix4x4.CreateFromYawPitchRoll(-yaw, pitch, 0));
            var size = window.FramebufferSize;
            if (size.X <= 0 || size.Y <= 0) continue;
            graphics.Resize(size.X, size.Y);
            graphics.Renderer.LodPixelError = budget;
            if (wind) time += dt;
            graphics.Renderer.Wind = wind ? Breeze(time) : default;
            graphics.Render(editor.Scene, Camera(graphics, Views[0] with { Eye = eye, Target = eye + direction }), eye);
            graphics.Present(++frame);
        }
    }

    private static void Capture(IWindow window, NativeGameGraphics graphics, Native3DScene scene,
        string output, bool quick, bool control, bool cutouts)
    {
        Directory.CreateDirectory(output);
        var evidence = new List<object>();
        ulong frame = 0;
        foreach (var view in Views.Take(quick ? 1 : Views.Length))
        {
            graphics.Renderer.ResetTemporalHistory();
            var times = new List<double>();
            int last = quick ? 8 : 36;
            for (int i = 0; i <= last; i++)
            {
                window.DoEvents();
                var result = graphics.Render(scene, Camera(graphics, view), view.Eye, i == last);
                if (!graphics.Present(++frame)) throw new InvalidOperationException("Forest swapchain lost.");
                if (i >= 5 && i < last && result.CompletedGpuFrame is { } gpu)
                {
                    times.Add(gpu.ElapsedMilliseconds);
                }
                if (i != last) continue;
                string file = view.Name + ".png";
                NativeGameGraphics.WritePng(Path.Combine(output, file), graphics.Width, graphics.Height, result.Pixels!);
                times.Sort();
                double? median = times.Count > 0 ? times[times.Count / 2] : null;
                var reads = graphics.Renderer.ReadVisibilityForQualification();
                var levels = reads.SelectMany(read =>
                    read.SelectedLods.Where((_, index) => (read.Ranks[index] & 255) > 0))
                    .GroupBy(level => level).ToDictionary(group => group.Key, group => group.Count());
                long submitted = reads.Sum(read => read.SubmittedTriangles);
                evidence.Add(new { file, result.PixelSha256, result.TriangleCount, GpuMedianMs = median,
                    Samples = times.Count, result.GpuPassTimes, submitted, levels });
                Console.WriteLine($"{file}: {submitted} visible triangles, {median:F2} ms GPU, LODs {JsonSerializer.Serialize(levels)}");
            }
        }
        File.WriteAllText(Path.Combine(output, "evidence.json"), JsonSerializer.Serialize(new
        {
            Device = graphics.Plant.Facts.PhysicalDeviceName,
            graphics.Width, graphics.Height, control, cutouts, scene.Instances.Count,
            graphics.Settings.StabilizeStaticCoverage, graphics.Settings.TemporalHistoryWeight,
            graphics.Renderer.LodPixelError, Wind = graphics.Renderer.Wind.Direction.Length(),
            Sun = new[] { graphics.Settings.SunDirection.X, graphics.Settings.SunDirection.Y, graphics.Settings.SunDirection.Z },
            Masked = scene.Instances.Count(instance => instance.Material.AlphaMask),
            Captures = evidence,
        }, new JsonSerializerOptions { WriteIndented = true }));
    }
}
