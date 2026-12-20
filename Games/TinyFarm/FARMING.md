# TinyFarm farming ladder

Use this as the design and playtest checklist. Check a rung after the player can use it in
the shipping game shell and the save and replay checks pass. Record any changed decisions here.
The reference is the freedom to experiment in Rune Factory 4. Our garden starts beside a
sleeping spring and grows with the player's relationships, cooking and expeditions.

## The daily loop

Wake up to visible changes. Pick individual crops, refill gaps, tend each bed once and
decide what to cook, ship, save for a neighbour or enter at the fair. Take food into the
woods. Bring back ingredients and materials that make a bigger garden manageable. A small
well-tended garden should leave time for an adventure.

## Implementation tracker

- [x] **F1 · Cultivation** — Hoe, four independent plants per bed, shared watering, selective
  harvest, safe removal, placement feedback, save compatibility and deterministic replay.
- [x] **F2 · Living calendar** — Dawn growth, seasons, rain, six Old World crops,
  four stages of art per crop, seed orders and a harvest forecast.
- [x] **F3 · Farm economy** — Sela's catalogue, weekly demand, repeat harvests and garden recipes.
  Verify profit per bed-day, time to first meal and recovery from zero coins.
- [x] **F4 · Agricultural RPG** — Soil, compost, seed levels, farming skill, charged tools
  and irrigation. Compare rotating crops with repeated planting on the same bed.
- [ ] **F5 · Giant cultivation** — One giant seed occupies all four spots. Give the
  specimen its own art, weight and identity. Follow it from planting through storage.
- [ ] **F6 · Village life** — Seasonal requests, preferences, fairs and displays. Play
  a season through judging, prizes and the next season's planting.

## F1 contract

* One hoe stroke on eligible farm land creates one walkable bed. Snap to the world grid.
  Each bed fills one existing garden tile and contains a 2 × 2 planting grid. Show the
  footprint before committing. Keep paths, scenery, thresholds and other beds clear.
  The hoe can lift an empty bed. It must never destroy a plant.
* Use a seed for one free spot. Harvest one ripe plant. Keep the neighbours and shared
  moisture intact. Help the player fill and pick a bed without four separate approaches.
  Water the bed once for all seedlings, including later plantings that day.
* Keep the existing one-watered-night turnip, yield, supper, shipping and starter seed
  safety net for this rung. A dry night pauses growth. The restored spring covers both
  original garden sites. Expansion beds still require care.
* A bed owns location, identity and water. A plant owns crop, planting day, growth and
  provenance. Number spots 0–3 in reading order. Reserve the concept of a four-bit
  footprint for giants (one bit for an ordinary plant, all four for a giant).
* Old single-crop saves keep the same bed IDs, place each existing plant in spot 0
  and retain its progress. Empty spots, lifted beds and tool selection must round-trip.
  Keep older milestone simulations working. Never infer gameplay state from rendered art.
* **Exit playtest** — Create a bed, fill four spots, refuse a fifth seed and occupied
  removal, water once, save, reload, sleep, pick one, replant, finish the harvest and
  lift the empty bed. Verify the opening supper and spring chapter still play through.

### F1 verification

The [native cultivation script](Playtests/cultivation-native.json) reached day three with
ten turnips from five plants, one seed left and the meadow bed lifted. The two refused
actions were planting a fifth seed and lifting an occupied bed. Both preserved the crop
and seed counts. The [spring walkthrough](Playtests/spring-native.json) still reached day
four with three paid deliveries and four turnips from the irrigated beds.

[Cultivation tests](TinyFarm.Core.Tests/TinyFarmCultivationTests.cs) exercise dry nights,
adjacent sites, removal, spring coverage, invalid saves and replay.
[Shell tests](TinyFarm.Core.Tests/TinyFarmShellTests.cs) cover exact spot selection by
keyboard, gamepad input and click-to-go. See [controls and commands](README.md#grow-a-garden).

## F2 calendar and crop tuning

Each year has four 28-day seasons. At 06:00 resolve each elapsed dawn
once in order, including sleep, exhaustion and clock skips. Read yesterday's care,
apply the season at this dawn, then start today's watering cycle with rain and irrigation.
No growth on a dry day. Never kill or reset a crop at a season boundary.

For a watered crop with base duration D, add 100% / D times the seasonal rate, cap
at 100% and harvest at the cap. Favoured seasons give ×1.5, neutral ×1, unfavoured
×2/3 (the interpretation of 33% slower). Use integer progress with threshold 6 × D
and daily increments 9, 6, 4. A six-day cabbage takes 4, 6 or 9 watered dawns.
Carry progress across seasons. Round only for display. F4 adds whole units for seed and soil quality.
The forecast runs the same calculation forward with
daily watering. Its percentage bonus or penalty refers to the next dawn.

The starting collection is entirely Old World. Keep potato, tomato and other New World
crops for a later introduction. All six can share beds. Prices include F3 tuning.
The last column shows picks per seed multiplied by base coins per pick. A turnip pick
yields two turnips worth five coins apiece.

| Crop | Base days | Favoured | Slow | Seed | Harvest |
| --- | ---: | --- | --- | ---: | ---: |
| Turnip | 3 | Spring | Summer | 2 | 1 × 10 |
| Radish | 4 | Spring, autumn | Winter | 2 | 1 × 11 |
| Carrot | 5 | Autumn | Summer | 3 | 1 × 16 |
| Cabbage | 6 | Spring | Winter | 5 | 1 × 20 |
| Spinach | 4 | Winter | Summer | 4 | 2 × 11 |
| Eggplant | 9 | Summer | Winter | 7 | 3 × 18 |

The [art sheets](TinyFarm/Assets/art/calendar/README.md) show a new sprout at planting,
leaves after first growth, a developing crop at halfway and a harvestable crop at full
growth. Inspect the individual spot with Q. Seed descriptions in pockets show affinity.
Rain follows a fixed seasonal schedule. It wets even newly tilled soil. Winter flurries
on clear days are decorative. Restoring the spring still irrigates both original sites.

### F2 verification

The [calendar run](Playtests/calendar-native.json) gathers the five extra packets,
buys another eggplant seed, harvests all six varieties and replants a mixed bed.
A dry night stalls growth. Rain supplies the next day. After a save and reload on
Spring 28, Summer 1 advances turnip from 9 to 13 of 18. The F3 run checks a regrowing
eggplant at 36 then 45 of 54. The original F2 save carried a first planting at 6 then
15 of 54. A separate native run advanced 112 nights to Spring 1 of year two.

The [calendar tests](TinyFarm.Core.Tests/TinyFarmCalendarTests.cs) compare the forecast
with actual growth for all 24 crop and season pairs, exercise each season crossing,
stay in Old Burrow through midnight and dawn, and check replay and save parity.
The [spring](Playtests/spring-native.json) and [cultivation](Playtests/cultivation-native.json)
routes now finish on days six and five respectively under F2 timing.

## F3 farm economy

Sela restocks four of each packet at dawn. Full-bed orders are all or nothing.
Each week one raw crop earns a 50% premium, rounded down per item. The 09:00 pickup
date determines the price. After the seventh morning's pickup the chest quotes the new
week. The catalogue projects each pick separately, including changes of season and year.

Spinach gets two cuts with three base days between them. Eggplant gets three picks
with four base days between them. An intermediate harvest preserves planting day,
ownership and bed water, including water applied before picking. The inspector shows
progress since the last pick. A final harvest frees just that spot.

### Kitchen

Harvest a crop to learn its recipe. Either carrot or cabbage teaches rolls. Experiments
remain available. The stove supplies water. Meal values stay fixed, so selling the raw
ingredients can be better in a bonus week.

| Dish | Ingredients | HP / SP restored | Rank 0 SP cost when known | Ships for |
| --- | --- | ---: | ---: | ---: |
| Pickled Radish | Radish, water | 2 / 8 | 3 | 14 |
| Cabbage Rolls | Carrot, cabbage | 10 / 16 | 13 | 44 |
| Spinach Stew | Spinach, turnip, water | 5 / 20 | 7 | 22 |
| Roast Eggplant | Eggplant | 8 / 10 | 8 | 23 |

### F3 balance checks

Net coins per **four-spot bed per watered day**, planted on day one of the season,
sold fresh before 09:00 on each pick day. Includes seed cost and market bonuses.
This measures one planting through its final pick. Holding stock, skipping water,
replanting and cooking will change the result.

| Crop | Spring | Summer | Autumn | Winter |
| --- | ---: | ---: | ---: | ---: |
| Turnip | 16.00 | 6.40 | 10.67 | 10.67 |
| Radish | 18.67 | 9.00 | 12.00 | 6.00 |
| Carrot | 10.40 | 6.50 | 21.00 | 10.40 |
| Cabbage | 15.00 | 10.00 | 10.00 | 6.67 |
| Spinach | 10.29 | 6.55 | 10.29 | 22.40 |
| Eggplant | 11.06 | 18.67 | 11.06 | 8.62 |

The [economy tests](TinyFarm.Core.Tests/TinyFarmEconomyTests.cs) run purchases,
watering, harvests and payouts for each combination plus six late-winter starts.
With zero coins and an empty farm the free turnip produces 10 coins on Spring 3.
That covers four seeds with two coins left. The [gamepad route](TinyFarm.Core.Tests/TinyFarmShellTests.cs)
cooks the starter soup before the first 09:00 pickup.

The [ten-day shell run](Playtests/economy-native.json) spends 8 of 12 coins on
radish seeds, saves during spinach regrowth, cooks all four garden dishes and eats
stew to recover 10 SP. Spring 6 pays 16 for a fresh radish, 14 for pickles and 44
for rolls. The balance reaches 78. These proceeds include starter ingredients.
Watch winter spinach in longer sessions. Both early cuts qualify for the first week's bonus.

## F4 field progression

Press **F** on the farm. The journal pauses time, shows the four previous crops in
reading order, and quotes the action on the bed directly ahead. **Q** selects the
sickle spot before opening the journal. Use arrows and Enter or click a button.

### Land and seed

* Each site starts with 80 fertility, 80 health and zero soil XP. The land retains
  all three, compost date and the last crop per spot even through lifting and saving.
  Only moisture resets each morning. An owned pick or seed cut costs 4 fertility and
  earns 1 soil XP. Repeating a crop in a spot costs 8 health. Changing it adds
  8 health, 4 fertility and 5 XP. The whole bed shares these effects.
* A site gains one level per 20 XP, capped at level 5. Healthy levels 3 and 5 each
  add one daily growth unit. If either gauge falls below 40 the soil modifier
  becomes −3. Dry crops still pause. A watered plant always gets at least one unit.
* Compost costs 4 coins per application, once per bed per farm day. It adds 32
  fertility and 12 health immediately. Free clover occupies an empty bed for two
  dawns, blocks tilling and planting, then adds 40 fertility, 50 health and 12 XP
  and clears the rotation history. Both gauges cap at 100.
* The sickle costs 2 SP and a ripe, player-grown plant including all remaining picks.
  It returns one seed and registers the next level at Sela's. Soil health must be
  at least 50. The new level cannot exceed Farming + 2 or 10.
  Registration improves the whole variety, including packets already in storage.
  Standing plants keep their level through regrowth. Older generations cannot
  advance the line again. Each even level adds one growth unit per watered dawn.
  Levels 5 and 10 each add one item per pick. The catalogue assumes fresh soil,
  while the bed forecast uses current soil and includes rotation for a new sowing.

### Farming skill and irrigation

Sowing gives 1 Farming XP, manual watering 2 per dry planted bed and each owned
pick or seed cut 5. The skill uses the character's existing rank curve. At rank 1
hold **G** for 0.45 seconds and release to affect a row of three in front for 3 SP.
At rank 3 hold for one second for three rows at 6 SP. Rank 5 discounts both by
1 SP. Slot 1 waters, slot 2 tills. Only valid targets light up. An empty charge
costs nothing and a charged hoe never removes a bed. Ordinary taps stay free.

Restore the spring at the chest to irrigate both fence beds. Buy upgrades in order
from the journal. Each takes effect now, on newly tilled sites and at every dawn.
Blue hoe dots show coverage. The [tool atlas](TinyFarm/Assets/art/fields/README.md)
supplies the journal, flowering clover and the three working structures.

| Upgrade | Coins | New coverage |
| --- | ---: | --- |
| Channel | 24 | Three sites below the trough at x = 8 |
| Waterwheel | 48 | Rest of the south meadow |
| Reservoir | 80 | West meadow |

### F4 playtest notes

The [field route](Playtests/fields-native.json) grows a full bed, takes three picks
and cuts the fourth plant for seed on Spring 3. That earns 26 XP against the first
25 XP threshold, six turnips and one level 2 packet. It composts the bed, grows
clover through a reload, charges both tools and verifies 10 units of spring growth.
The [spring route](Playtests/spring-native.json) funds the channel on Spring 7
with one coin left, then rotates turnip, cabbage and turnip. It builds the wheel
on Spring 16 and the reservoir on Spring 19 with five coins remaining.

The [resolver tests](TinyFarm.Core.Tests/TinyFarmFieldTests.cs) start both routes
below on Spring 1, buy four seeds each cycle and water daily. The third consecutive
turnip crop takes three dawns. Rotating fits a slower, more valuable radish crop
into the same seven nights. Both finish on Spring 8.

| Three full-bed cycles | Fertility | Health | Soil level |
| --- | ---: | ---: | ---: |
| Turnip, turnip, turnip | 32 | 16 | 1 |
| Turnip, radish, turnip | 64 | 100 | 3 |

A deliberately slow single-bed run with two dawns of clover after each full training
crop reaches its first level 10 turnip harvest on day 188. It starts with 160 coins
and ships each training harvest. Watch late-game returns from high-level repeat
crops and the pace of Farming XP when players maintain several irrigated beds.

## Later design targets

* **F5** — Plant one giant seed only in an empty bed. One plant grows and yields one
  identifiable specimen. Combine genetics, consistent care, soil, seasonal exposure
  and a small deterministic variation fixed at planting. Reloading cannot reroll weight.
  Prototype with cabbage. Compare the value to four normal crops.
* **F6** — Announce judging windows early enough to grow an entry. Let villagers react
  to size, quality and unusual seasonal choices. Make displaying or cooking a prized
  specimen a meaningful alternative to entering it. Missing a fair must leave the
  garden productive.
