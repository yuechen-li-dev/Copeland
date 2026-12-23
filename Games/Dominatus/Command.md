# D1.4 · Fleet and battlegroup command

**The Collective can turn a broad front into a flank attack. The Dominion can see it coming.** Against the original captains, adding Collective command reduced average Dominion survivors from 339 to 190. Giving the Dominion its own staff brought that back to 239. The Dominion won all 35 battles.

## Watch or play

```powershell
.\dominatus.cmd --command-study --resolution 1440x900
.\dominatus.cmd --command
```

The study runs automatically. Keep the window focused. In the playable version choose Start and press Space. **J** resets to the command battle, **N** resets to the [original captain battle](LiveFire.md) and **R** repeats the current mode. Use **L** to toggle the dashed arrows. They connect the latest mobile group centers to distant steering goals. They disappear during close contact when captains choose their own approach. Green marks a relief mission. The HUD counts mobile groups by mission and shows which sector asked for help. Sectors run from 1 to 5 in increasing world Z.

Select blue ships and right-click to move or focus, or use **H** to hold. Manual orders detach ships immediately. **G** releases them to their captains and the next staff update can restore group steering. The spectator camera and arrows read the simulation. Neither issues orders.

### What to look for in seed 17

| Simulation time | Decision or observation |
| --- | --- |
| Opening | The Collective chooses sector 1. Its fast groups cross behind the heavy line at two altitudes. Dominion outer wings sweep wide. |
| 6 s | The Dominion switches from Screen to Counter while the Collective is still gathering. |
| 10 s | 224 Collective ships have moved at least four files sideways. Both sides are shooting. |
| 13 s | The Collective releases the assault. Heavy ships advance and fast wings dive through the first rank. |
| 25.5 s | The Dominion switches to Pursue. Captains can close at full speed. |
| 57.5 s | The battle ends after 7,611 shots. 236 Dominion ships survive. |

These are observed times for one deployment. Across five seeds the assault began between 13 and 17.5 seconds. The Collective selected sector 5 in seeds 29 and 65. The Dominion assigned a relief wing for 20 to 25 seconds per battle, measured across all such assignments.

## Decisions

[CommandStaff](Dominatus.Game/CommandStaff.cs) reads the same pre-move snapshot as [Battle](Dominatus.Game/Battle.cs). Two admirals, twenty [battlegroup leaders](Dominatus.Game/BattleGroup.cs) and a thousand [captains](Dominatus.Game/Captain.cs) use Dominatus HFSM and utility decisions. Staff reevaluate every 15 simulation steps, captains every step. Each of five deployment sectors has separate fast and heavy groups. Membership follows ships through the fight.

* The Collective compares remaining durability weighted by range on the two ends of the opposing line. It commits to the weaker end at deployment. Fast groups assemble behind the heavies with alternating high and low approaches. A two-thirds quorum of wings near formation or contact releases the attack. Six groups in close contact can force an early commitment.
* The Dominion covers the front. A displaced enemy center or contact in two groups triggers a counterattack. Each threatened heavy group compares nearby ship counts across its approach lane, including ships above and below. The admiral diverts a mobile group from a safer lane according to strength and travel distance. It holds the assignment until arrival, loss or recovery of local odds.
* Captains can fire while moving. Emergency withdrawal outranks group steering. In coordinated fire, ready automatic shooters reserve damage in stable ship ID order, prioritizing kill shots and threat per remaining durability. If all reachable targets are already covered, the gun waits. Manual shots remain independent. The usual simultaneous commit resolves actual damage.
* Crowding near a wall exposed a clearance defect. In seed 41, clamping velocity after separation let hulls overlap by 0.336 units. [ShipTraffic](Dominatus.Game/ShipTraffic.cs) now checks the bounded trajectories during the solve. Minimum swept clearance stayed at least 0.0599 across the final 35 battles.

## Paired experiment

Run from the repository root. Each case emits a JSON line including the orders, five-second samples, class outcomes and timings. Add `--case command` for a single treatment. [Command.csv](Command.csv) preserves the per-run observations.

```powershell
dotnet build Games/Dominatus/Dominatus.Game -c Release
$game = "Games/Dominatus/Dominatus.Game/bin/Release/net10.0/Dominatus.Game.exe"
foreach ($seed in 17,29,41,53,65) {
    & $game --command-bench --seed $seed
}
```

The roster, starting slots, hulls, weapons and physics match across cases for each seed. Only the slot shuffle changes across seeds. Values are means. Shift counts distinct Collective ships that moved at least 60 units in Z from their own starting slot by 10 seconds. This early measure excludes the long chase. Silent drones died without firing out of 179 deployed per run.

| Case | Dominion survivors | Seconds | Red shift | Silent drones | Drone shots |
| --- | ---: | ---: | ---: | ---: | ---: |
| mixed | 338.8 | 32.7 | 0 | 117.2 | 102.4 |
| fire-only, both | 305.8 | 34.4 | 0 | 129.8 | 88.8 |
| red-maneuver | 245.0 | 78.1 | 230.2 | 37.4 | 568.6 |
| red-command | 190.4 | 85.5 | 230.2 | 31.6 | 716.8 |
| blue-command | 290.6 | 39.1 | 0 | 96.2 | 176.6 |
| maneuver, both | 236.4 | 59.4 | 226.6 | 30.6 | 715.8 |
| command, both | 239.4 | 60.1 | 226.2 | 74.4 | 293.4 |

**The opponent changes the value of the policy.** Putting the Dominion on a mobile defense against the original Collective costs 48.2 survivors on average. Against a commanded Collective the same defense saves 49.0. Adding coordinated targeting to both maneuvering fleets cuts drone shots by 59% while changing mean survivors by only three. The fire-only control produces no four-file shifts.

**The staging distance mattered.** An earlier paired trial sent the fast groups toward the opposing guns while gathering. With both staffs active only 124.6 Collective ships shifted by ten seconds and 284.6 Dominion ships survived. The final configuration gathers farther back and narrows the approach, changes contact thresholds and extends the outer screen. That comparison measures the bundle of changes.

These are five shuffles of one map with full enemy visibility. Group slots and staging distances are tuned to this arena. The attack side stays locked after deployment. Once a local fight closes, captains can still form firing lines. No learning, scouting, map objectives or ship stat changes were involved. The one-sided results suggest testing a Dominion choice between holding the line and committing its mobile defense based on observed concentration.

## Verification

The Release native study on an RTX 3070 at 1440 × 900 with OBS window capture produced 8,474 game frames in 59.503 seconds including the victory hold. The game averaged 142.41 FPS with a median frame of 6.94 ms and p99 of 8.83 ms. One combat frame at step 579 took 38.24 ms with no measured GC pause that frame. The separate 60-frame title sample peaked at 209.13 ms. These are game frame timings. OBS recorded at 60 FPS and reported one lagged render frame and one skipped encode frame.

[CommandTests](Dominatus.Game.Tests/CommandTests.cs) mirror the defender layout, detach and rejoin ships, check withdrawal priority, exercise wall contact and run seed 17 with reversed captain planning. [The input replay](Playtests/command.json) toggles the overlay, holds and releases the fleet and verifies the plans, outcome, tick and shot count. The native study and replay both ended at step 1,725.

```powershell
dotnet test Games/Dominatus/Dominatus.Game.Tests -c Release
.\dominatus.cmd --headless --resolution 1440x900 --playtest-script Games/Dominatus/Playtests/command.json --output artifacts/local/d14/command --save-root artifacts/local/d14/command/saves
```
