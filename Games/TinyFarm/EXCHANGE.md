# The Seeds Beyond the Sea · Exploration and Exchange

A seed crosses the sea in somebody's pocket. A few years later a child complains that
the family has potato stew every Tuesday. The player remembers planting the first one.

Build on the [farm](FARMING.md) and [Willowmere](VILLAGE.md). A successful introduction
changes what people grow, what Bram cooks, what Sela buys and what the neighbours bring
to the fair. Leave room for farms that specialise. The exchange must work in both directions.

## Roadmap

- [x] **E1 · The Last Ferry**. Reopen the abandoned river landing. Show repairs in stages,
  hear the old crew's story, call the first boat and meet visiting traders on a timetable.
- [x] **E2 · Seeds Beyond the Sea**. Welcome Amaru, a visiting grower with their own
  agricultural traditions and goals. Introduce potatoes and tomatoes, reciprocal gifts
  of seed, planting stock and the first pages of the Cultivator's Almanac.
- [x] **E3 · The Experimental Kitchen**. Choose a technique and ingredients. Save discoveries,
  provide useful clues after failures and let players repeat known preparations easily.
- [x] **E4 · A Changing Table**. Collaborate with cooks over several days. Track adoption
  for each crop. Change menus, orders, gardens, home furnishings and conversation.
- [x] **E5 · Fields of Gold**. Complete the staple wave with maize and squash. Bring in
  beans and chilies, mixed planting, milling and preserving. Follow with sweet potato,
  peanut and sunflower as processing expands.
- [x] **E6 · The Merchant Seasons**. Overseas letters and contracts, travelling specialists,
  rare imports and a choice of agricultural exchange, merchant harbour or culinary destination.
- [x] **E7 · The Glass Gardens**. Conservatory cultivation, cacao, vanilla, pineapple,
  perennial care, curing and confectionery.
- [x] **E8 · A Place at the Table**. Host a feast shaped by actual harvests, discoveries,
  friendships and visiting communities. Let the farm continue after the celebration.

## Act I · The Last Ferry

Walk from Willowmere to the remains of the ferry landing. The first trip should tell the
player why the route mattered. Let Nell remember the ferry call, Elias uncover a route,
and the player provision the crew and pay for repairs. Corin can contribute if he lives
here. Neither East Lane cottage nor any permanent improvement choice should gate the story.

Keep a visible record of what was built. A ruined landing, fresh timber, an open pier
and a boat alongside should be distinguishable with the HUD hidden. Give the first
crossing a moment of its own. Subsequent boats have published hours, named passengers
and something useful to exchange. Missing a visit costs time, never the storyline.
Keep the existing village, roads and saves usable. Stop before the first overseas seeds.

### E1 · Implemented route

From the square walk east past both cottages, even if they are boarded up. Take the path
at the boat sign. Use **E** at the broken pier and pull the rope. **Y** opens the log from
anywhere. Transactions require standing at the pier. Check the crew's current whereabouts
in the log, then talk to Nell and Elias in either order. Nell remembers the call, Elias
charts the new channel. On an ordinary evening around 17:30 try Bell Chapel and the
Copper Kettle. That works before the river road to Mara's mushrooms opens.

| At Willow Landing | Change in the world |
| --- | --- |
| Give a piece of wood from the farm tree, or buy a reclaimed beam for 6c | The crew replaces the rotten boards with a frame. Corin recognises his old joint if he lives here. |
| From the next dawn, contribute two turnips and 8c | Bram feeds the crew. The last shift lays the deck overnight. |
| Ring twice at the repaired pier from 09:00 until just before 17:00 | Tavi answers and pilots the first boat in. Go tell Nell who came back. |
| Every three days from that first call | Tavi and Zora alternate until 17:00. One cargo per visit. Missing a boat keeps the next date intact. |

Tavi pays 8c for a turnip. Zora takes one flour for 7c and two rock salt. These are
short shore visits with their own conversations and cargo. The visitors travel on the
boat and meet you at the pier. They do not occupy permanent households. Passenger travel,
a wider market and overseas crops belong to later chapters.

The [landing timeline](TinyFarm.Core/TinyFarmFerry.cs) records the bell, crew, dates
of work, first call, latest trade and Nell's reply. The visitor is derived from the first
sailing and the farm clock. This survives skipped weeks and year boundaries. Shell
version 11 adds the [new scene](TinyFarm.Runtime/TinyFarmFerryContent.cs) beyond the
existing street. Older campaigns start with the ruins. See the
[paintings and prompts](TinyFarm/Assets/art/ferry/README.md).

### E1 playtest notes

- The [native tour](Playtests/ferry-native.json) starts with 12c, harvests the starter
  bed, sows four seeds and chops the farm tree. It reloads during framing on Spring 1,
  provisions the crew on Spring 2 and calls the pilot on Spring 3. One new turnip brings
  the purse from 4c back to 12c. The pilot leaves at five. Nell hears the news that evening.
- On Spring 6, a 5c wheat sack and 2c at Ada's mill make two flour. Zora's purchase
  restores the 7c, leaving one flour and two salt. The tour checks the visitors on
  Autumn 4, Winter 3 and Year 2 Spring 2. The Spring 6 cargo and Nell's reply persist.
- In a second run, selling one of the original turnips financed the reclaimed beam.
  With only one left, the crew had to wait for the next harvest. A missed evening
  call delayed opening to Spring 5. Skipping Spring 8 left Spring 11 on the board.
- A copy of the V6 Spring 8 save kept both East Lane choices, seed collection and
  both story decisions through the upgrade and a fresh save at the landing.
- [Ferry tests](TinyFarm.Core.Tests/TinyFarmFerryTests.cs) cover access, stale and duplicate
  actions, inventory capacity, invalid timelines, save round trips, replay and both ends
  of the service window. The first approach pauses the clock. A 16:59 call opens
  the cargo log at docking so the player can finish before the 17:00 departure.

## Act II · Strange Seeds

Keep the current seasonal growth multipliers, giant varieties and crop levels where
applicable. Give new plants their own agricultural identity. Dig potatoes and save tubers,
let tomatoes ripen over repeat picks, mill tall maize and give trailing squash room to
spread. Let growers teach the preparations they already use. Experiment locally to find
what works in Willowmere. Send fine local seed back and receive news of what grew.

Track each introduction separately. The almanac should show the origin, introducer,
dates of arrival and first harvest, growing method, best line, current adoption and clues
for missing preparations. Save milestones as they happen. Allow recovery if a player
eats, sells or loses the last planting stock.

| Adoption | Evidence | Visible consequence |
| --- | --- | --- |
| Unknown | No encounter yet | No local supply |
| Introduced | The first exchange | An illustrated entry and planting clues |
| Cultivated | Successful local harvest | Propagation and tasting opportunities |
| Understood | Growing method and preparations learned | Neighbours can offer advice |
| Established | Planting stock shared and repeat demand met | Local stock, orders and gardens |
| Traditional | Households and festivals embrace it | Everyday meals and seasonal traditions |

For the potato, try two harvests, a contribution of planting stock, three dishes, two
appreciative households and a tavern delivery as the establishment goals. Tune after play.
Late-game value comes from better stock, specimens, processing and cooking.

### E2 · Seeds Beyond the Sea

Amaru grew up sorting potatoes on the high terraces of Puna. They now tend a trial
bed with their sister behind the sea wall at Luma. Their question for Willowmere is
which valley crops will take to the coast. Their grandmother's trick for finding
a potato eye and their niece's first turnip give the two farms a shared story.

Amaru comes ashore with Zora, starting three days after Tavi answers the bell.
They return together every six days. No favour, cottage, fee or cargo deal is required.
The ordinary trade and the seed exchange are independent. The ferry log points to the next
visit. **U** opens the Cultivator's Almanac anywhere, or press **Right** in the open
ferry log. The clock pauses to read. The first meeting and all mail transfers take
place beside the pier.

| Milestone | What changes |
| --- | --- |
| Meet Amaru | Accept three seed potatoes. The first illustrated plate opens and the packet is selected. |
| Offer one local seed | Choose any of the six local crops. Either crew takes a packet, including on the day you meet. Its level is recorded at departure. |
| Return sailing | From 09:00 three days later, collect a personal reply and two tomato seeds. A late parcel waits at the pier indefinitely. |
| Correspond again | Send another local seed after collection. Replies alternate two seed potatoes and two tomato seeds. Letters retains the latest reply while another is on its way. |
| First pick | Introduced becomes Cultivated. The plate keeps the arrival and first harvest dates with years, pick count, best line, origin, method and kitchen clue. |
| Keep a line | On Crops, consume a tuber for one planting or a tomato for two. Amaru offers one replacement per crop per visit if the bag, chest and regular beds hold no viable stock. |

| Crop | Base days | Faster | Slower | Ordinary yield | Shipping | Giant base |
| --- | ---: | --- | --- | --- | ---: | ---: |
| Potato | 5 | Spring, Autumn | Winter | 3 tubers once | 5c each | 12 kg |
| Tomato | 6 | Summer | Winter | 3 picks of 1, 2 base days apart | 9c each | 7.5 kg |

A fresh hill leaves 10c after reserving a tuber. A complete vine leaves 18c and two
plantings after saving one fruit. Seed quality, sickle selection, irrigation, giant
breeding and fair entries use the existing farm systems. Keep the starter chest,
Sela's stock, daily pairs, market bonuses and Iona's glasshouse local at this stage.
Kitchen methods belong to E3 and village adoption to E4.

The [exchange ledger](TinyFarm.Core/TinyFarmExchange.cs) is optional on existing
farms. Shell save version 12 preserves E1 dates and cargo. Local harvest records
start on upgrade. The [illustrations](TinyFarm/Assets/art/exchange/README.md) include
Amaru, both packets, the plates and all four stages at both sizes.

### E2 playtest notes

- The [native tour](Playtests/exchange-native.json) reopens the route on Spring 3,
  meets Amaru on Spring 6, sends a turnip seed and reloads with the letter pending.
  Two potatoes planted that day yield six tubers on Spring 10. One is saved for planting.
- The Spring 9 reply opens the tomato page. Two vines yield six tomatoes over Spring 15,
  17 and 19. A reload retains both first harvests. One fruit ships for 9c and two supply
  the four seeds for a giant. The improved bed delivers a 7.88 kg specimen on Summer 1.
- A copy of an E1 Spring 3 save missed the Spring 6 visit, met Amaru on Spring 12
  and collected the undelivered parcel on Year 2 Spring 2. Both dates survived a reload.
- [Exchange tests](TinyFarm.Core.Tests/TinyFarmExchangeTests.cs) exercise hidden stock,
  location and time, repeat requests, changing seed levels, recovery, full pockets,
  forged saves and replay. Earlier tours still use all six local lines.

### E3 · The Experimental Kitchen

Amaru's gift brings three kitchen notes. The first parcel from Luma adds six more.
At the home stove, press **X** to change books. The notes start as memories with
a small tool sketch. Once you make the dish it gets a name, painting, tasting
note and repeatable recipe. The Almanac counts preparations per crop, including
both uses of tomato sauce. Ferry Stew counts toward both crops.

Experiment with one of each selected ingredient. A wrong method leaves everything
on the counter and points to another tool. A near miss suggests a missing ingredient
or one to put aside. The first clue is deliberately less direct than this advice.
A failed trial costs 2 SP and gives no experience. The preview shows a ceiling on
discovery cost so it cannot give away the answer. A learned dish shows its exact
cost. Cooking skill reduces that cost. Eat a finished meal at the stove or from
your bag, or ship it at the farm chest.

Zora supplies sweet green bell peppers to Sela for 5c each once the tomato parcel
arrives. They are available all year. Pepper cultivation and hot chilies can follow
in the crop expansion. Three Treasures is a hearty winter meal you can cook any time.

#### Notebook spoilers

| Discovery | Tool | One of each | HP | SP restored | Ships |
| --- | --- | --- | ---: | ---: | ---: |
| Ember Potato | Oven | Potato | 4 | 6 | 8c |
| Tomato Sauce | Hearth | Tomato | — | — | 12c |
| Tomato Fans | Board | Tomato, rock salt | 3 | 8 | 14c |
| Hill Dumplings | Hearth | Potato, stoneground flour, water | 7 | 12 | 18c |
| Garden Bake | Oven | Eggplant, tomato sauce | 10 | 16 | 40c |
| Three Treasures | Pan | Potato, bell pepper, eggplant | 12 | 18 | 44c |
| Potato Cakes | Pan | Potato, stoneground flour | 5 | 10 | 15c |
| Ruby Salad | Board | Tomato, radish | 5 | 12 | 26c |
| Ferry Stew | Hearth | Tomato sauce, potato, carrot, water | 12 | 20 | 46c |

Water is supplied. Flour comes from Ada's mill and rock salt from the farm outcrop
or Zora. Sauce is a real ingredient. Making one jar lets you cook one bake or one stew.
[Recipes and notes](TinyFarm.Runtime/TinyFarmKitchenContent.cs) use the existing
craft resolver, bag limits, experience and recipe memory. Shell version 13 adds
the new definitions without changing E2 histories. [Kitchen art](TinyFarm/Assets/art/kitchen/README.md)
and [discovery tests](TinyFarm.Core.Tests/TinyFarmKitchenTests.cs) cover this chapter.

#### E3 playtest notes

- The [native route](Playtests/kitchen-native.json) grows a second bed of local
  vegetables alongside Amaru's introductions. On Spring 9 the entire 12c from E1
  covers a 5c wheat sack, 5c pepper and 2c milling. Both bags of flour get used.
- On Spring 10 trying a potato at the hearth costs 2 SP and keeps all six tubers.
  Moving to the oven discovers Ember Potato for 5 SP. Eating one restores 6 SP.
  Cakes and dumplings follow. The first saved recipe survives a reload.
- On Spring 15 a tomato becomes sauce for 5 SP. On Spring 17 a pan of potato and
  eggplant prompts the missing pepper. Three Treasures costs 8 SP at Cooking 1.
  At full health and 10 SP, eating it refills the remaining 10 SP.
- On Spring 19 a second jar costs 2 SP from the notebook. Garden Bake and Ferry
  Stew each use a jar. A reload keeps all nine entries, with Cooking at level 2.
  An E2 save also learns, saves and reuses a new recipe after upgrade.
- The initial prototype exposed the recipe through its cost and spelled out all
  ingredients up front. The final run keeps the better hints for a failed trial.

### E4 · A Changing Table

The [Table page](TinyFarm.UI/TinyFarmTablePresentation.cs) opens in the Almanac after
meeting Amaru. Potatoes and tomatoes have independent histories. A cook can build a
reputation on one crop and leave the other for another year.

| [Stage](TinyFarm.Core/TinyFarmTable.cs) | What changes it | What you see |
| --- | --- | --- |
| Unknown | Before the first packet | The crop has no page yet. |
| Introduced | Receive planting stock | A page with the grower's story and growing advice. |
| Cultivated | Pick the first harvest | Bram can sample one through **P** or **U → Table** beside him. Either uses today's gift. |
| Understood | Harvest and discover a preparation in the kitchen | After a night to think, Bram can work on a batch during tavern service. |
| Established | Give Sela one planting after meeting the goals below, then sleep | Local seed, cash sales, commissions, beds in the square and provisions in the shop and at home. |
| Traditional | Join the fair supper with **H** from noon on the 21st after establishment | The Almanac remembers the first fair. Later suppers carry the house dishes alongside the seasonal course. |

Bring two more of the same crop to the Copper Kettle. Preview the two dishes using
**Up / Down**. Confirm once to cook together. The choice stays with this farm.
The following morning the dish joins **M** at the tavern, with no daily limit.
Bram puts a basket or jars by the tables. The daily special still rotates.

| Crop | First recipe | Second recipe | Local planting | Bram's order |
| --- | --- | --- | --- | --- |
| Potato | Quay Chowder, 12c, 6 HP / 10 SP | Copper Crisps, 11c, 5 HP / 9 SP | 7c | Two potatoes, 18c |
| Tomato | Slow Ribbons, 16c, 8 HP / 12 SP | Tide Toast, 14c, 5 HP / 11 SP | 12c | Two tomatoes, 26c |

The village needs two picks, three different preparations, a dish on sale and two
neighbours who have received a meal with the crop. Two plants picked on the same day
count. Tomato Sauce counts as a preparation. Serve it in Garden Bake or Ferry Stew to
count as supper. Ferry Stew contributes to both crops. Each neighbour counts once per
crop, even after repeat gifts. Bram has his own step. Tavern plates work too.

Nell returns an unfamiliar whole tomato. After a tomato dish, she will accept one.
[Neighbours' remarks](TinyFarm.InputMan/TinyFarmTableTalk.cs) recall a particular
recipe, the first service or a fair. There is no deadline. The fair comes back each
season. The board asks for supplies every four days from establishment. When dates
collide the newer request moves a day later. Accepted jobs keep the order they started
with. The East Lane post bonus still applies.

Version 14 keeps the tasting, recipe, batch, planting and first fair dates in the
village save. E3 kitchen discoveries and remembered suppers count on upgrade.
[Art sources](TinyFarm/Assets/art/table/README.md) and
[focused tests](TinyFarm.Core.Tests/TinyFarmTableTests.cs) cover the four outcomes.

#### E4 playtest notes

- The [native route](Playtests/table-native.json) starts with an empty farm. Two potato
  plants yielded six on Spring 10. Three went to kitchen experiments, one to Bram and
  two to a batch on the 11th. Ada took Potato Cakes and Nell took Hill Dumplings.
  Quay Chowder went on sale on the 12th. The last seed potato went to Sela. The first
  planter and an order appeared on the 13th.
- Two vines supplied six tomatoes across Spring 15, 17 and 19. Sauce, a sample,
  two for Tide Toast, Tomato Fans and one for propagation used the entire harvest.
  Garden Bake used the sauce. The two saved seeds covered both Sela and the next planting.
- Nell returned the raw fruit on the 15th, loved Tomato Fans on the 19th, tried Tide
  Toast at home on the 20th and accepted a whole tomato on the 27th. The Blossom Fair
  served both house dishes with turnip broth on the 21st. A reload kept both traditions.
- On Summer 1 a reopened potato order paid 18c for two potatoes grown from a 7c local
  tuber. One potato remained. Buying chowder for 12c left 13c in the purse.
- A copy of an E3 farm retained all nine recipes, offered a tomato on Spring 19,
  replanted from saved seed and chose Slow Ribbons on the 25th. A reload preserved
  that decision with the potato menu still open.

### E5 · Fields of Gold

Bram sends the new menu downriver. After the tomato parcel, **U → Fields** shows
what Amaru wants to try next. Collect each set at Willow Landing, beside the pier
while Amaru is visiting with Zora. These gifts leave the seed mail and cargo schedules
alone. Each set adds two planting units of every variety and four bag slots.

| Seed collection | Requirement | What Amaru brings |
| --- | --- | --- |
| A handful of gold | Receive tomatoes and establish either potato or tomato through Sela | Maize and squash |
| A ladder of leaves | Harvest squash and collect cornmeal from Willow Mill | Climbing beans and hot chilies |
| Oil for the winter | Harvest beans and chili and collect a finished jar | Sweet potatoes, peanuts, sunflowers and bell peppers |

**U → Crops** saves two seeds per fruit or one planting per sweet potato. A lost
line can be replaced by Amaru. Sela buys produce and orders packets as soon as a
trial crop has its first harvest. Her imported bell peppers remain available from
the first tomato letter. Growing them opens the same ingredient to farm production.
Bram's two permanent E4 menu choices remain intact.

#### The eight crops

| Crop | Best season | Base days | Yield per pick | Picks | Ship each | Local packet |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Maize | Summer | 7 | 3 | 1 | 6c | 9c |
| Squash | Autumn | 8 | 2 | 1 | 10c | 10c |
| Beans | Summer | 5 | 1 | 3 | 7c | 10c |
| Chili | Summer | 6 | 1 | 3 | 8c | 12c |
| Sweet potato | Autumn | 7 | 3 | 1 | 6c | 9c |
| Peanut | Summer | 6 | 3 | 1 | 5c | 8c |
| Sunflower | Summer | 8 | 2 | 1 | 9c | 10c |
| Bell pepper | Summer | 5 | 2 | 3 | 3c | 6c |

Repeat crops regrow in two base days. All eight slow in winter, inherit soil and seed
bonuses, and have a giant variety. **V** shows the giant cycle and lets the player
breed four packets into a single specimen seed.

#### Mixed beds

Companions share a 2 × 2 plot. Every wet dawn starts with 6 growth units, or 9 in
season and 4 in winter. Maize and beans together add 2 units to each. Squash in
that bed raises their bonus to 3 and gets 1 itself. Any squash gets another 2 if
at least one of the four spots is empty. The fourth spot earns another crop at the
cost of runner space. Duplicates never stack bonuses. A picked plant that regrows
stays a companion. Giant beds have their own cycle.

Face a planted bed and open **U → Fields** to see all four stages at their actual
positions, individual progress bars, current bonuses and estimated pick dates.
**Up / Down** cycles between beds and Amaru's notes. Forecasts assume daily water
and today's mix. Picking a support crop can change the next day's estimate.

#### From harvest to market

Use **M** in the mill, farmhouse or tavern. The mill shares one queue with wheat.
Ada charges 2c and needs 60 minutes, reduced to 1c and 30 minutes with the wheel.
The farmhouse has a single crock. It completes at the next farm dawn. Both jobs
hold their products until collection and survive a save or a full bag.

| Product | Where | Ingredients | Total shipping | Gain over raw after normal fees |
| --- | --- | --- | ---: | ---: |
| Two bags of cornmeal | Mill | 1 maize | 12c | 4c |
| Peanut butter | Mill | 2 peanuts | 19c | 7c |
| Sunflower oil | Mill | 1 sunflower | 16c | 5c |
| Squash relish | Crock | 1 squash | 16c | 6c |
| Pickled beans | Crock | 2 beans | 23c | 9c |
| Hot sauce | Crock | 2 chili | 26c | 10c |
| Purple jam | Crock | 2 sweet potatoes | 21c | 9c |
| Peppers in oil | Crock | 2 bell peppers and 1 sunflower oil | 30c | 8c |
| Harvest Bowl | Copper Kettle | 1 cornmeal, 1 beans, 1 squash and 3c | 36c | 10c |

The last column values each input at its shipping price. Eat the finished foods,
give them as gifts or load the chest before 09:00. Cornmeal and oil are ingredients.
Starting the day after the first jar, a posting every five days alternates between
Sela's relish for Amaru and Ada's cornmeal for the village oven. Bram's existing
crop requests take priority on overlapping days. Orders keep their original date.

#### E5 playtest notes

- The [native route](Playtests/gold-native.json) plays from a new farm. A second run
  started from a copy of a version 14 farm after the Blossom Fair. Both retain the
  village menu and reach the final collection. Version 15 also remembers what was
  on the stones, what is sealed and the first meal and jar dates.
- Spring 24 maize and squash ripened on Summer 2. The game reloaded while both a
  cornmeal order and a jar of relish were in progress. The cornmeal arrived in
  time for the second collection that morning. The jar came out the next dawn.
- The Summer 2 mixed bed gave its first beans on Summer 5, maize on Summer 6 and
  squash on Summer 7. The last beans came off on Summer 8. One of each crop, using
  a bag of meal for the maize, went into Bram's Harvest Bowl.
- Shipping squash relish and hot sauce raised the purse from 2c to 44c. A second
  jar earned 24c for the ferry. Two mill jobs cost 4c, a sunflower packet cost 10c,
  and a spare peanut sold for 4c. The farm finished Summer 17 with 58c after
  making all nine products. These figures cover specific trades, not net farm income.
- [Growth rules](TinyFarm.Core/TinyFarmGold.cs), [processing](TinyFarm.Core/TinyFarmProcessing.cs),
  [tests](TinyFarm.Core.Tests/TinyFarmGoldTests.cs) and [art prompts](TinyFarm/Assets/art/gold/README.md).

### E6 · The Merchant Seasons

After the last seed collection, Amaru passes along the farm's address. Three
ports write each season. Open **Y → Left** to read their letters. The ferry log
and trading desk share the existing 09:00–17:00 crossing every third day.

| Season | Fern Isle | Blue Strait | Ember Bay |
| --- | --- | --- | --- |
| Spring | 3 potatoes · 32c | 3 flour · 26c | Peanut butter · 29c |
| Summer | 3 maize · 28c | Sunflower oil · 28c | Pickled beans · 35c |
| Autumn | 2 squash · 32c | 3 cornmeal · 30c | Peppers in oil · 44c |
| Winter | 3 sweet potatoes · 30c | Purple jam · 33c | Harvest Bowl · 52c |

Sign one order anywhere. The signing date fixes the seasonal request and
premium. Corin's post adds 3c from its opening day. The last dispatch is
the second crossing strictly after signing. A boat already in port can take
the goods immediately. Missing the last departure frees the slot at 17:00
without a penalty. Dispatch removes the goods. The first return crossing
brings payment and one of the partner's imports. A missed pickup or a full
bag leaves the reply with the crew until a later visit.

#### Travelling specialists

Nima, Oren and Lale take turns in the same berth on successive crossings.
Their rotation runs independently of the alternating pilots and Amaru.
Each has one barter per visit, even with an open export. Every import can
also ship for 8c.

| Visitor | Bring to the pier | Where to use the import |
| --- | --- | --- |
| Nima of Fern Isle | 1 maize and 3c | Trade shell grit at Sela's store for 3 maize packets. |
| Oren of Blue Strait | 2 turnips | At the scales, sell a squash wrapped in sea indigo for 30c. |
| Lale of Ember Bay | 1 cornmeal and 4c | Give Bram blossom honey, 1 flour and 2c for a honey cake worth 24c or 10 HP and 16 SP. |

#### Willow Landing charter

A paid order opens a permanent choice at the pier during daylight. Finish
any open order first. Confirm twice. The stall stays on the bank between
visits. The townspeople comment on the change and every trading partner
keeps calling.

| Choice | Local effect | Other effect |
| --- | --- | --- |
| Agricultural exchange | Sela's imported seed packets cost 2c less. | Each use of Almanac seed saving yields one extra planting. |
| Merchant harbour | Sela pays 2c more per crop, including at Iona's growers' stall. | New contracts pay 6c more, cumulative with Corin's post. |
| Culinary destination | House dishes and cooking a Harvest Bowl cost 2c less. | Shipping pays 5c more per preserve, Harvest Bowl or honey cake. |

The kitchen bonus applies only to food the farm must produce. Purchased
tavern dishes still ship below their counter price. Even with both market
improvements, bell peppers bought from Sela can at most break even.

#### E6 playtest notes

[The native tour](Playtests/harbour-native.json) continues the Fields of Gold farm.
On Summer 17 the player sends three maize to Fern Isle and trades with Lale.
On Summer 20 Nima comes aboard. Collect 28c and shell grit, barter for another
pouch and save with 79c. Reload that same farm for each charter.

| Summer 20 to 23 | Maize packet | Sell 1 maize | Ship purple jam | Export pickled beans | Balance |
| --- | ---: | ---: | ---: | ---: | ---: |
| Agricultural exchange | −7c | +4c | +21c | +35c | 132c |
| Merchant harbour | −9c | +6c | +21c | +41c | 138c |
| Culinary destination | −9c | +4c | +26c | +35c | 135c |

This basket favours the merchant. Each further jar shifts 5c toward the
kitchen, and a grower stocking several beds saves 2c on each additional
packet before counting seed propagation. The comparison excludes stored
goods and growing costs. Continue the culinary farm through Oren's visit,
all three local import trades and a summer order carried into autumn. Miss
its last boat and browse the fresh autumn letters on Autumn 7.

Save schema 16 upgrades the existing farm and keeps the restored timetable.
[Rules](TinyFarm.Core/TinyFarmHarbour.cs), [transactions](TinyFarm.Core/TinyFarmHarbourResolver.cs),
[tests](TinyFarm.Core.Tests/TinyFarmHarbourTests.cs) and [art prompts](TinyFarm/Assets/art/harbour/README.md).

### E7 · The Glass Gardens

Nima's plan arrives with the second overseas payment, regardless of charter.
**O** opens a read-only view away from home. Pay the glazier 48c on the farm
or in the farmhouse. At the following dawn, three starter plants, eight extra
bag slots and the bench become available. The building is east of the well.
Press **E** at the door or use **O** from home.

#### Year-round care

Each crop has its own permanent pot. Water wicks keep it alive through the
winter. Planting costs 1 SP. One sun mirror is shared by all three pots.
Once per day, spend 1 SP to move one growing plant one dawn closer to bloom.
The mirror cannot rush fruit or cure ingredients. Flowering waits for care
and ripe produce waits for harvest. Travelling costs time without destroying
plants. Pineapple regrows from the side shoot saved at harvest.

| Plant | First bloom | Later blooms | Ordinary care · 2 SP | After care | Harvest |
| --- | ---: | ---: | --- | ---: | --- |
| Cacao | 4 dawns | 2 | Thin pods | 3 dawns | 1 pod · 12c |
| Vanilla | 3 dawns | 2 | Hand pollinate | 2 dawns | 2 green pods · 7c each |
| Pineapple | 5 dawns | 3 | Brace fruit | 3 dawns | 1 fruit · 14c |

At bloom **X** selects an alternative to ordinary care. Its effect lasts one
cycle. Standard care remains available even if you have no imports.

| Plant | Treatment | Cost | Trade-off |
| --- | --- | --- | --- |
| Cacao | Shade cloth | 2 SP + 1 sea indigo | 2 pods after 4 dawns. Competes with Sela's gift parcels. |
| Vanilla | Pollinate an extra flower | 4 SP | 3 green pods after 3 dawns. More stock ties up the tray longer. |
| Pineapple | Shell mulch | 2 SP + 1 shell grit | Pick after 1 dawn. Sela also accepts grit for maize seed. |

#### A single curing tray

Start with one raw item. It leaves the bag immediately. A batch holds the
tray until collection. The second drying period starts on the day of the
manual turn, even if the batch has already waited a week. If the bag is full,
the finished batch stays on the tray.

| Raw material | First step | Second step | Finished batch |
| --- | --- | --- | --- |
| Cacao pod | Ferment for 2 dawns | Turn and dry for 1 dawn | 3 cacao beans · 7c each |
| Green vanilla | Sweat for 1 dawn | Unwrap and air for 2 dawns | 1 cured vanilla · 16c |
| Pineapple | Slice and dry for 1 dawn | Collect directly | 2 dried rings · 10c each |

#### Lale's confectionery

Each recipe costs 1 SP. A culinary harbour adds 5c per finished confection
when shipped. From the morning after the first bar, Bram posts an order every
six days in rotation. Each pays 10c over base plus Corin's usual post bonus.
The commission keeps its original terms. Sweets also work as food and gifts.

| Confection | Ingredients | Base | HP / SP | Favourite of |
| --- | --- | ---: | --- | --- |
| Dark chocolate | 1 portion of cacao beans | 11c | 3 / 7 | Bram, Ada |
| Vanilla truffles | 1 bar + 1 cured vanilla | 39c | 10 / 18 | Nell, Iona |
| Dipped rings | 1 bar + 1 portion of dried rings | 31c | 8 / 14 | Sela, Corin |

#### E7 playtest notes

The [playthrough](Playtests/glass-native.json) continues from the culinary
harbour. The glazier is paid on Autumn 7, leaving 108c. Plant on Autumn 8.
The first three harvests share a tray in sequence. Cacao makes three bars.
Deliver one to Bram on Autumn 19 for 21c. Use the others for truffles and
dipped rings. The two remaining sweets have a combined shipping quote of
80c under the culinary charter. They stay in the bag in this tour.

Leave the garden alone for seven dawns. In Winter, use regular care on cacao,
pollinate one extra vanilla flower and give the pineapple shell mulch.
Pick pineapple on Winter 2 and the other two on Winter 4. Each pot has
produced three harvests. The single tray limits
how many treats one farm can make. Fresh and cured goods can also ship directly.

Save schema 17 upgrades Merchant Seasons campaigns with no garden built.
[Plant and recipe rules](TinyFarm.Core/TinyFarmGlass.cs),
[transactions](TinyFarm.Core/TinyFarmGlassResolver.cs),
[tests](TinyFarm.Core.Tests/TinyFarmGlassTests.cs) and
[art prompts](TinyFarm/Assets/art/glass/README.md).

### A kitchen with a history

Learn through experimentation, friendship, visiting cooks and joint invention. Start with
a hearth, oven, pan and board. Expand into grinding, pickling, fermenting and confectionery.
Roast potatoes with salt, boil dumplings with flour, simmer tomatoes into sauce or grind
maize into meal. Teach useful intermediate ingredients. Never require blind guessing.

Give Bram the first tomato. He tries sugar, then salt, then asks for enough to cook
a batch. Help him decide between a long simmer and a bright, fresh sauce. Save the choice
on the tavern menu. Later orders, a neighbour's supper and a fair dish can all refer to
that evening. Give sceptical villagers time and reasons to change their minds.

## Act III · A Place at the Table

Let the harbour specialisation change opportunities and pace while keeping every seed
and recipe attainable. Build on Iona's propagation or market work and Corin's milling
or correspondence. Invite the communities that traded with this farm. Select heritage,
introduced and locally invented dishes. Let each course recall who taught it, who grew
it and who first enjoyed it. Keep the timetable and exchange running after the feast.

### E8 · A Place at the Table

**One feast per farm.** After the first sweet from the Glass Gardens, press **Z**
to open Bram's invitation. Bring at least one heritage harvest into the Almanac,
discover a dish, help Bram put a special on his board and get to know a neighbour.
You can plan the menu from anywhere.

| Place | What the farm brings to the table |
| --- | --- |
| Mara's blue plates | Any of the six local crops the farmer has picked. Recall the first date and the harvest count at booking. |
| Kitchen notebook | Any learned Experimental Kitchen dish. Tomato sauce is an ingredient. The notebook clue gives way to the finished dish at supper. |
| Tavern | Only specials Bram has actually put on sale. Recall the first taste and the first batch for that crop. |
| Under glass | Bring a bar, truffles or dipped rings in the bag. The kitchen keeps one serving when the invitations go out. |
| The bench | Invite a known resident. Their rank, last gift and shared story shape their lines. Earn two friendship points and one per favourite course, up to four in total, subject to the usual friendship cap. |
| The toast | Amaru always comes. Representatives of charter partners and ports with paid exports or successful barters join the table. Pick who speaks. |

Bram caters the first three courses from his pantry for **6c plus the house
dish's list price**. Iona's market boards and Corin's wheel each save 2c.
The culinary charter saves another 4c. The other lane choices send guests
home with seeds or put the recipe in the post. The farmer can still celebrate
an early harvest that went into the seed exchange months ago.

Invitations seal the menu, reserve the sweet, pay Bram once and freeze the guest
list. Meet on the first ferry day **after** booking, **16:00 to before 21:00** in
Willowmere Square. The fair keeps its own evening. Miss the ferry and the next
eligible crossing takes its place at no charge. Light the lanterns to settle
the friendship award, then turn the pages at leisure. Closing the book or saving
cannot pay the award twice. The menu stays available with **Z** and the next
morning the guest remembers supper. Crops, orders, villagers and boats carry on.

Save schema 18 adds the feast and starts remembering each successful trade route.
Older ledgers retain totals, the charter and the last barter date. Use the ferry
rotation to identify that passenger. Leave earlier unrecorded ports open to
future trades.

#### E8 playtest notes

[Native tour](Playtests/feast-native.json) starts in spring and branches from
the same Winter 4 farm. The farm has 129c, the culinary charter, two paid
exports and one each of vanilla truffles and dipped rings.

| Guest | Menu | Cost | Toast | Result |
| --- | --- | --- | --- | --- |
| Nell | Radish Roses, Potato Cakes, Tide Toast, vanilla truffles | 16c and truffles | Lale | Reload the reservation, host Winter 6, gain 4 points and sign a new order the next morning. |
| Bram | Hearth Aubergines, Tomato Fans, Quay Chowder, dipped rings | 14c and rings | Oren | Miss Winter 6, host Winter 9 for 2 points, reload and revisit the square on Winter 10. |

Nell remembers the tomato fans she received earlier. Her two favourites on
the new menu earn the full bonus. Bram remembers a different gift and gets
the base award. The fresh tour invites Nima, Oren and Lale alongside Amaru.
Replaying from the Glass Gardens save brings Oren from the last barter and
Lale from the charter. The fee and date stay the same.

[Feast rules](TinyFarm.Core/TinyFarmFeast.cs) · [Tests](TinyFarm.Core.Tests/TinyFarmFeastTests.cs) ·
[Art and prompts](TinyFarm/Assets/art/feast/README.md)

## Verification rhythm

Play each milestone from a new farm and a previous campaign. Check a missed opportunity,
a reload in the middle of a commitment, seasonal rollover, duplicate actions and an
alternate infrastructure or recipe choice. Capture changes in the actual village. Keep
the scenario scripts, art provenance and observations beside each completed step.
