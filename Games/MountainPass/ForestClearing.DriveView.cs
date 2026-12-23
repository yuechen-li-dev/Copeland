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
        private const float ChaseFov = .94f;
        private const float SpeedFov = .085f;

        private View DrivingCamera(float elapsed)
        {
            var pose = duel?.PlayerPose ?? body.Pose;
            var cameraCar = duel?.PlayerCar ?? car;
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
                pace = Math.Clamp(cameraCar.Speed / 26, 0, 1);
                var travel = (duel?.PlayerVelocity ?? body.Velocity.Linear) with { Y = 0 };
                if (cameraCar.Speed > 2) heading = Vector3.Normalize(Vector3.Lerp(forward, Vector3.Normalize(travel), .28f));
                // Let the suspension move under the camera without losing long climbs.
                chaseHeight = float.Lerp(chaseHeight, anchor.Y, 1 - MathF.Exp(-12 * elapsed));
                anchor.Y = chaseHeight;
            }
            chase = Vector3.Normalize(Vector3.Lerp(chase, heading, 1 - MathF.Exp(-7 * elapsed)));
            var target = anchor + heading * (2.1f + pace * 1.3f) + Vector3.UnitY * .48f;
            var camera = anchor - chase * (6.4f + pace * .58f) + Vector3.UnitY * 2.35f;
            if (duel != null)
            {
                // Keep both lanes visible beside the player without moving the steering reference.
                camera += Vector3.UnitY * 1.16f - chase * 1.72f;
                target += heading * 1.1f;
            }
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
            return new("chase", camera, target, ChaseFov + pace * SpeedFov);
        }

        public void Run(IWindow window, NativeGameGraphics graphics, string output, bool play, bool wind, bool sequence,
            bool streamStudy, bool highlights, RallySound? sound, bool contactCheck, bool cameraStudy,
            PacingOptions pacing, StageLoadingScreen? loading)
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
            if (pack != null)
                graphics.Settings = graphics.Settings with { ShadowFitVerticalFov = ChaseFov + SpeedFov };
            var startTick = world.Tick;
            audio = sound;
            if (duel != null) loading?.Show("Connecting remote Piper");
            duel?.Start();
            bool priming = loading != null;
            var models = duel == null ? model.Batches : model.Batches.Concat(duel.Model.Batches).ToArray();
            var scene = Scene with { Models = models };
            graphics.Renderer.ProfileCompletedPasses = streamStudy || pacing.Study;
            graphics.Presenter.CaptureTimings = pacing.Study;
            using var limiter = pacing.Enabled ? new FramePacer(duel?.UsesPrediction == true) : null;
            float budget = graphics.Renderer.LodPixelError;
            ulong frame = 0;
            float? studyFov = null;
            double prepareMs = 0;
            double slotWaitMs = 0;
            double hudMs = 0;
            double presentMs = 0;
            double bufferedMs = 0;
            FramePacer? buffer = null;
            Aurelian.Graphics.Vulkan.Native3D.Native3DCompletedGpuFrame? completed = null;
            byte[]? Draw(float dt, bool capture)
            {
                if (!play) window.DoEvents();
                var view = DrivingCamera(dt);
                if (studyFov.HasValue) view = view with { Fov = studyFov.Value };
                if (scene.Instances != Scene.Instances) scene = Scene with { Models = models };
                model.Pose(duel?.PlayerPose ?? body.Pose, duel?.PlayerCar ?? car);
                duel?.Pose();
                if (wind) graphics.Renderer.Wind = Breeze((world.Tick - startTick) * Dt * (pack?.Wind ?? 1));
                bool showHud = !hideHud && stage is { Mixed: true };
                var result = graphics.Render(scene, Camera(graphics, view, pack is null ? 92 : 3200),
                    view.Eye, capture && !showHud);
                long hudStart = Stopwatch.GetTimestamp();
                var pixels = showHud ? graphics.RenderHud(RallyHud, capture).Pixels : result.Pixels;
                long hudEnd = Stopwatch.GetTimestamp();
                buffer?.Release();
                long presentStart = Stopwatch.GetTimestamp();
                bufferedMs = Stopwatch.GetElapsedTime(hudEnd, presentStart).TotalMilliseconds;
                completed = result.CompletedGpuFrame;
                if (result.CpuTimings is { } timing)
                {
                    prepareMs = timing.PrepareRecordMilliseconds;
                    slotWaitMs = timing.SlotWaitMilliseconds;
                }
                if (!priming && !graphics.Present(++frame) && !play)
                    throw new InvalidOperationException("Drive swapchain lost.");
                hudMs = Stopwatch.GetElapsedTime(hudStart, hudEnd).TotalMilliseconds;
                presentMs = Stopwatch.GetElapsedTime(presentStart).TotalMilliseconds;
                return pixels;
            }

            if (pacing.Study && !play)
            {
                StudyPacing(window, graphics, output, pacing.SwitchVisibility, (pacer, restart) =>
                {
                    if (restart) startTick = world.Tick - 2;
                    buffer = pacer;
                    Draw(1f / 60, false);
                    return new(prepareMs, slotWaitMs, hudMs, bufferedMs, completed);
                });
                return;
            }
            if (cameraStudy)
            {
                Directory.CreateDirectory(output);
                hideHud = true;

                // Hold wind, chassis and camera pose fixed. Use the same TAA sample
                // sequence for each image so only the selected variable changes.
                void Photo(string name, int count)
                {
                    graphics.Renderer.ResetTemporalHistory();
                    for (int i = 0; i < count - 1; i++) Draw(0, false);
                    var image = Draw(0, true);
                    NativeGameGraphics.WritePng(Path.Combine(output, name + ".png"), graphics.Width, graphics.Height, image!);
                }

                // Window changes occur four metres past a 48 m boundary. These sites
                // sample the opening, a wooded climb, mid-stage and the final descent.
                foreach (int seam in new[] { 52, 100, 148, 244, 532, 1684, 3028 })
                {
                    if (seam >= road.Length) break;
                    Reset(seam - 10);
                    Reset(seam - 1);
                    chase = Vector3.Zero;
                    studyFov = 1;
                    Photo(seam + "-base", 5);
                    graphics.Renderer.LodPixelError = 0;
                    Photo(seam + "-full", 5);
                    graphics.Renderer.LodPixelError = budget;
                    // Force the next resident window without moving the car.
                    stage!.Window(seam + 40);
                    Scene = stage.Window(seam + 2);
                    Photo(seam + "-next", 5);
                    if (seam is 244 or 3028)
                    {
                        for (int i = 0; i < 25; i++)
                        {
                            studyFov = 1 + i * .00008f;
                            Photo($"{seam}-zoom-{i}", 1);
                        }
                    }
                }
                return;
            }
            if (!play && duel != null)
            {
                CaptureDuel(output, sequence, contactCheck, Draw, graphics);
                return;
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
                    "hud_ms,present_ms,gen0,gpu_sequence,gpu_ms,shadow_ms,geometry_ms,gc_pause_ms," +
                    "utc,interval_ms,buffer_ms,gpu_end_ms",
                };
                buffer = limiter;
                long previousEnd = 0;
                long simulationStart = 0;
                TimeSpan pauseStart = default;
                void BeginSample()
                {
                    limiter?.Begin();
                    pauseStart = GC.GetTotalPauseDuration();
                    simulationStart = Stopwatch.GetTimestamp();
                    if (limiter != null) graphics.Presenter.PollImage();
                }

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
                        previousEnd = Stopwatch.GetTimestamp();
                        BeginSample();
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
                    long end = Stopwatch.GetTimestamp();
                    double interval = Stopwatch.GetElapsedTime(previousEnd, end).TotalMilliseconds;
                    previousEnd = end;
                    if (window.IsClosing) throw new OperationCanceledException("Drive interrupted.");
                    previousDraw = tick;
                    double drawMs = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds - bufferedMs;
                    if (!snapshot)
                    {
                        double frameMs = limiter == null ? simulationMs + drawMs : interval;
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
                        double? gpuEnd = GpuEndMilliseconds(completed);
                        double? shadow = passes?.FirstOrDefault(p => p.Pass == "directional-shadow")?.Milliseconds;
                        double? geometry = passes?.FirstOrDefault(p => p.Pass == "linear-lighting")?.Milliseconds;
                        timings.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                            $"{tick},{progress:F2},{changed},{snapshot},{simulationMs:F3},{drawMs:F3},{GC.CollectionCount(2)}," +
                            $"{prepareMs:F3},{slotWaitMs:F3},{hudMs:F3},{presentMs:F3},{GC.CollectionCount(0)}," +
                            $"{completed?.Sequence},{completed?.ElapsedMilliseconds:F3},{shadow:F3},{geometry:F3},{pauseMs:F3}," +
                            $"{DateTime.UtcNow:O},{interval:F3},{bufferedMs:F3},{gpuEnd:F3}"));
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
                    BeginSample();
                });
                if (stage is not null)
                {
                    File.WriteAllLines(Path.Combine(output, "frames.csv"), timings);
                    if (streamStudy) ReportTimes("All frames", frameTimes, pacing.Enabled);
                    ReportTimes("Steady frames", samples, pacing.Enabled);
                    ReportTimes("Section changes", changes, pacing.Enabled);
                    ReportTimes("Following frames", following, pacing.Enabled);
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
            // A short tap can be pressed and released inside the same DoEvents call.
            // Keep it until the simulation has sampled it, even on a frame with no fixed step.
            var pressed = new HashSet<Key>();
            void ActionKey(Key key)
            {
                if (duel != null)
                {
                    if (key == Key.Backspace) key = Key.Home;
                    if (key is Key.Home or Key.P) pressed.Clear();
                    if (key is Key.A or Key.D or Key.W or Key.S or Key.Left or Key.Right or
                        Key.Up or Key.Down or Key.Space or Key.ShiftLeft or Key.Escape)
                        pressed.Add(key);
                    if (key == Key.P) duel.SetHuman(!duel.Human);
                    if (key == Key.R && !finished) duel.RequestRecovery();
                    if (key == Key.Home) duel.Start();
                }
                else
                {
                    if (key == Key.Tab) SetAssist(assist == Pilot.Auto ? null : Pilot.Auto);
                    if (key == Key.P && pack is not null) SetAssist(assist == Pilot.Piper ? null : Pilot.Piper);
                    if (key == Key.R && !finished) Reset(location.Station, recover: true);
                    if (key == Key.Home) Reset(0);
                }
                if (key == Key.N && pack?.Next is not null) ChangeRoute = true;
                if (key == Key.C) hood = !hood;
                if (key == Key.H) hideHud = !hideHud;
                if (key == Key.M && audio is not null) audio.Muted = !audio.Muted;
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
            bool Held(Key key) => pressed.Contains(key) || input.Keyboards.Any(k => k.IsKeyPressed(key));
            bool focused = true;
            void OnFocus(bool value)
            {
                focused = value;
                pressed.Clear();
                if (duel == null || duel.Human && !duel.Predicting) controls.Reset();
            }
            window.FocusChanged += OnFocus;
            int lastButtons = 0;
            if (loading != null)
            {
                if (pacing.Study) loading.Save(output);
                var warm = Stopwatch.StartNew();
                int consecutive = 0;
                int draws = 0;
                do
                {
                    duel?.PumpGrid();
                    if (duel == null || duel.Linked) loading.Show("Warming up the starting grid");
                    else loading.Show("Connecting remote Piper");
                    Draw(Dt, false);
                    draws++;
                    if (completed?.ElapsedMilliseconds is > 0 and < 16.67) consecutive++;
                    else consecutive = 0;
                    if (warm.Elapsed.TotalSeconds > 10 && duel is { Linked: false })
                        throw new TimeoutException("Remote Piper failed to supply starting controls.");
                }
                while (duel is { Linked: false } || (consecutive < 6 && warm.Elapsed.TotalSeconds < 2.5));
                if (Held(Key.Escape)) return;
                ReadPad(input, ref lastButtons, ActionKey);
                window.Title = DrivingTitle(assist);
                // Present the actual stationary grid once before starting either
                // clock. This includes first-use swapchain and fence setup.
                graphics.Presenter.PollImage();
                var firstCopy = Stopwatch.StartNew();
                if (!graphics.Present(++frame)) graphics.Resize(window.FramebufferSize.X, window.FramebufferSize.Y);
                Console.WriteLine($"Grid prepared in {warm.Elapsed.TotalSeconds:F2}s, {draws} draws, " +
                    $"GPU {completed?.ElapsedMilliseconds:F2} ms, first present {firstCopy.Elapsed.TotalMilliseconds:F2} ms, " +
                    $"countdown {duel?.Countdown}, tick {duel?.Ticks}.");
                limiter?.StartAfterPresent();
                priming = false;
            }
            else if (pack is not null)
            {
                // Initialize both in-flight slots and the HUD before starting the driving clock.
                Draw(Dt, false);
                Draw(Dt, false);
            }
            buffer = limiter;
            var raceLog = pacing.Study ? new RacePacingLog(pacing.Enabled) : null;
            if (raceLog != null)
                Console.WriteLine($"Live pacing {graphics.Width}x{graphics.Height}, {graphics.Presenter.PresentMode}.");
            var timer = Stopwatch.StartNew();
            double pending = 0;
            double titleDelay = 0;
            while (!window.IsClosing)
            {
                limiter?.Begin();
                long start = Stopwatch.GetTimestamp();
                window.DoEvents();
                if (window.IsClosing || Held(Key.Escape) || ChangeRoute) break;
                var size = window.FramebufferSize;
                if ((!focused && duel == null) || size.X <= 0 || size.Y <= 0)
                {
                    if (duel != null)
                    {
                        pending += Math.Min(.1, timer.Elapsed.TotalSeconds);
                        var idle = RallyInput.Keys(false, false, false, false, duel.Human, false);
                        while (pending >= Dt)
                        {
                            duel.Advance(idle);
                            pending -= Dt;
                        }
                    }
                    else pending = 0;
                    limiter?.Reset();
                    timer.Restart();
                    Thread.Sleep(16);
                    continue;
                }
                if (graphics.Resize(size.X, size.Y) && pacing.Study)
                    Console.WriteLine($"Surface rebuilt at frame {frame}, {graphics.Width}x{graphics.Height}.");
                if (limiter != null) graphics.Presenter.PollImage();
                long simulationStart = Stopwatch.GetTimestamp();
                graphics.Renderer.LodPixelError = budget;
                float dt = Math.Min(.1f, (float)timer.Elapsed.TotalSeconds);
                timer.Restart();
                pending += dt;
                var keys = RallyInput.Keys(Held(Key.A) || Held(Key.Left), Held(Key.D) || Held(Key.Right),
                    Held(Key.W) || Held(Key.Up), Held(Key.S) || Held(Key.Down), Held(Key.Space),
                    stage is { Mixed: true } && Held(Key.ShiftLeft));
                var manual = keys;
                if (!focused && duel != null)
                {
                    manual = RallyInput.Keys(false, false, false, false, duel.Human, false);
                }
                else if (pack is not null)
                {
                    var pad = ReadPad(input, ref lastButtons, ActionKey);
                    if (!keys.Active) manual = pad;
                }
                if (manual.Active && assist.HasValue) SetAssist(null);
                if (pending >= Dt) pressed.Clear();
                while (pending >= Dt)
                {
                    if (duel != null)
                    {
                        if (duel.Studying) duel.StudyStep();
                        else duel.Advance(manual);
                        pending -= Dt;
                        continue;
                    }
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
                long simulationEnd = Stopwatch.GetTimestamp();
                Draw(dt, false);
                if (duel is { Studying: true, Ticks: >= 1500 } && raceLog == null) break;
                if (raceLog != null && duel != null)
                {
                    var costs = new DrawCosts(prepareMs, slotWaitMs, hudMs, bufferedMs, completed);
                    if (raceLog.Record(duel, progress, costs, presentMs, start, simulationStart, simulationEnd)) break;
                }
            }
            window.FocusChanged -= OnFocus;
            raceLog?.Save(output);
            if (duel is { Studying: true } && !window.IsClosing) duel.SaveStudy(output);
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
            if (duel != null) mode = duel.Human ? "Race  •  You vs Piper" : "Race  •  Piper vs Piper";
            if (stage is not null)
            {
                if (finished) mode = "FINISH";
                mode += $"  {TimeSpan.FromSeconds(stageTicks * Dt):mm\\:ss\\.fff}  •  {location.Center.Y:F0} m elevation  •  Home restart";
            }
            if (pack is not null)
                return $"{DevSession.Caption(stageTicks)}Mountain Pass  •  {pack.Name}  •  {mode}  •  N next stage";

            string title = $"Aurelian | {mode}  {car.Speed * 3.6f:F0} km/h  •  {location.Station:F0}/{road.Length:F0} m" +
                "  •  WASD drive  •  Space brake  •  R recover  •  C camera  •  Tab auto";
            if (stage is { Mixed: true }) title += "  •  Shift handbrake  •  H HUD";
            return title;
        }

        private static void ReportTimes(string name, List<double> times, bool paced)
        {
            if (times.Count == 0) return;
            times.Sort();
            int p95 = (int)Math.Ceiling(times.Count * .95) - 1;
            int p99 = (int)Math.Ceiling(times.Count * .99) - 1;
            string metric = paced ? "present intervals" : "simulation + draw";
            double threshold = 1000d / 60;
            if (paced) threshold += 1;
            int missed = times.Count(ms => ms > threshold);
            Console.WriteLine($"{name} ({times.Count}) {metric}, median {times[times.Count / 2]:F2} ms, " +
                $"p95 {times[p95]:F2} ms, p99 {times[p99]:F2} ms, worst {times[^1]:F2} ms, {missed} over {threshold:F2} ms.");
        }
    }
}
