# D1.2 · One thousand ships in transit

For the subsequent armed crossing, mixed combat and policy experiments, see [D1.3 live fire](LiveFire.md).

Run `.\dominatus.cmd --large --crossing-study --resolution 1440x900` for the 41-second camera pass. Keep the game focused and leave the window at its launch size. Use `.\dominatus.cmd --large` for manual command or press **B** in a running game. Space deploys the ships. R resets the same formation. V returns to the battle. The original 40-versus-40 study still runs without `--large`.

Each fleet has 20 ranks of 25 ships on a 12-unit pitch. The 500 corvettes and 500 frigates start at zero altitude. Each receives one destination 300 units away through the opposing formation. There are no authored climb waypoints. Guns stay safe so all 1,000 pilots can finish. The same captains and movement solver handle the live combat replay.

## What changed

The first 42-second run with D1.1 steering and exhaustive scans averaged 12.618 ms per step. Only 889 pilots reached Hold. Applying the grid, reusing contact pairs and skipping unused targeting for weapons-safe orders cut that to 2.170 ms with the same 889 arrivals.

The remaining problem came from using the lower ship ID's parity to choose altitude. An odd number of files reversed the preference between consecutive ranks. [ShipTraffic](Dominatus.Game/ShipTraffic.cs) now considers relative travel direction and the pair's horizontal midpoint when two Move orders oppose each other. The pilots pick complementary sides of the lane, test alternatives and retain their choice through continuing threats. It still uses IDs to resolve other ties.

[ShipGrid](Dominatus.Game/ShipGrid.cs) rebuilds a three-dimensional grid of 24-unit cells from the common pre-move snapshot. Each pilot queries a conservative radius covering both ships' top speeds over 2.35 seconds plus both hull radii and margin. A scratch bit set returns neighbors in stable ID order. Contacts within 24 units are collected once for the four correction sweeps. Clearance uses swept distances over the resolved tick, with a wider search for sparse scenes when the current minimum and actual corrected speeds require it. Combat uses the previous target's current distance as a search bound and falls back to a full scan when it has no live bound.

## Controlled comparison

Run these commands separately from the repo root. Both paths include the same steering and contact logic. Only neighbor enumeration changes. The measurements cover 1,260 simulation steps including cold code. They exclude rendering, roster construction and the benchmark's reporting work.

```powershell
.\dominatus.cmd --transit-bench
.\dominatus.cmd --transit-bench --all-pairs
dotnet test Games/Dominatus/Dominatus.Game.Tests -c Release
.\dominatus.cmd --headless --playtest-script Games/Dominatus/Playtests/transit.json --output artifacts/local/d12/transit
```

| Candidate source | Directed neighbor visits | Mean step | p99 | Worst |
| --- | ---: | ---: | ---: | ---: |
| All other ships | 1,258,740,000 | 4.958 ms | 8.830 ms | 30.867 ms |
| 3D grid | 79,459,230 | 1.561 ms | 4.806 ms | 28.886 ms |

The grid returned 93.7% fewer candidates, with a 3.18× improvement in mean step time in this pair of runs. The counts measure neighbors handed to steering, excluding internal cell scans. The [regression](Dominatus.Game.Tests/ShipGridTests.cs) compares positions, velocities, orders and minimum clearance at each step against exhaustive enumeration with reversed captain evaluation.

All 1,000 ships were holding by step 1,110 (37 seconds). Minimum swept hull clearance was 1.0043 world units. Every pilot maneuvered vertically, with peak absolute elevations ranging from 6.94 to 13.58 units. The largest remaining slot error at 42 seconds was 0.0002 units.

## Native playtest

The large exercise uses [two shared Vulkan meshes](Dominatus.Game/FleetScene.cs) with 1,000 independently posed instances. Engine trails, markers and the tactical grid use the transient geometry path. Large selections use a diamond per ship with detailed orders on hover. The title screen prepares the roster and hulls before deployment.

The interactive host ran on an RTX 3070 with OBS Studio 32.1.2 capturing the game window at 1440 × 900 and 60 FPS through Valencia.Obs. The first pass had a 302.65 ms outlier around a visible change in window dimensions. The exact cause was not isolated. The repeat kept the original framing and used the prepared roster with a disposable 80-ship warmup step before deployment.

| 41 seconds of gameplay | Mean FPS | p99 | Worst | Frames over 25 ms | Battle steps |
| --- | ---: | ---: | ---: | ---: | ---: |
| Initial capture | 142.36 | 7.53 ms | 302.65 ms | 3 | 1,223 |
| Repeat | 143.58 | 7.56 ms | 22.77 ms | 0 | 1,230 |

Both runs finished with 1,000 arrivals. Intervals include host work and presentation waits. Title startup was measured separately and peaked at 204.39 ms on the repeat. Managed allocations during that run totaled 3.27 GB with 262 ms of cumulative GC pauses. These data cover the passage and do not establish a sustained combat budget. The grid still visits every candidate in a dense cell and scans a bit set proportional to roster size. The demonstration covers two specific formations, with global pathfinding, 1,000-ship live fire and larger fleets left unqualified.
