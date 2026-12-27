# TinyFarm · The Wild Harvest

Farming rewards cultivation. Foraging rewards paying attention. A player who
stops on the way home for a handful of berries should enjoy the same woods
as a player who keeps track of rain, trains a truffle hog and tends an orchard.

## Ground rules

- Teach a place before teaching probabilities. Recognisable landmarks, shapes,
  sounds and journal hints should let a player find the same patch twice.
- Leave Riverside's reliable hen-of-the-woods and wild mint available for
  Mara's supper and the spring repair. Let people walk without owning livestock.
- Bristles are a pig's farm product. Truffles require going out with a fed
  adult hog. Preserve the day's scents across revisits and reloads. Only a
  successful dig spends the outing.
- Keep wild foods distinct from livestock fodder and overseas introductions.
  Give ordinary finds modest value. A walk should complement a small farm.
- Put harvest state in the simulation. A full bag, failed action, scene change
  or reload must never consume or duplicate a find. Missed days and heavy
  gathering always have a path to recovery.

## Implementation and playtest ladder

- [x] **W1 · Into the Green** — Walk into Whisper Wood, expand the habitats
  and gather twelve new wild ingredients. Show what is growing, what was
  picked and how to get home. Test on foot, with a pig, after a full bag,
  at dawn and after loading a pre-W1 farm.
- [x] **W2 · After the Rain** — Let season, moisture, canopy, temperature
  and recent harvests govern each patch. Compare selective and full harvests,
  resting, recovery, long sleeps and deterministic weather windows.
- [x] **W3 · The Naturalist** — Meet Rowan, an expedition guide working on a
  natural history of the valley. Record specimens, observations and quality
  in an illustrated field guide. Learn identification and foraging skills.
  Keep unknown finds out of the kitchen until identified.
- [ ] **W4 · A Nose for Treasure** — Give hogs individual, heritable search
  traits and scent training. Use Dominatus for signalling and investigation.
  Compare a novice, a veteran and a young hog trained by a retired champion.
- [ ] **W5 · The Woodland Pantry** — Dry mushrooms, preserve fruit and bring
  herbs and umami into the kitchen. Try wild mushroom omelettes, truffle
  butter, aged wheels, cordials and expedition stocks with Bram and Hilda.
- [ ] **W6 · The Invisible Harvest** — Discover regional house cultures through
  wild ingredients and preserve their provenance in the cellar. Compare two
  batches made with different cultures and bring an old vintage to a tasting.
- [ ] **W7 · The Mushroom Garden** — Cultivate straw beds, hardwood logs,
  shaded sheds and living host trees. Establish a slow truffle orchard.
  Test first harvests, mature yields and the hog's role beneath the trees.
- [ ] **W8 · Beyond the Old Trail** — Open deeper forest, mountain and dungeon
  expeditions. Find rare plants and luminous fungi. Test equipment, route
  planning, returning early and carrying discoveries home.
- [ ] **W9 · Keepers of the Wild** — Restore logs, host trees and paths.
  Let village decisions change habitat health. Test visible consequences
  across seasons, recovery and the impact on neighbouring livelihoods.
- [ ] **W10 · A Natural History of Willowmere** — Complete the guide with
  Rowan. Use the village event calendar for seasonal gatherings, exceptional
  specimens and the stories behind rediscovered species. Check later years
  remember the player's contributions.

W2 replaces W1's daily refill. Identification, new preparations and long-term
habitat management belong to later rungs. Keep each rung playable on its own.

## W1 · Into the Green

Mara's supper request opens the river road. Stand by the wooden sign north
of the Riverside path and press **E**. Cross Bramble Glade to the north
sign for Whisper Wood. The south paths retrace the walk. The old basket
on Spinner's Green still starts a hunt and leads back to the green.

| Habitat | Find | Coins | Appreciated by |
| --- | --- | ---: | --- |
| Riverside | Watercress | 1 | Elias |
| Riverside | Wild garlic | 1 | Bram |
| Riverside | Sorrel | 1 | Mara |
| Riverside | Fiddlehead | 2 | Sela |
| Bramble Glade | Wild strawberry | 2 | Mara |
| Bramble Glade | Blackberry | 2 | Sela |
| Bramble Glade | Elderflower | 1 | Nell |
| Bramble Glade | Wild thyme | 1 | Bram |
| Whisper Wood | Porcini | 3 | Bram |
| Whisper Wood | Oyster mushroom | 2 | Mara |
| Whisper Wood | Morel | 3 | Ada |
| Whisper Wood | Hazelnut | 2 | Nell |

Press **E** beside a ripe plant. The twelve species together have a base
value of 21 coins for one of each, spread over multiple seasons. Berries
restore 1 HP and 3 SP, hazelnuts 1 HP and 4 SP. All twelve can be gifted
or shipped. On a new farm the chest already holds starter seeds. If it
fills up, withdraw a seed packet into a freed pocket and deposit the next
find. The journal tracks local finds, giving priority to Mara's
quest at Riverside and to the hog's clues on a hunt.

The same clearing and hand-picked patches serve both routes. Save schema
38 records an on-foot visit until the player leaves or is brought home at
bedtime. Earlier saves gain the twelve fresh patches. Existing hunt records,
depleted quest mushrooms and the salt outcrop retain their previous state.

### Play routes

- [Native walk](Playtests/w1-native.json) — Start a farm, clear Old Burrow,
  answer Mara, gather the eight opening finds, reload in the clearing and make supper
  at home. Sleep and pick the same fiddlehead again the next day.
  The route uses ordinary movement and interaction controls.
- [Resolver and save tests](TinyFarm.Core.Tests/TinyFarmWildTests.cs) —
  Check distance, full stacks, duplicate picks, supper, shipping, the return
  route and forced rest. A walker cannot dig even when standing at the oak.
- On a copy of an older save before the ivory dig, gather a ripe find first.
  Confirm the outing remains available. Inspect the birches, dig, save,
  reload and return to Spinner's Green. Check only one dig was charged.

The [art notes](TinyFarm/Assets/art/foraging/README.md) record the generation
prompts and atlas layout.

## W2 · After the Rain

Try this on the first three days. Pick fiddleheads on Spring 1 and again
in the rain on Spring 2. Leave the watercress alone. On Spring 3 the fern
shows cut stems and needs two more dawns. The cress has two clumps, and a
single **E** gathers both. Follow the trail and look for paired morels.
Wait until Spring 7 for a full-strength fern after another shower.

### Reading a patch

Green dots in the local journal count ripe patches. A season name tells
you when a dormant species comes back. Dry straw means the patch needs
rain or cooler weather. Cut stems give way to a shoot on the last day of
rest. A small, thin plant can be harvested but will take longer to recover.
Two clumps give two items. Both have to fit in the bag or the patch stays
intact. **x2 soon** means leaving a ripe plant alone until the next dawn
will produce a pair. A hot morning can close the window instead, so the
journal checks tomorrow's conditions before making that recommendation.

| Habitat | Spring | Summer | Autumn | Winter |
| --- | --- | --- | --- | --- |
| Riverside | All four | Watercress, sorrel | Watercress, garlic, sorrel | Watercress, garlic |
| Bramble Glade | Strawberry, elderflower, thyme | All four | Blackberry, thyme | Thyme |
| Whisper Wood | Oyster, morel | Oyster, porcini | Oyster, porcini, hazelnut | Oyster, hazelnut |

These are possible finds. Wet ground, heat and recent picks narrow the list.
Mara's mushroom and mint keep their own quest rules. Hand gathering still
leaves the hog's dig available.

### Simulation

- At 06:00 use the farm calendar, including every dawn during a long rest.
  Open ground remembers up to three days of precipitation, the canopy five.
  Summer shortens both windows by a day. The bank stays damp. Wood is two
  degrees cooler than the open glade. Snow freezes patches until the thaw.
- Each successful pick adds three pressure to that patch, including a double
  pick. Lose one each dawn, even in the off season. Zero is full strength,
  one or two is thin, three to five is resting. The morning after precipitation
  doubles a full-strength harvest if the patch can grow that day. Nothing
  spends pressure on failed actions. Five dawns without a pick always clear it.
- Save schema 39 stores pressure on each forage node. A W1 save starts a
  picked patch at three and all other patches at zero. Reconstruct weather
  from the date, so revisiting or reloading cannot reroll a harvest.

### Year-one balance trial

The [112-day test](TinyFarm.Core.Tests/TinyFarmWildTests.cs) resolves real
gather and sleep actions on three copies of one farm. It skips travel,
removes the finds after counting them, and values them at base prices.
The middle strategy skips thin patches and waits through rain unless a pair
is already ripe. The journal strategy skips thin patches and waits only
when the journal predicts a pair.

| Strategy | Picks | Items | Spring coins | Summer | Autumn | Winter | Total |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Take all ripe finds | 268 | 268 | 140 | 82 | 125 | 68 | 415 |
| Skip thin patches and wait through rain | 220 | 319 | 174 | 60 | 156 | 98 | 488 |
| Follow the journal | 237 | 336 | 174 | 88 | 159 | 98 | 519 |

Summer rewards taking porcini during the shower. The next clear day is
too hot. All three farms converge to identical patch states after five
unharvested dawns.

The [native walk](Playtests/w2-native.json) uses the actual trail, interactions,
bed and save slots. It checks the spring recovery cycle, summer drought,
autumn porcini and winter thaw. Run it with an isolated save root.

## W3 · The Naturalist

Rowan used to lead expeditions over the pass. She has come home to write
a natural history of the valley. Her survey station stays in Bramble Glade
so a player can bring her a sketch on any walk. The survey covers the
twelve W1 patches. It leaves the opening quest ingredients and the hog's
finds alone.

### First walk

1. Gather the four riverbank plants. Each successful pick leaves a dated
   sketch in your book. You can ship the harvest and keep the sketch.
2. Follow the north sign. Press **E** beside Rowan in the yellow cape,
   **Enter** to join, then **Ask Rowan** to identify a specimen. Browse
   with **Up / Down** or select **Next sketch**. Rowan works for free.
3. Pick the low berry. Open **U** away from Rowan and examine the plate.
   Press **Enter** for the first feature or **X** for the second. Both
   answers are clickable. A mismatch leaves the sketch and fruit intact.
4. Identifying a species reveals its name, Rowan's notes and its uses on
   every stack. Unidentified finds stay out of meals, experiments and
   gifts. A page remembers first and most recent dates, weather at the
   last pick, total units, last grade and personal best.

### Fieldcraft

| Named and gathered | Skill | Effect |
| ---: | --- | --- |
| 2 | Careful picking | A fully rested patch gives Choice ingredients |
| 4 | Identification | Compare the illustrated traits anywhere |
| 8 | Rain harvest | Both units of a rested flush are Prime |
| 12 | Completed survey | All rested harvests are Prime |

Thin patches always yield Standard. Grade is set when gathering. Repeated
picks, reloads and rechecking a page never award extra species credit.
Standard, Choice and Prime units share the ordinary inventory stack.
Chest transfers move lower grades first. Shipping pays an extra coin for
each Choice unit and two for each Prime unit. The W2 balance table reports
base prices before these bonuses.

Schema 40 preserves the names of wild ingredients already held when a W2
save is loaded. These pages start without invented observations and count
towards the survey only once the species is gathered again.

### Play routes

- [Native survey](Playtests/w3-native.json) uses a fresh save root. Walk to
  Rowan, retry a berry identification, finish spring with Prime morels,
  gather summer blackberries and finish with autumn hazels and porcini.
  Reload and check the watercress page after a Prime pick.
- [Simulation tests](TinyFarm.Core.Tests/TinyFarmWildTests.cs) cover blocked
  food and gifts, wrong answers, duplicate credit, saves, all four ranks,
  split graded stacks and a 7-coin shipment of Prime morel and Choice sorrel.
- [Illustrations and prompts](TinyFarm/Assets/art/foraging/README.md) cover
  the portrait, overworld sprite and botanical plates.

### First survey results

In a new native game the route reached eight entries on Spring 1. The four
riverbank sketches unlocked field identification at Rowan's camp. A wrong
answer on the strawberry plate kept the sketch for a second try. Three
glade finds and the oyster mushroom unlocked Prime pairs before the first
rain. Spring 3 added two Prime morels and Summer 1 added the blackberry.
Hazelnuts and porcini finished the survey on Autumn 3. A return to the
original watercress patch produced a Prime specimen and preserved the
Spring 1 observation through save and reload.

The first three ranks reward a thorough first walk. The last requires
seasonal visits. These dates describe one route. There is no deadline.
