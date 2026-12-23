# N4 · Two Pipers on Mountain Pass

To drive 03 with simulated network delay and client prediction, see [N5](network-prediction.md).

Run [mountain-race.cmd](../../mountain-race.cmd) from the repo root. White **03** is yours. Orange **07** is driven by a second process over loopback UDP. Hold W on the grid to drive at the green light, or let both Pipers race and take over with any driving input. Release the keys and press P to return 03 to Piper. Backspace restarts both cars. See [driving controls and asset preparation](../../Games/MountainPass/README.md).

## What runs where

[The game host](../../Games/MountainPass/ForestClearing.Duel.cs) owns the clock, course, two raycast vehicles, collision world and finish order. The [N3 session](network-sessions.md) owns controller assignments, observation delivery, input admission and expiry. N3's separate time trial is still available with `--network-rally`.

1. The host starts the [remote Piper](../../Games/MountainPass/ForestClearing.Network.cs) with an invitation over its standard input. It waits for readiness and a valid drive sample before counting down three seconds.
2. Both Pipers make eight decisions per simulation second. Local Piper drives with digital controls. Remote Piper uses analog controls. Both read the same road observer with opposite line offsets of 1.32 m near the other car. Those offsets fade to zero as longitudinal separation grows from 10 to 20 m. The cars can cross these lines freely.
3. At 120 Hz the host applies the controls and suspension forces for both cars, then steps BEPU once. Both 1,120 kg bodies collide. Wheel rays target the road layer. Visual streaming follows 03 while the collision surface spans the entire stage. Both cars render from the authoritative poses.
4. Human takeover reassigns only the local seat. It clears the previous driver's held input and steering filter while preserving the vehicle's motion, clock and opponent. Stale remote controls expire after 40 ticks and apply the brake. The host records separate finish times and waits for the remote finish command in a full automated run.

The opponent process gets observations and submits actions. Only the host draws the game. This version targets two seats on one PC. It does not include a second graphical client, WAN prediction or matchmaking. The soundtrack follows 03 and includes its collisions.

## Reproduce

```powershell
dotnet build Games/MountainPass -c Release
.\mountain-race.cmd --physics-only --output artifacts/local/net4/autonomous
.\mountain-race.cmd --route Games/MountainPass/Routes/amber.json --physics-only --contact-check --output artifacts/local/net4/amber
.\mountain-race.cmd --capture --sequence --contact-check --output artifacts/local/net4/race
```

The first two runs require both finishers and a remote confirmation. The native capture covers the first 13 seconds. It writes PNGs and a report. Omit `--sequence` to skip the 1080p 30 fps RGBA stream and stereo 48 kHz WAV and save about 3 GiB.

[The handoff exercise](../../Games/MountainPass/ForestClearing.DuelProof.cs) feeds the same digital throttle and right-steer state as W+D, then hands back to Piper. It supplies no transforms or impulses. It requires manual contact, a peak change of at least 0.20 m/s in the rival's velocity during car contact, resumed Piper control and unchanged remote seat generation. The velocity measurement includes tire forces. A [separate regression test](../../tests/Integrations/Aurelian.Games.Tests/MountainPassDrivingTests.cs) removes the road and engines to isolate momentum transfer between the actual chassis.

## Recorded runs

| Run | 03 time | 07 time | Contact ticks | Of those, manual | Recoveries |
| --- | ---: | ---: | ---: | ---: | ---: |
| Silver Summit, 3.50 km, both Pipers | 3:28.87 | 3:31.56 | 282 | 0 | 0 |
| Amber Hollow, 1.70 km, takeover and return | 1:44.81 | 1:45.79 | 332 | 53 | 0 |
| Silver Summit, native video with takeover | partial | partial | 247 | 17 | 0 |

Each contact tick is 1/120 second with a chassis pair in the solver. A sustained sideswipe spans multiple ticks. Both full races completed with remote acknowledgement. On Amber Hollow, 03 accepted 108 manual inputs and then 818 more decisions from Piper. The largest single-tick change in 07's velocity during contact was 0.328 m/s on Amber Hollow and 0.552 m/s in the Silver Summit video. The dirt test steers earlier because waiting for the bend produced an intermittent glancing contact of only 0.173 m/s.

The [run records](network-lab/races.json) include the two process IDs, assignment generations and session counters. These are individual runs. Wall-clock packet arrival can change the line, finish times and contact duration even with a fixed physics step.

In a separate live Windows run, single W and A taps each changed the window title to **You vs Piper**. P returned control without resetting the timer. Backspace restarted both Pipers at zero and Escape exited. The automated Home press did not trigger the existing Home binding, so use Backspace for a verified keyboard restart. The live check used muted audio and automated key events. The recorded video uses the game's audio mix.
