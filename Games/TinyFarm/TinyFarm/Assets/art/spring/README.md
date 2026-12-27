# Reopen the Spring artwork

The built-in imagegen tool generated three original game assets. The garden sheet and Hearth House background ship
as generated. The forage atlas was unpacked into the existing art slots with transparent padding to match each
slot's aspect ratio. The last two cells remain together as the seedling and ripe turnip sheet.

| Source | Runtime files and layout |
| --- | --- |
| Garden | `garden.png` has the closed and open chest across the top and the dry and flowing spring below. |
| Forage | `maitake.png`, `stump.png`, `mint.png`, `salt.png`, `rock.png`, `recipe.png`, `bench.png`, `turnips.png` in reading order. |
| Interior | `hearth-house.png` sits behind the existing stove, beds and loose recipe card. |

The spring takes one section of the existing fence. Its water spray follows the simulation clock.
The stove, chest, plot and bed positions come from game state. The backgrounds add no collision or interaction targets.

## Generation prompts

### Garden

Create a single production 2D RPG sprite atlas, transparent PNG, square, exactly four isolated painted game sprites on a regular 2x2 invisible grid. Every sprite centered inside its own quarter with a generous 10% transparent border on all sides of each cell. Clear transparent seam at x=50% and y=50%. No dividing lines, labels, text, people, ground plane, drop shadows or backdrop. Beautiful tactile hand painted cozy farm fantasy, late morning sunlight from upper left, bright moss greens, burnished warm honey oak, chunky rounded silhouettes, dark umber occlusion and crisp lit bevels. Detailed gouache textures, designed to read small. Consistent near orthographic 3/4 top-down view from the south looking north, see front and top, NO horizontal rotation.
TOP LEFT: closed farm shipping chest, broad squat slatted oak box with gently arched lid, dark teal metal corner braces, brass studs, a large white turnip painted on a dark green enamel badge with two bright leaves attached on front. No lock.
TOP RIGHT: matching identical shipping chest but lid flipped fully open, dark interior, same size and angle and turnip badge at front.
BOTTOM LEFT: dry, abandoned mossy stone farm spring, low round basin of weathered warm grey cobbles, a little arched back of stone with a projecting bamboo spout above cracked dry soil in the basin, tufts of grass. Looks like a little garden fountain.
BOTTOM RIGHT: exact same repaired stone spring alive with sparkling turquoise water in basin and a ribbon of bright water tumbling out of bamboo spout, lush leaves and white daisies on edge. Match dry version outline. All four images separate, sprite sheet for direct engine use.

### Forage

A single production sprite atlas for an original cozy farm RPG. A square transparent PNG. Exactly NINE individual sprites arranged precisely on an invisible 3 by 3 grid of equal square cells. Each single prop centered within its own cell, occupies at most 80% of cell width or height, ample gap on every side, absolutely no overlap, no grid lines, no ground plane, no backdrop, no text labels, no people, no external cast shadows. Crisp painterly hand painted storybook game art. Bright warm afternoon sunlight from upper left, rich golden green moss, lively saturated colors with earthy umber shade, brush texture and chunky shapes with small specular details made to read at 80 pixels. Camera consistent orthographic 3/4 top down looking north, see front and top, no horizontal rotation.
First row left: small mossy tree stump overgrown with lush frilly fan clusters of honey brown hen of the woods mushrooms with bright cream edges. First row middle: the same short mossy stump with the mushrooms gone, sawn top showing, a sprout at the base. First row right: a sprig of fresh green wild mint, plump bright serrated aromatic leaves on short stems with lavender flower spikes.
Second row left: low crag of charcoal grey rock with some large glittering milky white salt crystals jutting from top. Second row middle: the same hunk of grey rock with salt chipped away, shallow pale scars. Second row right: a small parchment recipe card lying flat slightly tilted, little painted turnip and red wax seal.
Third row left: low rustic park bench of honey oak slats, horizontal front view, spots of moss on legs. Third row middle: a tiny bright green turnip seedling, two tender leaves rising from a pinch of soil. Third row right: one plump ripe white turnip with a purple shoulder and crisp full green leaves, emerging from pinch of soil. Keep the full silhouettes separate and contained in their individual squares with clear transparent gutters along all thirds.

### Interior

Production background plate for Hearth House, a cozy farmhouse interior for an original painted 2D top-down farming RPG. A landscape 3:2 image, exact rectangular orthographic view from directly overhead, a single large wooden cottage room that fills every pixel to the edges, floorboards horizontal, camera aligned to the grid. High quality hand-painted storybook game art, warm golden indirect sunlight across darker amber wood, rich wood grain with nailheads, hand-hewn joinery and subtle wear, atmospheric contact shadows, tiny period details, carefully designed value composition, warm honey, teal and russet. Beautiful narrow dark timber wall border right along top and side edges with ornate beams, tiny hooks of dried lavender, amber lamplight, potted trailing vines and bright curtained windows ONLY at extreme north edge. Bottom edge a very thin oak sill, small open doormat centered 87.5% of image width from left along bottom edge for exit. Light filtering in from top left, soft wavy diagonal window light on floor. Floor fills 95% of canvas: large welcoming faded blue-green and ochre kilim rug with woven leaf-and-diamond border and fringe in LOWER LEFT quadrant only, rug centered at 25% across and 70% down, spans 26% of total width. Small circular dark slate stone hearth pad flush to floor centered at 54% across, 56% down, diameter just 14% of total width. A few subtle copper touches and motes in the sunlight. Remaining area is richly detailed clear walkable horizontal oak floor, keep the center and upper area open for game pieces. This is an EMPTY room background, no furniture, NO BEDS, NO STOVE, NO TABLES, no chairs, no foreground objects or creatures, no people, no UI, no text, no grid, no surrounding exterior, no black margins or letterboxing. The furniture sprites will be layered in-engine.

## First supper

The built-in image generator made these three PNGs for the opening. They ship as generated.

* `supper.png` uses the Mara and gardener v1 portraits as references for the evening cutaway.
* `hearth-rain.png` is an overcast edit of `hearth-house.png`. It replaces the painted sunlight when it rains or gets dark.
* `river-sign.png` marks the lower fork with white waves on a blue board.

### Supper prompt

Create an original beautiful painterly story event illustration for this farming JRPG using the two reference portraits to match characters and clothes accurately. One single widescreen 16:9 painting, edge to edge, no borders, no text. Cozy close medium two shot of the two friends seated across a humble candle-lit wooden dining table in a cottage kitchen at evening. Mara from reference one, auburn curly loose updo and red kerchief and olive shirt with brown apron on the LEFT, smiling tenderly at the young adult farmer from the second reference seated RIGHT, side view, chestnut hair and blue jacket with orange scarf, the farmer's straw hat with blue ribbon hangs behind them. The girl offers a small sprig of mint towards a steaming dish of pan fried brown mushrooms in the middle. Two ceramic bowls, loaf, a little candle. An open farmhouse window behind them shows deep twilight blue and peach sky, orchard and a few fireflies. Luminous honey light catches the faces and curls and steam. The feeling of being welcomed home after a long first day. Sincere emotion, detailed storybook brushwork and rich natural colour, beautiful hand painted JRPG key art consistent with supplied artwork. Keep both faces and the mushroom plate in the upper two thirds because game dialogue UI later covers bottom quarter. Two people only, natural hands. No text or UI.

### Hearth prompt

Edit this 3:2 farming JRPG background to be the exact same room on an overcast rainy day. Remove all shafts of sunlight and bright patches of sunlight on the wooden floor. Change the outdoor view through all three windows to cool misty blue-green rain with little streaks and drops on the glass. Gentle diffuse cool lighting, two warm lanterns glow invitingly. Retain natural rich deep medium brown plank texture, subtle shadows, cozy warm detail. No beams of light anywhere, no sunny yellow windows. Preserve the exact original composition, scale, alignment and 3:2 aspect ratio, three window positions, walls, floorboards and their size, rug, stone circle, overhead game camera, same painterly art style. Do not add furniture, objects, people, text or borders. Floor must stay open for sprites.

### Sign prompt

Draw one isolated game prop sprite on a fully transparent background for a cozy high-end hand painted fantasy farming JRPG, slightly top-down orthographic view. One rustic hand-carved wood roadside signpost, a short stout brown post with a single broad turquoise-blue wooden board on it shaped like an arrow pointing RIGHT. Important: the blue arrow carries a bold white pictogram of water, just two thick parallel white wavy lines centered on blue. No letters or words, no other symbols. Large broad saturated teal arrow with a golden brown wood trim, a couple of round brass nails. Very clear silhouette, rich warm dark brown outlines and gouache shading, sunlight upper left, simplified for readability at small size. A tiny tuft of grass, pebble and two small white daisies by the post foot. Show entire prop, fill canvas with it. Square canvas. No scenery, no ground plane, no cast shadow.
