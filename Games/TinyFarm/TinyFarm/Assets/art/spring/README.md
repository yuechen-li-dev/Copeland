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
