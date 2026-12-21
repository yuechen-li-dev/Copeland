# Willowmere · village ladder

A short walk from the garden should be worth taking even on a day with no errands.
Start with a place the player can learn by heart. Give its people routines, then let
their friendships and the player's work leave a mark on that place.

## Tracker

- [x] **V1 · Village foundations** — Walk from home to a furnished square and back.
  Give the streets, shops, garden, interiors and thresholds legible silhouettes by day and night.
- [x] **V2 · Living villagers** — Extend the F6 Dominatus schedules with physical journeys,
  work shifts, shelter from rain and leisure. Test an ordinary market day, a wet afternoon,
  a fair and a blocked route. Keep quest contacts and essential services predictable.
- [x] **V3 · Relationships** — Gifts, tastes, shared memories and short authored scenes.
  Test that two villagers can react differently to one harvest and remember it after a reload.
- [x] **V4 · Local commerce** — Sela's shelves, smithing, mill production, tavern dishes,
  commissions and rotating stock. Check prices against the shipping chest and seed catalogue.
- [x] **V5 · Village life** — Move the F6 fair into the square, decorate for each season,
  gather the cast and stage communal activities. Preserve exhibits, results and missed fairs.
- [x] **V6 · A changing village** — Visible improvements, new households and decisions with
  lasting consequences. Keep routes and old saves usable as buildings change.

## V1 walking plan

```text
                  Copper Kettle     Bell Chapel     Sela's Store
                        |                |                |
     Farm lane  ----  market  ----  well square  ----  mill lane
                        |                |                |
                    gardens         south gate       Willow Mill
                                         |
     Farm road  ----------------  Riverwood Approach  ---- Old Burrow
                                         |
                                     Riverside
```

The map shows connections. The farm lane is a shortcut. Keep the old east road and
the existing woodland route into town, including the supper gate at Riverside.
Mountain Road and South Road beyond the valley are possible later expansions.

- Use the existing town and store identities. Open Willowmere on day one. Use normal movement
  and the same interaction key as Hearth House. Name each destination at its threshold.
- Let the well orient the player. A striped stall, bell tower, tavern sign, sacks and mill
  wheel should identify places before the text appears. Dress the garden with seasonal planting.
- Enter all four public buildings. Keep the counter and Sela's work spot. Give each room
  distinct furnishings and light, a clear floor and a visible exit that leads back to its door.
- Give building walls and large fixtures real footprints. Keep playable thresholds clear of
  art, actors and overlap with competing interactions. Keep the lane clear of tillable beds.
- Preserve clock, weather, inventory, festival and quest state. Existing F6 jobs still run.
  V1 establishes places for later social and economic systems. Keep the fair at the farm for now.
- **Exit playtest** — Arrive via both roads, walk the square, enter and leave each building,
  save and resume indoors, return home and repeat in different light. Exercise the real input,
  route and save paths. Check a seasonal capture, collision, deterministic replay and the
  original farm, supper and fair routes.

## V1 verification

Run the [native walking tour](Playtests/village-native.json) using the [README proof commands](README.md#proof).
The tour follows ordinary paths to thresholds and uses **E** to cross them. It visits all four rooms,
reloads in the chapel, talks to Sela without spending coins, crosses both town gates and returns
in winter. [Village tests](TinyFarm.Core.Tests/TinyFarmVillageTests.cs) cover saved positions and
return journeys from each interior, solid fixtures, a late night at the tavern and replay parity.

The well is a working fountain in the artwork. The garden is a rose border and bench south of the stall.
V4 adds milling and the tavern menu. V5 moves judging to the square. The seed catalogue stays on the farm. See the
[village art notes](TinyFarm/Assets/art/village/README.md) for the sheets and prompts.

## V2 · The last ferry

Before the bridge, the ferry tied the valley together. A flood wrecked it. Everyone
remembers a different part of its last crossing. Let the player piece the story together
by visiting people at work, then seeing who turns up when it rains.

| Resident | What they carried ashore | Where to look |
| --- | --- | --- |
| Ada, millwright | She shaped the ferry's blue ribs into a new mill wheel. She also tuned the fountain for Nell. | Mill, market stall and the Copper Kettle pantry |
| Bram, cook | He still makes twelve portions for his old crew. Spare bowls draw neighbours in. | Morning vegetable stall, hearth and tavern counter |
| Nell, bell keeper | For forty years she guided the ferry through fog. She remembers the rowing song better than the date. | Chapel, fountain, rose border and tea with Elias |
| Elias, river scholar | His river log has a blank where the final crossing should be. Nell keeps offering verses. | Riverside, chapel steps and the inn |
| Mara, gardener | Her oldest rose crossed in a chipped teacup. She's sharing the cuttings. | Farm garden, rose border or the inn on wet afternoons |
| Sela, shopkeeper | Her first shop was a box of seed packets on the landing. She finally takes a break after closing. | Store, farm on market mornings and supper at the inn |

### A day to follow

- Start in the square. Ada leaves the stall at 08:20. Bram follows at 08:27. Nell
  moves on at 08:31. Time marks departure. They need a few minutes to walk.
- Listen for the chapel bell at 07:00, noon and 18:00. Only a keeper at the bell
  can sound it. Visiting the fair means Nell misses the noon bell.
- Around 13:30, compare Spring 1 at the fountain with Spring 2 inside the Copper
  Kettle. Talk to Nell and Elias in the same room. Return after 19:00 for supper.
- On days 7, 14 and 28 Sela visits the farm before noon. The others gather for a
  second market shift around 09:30. Day 21 brings all six residents to Willowmere Square
  for the fair. Mara sets up the day before.
- **C** and **Left/Right** show each person's current scene. **Identity** shows their
  destination and activity. **E** starts a brief greeting, or Mara's existing dialogue.
  The journal points to Mara when supper is active. A seed order still works at the farm
  when Sela is away.

### Implementation and limits

[Village life](TinyFarm.Runtime/TinyFarmVillageLife.cs) adds anchors and shifts to the
F6 campaign. Fixed commitments use the scheduler's required windows. During breaks,
[Dominatus](TinyFarm.Runtime/TinyFarmNpcSchedule.cs) scores two stops. Outdoors starts
at 0.64, shelter at 0.39, staying put adds 0.05 and precipitation adds 0.42 to shelter.
Market and fair commitments outrank breaks. Traces expose the winning score and contributions.
[Passing remarks](TinyFarm.InputMan/TinyFarmVillageTalk.cs) use actual locations,
company, weather and date. The [new art](TinyFarm/Assets/characters/README.md) includes
three walk sheets and three portraits.

The [session](TinyFarm.Runtime/TinyFarmSession.cs) walks villagers through the normal
doors even in other scenes. Failed paths retry on the next decision. Saves keep actual
positions and resume the shift from there. Sleep and explicit multi-minute playtest
skips settle villagers directly at their new stops. Newcomers spend the night in their
work buildings. Errands describe activity and do not transfer goods. V3 adds friendship
state to the existing conversations. V4 adds production and V5 gives fair days their own shifts.

### V2 verification

The [native tour](Playtests/life-native.json) saves mid-delivery, visits the inn in rain,
checks a third clear morning, follows market day and watches the fair arrivals.
[Routine tests](TinyFarm.Core.Tests/TinyFarmLifeTests.cs) also run three consecutive
days on the regular host clock, exercise a blocked route and check a save upgrade,
replay, weather scores and the keeper's absence on fair day.

## V3 · Friends and gifts

The first friendship should be possible with empty pockets. Each villager remembers
a different detail of the ferry. A choice made with one person gives another person
something specific to say. The player can read both sides of the story in any order.

### Playing

**E** talks as usual. **P** opens Friends and pauses the clock. It starts on a nearby
resident, favouring the person you're facing. Left and right turn pages or change the
gift, up and down move the highlight, Enter selects, and Escape goes back. Buttons
also work with the mouse. Visit someone in person to offer a gift or share a new
story. Read notes and finished stories anywhere.

| Action or threshold | Effect |
| --- | --- |
| First conversation per farm day | +2. Repeated greetings are free. |
| One gift offer per villager per farm day | Loved +5, liked +3, accepted +1, declined +0. A refusal leaves the item in your pockets. |
| 8 points | Friend. An illustrated scene becomes available. A committed answer earns +2 once. |
| 16 points | Close friend. A letter appears in the taste notes. |
| 24 points | Kindred spirit. The letter gains a postscript. Points stop here. |

Daily limits reset at 06:00. Missing visits never costs points. The basket uses
ordinary produce and cooked dishes, including the salted soup variant. Seeds,
tools, giant specimens and Mara's quest mushrooms stay out. Taste hints are free.
Trying a food adds it to the permanent notes even if it's returned.

### Story pairs

| Friends | Story thread |
| --- | --- |
| Mara and Sela | A rose carried in a cup, an unpaid penny and two ways to pass something on. |
| Elias and Nell | A gap in the log, the sound after a bell and what counts as evidence. |
| Ada and Bram | The last blue paddle, the twelfth bowl and carrying a table up the mill steps. |

The following day a neighbour can comment on your choice. A remembered offer and
yesterday's fair result can also change a greeting. The confidant's page keeps the
story follow-up. Mara finishes her quest conversation before personal remarks.
The scenes are illustrated conversations. The endings change what people say.
Letters unlock by friendship rank. Scenery and the economy stay the same.

### Implementation and playtest

[Friendship rules](TinyFarm.Core/TinyFarmFriendships.cs) run in the ordinary intent resolver.
An optional list in the saved slice holds bond points, day gates, discoveries, the last
offer and the chosen ending. A V2 save with no list starts with a blank journal. Loading
reconstructs remarks from saved facts and [authored stories](TinyFarm.InputMan/TinyFarmStories.cs).
An unfinished choice can be reopened. Re-reading a scene keeps its original answer.

The [eight-day tour](Playtests/friends-native.json) harvests a turnip, tries the same
crop with Ada and Bram, saves and reloads, and follows their two stories. Bram reaches
Friend on Spring 2. Ada gets there on Spring 4 from conversation alone. The tour checks
the letters on days 5 and 8. [Tests](TinyFarm.Core.Tests/TinyFarmFriendshipTests.cs)
exercise every ending, replay, gift eligibility, range, daily limits and invalid saves.
See the [illustration notes](TinyFarm/Assets/characters/README.md#the-last-ferry).

## V4 · Local commerce

**M** opens the market book on the local counter or the commission board. You can read every
page from the farm. Trading checks the current room and the shopkeeper's actual location
under the existing village routines. A visit to any part of the square counts for the board.
Use **C** to find a missing shopkeeper. You can wait until opening or pass 30 minutes
during a break. The clock, shipping pickups and NPCs all advance when you choose to wait.

| Counter | Hours | Terms |
| --- | --- | --- |
| Sela's shelves | 08:00–18:00 | Singles share the farm catalogue stock. A rotating pair costs 1c less than two singles and has its own daily limit of one pair. Two sacks of wheat per day at 5c each. |
| Sela's scales | Store hours | Get 80% of a regular crop's base price, rounded down, in cash. Compare the next 09:00 shipping offer before selling. |
| Willow Mill | 09:00–18:00 | Pay Ada 2c and one wheat sack for two bags of flour. One batch at a time, 60 game minutes. Pickup works unattended and keeps overnight. |
| Ada's smithy | Mill hours | Spend 24c once. Charged hoe and watering can actions each cost 1 SP less, stacking with the existing rank discount. Rank requirements stay in effect. |
| Copper Kettle | 07:00–21:00 | Turnip soup costs 6c. One special daily rotates through pickled radish, spinach stew, roast eggplant and cabbage rolls. The counter price is 2c over shipping. |
| Bram's oven | Tavern hours | A turnip, one bag of flour and 2c make a mill pie. Eat for up to 7 HP and 16 SP, gift, deliver or ship for 11c. |

Wheat is a merchant supply. The six field crops keep their growth calendars. Shipping both
bags of flour brings in 6c against 7c spent. A pie ships for just 1c more than the flour,
turnip and baking fee at ordinary prices. Cooking for an order pays better.

### Commissions

One active posting. The seven-day rotation starts with Bram's flour, Nell's two turnips
and Elias's pie, followed by Mara's featured crop, Ada's two bags of flour, Mara's crop
and Sela's pie. The client, quantity and price lock when accepted. The due date includes
the day shown. At the third dawn after acceptance the old posting lapses without penalty.
Payment gives up to two friendship points and leaves the client's note up until dawn.
A late delivery uses that day's payout slot. Check **H** separately for seasonal fair requests.

### Spring 1–4 balance check

[Native market tour](Playtests/trade-native.json) starts with 12c and two ripe turnips.
Plant two more in the same bed. The test uses normal doors, menu actions and inventory,
with scripted walks, time advances and rests. It saves and reloads while the mill turns.

| Day | Action | Coins remaining |
| --- | --- | ---: |
| 1 | Buy wheat and the seed pair, pay for milling | 2 |
| 1 | Deliver one flour to Bram, buy soup | 4 |
| 2 | Give Nell both original turnips | 19 |
| 3 | Harvest two, sell one and bake the other with the remaining flour | 21 |
| 3 | Deliver the pie to Elias | 38 |
| 3–4 | Forge the fittings and sleep | 14 |

Two headless comparisons used the same four turnips, seed pair and soup. Selling all four
for cash left 19c. Shipping all four and waiting for the fourth morning pickup left 23c.
The commission route earned 15c more than shipping before the optional upgrade, plus six
friendship points spread across three neighbours. Its advantage is limited by the daily
posting and the effort of visiting each shop. The results cover the opening week only.

[Commerce tests](TinyFarm.Core.Tests/TinyFarmCommerceTests.cs) also check quotes over a full
112-day year, stock, hours, expiry, capacity, meal recovery, charged tools, save upgrades
and replay. [Market art notes](TinyFarm/Assets/art/commerce-v4.md) document the shop sheet.

## V5 · The fair in the square

Every 21st from **06:00 to 22:00**. Visit Willowmere Square through the farm lane.
Press **H** to join, even if you have never grown a giant. The board opens on judging
if you have a specimen or today's ribbon. Choose **Activities** to switch. With no
entry, the programme opens at the current gathering. Use **Left / Right** for tabs,
**Up / Down** to choose a response and **Enter** to confirm. The buttons also take clicks.

| Opening | Gathering | What carries over |
| --- | --- | --- |
| 06:00 | Nell shows four notes. Hide the pattern and repeat it with the low and high bells. Retry freely. | Up to two friendship points with Nell |
| 12:00 | Bram serves the seasonal meal. Save a seat for Ada, Bram or Sela. | Up to six SP and two friendship points with your guest |
| 18:00 | Elias folds old charts into boats. Wish for strong roots, a safe crossing or a light to come home to. | Up to two friendship points with Mara, Elias or Nell. The lights take your colour. |

Each gathering stays open until closing. A later tab offers to advance the clock to its
opening. This passes real game time, including shipping pickups and schedule changes.
You can take part once per gathering, independently of conversations, gifts, commissions
and giant entries. A completed tab shows the neighbour's answer. On the following day
Nell remembers the call, your guest remembers the table and Elias remembers the boats.
Other recent story, gift or prize news can take priority.

| Fair | Decorations | Shared meal |
| --- | --- | --- |
| Blossom | Pink blossom and cream flags | Turnip broth with chive flowers |
| Sunwheel | Daisies, cornflowers and blue pennants | Smoky aubergines and flatbread |
| Sheaf | Maple leaves, wheat and apples | Carrot and apple stew |
| Hearth | Snowy pine, red bows and lanterns | Spinach pies |

Mara starts decorating on day 20. The [festival shifts](TinyFarm.Runtime/TinyFarmFestivalContent.cs)
use the existing Dominatus schedule and travel system. At dawn, noon and dusk all six
residents have distinct stations. Staffed counters close while their keepers attend.
The mill still releases finished orders. Commissions, the farm catalogue and shipping
remain available. Check **C** for anyone's location and duty.

The farm board still accepts seasonal deliveries and protects an exhibit. Displayed
giants appear beside the fountain, including between fairs. Only the square accepts
a final handover. [F6 scoring](FARMING.md#one-seasonal-show) is unchanged. Save schema
9 retains V4 relationships, trade records and fair history. The optional activity
record stores the last fair attended. Incomplete tunes and unconfirmed handovers
are transient. See the [painted props and prompts](TinyFarm/Assets/art/fair/README.md).

### V5 verification

- [Square tour](Playtests/square-native.json) visits setup, plays all four fairs and
  returns to the chapel on Winter 22. It checks a failed tune and retry, all six
  arrivals, four seasonal calls, all guests and wishes, save and reload, daily reset
  and attending without a specimen. Scripted travel uses normal doors, rest and waits.
- [Judging tour](Playtests/festival-native.json) prepares the exhibit at home, visits the
  judges, skips the show, reloads in the square and wins Gold for a 19.44 kg cabbage.
  The award takes the purse from 37c to 168c. It reloads the result and reaches Summer 1.
- [Festival tests](TinyFarm.Core.Tests/TinyFarmFestivalTests.cs) check timing, matching
  calls into year two, unique stations, venue, single participation, SP, friendships,
  save migration, validation and deterministic replay.

## V6 · East Lane

Walk east past Sela's store. **L** opens the plan book anywhere. Contributions and seed
collection happen outdoors in Willowmere. The arrows switch cottage and project, **Enter**
opens a review and a second **Enter** pays. **Esc** backs out. Each household has room
for one improvement. Either can come first and their two-day building periods can overlap.

| Cottage | Contribution | First plan | Second plan |
| --- | --- | --- | --- |
| Orchard · Iona | 10c and 2 turnips | Seed glasshouse gives one rotating seed packet per day | Growers' stall raises Sela's six cash offers from 80% rounded down to full base price |
| Harbour · Corin | 22c and 1 flour | Second wheel mills a sack into two flour in 30 minutes for 1c | Village post adds 3c to new board commissions |

Spend from the purse and bag together. The workers put up scaffolding immediately. Two
dawns later the door opens, the yard changes, the household moves in and the benefit
takes effect. An unclaimed packet expires at dawn. A full stack leaves today's packet
available. Featured shipping prices, past commission quotes and batches already underway
keep their original terms. Only one commission pays each day.

The glasshouse saves a trip to the seed catalogue if you plant a mix of crops. The stall
rewards volume and makes it easier to buy an upgrade before the next shipping pickup.
The wheel saves time on a milling day. The post favours keeping a regular delivery route.

### Neighbours

Iona keeps the last seeds from the flooded orchard. Corin used to repair the ferry.
Both live alone. They start at home, work outside at 08:00, visit Sela and Ada respectively
at noon, then use Dominatus to choose an afternoon walk or shelter. They return to their
yards at 17:00 and head home at 19:00. Allow walking time. On the 21st both join the fair
in the square. The original six still lead the activities.

Iona loves turnips and carrots. Corin loves radishes and mill pie. Their stories open at
eight friendship points. When both live here, visit the other neighbour the following
day to hear about your choice. See the [art and prompts](TinyFarm/Assets/art/lane/README.md)
for the two keepsakes, walk cycles, portraits, rooms and seasonal architecture.

### Persistence and playtest

Shell version 10 extends the east boundary in place. V5 saves start with two boarded
cottages. The two start dates and chosen projects determine access and benefits. Arrival
adds a scheduled actor once, with a normal energy record, location, friendships and
inventory. See [project rules](TinyFarm.Core/TinyFarmLane.cs) and
[scene and schedule definitions](TinyFarm.Runtime/TinyFarmLaneContent.cs).

The [native tour](Playtests/lane-native.json) starts from 12c. Mill one 5c sack and earn
8c from Bram. Supply Nell with the starter turnips on Spring 2. Harvest the new bed
and sell two turnips on Spring 3. The purse holds 36c with two turnips and one flour
left. Funding both leaves 4c. This is one possible early route, with little money
left for seed or tools.

- Compare Spring 3, the scaffolds on Spring 4 and the households on Spring 5. Save
  during work, reload, enter both cottages and follow the residents through the day.
- Load the pre-payment save and choose the other two projects. Visit the Spring 21
  fair, Winter 26 and the following Spring 6. Check the same decisions still stand.
- Return to the first branch. Collect the next packet, talk daily, choose two endings,
  save, reload and hear Corin's response on Spring 9.
- [Lane tests](TinyFarm.Core.Tests/TinyFarmLaneTests.cs) cover failed payments, locked
  doors, delayed opening, capacity, pricing, mill timing, gifts, memories and fair stations.

## Character direction

Use the existing Dominatus integration for choices grounded in location, time, weather and
known events. Author the words, the obligations and the available choices. Reserve time to
walk to work. On a rainy afternoon Mara might choose a warm seat, Elias might leave the bank
early and Sela might join them after closing. A shared memory of a prize cabbage should change
what they say. Save the facts needed for replay and keep decisions inspectable.

See the [farming ladder](FARMING.md) for the existing economy, weather and festival contracts.
