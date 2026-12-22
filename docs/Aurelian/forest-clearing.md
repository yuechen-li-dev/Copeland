# Forest clearing

Run `forest.cmd` from the Copeland checkout on Windows. WASD moves the camera at walking height. Arrow keys turn and tilt. L cycles through eight sun directions, R restores the opening shot and light, and Escape closes the window. This is an inspection camera with a bounded range. It follows the terrain and can pass through rocks and trunks.

## M7 Mountain Pass

The [driving guide](../../Games/MountainPass/README.md#driving-mountain-pass) covers progressive keyboard steering, gamepad controls, braking cues and live sound. Use the [handling playtests](../../Games/MountainPass/README.md#m7-handling-playtests) to run both stages with simulated controls and record highlights with synchronized engine and tire audio.

Launch `mountain-pass.cmd` to drive Silver Summit. Press N to load Amber Hollow. Follow the [starter guide](../../Games/MountainPass/README.md) to change the terrain, tree catalog, weather, road and surface runs. Both stages use the same [game project](../../Games/MountainPass/MountainPass.csproj) and support the earlier capture, replay and streaming tests.

## M5 mixed-surface rally

Run `rally.cmd` from the checkout. Press W to start or Tab to watch the test driver. The [driving controls](#m3-forest-drive) still apply. Left Shift locks just the rear wheels. Space brakes all four wheels. C switches between the hood and a chase camera that looks farther ahead at speed and filters suspension movement. H toggles the HUD. R recovers on the road with the clock running. Home restarts.

The HUD shows speed, gear, revs, surface, time, progress and elevation. Watch for the next surface within 120 m. The first change is from asphalt to gravel at 384 m. Slow down for grass at 672 m and try the hood view on the rutted dirt at 816 m.

### Tune a route

Edit [mixed.json](../../tools/aurelian-forest/mixed.json) or pass `rally.cmd --surfaces my-surfaces.json`. Pair it with `--road` for a [custom stage](#author-a-stage). Each entry has a `Start` in horizontal metres and a `Surface` of `Asphalt`, `Gravel`, `Grass` or `Dirt`. Begin at zero and use strictly increasing multiples of 48 before the finish. A run continues until the next entry or the end. The renderer preloads the route's ground materials when preparing the first window.

The [surface recipe](../../Games/MountainPass/ForestClearing.Surfaces.cs) controls ground materials, grass planting, undulations and ruts. The renderer and suspension use the same triangles. Each wheel independently samples the road and blends onto grass at the shoulder. The HUD names the surface under the chassis center. The first launch adds two 2K texture sets to the [drive assets](#drive-assets-and-verification). [Asphalt 02](https://polyhaven.com/a/asphalt_02) and [Grass Ground](https://polyhaven.com/a/grass_ground) are [CC0](https://polyhaven.com/license). The [source lock](../../tools/aurelian-forest/surfaces.json) pins each map by URL, length and SHA-256.

### Handling and verification

[RaycastCar3D.Drive](../../src/Aurelian/Aurelian.Physics3D/RaycastCar3D.cs) adds a [five-speed automatic](../../src/Aurelian/Aurelian.Physics3D/RallyDrive3D.cs) with reverse, a torque curve and a brief torque reduction on shifts. Each tire has a shared grip budget for acceleration, cornering and braking. The presets are arcade tuning. Engine speed follows chassis speed through the selected ratio. There is no independent wheel inertia or clutch simulation. Mountain Pass synthesizes engine sound from this drivetrain. The earlier rally launcher remains silent.

The [BEPU braking test](../../tests/Integrations/Aurelian.Physics3D.Bepu.Tests/RallyDriveTests.cs) starts the same 1,120 kg car at 50 km/h on level ground, then applies full brake until speed drops below 0.2 m/s. The coast test releases the throttle for one second.

| Surface | Grip | Rolling resistance | Coast speed | Stop distance |
| --- | ---: | ---: | ---: | ---: |
| Asphalt | 1.13 | 0.014 | 12.73 m/s | 10.56 m |
| Gravel | 0.79 | 0.046 | 12.44 m/s | 12.39 m |
| Dirt | 0.63 | 0.073 | 12.19 m/s | 15.55 m |
| Grass | 0.46 | 0.105 | 11.90 m/s | 21.31 m |

```powershell
.\rally.cmd --capture --physics-only --output artifacts/local/forest/mixed-check
.\rally.cmd --capture --output artifacts/local/forest/mixed-views
.\rally.cmd --capture --stream-study --output artifacts/local/forest/mixed-timing
.\rally.cmd --capture --sequence --output artifacts/local/forest/mixed-film
python tools/aurelian-forest/replay.py artifacts/local/forest/mixed-film
```

The driver previews bends and surface changes up to 96 m ahead. It finished the 3,499.7 m course in 218.983 simulated seconds at 120 Hz with a peak of 90.0 km/h, 0.31 m maximum centerline error, no chassis contacts and no fully airborne ticks. See `profile.png` for the surface map and `lap.json` for splits, distance by surface, suspension displacement and ticks with different front and rear left contacts. Rendered runs also write `stage.csv` with gear, rpm, left tire grip and rear left lateral speed. The sequence already includes the live HUD and needs about 56 GB of free space before encoding. Keep `stage.cmd` for the original gravel benchmark.

### Mixed-stage frame times

The local 1920×1080 Vulkan timing run sampled 13,379 frames at 60 frames per simulated second. Adding simulation, drawing and presentation time gives the following results. The first simulation frame took 57.61 ms at the start line and is listed separately.

| Sample | Frames | Median | 95th percentile | Worst |
| --- | ---: | ---: | ---: | ---: |
| Ordinary | 13,234 | 13.37 ms | 14.91 ms | 20.52 ms |
| Section change | 72 | 16.39 ms | 18.89 ms | 23.08 ms |
| Immediately following | 72 | 12.63 ms | 14.33 ms | 16.25 ms |

Of 72 changes, 25 exceeded 16.67 ms. The HUD progress bar rounds to whole logical pixels because the Vulkan analytic shape cache keys include the exact width. With fractional widths the 4,096-entry cache filled three times and caused 320–339 ms stalls on ordinary frames. The same three frames took 13–15 ms to draw and present with the 210 visible widths. Use the [timing procedure](#verify-and-record) below to repeat the check.

## M4 forest rally

Run `stage.cmd` from the Copeland checkout. The stage uses the [drive assets](#drive-assets-and-verification) and [controls](#m3-forest-drive) below. Press W to start the clock or Tab to have the test driver run the entire course. The window title shows simulated elapsed time, elevation, speed and distance. C toggles the hood view. R recovers at the nearest station with the clock running. Home resets the stage. Crossing the finish on the road freezes the time and applies the brakes.

The [stage definition](../../tools/aurelian-forest/stage.json) traces 3,499.7 horizontal metres on a 6.6 m gravel road. The three switchbacks connect four traverses with 179.6 m of climbing and 138.1 m of descending. The high point is 115.3 m above the start, near the second kilometre. Maximum grades approach 15% in both directions. The gates mark the timing lines and paired roadside boards mark each kilometre.

### Author a stage

Copy the JSON and run `stage.cmd --road path/to/route.json`. The knots are Y-up metre coordinates. Use an open line with knots roughly 10 m apart, including a level start and finish. Keep its width near the default for the included shoulder and bank layout. [RoadPath3D](../../src/Integrations/Aurelian.NativeComposition/RoadLoop3D.cs) clamps the ends. [RoadCorridor3D](../../src/Integrations/Aurelian.NativeComposition/RoadCorridor3D.cs) extends the endpoint tangents for staging and braking. The corridor sweeps 32 m on each side of the centerline. Keep bend radii comfortably above that distance and nonadjacent stretches more than 64 m apart. The mesh builder checks local folds. It cannot detect arbitrary self-intersections.

The [stage generator](../../Games/MountainPass/ForestClearing.Stage.cs) builds 48 m sections. Their one-metre rows use identical edge samples and normals across seams. Plants anchor on the actual triangles. The physics world holds the complete 345,600-triangle road and banks plus 4,383 trunk capsules. This is a road corridor with automatic recovery beyond 12 m from the route. It doesn't include a traversable landscape between the switchbacks.

### Streaming the forest

The renderer draws a window of up to seven sections. The CPU keeps that window and its two neighbours, sharing placements where they overlap. All five timing markers stay resident. The previous window is available immediately when reversing. A worker plants the next section and packs transforms, normal matrices and culling candidates. If preparation runs late, the current window can cover up to 32 m beyond a seam. A longer delay, cold start or jump beyond the cache can still require a wait.

Use one [NativeStaticStream3D](../../src/Aurelian/Aurelian.Graphics/Vulkan/Native3D/NativeStaticStream3D.cs) per static world. Prepare each immutable window on a worker and supply the resulting set as `Native3DScene.Instances`. Adjacent windows share temporal history. Keep all visible placements fixed and swap sections outside the camera and shadow ranges. Reset history on camera cuts. The [grouped Vulkan path](../../src/Aurelian/Aurelian.Graphics/Vulkan/Native3D/VulkanRetainedModels3D.Stream.cs) reuses capacity across groups. Only the frame slot whose fence has completed receives new data. The other slot refreshes on its next use. LOD history is cleared when the candidate order changes. Small terrain meshes use mapped buffers to avoid synchronous staging transfers.

### Verify and record

```powershell
.\stage.cmd --capture --physics-only --output artifacts/local/forest/stage-check
.\stage.cmd --capture --output artifacts/local/forest/stage-views
.\stage.cmd --capture --stream-study --output artifacts/local/forest/stage-timing
.\stage.cmd --capture --sequence --output artifacts/local/forest/stage-film
python tools/aurelian-forest/replay.py artifacts/local/forest/stage-film
```

The first two commands run the same 120 Hz simulation. The test driver aims 8 m ahead and adjusts its speed for bends over the next 22 m. It supplies steering, throttle and brake inputs. The reference run took 228.058 simulated seconds with 0.19 m maximum centerline error and no chassis contacts or fully airborne ticks. Both commands write `lap.json` and `profile.png`. The second renders every 24 ticks with Vulkan, writes `stage.csv`, a hood view and chase stills about every 200 m.

The timing study renders every two physics ticks without chase-camera readbacks. That gives 60 samples per simulated second. It runs as fast as the machine allows. In `frames.csv`, `change` identifies the first frame of each window. Check the following frame too, since two frame slots are in flight. `simulation_ms` measures the simulation interval and `draw_ms` includes camera and car updates, rendering and presentation. `prepare_ms` and `slot_wait_ms` are components of renderer time. The console excludes individual PNG captures from the timing summary. Keep video recording off for performance runs.

On an RTX 3070 at 1920×1080, the original every-24-tick capture measured 69.0 ms median and 158.3 ms worst render plus present at section changes. An instrumented baseline reproduced the hitch at 74.4 ms median and 163.8 ms worst. After caching, the same route measured 11.2 ms median, 15.3 ms p95 and 16.0 ms worst across all 72 changes. The following frames measured 8.0 ms median, excluding two screenshots. These are local measurements with a hidden window and VSync off. The native `--rendering-r2` proof compares streamed pixels against direct draws while changing group sizes, reversing windows and switching before both slots are populated.

In the denser `--stream-study` run, the renderer spent more time waiting for the previous submission to finish. Across 13,863 frames, median render plus present was 12.7 ms on ordinary frames, 15.6 ms on changes and 11.8 ms on the following frames. Including the two physics ticks, 19 of 72 changes exceeded 16.67 ms, with a maximum of 23.24 ms. The only combined sample above 25 ms was the initial simulation frame at the start line (53.43 ms). The study checks delivery through the native swapchain, without measuring physical display or manual input latency.

The optional sequence command produces a 1920×1080 RGBA frame every four ticks, including three seconds of braking. Allow 58 GB for `lap.rgba` plus room for the MP4. The replay script requires FFmpeg with libass and libx264. It burns the recorded telemetry and elevation profile into `stage.mp4` at 30 fps. This overlay is specific to the exported replay. The raw capture has no audio. The script keeps the source frames.

## M3 forest drive

Run `drive.cmd` from the checkout, or `forest.cmd --drive`. This starts in manual mode with a chase camera. The window title shows speed and distance along the route. The original `forest.cmd` still opens the brush editor.

| Control | Action |
| --- | --- |
| W / S or up / down | Accelerate or reverse. Opposite input brakes first |
| A / D or left / right | Steer with speed-sensitive lock |
| Space | Brake |
| C | Switch chase and hood cameras |
| R / Home | Return to the nearest road point or the start |
| Tab | Toggle the test driver. Steering or pedal input returns to manual control |
| Escape | Close |

Edit [road.json](../../tools/aurelian-forest/road.json) or pass `drive.cmd --road <file> --terrain <recipe>`. The road is a closed Catmull–Rom loop. Give at least four distinct knots in order without repeating the first point. X and Z are horizontal metres. Y sets the road elevation. Use broad bends and gentle grades. The route and shoulders must fit within ±38 m. This single grid cannot represent overpasses.

[RoadLoop3D](../../src/Integrations/Aurelian.NativeComposition/RoadLoop3D.cs) projects terrain samples onto the centerline. The demo shapes the existing relief into a 6.2 m wide road with a 1.8% crown, a 1.1 m material transition and a 5 m earthwork transition. The driving scene reserves the two terrain layers for gravel and leaf litter. It uses the editor's relief at reduced amplitude and its planting density to seed the verge. It scatters a separate roadside forest with space for the road. The collision mesh comes from the same indexed terrain as the rendered ground. All 127 trunks in the included route have capsule proxies. Grass, branches and shrubs are cosmetic.

[RaycastCar3D](../../src/Aurelian/Aurelian.Physics3D/RaycastCar3D.cs) applies forces to a dynamic 1,120 kg box at 120 Hz using the existing BEPU adapter. Four rays supply spring and damping loads. Steering changes the front contact directions. Combined lateral and longitudinal tire forces are capped by the normal load times grip. The forest shoulder has less grip than the road. The visible wheels follow suspension travel, steering and rolling speed. This is an arcade model with a shared steering angle and simplified traction. It has no gearbox, wheel inertia model or damage simulation.

### Drive assets and verification

The first drive also requires Node.js for the offline mesh decoder. [drive.py](../../tools/aurelian-forest/drive.py) verifies the [source lock](../../tools/aurelian-forest/drive.json), expands the [tevy rally car](https://tevy.dev/models/rally-car) with [meshoptimizer](https://github.com/zeux/meshoptimizer/tree/v0.24/js), and prepares [Poly Haven Gravel Road](https://polyhaven.com/a/gravel_road). Both art assets are CC0. The model uses the 17,770-triangle LOD1 and its original wheel pivots. The adapter preserves the geometry and base material factors, substitutes opaque tinted glass and leaves out the KTX2 tire normal and body AO maps. Aurelian adds the hatch artwork and rear-window number. The decoded GLB and textures are local build products. No Node.js or network connection is needed for a prepared drive.

```powershell
.\drive.cmd --capture --physics-only --output artifacts/local/forest/physics
.\drive.cmd --capture --output artifacts/local/forest/lap
```

The first command verifies the simulation without opening Vulkan. The second renders the same lap and writes hood and chase frames plus `lap.json`. Add `--sequence` for a 1920×1080 raw RGBA8 sequence at 30 fps (about 3.8 GB for this lap). Encode with `ffmpeg -f rawvideo -pixel_format rgba -video_size 1920x1080 -framerate 30 -i lap.rgba -pix_fmt yuv420p -c:v libx264 lap.mp4`.

The test driver follows a point 4.8 m ahead using throttle, brake and steering only. On the checked-in loop it covered 127.07 m in 15.29 simulated seconds, peaked at 34.68 km/h and stayed within 0.52 m of the centerline. The chassis recorded zero contacts and the four wheels never all lost contact together. The post-lap check measured 0.008 m/s after braking and −2.49 m/s after reverse input. These are simulation results, independent of capture throughput.

## M2 terrain authoring

Select a brush and click once per stamp. The wheel sets its radius from 0.4 to 6 m. The title bar shows the tool and radius. Picking goes through plants and props to the ground. A stamp rebuilds the ground mesh and replays seeded planting, so a click can briefly pause the demo.

| Control | Action |
| --- | --- |
| 1 / 2 | Raise or lower the brush center by 22 cm with smooth falloff |
| 3 | Grade toward the height under the cursor |
| 4 / 5 | Paint the trail surface or mossy leaf litter |
| 6 / 7 | Clear or increase ground cover, keeping authored trees and props |
| Z | Undo one stamp from this session |
| P | Save a new timestamped JSON recipe under the capture output directory |
| B / F | Toggle the breeze or switch between automatic LODs and full detail |

The [opening recipe](../../tools/aurelian-forest/clearing.json) is an ordered list of stamps. Saves include the original list and subsequent edits. The input file stays intact. Load a saved file with `forest.cmd --terrain <path>`. Use `forest.cmd --capture --terrain <path>` for a deterministic still with a fixed wind pose. Add `--calm` for the undeformed scene or `--full-detail` for the original triangles.

[TerrainField3D](../../src/Integrations/Aurelian.NativeComposition/TerrainField3D.cs) takes the lower XZ corner, cell counts, spacing and an initializer. Height, material weight and planting density share one grid. Queries interpolate along the same diagonal as the rendered triangles. A stamp can set a grade, add relief and paint either mask independently. Strength and hardness range from zero to one. Hardness controls the fraction of the radius receiving full weight.

```csharp
var field = new TerrainField3D(new(-20), 200, 200, .2f,
    (x, z) => new TerrainSample3D(.1f * MathF.Sin(x), Blend: .6f));
field.Stamp(new(0, 0, 4, Grade: 0, Blend: 0, Density: 0, Hardness: .65f));
var floor = field.Mesh("floor", tileSize: 2.65f);
var patch = new NaturePatch3D(field.Height);
```

The [terrain material](../../src/Integrations/Aurelian.NativeComposition/TerrainMaterial3D.cs) blends [Forest Ground 03](https://polyhaven.com/a/forrest_ground_03) and [Forest Leaves 02](https://polyhaven.com/a/forest_leaves_02) per pixel. Vertex alpha is the cover weight. Two sRGB albedos, two linear tangent-space normal maps and a texture packing two AO/roughness pairs share the five existing surface bindings. Both nonmetallic layers use the same tiling UV set.

## Foliage detail and wind

`NaturePatch3D.GrassClump(..., prepareLods: true)` generates arched blades, straight silhouettes with the same tips, and a sparser set of wider blades. The clearing uses 78, 26 and 13 triangles per tuft. Douglas fir and maple leaf fans have an additional perimeter-preserving level. The GPU selects prepared indices by projected error with hysteresis. The budget of 5.5 pixels is a tuning estimate. Raster shadows draw full detail to include off-camera casters.

Set `ModelMaterial.WindFlexibility` to the horizontal bend per metre above the root, with `WindLimit` in metres. Supply `graphics.Renderer.Wind = new FoliageWind3D(new(.78f, -.34f), seconds)` every simulation frame. The XZ vector length sets strength up to one. Current and previous wind drive vertex motion vectors. The cutout pass evaluates the same gust for moving shadows. Culling spheres include the full bend limit. Trunks stay rigid. The grouped raster path handles both wind and terrain. Ray shadows, visibility-buffer rendering and bindless decals are outside this profile. Enable cutout shadows when using wind with raster shadows.

On the RTX 3070 at 1920×1080, the opening view submitted 3,884,063 visible geometry triangles at full detail and 3,499,341 with LOD selection. Of 28,000 visible draw commands, 3,362 used level 1 and 1,790 used level 2. The moving breeze measured 14.82 ms median GPU frame time over 96 timed samples, excluding authoring and capture costs.

```powershell
.\forest.cmd --capture --terrain-study --output artifacts/local/forest/m2editor
.\forest.cmd --capture --wind-study --output artifacts/local/forest/m2wind
```

The first check paints, raises and clears a projected point, reloads a saved recipe and requires pixel-identical undo. The second compares submitted triangles and converged wind poses. Add `--sequence` to the wind study for 120 raw RGBA8 frames at 1920×1080, 30 fps, under `wind.rgba` (about 1 GB).

## Build and capture

The first run needs the Aurelian .NET 10 build dependencies, Vulkan with the Khronos validation layer, the repo's DXC and SPIR-V toolchain, Python with NumPy, Rust with Cargo and a working native linker. Building the graphics proof also uses its existing sibling project references. The first preparation downloads the pinned Midori source archive and selected Poly Haven files. All downloads, compiled tools, generated models and captures live under the ignored `artifacts/local/forest/` directory. Playing a prepared build requires no network, Python or Rust.

To rebuild from changed sources or recipes, run these commands from the repo root.

```powershell
$proof = 'tools/Aurelian.GraphicsProof/bin/Release/net10.0/Aurelian.GraphicsProof.dll'
dotnet build tools/Aurelian.GraphicsProof -c Release
python tools/aurelian-forest/prepare.py $proof
dotnet $proof --forest
```

The last command renders `clearing.png`, `floor.png`, `canopy.png` and `evidence.json` in `artifacts/local/forest/captures/`. It opens a hidden Vulkan window and waits for validation. For a controlled comparison use the same scene, camera, sample count and exposure.

```powershell
dotnet $proof --forest --no-cutout-shadows --output artifacts/local/forest/no-cutout
dotnet $proof --forest --control --output artifacts/local/forest/control
dotnet $proof --forest --sun-study --output artifacts/local/forest/study
```

The first comparison disables both masked shadow draws and wind. Use a calm reference for comparison. The second uses the default lighting and omits the environment and masked shadows. The study renders eight previews at 640×360. The final view uses angle 2, which catches the flowers and the bend in the trail while keeping the large trunks in shade. The environment is a two-band sky and ground radiance distribution filtered by Aurelian. Using this instead of the default hemisphere approximation removed the pale grazing highlights on rough bark and blades. The atmosphere integrates directional shadow visibility through height fog.

## M1 lighting measurements before terrain editing and wind

On the RTX 3070 at native 1920×1080 the scene contained 13,042 resident instances, including 1,785 masked instances and 7,475,628 source triangles in total. Median GPU frame times in milliseconds came from 31 timed samples per stationary camera. Each profile ran separately.

| Camera | Default lighting | Morning without cutout shadows | Morning with cutout shadows |
| --- | ---: | ---: | ---: |
| Trail | 9.32 | 10.93 | 14.80 |
| Forest floor | 7.29 | 9.74 | 13.98 |
| Canopy | 9.03 | 11.85 | 15.73 |

On the trail, the directional shadow pass in the captured frame rose from 2.15 to 5.99 ms with leaf shadows. The leaves interrupt both direct sunlight and volumetric scattering, preserving shade on the trunks and casting broken light across the path. Treat shadow cost as a constraint before scaling to a larger forest. After adding the M2 ground layer, re-preparation reproduced all 18 delivery files on this machine. Use `forest.cmd --capture` to repeat the full three-view capture.

## Checking shimmer

The clearing opts into `Graphics3DSettings.StabilizeStaticCoverage` with a maximum history weight of 0.95. Run `forest.cmd --standard-taa` to compare the original temporal resolve interactively. The lighting, meshes, foliage density and cutout thresholds stay the same.

With a fixed camera, projection jitter can make a whole blade tip disappear for one frame. Its previous color still contributes to the pixel's average coverage. During a pan, the renderer reprojects history with a cubic filter and clips it to the local color range. When neighboring motion differs by half a pixel or more, the filter requires matching surface depth and gives the current frame more weight. A small jitter-corrected filter fills in newly visible pixels.

This path is for native-resolution temporal AA with an unchanged resident instance set. During wind the shader reprojects moving pixels and their immediate neighbors, keeping long accumulation only on stationary regions. Opaque model batches with stable temporal identities, including the car, use the moving resolve. Unidentified batches, motion snapshots, particles, transparency, refraction, local lights, dynamic diffuse lighting and ray reflections use the regular resolve. Reset history on a camera cut. Signal external lighting changes through `LightingRevision` or reset history explicitly.

Run the paired test after building the graphics proof. Omit `--save-crops` to skip the PNG sequences.

```powershell
.\forest.cmd --capture --stability --save-crops --output artifacts/local/forest/stability
```

The [stability test](../../Games/MountainPass/ForestClearing.Stability.cs) writes a `stability.json` and example frames to each of `standard/` and `coverage/`. After 48 warmup frames it measures 32 frames at 1920×1080. The table reports mean pairwise RMS differences in display luma on a 0–255 scale. Lower is steadier.

| Camera | Grass, standard → coverage | Leaves, standard → coverage |
| --- | ---: | ---: |
| Still, consecutive frames | 12.06 → 1.25 | 12.85 → 0.85 |
| Pan, aligned frames | 22.59 → 7.07 | 17.81 → 4.28 |
| Walk, opposite directions at matching positions | 19.36 → 15.77 | 13.55 → 9.16 |
| Wind, matching gust times on forward and reverse passes | 17.45 → 11.57 | 14.44 → 7.50 |

The pan shifts the projection by 1.5 pixels per frame and compares every second frame with an integer offset. The walk and wind tests each compare 15 matching pairs, so their scores also reflect directional trails. The wind test steps simulation time by 1/60 s with the camera still. The other tests disable wind. The test requires at least 75%, 45%, 10% and 10% reductions respectively in both foliage regions. It also requires at least 75% of the original neighboring-pixel contrast in the average aligned images. For the walk and wind it averages the contrast of each matched pair's mean. Wind retained 94% for grass and 78% for leaves.

## Reuse the library

The [preparation script](../../tools/aurelian-forest/prepare.py) writes a standard [static model manifest](static-assets.md). Load it with `ModelAssetCatalog.Load`. The scene keeps separate meshes for bark and cutout foliage. Use [NaturePatch3D](../../src/Integrations/Aurelian.NativeComposition/NaturePatch3D.cs) to register each mesh once and build a resident set. A density function returns a probability at an XZ site. Each layer has its own seed and fixed candidate stream. Editing the mask leaves the other sites alone.

```csharp
var patch = new NaturePatch3D((x, z) => 0);
patch.Register("fir", catalog.Model("fir").Current);
patch.Register("fern", catalog.Model("fern_02").Current, separate: true);
patch.Plant("fir", -3, 0, scale: .65f);
patch.Scatter(["fern.0", "fern.1"], seed: 73, candidates: 100,
    min: new(-5, -5), max: new(5, 5), minScale: .7f, maxScale: 1.3f,
    density: (x, z) => MathF.Abs(x) < 1 ? 0 : .5f);
var scene = new Native3DScene([], []) { Instances = patch.Build() };
```

Use `separate: true` for curated scan sets with one specimen per glTF node. It removes the collection layout translation while retaining the node's linear transform and all its material parts. [ForestClearing.Scene.cs](../../Games/MountainPass/ForestClearing.Scene.cs) shows the ground mesh, trail mask, rock placements, four arched grass variants and clustered understory. The demo uses an 80 m square mesh at 20 cm spacing. Its stamped heightfield supplies both ground and planting heights. The trail affects material coverage and planting density. Large objects are art-directed independently.

Pass `enableCutoutShadows: true` to `NativeGameGraphics` to opt into the retained raster path. Each cascade or spot samples base texture opacity with the material factor, vertex alpha, cutoff and sidedness. The GPU bindings are cached per shadow pass and material, with separate uniforms for frames in flight. Existing callers retain their previous shader set. Immediate batches and ray-query shadows have their existing coverage limitations. The demo exercises directional cascades.

## M0 source and feasibility notes

| Candidate | Decision and evidence |
| --- | --- |
| [Midori at 3ab64db](https://github.com/splatterfacegames/midori/tree/3ab64db944aac64a714604553723503cb28ec0ec) | Built the dual MIT/Apache-2.0 CLI with its lockfile. Five seeded variants cover Douglas fir, western red cedar, bigleaf maple and pine. Keep the generator offline. A single mesh level avoids the multi-level scene extension. The static adapter drops wind UVs and diffuse transmission, rebuilds tangents and extends the hero fir domes to fit the needle alpha atlas. LOD 2 of the tested fir produced an untextured eight-triangle impostor. The importer now rejects that recipe before delivery. |
| [Poly Haven](https://polyhaven.com/license) | The [download lock](../../tools/aurelian-forest/polyhaven.json) identifies 39 CC0 source files by URL, size and SHA-256. Used [forest leaves](https://polyhaven.com/a/forest_leaves_02), [forest ground](https://polyhaven.com/a/forrest_ground_03), [rocks](https://polyhaven.com/a/rock_moss_set_01), [ferns](https://polyhaven.com/a/fern_02), [sorrel](https://polyhaven.com/a/shrub_sorrel_01), [flowers](https://polyhaven.com/a/flower_empodium), [stump](https://polyhaven.com/a/tree_stump_01) and [log](https://polyhaven.com/a/dead_tree_trunk). The exporter combines separate opacity maps with the plant JPEGs and calculates tangent frames for normal mapping. The rock set uses 4K textures for close views. [Pine Tree 01](https://api.polyhaven.com/files/pine_tree_01) has a 948,849,556-byte geometry buffer even in the 1K delivery. It exceeds the 128 MiB GLB limit before textures. |
| [EZ-Tree](https://github.com/dgreenheck/ez-tree) | Seeded Three.js alternative with GLB export. Reviewed as an authoring option. Midori's CLI, species files and texture output met the unattended build requirement in this experiment. No EZ-Tree runtime dependency or comparative image quality claim. |
| [FastNoiseLite](https://github.com/Auburn/FastNoiseLite), [Terrain3D](https://github.com/TokisanGames/Terrain3D), [Road Generator](https://github.com/TheDuckCow/godot-road-generator) | Reviewed for terrain synthesis, tiled foliage and road grading. The explicit ridge and trail are sufficient to test planting, silhouette and shading here. M3 added road grading. Tiled terrain, streamed density maps and erosion remain separate work. |
| [BEPU SimpleCar](https://github.com/bepu/bepuphysics2/blob/v2.4.0/Demos/Demos/Cars/SimpleCar.cs) and [Cannon raycast vehicle](https://github.com/pmndrs/cannon-es/blob/master/src/objects/RaycastVehicle.ts) | BEPU's wheel demo requires linear axis and point-on-line servos beyond the current joint facade. [OutdoorSceneTests](../../tests/Integrations/Aurelian.Physics3D.Bepu.Tests/OutdoorSceneTests.cs) instead exercises four filtered wheel rays and spring/damper impulses against an indexed 5% grade through the existing BEPU adapter. A 1,000 kg box settles at 0.61–0.63 m and follows the grade without chassis contact. M3 builds on this probe with the four-wheel controller above. |

## Limits

The clearing and M3 loop each use one fixed grid. The M4 stage streams roadside sections. All three use static plant roots and shader wind. They lack LOD crossfades and skeletal branch animation. Some shimmer remains during walking, especially where close blades reveal the ground behind them. Ground scatter does not perform general obstacle avoidance. The walking editor is collision-free. The separate drive modes add vehicle, terrain and trunk physics. GPU medians exclude asset preparation, shader compilation, startup and CPU frame pacing.
