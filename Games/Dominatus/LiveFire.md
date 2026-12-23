# D1.3 · A thousand ships under fire

The Dominion won all five standard deployments. At equal weapon range the Collective won all five. In the standard mix, **586 of 895 Needle Drones died without firing**, while 535 of 570 Railgun Destroyers survived. The strongest result here is the interaction of range with the captains’ decision to stop closing when a target enters range.

## Play or watch

Run from the Copeland root. In the normal game, N starts a mixed 500-versus-500 battle in planning mode. Press Space to deploy and F to command all surviving Dominion ships. R repeats the same deployment. B switches to the weapons-safe transit and V returns from the large battle to the original 22-versus-28 opening.

```powershell
.\dominatus.cmd --war
.\dominatus.cmd --war-study --resolution 1440x900
.\dominatus.cmd --armed-crossing --war-study --resolution 1440x900
```

The first study follows a mixed auto battle. The second retains D1.2's opposing corvette and frigate Move orders while allowing fire. Omit `--war-study` to take command. The HUD reports the number of captains in Engage and Withdraw, plus the cumulative number of shots. Pilots may fire while moving or withdrawing. Engage counts only the maneuver, not every firing ship.

## What was held constant

[WarFleet](Dominatus.Game/WarFleet.cs) scales the original class proportions to 500 hulls per faction. Each side occupies five ranks with four altitude layers and 25 files, 15 units apart. The leading ranks start 80 units apart. Only class placement is shuffled. The five paired seeds are 17, 29, 41, 53 and 65. Each seed starts from the same slot assignment across treatments unless the treatment explicitly rearranges it. The standard game uses seed 17.

| Dominion | Ships | Collective | Ships |
| --- | ---: | --- | ---: |
| Scout Frigate | 68 | Needle Drone | 179 |
| Missile Corvette | 136 | Spore Frigate | 89 |
| Railgun Destroyer | 114 | Synapse Cruiser | 89 |
| Carrier | 68 | Regenerator | 36 |
| Repair Tender | 46 | Harvester | 54 |
| Command Cruiser | 68 | Hive Ark | 53 |

Dominion starts with 118,270 combined hull and shields, Collective with 109,080 hull and carapace. The benchmark does not assume equal economic cost. Repair, fighter launches and command auras are still absent. Captains can see all opponents. Auto normally closes at up to 4 units/s beyond 38 units, attacks the nearest ship, stops closing in weapon range and can withdraw once when threatened below 24% hull. Guns can traverse independently and hit instantly. All legal fire resolves simultaneously at 30 Hz.

## Controlled results

[All 72 runs](Balance.csv) include the two single-class controls below. Table entries are arithmetic means across the five deployments. D and C indicate the surviving faction. Range sorting leaves no placement variation when applied to both sides, so those five runs repeat a single configuration.

| Change from baseline | Survivors | Seconds to finish | Drones that never fired |
| --- | ---: | ---: | ---: |
| Standard mixed Auto | D 338.8 | 32.7 | 586 / 895 |
| Disable withdrawal on both sides | D 323.0 | 32.7 | 555 / 895 |
| Remove approach limiter and lateral damping on both sides | D 352.8 | 27.1 | 360 / 895 |
| Remove them for Collective only | D 347.2 | 31.0 | 329 / 895 |
| Longest range first, Dominion only | D 420.8 | 31.6 | 741 / 895 |
| Longest range first, Collective only | D 284.6 | 34.9 | 489 / 895 |
| Longest range first, both | D 381.0 | 31.1 | 370 / 895 |
| Start 18 units apart | D 284.4 | 26.1 | 265 / 895 |
| Replace 37 drones with Synapse Cruisers | D 273.2 | 36.2 | 503 / 710 |
| Replace 90 drones with Synapse Cruisers | D 183.4 | 46.0 | 324 / 445 |
| Halve every range difference from the corvette | D 314.2 | 34.2 | 19 / 895 |
| Retain a quarter of each difference | D 248.8 | 36.4 | 2 / 895 |
| Give only drones corvette range | D 215.2 | 38.2 | 0 / 895 |
| Give everyone corvette range | C 133.2 | 51.4 | 3 / 895 |

### Why it matters

- **Surviving the approach is only the first problem.** In the standard run the first Dominion shot landed at tick 158, nine ticks before the first Collective shot. By ten seconds the average counts were 486.6 versus 422.4. Starting at point-blank range gave both sides a shot on tick one and still left Dominion ahead. At a quarter of the original range spread almost every drone fired, but Dominion still won comfortably. Drone shots rose from 5,868 in the quarter-gap runs to 16,363 with fully equal ranges. Time spent in firing range deserves a separate measure from first contact.
- **An early lead can vanish.** Putting Collective long guns first produced a 499.4 to 469.2 lead at ten seconds. It still lost all five fights. Removing its approach limiter instead more than doubled drone shots from 512 to 1,127, yet average effective damage fell from 41,412 to 39,149. The latter change also removes lateral damping, so this is not a speed-only comparison.
- **Durability alone is an incomplete explanation.** The 37 replacements bring Collective to 118,330 total durability, just 60 above Dominion, while changing range and firepower too. Even 90 replacements left Dominion winning. Conversely the equal-range control changed no hit points. A drone can fire every 10 ticks, a destroyer every 40. Once both can stay in range the high-cadence ships get repeated opportunities to fire.
- **The next policy worth trying is a coordinated attack.** Let drones wait behind a durable line until several nearby wings can close together. Compare effective damage, live firing time and early losses at unchanged ranges. The existing runs do not establish how well that policy would work. No faction stats were edited.

### Same ships, different orders

The original 500 corvettes met 500 spore frigates on the transit map. Under Auto, Dominion won in 48.9 seconds with 470 survivors. With the original reciprocal Move orders, 144 Dominion and 25 Collective remained at 45 seconds. The survivors held their destinations out of range. The latter is a bounded observation of an unresolved game, not a victory or draw.

## Reproduce the measurements

```powershell
.\dominatus.cmd --balance --seed 17
.\dominatus.cmd --balance --seed 29 --paired
.\dominatus.cmd --balance --seed 17 --case red-front
.\dominatus.cmd --headless --playtest-script Games/Dominatus/Playtests/war.json --output artifacts/local/d13/war
dotnet test Games/Dominatus/Dominatus.Game.Tests -c Release
```

Repeat `--paired` with seeds 41, 53 and 65. It skips the two fixed single-class scenarios. [BattleReport](Dominatus.Game/BattleReport.cs) emits one JSON line per case with five-second snapshots, shot counts, class statistics and simulation timing. The CSV's blue and red columns represent Dominion and Collective respectively. HP includes shielding, First is the first shot tick, Hit is damage after overkill, At10 counts survivors at ten seconds, silent counts drones with no shots, and class damage is raw damage. Gap measures the minimum swept separation between spherical hull envelopes. Mixed cases stop at a result or 180 simulated seconds. Only the ordered transit has a 45-second limit.

## Frame pacing and simulation checks

OBS Studio captured only the DOMINATUS window through Valencia.Obs, at 1440 × 900 and 60 FPS without audio. The table reports gameplay frame intervals from the interactive host on an RTX 3070, including presentation waits. Title startup is measured separately.

| Recording | Mean FPS | p99 | Worst gameplay frame | Shots | Minimum clearance |
| --- | ---: | ---: | ---: | ---: | ---: |
| Mixed Auto | 143.29 | 8.24 ms | 19.02 ms | 6,788 | 0.0601 |
| Armed crossing | 143.80 | 7.12 ms | 18.02 ms | 7,296 | 1.4170 |

An earlier mixed recording changed window dimensions and had a 337.98 ms frame. The repeat above kept its framing. The resize cost remains unresolved. The repeat's separate title maximum was 206.56 ms. Managed allocations were 2.79 GB across 35.6 seconds of mixed play. A longer session and larger rosters still need testing.

The [grid](Dominatus.Game/ShipGrid.cs) groups potential targets by faction inside occupied cells and rejects cells farther away than the current best target. It keeps exact distance ties in stable ship order. The [traffic solver](Dominatus.Game/ShipTraffic.cs) extends its four correction passes up to sixteen when a swept pair is still at risk. The first no-withdrawal run had a negative clearance of 0.027 units before that change. All 72 recorded benchmark cases have positive minimum clearance. The [tests](Dominatus.Game.Tests/WarFleetTests.cs) compare the complete mixed fight against exhaustive reversed planning, track visible instance IDs through deaths and verify surviving transit orders. The [input replay](Playtests/war.json) exercises player orders, restart, victory and the switch back to transit.
