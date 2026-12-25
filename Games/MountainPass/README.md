# Mountain Pass

## Parked after N5

Development paused for Dominatus D0–D1. The solo stages and [two-car race](../../docs/Aurelian/network-racing.md) remain playable. Resume with `dotnet build Games/MountainPass -c Release` and `.\mountain-race.cmd`. Let Piper drive into contact, then take over and watch the orange car during reconciliation.

The [prediction and pacing notes](../../docs/Aurelian/network-prediction.md#frame-pacing-with-contact-prediction) contain the repro commands and limits. The final 80 ms repeat and 150 ms relay trials averaged 60 FPS with p95 frame intervals of 16.91 and 16.90 ms. Check low GPU clocks and the occasional grid hitch as well as movement error under contact and packet loss. [N6](../../docs/Aurelian/network-fleets.md) qualified fleet traffic separately and did not retest driving.

Launch [mountain-pass.cmd](../../mountain-pass.cmd) from the Copeland root on Windows. Silver Summit starts on asphalt beneath snowy ridges. Press **N** for Amber Hollow, a downhill run through maples on dirt, grass, gravel and asphalt.

| Key | Action |
| --- | --- |
| W / S or up / down | Accelerate / brake. Hold S for 0.32 s near standstill to reverse |
| A / D or left / right | Tap for a correction or hold for a tighter turn |
| Space / Left Shift | Brake all wheels / lock rear wheels |
| M | Toggle sound. Launch with `--mute` to skip opening the audio device |
| C / H | Switch chase and hood cameras / hide the HUD |
| P | Toggle Piper, the Dominatus keyboard driver. Steer or use a pedal to take over |
| Tab | Toggle the automatic driver. Any driving input takes control |
| R / Home | Recover with the clock running / restart the stage |
| N | Load the linked stage and reset its clock |
| Escape | Exit |

## Development and loading

Run from the Copeland root on Windows. These commands use .NET Hot Reload for the running game.

```powershell
.\mountain-pass.cmd --dev
.\mountain-race.cmd --dev
```

Save a method-body change in `Games/MountainPass`, for example a label in [RallyHud](ForestClearing.RallyHud.cs). The next call uses the updated method. The window title increments from `DEV 0` and the terminal reports the same host process ID and the current stage tick. Ctrl+R restarts the watched game, Ctrl+C stops the watcher. The SDK may request a restart for structural changes. Restart for initialization logic, assets and the separate remote Piper process. The watcher targets the host. Existing objects keep their state, including the cars' positions.

Dev mode builds the host with editable IL and local source paths in `bin/Dev`. Engine dependencies stay optimized. Normal launches still use `bin/Release` and have no watcher. As before, rebuild the normal launcher with `dotnet build Games/MountainPass -c Release` to pick up C# changes after leaving dev mode.

The Windows loading card paints directly into the game window before the Vulkan swapchain takes over. The stage name, elapsed time and current task come from the live loader. The moving stripe indicates activity. It can pause during a synchronous operation. Other platforms get title and console updates. Initial builds and downloads by the command script happen before the game window opens.

The game saves compiled shaders under `artifacts/local/forest/shader-cache`. The cache varies with the embedded shader library, compiler and graphics contract assemblies, game asset loader and DXC executable identity. Changing gameplay alone reuses it. Missing or damaged shader entries can be rebuilt individually. `--no-shader-cache` bypasses the local cache. Explicit deployment packs still fail on invalid programs.

## Race another Piper

Double-click [mountain-race.cmd](../../mountain-race.cmd) or run `.\mountain-pass.cmd --race`. The game starts a second Piper process on this PC. White **03** starts on the left, orange **07** on the right. Wait for the three-second countdown and watch them race, or hold **W** during the countdown to drive from the start.

Steering, throttle or braking takes over 03 at any time. Release the controls and press **P** to hand it back. **P** also lets you take the wheel without moving a pedal. The position and speed of both cars carry through the switch. The top right shows the running order, 07's signed distance ahead of you and each finish time. Both cars can push each other off line.

**R** recovers just your car. **Home** or **Backspace** restarts both Pipers. **N** takes both to the next stage. The race keeps running when focus changes and applies your brake while you're away. Tab is reserved for solo play. See the [shared race notes](../../docs/Aurelian/network-racing.md) for repeatable collision and handoff checks.

Run `.\mountain-race.cmd --prediction` to start in control of 03 with 80 ms of simulated round-trip delay. Press **P** to hand the car back to Piper. The [N5 guide](../../docs/Aurelian/network-prediction.md) covers prediction, jitter, packet loss and the automated driving study.

### Driving solo

Start with short taps of A and D. Let go as the car lines up with the exit. The steering recenters faster than it turns in. Space will hold the car stopped without engaging reverse. The start card stays up until you apply throttle. Losing window focus pauses driving.

The strip above the speedometer shows the front wheel angle and pedal demand. Green means power and amber means braking. Watch for the brake advisory, upcoming bends and surface changes within 120 m. The suggested speed uses the approaching curvature and tire grip. You control the line and braking. The finish card shows elapsed time and up to four kilometre splits. Changing stages reloads the course in the same window and can take several seconds.

On a GLFW gamepad, steer with the left stick. RT accelerates and LT brakes into reverse. B brakes, A locks the rear wheels, Y recovers, X changes camera, Start restarts and RB loads the next stage. Active keyboard driving inputs take priority.

[Manual steering](RallyControls.cs) reduces available lock at speed and applies a small countersteering correction when the rear tires slide. The handbrake disables this correction. The [sound mix](RallySound.cs) uses the engine speed, throttle, gear, contact at each wheel, slip, impacts and air speed. It runs at 48 kHz in stereo, with no extra asset download. Windows playback uses the Aurelian NAudio backend and can fall back to silent play.

The dedicated [game executable](Program.cs) references Aurelian.Games and the BEPU adapter. It uses the native window and graphics loop with the shared HUD presenter. The older forest launchers call the same scene and vehicle code through GraphicsProof. Keep the [first-run dependencies](../../docs/Aurelian/forest-clearing.md#build-and-capture) and Node.js available while preparing assets. The launcher caches art under `artifacts/local/forest/assets`. After preparation you can run the game directly from the repo root without Python or downloads.

```powershell
dotnet build Games/MountainPass -c Release
dotnet Games/MountainPass/bin/Release/net10.0/MountainPass.dll
```

## Make your own pass

Copy [Routes](Routes) and change the copy. No rebuild is needed for route edits. Each file reference is relative to the JSON that contains it. The default launch uses the checkout's `Routes/summit.json`. The build also includes the recipes for runs outside the checkout. Supply `--assets` with a prepared forest asset directory when running outside the repo.

```powershell
Copy-Item -Recurse Games/MountainPass/Routes artifacts/local/forest/my-pass
.\mountain-pass.cmd --route artifacts/local/forest/my-pass/amber.json
```

1. Set `Name` and `Number`. Set `Next` to another recipe filename or `null` to make a standalone stage.
2. Draw the road by editing the X, Y and Z knots in the file named by `Road`. Follow the [corridor constraints](../../docs/Aurelian/forest-clearing.md#author-a-stage). Keep the first and last stretches level and leave braking room beyond the finish.
3. Edit `Surfaces` in [48 m increments](../../docs/Aurelian/forest-clearing.md#tune-a-route). Every tire samples the same runs used for the road materials. Surface stations and clearing ranges use horizontal metres from the start.
4. Choose assets, openings and light using the [summit](Routes/summit.json) or [hollow](Routes/amber.json) recipe as a starting point.

| Setting | Meaning |
| --- | --- |
| `Trees` | Weighted list of tree model IDs. Repeat a name to increase its share. The prepared library has `pine`, `cedar`, `fir_far`, `fir` and `maple` |
| `TreeCatalog` | Optional path to your own model manifest for the tree IDs |
| `Seed`, `Density` | Deterministic ridges and planting. Density ranges from 0 to 1 |
| `Clearings` | Pairs of start and end distances. Banks and planting thin gradually over 42 m |
| `RockScale` | Scale of roadside boulders from 0 to 5. Zero disables the extra boulders and scree |
| `RidgeHeight`, `SnowLine` | Ridge amplitude from 0 to 700 m and elevation where snow begins on gentler slopes |
| `Sun`, `SunColor`, `Sky` | Y-up sun direction with positive Y, RGB sunlight and sky color |
| `LeafColor`, `GrassColor` | RGB multipliers for alpha-masked leaves and grassy verges |
| `Mist`, `Wind` | Fog density from 0 to 0.03 and wind time multiplier from 0 to 3 |

To bring in new trees, place a rooted, metre-scale GLB beside a manifest such as `trees.toml`. Reserve the IDs for unique tree assets. The [model importer](../../docs/Aurelian/static-assets.md) uses the manifest folder for asset paths.

```toml
[[models]]
id = "spruce"
path = "spruce.glb"
```

Set `"TreeCatalog": "trees.toml"` and `"Trees": ["spruce"]` in the copy. The same planted transforms place trunk collision capsules. Tree collision assumes an upright trunk at the model origin. Shrubs, debris and rocks are scenery.

## Verify a route

```powershell
.\mountain-pass.cmd --capture --physics-only --tour --output artifacts/local/forest/check
.\mountain-pass.cmd --capture --tour --output artifacts/local/forest/views
.\mountain-pass.cmd --capture --tour --stream-study --output artifacts/local/forest/timing
.\mountain-pass.cmd --capture --tour --highlights --output artifacts/local/forest/clips
python -B tools/aurelian-forest/replay.py artifacts/local/forest/clips/stage-1
python -B tools/aurelian-forest/replay.py artifacts/local/forest/clips/stage-2
```

Put `--capture` first. Add `--route path/to/copy.json` to start from a different recipe. Omit `--tour` to run just that stage. The tour follows one link and writes separate `stage-1` and `stage-2` directories. The automatic driver uses steering and pedals at 120 Hz. The check requires a finish, a stop and reverse, with no chassis hits or fully airborne ticks.

Look at `profile.png` and `lap.json` first. The standard capture adds launch and finish cards, a hood view, chase images and telemetry. The timing study samples at 60 Hz without chase readbacks. Highlights records four real-time excerpts per stage at 30 fps, keeping only their rows in `stage.csv`. Allow about 14 GB for the two raw clips. Replace `--highlights` with `--sequence` for complete runs, which need about 85 GB before encoding. Both modes write `lap.wav` with 1,600 stereo frames per video frame. The replay script checks the length and includes AAC audio in `stage.mp4`. Judge timing separately from recording.

### Two-process time trial

From the Copeland root, run a local keyboard Piper against a remote analog Piper. This headless mode launches the second process and supplies a one-seat invitation over its standard input. Observations, driving inputs and command results travel over loopback UDP.

```powershell
dotnet build Games/MountainPass -c Release
.\mountain-pass.cmd --network-rally --route Games/MountainPass/Routes/amber.json --output artifacts/local/forest/duel
```

Omit `--route` for Silver Summit. The default pace is real time. Add `--network-speed 3` for a faster screening run. Higher speeds shorten the time available for a remote decision. See `session.json` for the standings and `session.jsonl` for the host's decisions. The cars run against a common clock on separate copies of the course. There is no vehicle contact or multiplayer camera in [N3](../../docs/Aurelian/network-sessions.md).

### Playtest with Piper

Press **P** at the start or mid-stage. The top right panel shows Piper's current action and target speed. To test both stages unattended, run either command from the repo root.

```powershell
.\mountain-pass.cmd --capture --physics-only --tour --playtest piper --output artifacts/local/forest/piper
.\mountain-pass.cmd --capture --physics-only --tour --playtest piper-pad --output artifacts/local/forest/piper-pad
```

Replace `--physics-only` with `--highlights` and use the replay commands above to watch the decisions. Add `--route` to test a new road. There is no input recording to author.

The [road observer](ForestClearing.Piper.cs) aims along the centerline and estimates braking distance from the bends, grade and surface grip ahead. Each car has its own [Dominatus state machine](PiperDriver.cs). Eight times a second it scores Accelerate, Lift, Brake, Stabilize and Stop. A small preference for the current state and a bias toward coasting near target speed limit pedal oscillation. The chosen state issues keys or simulated stick and trigger inputs through the same controls as the player. The game retains its finish brake lock. The harness checks reverse separately after stopping.

Each car keeps a `PiperBrain` and advances it by 0.125 simulation seconds per choice. Its `DominatusAgent<DriverObservation, DrivingIntent>` scores the current observation against the previous pedal choice. `PiperDriver` turns the committed goal into controls. The CSV reads the scores from that same decision, so logging never re-evaluates them after a change of pedal.

Open `stage-1/piper.csv` or `stage-2/piper.csv` beside the corresponding `lap.json`. Each row gives the simulation tick (120 Hz), road position, lateral offset, speed, target, rear slip, action, controls and all five scores. The active state can stay within 0.035 of the best score. Analog braking uses the left trigger while moving and the brake button at the finish.

| Control path | Silver Summit | Peak offset | Amber Hollow | Peak offset |
| --- | ---: | ---: | ---: | ---: |
| Piper, digital keys | 208.25 s | 1.13 m | 104.85 s | 1.15 m |
| Piper, simulated gamepad | 211.82 s | 0.42 m | 105.80 s | 0.39 m |

All four solo runs finished without recovery, chassis hits or fully airborne ticks. Compare with the fixed 125 ms M7 pilots below. Piper has access to the route geometry and car telemetry. Traffic, overtaking and human comfort remain untested.

### M7 handling playtests

```powershell
.\mountain-pass.cmd --capture --physics-only --tour --playtest keyboard --output artifacts/local/forest/keys
.\mountain-pass.cmd --capture --physics-only --tour --playtest variable --output artifacts/local/forest/variable
.\mountain-pass.cmd --capture --physics-only --tour --playtest gamepad --output artifacts/local/forest/pad
.\mountain-pass.cmd --capture --tour --playtest keyboard --highlights --output artifacts/local/forest/m7tour
```

The [test pilot](ForestClearing.Playtest.cs) reads the road and decides which buttons or axes to hold. Those inputs go through the same manual controls and 120 Hz vehicle simulation as live driving. Keyboard decisions are fully digital. Variable timing alternates short and long holds. Gamepad runs use simulated stick and trigger values. These runs measure controllability under scripted inputs. They do not measure subjective feel, hardware response or human reaction time.

| Input | Silver Summit time | Max center offset | Amber Hollow time | Max center offset |
| --- | ---: | ---: | ---: | ---: |
| Keyboard, 125 ms holds | 214.83 s | 1.15 m | 110.38 s | 1.25 m |
| Keyboard, 100–167 ms holds | 214.72 s | 1.27 m | 110.53 s | 1.32 m |
| Gamepad, 125 ms holds | 223.02 s | 0.37 m | 114.00 s | 0.37 m |

All six runs finished without recovery, chassis impacts or fully airborne ticks. All stopped and reversed. With the same 125 ms decision interval and forward preview, the original keyboard mapping left Silver Summit at 626.82 m.

### M7 timing results

Two 1920×1080 Release tours with `--capture --tour --playtest keyboard --stream-study` produced identical lap reports to the keyboard highlight captures. These runs include sound synthesis and HUD rendering. The Windows output device was checked separately with five seconds of stereo output. The keyboard pilot finishes in a different number of ticks from the M6 automatic driver.

| Run | Median | p99 | Worst | Over 16.67 ms | Over 25 ms | 244 m crossing |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| First | 12.17 ms | 15.43 ms | 73.66 ms | 36 / 19,992 | 17 | 16.05 ms |
| Repeat | 12.01 ms | 15.34 ms | 54.08 ms | 13 / 19,992 | 2 | 15.76 ms |

Occasional long frames remain unresolved. The repeat added `gc_pause_ms` to measure .NET stop-the-world time directly. Both frames above 25 ms occurred between section changes on Silver Summit, at 79.18 m and 158.86 m. Neither recorded a GC pause. The longest of the 107 section changes in that run took 18.96 ms.

### Measuring frame time

Play and `--stream-study` use the same native rendering settings. Play requests VSync and targets 60 Hz. The default hidden study runs uncapped and renders after each pair of physics steps, including the braking run. See [Pacing at 60 Hz](#pacing-at-60-hz) for the visible comparison. Vulkan validation is enabled for normal captures. Add `--validate` to enable it in play or the timing study.

Use `simulation_ms + draw_ms` in `frames.csv` to measure uncapped work. The clock starts after loading, collision warmup and lap setup, before the first pair of driving ticks. `draw_ms` includes waiting for a free frame slot, recording commands, the HUD and presentation. It excludes the intentional `buffer_ms` hold. For paced runs use `interval_ms`, which includes both waits and measures successive returns from presentation. The optional GPU columns report an earlier submission from a completed slot, keyed by `gpu_sequence`. They overlap CPU work and should never be added to the frame time. The stream study writes the timing CSV after the run.

## World bounds

[Landscape](ForestClearing.Landscape.cs) builds at least 2,048 m by 2,048 m of distant scenery from a seeded elevation field and a recessed road mesh. The [stage](ForestClearing.Stage.cs) streams the detailed 64 m wide corridor, with matching collision geometry over the full course. The car recovers beyond 12 m from the centerline. The mountain backdrop has no collision. The [handling model](../../docs/Aurelian/forest-clearing.md#handling-and-verification) remains arcade-style.

## Moving shadows and tree detail

The old 6.5 cm near plane covered both the forest clearing and a 3.2 km mountain view. On the long projection, tiny lens changes were enough to make reconstructed receivers on the car and rocks fail the shadow depth test. The mountain chase camera now starts at 75 cm and the hood camera at 35 cm. Short views retain the original near plane. Directional shadows fit the widest chase angle throughout speed zoom, so changing the lens no longer changes the world size of each shadow texel. The fit still expands for a wider view.

On a moving camera, flattening an entire fir's leaf fans together moved the needle texture across the crown. Stage trees now retain their authored fans. Built-in Midori trees use two lighter levels of bark geometry, which discard whole disconnected strips below 0.10 and 0.36 square metres of surface area. The renderer selects those levels by estimated projected error. Custom tree catalogs keep their authored levels.

The [stage](ForestClearing.Stage.cs) streams three sections of small plants, five of trees and ten of road banks on either side of the current 48 m section. This lets the cheap skyline extend beyond the trees without expanding the dense verge. The tree horizon still has a finite edge, especially across open slopes.

### Reproduce the camera comparison

Run from the repository root after preparing the normal driving assets. The measurement script uses Python, Pillow and NumPy. Use a fresh output directory per route and version.

```powershell
dotnet build Games/MountainPass -c Release
.\mountain-pass.cmd --capture --camera-study --output artifacts/local/forest/camera
python tools/aurelian-forest/measure-camera.py artifacts/local/forest/camera
```

The study holds the pose and wind time fixed and restarts temporal history for each image. At seven Silver Summit section boundaries it compares the normal view to full detail, then advances only the resident window. At 244 m and 3,028 m it also takes 25 single-frame samples with the vertical field of view increasing by 0.00008 radians per sample. This deliberately exposes instability before temporal accumulation can hide it.

The counts below use absolute differences over 20 levels in 8-bit grayscale PNGs at 1920 × 1080. Zoom rows give the largest count between consecutive samples. The detail and streaming rows sum the upper 460 rows at each site, which include the skyline and other scenery as well as trees.

| Comparison | Before | Updated |
| --- | ---: | ---: |
| Zoom at 244 m, whole frame | 48,114 | 19,915 |
| Zoom at 244 m, rear hatch region | 4,557 | 75 |
| Zoom at 3,028 m, whole frame | 118,355 | 19,531 |
| Zoom at 3,028 m, rear hatch region | 3,345 | 92 |
| Automatic versus full detail, seven sites | 206,376 | 55,630 |
| Adjacent windows, seven sites | 31,687 | 6,592 |

The section change at 100 m fell from 10,046 to 1,612 changed pixels. At 52 m the new tree horizon crossed a more visible patch of hillside and the count went from 1,001 to 2,212. These are sensitivity measurements. They include real silhouette motion during zoom and do not measure the frequency of pops in ordinary play.

The updated Silver Summit `--capture --stream-study` run completed 13,379 frames and 72 window changes. Median simulation plus draw was 17.71 ms, p95 was 36.30 ms and 9,069 frames exceeded 16.67 ms. The RTX 3070 graphics clock varied between 780 and 2,010 MHz during sampling. A sustained low-clock interval coincided with slow frames. This run missed the 60 Hz target. A matched-clock comparison would be needed to separate the additional rendering cost from machine load and clock variation. The timing results below predate these changes.

## Pacing at 60 Hz

Mountain Pass solo and two-Piper play use a 60 Hz deadline grid. The game waits before polling input, requests a swapchain image without blocking, then runs physics and submits the scene and HUD through the existing two frame slots. When CPU work finishes early, the just-in-time buffer holds the swapchain copy until 5.56 ms after the scheduled start. On Silver Summit this hold took a median 2.22 ms while the GPU was already working. Late frames skip the hold. A full period late resets the grid. This adds no queued frame of controls. Windows uses a per-instance high-resolution timer. No system timer resolution, driver profile or power setting changes.

Use `--unpaced` to disable the limiter while keeping VSync. The ordinary hidden `--capture --stream-study` remains uncapped. Add `--visible` to replay it with the live game's swapchain and limiter. For a short live comparison, the race study runs 1,800 frames with both drivers, audio and controls active, then closes. The local CSV includes the countdown, remote readiness and contact indicator.

```powershell
dotnet build Games/MountainPass -c Release
.\mountain-pass.cmd --capture --pacing-study --switch-visibility --output artifacts/local/pacing/fifo
.\mountain-pass.cmd --capture --stream-study --visible --output artifacts/local/pacing/summit
.\mountain-race.cmd --pacing-study --output artifacts/local/pacing/race
python tools/aurelian-forest/measure-pacing.py artifacts/local/pacing/fifo/pacing.csv --skip 30
python tools/aurelian-forest/measure-pacing.py artifacts/local/pacing/summit/frames.csv
python tools/aurelian-forest/measure-pacing.py artifacts/local/pacing/race/race-frames.csv
```

For optional clock correlation, start this in a second terminal before the run, stop it with Ctrl+C afterward, then pass `--clocks artifacts/local/pacing/clocks.csv` to the summary script. Use a separate file for each run. The script assumes a single GPU and matches each host UTC timestamp to the nearest local sample within 250 ms. GPU pass timestamps arrive from an earlier slot, so clock bands are approximate.

```powershell
nvidia-smi --query-gpu=timestamp,pstate,clocks.gr,clocks.mem,power.draw,temperature.gpu,utilization.gpu,clocks_event_reasons.sw_power_cap,clocks_event_reasons.sw_thermal_slowdown,clocks_event_reasons.hw_slowdown,clocks_event_reasons.gpu_idle --format=csv,nounits --loop-ms=100 -f artifacts/local/pacing/clocks.csv
```

### What changed on the RTX 3070

The short replay runs the same 214–314 m stretch six times, testing the three modes in forward and reverse order. Each pass starts from the same pose and wind phase and takes two physics steps per frame. `--switch-visibility` repeats all six passes visible, hidden, then visible on the same three-image FIFO swapchain. Use `--visible` instead for just the first six. The following comparison uses the last visible block at a median 1,995 MHz, 780 samples per mode after dropping the first 30 of each pass. Each interval ends when the host returns from presentation. These measurements do not establish monitor scanout timing or input latency.

| Mode | Mean FPS | p95 ms | p99 ms | Within 1 ms of 60 Hz | Median GPU ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Normal VSync | 70.15 | 16.02 | 16.10 | 18.21% | 13.23 |
| Pace frame starts | 60.00 | 17.17 | 17.99 | 96.41% | 13.08 |
| Pace starts, request image early and buffer the copy | 60.00 | 16.94 | 17.12 | 100% | 13.11 |

Across all three blocks, the buffered passes within the 1,900 MHz and higher band landed within 1 ms **99.44%** of the time. That fell to **81.39%** at 1,200–1,899 MHz. Both visible and hidden passes slowed down. In an earlier hidden mailbox run the card spent time at 780 MHz and 91% utilization, drawing about 65 W with no sampled power-cap or thermal slowdown. The driver also reported the idle reason in fast and slow live frames. Window visibility and that flag alone are poor predictors. The trigger for the clock policy remains unresolved. Buffering can absorb variation in submission time while the GPU has headroom. It cannot make a 29 ms GPU frame fit into 16.67 ms.

The **full visible Silver Summit** run used native 1920×1080, wind, the stabilized shadow fit and the extended tree and terrain windows. All 13,379 frames averaged **59.92 FPS**, p95 **16.93 ms**, p99 **17.27 ms**, with **98.88%** within 1 ms. The p95 interval between completed GPU timestamps was 17.40 ms. Of 47 host intervals over 20 ms, 44 occurred during the first 150 frames. Two exceeded 25 ms, one on launch and one at the first of 72 section changes (52 m). The lap JSON and hood PNG matched the preceding visual build byte for byte.

### Two live Pipers

Before warming the dynamic chassis pair, unpaced and buffered races both stalled around 35–40 m. The buffered run saw three 28–36 ms intervals there. The GPU slot wait was under 0.03 ms on all three. The existing warmup covered only a box hitting terrain. The race now runs box-to-box sideswipes in that same throwaway physics world before play.

| Race after green | Frames | Mean FPS | p95 ms | p99 ms | Worst ms | Over 25 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Unpaced, terrain warmup | 1,652 | 77.19 | 14.82 | 16.00 | 33.28 | 2 |
| Buffered, terrain warmup | 1,654 | 59.98 | 17.08 | 18.24 | 35.47 | 3 |
| Buffered, both warmups | 1,654 | 60.01 | 16.97 | 18.06 | 22.90 | 0 |
| Buffered, both warmups, repeat | 1,658 | 60.03 | 17.12 | 18.28 | 22.06 | 0 |

Each recording covered 1,800 live frames including link and countdown. The table starts at the first positive race tick. The contact indicator was lit for 136 and 139 frames in the last two runs, with maxima of 18.57 and 18.63 ms during those windows. Neither recorded the remote lag indicator. With startup included those runs averaged **58.64 and 58.54 FPS**, with worst intervals of **69.37 and 67.73 ms**. The first frame and remote handshake can stall on the CPU, and the GPU also took over 25 ms per frame early in the countdown. These were short races on loopback with audio enabled. Only the solo replay covered a full stage.

### Startup and the countdown

The previous two-Piper runs included 69.37 and 67.73 ms starting frames. The longest two stalls occurred with the race clock stopped, on entry and when the peer became ready. For the 69.37 ms frame the GPU slot wait was 0.02 ms and presentation took 0.11 ms. The GPU also ran slowly for the first part of the countdown. The normal pacing buffer had no time left to absorb either kind of delay.

The loading phase now pumps the real session until Piper 07 has acknowledged readiness and supplied driving input. The world renders offscreen with the HUD and wind. The game looks for six consecutive GPU samples below 16.67 ms, with a 2.5 second limit on GPU warmup. The link has its own timeout. The first swapchain copy shows the stationary grid, then the frame pacer schedules the next copy one period later. The physics tick stays at zero with all 360 countdown ticks intact during preparation.

Each row covers 1,800 live 1080p frames on the RTX 3070, including every countdown frame. Timings start after the stationary grid is presented. The load times below account for that presentation separately.

| Silver Summit run | First interval | Mean FPS | p95 | Worst | Over 25 ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Before grid preparation | 69.37 ms | 58.64 | 19.51 ms | 69.37 ms | 28 |
| Release, cold cache | 19.32 ms | 60.00 | 17.10 ms | 23.38 ms | 0 |
| Release, cached | 18.91 ms | 60.00 | 16.96 ms | 23.79 ms | 0 |
| Dev, two edits during the race | 17.43 ms | 60.00 | 17.14 ms | 21.90 ms | 0 |

With stage assets already installed, elapsed wall time from launch to the first timed frame went from **28.57 s to 7.43 s**. The cold run compiled 37 shaders. The repeat reused all 37. The cold and cached initial swapchain copies took 16.80 and 16.70 ms. Each run recorded 180 frames before the first positive race tick. These are host measurements on loopback with audio, not display scanout times.

The fully unoptimized dev build averaged 27.20 FPS. Keeping the engine optimized brought it to 46.57 FPS. Moving the per-vertex rigid transform to [NativeModel3DBatch](../../src/Aurelian/Aurelian.Graphics/Vulkan/Native3D/Native3DContracts.cs) brought it to 60.00 FPS with the car poses and steering logic still editable. The host title changed from `DEV 0` to `LIVE 1` at stage tick 271 and back to `DEV 2` at tick 871 under the same PID. The SDK reported 541 ms and 67 ms to apply the two edits. Those durations overlap the running game.

Run `.\mountain-race.cmd --pacing-study` twice with distinct `--output` directories to compare launch timings. The log reports shader hits and first present cost. Check `loading.png` for the Windows card and `race-frames.csv` for the countdown and race.

## M6 reference run before frame-time tuning

Both routes completed a 120 Hz automatic drive without chassis contacts or fully airborne ticks. The 30 fps highlights run and the timing study produced byte-identical `lap.json` reports for each stage.

| Route | Distance | Climb / descent | Time | Peak speed |
| --- | ---: | ---: | ---: | ---: |
| Silver Summit | 3,499.7 m | 179.6 / 138.1 m | 3:38.983 | 90.0 km/h |
| Amber Hollow | 1,700.7 m | 48.4 / 158.4 m | 1:51.808 | 88.0 km/h |

The local 1920×1080 Vulkan study sampled 20,327 frames. Times below add `simulation_ms` and `draw_ms` in `frames.csv`. Ordinary frames exclude the first frame of each stage, section changes and the frame immediately following each change. Stage loading and video recording are outside these timings.

| Route | Ordinary median | Change median | Change p95 | Worst change |
| --- | ---: | ---: | ---: | ---: |
| Silver Summit | 16.33 ms | 18.99 ms | 21.74 ms | 59.45 ms |
| Amber Hollow | 16.12 ms | 18.25 ms | 22.12 ms | 22.89 ms |

The 16.67 ms budget was exceeded on 93 of 107 changes. One exceeded 25 ms, at 244 m on Silver Summit. That frame spent 48.54 ms in renderer preparation and recording. The first Silver Summit frame took 56.16 ms. The process peak working set reached 5,247 MiB during the two-stage run, measured separately from GPU memory.

## Frame-time tuning

The updated Release build completed the same 1920×1080 tour with byte-identical `lap.json` reports. It kept the native resolution, cutout shadows, wind, lighting, HUD and foliage density. The table includes every sampled driving frame, including the first pair of physics ticks, all section changes and their following frames.

| Run | Median | p95 | p99 | Worst | Frames over 16.67 ms | Changes over 16.67 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| M6 baseline, both routes | 16.25 ms | 19.04 ms | 19.94 ms | 59.45 ms | 8,617 / 20,327 | 93 / 107 |
| Updated Silver Summit | 12.05 ms | 14.02 ms | 14.95 ms | 21.32 ms | 11 / 13,379 | 5 / 72 |
| Updated Amber Hollow | 11.62 ms | 14.46 ms | 15.13 ms | 18.86 ms | 4 / 6,948 | 1 / 35 |
| Updated, both routes | 11.91 ms | 14.27 ms | 15.05 ms | 21.32 ms | 15 / 20,327 | 6 / 107 |

Silver Summit at 244.30 m took 16.38 ms, including 6.07 ms preparing and recording the renderer. The slowest frame was at 156.66 m between changes. The slowest section change took 19.88 ms at 1,012.14 m. These are local throughput measurements. The timing study does not establish a locked 60 Hz on a display.

- Each shadow cascade now skips leading and trailing instances outside its light frustum. Sorting placements along each road section keeps nearby casters together. Bounds include wind displacement.
- The car renderer reuses CPU vertex storage after copying the previous pose into the available GPU frame slot. Full garbage collections during Silver Summit fell from 75 to 6 in successive runs with this change.
- Mountain Pass pays for optimized .NET compilation up front and exercises BEPU sweeps and uneven contact patches in a disposable world during loading. The player initializes both rendering slots before advancing its clock.
- The M6 baseline used Vulkan validation. The updated timing run used the normal player configuration with validation off. Use the standard capture command above to check the validated rendering path.
