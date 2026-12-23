# N5 · Predicting the human driver's car

Run `.\mountain-race.cmd --prediction` from the Copeland root. This starts 03 under your control with 80 ms of nominal round-trip delay. Hold W at the lights or use the normal gamepad controls. **P** returns the seat to Piper. Steering or using a pedal takes it back. **R** requests recovery from the host. The HUD shows the selected delay while prediction is active. Omit `--prediction` for the original [N4 race](network-racing.md).

```powershell
dotnet build Games/MountainPass -c Release
.\mountain-race.cmd --prediction --rtt-ms 80 --jitter-ms 10 --loss-percent 3
.\mountain-race.cmd --prediction --rtt-ms 150 --jitter-ms 15 --loss-percent 5
```

## Control and correction

The window and authority share a process and 120 Hz scheduler. The client has a separate BEPU world and a real UDP endpoint. The session invites it as a human, with a fresh lease on each takeover. The opponent still runs in its own process. Only the human path passes through the [loopback relay](../../Games/MountainPass/PredictionLink.cs). It schedules whole datagrams in both directions with a fixed seed, rounding each one-way delay to simulation ticks. The flags accept 0–200 ms RTT, 0–25 ms per-way jitter and 0–20% independent loss. The relay holds at most 128 packets.

1. The client submits full digital or analog samples over the [existing agent channel](../../src/Aurelian/Aurelian.Networking/AgentChannel.cs). It immediately applies them with the same steering filter, tire contacts, automatic gearbox, road and tree collisions as the host. Nearby cars also interact in the prediction world. Only the host commits those contacts to the race.
2. The host admits controls against the actual seat and observation revision. It echoes the last successfully resolved input sequence in a [full checkpoint](../../Games/MountainPass/RallySnapshot.cs) with post-step chassis, wheel, gearbox and control state. Only 03 gets this payload. Ordered recovery commands have their own sequence.
3. The [48-sample ring](../../src/Aurelian/Aurelian.Networking/InputHistory.cs) rejects the wrong lease, old snapshots and impossible acknowledgements. It retires everything through the acknowledged input, including lost samples. [Mountain Pass](../../Games/MountainPass/ForestClearing.Prediction.cs) restores the checkpoint and replays only the remaining moving samples. Replay never advances the race clock, awards a split, plays a sound or writes to the authority.
4. Position and orientation corrections decay on the display by 15% per tick. Recovery, a history overrun or a position gap of at least 2 m resets the visual correction. A recovery epoch separates a deliberate teleport from ordinary error. The opponent's mesh follows the nearby simulated car. At a distance it follows the last reported velocity with extrapolation capped at 250 ms.
5. The chase and hood cameras, 03's mesh and its gauges follow prediction. The host retains race order, contact events, track progression, timing and audio. The relay and replay ring are discarded on handoff. The paced copy moves to 12.5 ms into the frame in this mode to leave time for replay. Input polling remains on the original deadline grid.

This qualifies a human seat on one machine. Cross-machine behavior, independent client clocks and a public server remain untested.

## Moving takeovers and car contact

The original 2.547 m maximum was an estimate error. That report did not record the tick or a contact flag for the worst sample. In instrumented runs the outlier reproduced on moving takeover at both delays. At 150 ms, input 5 of the new lease went out at race tick 564, was applied at 574 and acknowledged at 581. The displayed estimate missed by 2.633 m. The host recorded no vehicle contact on that step. The largest actual movement of the displayed pose in a single physics tick was 1.340 m at tick 560, when the first snapshot arrived.

The old predictor treated a delayed first snapshot like a current state. A fresh lease has no acknowledged sequence to cover the time before its first input reaches the host. Until that first acknowledgement, replay now starts with the released seat's brake for the snapshot age plus the configured one-way delay minus pending samples. The prefix and samples together fit in 48 steps. While connecting, both meshes ease onto the predicted timeline at up to half the driving speed, with a 2 m/s minimum adjustment limit. The first snapshot inherits the residual offset. The regular 15% correction decay and 2 m reset threshold are unchanged.

A nearby 07 now has a dynamic chassis in the client's BEPU world. It uses the same suspension, transmission and tire solver, holding the last resolved command from the host. A snapshot adds 37 binary bytes. Both ends should run the same game build. The client brings 07 into simulation within 6 m plus 400 ms of relative travel and removes it 2 m farther out to avoid oscillation. Only the authority awards contact events. Sudden changes to the other driver's intent remain unpredictable.

The [instrumented runs](network-lab/prediction-handoff.json) use the same study as above. `ContactSmoothedMeters` includes matched acknowledgements whose checkpoint tick has a host car-pair contact. `TakeoverSmoothedMeters` covers matched moving samples in the first 48 sequences of a lease. The grid lease spends that period stationary. `DisplayStepMeters` measures the distance between successive player mesh positions at 120 Hz, including normal travel and handoffs, excluding the deliberate recovery jump. It measures neither rendered frame spacing nor the size of the residual smoothing offset. Only matched acknowledgements contribute to error statistics. The independent remote Piper process means exact timings and sample counts vary between runs.

### Keeping 07 on the same display clock

In the first contact implementation the orange car followed the end of the input replay directly. At race tick 615 in the 150 ms physics run, the replay went from 11 ticks ahead to 7 ticks ahead. Even as the cars kept driving forward, the target moved three ticks backward. The proximity test stayed active across both samples. The worst step missed expected travel by 18.34 cm.

Both meshes now use the configured one-way lead. The client shifts each replay pose along its own velocity by the difference between that lead and the actual replay lead, capped at six ticks (50 ms, covering the configured ±25 ms jitter plus some packet gaps). This affects presentation only. A regression test replays the 11-to-7 case at 22 m/s. The one-way estimate relies on this study's symmetric relay and shared simulation clock.

For each physics tick, `RivalTravelErrorMeters` measures the length of 07's displayed displacement minus its host velocity times one tick. This captures speed fluctuations, including some legitimate acceleration and impacts because the displayed timeline runs ahead. `RelativeTravelErrorMeters` applies the same calculation to the separation between the cars. The maximum relative deviations in both live runs occurred during the wait for the requested recovery, after the host had already stopped 03.

| Physics run | 07 travel error p95 before timing fix | After | Relative travel error p95 before | After |
| --- | ---: | ---: | ---: | ---: |
| 80 ms / ±10 ms / 3% | 56.3 mm | 4.3 mm | 56.5 mm | 5.4 mm |
| 150 ms / ±15 ms / 5% | 82.1 mm | 9.7 mm | 69.6 mm | 10.1 mm |

### Live results with both fixes

Each run used 1,800 intervals on Silver Summit at 1080p with audio. Error columns use the same acknowledged-input comparison as the original N5 table. The last column measures travel only when the client simulated both cars on consecutive ticks.

| RTT / jitter / loss | Median / p95 / max error | Max takeover error | Max contact error | 07 paired travel error p95 / max |
| --- | ---: | ---: | ---: | ---: |
| 80 ms / ±10 ms / 3% | 0.046 / 0.172 / 0.191 m | 0.170 m | 0.161 m (19 samples) | 3.3 / 9.1 mm |
| 150 ms / ±15 ms / 5% | 0.128 / 0.290 / 0.524 m | 0.324 m | 0.313 m (15 samples) | 6.2 / 20.5 mm |

At 150 ms the maximum residual before correction was 2.37 cm. The median matched estimate error rose from 9.2 to 12.8 cm as the display now targets a stable time even when individual inputs arrive early. In a separate fixed 150 ms physics comparison without jitter or loss, adding the nearby chassis reduced peak contact error from 17.95 cm to 6.6 mm across 31 matched samples in each run.

Both final runs averaged 59.97 FPS including the grid. At 80 ms the worst frame was 21.46 ms. At 150 ms two frames exceeded 25 ms, with 31.85 ms during takeover and 28.90 ms later on the road. The 150 ms run had 90.39% of intervals within 1 ms of target, down from 99.17% in the original trial. Median sampled GPU clock was 1,500 MHz. An earlier trial before the timing fix also saw a 277 ms opening frame with 268 ms in preparation. The opening spike did not recur in the subsequent timed 150 ms runs. The trials do not establish the cause of the frame time variation.

The 150 ms repeat (`solo150`) averaged 59.78 FPS with a 23.23 ms maximum, no frames above 25 ms and 88.89% within 1 ms of target. Peak matched error was 0.523 m, the maximum residual before correction was 1.77 cm and paired travel error was 6.4 mm at p95. The movement improvement repeated. Frame pacing remains less consistent than in the original N5 trial.

## Frame pacing with contact prediction

Use the two live `--pacing-study` commands below to measure host intervals. The [timing records](network-lab/prediction-pacing.json) include the earlier trials, intermediate experiments and final builds. Each run logged 1,800 frames including the stationary grid, at native 1920×1080 with FIFO presentation, wind, cutout shadows and audio. The GPU clock samples come from the [Mountain Pass pacing procedure](../../Games/MountainPass/README.md#pacing-at-60-hz). Neither GPU power settings nor rendering quality changed.

| Live Silver Summit run | Mean FPS | p95 / p99 interval | Within 1 ms of target | Worst after green |
| --- | ---: | ---: | ---: | ---: |
| Original N5, 150 ms | 60.00 | 16.92 / 17.24 ms | 99.17% | 20.51 ms |
| Contact fix, 150 ms repeat | 59.78 | 18.13 / 20.42 ms | 88.89% | 23.23 ms |
| Final 80 ms / ±10 ms / 3% | 59.96 | 16.90 / 16.97 ms | 99.67% | 20.85 ms |
| Final 80 ms repeat | 60.00 | 16.91 / 16.97 ms | 99.67% | 19.58 ms |
| Final 150 ms / ±15 ms / 5% | 60.00 | 16.90 / 16.97 ms | 99.67% | 20.70 ms |

All three final drives averaged 60.00 FPS after the countdown. In the first 80 ms run, frame 6 on the grid took 41.37 ms, including 24.80 ms in presentation, 0.35 ms in simulation and 0.01 ms waiting for the frame slot. It remains in the table. The repeat peaked at 19.65 ms including the grid. At 150 ms the p95 movement error of the nearby orange car was 6.17 mm per tick. The study recorded 35 manual contact ticks, one recovery and zero history overflows.

### What changed

- [RoadPath3D](../../src/Integrations/Aurelian.NativeComposition/RoadLoop3D.cs) builds an immutable hierarchy of horizontal bounds over consecutive centerline segments. Nearest-point queries visit the closer half first, then skip any subtree whose bound is farther away than the best projection. Equal distances still prefer the earliest segment. The open and closed crossing tests compare 4,320 points against an exhaustive scan, including the shared endpoints.
- [The prediction world](../../Games/MountainPass/ForestClearing.Prediction.cs) retains the complete road mesh. It updates trunk colliders within 64 m of either simulated car whenever either moves 24 m from the previous update. Both positions are checked on restore and after every simulation step. The server retains all 2,488 trunks. This cuts repeated broad-phase work during replay without changing the number of physics steps, input timing, controller behavior or camera smoothing.
- [Race telemetry](../../Games/MountainPass/ForestClearing.Pacing.cs) measures event processing and image polling in `poll_ms`, controls and physics in `simulation_ms`, and total host work before the copy in `work_ms`, excluding the deliberate buffer wait. GPU pass means print at the end. The log also records the initial extent and any surface rebuild.

In the instrumented 150 ms comparison, median simulation cost fell from 4.42 to 2.26 ms and p95 fell from 8.13 to 4.17 ms. The GPU also ran faster. The final median sampled clock was 1,995 MHz compared with 1,455 MHz in the instrumented baseline. At a median 1,485 MHz the optimized 150 ms repeat reached 96.28% within target. A separate 80 ms run dipped to 58.58 FPS during sustained low clocks. Results depend on GPU headroom. The CPU improvements alone cannot guarantee a 16.67 ms interval.

The road-only trial experienced a 678 ms interruption with a restarted GPU sequence and 438 ms spent polling or resizing. That trial remains in the data. A separate experiment split shadow draws around interior gaps. All 71 camera-study PNGs matched byte for byte, but the measured reduction in mean shadow cost at similar clocks was just 0.07 ms. The final build uses the existing shadow renderer.

## Reproduce the qualification

```powershell
.\mountain-race.cmd --prediction-study --physics-only --rtt-ms 0 --output artifacts/local/net5/stage0
.\mountain-race.cmd --prediction-study --physics-only --rtt-ms 150 --output artifacts/local/net51/fixed
.\mountain-race.cmd --prediction-study --physics-only --rtt-ms 150 --jitter-ms 15 --loss-percent 5 --output artifacts/local/net51/aligned150
.\mountain-race.cmd --prediction-study --physics-only --route Games/MountainPass/Routes/amber.json --rtt-ms 80 --jitter-ms 10 --loss-percent 3 --output artifacts/local/net5/amber
.\mountain-race.cmd --prediction-study --pacing-study --rtt-ms 80 --jitter-ms 10 --loss-percent 3 --output artifacts/local/net5/stage80
.\mountain-race.cmd --prediction-study --pacing-study --rtt-ms 150 --jitter-ms 15 --loss-percent 5 --output artifacts/local/net5/stage150
.\mountain-race.cmd --prediction-study --capture --sequence --rtt-ms 150 --jitter-ms 15 --loss-percent 5 --output artifacts/local/net5/movie
python tools/aurelian-forest/measure-pacing.py artifacts/local/net5/stage150/race-frames.csv
```

The [study](../../Games/MountainPass/ForestClearing.PredictionStudy.cs) uses Piper to generate device samples from the delivered road observation. It steers toward the other lane on ticks 300–381, gives the seat to the local policy on tick 420, reacquires it on tick 540 with simulated analog controls and requests recovery on tick 760. The observed lease generations and seat counts are in [the run records](network-lab/prediction.json). No physical controller or human reaction time was measured. The video is a separate 30 FPS capture. Omit `--sequence` to keep just the five PNGs and report.

The baseline holds the latest received position at input submission. For each newly acknowledged sequence with a retained estimate, compare that position, the immediate prediction and the smoothed prediction to the position in the first received checkpoint acknowledging that sequence. This measures how well each estimate anticipated the host result for that input. It excludes skipped acknowledgements and reports samples straddling an authoritative recovery in a separate distribution. The latter can exceed 8 m. Screen-to-screen latency remains unmeasured. The game keeps host-only timing and collision authority in every run.

### Original N5 Silver Summit results before the handoff and contact fixes

Each rendered run covered 1,800 host presentation intervals, including the grid countdown and roughly the first 435 m of driving, on a local RTX 3070 at 1920×1080 with audio. The relay affects the human seat. Packet loss and jitter apply independently to both directions.

| Nominal RTT / jitter / loss | Matched inputs | Median held error | Median predicted error | Smoothed median / p95 / max | Longest replay |
| --- | ---: | ---: | ---: | ---: | ---: |
| 80 ms / ±10 ms / 3% | 1,610 | 1.526 m | 0.126 m | 0.068 / 0.202 / 1.565 m | 13 steps |
| 150 ms / ±15 ms / 5% | 1,248 | 2.683 m | 0.144 m | 0.092 / 0.303 / 2.547 m | 22 steps |

| Nominal RTT | Mean FPS | p95 interval | Worst | Within 1 ms of 60 Hz | Manual contact ticks | Datagrams dropped |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 80 ms | 60.00 | 16.89 ms | 19.27 ms | 99.72% | 40 | 199 |
| 150 ms | 60.00 | 16.92 ms | 20.51 ms | 99.17% | 35 | 342 |

Both trials reached lease generation four, completed one recovery and stayed within the 48-input history. The largest relayed datagram was 788 bytes. The median acknowledgement delays were 83.33 and 150 ms in simulation time. At 80 ms, initial replay with the existing 5.56 ms copy phase put 55.72% of frames within 1 ms of target. A 10 ms phase improved that to 99.11%, but the 150 ms profile reached only 76.17%. The final 12.5 ms phase above keeps the same frame start and two in-flight slots. The numbers describe individual trials and host return intervals. The worst position errors still matter near abrupt changes, even when the median is small.


The Silver Summit physics run without added delay matched 1,378 samples. Median raw and smoothed errors were zero, with a 4.93 mm worst smoothed error. On Amber Hollow, the 80 ms / ±10 ms / 3% physics run matched 712 samples, with a smoothed median of 4.08 cm and p95 of 14.73 cm over a run that included 18 manual contact ticks. Both checks ran without rendering.
