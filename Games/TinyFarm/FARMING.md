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
- [x] **F5 · Giant cultivation** — One giant seed occupies all four spots. Give the
  specimen its own art, weight and identity. Follow it from planting through storage.
- [x] **F6 · Village life** — Seasonal requests, preferences, fairs and displays. Play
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

## F5 giant cultivation

The **V** Giant Garden on the farm covers all six Old World varieties. Reach Farming 1
and spend four matching ordinary packets and 3 SP to breed one giant seed. This uses the
same seed budget as a full bed. Seeds are stackable, survive pickup in storage and take
the variety's registered level when planted. Face a tilled, empty bed and choose Sow.

Each bed has one optional giant care record. The first spot holds the plant and the
record reserves all four spots. The plant count stays one. A giant cannot be divided,
sickled, planted over, lifted or covered with clover. All four spots participate in
rotation at sowing. Picking costs 16 fertility, grants 4 soil XP and clears the bed.
The farmer earns 4 XP at sowing and 20 at harvest. Water and compost work as usual.

A giant needs the full ordinary growth cycle including all regrowth intervals, plus
one base day. It yields a single keepsake, even for spinach and eggplant. The
[giant art sheets](TinyFarm/Assets/art/giants/README.md) have four poses per crop.

### Weight and ownership

* A serial assigned at sowing follows the specimen from the bed to pockets and the
  shipping chest. The site, variety, serial and planting day fix a variation of
  −3 to +3 percentage points. Replaying the same planting reproduces the result.
* Each seed level above 1 adds 3% of the reference mass. Each watered dawn contributes
  a soil score of (health + fertility − 160) / 8 plus 2 per soil level above 1.
  The seasonal contribution is +6, 0 or −6 for favoured, neutral or slow growth.
  Average these combined scores over wet dawns, truncating toward zero.
  Each missed watering pauses growth and subtracts 6 percentage points, capped at 30.
* Weight freezes at maturity. The **V** forecast assumes daily water and unchanged soil,
  including future changes in season. The game stores the final weight in grams and
  retains the care history. A 1.08 kg penalty for one missed cabbage watering was
  verified independently of variation.
* Keep a specimen in pockets or deposit it for safe storage. In **V**, select its
  variety and browse individual specimens. Only a marked giant in the chest sells
  at 09:00. Keep safe cancels that mark. No giant enters ordinary cooking stacks or
  fills a crew order. Festival judging and displays remain part of F6.

### F5 balance checks

The base price starts with the full output of four ordinary plants at the same level.
Pay for the extra base day proportionally, capped at 20%, then multiply by the
specimen's weight relative to the standard for its level. Round once to the nearest
coin. This avoids rewarding higher genetics twice. Weekly demand applies to the
underlying produce at pickup. Timing matters because all the value ships at once.

The [resolver tests](TinyFarm.Core.Tests/TinyFarmGiantTests.cs) buy packets and
grow both alternatives. The last two columns below are coins per bed-day for a
Spring 1 start at level 1 on fresh soil, after seeds and before weekly demand.
The comparison excludes SP. Every row includes all picks and daily water.

| Crop | Giant base days | Standard kg at Lv1 | Four ordinary | One giant |
| --- | ---: | ---: | ---: | ---: |
| Turnip | 4 | 8 | 16.00 | 14.33 |
| Radish | 5 | 4 | 12.00 | 11.75 |
| Carrot | 6 | 6 | 10.40 | 10.50 |
| Cabbage | 7 | 18 | 15.00 | 15.60 |
| Spinach | 8 | 3 | 10.29 | 10.75 |
| Eggplant | 18 | 9 | 11.06 | 11.39 |

Across 60 pairs, the median giant returned 102.2% of ordinary net coins per day.
The range was 79.6% to 134.6%, with the biggest differences where both options
round to the same number of dawns or an extra dawn matters on a short crop.
Each variety ran at levels 1 and 10 at the start of all four seasons, plus level 5
on Spring 1 and level 1 on Spring 27. Check first-pick cash flow and seasonal
market premiums separately when tuning festivals.

The [native route](Playtests/giants-native.json) earns Farming 1 with turnips,
ships eight, buys four cabbage packets and sows on Spring 4. It reloads during
growth, picks a 19.44 kg cabbage on Spring 9 and reloads with it in storage.
The chest keeps it through the next pickup. Marking it then earns 151 coins on
Spring 11 during cabbage week. The campaign ends this check with 183 coins.

## F6 village life

This festival proof of concept uses one recurring farm fair. The player can grow, sell
and cook normally on judging day. **H** opens the board from the farm. A HUD reminder
gives the next date from the first morning. The board accepts one ordinary delivery
each season, independent of the fair or the supper storyline.

| Season | Neighbour | Bring from pockets | Coins |
| --- | --- | --- | ---: |
| Spring | Mara | 2 turnips | 15 |
| Summer | Sela | 2 eggplants | 54 |
| Autumn | Mara | 2 carrots | 48 |
| Winter | Sela | 2 spinach | 33 |

The request pays three times the standard unit price. Mara likes sweet roots for her kitchen.
Sela looks for produce she can roast or sell fresh. On days 7, 14 and 28 she visits in
the morning and gives a tip about tomorrow's market.

### One seasonal show

* Choose a harvested giant from either inventory. Displaying it clears the shipping mark.
  The [stand](TinyFarm/Assets/art/fair/README.md) references the same numbered specimen
  even if it moves between pockets and chest. Taking it down leaves it protected.
* Mara sets up on day 20. On day 21 from 06:00 until 22:00, put one giant on display,
  review the price and press Enter twice to hand it over. The village takes the giant.
  The farm keeps the last result and lifetime ribbon count. Skipping preserves the display.
* Size scores one point per whole percent of the standard weight for that crop and seed level.
  Care starts at five, loses two per dry dawn down to zero, then adds one per seed level above
  the first. Rarity adds ten when the show falls in the crop's slow season and its recorded
  growth has more slow wet dawns than favoured ones.
* Bronze adds 10 coins to base specimen value. Silver starts at 100 points and adds 20.
  Gold starts at 110 and adds 30. Compare the next shipping quote before committing.
* The existing Dominatus NPC controller uses recurring seasonal schedule windows, normal
  scene travel and local walking. At 18:00 Sela weighs staying near the scales against
  her need to rest. The board accepts entries until closing even if she heads home.
  Mara's Dominatus conversation reads the displayed crop and result before returning
  to her regular supper dialogue. Awards and ownership stay in the resolver.
* Shell schema 6 upgrades F5 campaigns to world version 21 with empty fair records.
  The board is transient. Reloading never confirms a pending entry.

### F6 playtest

The [native route](Playtests/festival-native.json) delivers two turnips and ships six.
After buying four cabbage packets the player has 37 coins. The same 19.44 kg cabbage
from F5 scores 108 for size, 5 for care and 0 for rarity. Gold pays 131 coins, bringing
the balance to 168. Cabbage week would have paid 151 earlier, so a player chasing
cash has a reason to sell. On Summer 1 the player buys four eggplant packets, plants
and waters one, and keeps 140 coins. The route also skips judging from a separate
checkpoint, verifies the display survives, then reloads to check both conversations
and a saved award. The tests cover serialized replay, duplicate awards, stale requests,
shipping protection, all six size standards and the schedule across New Year.
