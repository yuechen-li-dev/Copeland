# D1.1 · Passing in three dimensions

Run `.\dominatus.cmd --crossing-study --resolution 1440x900` from the repo root. Forty Missile Corvettes and forty Spore Frigates start at Y = 0. Each ship receives one Move order 104 world units along X, at the original Y and Z. The exercise withholds weapons so every ship can complete the pass. No waypoint tells a pilot where to climb or dive. See [controls and replays](README.md).

## Release results

| Case | Minimum hull clearance | Outcome |
| --- | ---: | --- |
| Two scouts exchanging positions | 6.072 | Both arrived and held. The first scout climbed to 8.053 and reversed vertical direction once to descend. |
| The same swap with a carrier at (0, 10, 0) | 3.191 | One scout slipped sideways, the other dived. The carrier held its exact position. |
| Five ranks of eight per side | 2.454 | 80 of 80 arrived by 15 seconds. Individual peak absolute altitudes ranged from 8.723 to 11.458. |

[PassingTests](Dominatus.Game.Tests/PassingTests.cs) compare every position on every step under forward and reversed captain evaluation. The peak measured acceleration of the first scout was 29 units/s². The fleet run peaked at 24.5 units/s². The suite also checks overtaking a moving carrier, an already clear overflight, coincident starts, directly overhead gun range and shot coordinates. [The input replay](Playtests/crossing.json) orders an altitude of 14.5 through the mouse bindings and checks arrival before switching to the large exercise.

In the opening combat scenario, the rear ranks needed more space for carrier and ark hulls. After widening those slots, the lowest measured clearances were 0.120 in the Auto and flank replays and 0.118 during concentrated fire. The revised survivor counts are in the [battle table](README.md#replay-the-opening).

## How it works

1. [Battle](Dominatus.Game/Battle.cs) runs each Dominatus captain against a shared snapshot. Positions, velocities, facing, order slots, range and volley endpoints are in XYZ with Y up. Live fire and the exercise share the same movement path.
2. [ShipTraffic](Dominatus.Game/ShipTraffic.cs) looks ahead up to 2.35 seconds on the intended courses. It scores potential climb, dive and lateral routes against neighboring courses. Opposing pilots use stable IDs to break ties. A pilot keeps its detour through continuing threats and for another ten ticks after the last warning.
3. The solver limits steering acceleration and applies up to four sweeps to reduce unsafe closing speeds. Faster craft take more of the correction. The last-resort contact response and arena boundary can override normal acceleration. For diagnostics, it minimizes the length of each pair's relative position over the whole resolved tick, then subtracts both hull radii. Negative clearance indicates penetration.
4. The renderer interpolates the resolved segment and hull heading between 30 Hz battle steps. Picking uses the displayed position. Altitude markers connect selected ships and move orders to the tactical plane. The study camera uses the battle clock and never steers a ship.

The D1.1 solver used spherical hull envelopes without engine light and checked all pairs. [D1.2](Transit.md) adds a spatial grid, consistent passing sides for opposing streams and a 1,000-ship exercise. These figures qualify the tested formations. There is no global route planner or guarantee for arbitrarily congested orders.

## OBS playtest

On the RTX 3070 at 1440 × 900, the interactive host advanced 450 battle steps across 2,155 frames in 15.004 seconds while OBS recorded the game window. Mean throughput was 143.63 FPS, p99 was 6.99 ms, and the worst gameplay frame was 18.73 ms. The separate title phase peaked at 182.67 ms. These timings measure host frame intervals.

The local take used a portable OBS 32.1.2 profile with a single Windows Graphics Capture source for DOMINATUS. Valencia.Obs controlled recording through an authenticated local connection. Wait for recording to become active before adding a marker. The capture excluded the desktop and microphone. The trimmed MP4 contains 900 frames at 60 FPS without audio. To repeat the camera move, use the command above. The game itself neither starts OBS nor requires it.

## Original D1 regression

D1 ships had three-dimensional hulls, but the original simulation represented motion in X/Z. The axial push against an oncoming ship can exactly cancel desired speed. Increasing push strength changes where the ships jam. Rendering one at a higher altitude would leave the obstruction intact.

I ran this fixture against the Release D1 assembly. Keep the distant opponent so the battle remains active. The snippet below uses the original X/Z API.

```csharp
var battle = new Battle([
    new Spawn(0, ShipClass.ScoutFrigate, new(-16, 0)),
    new Spawn(1, ShipClass.ScoutFrigate, new(16, 0)),
    new Spawn(2, ShipClass.HiveArk, new(110, 65))
]);
battle.Command([0], new Order(OrderKind.Move, new(16, 0)));
battle.Command([1], new Order(OrderKind.Move, new(-16, 0)));
for (int step = 0; step < 300; step++)
    battle.Step();
```

Both commands returned true. At 1 s, the scouts were at X = ±5.591. By 6 s, they had settled at ±1.181321 and stayed there through 10 s. Both remained in Move on their original side. The center gap of 2.36 is even smaller than the requested 7.32 units of separation.
