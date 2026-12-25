# The Cellar

The first time the farmer goes downstairs, there are three empty crocks and
a little light from the kitchen. Years later, a bottle on the shelf might be
the last of the pineapple harvest from the winter Nell sat beside us.

Time is an ingredient. Give the player a reason to remember what went into a
batch, a decision about when to open it and somebody to share it with.
Build on [farming](FARMING.md), [Willowmere](VILLAGE.md) and
[the exchange](EXCHANGE.md). Let an early farm put its first turnips to work.

## Roadmap

- [x] **C1 · Beneath the Farmhouse**. Walk down from home, fill individual
  crocks, read batch cards and watch vegetables change over successive dawns.
  Take a young pickle or give it more time. Preserve the existing quick
  kitchen, cacao and trade loops.
- [x] **C2 · The Living Jar**. Collect cultures. Start with Bram's house
  culture, then meet growers, travellers and neighbours with their own
  traditions. Record sweetness, acidity, body and aroma in a tasting journal.
  Introduce ingredient quality and the first Cellarmanship levels.
- [x] **C3 · Grain & Honey**. Add a brewing room with vats, grain ales,
  maize beer and blossom mead. Work with Ada and Bram on mill and tavern orders.
- [x] **C4 · Fruit of the Vine**. Grow grapes and orchard fruits. Press fruit,
  make cider and wines including pineapple, and lay down vinegar for the kitchen.
- [x] **C5 · The Passing Years**. Distinguish completed fermentation from
  optional aging. Add barrels, bottling, blending and a reserve vault. Keep
  vintage, vessel, producer, remaining bottles and the story of each lot.
- [x] **C6 · The Cellarmaster**. Develop a named house culture across batches.
  Add equipment, a cool chamber and production specialisation. Let expertise
  reveal better choices and forecasts.
- [x] **C7 · An Acquired Taste**. Host tastings. Let villagers disagree, develop
  preferences, remember gifts and collaborate on new recipes. Offer equally
  interesting non-alcoholic choices.
- [x] **C8 · The Grand Vintage**. Enter competitions, take overseas commissions
  and bring out old bottles at village gatherings. Recall the farm, charter,
  teacher and friends from that vintage.
- [x] **C9 · Milk & Rennet**. Follow named milkings through two culture
  pots, yogurt, cultured butter, fresh cheese and long-aged wheels.

## Rules to carry forward

- A vessel owns one committed batch. Save its identity, recipe and start day.
  Later chapters should add culture, ingredient provenance and vintage details
  when the player can actually see and use them.
- Count farm dawns, including rest, time away and year boundaries. Use the
  calendar as the clock. No daily stirring chore and no loss for missing a date.
- Give the player an honest choice between cash now and tying up space for
  a different product. Show costs, outcomes and dates before commitment.
  Stop aging at a safe plateau. Keep full bags from wasting finished batches.
- Let the room tell the story. Empty, working and ready vessels should look
  different. Preserve recipes, friendships, trade and earlier saves.
- Future timing targets in game days are 4 for ale, 6 for mead, 7 for fruit
  wine and a season or more for a reserve. Test value per occupied day as
  well as value per crop. A TinyFarm season is 28 days.

## C1 · Beneath the Farmhouse

Available from the first morning. Use **E** at the hatch on the east side
of Hearth House. The lit stair at the back returns to the farmhouse.
Inspect a crock with **E** or use **Tab** anywhere for the book. Work on
all three crocks while downstairs. The book elsewhere is for planning.

Choose a vessel with **Left / Right**, then a recipe with **Up / Down**.
**Enter** packs an empty crock or takes the current jar. The same choices
are clickable. The cellar provides the brine. No equipment fees or daily
maintenance. Each batch uses the listed produce once and yields **one** jar.

| Ingredients | First dawn to take young | Young value | Fully mature at | Mature value |
| --- | --- | ---: | --- | ---: |
| 1 turnip | 1 · Crisp Turnips | 10c | 3 · Amber Turnips | 14c |
| 1 radish | 1 · Pickled Radish | 14c | 4 · Rose Radishes | 20c |
| 1 carrot | 2 · Carrot Curls | 21c | 5 · Sunset Carrots | 28c |
| 1 cabbage | 3 · Spring Slaw | 29c | 7 · Sauerkraut | 39c |
| 2 beans | 1 · Pickled beans | 23c | 5 · Jade Beans | 33c |
| 1 chili and 1 bell pepper | 2 · Pepper Rings | 25c | 6 · Ember Pickles | 37c |

Bubbles mark fermentation, green covers the young stage, and red cloth and
a wax seal mark maturity. At the second threshold the finished product
replaces the young one. A mature jar keeps indefinitely. There is no second
harvest. A filled vessel keeps its number, packing date and recipe through
saves and season changes. Finished goods stack by product in the bag.

**Value of waiting.** Taking a young radish frees the crock after one dawn.
Leaving it for three extra dawns adds 6c. If more radishes are coming in,
fast turnover can pay better. Cabbage earns another 10c over four extra
dawns. The culinary charter adds 5c at shipping. The book includes this
premium in its prices. Eating and gifting use ordinary inventory rules.

**Existing businesses.** The quick stove pickle, upstairs preserving crock
and cacao tray still work. Young radish and bean jars use the existing
products. Pick up beans young for Ember Bay's summer contract. After the
second seed trial, a cellar batch of beans or peppers can also earn the
first preserve milestone. Starting a cellar batch never takes over the
upstairs crock.

**Save version 19.** A version 18 farm gains the hatch, room and an empty
cellar. No existing stock or batches are converted. Batch numbers and the
current farm day guard against stale commands. A full bag leaves the
batch in the crock.

### Playtests

- [New farm](Playtests/cellar-native.json) grows the vegetables and packs
  radish, cabbage and carrot on Spring 6. Save downstairs, reload and check
  the book upstairs. Take the young radish on Spring 7 and refill with turnip.
  Collect mature turnip and carrot on Spring 11. Leave the cabbage for
  23 dawns until Summer 1. Ship all four jars for 95c, bringing the purse
  from 4c to 99c. Reload Spring 6 and take Rose Radishes on Spring 10.
- [Returning farm](Playtests/cellar-return.json) uses a copy of slot 1 from
  the [feast tour](Playtests/feast-native.json), day 94. Keep Bram's feast on
  day 93. Run two turnip batches alongside chili and bell pepper. Compare
  a young turnip with a mature one and take Ember Pickles on day 100.
- Branch from [Fields of Gold](Playtests/gold-native.json) before its day 36
  preservation step. Pack two beans downstairs and save on day 37. Take a
  jar of Pickled beans, then reload and wait until day 41 for Jade Beans.
- [Resolver tests](TinyFarm.Core.Tests/TinyFarmCellarTests.cs) exercise both
  outcomes for every recipe, saved batch identity, a year away, invalid saves,
  partial ingredients, a full stack, nutrition, charter pricing and the two
  preserving stations operating together.

[Rules and transactions](TinyFarm.Core/TinyFarmCellar.cs) ·
[Room and routes](TinyFarm.Runtime/TinyFarmCellarContent.cs) ·
[Artwork and generation prompts](TinyFarm/Assets/art/cellar/README.md)

## C2 · The Living Jar

Choose a vegetable on an empty crock. Press **X** to browse Cultures.
**Left / Right** changes the starter, **Up** cycles learned methods and
**Down** switches which produce to spend. **Enter** accepts the combination.
Back on Crocks, **Enter** packs it. The selection lasts until you close the
book. A sealed crock keeps its original choices. You can compare other
starters against it without changing the batch. Press **X** again from
Cultures for Tastings. All three pages also have clickable tabs.

### A shelf of starters

Cultures are reusable gifts. Earlier campaigns get credit for contacts
already recorded. The first number below changes the mature date in dawns.
Young dates stay fixed. A batch always has at least one young dawn.

| Starter | How it arrives | Days | Sweetness | Acidity | Body | Aroma |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Willowmere House | Bram, from the beginning | 0 | 0 | 0 | 0 | 0 |
| Abbey Reserve | Nell, first jar lifted | +1 | −1 | 0 | +1 | +2 |
| Orchard Bloom | Iona moves into Orchard Cottage | 0 | +1 | −1 | 0 | +2 |
| Mountain Hearth | Amaru's first potato seeds arrive | +1 | +1 | 0 | +2 | 0 |
| Ember Bay | Lale, trade or charter | 0 | +2 | 0 | −1 | +1 |
| Blue Strait | Oren, trade or charter | −1 | 0 | +2 | −1 | +1 |
| Fern Isle | Nima, trade or charter | 0 | 0 | +1 | 0 | +2 |

### Grade follows the vegetable

On a player-grown harvest, check the soil before the pick draws down fertility.
Fertility of at least 90 and health of at least 80 count as rich soil.
Tired soil always yields Standard. Otherwise, rich soil or seed level 2+
gives Choice. Both together, or level 5 seed alone, give Prime.
Older stock, starter plants and bought ingredients begin at Standard.

Grades share a stack. The bag shows counts for mixed or graded stock.
Ordinary uses and chest transfers take Standard first. The cellar defaults
to best first. Use **Save best** to keep scarce Prime stock. A two-unit
recipe averages its inputs at Standard 0, Choice 1 and Prime 2, rounding
half up. Choice adds one aroma. Prime adds one aroma and one sweetness.

### A spoon for Bram

Each flavour runs from 1 to 5. Add all effects to the young recipe before
clamping. Maturity trades one sweetness for one acidity and one body.
Both gold targets must be met at lift to earn 3c and one extra XP. Bram
takes a spoonful. You keep the whole jar for shipping, gifting or eating.

| Recipe | Sweetness | Acidity | Body | Aroma | Bram's marks |
| --- | ---: | ---: | ---: | ---: | --- |
| Turnip | 2 | 1 | 2 | 2 | Body 4, aroma 4 |
| Radish | 2 | 2 | 1 | 2 | Acidity 3, aroma 3 |
| Carrot | 3 | 1 | 2 | 2 | Sweetness 4, body 3 |
| Cabbage | 1 | 3 | 2 | 2 | Acidity 5, aroma 3 |
| Beans | 2 | 2 | 3 | 1 | Sweetness 3, body 4 |
| Two peppers | 3 | 2 | 1 | 3 | Sweetness 3, aroma 5 |

Cellarmanship awards 2 XP for young or 3 for mature, plus one for a
Choice or Prime blend and one for meeting the marks. The book keeps
lifetime XP and the 24 most recent tastings. Jars still stack by product.
Batch identity and flavour remain in Tastings after sale.

| Level | Total XP | Optional method |
| --- | ---: | --- |
| 1 | 0 | Classic uses the starter's natural timing |
| 2 | 4 | Quick saves a dawn, adds one acidity and costs one body |
| 3 | 10 | Slow adds a dawn, one sweetness and one aroma |

Save schema 20 preserves C1 batch numbers, ingredients already committed
and timing. Existing crocks use House, Classic and Standard. Past lifts
without recorded ingredients grant no retrospective XP.

### Balance check

The 378 combinations below use all seven starters, three methods and
three grades for each recipe. Each column counts combinations that earn
Bram's tip at the indicated time. This counts possibilities equally,
regardless of how early in the story each starter arrives.

| Recipe | Only young | Only mature | Both | Neither |
| --- | ---: | ---: | ---: | ---: |
| Turnip | 0 | 6 | 2 | 55 |
| Radish | 0 | 31 | 22 | 10 |
| Carrot | 5 | 6 | 5 | 47 |
| Cabbage | 0 | 14 | 12 | 37 |
| Beans | 5 | 6 | 5 | 47 |
| Two peppers | 9 | 3 | 28 | 23 |

Radish is forgiving. Turnip is the narrowest target, but Nell's free
starter meets both marks at maturity even with Standard produce and
Classic timing. Try Fern Isle on Standard peppers for the opposite
decision. A young jar earns 25c plus 3c after two dawns. Maturity loses
the tip but raises the base value to 37c after six dawns. Repacking early
pays better per occupied day when vegetables are plentiful.

### Playtest notes

- [Spring 1–19](Playtests/living-jar.json) starts fresh. Pick a radish,
  compost the bed, then pick the next. After four dawns in House, Standard
  scores 1/3/2/2 for 3 XP and Choice scores 1/3/2/3 for 5 XP and 3c.
  Compare same-day turnips in House and Abbey. The extra dawn changes
  body and aroma from 3/2 to 4/4. Quick Abbey cabbage matches both marks
  on its seventh dawn. Slow Choice carrots miss sweetness by one.
  Six notes, 24 XP and 9c in tips survive reload.
- [Winter 10–12](Playtests/living-jar-winter.json) uses a copy of slot 1
  from the [feast tour](Playtests/feast-native.json) on day 94. Five
  starters are already on the shelf. On day 96 Blue Strait turnips are
  mature while Mountain Hearth turnips and Ember Bay peppers are young.
  All three lifts yield 7 XP in total and make Nell the sixth keeper.
- A C1 slot with three working crocks on Spring 6 loaded with the original
  dates. The first Rose Radishes earned 3 XP on Spring 10 and the note
  survived a second save and reload.
- [Rules](TinyFarm.Core/TinyFarmCultures.cs) · [Grade selection](TinyFarm.Core/TinyFarmProduce.cs) ·
  [Tests](TinyFarm.Core.Tests/TinyFarmCultureTests.cs) · [Art and prompts](TinyFarm/Assets/art/cultures/README.md)

## C3 · Grain & Honey

The wheat door at the back right of the cellar opens into a brewhouse
with three independent vats. Walk up to one and press **E**. **Tab**
opens the book, **V** switches between brewing and crocks. Away from
the room you can check dates and try combinations without spending goods.

- **Left / Right** selects the vat. **Up / Down** chooses a recipe or the
  brew log. **X** cycles collected starters. **R** cycles learned methods.
- **Enter** commits one batch or bottles one ready drink. The vat foams
  until the due dawn, then wears a green ribbon. Leave it as long as you
  like. If the bag is full, it waits. The centre arch leads back to the cellar.
- Select **Brew log** to review the last 12 bottles. **Left / Right** turns
  the pages. **Enter** returns to the vats. Every choice is also clickable.

### The first flight

| Bottle | One batch | House dawns | Ship | Order | Counter |
| --- | --- | ---: | ---: | ---: | --- |
| Wheat Ale | 1 wheat sack | 4 | 12c | 17c | Ada, Willow Mill |
| Brown Ale | 1 wheat sack and 1 stoneground flour | 4 | 17c | 23c | Bram, Copper Kettle |
| Maize Beer | 1 maize and 1 cornmeal | 5 | 24c | 31c | Ada, Willow Mill |
| Blossom Mead | 1 blossom honey | 6 | 27c | 35c | Bram, Copper Kettle |

Sela sells two wheat sacks per day at 5c each. Mill a sack or an ear with
Ada and get two flour or cornmeal. The mill costs 2c and takes 60 minutes
before improvements. Barter one cornmeal and 4c for Lale's honey at
Willow Landing. Honey is still useful for cake, and cornmeal for Harvest
Bowls and exports. No separate brewing fee.

The first fill opens standing orders under **M**. Stock up or deliver
during business hours with the keeper present. Each keeper accepts one
of their two bottles each day and awards two friendship points up to
the usual cap. A full mill queue still allows a delivery. The square
commission, daily dish and the other counter's order stay available.
Bottles stack by recipe. They are trade goods and do not enter auto-eat.

### The cellar carries over

Use C2 starter and method adjustments on the following finished profiles.
The numbers run from 1 to 5 in the order sweetness, acidity, body, aroma.
Maize Beer takes the best fresh ear first. Its grade changes the profile
as in C2. Flour, sacks, meal and honey are Standard pantry inputs.

| Drink | House profile | Gold marks |
| --- | --- | --- |
| Wheat Ale | 2 / 2 / 2 / 2 | Body 3, aroma 4 |
| Brown Ale | 2 / 1 / 4 / 2 | Sweetness 3, body 4 |
| Maize Beer | 3 / 2 / 2 / 2 | Acidity 3, aroma 3 |
| Blossom Mead | 4 / 1 / 2 / 3 | Sweetness 5, aroma 4 |

Bottling gives 3 Cellarmanship XP. Meet both marks for an extra XP and
a 3c tip, independent of the final buyer. Quick and Slow unlock at the
same combined 4 and 10 XP as pickling. Nell still sends Abbey Reserve
after the first pickle. Brew notes and pickle tastings have separate
histories. Save schema 21 adds a room and starts with empty vats.

### Playtests and balance

- [Spring](Playtests/brewing-native.json) starts fresh. Complete the flour
  commission, buy three sacks over two mornings and fill two vats on
  Spring 2. Reload and check them remotely on Spring 6. Both ales give
  6 XP together and unlock Quick. Deliver both for 40c to reach 43c.
  Reload the same batches and ship them instead. The chest pays 29c
  for a balance of 32c. Each bottle earns 5c or 6c extra for the visit.
- [Summer](Playtests/brewing-summer.json) uses a copy of slot 2 from
  [The Merchant Seasons](Playtests/harbour-native.json) on day 45.
  Dispatch the maize shipment, barter with Lale, mill an ear and keep
  one for the vat. On day 50, beer is ready and mead is still brewing.
  On day 51, Ember Bay mead scores 5 / 1 / 1 / 4. Both bottles together
  earn 7 XP, 3c in tips and 66c in orders. The purse ends at 121c.
- At base mill fees a flour costs 3.5c from a purchased sack. Wheat and
  Brown Ale yield 12c and 14.5c above input cost on delivery, or 3c and
  3.625c per occupied dawn. Valuing maize and cornmeal at 6c each,
  beer returns 19c over inputs, or 3.8c per dawn. Mead costs a 6c bag
  plus 4c to barter. Delivery returns 25c over inputs, or about 4.17c
  per dawn, before any tip. Honey availability limits that advantage.
- A C2 day 19 save kept six tastings and 24 XP through the new door
  and a second save and reload. [Brewing tests](TinyFarm.Core.Tests/TinyFarmBrewingTests.cs)
  cover early actions, stale batches, locked choices, a full stack,
  year-long waits, profile changes and invalid history. [Commerce tests](TinyFarm.Core.Tests/TinyFarmCommerceTests.cs)
  cover venue hours, shared limits, next-day delivery and payouts.

[Brewing rules](TinyFarm.Core/TinyFarmBrewing.cs) · [Room](TinyFarm.Runtime/TinyFarmBrewingContent.cs) ·
[Art and prompts](TinyFarm/Assets/art/brewing/README.md)

## C4 · Fruit of the Vine

### The orchard and the press

The northeast farm gate leads to three permanent sites. Each costs 4c
once. Pick two fruit per harvest. The next cycle starts when you pick,
so fruit waits on the tree while you're away. No watering is needed.
The fruit book forecasts bloom at half growth and picking at full growth,
including season changes. A normal dawn adds six growth units, a favourite
season adds nine and winter adds four. Optional care during bloom costs
2 SP once per cycle and raises both fruit to Choice.

| Plant | First / repeat, normal dawns | Favourite | Fresh | Juice | Bottle | House, Classic | Ship |
| --- | --- | --- | ---: | ---: | --- | ---: | ---: |
| Grapevine | 6 / 4 | Summer | 5c | 7c | Grape Wine | 7 dawns | 26c |
| Apple | 8 / 5 | Autumn | 4c | 6c | Apple Cider | 4 dawns | 18c |
| Pear | 9 / 6 | Spring | 5c | 7c | Pear Wine | 7 dawns | 25c |
| Pineapple | [Glass Gardens](EXCHANGE.md) | Under glass | 14c | 17c | Pineapple Wine | 7 dawns | 41c |

In the brewhouse, one fresh fruit makes one jug immediately. The press
and vats use the best grade first. Choice survives pressing and gives
+1 aroma in the vat. Fresh pineapple competes with the curing tray.
Dried rings cannot go in the press. Give fruit or juice to a neighbour
(Ada loves grape juice), ship the jug, or commit it to one of the three
shared vats. The usual starters, methods, tasting targets, XP and log
apply. Mill and tavern contracts stay with the C3 brews.

One bottle of cider or wine occupies the independent vinegar jar for
three dawns and yields two Fruit vinegars worth 10c each. Decanting
teaches Orchard Slaw. One vinegar, an apple and 3 SP at the stove give
a 22c dish restoring 5 HP and 14 SP. Cider gains 2c in the jar. Souring
pineapple wine gives up 21c. Hold an apple and turn both vinegars into
slaw to bring in 44c against 26c for the cider and two fresh apples.

### Playtests

- [Spring 1–17](Playtests/vine-native.json) spends the starting 12c
  on all three sites. Tend grapes and apple on day 5 and leave the
  pear alone. Harvest all three on day 9. Press and fill three vats.
  Save and reload, then bottle the cider and start vinegar on day 13.
  Collect both wines and two vinegars on day 16. Cook the slaw, pick
  grapes a second time and save. A shipping branch earns 90c from
  grape juice, both wines, one vinegar and the slaw, then reloads
  the day 16 save with everything still in the bag.
- [Winter 2–9](Playtests/vine-winter.json) starts from a copy of
  slot 3 of the [Glass Gardens tour](Playtests/glass-native.json)
  on day 85. Pick fresh pineapple on day 86, press it and follow
  the matching recipe into a vat. Reload mid-batch and bottle on day
  93. The house bottle scores 4 / 3 / 2 / 3 and earns 3 XP.
- A C3 day 2 save retained its Wheat and Brown Ale through the
  upgrade. The Wheat Ale was ready as scheduled on day 6. The
  [orchard tests](TinyFarm.Core.Tests/TinyFarmVineTests.cs) exercise
  year changes, missed bloom, grade transfer, repeat picks, stale
  actions, full stacks, saved dates and all four vinegar sources.

[Orchard rules](TinyFarm.Core/TinyFarmVine.cs) ·
[Press and vat recipes](TinyFarm.Core/TinyFarmBrewing.cs) ·
[Artwork and prompts](TinyFarm/Assets/art/vine/README.md)

## C5 · The Passing Years

### From the vat to the label

A purple door on the right of the brewhouse leads to the reserve vault.
Use **E** at the furniture or **Tab** in the room. For a read-only visit
from elsewhere use **Tab** then **B**. The six tabs respond to **Up / Down**.
Use **Left / Right** to choose the vat or bottle. Confirm with **Enter**.

Keep bottling straight from any of the three vats for immediate sale,
orders or vinegar. Alternatively, leave the drink in a ready vat, open
an empty barrel in the vault and draw the batch. This frees that vat,
records its finish in the brew log and awards the same XP and possible
tip once. One barrel holds one batch and gives one bottle. The age clock
starts at transfer, even if the finished drink waited weeks in the vat.
Bottling freezes the flavour and value. A full bag leaves the barrel intact.

| Time in wood | Finish | Ship premium | Oak | Mulberry |
| --- | --- | ---: | --- | --- |
| 0–6 dawns | Young | 0c | Base profile | Base profile |
| 7–27 | Rested | 5c | +1 body | +1 aroma |
| 28–111 | Reserve | 14c | Also −1 acidity | Also +1 sweetness |
| 112 onward | Heirloom | 25c | Stable | Stable |

The first week earns 0.71c per occupied dawn. The next three weeks
earn another 0.43c per dawn and the remaining three seasons 0.13c.
A long wait buys a keepsake with a higher price per harvest. A small
farm with frequent harvests can earn more from rotating barrels.

### Racks, reserve cabinet and blending

- Two independent wine racks hold nine bottles each. A blue cabinet holds
  twelve reserves or heirlooms. A blend needs both parents to qualify.
  **X** switches between bag and storage. A stored bottle cannot ship,
  fill an order, become vinegar or be blended until retrieved.
- New labels retain the Hearth House producer, recipe, grade, vat,
  batch number, starter, method, fermentation start, vessel, transfer
  and sealing dates. Vintage follows the year fermentation began.
  The count on a label includes the whole surviving lot across bag,
  chest and shelves. Pre-C5 bottles are unmarked and retain base value.
- Blend two single bottles from the bag into two bottles of one new lot.
  **X** cycles partners and **R** reads the other label. Each flavour
  axis averages the parents rounded up. Price per bottle is the average
  rounded down, plus 1c. Body of at least four from one drink and aroma
  of at least four from the other raise that bonus to 4c. These pairings
  make Velvet Bell. Different known years take the name Turning Year.
  Other pairings make House Blend. Finished blends cannot be blended again.
- The shipping chest pays for each label individually. When a stack
  has different prices the cheapest leaves first, then the oldest lot
  number. The same rule applies to orders and vinegar. Blends ship as
  their own product and do not fill single-recipe requests.

### Playtests

- [The two racks](Playtests/vault-native.json) uses a copy of slot 3
  from [Fruit of the Vine](Playtests/vine-native.json), day 13. The
  grape and pear vats finish on day 16. Age them separately for one
  season, reload with both barrels full and check the seven-day price.
  On day 44, bottle the oak grape wine for 40c and mulberry pear wine
  for 39c. Store one on each rack. Reload, retrieve both and blend
  Velvet Bell for 86c. Put one in reserve, ship its twin for 43c
  and take the last bottle home on day 45.
- [The two years](Playtests/vault-years.json) uses a copy of slot 2
  from [the winter farm](Playtests/vine-winter.json), day 86. Draw
  pineapple wine on day 93. Leave it 114 dawns, then bottle it on day
  207 for 66c. Make a second pineapple wine and bottle it directly for
  41c. Deposit both, retrieve the cheaper one, return it and reload.
  The chest pays 107c. Revisit day 214 and blend both vintages for
  two 54c bottles of Turning Year. Keep one on the east rack.
- [Tests](TinyFarm.Core.Tests/TinyFarmVaultTests.cs) cover each age
  boundary, a 375-day wait, duplicate actions, grade effects, full
  shelves, a full inventory, reserve eligibility, unmarked bottles
  and invalid label histories.

[Rules](TinyFarm.Core/TinyFarmVault.cs) · [Transfers](TinyFarm.Core/TinyFarmVaultResolver.cs) ·
[Artwork and prompts](TinyFarm/Assets/art/vault/README.md)

## C6 · The Cellarmaster

A taste can outlast a harvest. Give a line of starter its first jar,
raise it through four generations and choose what to pass down. A
bottle in the vault can still be the last of the first generation.

### The workshop

The snowflake door on the left of the cellar opens from day one.
Use **E** at the bench, scales or bath. **Tab** opens the workshop
in the chamber. Elsewhere, **Tab** then **H** opens it for reference.
Use **Up / Down** for pages, **Left / Right** for choices and **Enter**
to confirm. The starter, installed tools and bottle appear in the room.
Mist hangs over the bath and gold sparks signal a finished bottle.

### Keeping a house culture

- At 2 Cellarmanship XP, choose one permanent line for free. Goldfinch
  gives +1 sweetness, Briar Rose gives +1 aroma and Green Glass gives
  +1 acidity. This becomes the default for new crocks and vats. Other
  starters remain available, including Bram's original Willowmere House.
- Finish **2, 5 and 9** batches with the farm's starter to raise it to
  generations 2, 3 and 4. Each time, add one point to sweetness, acidity,
  body or aroma. Each trait can be taught once, including the founding
  flavour. All tasting scores still cap at five.
- A young jar counts as much as a mature one. Drawing a vat into wood
  counts immediately. Bottling the barrel, chilling and blending grant
  no further credit. An older generation still helps the line grow.
- The log, jar and vintage keep the generation, tools and trade used
  when the vessel was filled. Installing a coil or switching trades
  leaves sealed batches and their payment unchanged.
- At 10 XP the forecast compares every known starter and method across
  six pickles and eight brews. It checks both jar ages, ranks by marks
  met, then earliest finish, then cash bonus. The estimate uses the
  best produce on hand, falling back to Standard for missing inputs.
  It can help plan a planting before the ingredients are in the bag.

### Equipment and trades

| Permanent upgrade | XP | Cost | Effect |
| --- | ---: | ---: | --- |
| Stone weights | 2 | 10c | +1 body for new crocks |
| Copper coil | 4 | 18c | New vats finish one dawn earlier, minimum two |
| Ice bath | 10 | 30c | One single bottle gains +1 aroma and 7c after six dawns |

Choose one trade at 10 XP for free. After seven dawns, pay 8c to
change trades. Each change starts a new seven-day commitment.

| Trade | Effect |
| --- | --- |
| Pickler | Mature a dawn earlier and earn 2c per mature jar. Keep at least one young dawn. |
| Brewer | +1 body and 2c for finishing a vat, including a transfer to wood. |
| Vintner | With an installed bath, finish a bottle in three dawns for +1 aroma and 10c total premium. |

The bath takes a single unchilled bottle from the bag. It stays safe
there until collected, even if the bag fills up. Ice preserves the
lot, year and age in wood. The finish follows the parent into a blend.
It cannot be repeated or applied to a blend. An unmarked bottle
from an older save keeps its unknown provenance.

### Balance and playtests

- [Briar Rose](Playtests/master-native.json) starts from spring 1.
  Found the line after the first cider on day 13. Shipping the first
  three bottles pays 69c. Fit the coil for 18c and put the second
  pressing in vats. Cider takes three days instead of four and wine
  takes six instead of seven. Fit the bath and choose Vintner on day
  20. On day 23 the 18c cider has five aroma and a 28c price. Train
  body to meet both grape wine marks. Store the G1 cider on the west
  rack after raising G2.
- [The next morning](Playtests/master-shipping.json) uses slot 1
  from Briar Rose. Retrieve the cold cider, ship it and check the
  day 24 receipt for 28c. Browse all fourteen forecasts from home.
- [Goldfinch](Playtests/master-return.json) takes a copy of slot 2
  from [The Passing Years](Playtests/vault-native.json), day 45.
  Keep the old Velvet Bell blend. Choose Brewer on day 49, chill
  cider for six dawns and change to Pickler on day 56. Both wines
  still earn the Brewer payment. Buy weights with 12c left, grow
  turnips and pack three crocks. Lift one young on day 61 and two
  mature on day 62. Only the mature pair earns the extra 2c each.
  Three more mature jars bring Goldfinch to G4 on day 64.
- The bath pays for itself after five ordinary bottles or three
  Vintner bottles. Changing to Vintner solely for the extra 3c per
  bottle takes three bottles to recover the 8c fee. A farm with
  several vats can keep the bath busy alongside a different trade.
- [Tests](TinyFarm.Core.Tests/TinyFarmMasterTests.cs) compare all
  fourteen forecasts with actual batches, check costs and timing,
  preserve old generations across saves and cover inventory limits,
  duplicate actions, barrel transfers and blending.

[Rules](TinyFarm.Core/TinyFarmMaster.cs) · [Forecast](TinyFarm.Core/TinyFarmForecast.cs) ·
[Artwork and prompts](TinyFarm/Assets/art/master/README.md)

## C7 · An Acquired Taste

Ada wants enough bite to wake her up over the millstones. Mara
asks for bread. After a few visits, the part she used to flinch at
is the part she waits for.

### A window seat at the Copper Kettle

Use **Tab** at the tavern or **Tab** then **T** anywhere to open
the table book. **Up / Down** changes pages and **Left / Right**
browses them. Hosting follows Bram's kitchen hours and actual presence.
The fair can pull him away. Invitations are a short scene in the book.
They leave the guests' regular routes intact.

- On **Host a tasting**, **X** and **R** change the two seats. Choose
  a serving, then press **Enter**. One serving feeds both neighbours.
  The invitation can be used once a day. Giving a gift with **P**
  remains a separate daily choice for each neighbour.
- **History** keeps twelve sittings, including the date, sample, four
  flavour scores, guests, original verdicts and friendship gained.
  Dislikes grant 0, Accepts and Likes grant 1, and Loves grants 2.
  Friendships still cap at 24. A tasting uses the serving even if
  someone dislikes it. A declined personal gift stays in the bag.
- **Neighbours** keeps the most recent cellar gift and a list of
  tastes for each resident, even after a sitting leaves History.
  **X / R** browses the list. A second day with the same product
  improves future reactions by one step. A fourth day adds another.
  Sharing and giving the same thing on one day counts once. A
  returned gift adds no practice. Different lots teach familiarity
  with the same drink, while their individual flavours still matter.
- **Cook together** shows each neighbour's idea and ingredients.
  Share two different products with them, including at least one
  hosted tasting. An accepted gift can supply the other taste.
  Make the first dish at the tavern for two friendship points.
  Afterwards use the same page at home or the tavern to repeat the
  recipe. Each dish consumes one of each ingredient and restores
  6 HP and 16 SP when eaten. A collaborator loves their own dish.

### What to bring

All eight collaborations can be reached without brewing. Nell and
Elias only accept alcohol-free invitations and gifts. Juice, young
and mature jars, and all eight new foods work for everyone. Choice
juice adds aroma. Stacked jars use their standard recipe and age,
since a jar in a stack has no individual batch identity.

A tasting can select a particular lot from the bag. The four scores
come from the bottle, including its starter, method, wood, ice and
any blend. Both years appear for blends. A personal gift uses the
least valuable bottle of that product first, breaking ties by lot,
and shows the selection before confirmation. Racks, the bath, the
chest and reserve storage stay out of reach.

| Collaborator | Seeks | Avoids | Recipe | Ingredients | Ships |
| --- | --- | --- | --- | --- | ---: |
| Mara | Sweetness | Acidity | Amber Toast | Crisp Turnips and wheat | 21c |
| Ada | Acidity | Sweetness | Rose Pinwheels | Pickled Radish and flour | 28c |
| Bram | Body | Acidity | Golden Hotpot | Amber Turnips and a fresh turnip | 26c |
| Nell | Aroma | Body | Bellflower Cooler | Pear juice and carrot | 25c |
| Elias | Acidity | Body | River Glass | Apple juice and spinach | 24c |
| Sela | Sweetness | Body | Garnet Ice | Grape juice and apple | 19c |
| Iona | Aroma | Acidity | Pear Blossom Tea | Pear and apple juice | 19c |
| Corin | Body | Sweetness | Sunset Skewers | Pineapple and Crisp Turnips | 35c |

Iona and Corin join the list after their households move in.
Established favourites still win. Otherwise a score of four in
the preferred flavour earns love. A strong unwanted flavour with
a weak favourite can put a guest off. The first reaction stays in
History as the guest acquires a taste for it.

### Playtests

- [Pickles for breakfast](Playtests/circle-pickles.json) grows turnips,
  serves a young jar on day 6 and a mature jar on day 8. Keep another
  young jar and buy a wheat sack to make Amber Toast with Mara.
- [The orchard table](Playtests/circle-native.json) starts a new farm.
  On days 19 and 20 Ada loves apple juice and Mara dislikes it. The
  fair closes the tavern on day 21. Mara accepts the same juice on day
  22. On day 23 Sela tries grape juice and helps make Garnet Ice.
  Make another at home and serve it to Elias and Nell on day 24.
- [The cellar gift](Playtests/circle-return.json) uses a copy of slot 1
  from [Briar Rose](Playtests/master-native.json). Retrieve the chilled
  cider from the west rack. Trying to serve it to Nell leaves all 79c
  of bottles intact. Serve lot 4 to Bram and Sela. Give Bram grape wine
  from lot 5, reload, compare his two tastes and see his Golden Hotpot
  idea. He recalls the gift by lot the next day.
- [Tests](TinyFarm.Core.Tests/TinyFarmCircleTests.cs) exercise the
  long-term tasting log, every collaborator, both new households,
  accepted and declined gifts, full bags, storage, duplicate actions,
  malformed memories and repeat cooking.

[Palates](TinyFarm.Core/TinyFarmCircle.cs) · [Hosting and memory](TinyFarm.Core/TinyFarmCircleResolver.cs) ·
[Artwork and prompts](TinyFarm/Assets/art/tastings/README.md)

## C8 · The Grand Vintage

One bottle can become a prize, a passenger or a memory. Ask which
occasion matters before taking it off the rack. You can see the exact
entry and the reward before parting with it.

**Tab** then **G** opens the book anywhere. It opens directly at the fair,
at a hosted feast and at the unlocked pier. Use **Up / Down** for pages,
**Left / Right** for servings, **Enter** to confirm and **X** to change
destination or turn a blend label over. Racks and the shipping chest
stay out of the selection. Identical items from different lots have
separate entries. A winning serving leaves the bag.

### Two cups in Willowmere

On the 21st, during the square's regular 06:00–22:00 fair, each farm can
enter the **Garden Cup** once with juice, pickles or a joint dish and
the **Cellar Cup** once with a brew or blend. Giant judging still has
its own entry. Earned rosettes hang on the stall until closing.

Sum the four flavour scores and count the seasonal trait twice.
A reserve adds two points. Silver begins at 14. Beat the named rival
for gold. A tie leaves the trophy with the rival. These are fixed
seasonal benchmarks, so reloading never changes the result. The prize
is the serving's sale value plus 10c, 20c or 30c for bronze, silver
or gold. Bottle value includes wood, blending and cold finishing.

| Season | Count twice | Garden rival | A gold dish | Cellar rival |
| --- | --- | --- | --- | --- |
| Spring | Aroma | Rue's Petal Tea · 15 | Bellflower Cooler · 16 | Linn's May Mead · 16 |
| Summer | Acidity | Kit's Lime Brine · 15 | Rose Pinwheels · 16 | Pell's Sour Ale · 17 |
| Autumn | Sweetness | Rue's Plum Ice · 15 | Garnet Ice · 16 | Linn's Late Perry · 18 |
| Winter | Body | Kit's Root Pie · 16 | Golden Hotpot · 17 | Pell's Oak Red · 18 |

### One place in the hold

The three seed trials open a separate cellar commission alongside
ordinary harbour cargo. Sign from any scene. Nima requests Aroma 3+
for Fern Isle, Oren requests Body 3+ for Blue Strait and Lale requests
Sweetness 3+ for Ember Bay. A dry serving travels just as well.

The buyer pays sale value plus 8c, two coins per point in the signing
season's trait, 3c for the post office and 6c for the merchant charter
when present at signing. Signing keeps the selected lot in view.
Hand it over at the pier during a 09:00–17:00 visit by the listed
deadline. An unfilled request lapses once no crossing remains. A sent
parcel waits indefinitely for payment from the next crossing onward.
You can claim it once. Regular letters, imports and charter
qualification still run through the harbour.

### Keep this one for supper

Use **H** at the long table from noon, or host the village feast
between 16:00 and 21:00. The actual guest sits with you on **Raise
a glass**. Each parent label must be from an earlier calendar year
or have spent 28 dawns in wood. An unmarked bottle cannot qualify.
All eight dishes made with neighbours work for an alcohol-free
toast, including for Nell and Elias. Once per gathering, friendship
rises by 1–3 points according to the guest's acquired taste, up to
the usual cap. Look for the glasses on the long table and talk to
your guest the next day.

Version 26 records the number of beds tended, current charter and
closest neighbour with their bond at vat filling. The batch already
identifies the teacher through its starter. Earlier vintages retain
their original dates, teachers and barrel histories without guessing
at friendships. The guest can recognise their name on either parent
of a blend. The album holds sixteen recent occasions, newest first.
Lifetime ribbon, payment and toast counts survive older pages dropping
out. Spent labels participate in provenance checks without becoming
inventory again.

### Playtests

- [First spring](Playtests/vintage-fresh.json) starts with a new farm.
  Plant the orchard, press fruit and brew cider. On day 21 a graded
  apple juice scores 15 for 26c, cider scores 13 for 28c. Reload with
  both entries recorded and 54c.
- [The old blend](Playtests/vintage-native.json) uses a copy of slot 2
  from [the vault](Playtests/vault-native.json). On day 49 inspect both
  labels of Velvet Bell. Pass up 63c to share it with Bram. Reload and
  visit him next morning.
- [The winter crossing](Playtests/vintage-sea.json) uses slot 3 from
  [the long aging run](Playtests/vault-years.json). Send the younger
  pineapple wine to Lale on day 216. Open the 114-day heirloom with
  Bram on day 217. Collect 53c on day 219 and reload with 182c.
- [Names on the label](Playtests/vintage-origin.json) begins with
  [winter fruit](Playtests/vine-winter.json), slot 2. Fill the middle
  vat on day 86. Age its wine in oak from day 93 to day 133. See a
  gold preview at 17 points and 85c. Bram recognises the name on the
  bottle when you open it together instead.
- [Competition and commission tests](TinyFarm.Core.Tests/TinyFarmGrandTests.cs)
  cover scoring, order expiry, payment, exact lots, archival integrity
  and vintage age. [Feast tests](TinyFarm.Core.Tests/TinyFarmFeastTests.cs)
  cover a shared dish with Nell.

[Rules](TinyFarm.Core/TinyFarmGrand.cs) · [Transactions](TinyFarm.Core/TinyFarmGrandResolver.cs) ·
[Artwork and prompts](TinyFarm/Assets/art/vintage/README.md)

## C9 · Milk & Rennet

Two small blue pots sit on the left of the farmhouse stairs. On the
right, a screw press can take one wheel each morning. The farm supplies
the equipment, starter cultures and thistle rennet from the first day.
Hilda sells milk for 8c. The [barn](LIVESTOCK.md#l4--a-barn-of-our-own)
gives the player a reason to remember whose milk was in the pot.

### From one milking

- Press **Tab** then **Y** to read the dairy book anywhere. Work in the
  farmhouse cellar. Press **E** beside a dairy table to open its station.
- **Left / right** selects a pot, an aging shelf or Notes. In an empty
  pot use **X** for the milk lot, **up / down** for the recipe and **R**
  for the starter. **Enter** commits the displayed amount. A committed
  batch retains its source, culture generation, recipe and set date.
- At maturity press **Enter** to collect. For rennet curds choose
  **Enter** to drain fresh cheese or **R** to press a wheel. The press
  releases at dawn. A wheel takes the first free shelf until cut.
  **Enter** cuts a ready wheel and fixes its age. **Up / down** in Notes
  browses the last twelve finishes. Every control also has a button.
- A mature pot, uncut wheel or full bag can wait. Time follows farm
  dawns even away from home. Nothing spoils. No stirring or turning chore.

### Cultures and returns

| Pot | Bottles | Hearth | Brook | Base shipment |
| --- | ---: | ---: | ---: | ---: |
| Yogurt | 1 | 1 dawn | 2 dawns | 7c |
| Cultured butter | 1 | 2 dawns | 1 dawn | 8c |
| Rennet curds, drained fresh | 2 | 2 dawns | 2 dawns | 10c |

Each emptied pot returns a spoonful to its starter and earns 2 Cellarmanship
XP, including pots emptied into the press. The third generation of either
starter sets curds in one dawn. Choose Hearth for a thick yogurt or Brook
for a sharper spoonful. Butter and drained cheese use the same ingredients
as Hilda's stock in pastry recipes. Yogurt and cut wheels can be eaten,
gifted or shipped. Ada loves yogurt, Bram loves all wheels and Hilda loves
the two older finishes.

| Wheel age from pressing | Finish | Base shipment | Extra over draining fresh |
| --- | --- | ---: | ---: |
| 7–27 days | Young wheel | 21c | 11c |
| 28–111 days | Autumn gold | 38c | 28c |
| 112 days and up | Yearling reserve | 74c | 64c |

A weekly young wheel gives about 1.57c extra per occupied shelf day.
A whole year gives about 0.57c extra per day with one milking and one
pressing. One shelf can turn over while a special wheel stays on the
other. Rich milk adds 2c to a finished item at pickup. Buying milk for
yogurt costs more than shipping the bowl earns. It is an early way to
eat, give gifts or start a culture before restoring the barn.

### Labels and saves

A named bottle remembers the animal's name at collection, species, date
of production, original feed and richness. Holding milk through a later
breakfast keeps the first diet. Use two bottles from the same lot to make
curds. Brush a goat before milking to get a pair. Shop milk and bottles
already in inventory at migration form a shared plain lot. For an older
milking still waiting in the stall the book marks the missing diet as
an earlier milking.

Save version 32 keeps labels alongside the real inventory. Transfers,
eating, ordinary recipes and gifts take plain stock first, then the oldest
label in stack order. At the dairy table the selected lot takes priority.
A finished label stays with an item even when its note ages out of the
book. The journal retains a copy after shipping or eating.

### Play routes

1. Start a new farm. Visit the Salt & Cleaver and buy one bottle.
   Try curds with too little milk, then set Hearth yogurt. Return the
   next morning and take a bowl. Check the first label.
2. Load the L5 farm on Spring 1 of year three. Switch the silo to Auto.
   Brush and milk Hazel and Pippin. Set Hearth yogurt and Brook butter
   in parallel. Save and reload with both pots full. Collect on Spring 2.
3. Use the new morning's two named lots to set curds. Drain Hazel's
   rich cheese on Spring 4 and press Pippin's wheel. Check day 7, reload
   at day 28 and cut at day 112. Reload on Spring 4 of year four. Check
   the goat, hay diet, Brook generation, age and dates in Notes.

[Rules and labels](TinyFarm.Core/TinyFarmDairy.cs) ·
[Transactions](TinyFarm.Core/TinyFarmDairyResolver.cs) ·
[Tests](TinyFarm.Core.Tests/TinyFarmDairyTests.cs) ·
[Artwork](TinyFarm/Assets/art/provisions/README.md#milk--rennet--c9)

## Verification

Play from a new farm and an earlier campaign. Visit the actual room, compare
young and mature yields, run multiple vessels, leave for a season and reload
mid-batch. Check duplicate actions, insufficient supplies, inventory limits,
commerce and the next dawn. Keep native tours, balance notes and art sources
beside each milestone.
