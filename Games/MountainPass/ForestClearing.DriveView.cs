using System.Diagnostics;
using System.Numerics;
using Aurelian.Games;
using Aurelian.Physics3D;
using Silk.NET.Input;
using Silk.NET.Windowing;

internal static partial class ForestClearing
{
    private sealed partial class ForestDrive
    {
        private Vector3 chase;
        private bool hood;
        private float chaseHeight;
        private bool hideHud;

        private View DrivingCamera(float elapsed)
        {
            var pose = body.Pose;
            var forward = Vector3.Transform(-Vector3.UnitZ, pose.Orientation);
            if (hood)
            {
                var eye = pose.Position + Vector3.Transform(new Vector3(0, .69f, -1.18f), pose.Orientation);
                return new("hood", eye, eye + forward - Vector3.UnitY * .09f, 1.15f);
            }
            forward.Y = 0;
            if (forward.LengthSquared() < .001f) forward = -Vector3.UnitZ;
            forward = Vector3.Normalize(forward);
            if (chase == Vector3.Zero)
            {
                chase = forward;
                chaseHeight = pose.Position.Y;
            }
            float pace = 0;
            var anchor = pose.Position;
            var heading = forward;
            if (stage is { Mixed: true })
            {
                pace = Math.Clamp(car.Speed / 26, 0, 1);
                var travel = body.Velocity.Linear with { Y = 0 };
                if (car.Speed > 2) heading = Vector3.Normalize(Vector3.Lerp(forward, Vector3.Normalize(travel), .28f));
                // Let the suspension move under the camera without losing long climbs.
                chaseHeight = float.Lerp(chaseHeight, anchor.Y, 1 - MathF.Exp(-12 * elapsed));
                anchor.Y = chaseHeight;
            }
            chase = Vector3.Normalize(Vector3.Lerp(chase, heading, 1 - MathF.Exp(-7 * elapsed)));
            var target = anchor + heading * (2.1f + pace * 1.3f) + Vector3.UnitY * .48f;
            var camera = anchor - chase * (6.4f + pace * .58f) + Vector3.UnitY * 2.35f;
            if (terrain is not null)
            {
                camera.Y = Math.Max(camera.Y, terrain.Height(camera.X, camera.Z) + 1.25f);
            }
            else
            {
                float slope = Vector3.Dot(forward, location.Forward) * location.Forward.Y;
                camera.Y -= 4.6f * slope;
                target.Y += 1.4f * slope;
            }
            var pivot = pose.Position + Vector3.UnitY * .8f;
            var arm = camera - pivot;
            var hit = world.Raycast(new(pivot, Vector3.Normalize(arm), arm.Length()), new(1 | 4, 2));
            if (hit.HasValue) camera = pivot + Vector3.Normalize(arm) * Math.Max(1, hit.Value.Distance - .3f);
            return new("chase", camera, target, .94f + pace * .085f);
        }

        public void Run(IWindow window, NativeGameGraphics graphics, string output, bool play, bool wind, bool sequence,
            bool streamStudy, bool highlights, RallySound? sound)
        {
            if (streamStudy && (play || sequence || stage is null))
                throw new ArgumentException("Use stage.cmd --capture --stream-study without --sequence.");
            if (pack is not null)
            {
                // Exercise the first vehicle solve during loading, then restore the start grid.
                WarmChassisCollision();
                Step(UsesPiper ? PlaytestCommand(0) : TestDriver());
                Step(UsesPiper ? PlaytestCommand(1) : TestDriver());
                Reset(0);
            }
            var startTick = world.Tick;
            audio = sound;
            var scene = Scene with { Models = model.Batches };
            graphics.Renderer.ProfileCompletedPasses = streamStudy;
            float budget = graphics.Renderer.LodPixelError;
            ulong frame = 0;
            double prepareMs = 0;
            double slotWaitMs = 0;
            double hudMs = 0;
            double presentMs = 0;
            Aurelian.Graphics.Vulkan.Native3D.Native3DCompletedGpuFrame? completed = null;
            byte[]? Draw(float dt, bool capture)
            {
                if (!play) window.DoEvents();
                var view = DrivingCamera(dt);
                if (scene.Instances != Scene.Instances) scene = Scene with { Models = model.Batches };
                model.Pose(body.Pose, car);
                if (wind) graphics.Renderer.Wind = Breeze((world.Tick - startTick) * Dt * (pack?.Wind ?? 1));
                bool showHud = !hideHud && stage is { Mixed: true };
                var result = graphics.Render(scene, Camera(graphics, view, pack is null ? 92 : 3200),
                    view.Eye, capture && !showHud);
                long hudStart = Stopwatch.GetTimestamp();
                var pixels = showHud ? graphics.RenderHud(RallyHud, capture).Pixels : result.Pixels;
                long presentStart = Stopwatch.GetTimestamp();
                completed = result.CompletedGpuFrame;
                if (result.CpuTimings is { } timing)
                {
                    prepareMs = timing.PrepareRecordMilliseconds;
                    slotWaitMs = timing.SlotWaitMilliseconds;
                }
                if (!graphics.Present(++frame) && !play) throw new InvalidOperationException("Drive swapchain lost.");
                hudMs = Stopwatch.GetElapsedTime(hudStart, presentStart).TotalMilliseconds;
                presentMs = Stopwatch.GetElapsedTime(presentStart).TotalMilliseconds;
                return pixels;
            }

            if (!play)
            {
                Directory.CreateDirectory(output);
                using var stream = sequence ? File.Create(Path.Combine(output, "lap.rgba")) : null;
                using var wave = sequence && audio is not null
                    ? new RallyRecording(Path.Combine(output, "lap.wav"))
                    : null;
                using var telemetry = stage is null ? null : File.CreateText(Path.Combine(output, "stage.csv"));
                bool mixed = stage is { Mixed: true };
                string columns = "tick,seconds,station_m,altitude_m,speed_kmh";
                if (mixed) columns += ",surface,gear,rpm,front_left_grip,rear_left_grip,lateral_ms";
                telemetry?.WriteLine(columns);
                hood = true;
                for (int i = 0; i < 16; i++)
                {
                    var pixels = Draw(1f / 30, i == 15);
                    if (i == 15)
                    {
                        NativeGameGraphics.WritePng(Path.Combine(output, "hood.png"),
                            graphics.Width, graphics.Height, pixels!);
                    }
                }
                hood = false;
                graphics.Renderer.ResetTemporalHistory();
                for (int i = 0; i < 20; i++) Draw(1f / 30, false);
                if (pack is not null && !streamStudy)
                {
                    var ready = Draw(1f / 30, true);
                    NativeGameGraphics.WritePng(Path.Combine(output, "ready.png"), graphics.Width, graphics.Height, ready!);
                }
                int stride = stage is not null && !sequence ? 24 : 4;
                if (streamStudy) stride = 2;
                float nextPhoto = 0;
                var samples = new List<double>();
                var changes = new List<double>();
                var following = new List<double>();
                var frameTimes = new List<double>();
                bool changedLastFrame = false;
                bool finishPhoto = false;
                var timings = new List<string>
                {
                    "tick,station_m,change,snapshot,simulation_ms,draw_ms,gen2,prepare_ms,slot_wait_ms," +
                    "hud_ms,present_ms,gen0,gpu_sequence,gpu_ms,shadow_ms,geometry_ms,gc_pause_ms",
                };
                long simulationStart = 0;
                TimeSpan pauseStart = default;
                int previousDraw = 0;
                bool IncludeClip()
                {
                    // Four real-time excerpts. Keep rendering at 5 Hz between cuts
                    // so that window swaps, shadows and camera history still advance.
                    float segment = road.Length / 3;
                    return progress % segment < 92 || road.Length - progress < 78;
                }
                VerifyLap(output, tick =>
                {
                    if (tick == 0)
                    {
                        // Time from immediately before the first physics step, after lap setup.
                        pauseStart = GC.GetTotalPauseDuration();
                        simulationStart = Stopwatch.GetTimestamp();
                        return;
                    }
                    if (tick % stride != 0) return;
                    bool record = !highlights || IncludeClip();
                    if (!record && tick % 24 != 0) return;
                    double simulationMs = Stopwatch.GetElapsedTime(simulationStart).TotalMilliseconds;
                    if (telemetry is not null && record)
                    {
                        var row = FormattableString.Invariant(
                            $"{tick},{stageTicks * Dt:F3},{progress:F2},{location.Center.Y:F2},{car.Speed * 3.6f:F2}");
                        if (mixed)
                        {
                            var front = car.Wheels[0];
                            var rear = car.Wheels[2];
                            row += FormattableString.Invariant(
                                $",{stage!.Kind(progress)},{car.Gear},{car.Rpm:F0},{front.Surface.Grip:F2},{rear.Surface.Grip:F2},{rear.LateralSpeed:F3}");
                        }
                        telemetry.WriteLine(row);
                    }
                    bool snapshot = stage is null ? tick is 4 or 360 or 960 or 1440 : progress >= nextPhoto;
                    bool results = pack is not null && finished && !finishPhoto;
                    if (results) snapshot = true;
                    if (streamStudy) snapshot = false;
                    bool changed = scene.Instances != Scene.Instances;
                    long start = Stopwatch.GetTimestamp();
                    var pixels = Draw((tick - previousDraw) * Dt, snapshot || sequence && record);
                    previousDraw = tick;
                    double drawMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    if (!snapshot)
                    {
                        double frameMs = simulationMs + drawMs;
                        frameTimes.Add(frameMs);
                        if (changed) changes.Add(frameMs);
                        else if (changedLastFrame) following.Add(frameMs);
                        else samples.Add(frameMs);
                    }
                    changedLastFrame = changed;
                    if (stage is not null)
                    {
                        double pauseMs = (GC.GetTotalPauseDuration() - pauseStart).TotalMilliseconds;
                        var passes = completed?.PassTimes;
                        double? shadow = passes?.FirstOrDefault(p => p.Pass == "directional-shadow")?.Milliseconds;
                        double? geometry = passes?.FirstOrDefault(p => p.Pass == "linear-lighting")?.Milliseconds;
                        timings.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                            $"{tick},{progress:F2},{changed},{snapshot},{simulationMs:F3},{drawMs:F3},{GC.CollectionCount(2)}," +
                            $"{prepareMs:F3},{slotWaitMs:F3},{hudMs:F3},{presentMs:F3},{GC.CollectionCount(0)}," +
                            $"{completed?.Sequence},{completed?.ElapsedMilliseconds:F3},{shadow:F3},{geometry:F3},{pauseMs:F3}"));
                    }
                    if (snapshot)
                    {
                        string name = stage is null ? $"drive-{tick}" : $"stage-{nextPhoto:0000}";
                        if (results)
                        {
                            name = "finish";
                            finishPhoto = true;
                        }
                        NativeGameGraphics.WritePng(Path.Combine(output, name + ".png"),
                            graphics.Width, graphics.Height, pixels!);
                        nextPhoto += 200;
                        if (nextPhoto > road.Length && progress < road.Length - 20) nextPhoto = road.Length - 20;
                    }
                    if (stream is not null && record)
                    {
                        stream.Write(pixels!);
                        if (wave is not null) wave.Append(tick, audio!.VideoFrame);
                    }
                    pauseStart = GC.GetTotalPauseDuration();
                    simulationStart = Stopwatch.GetTimestamp();
                });
                if (stage is not null)
                {
                    File.WriteAllLines(Path.Combine(output, "frames.csv"), timings);
                    if (streamStudy) ReportTimes("All frames", frameTimes);
                    ReportTimes("Steady frames", samples);
                    ReportTimes("Section changes", changes);
                    ReportTimes("Following frames", following);
                }
                return;
            }

            using var input = window.CreateInput();
            Pilot? assist = null;
            void SetAssist(Pilot? pilot)
            {
                assist = pilot;
                controls.Reset();
                ResetPiper();
            }
            void ActionKey(Key key)
            {
                if (key == Key.Tab) SetAssist(assist == Pilot.Auto ? null : Pilot.Auto);
                if (key == Key.P && pack is not null) SetAssist(assist == Pilot.Piper ? null : Pilot.Piper);
                if (key == Key.N && pack?.Next is not null) ChangeRoute = true;
                if (key == Key.C) hood = !hood;
                if (key == Key.H) hideHud = !hideHud;
                if (key == Key.M && audio is not null) audio.Muted = !audio.Muted;
                if (key == Key.R && !finished) Reset(location.Station, recover: true);
                if (key == Key.Home) Reset(0);
                if (key is Key.R or Key.Home or Key.C)
                {
                    chase = Vector3.Zero;
                    graphics.Renderer.ResetTemporalHistory();
                }
            }
            foreach (var keyboard in input.Keyboards)
            {
                keyboard.KeyDown += (_, key, _) => ActionKey(key);
            }
            bool Held(Key key) => input.Keyboards.Any(k => k.IsKeyPressed(key));
            bool focused = true;
            void OnFocus(bool value)
            {
                focused = value;
                controls.Reset();
            }
            window.FocusChanged += OnFocus;
            int lastButtons = 0;
            if (pack is not null)
            {
                // Initialize both in-flight slots and the HUD before starting the driving clock.
                Draw(Dt, false);
                Draw(Dt, false);
            }
            var timer = Stopwatch.StartNew();
            double pending = 0;
            double titleDelay = 0;
            while (!window.IsClosing)
            {
                window.DoEvents();
                if (window.IsClosing || Held(Key.Escape) || ChangeRoute) break;
                var size = window.FramebufferSize;
                if (!focused || size.X <= 0 || size.Y <= 0)
                {
                    pending = 0;
                    Thread.Sleep(16);
                    timer.Restart();
                    continue;
                }
                graphics.Resize(size.X, size.Y);
                graphics.Renderer.LodPixelError = budget;
                float dt = Math.Min(.1f, (float)timer.Elapsed.TotalSeconds);
                timer.Restart();
                pending += dt;
                var keys = RallyInput.Keys(Held(Key.A) || Held(Key.Left), Held(Key.D) || Held(Key.Right),
                    Held(Key.W) || Held(Key.Up), Held(Key.S) || Held(Key.Down), Held(Key.Space),
                    stage is { Mixed: true } && Held(Key.ShiftLeft));
                var manual = keys;
                if (pack is not null)
                {
                    var pad = ReadPad(input, ref lastButtons, ActionKey);
                    if (!keys.Active) manual = pad;
                }
                if (manual.Active && assist.HasValue) SetAssist(null);
                while (pending >= Dt)
                {
                    var inputCommand = assist switch
                    {
                        Pilot.Auto => TestDriver(),
                        Pilot.Piper => PiperCommand(analog: false),
                        _ => ManualCommand(manual),
                    };
                    Step(inputCommand);
                    var position = body.Pose.Position;
                    bool outside = stage is null
                        ? Math.Abs(position.X) > 38 || Math.Abs(position.Z) > 38 || position.Y < -3
                        : !finished && (location.Distance > 12 || position.Y < location.Center.Y - 4);
                    if (outside)
                    {
                        Reset(location.Station, recover: true);
                        chase = Vector3.Zero;
                        graphics.Renderer.ResetTemporalHistory();
                    }
                    pending -= Dt;
                }
                titleDelay -= dt;
                if (titleDelay <= 0)
                {
                    window.Title = DrivingTitle(assist);
                    titleDelay = .25;
                }
                Draw(dt, false);
            }
            window.FocusChanged -= OnFocus;
        }

        private static RallyInput ReadPad(IInputContext input, ref int previous, Action<Key> press)
        {
            var pad = input.Gamepads.FirstOrDefault(device => device.IsConnected);
            if (pad is null)
            {
                previous = 0;
                return default;
            }
            int down = 0;
            foreach (var button in pad.Buttons)
            {
                if (button.Pressed && button.Name != ButtonName.Unknown) down |= 1 << (int)button.Name;
            }
            int pressed = down & ~previous;
            previous = down;
            bool HeldButton(ButtonName name) => (down & (1 << (int)name)) != 0;
            void Once(ButtonName name, Key key)
            {
                if ((pressed & (1 << (int)name)) != 0) press(key);
            }
            Once(ButtonName.Y, Key.R);
            Once(ButtonName.X, Key.C);
            Once(ButtonName.Start, Key.Home);
            Once(ButtonName.RightBumper, Key.N);
            float stick = pad.Thumbsticks.Count > 0 ? pad.Thumbsticks[0].X : 0;
            float left = pad.Triggers.Count > 0 ? pad.Triggers[0].Position : -1;
            float right = pad.Triggers.Count > 1 ? pad.Triggers[1].Position : -1;
            return RallyInput.Pad(stick, left, right, HeldButton(ButtonName.B), HeldButton(ButtonName.A));
        }

        private string DrivingTitle(Pilot? assist)
        {
            string mode = assist?.ToString() ?? "Manual";
            if (stage is not null)
            {
                if (finished) mode = "FINISH";
                mode += $"  {TimeSpan.FromSeconds(stageTicks * Dt):mm\\:ss\\.fff}  •  {location.Center.Y:F0} m elevation  •  Home restart";
            }
            if (pack is not null) return $"Mountain Pass  •  {pack.Name}  •  {mode}  •  N next stage";

            string title = $"Aurelian | {mode}  {car.Speed * 3.6f:F0} km/h  •  {location.Station:F0}/{road.Length:F0} m" +
                "  •  WASD drive  •  Space brake  •  R recover  •  C camera  •  Tab auto";
            if (stage is { Mixed: true }) title += "  •  Shift handbrake  •  H HUD";
            return title;
        }

        private static void ReportTimes(string name, List<double> times)
        {
            if (times.Count == 0) return;
            times.Sort();
            int p95 = (int)Math.Ceiling(times.Count * .95) - 1;
            int p99 = (int)Math.Ceiling(times.Count * .99) - 1;
            int missed = times.Count(ms => ms > 1000d / 60);
            Console.WriteLine($"{name} ({times.Count}) simulation + draw, median {times[times.Count / 2]:F2} ms, " +
                $"p95 {times[p95]:F2} ms, p99 {times[p99]:F2} ms, worst {times[^1]:F2} ms, {missed} over 16.67 ms.");
        }
    }
}
