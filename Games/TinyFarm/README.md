# TinyFarm: The Sleeping Spring

See the [farming design and implementation ladder](FARMING.md) for F1–F6 and their playtests.

The opening slice: a garden, a home stove and bed, a shipping chest, a woodland crossing, and one attacking slime in
Old Burrow. Harvest a starter turnip, cook healing broth, plant and water, explore, fight or retreat, and come home to
your own harvest after two watered spring nights.

Once Old Burrow is quiet and you are home again, Mara asks for a proper supper ("mushrooms, mint, and one fewer
slime"). That opens the river road: gather hen-of-the-woods and wild mint at Riverside, saute the mushrooms at your
stove with the recipe she gives you, plant a turnip for tomorrow, and bring it all to her. This chapter is the old
stand-alone supper prototype, rebuilt on the current game's stove, combat, journal and dialogue.

After supper, **Reopen the Spring** gives the farm a longer goal. Ship one turnip, one turnip soup (plain or salted)
and one sauteed hen-of-the-woods for the repair crew. The chest pays at 09:00 each day, including when sleep skips
past pickup. You can pack all three together or take several days. A packed item counts only after pickup.
Once all three have shipped, spend 30 coins at the chest to restore the spring. It waters the two original garden
sites beside the fence, including fresh seeds planted there. Press **F** on the farm to extend irrigation into the meadows.

Sela stocks four packets of each variety each morning at the shipping chest for two to seven coins apiece.
If you can't afford a turnip seed, your beds are empty and you have no turnip seeds in your pockets or chest,
select turnip for a free starter seed from that stock.
River mushrooms regrow each morning. The campaign beyond the spring, other rooms and the village shops remain unfinished.

## Tend the land

Face a bed and open the **F** field journal. Rotate crops in each spot to build healthy soil.
Compost repairs a bed immediately. Free clover rests an empty bed for two mornings.
Choose a ripe plant with **Q**, then use the sickle in **F** to sacrifice the plant for a
higher-level seed. Sela registers it automatically. Even levels grow faster and levels 5 and 10
increase yield. Already planted crops keep their original level.

After your first full hand-watered harvest, hold **G** and release to tend a row of three.
Select **1** to water or **2** to till. At Farming 3, hold longer for a 3 by 3 area. At Farming 5,
both actions cost less SP. After spring restoration, buy a channel, wheel and reservoir in the journal.
The hoe shows irrigated sites in blue.

## Grow a giant

Reach Farming 1 and press **V** anywhere on the farm. Select a crop and choose **Breed**
to turn four matching packets and 3 SP into one giant seed. Sela's catalogue sells packets
four at a time. Face a tilled bed with all four spots empty, press **V** and choose **Sow giant**.
Use **E** to water or harvest. Open **V** during growth for projected weight and harvest date.

Each giant yields one numbered specimen. Good soil, high-level seeds, favourable seasons and
consistent watering help it grow heavier. The shipping chest keeps specimens safe by default.
Select the variety in **V**, browse the specimens and choose **Mark for shipping** to sell one
at the next 09:00 pickup from the chest. **Keep safe** cancels the sale.

## Visit the Harvest Fair

Press **H** on the farm for the village board. Check the date and fill one request per season.
Mara and Sela take two ordinary crops from your pockets and pay for three at base price.
Sela also visits on market mornings (days 7, 14 and 28) with news of next week's crop.

On **day 21 of each season, from 06:00 until 22:00**, enter one giant from your pockets or
the chest. Choose **Put on display** to show it by the path and cancel any shipping mark.
Compare the judges' estimates with the next pickup price. **Enter giant** followed by
**Confirm handover** gives the crop to the village permanently for coins and a ribbon.
Use the arrows and Enter or click the buttons. Escape closes the board without confirming.

Display is available all season. Missed the fair? Your giant stays safe on the stand.
Choose **Take down** in H before marking it for sale in V.

## Grow a garden

Select the hoe with **2**. Dots mark cultivable grass south of the path and west of the house. Face a green
preview and press **K** to till a bed with four planting spots. Gold means K will lift an empty bed. Red means
the spot is unavailable. You can walk across beds and work the one immediately ahead.

New games start with turnip seeds in your pockets. Take one packet each of radish, carrot, cabbage,
spinach and eggplant from the shipping chest. Seeds stored there stay safe at pickup.
Select seeds with **1**, then click a packet or cycle with **T** or the left stick button.
Press **K** once per spot. The green corners show where the next seed will go.
**E** picks one ripe plant at the gold corners. At level 1, turnips yield two and other crops yield one. When no ripe plants remain,
**E** waters the entire planted bed, including any seeds you add later that day. A blue line marks wet soil.
Sleep to grow the seedlings. A missed watering costs a day of growth. To choose an exact spot, right-click a
ripe plant to pick it, a seedling to water the bed, or an empty spot with seeds selected to plant there.
With seeds selected, **Q** or a right stick click also cycles through the four spots in reading order,
then back to automatic choice. Use **K** to plant or **E** to harvest or water the chosen spot.
The next action returns to automatic choice.

### Plan for the seasons

Each season lasts 28 days. At 06:00 watered plants grow according to the new morning's season.
Rain wets every bed for the coming day. Dry days pause growth. Crops keep their progress through
the change of season. A cabbage takes four watered mornings in spring, six in summer or autumn
and nine in winter. See the [crop table](FARMING.md#f2-calendar-and-crop-tuning) for the full collection.

The seed strip forecasts the earliest harvest if you water daily. The bonus or penalty applies to the
next morning. Face a planted bed and use **Q** to check each plant's progress and estimated pick date.

### Sell or cook

Open **Catalogue** in the shipping chest, or press **Up** from the first row and then **Left**.
Compare first and last harvests, profit per seed and profit per day. Buy one packet or four for a full bed.
Each week the market pays 50% extra for one fresh crop, rounded down per item. Check the next pickup price
before cooking. A radish earns 16 coins in the first week of spring, while pickles sell for 14 year-round.

Cut spinach twice and pick eggplant three times from a single seed. Water between picks. **Q** shows
the current pick and estimated date. Harvest new crops to unlock recipes at home. Select a recipe
to fill the stove automatically and compare recovery, SP cost and sale prices. See the
[recipe and balance tables](FARMING.md#f3-farm-economy).

## Play

TinyFarm runs on the Aurelian [game shell](../../docs/Aurelian/game-shell.md), on Windows and Linux with .NET 10 and a
Vulkan driver. From the repository root:

```powershell
.\Play-TinyFarm.cmd
dotnet run --project Games/TinyFarm/TinyFarm -c Release
```

The shell supplies the window, resolution and fullscreen, title and pause menus, settings, key rebinding, audio
volume and save slots. Escape pauses, or closes TinyFarm's own screens and conversations first.

| Control | Action |
| --- | --- |
| WASD / arrows | Move; face a nearby target |
| E | Talk, harvest, water, cook, open the chest, or enter a doorway |
| Right click | Walk there; on a person, door, plot, forage, stove or item, walk over and use it |
| J | Swing the sword |
| Space | Dodge in your movement direction |
| 1–4 or mouse wheel, then K / left click | Select a tool, then use it (1 seeds, 2 hoe, 3 axe, 4 sword) |
| T / Q | Cycle seed packets / inspect and choose a planting spot |
| F | Inspect soil, cut seed, compost, sow clover or build waterworks |
| V | Breed and sow giant seeds, inspect growth and manage specimens |
| H | Open the village board, fill a request, display a giant or enter the Harvest Fair |
| Hold G, release | Charge the watering can with 1 or the hoe with 2 |
| R | Eat the least valuable meal in your pockets. Choose a specific meal in the inventory. |
| B | Sleep (beside your bed) |
| I / C | Pockets and equipment / character |
| Mouse, or arrows, Enter, Escape | Click, scroll, navigate, confirm and close TinyFarm's menus |
| Stove | Left/right cycles learned recipes and experiment. Down selects ingredients, left/right removes or adds, Enter cooks. Try one turnip and one water. |
| Shipping chest | Select a row to move goods. Up from the first row selects orders. Up again cycles seeds. Enter buys one. Right selects Repair once deliveries are complete. |
| Catalogue | Up/down chooses a crop, left/right chooses one or four packets, Enter buys, Escape returns to the chest. |
| Click the search box (or Tab) | Type to filter pockets; Enter or Escape finishes |
| Click, Space, E, Escape | Advance, choose and leave conversations |
| F9 / F10 | Toggle HUD / inspector |

A gamepad works too: the left stick moves, South uses, North uses the tool, West swings, East dodges (and backs out of
menus), the d-pad picks tools, Back opens pockets and Start pauses.

Play keys are rebindable in Settings → Controls. Sleeping, and being
brought home at 22:00, checkpoint the game into the shell's save slot.

## Structure

| Project | Role |
| --- | --- |
| `TinyFarm.Core` | Rules, state, intents, inventory, crafting, combat moves |
| `TinyFarm.Runtime` | Simulation host and cadence, content, dialogue, schedules, navigation, semantic persistence |
| `TinyFarm.InputMan` | Application policy: TinyFarm's screens (pockets, character, stove, chest), dialogue, feedback |
| `TinyFarm.UI` | Machina UI presentation of the HUD and menus |
| `TinyFarm` | The `IGame` (`TinyFarmApp`): shell input contexts, saves and checkpoints, world and HUD native layers, assets |
| `TinyFarm.Oblivion` | Live inspection surfaces |

`TinyFarmApp` translates shell actions into the InputMan frames TinyFarm's game logic reads, so the rules are unchanged.
The world, Mara's dialogue portrait and the HUD are `INativeLayerPresenter`s on the shell's layer stack. The cursor
comes from the shell's pointer input (InputMan) and goes into the same Machina hit-testing the menus always used. Saves store TinyFarm's semantic
snapshot (validated against this build's definitions) inside the shell's save envelope.

## Proof

```powershell
dotnet test Games/TinyFarm/TinyFarm.Core.Tests
.\Play-TinyFarm.cmd --headless --playtest-script Games/TinyFarm/Playtests/shell-headless.json --output artifacts/local/tinyfarm-headless --save-root artifacts/local/tinyfarm-headless/saves
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/shell-native.json --output artifacts/local/tinyfarm-native --save-root artifacts/local/tinyfarm-native/saves
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/spring-native.json --output artifacts/local/tinyfarm-spring --save-root artifacts/local/tinyfarm-spring/saves
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/cultivation-native.json --output artifacts/local/tinyfarm-cultivation --save-root artifacts/local/tinyfarm-cultivation/saves
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/calendar-native.json --output artifacts/local/tinyfarm-calendar --save-root artifacts/local/tinyfarm-calendar/saves
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/economy-native.json --output artifacts/local/tinyfarm-economy --save-root artifacts/local/tinyfarm-economy/saves
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/fields-native.json --output artifacts/local/tinyfarm-fields --save-root artifacts/local/tinyfarm-fields/saves
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/giants-native.json --output artifacts/local/tinyfarm-giants --save-root artifacts/local/tinyfarm-giants/saves
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/festival-native.json --output artifacts/local/tinyfarm-festival --save-root artifacts/local/tinyfarm-festival/saves
```

The shell tests drive TinyFarm through the shell's input path: new game and movement, Escape closing pockets before it
pauses, clicking pockets, typing a search, the wheel, right click and clicking through dialogue, a save round trip that
matches the semantic hash, and sleep checkpoints. `TinyFarmSupperChapterTests` plays the supper chapter end to end
through the resolver, with a mid-conversation save, a mid-quest save and replay parity. Facts under `tinyfarm.*`
(screen, scene, minute, status, journal, supper, search, semantic hash) can be asserted from playtest scripts.

The supper chapter has its own scripts, `supper-headless.json` and `supper-native.json`. They reach later scenes with
the `walk STAGE` command (`burrow`, `request`, `riverside`, `gather`, `cook`, `mara`, `finish`), which plays the
qualification walkthrough through ordinary resolver intents.

The spring script continues through day nineteen. It walks to targets, uses shell key presses for farming, sleeping,
cooking and buying a seed, and clicks chest actions to ship goods and pay for repairs. It checks save round trips
before pickup and after repair, then funds all three irrigation upgrades with harvests.

The fields script earns Farming 1, cuts a level 2 seed, rests the soil through a save and reload,
and uses both charged tools. See the [field art notes](TinyFarm/Assets/art/fields/README.md).

The giants script grows a giant cabbage from a new campaign. It checks its weight, two save
round trips and protection through one pickup before selling during cabbage week.

The festival script fills Mara's spring request, displays a giant, checks the villagers' visit,
skips the fair, reloads to enter, earns a ribbon and plants eggplant on Summer 1.
See the [stand and ribbon art notes](TinyFarm/Assets/art/fair/README.md).

The cultivation script tills meadow grass, fills a bed, checks two expected refusals, reloads the watered
bed, harvests and replants one spot, then finishes the harvest and lifts the bed on day five.

The calendar script grows all six varieties, checks rain and missed watering, reloads a mixed bed
on Spring 28 and checks both plants' progress on Summer 1.

The economy script orders a bed of seeds, picks spinach twice, reloads during regrowth, cooks four
garden recipes, eats stew and verifies a mixed shipment pays exactly 74 coins.

## Art

Gardener, Mara, Elias and Sela have painted portraits in the agent panel; Mara, Elias and Sela have matching walk
sheets. The [cast art pass](../../docs/research/tinyfarm-cast-art-pass.md) keeps identity art independent of controller
role. The
[character sprite workflow](../../docs/research/tinyfarm-character-sprite-workflow.md) includes a Gardener-derived
blank pose template, exact imagegen prompts, import checks and an animation preview for generating the next character.

The normal launch uses [concept-guided shoreline and roads](../../docs/research/tinyfarm-natural-shoreline.md):
multiscale ground, a meandering river, curved paths and painted reed/rock/grass clusters. Ground is baked at authoring
time; water and objects stay live. `--terrain legacy`, `alpha` and `detail` retain ground comparison controls.
The [first blending experiment](../../docs/research/tinyfarm-terrain-blending-experiment.md) retains its original evidence.

The [spring art notes](TinyFarm/Assets/art/spring/README.md) cover the garden, crops, Hearth House and seven
[art slots](../../docs/Aurelian/art-slots.md) for gatherable objects, the bench and the recipe card.
The manifest retains SVG composition guides and pins each painted PNG by hash.
The [calendar art notes](TinyFarm/Assets/art/calendar/README.md) cover the two crop sheets and 24 growth sprites.
The [kitchen art notes](TinyFarm/Assets/art/kitchen/README.md) cover the six recipe illustrations.

The [giant art notes](TinyFarm/Assets/art/giants/README.md) cover all 24 giant growth sprites.

## Saves

Existing shell campaigns upgrade to village life on load. Giant crops, stored specimens and
shipping marks carry over. The stand and ribbon record start empty. Field saves retain their soil,
registered seeds, farming rank, irrigation and standing crops. Pre-field saves start with fresh
soil and level 1 seeds. Spring repairs still supply both fence beds.
Calendar saves keep seed purchases, growth and planting dates. A standing plant begins on its first pick.
Buy the additional seed varieties from Sela in an existing campaign.

Shell saves are identified as `tinyfarm.sleeping-spring` across chapters. On first start, the last pre-shell
save (`sleeping-spring-a3` in `%LOCALAPPDATA%\TinyFarm\saves`) is imported into the empty menu slot and moved
forward to the current chapter. Older pre-shell slots (Gate A, A2, the supper prototype) are not imported.

Earlier proof modes, milestone scenarios (M1–M25), the MonoGame frontend and the TinyFarm playtest CLI were removed when
TinyFarm moved onto the shell; git history keeps them. Gate A evidence is
in `artifacts/tinyfarm-gate-a/` and the [Gate A report](../../docs/milestones/tinyfarm-mvp-gate-a-report.md).
