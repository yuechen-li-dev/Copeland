# Dominatus · The Vesper Strait

**D1.4 · [Fleet and battlegroup command](Command.md)**

Run `.\dominatus.cmd --command-study` to watch two admirals direct 1,000 ships. Run `.\dominatus.cmd --command` to take over the Dominion. Watch the Collective mass on one flank and the Dominion divert a wing to reinforce the threatened sector. See the [35 paired runs](Command.csv) for how that changed the fight.

**D1.3 · [500 versus 500 with live weapons](LiveFire.md)**

Run `.\dominatus.cmd --war-study` to watch the mixed auto battle, or `.\dominatus.cmd --war` to take command. Add `--armed-crossing` to the study to watch both fleets carry out their original transit orders under fire. The [balance data](Balance.csv) cover 72 runs.

**D1.2 · [Watch two fleets of 500 pass through each other](Transit.md)**

Run `.\dominatus.cmd --large --crossing-study` to watch the fly-through, or `.\dominatus.cmd --large` to take command. Both fleets use the same spatial grid and steering as the smaller exercise.

Command 22 Dominion ships against 28 Collective ships. Launch [dominatus.cmd](../../dominatus.cmd) from the Copeland root on Windows, choose **Start**, then press **Space** to deploy. The battle opens in tactical pause. Captains take the initiative on any ship you leave on Auto. Destroy the opposing fleet to win.

For the 80-ship fly-through, run `.\dominatus.cmd --crossing-study`. The camera moves from overhead to just above the formation, then pulls back as the ships rejoin their slots. The study deploys automatically and exits after 15 seconds of gameplay. Keep the window focused. To take command, launch with `--crossing` or press **V** during the battle, then **Space**. Both fleets start on the same plane with weapons safe. You can redirect the blue ships. See [D1.1 flight tests](Passing.md).

Try selecting the blue scout closest to the center, sending it above the enemy flank, then deploying. Watch the difference if you instead commit everyone to the first cruiser you see. Focus fire makes the whole selection pursue one target until it dies. Other enemies can fire freely during that approach.

| Control | Action |
| --- | --- |
| Click or drag the left mouse button | Select friendly ships. Hold Shift to add |
| Right-click empty space | Move into separate slots and hold, firing at nearby enemies |
| Left Alt + right-drag | Anchor a move on the plane, drag up or down to set altitude, release to order |
| I / K | Tilt toward overhead / lower the camera |
| B | Reset to the 500-versus-500 crossing exercise |
| J | Reset to 500 versus 500 with fleet and battlegroup AI |
| L | Show or hide mobile wings’ order arrows |
| N | Reset to the 500-versus-500 mixed battle with live weapons |
| V | Switch between combat and the crossing exercise, resetting the current round |
| Right-click a hostile | Pursue and concentrate fire, then return to Auto |
| H / G | Hold the current position / give command back to the captains |
| F / C | Select your whole fleet / center on selection, or reset the camera with no selection |
| Ctrl + 1, 2 or 3 / number alone | Store / recall a group |
| WASD / Q and E | Pan / orbit |
| Wheel / Z and X | Zoom toward the pointer / zoom around the view center |
| Space / T | Toggle tactical pause / double speed |
| R / Escape | Restart in planning mode / open the shell menu |

## D0 · Legacy diagnosis

The original MonoGame demo remains in the sibling Dominatus checkout. I ran the Release sample with a draw observer to read the real backbuffer and recorded per-second action counts. The 22 versus 28 opening had fallen to 20 versus 14 by ten seconds. The faster drones outran their support and converged on a narrow front. In a separate 60-step-per-second run three Needle Drones died without firing in those first ten seconds. The old renderer exposed each shot for only one frame, so sparse captures also miss real shots.

The native run had 18 blue survivors and zero opponents by second 26. Through second 33, twelve survivors still reported Advance and six HoldFormation. In the old simulation an unsensed opponent becomes a fallback distance for scoring, Advance steers toward the screen center without a target, and the game never concludes. The survivors keep pushing into the same point or drifting back. That behavior is separate from the first-strike bug.

The old two-ship repro left both enemies in range with one hit point, no cooldown and Attack selected. Swapping iteration order flipped the winner. The first ship applied damage immediately, so the other never acted. A separate fixed-step run of the old default battle left 19 Dominion ships at 25.77 s. Reversing only the resolution pass still left 19 at 23.3 s. The duel establishes order dependence. It does not explain the entire faction imbalance.

[Battle](Dominatus.Game/Battle.cs) now gathers typed plans from a common state, records legal volleys in stable ship order, accumulates incoming damage, then commits motion, shield absorption and losses. Simultaneous lethal volleys can draw. A terminal result freezes the simulation and clears orders. [Tests](Dominatus.Game.Tests/BattleTests.cs) exercise reversed planning every tick, ownership, move completion, loss, victory, projection and the duel.

## D1 · Playable battle

[The shared shell](../../docs/Aurelian/game-shell.md) runs input and camera controls at 60 Hz. Combat advances at 30 fixed steps per simulated second. Each ship has an independent [Dominatus captain](Dominatus.Game/Captain.cs). Its maneuver follows orders, range and hull condition. The two fleets close at a limited speed before the screens break formation. Collective cruisers lead with drones on the wings. Separation, bounded withdrawal and turn rates keep the engagement readable. The game shares the three immutable [RTSBenchmark declarations](../../tools/Aurelian.NetworkLab/Fleets/RTSBenchmark) with the network lab. It has no MonoGame or lab runtime dependency.

The [Vulkan scene](Dominatus.Game/FleetScene.cs) uses original faceted meshes with engine lights, tactical rings, timed volleys, debris and a procedural star field. The tactical grid marks the default move plane. Ships can fly above and below it. All ships are visible. This first battle has basic command tones and provisional hulls. Carrier launches, repair abilities, strategic obstacle routing, campaign progression, save slots and multiplayer are outside this slice. [N6](../../docs/Aurelian/network-fleets.md) measured a different workload.

### Replay the opening

Run from the repository root. The native script uses the default 16:10 framing for the opening drag, then checks selection after resizing. Use fresh settings for exact screen coordinates.

```powershell
dotnet test Games/Dominatus/Dominatus.Game.Tests -c Release
.\dominatus.cmd --resolution 1440x900 --playtest-script Games/Dominatus/Playtests/vesper.json --output artifacts/local/d1/vesper --save-root artifacts/local/d1/vesper/saves
.\dominatus.cmd --headless --playtest-script Games/Dominatus/Playtests/flank.json --output artifacts/local/d1/flank
.\dominatus.cmd --headless --playtest-script Games/Dominatus/Playtests/focus.json --output artifacts/local/d1/focus
.\dominatus.cmd --headless --resolution 1440x900 --playtest-script Games/Dominatus/Playtests/crossing.json --output artifacts/local/d11/crossing
```

| Opening | Result | Survivors | End step |
| --- | --- | ---: | ---: |
| [Release to Auto before deployment](Playtests/vesper.json) | Dominion victory | 11 | 1,021 |
| [Send one scout to the flank](Playtests/flank.json) | Dominion victory | 11 | 1,066 |
| [Concentrate the fleet on the lead cruiser](Playtests/focus.json) | Collective victory | 6 | 1,326 |

The same initial roster produced all three results. These are deterministic examples for this build. Other maps have yet to be tested.

### Interactive timing

Run `.\dominatus.cmd --battle-study --resolution 1440x900` and keep the window focused. The study shows 60 title frames, deploys the fleet, measures 18 seconds on the normal interactive host and exits. A pause interrupts the measurement. The reported intervals are consecutive host frames, including CPU work and presentation waits. They do not measure display scanout.

| RTX 3070, 1440×900 | Mean FPS | p99 | Worst | Frames over 25 ms |
| --- | ---: | ---: | ---: | ---: |
| Before upload array reuse | 141.01 | 7.00 ms | 290.96 ms | 3 |
| Reuse while vertex count is stable | 143.68 | 7.01 ms | 16.34 ms | 0 |
| Repeat | 143.91 | 6.98 ms | 12.08 ms | 0 |

Both final battles advanced 540 steps. The title screen had a separate 175 / 166 ms maximum. These short runs cannot establish the cause of the earlier outlier. Saving 225 full-resolution PNGs through the synchronous playtest capture path took about 84 seconds between the first and last writes. Script time and captured playback rate are unsuitable for measuring live FPS.

### D1.1 · Fleet transit

The [flight tests](Passing.md) include the two-scout deadlock, a blocked climb, overtaking and an 80-ship passage recorded on the native host. The performance table above describes D1 combat.
