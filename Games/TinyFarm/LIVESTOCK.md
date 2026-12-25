# TinyFarm · Of Wool and Willow

Use this as the design and playtest ladder for livestock. Check each rung
after playing it in the native game, including an older save and a reload.

## The agreement

Every animal on the farm is a named individual. The player can collect
milk, eggs, wool and other renewable products. There is no slaughter,
sale for meat or delivery of animals to Hilda. A retired animal keeps its
identity in a visitable communal pasture. Missed care costs production
and comfort. Neglect and age never kill animals.

Hilda's brother manages a regional supply route beyond the mountains.
His wagons bring meat and provisions to Willowmere and take feed home.
The farmer can support that trade with crops alone. Dungeon game and
monster ingredients have a separate origin and a separate buying counter.

## Implementation tracker

- [x] **L1 · The Salt & Cleaver** — Meet Hilda, shop with coins or feed,
  grow Old World soybeans, mill three feeds and barter for breakfast.
  Check the first planting, pre-exchange supply, late maize, shift changes,
  inventory limits and reloads.
- [x] **L2 · The Breakfast Table** — Add categories and substitutions to
  cooking. Discover omelettes, custards, hearty stews, pastries and new
  tavern dishes. Compare milk, egg and meat choices in a single recipe.
- [x] **L3 · The Old Pasture** — After regular feed deliveries Hilda visits
  the farm. Restore the meadow gate and coop, name chickens and collect
  eggs. Verify an empty feeder, a full nest and a winter morning.
- [x] **L4 · A Barn of Our Own** — Restore the barn, meet cows and goats,
  brush and milk them. Dominatus handles journeys, shelter, companionship
  and individual habits. Compare on-screen care with a week away.
- [x] **L5 · Greener Pastures** — Divide paddocks, grow grass, clover,
  alfalfa, wildflowers and winter rye. Rotate grazing, store hay in silos,
  compost manure and automate feeding. Test winter reserves and soil recovery.
- [x] **C9 · Milk & Rennet** — Rejoin the [cellar ladder](CELLAR.md#c9--milk--rennet).
  Follow the milk of a particular animal through cultures, yogurt, butter,
  fresh cheese and aged wheels.
- [x] **L6 · Wool & Whiskers** — Ducks, rabbits and sheep bring down,
  angora and wool. Spin and dye fibre. Test weather, shearing and regrowth.
- [x] **L7 · The Woodland Forager** — Brush pigs for bristles at home.
  Go truffle hunting together. Meet Amaru's alpaca, compare woodland
  and pasture routines and look for rare finds.
- [x] **L8 · The Provisioner's Guild** — Hilda buys wild game and identified
  monster drops, prepares unfamiliar cuts and runs a smokehouse. Feed
  expeditions with the results. Require an actual dungeon source for drops.
- [x] **L9 · Generations** — Optional nursery, visible pedigrees, bounded
  inheritance, coat markings and retirement. Check multiple generations
  and ensure excellent animals remain available without breeding.
- [x] **L10 · The Willowmere Livestock Show** — Judge individual animals,
  produce and artisan goods. Remember breeders, caretakers, past champions
  and retired animals in the village.

## The daily loop

At dawn resolve nutrition, comfort, cleanliness, social contact and trust.
Keep temporary happiness separate from lasting bonds. Species, breed,
season, feed and pasture affect yield and quality. Keep production
deterministic across sleep, travel and reloads. Let animals choose how
to spend the day between those boundaries.

Early chores should fit before a trip to town. Add silo feeders, gates,
nest trays, shelter, milking equipment and farmhands as herd size grows.
Keep personal attention worthwhile even on a fully equipped farm.

Stack everyday goods by useful grades. For artisan batches and shows,
keep the producer, diet and relevant qualities such as milk richness,
yolk colour or fibre softness. A family tree and an old cheese label
should still lead back to the same animal years later.

## L1 · The Salt & Cleaver

Hilda is a fortysomething provisioner with an auburn braid, a striped
apron and a talent for arranging flowers. She remembers the names of
every hen at home. She stocks the red door west of the south gate from
08:00 to 18:00. After work she looks for flowers or shelters from rain.
She visits Bram at 19:00 and goes home at 21:00. On fair days she's in
the square. Give her soybeans or bacon and eggs. At eight points look
inside her order book. Her tasting collaboration is Daisy Beans.

Soybeans start in Sela's ordinary seed stock. They take six watered days
in spring and autumn, four in summer and nine in winter. A 3c packet
yields two beans worth 5c each at level one. Picking a plant adds four
fertility. A giant restores sixteen across its whole bed.
Feed recipes at Willow Mill use one soybean for two protein portions,
one maize for two grain portions or both for five balanced portions.
Maize must keep its existing seed-exchange gate. The extra balanced
portion rewards mixed cultivation. Keep enough margin to make a trip
to the mill worthwhile without allowing a buy-and-resell loop.

Hilda covers the mill fee. The stones still take an hour per batch,
or half an hour with the wheel restored. Grinding a bean sacrifices
5c of shipping income for roughly 6c in buying power. A balanced batch
is worth about 15c at the counter. The fifth portion saves a second
trip to the stones as well as rewarding mixed fields.

| Product | Coins | Feed | Product | Coins | Feed |
| --- | ---: | ---: | --- | ---: | ---: |
| Beef | 20 | 6 | Milk | 8 | 3 |
| Pork | 16 | 5 | Cream | 12 | 4 |
| Roast chicken | 12 | 4 | Butter | 16 | 5 |
| Lamb | 18 | 5 | Cheese | 20 | 6 |
| Egg | 5 | 2 | Bacon | 22 | 7 |
| Sausage | 18 | 6 | Smoked ham | 26 | 8 |

Use **M** to browse. **Enter** pays coins. **X** sends feed straight to the
wagon, using protein first, then grain, then balanced. Review the mix
before paying. The first delivery each day earns one friendship point.
The wagon departs after days 7, 14, 21 and 28. Send at least eight
portions for 1c off each item during the following week. Feed costs
stay fixed. The first egg or bacon comes with the stove recipe.

## L1 playtest notes

- In a fresh spring, take the sample and buy two more packets for 6c.
  Plant all three on day one. After six wet dawns, harvest six beans.
  Mill five and keep one. Trade seven portions for bacon and two for
  an egg. The bag keeps the last portion and all six coins. Cook at
  home for 3 SP and 20 cooking XP. The next morning an egg costs 4c.
- On market day the millwright sells flour in the square until late
  morning. Starting at 10:50 with an ordinary wheel, five batches and
  Ada's breaks left just ten minutes before closing. The mill now
  reselects the last recipe at collection. An earlier delivery of four
  portions on each of two days also fills the wagon.
- Load an older summer farm with maize. Grow a soybean in four watered
  days. At the Sunwheel Fair check that Hilda and Ada join the square.
  The following day mill one balanced and one grain batch. Seven portions
  together pay for bacon. Save and reload with seven on the wagon.
- [Resolver tests](TinyFarm.Core.Tests/TinyFarmProvisionTests.cs) cover
  each shelf, forged and stale orders, hours, full stacks, the maize
  gate, mixed payments, pending orders, discount expiry and reloads.

The [art notes](TinyFarm/Assets/art/provisions/README.md) list all seven
source paintings. L2 owns the larger cooking expansion. Named farm
animals begin in L3 and the dungeon counter belongs to L8.

## L2 · The Breakfast Table

Open the stove with **E**, then press **T** or click **Breakfast**. On a
controller use the left shoulder. Move up or down between the family
tabs and the three ingredient slots. Move left or right to change the
highlighted choice. **Enter** cooks, **R** eats, **T** returns to the
home recipes and **Esc** leaves the stove.

Each family suggests the recipe with the fewest missing ingredients.
A new dish wins a tie. Arrows also show substitutions you don't own,
along with a hint about where to find them. The preview costs nothing.
The first successful serving records the dish. Later, selecting a learned
entry fills it from the bag, even if the original ingredients have run out.

### Recipes and substitutions

Use one of each ingredient unless indicated. The last three columns
show health, spirit restored and the shipping price in coins.

| Dish | Ingredients | HP | SP | Ship |
| --- | --- | ---: | ---: | ---: |
| Garden Omelette | Egg, splash, garden filling | 6 | 14 | 12 |
| Smokehouse Omelette | Egg, splash, sausage, bacon or ham as the filling | 10 | 19 | 19 |
| Cloud Omelette | Two eggs, splash, any omelette filling | 8 | 22 | 16 |
| Field Stew | Soybean or beans, vegetable, any broth | 7 | 15 | 14 |
| Drover's Stew | Meat, vegetable, water | 12 | 18 | 20 |
| White Stew | Meat, vegetable, milk or cream | 12 | 24 | 25 |
| Baked Custard | Egg, milk or cream, plain finish | 4 | 13 | 10 |
| Orchard Custard | Egg, milk or cream, fruit | 7 | 19 | 18 |
| Amber Flan | Egg, milk or cream, blossom honey or cured vanilla | 8 | 23 | 21 |
| Fruit Turnover | Flour, pastry fat, fruit | 6 | 18 | 20 |
| Drover's Hand Pie | Flour, pastry fat, meat, bacon or ham as the filling | 12 | 22 | 27 |
| Cheese Wheels | Flour, pastry fat, cheese | 9 | 24 | 25 |

- A splash or broth can be water, milk or cream. Water is free.
  Garden fillings include turnip, spinach, cabbage, tomato and bell pepper.
- Choose beef, pork, chicken, lamb or sausage for a meat stew. Vegetables
  include turnip, carrot, radish, potato, squash and sweet potato.
- Choose apple, pear, grapes or pineapple for fruit. For pastry use
  stoneground flour with butter or cream. Imports appear as their routes
  open. The glasshouse adds pineapple and cured vanilla.
- Where water works, milk saves 1 SP and cream saves 2 SP. In other
  dishes cream saves 1 SP. Butter saves 2 SP. Costs bottom out at 1 SP.
  Cooking skill and the first discovery surcharge apply before savings.
- The book compares the next pickup value of raw goods with the dish.
  Buying the ingredients at retail usually costs more than their shipping
  value. The Copper Kettle charges 3c over shipping for its rotating plate.
  Hilda loves the smokehouse omelette and hand pie. Try flan for Nell.

### L2 playtest notes

- On Spring 1, harvest a turnip and buy two eggs. Compare a single egg
  with two, then substitute milk and cream for water. At cooking rank zero
  the first garden omelette costs 5, 4 or 3 SP respectively. Cook the
  water version, eat it, reload and recall it for 3 SP.
- On an L1 farm in Summer 22, keep the wagon and bacon, sell surplus
  crops to clear the bag, buy milk, cream and an egg, then mill wheat.
  Make Field Stew, Baked Custard and a bacon hand pie. Reload with all
  three learned and order the day's Baked Custard at the Kettle for 13c.
- [Breakfast tests](TinyFarm.Core.Tests/TinyFarmBreakfastTests.cs)
  resolve all 212 late-game combinations, check exact consumption and
  recipe identity, and exercise inventory limits, progression gates,
  repeated cooking, unlearned orders, substitution costs and menu rotation.

The [breakfast art](TinyFarm/Assets/art/provisions/breakfast.png) follows
the recipe table in reading order. The home book and Amaru's notes
retain their own techniques and discovery rules.

## L3 · The Old Pasture

Hilda brings the old bell back to the west gate the morning after the
eighth lifetime feed portion. Her visit is a portrait scene at the gate
and waits for the player. Her shop and fair shifts continue. Save version
29 credits earlier deliveries, including portions from previous weeks.
The weekly shop discount still has its own deadline.

| Work | Cost | Result |
| --- | --- | --- |
| Hang the gate | 1 wood or 4c | A pasture with a ruined henhouse |
| Patch the roof | 1 wood or 6c | Pip, four protein portions and three roosts |
| Adopt | 16c | A named chick on the next free roost |
| Tend | Once per bird per day | One trust, up to ten |
| Gather | One bird's entire nest | Regular eggs, three farming XP per egg |

The shared trough holds 12 portions in the order added. One portion per
bird at dawn. With a short supply, the first missed bird goes first next
time. A missed meal pauses growth and laying. Three breakfasts grow the
chick, the fourth can produce an egg. A full nest still costs breakfast
and holds its three eggs indefinitely. If the bag cannot take the entire
clutch, it stays put.

In winter a hen lays if tended yesterday, at four trust, or on balanced
feed. Meet all three conditions in any season for two eggs if space
allows. One soybean sustains one hen for two dawns. One soybean and one
maize make five balanced meals. A full feeder covers four mornings
for three birds. The individual nest limit still rewards a midweek visit.

### Play routes

- From Spring 1, plant three soybean seeds. Mill five beans and barter
  eight portions for ham. On Spring 8 cut one wood, repair the gate, pay
  6c for the roof and name the chick. Add the two spare portions. Expect
  a hen on Spring 11 and the first egg on Spring 12.
- Leave the eggs through Spring 14. Mill the last bean and supply one
  portion for Spring 15. The full nest should still have three eggs.
  Gather them, leave the trough empty and check the hungry report on
  Spring 16. Cook one egg with ham and water for a Smokehouse Omelette.
- Rest through Autumn 28. Tend the hen and supply the last portion.
  Reload in the snowy pasture on Winter 1 and gather her egg.
- [Pasture tests](TinyFarm.Core.Tests/TinyFarmPastureTests.cs) exercise
  repair costs, saves, named birds, limited rations, trust, winter,
  full bags and nests. [Art notes](TinyFarm/Assets/art/provisions/README.md)
  describe the two meadows, repairs, chicken poses, feeder and nests.

## L4 · A Barn of Our Own

The cow sign at the east fence appears when the coop is repaired.
The first egg laid by any hen earns Hilda's help with the timbers. It
counts even if the egg has since been eaten or sold. Choose either stall
for the first arrival. Restoration with that animal costs 18c. Filling
the second stall costs 20c. Each brings eight protein portions.

| Stall | Fed mornings to grow | First milk | Regular yield | Extra bottle |
| --- | ---: | ---: | ---: | --- |
| West · Cow | 4 | 5th | 2 | Brush before a rich milking |
| East · Goat | 3 | 4th | 1 | Brush before milking |

One brushing per animal per day earns one trust, up to ten. To prepare
rich milk a cow needs at least four trust, yesterday's brushing and
either time with her companion yesterday or a balanced breakfast today.
The following brushing gets that third bottle. Each rack holds twelve
portions. The oldest goes first, one per dawn. A missed meal pauses growth
and production. Feed in the chicken trough stays with the chickens.

One uncollected milking waits per animal, including its original date and
richness. Milking requires enough room for every bottle. A full bag leaves
the milking available. Each bottle earns three farming XP. The book keeps
each animal's lifetime tally. Bottles stack as ordinary milk for recipes,
shipping and gifts. [Milk & Rennet](CELLAR.md#c9--milk--rennet) keeps
the individual labels within that stack. Press **Tab** then **Y** to
choose a milking and set yogurt, cultured butter or rennet curds.

### The day in the paddock

[Dominatus](TinyFarm.Runtime/TinyFarmHerdRoutine.cs) chooses each animal's
destination on arrival and every two hours from 06:00 through 20:00.
Breakfast draws both to the manger. The cow favours the west grass
and the goat favours the hedge. Hunger, weather, trust, brushing and
company change the scores. Watch them share a break or shelter under
the eaves. At night they bed down. Grazing is a daytime activity in L4.
After dividing the yard in L5, each bite replaces a rack meal.

The barn and [fibre animal](TinyFarm.Runtime/TinyFarmWoolRoutine.cs)
policies use Dominatus OptFlow's typed agents. Both register `ThinkOnce`
as a delegate in the game definitions. A shift reads its own saved
observation, so another animal's previous choice cannot settle a tie.
The game clock and the normal save system own the history.

The [farm clock](TinyFarm.Core/TinyFarmCalendar.cs) resolves every crossed
shift, even through sleep and travel. [Barn state](TinyFarm.Core/TinyFarmBarn.cs)
stores the last stop, destination and departure minute. The presenter
interpolates a three-minute walk. Save version 30 adds the yard and
retains the existing wagon, coop, names, nests and licence from a first egg.

### Play routes

- Load the L3 Winter 1 morning. Ship one omelette and one egg for 21c.
  Restore the barn, rename Maple to Hazel, brush her and reload. Watch
  her take cover on Winter 4. Expect an adult on Winter 5 and milk on
  Winter 6. Ship five bottles for 20c on Winter 8 to welcome Pippin.
- Check the pair at noon and again after 20:00. Brush before collecting
  three bottles from Hazel on Winter 9. Brush Pippin for two bottles on
  Winter 12. Bake custard and rest seven days. One milking still waits
  in the goat stall. Check the empty racks.
- Sow a winter soybean, tend it for nine days and mill one bean into two
  portions. Put one in each rack on Winter 28. Brush Hazel. On Spring 1
  of year two watch the animals walk to separate feeding spots. Brush
  both before milking for five bottles in total.
- [Barn tests](TinyFarm.Core.Tests/TinyFarmBarnTests.cs) compare seven
  days of observed shifts with seven sleeps, including a reload. They
  also cover adoption order, duplicate names, stale actions, full bags,
  feed queues, close companionship, weather and invalid saves.

## L5 · Greener Pastures

### From the stall book

Press **X** with at least one dairy animal at home. Hilda supplies hurdles
and seed for free. Dividing is optional and permanent. Both paddocks start
at 80 soil. The west has six grass meals, the east is bare and the gates
are closed. Old saves retain the L4 routine until you opt in. Save version
31 keeps the paddocks, feed choices, heap and morning meals with the barn.

Use **left / right** to pick a side, **up / down** to choose a task and
**Enter** to act. Cycle the seed button, then sow. Change species after
the herd finishes the last portion or cut the standing forage. Roots
regrow until replaced. Sowing keeps the existing soil.

| Forage | Capacity | Meals per resting dawn | Soil restored per rest | Use |
| --- | ---: | ---: | ---: | --- |
| Grass | 9 | 3 | 5 | Fast start |
| Clover | 8 | 2 | 10 | Repair between grazings |
| Alfalfa | 12 | 2 | 4 | Four meals in summer. Fresh forage counts as balanced for rich milk. |
| Wildflowers | 6 | 1 | 15 | Fastest soil recovery |
| Winter rye | 8 | 2 | 5 | One meal per rest in winter |

### What happens at dawn

- Open one side, rest both or rotate. Rotation alternates after a grazing
  morning. If the preferred side has too little, the fuller eligible side
  takes the herd. Wet days rest both. Only rye grows, feeds or cuts in winter.
- Each bite costs six soil. A grazed plot skips regrowth. Below 40 soil
  growth halves, rounded down. Below 20 the gate stays shut. Bare ground
  recovers four soil per dawn. Cutting takes ten soil and leaves anything
  that won't fit in the silo standing.
- One breakfast per animal, in order of fresh forage, its own rack, then
  silo hay. The animal without a rack meal gets first claim on a single
  bite. A missed breakfast gives priority the following day. Chickens
  eat from their own trough. Dominatus sends grazers to the chosen side
  and still decides when to seek company or shelter.
- **Hold** stores hay. **Auto** covers gaps year round. **Winter** covers
  them only in winter. The 64-meal silo holds a full 28-day winter for
  two plus eight spare. The [forecast](TinyFarm.UI/TinyFarmGrazingPresentation.cs)
  runs the same [dawn calculation](TinyFarm.Core/TinyFarmGrazing.cs) as sleep.
- Each fed dairy animal leaves one manure up to 24. Turn four into one
  compost over two dawns. Store twelve finished batches. Spread one for
  36 paddock soil or press **F** beside a farm bed. Bed care uses stored
  compost before charging 4c and restores 32 fertility and 12 health.

### Play routes

- Load the L4 Spring 1 save with empty racks and zero coins. Cut six grass,
  sow clover, set Auto and rotate from the west. Rain takes two hay. Watch
  Hazel and Pippin graze west on Spring 3 and east on Spring 4.
- Turn a heap on Spring 3. Spread it on Spring 5 to lift west soil from
  56 to 92. Start another. On Spring 7 tend the old soybean bed for free.
  Fertility goes from 96 to 100 and health from 72 to 84.
- Rest alfalfa and wildflowers for six days. Cut both and replace the
  flowers with rye. Rotate from the east through Summer 1. Keeping that
  rotation and cutting the west weekly leaves only 18 hay on Autumn 28.
  Rest both instead and cut both weekly to fill the silo.
- Set Winter. On Winter 1 an open east gate saves two hay. Reload the
  Autumn 28 save and rest both for 28 days. Expect eight hay and a warning
  about Spring 1. Resume rotation to use the rye while alfalfa regrows.
- [Grazing tests](TinyFarm.Core.Tests/TinyFarmGrazingTests.cs) cover
  exact reserves, feed priority, soil thresholds, curing, invalid orders,
  storage limits and save validation.

## L6 · Wool & Whiskers

The spinning wheel west of the repaired coop leads to Spinner's Green.
Press **E** on the green to open the book. **X** cycles between Animals,
Spinning wheel, Dye bath and Samples. Use left and right to change animals,
up and down to choose a chore, plant or swatch, and Enter to confirm.
The path at the bottom goes back to the Old Pasture.

### Three residents

Each pen has room for one animal. Adoption includes eight protein meals.
Each rack holds twelve and feeds its resident in order, one meal at dawn.
Refill from the bag with protein, grain or balanced feed. The rabbit and
sheep can also use hay from the barn silo. An empty rack pauses growth.
Trust and existing fibre are safe.

| Animal | Cost | Fed dawns to adult | Fed dawns per coat | Yield | Raw / spun / dyed per bundle |
| --- | ---: | ---: | ---: | --- | ---: |
| Puddle the duck | 12 | 2 | 2 | 1 loose down | 5 / 10 / 22 |
| Thimble the rabbit | 16 | 3 | 3 | 1 combed angora | 10 / 15 / 27 |
| Bramble the sheep | 22 | 4 | 4 | 2 shorn wool | 8 / 13 / 25 |

Dominatus chooses activities every two hours. On wet days look for the
duck in the pond and sheltering animals at the cottage. Rain outside
winter counts twice towards down. Tend the ewe to dry her fleece before
shearing in wet weather. In winter the pond freezes. Adults with trust
below three skip coat growth on odd days unless tended the day before
or fed a balanced meal that morning.

Tend once a day to build trust. At three trust, tending on collection
day yields soft fibre. Finishing a coat on balanced feed also earns that
grade. A soft lot pays three extra coins when shipped, whichever stage
you sell. Leaving a full coat on the animal is safe.

### At the wheel

Spin one bundle into one natural skein. Down wraps around a supplied
linen core. Dye one skein at a time. For Rose use one radish or a
portion of wildflowers. For Leaf use spinach or clover. Field dyes
consume a grazing portion from the first matching paddock, west first,
and go dormant in winter. Bag dyes work year round.

Lift the skein any time after the next dawn. The bath waits for room
in the bag. The book keeps the last twelve samples, including the
animal's name at collection, even after a rename, gift or sale.
Hilda loves coloured down, Ada coloured angora and Nell coloured wool.

### Play routes

- On a copy of the C9 farm on Spring 4, ship Pippin's yearling wheel.
  The 74 coins cover all three adoptions with 24 left. Rest the
  paddocks, cut hay and sow clover and wildflowers.
- Tend daily. Watch Puddle on a rainy morning. Gather down, spin it
  and set a wildflower bath. Save and reload while it soaks. Lift Rose
  down and dye Thimble's angora with clover.
- Hold Bramble's full fleece until wet Spring 15. Try shearing before
  and after tending. Spin one bundle, dye it Rose and keep the second
  raw. With hay in the rack, expect another full fleece on Spring 19.
  Three soft dyed skeins are worth 83 coins together before feed and
  dye costs. The spare soft fleece is worth 11.
- Check all three samples again in winter. The [Wool tests](TinyFarm.Core.Tests/TinyFarmWoolTests.cs)
  also cover bag dyes, full stacks, a shipping round trip, invalid lots,
  the winter slowdown and serialized replay.

## L7 · The Woodland Forager

### On Spinner's Green

Two more pens share the existing feed racks, tending, names, trust and
winter care. Each youngster arrives with eight meals. Missed meals pause
growth and leave completed coats alone.

| Resident | Cost | Fed dawns to adult | More fed dawns per harvest | Product | Base price |
| --- | ---: | ---: | ---: | --- | ---: |
| Pipkin the pig | 20 | 3 | 2 | 1 bundle of bristles | 7 |
| Canela the alpaca | 34 | 4 | 4 | 2 bundles of fleece | 13 each |

- Pigs eat milled feed. Brush loose bristles at home. The first bundle
  can go to the spinning wheel to bind a permanent truffle brush. Extra
  bundles can be shipped or given to Hilda. Hunting and brushing have
  separate schedules. Hunting never consumes a coat or delivers fibre,
  and leaving the pig at home never produces a truffle.
- After Amaru introduces potatoes at Willow Landing, her letter offers
  Canela. Alpacas eat milled feed or silo hay. Dry wet fleece by tending,
  then shear. Spin a bundle for 18 coins of natural yarn or dye it for
  30. Soft lots add three coins at any stage. Nell loves dyed alpaca yarn.
- The two-hour Dominatus shifts send fed pigs rooting on dry, unfrozen
  mornings and late afternoons. Alpacas favour the high grass from
  10:00 through the early afternoon. Both seek cover in rain or snow.

### Whisper Wood

Take a fed adult hog to the basket on the east side of the green. Press
**E** to set out before 18:00. The hog leads you to an earthy scent.
Visit the hollow log, old oak and silver birches in any order. Press
**E** near a mound to call the hog over and inspect it. Compare as many
as you like. Press **E** again there to dig. Leave by the south path.

| Clue | Find | Coins | Favourite recipient |
| --- | --- | ---: | --- |
| Apricot scent and golden frills | Chanterelle | 5 | Mara |
| Pawing at a deep earthy scent | Black truffle | 13 | Bram |
| Two whistles and pale veins | Ivory truffle | 37 | Bram |

One mound always holds a black truffle. On the first clear day after rain
or snow a second mound can hold ivory. Bring the permanent brush and tend
the hog that day, reaching at least five trust. All other mounds have
chanterelles. Only a successful dig uses the day's outing. A full bag
leaves the find in place. Reloading or revisiting preserves the scent map
and the day's limit. The journal counts black and ivory finds.

### Play routes

- On the C9 farm, sell a yearling wheel for 74 coins. Check the locked
  alpaca pen, harvest two turnips, pay for the salvage beam and crew,
  ring the bell and meet Amaru on the next sailing. The remaining 60
  coins pay for both animals with six left over.
- Adopt both on Spring 12. Check the young pig cannot enter the wood.
  On Spring 15 compare two mounds, dig black, reload and return. On
  Spring 16 compare the ridge and rooting routines. Bind the first
  bristles on Spring 17 and choose chanterelles that day.
- Collect a second bundle on Spring 19. On clear Spring 20 tend both
  residents, shear two bundles, spin one and follow the ivory clue.
  Reload before and after digging. Check a second outing is blocked,
  then skip feeding and check the empty rack message the next day.
- On the L6 winter farm keep all three swatches, raise Pipkin alongside
  the duck, rabbit and sheep, and hunt in the snow. The [woodland tests](TinyFarm.Core.Tests/TinyFarmWoodlandTests.cs)
  also cover access, handoff to the dye bath, full bags, invalid orders,
  rarity conditions, save checks and replay.

## L8 · The Provisioner's Guild

The guild uses a separate counter at the Salt & Cleaver. Hilda accepts
two products there. Both start in Old Burrow, across the eastern bridge.
The herd stays on the farm, including pigs raised for bristles and
truffle hunts. Even a wrapped pork chop from the butcher is ineligible
for a guild bounty.

### A return to Old Burrow

Clear the slime with **J**. Approach the crystal bell in the northwest
and press **E** for one sealed sample. Unexamined gel cannot be eaten,
given away or shipped. Leave the sample there if your bag is full.
After collecting it, ring on a later day for another fight. A living
slime blocks both stations. Calling a fresh one keeps the first clear
on Mara's checklist. Old saves with a cleared cave can ring the bell
without receiving a retroactive drop.

Set the southeast basket with **E**. One wild pheasant waits after the
next dawn. Take it with **E**, then press **E** again to reset. Skipping
a week still yields one bird. The bell and trap can be used independently.
Collect the bird before ringing if you want to avoid another fight.

### Hilda's terms

Choose **M → Guild** in the shop while Hilda is serving, 08:00–18:00.
Sell a whole pheasant for 10c or let her keep the bones in exchange
for a fillet. She identifies gel for free, sealing it into amber jelly.
Sell the jar for 12c or keep it for glazing. Each transaction uses one
item. A finished jar or a bird can also go in the shipping chest.

Take the green banner on the east wall to the Smoke Yard. Use **E** or
**M** at any hour. Each house holds one batch and runs independently.
A finished batch waits until you have room. Pay the packing fee at the
same bench to turn smoked food into a ration.

| House | Batch | Dawns | Smoked food | Fee | Ration | HP / SP | Blocks | Expedition |
| --- | --- | ---: | --- | ---: | --- | ---: | ---: | --- |
| Alder | Pheasant fillet | 1 | Alder pheasant | 2c | Trail roll | 7 / 16 | 1 | Bridge patrol 21c |
| Oak | Pork + amber jelly | 2 | Amber pork | 3c | Warden pie | 12 / 20 | 2 | Deep survey 43c |

Either party earns two friendship points with Hilda. Both leave together,
so choose one delivery per day. After packing, a patrol pays 19c against
10c for the bird. At the regular pork price, the survey pays 24c after
costs against 12c for the jelly. Five portions of feed can cover the pork.

In Old Burrow **R** prioritizes a trail roll, then a pie, when unguarded.
Use the inventory to choose. Eating works at full health when it improves
your guard. Charges persist through saves, block a slime hit apiece and
never stack beyond the stronger meal.

### Play routes

- Clear the cave, take the gel and set the basket. Next dawn collect,
  reset, ring and win again. Identify both samples, sell one jar, dress
  the bird and buy pork. Light both houses and reload in the yard.
- On Spring 3 sell the second pheasant, check that oak is still smoking,
  pack the alder batch and supply the patrol. The survey closes for the
  day. On Spring 4 collect oak before Hilda arrives and pack a pie.
- From the initial 12c this leaves 34c. Eat the pie, reload and take
  three lunges. HP stays at 12 for two hits and drops to 10 on the third.
  Alternatively wait for Hilda and send the pie to the survey for 77c
  total. The [guild tests](TinyFarm.Core.Tests/TinyFarmGuildTests.cs)
  also exercise full bags, invalid sales, stale orders, saves and replay.

## L9 · Generations

Follow the lamb northwest of the repaired coop to **Willow Common**.
The village keeps the nursery and looks after retired animals here.
Press **E** to visit. The south gate leads back to the Old Pasture.

### One nursery place

Choose a resident with Left and Right. All three chicken slots and the
cow, goat, duck, rabbit, sheep, alpaca and pig have their own histories.
A fed adult with at least three trust can pair with an unrelated sire
from either regional flock. Each sire has a flock name and the day
of the booking as a permanent stud number. Choose **Foster** for an
unrelated youngster instead. Any adult can retire this way.

- Compare the preview with Up and Down. Press Enter twice to book nursery
  care for **6c**. There is one place across the farm. A booking commits
  the fee and holds the place until the handover.
- Hens and ducks take two dawns. Other families take three. The adult
  continues living at home. A youngster can wait at the nursery indefinitely.
  Resolve a full nest, milk waiting in the barn or a finished coat first.
- Confirm retirement separately. The adult moves permanently to the common
  and the youngster takes the same place at home with zero growth and
  trust. Existing feed stays in order. Add up to four protein meals where
  space allows. The coop shares them. Name the youngster in its usual book.
- The nursery never takes an animal automatically. There is no age penalty,
  compulsory breeding, culling, meat sale or death. The farm can reach
  maximum trust, production, rare finds and quality with its original stock.

### Inheritance

| Stock | Markings | Nature | Effect |
| --- | --- | --- | --- |
| Farm or foster founder | Native | Steady | Ordinary care and feed |
| Briar | Chestnut with a pale blaze | Gentle | First personal care gives two trust |
| Brook | Cream with dark patches | Thrifty | On every fourth dawn at home a rack meal feeds the animal without using up that portion |

Thrift still needs food. It never duplicates grass or silo hay. The first
cross takes both traits from the sire. A G2 dam passes her nature and
the sire supplies the coat. A G3 dam passes her coat and the sire supplies
the nature. Alternate thereafter. Each animal has one coat and one nature.
The preview is exact and reloading never changes it. A foster starts
again at G1. Trust caps at ten and traits never stack.

### Remembering an animal

**X** cycles between the nursery, pedigree and retired register. Browse
a pedigree with Left and Right. Four portraits fit at once and longer
lines scroll. Select a retired relative and press Enter to visit under
the willow. Up to six retirees graze together. Every older animal remains
selectable. The register keeps each retirement date, trust, output,
pairing and youngster's first name. A rename updates the living family
tree without rewriting earlier production labels.

A pen and arrival day identify a resident. Each handover archives the
departing resident and links the next one to that record. Old milk,
cheese, fibre, dyed swatches, nest milestones, the truffle brush and
prior woodland finds survive retirement. A young pig needs its own
meals and trust before it can find ivory. Existing saves enter as founders.

### Play routes

- On the older Spinner's Green farm, pair Bramble with Brook on Spring 15
  of year four. Reload during the wait. On Spring 18 bring Basil home.
  Check the dapple coat, the earlier wool and the dye bath.
- Give Basil four fed mornings and three visits. On Spring 22 one rack
  portion remains. Pair with Briar for Pepper, a chestnut lamb with
  Basil's thrift. Repeat with Pepper for Sage, who keeps the chestnut
  markings and gains two trust at the first visit. Visit Bramble from
  the pedigree, then reload and check all four generations.
- Back on the original farm, open the paddocks and pair Hazel with
  Briar after grazing. Try to retire her before milking, walk to the
  barn for the final two bottles and return to the nursery. Raise
  Juniper for five fed mornings and collect her first two bottles.
  Check that the four earlier dairy notes still load.
- On the older woodland farm, foster a successor for Pipkin. Raise the
  new pig for three mornings and hunt in Whisper Wood. Check the earlier
  ivory record and brush after another dig and reload.
- The [nursery tests](TinyFarm.Core.Tests/TinyFarmNurseryTests.cs) cover
  all ten homes, founder quality, the last laying hen, retained dairy
  labels, the shared nursery, invalid pairings, saves and semantic replay.

## L10 · The Willowmere Livestock Show

Each season on the 21st the square hosts three classes from 09:00 to
18:00. The rest of the fair runs until 22:00. Enter one exhibit per class.
Open **H** then **X**, browse with the arrows and confirm twice. The
forecast uses the same entry and score as the judge. A new selection
cancels confirmation.

| Judge | Eligible entry | Points | Silver | Gold |
| --- | --- | --- | --- | --- |
| Hilda | Any fed adult, including founders | Trust up to 10, 6 for care today, 4 for having produced | 10 | 15 |
| Bram | One egg in a hen's nest, labelled milk or loose fibre | 4 for origin, 2 to 6 for freshness, up to 8 for grade | 11 | 15 |
| Ada | Labelled yarn, yogurt, butter, fresh cheese or cut wheel from your herd | 5 or 6 for craft, up to 7 for finish, up to 8 for grade | 11 | 15 |

The nest represents the hen's current laying morning. The game doesn't
track the age of each egg. A fresh laying morning scores 6 and stored eggs
score 2. Loose fibre and milk score 6 through one day old, 4 through four
days and 2 thereafter. Soft fibre and a dye bath both help. Dairy finish
counts the starter generation plus one and up to four weeks of aging,
capped at 7. Purchased goods and unlabelled stock stay out of competition.

Every accepted entry earns 6, 12 or 18 coins for bronze, silver or gold
and one point with the judge up to the friendship cap. The village also
pays the value of the single donated item. Animals go home unchanged.
A gold in the ring marks that individual in the family register. A gold
for a product credits the producer separately. Children inherit their
own traits and start with no ribbons.

### Walk through two fairs

- Brush a fed, experienced cow. Check her forecast and compare it with
  another animal. Submit the cow, older soft wool and dyed down yarn.
  Visit Hilda and Ada after judging, then reload and check all three pages.
- Retire the cow at Willow Common. Check her gold in the register and
  visit her under the willow. Talk to Hilda in the shop.
- Return on the next 21st. Check that the original portrait, score and
  retirement still appear. Enter a bottle carrying the retired cow's name
  and compare the young successor's own score with the old champion's.
- The [show tests](TinyFarm.Core.Tests/TinyFarmShowTests.cs) cover eggs,
  milk, an aged wheel, raw wool, yarn, stale and duplicate entries,
  corrupted histories and a separate annual contest at Hilda's shop.
  [Festival authoring](FESTIVALS.md) describes the shared calendar.
