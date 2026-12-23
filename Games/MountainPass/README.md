# Mountain Pass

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

### Driving Mountain Pass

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

Play and `--stream-study` use the same native rendering settings. Play requests VSync. The study runs uncapped and renders after each pair of physics steps, including the braking run. It measures throughput on the local GPU. It cannot measure monitor delivery or input latency. Vulkan validation is enabled for normal captures. Add `--validate` to enable it in play or the timing study.

Use `simulation_ms + draw_ms` in `frames.csv` to compare against 16.67 ms. The clock starts after loading, collision warmup and lap setup, before the first pair of driving ticks. `draw_ms` includes waiting for a free frame slot, recording commands, the HUD and presentation. The optional GPU columns report an earlier submission from a completed slot, keyed by `gpu_sequence`. They overlap CPU work and should never be added to the frame time. Screenshot encoding and CSV output are outside the measurements.

## World bounds

[Landscape](ForestClearing.Landscape.cs) builds at least 2,048 m by 2,048 m of distant scenery from a seeded elevation field and a recessed road mesh. The [stage](ForestClearing.Stage.cs) streams the detailed 64 m wide corridor, with matching collision geometry over the full course. The car recovers beyond 12 m from the centerline. The mountain backdrop has no collision. The [handling model](../../docs/Aurelian/forest-clearing.md#handling-and-verification) remains arcade-style.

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
