# Livestock artwork

## The Salt & Cleaver · L1

Seven original paintings made with the image generator. The game reads the
PNGs at source resolution. [VillageArt](../../../TinyFarmVillageArt.cs)
pins the shop and food sheets. [CalendarPresenter](../../../TinyFarmCalendarPresenter.cs)
maps the eight hand-framed plants, the mill orders and the breakfast skillet.

- [Hilda's portrait](../../characters/hilda-l1/portrait.png) and
  [walk sheet](../../characters/hilda-l1/walk-sheet.png) use her auburn
  braid, teal kerchief and striped apron across the four directions.
- [Facades](facades.png) share the door position in clear weather and snow.
  The [interior](room.png) leaves the shopkeeper and aisles to the simulation.
- [Soybeans](beans.png) grow across the top row. The giant row below ends in
  one split pod to make the harvest easy to read on a crowded farm.
- [Goods](goods.png) follows the counter's three rows of four products.
  The last row shows protein, grain and balanced feed, then bacon and eggs.
- [Daisy Beans](dish.png) is Hilda's collaborative dish in the tasting book.

## The Breakfast Table · L2

[Breakfast sheet](breakfast.png) · 1086 × 1448 RGBA. The image generator
painted twelve plates for the stove and the Copper Kettle. The four rows
are omelettes, stews, custards and pastries. Each row follows the order of
the corresponding breakfast page. The native presenter uses the same
named region for previewing a substitution and ordering from Bram.

## The Old Pasture · L3

The [meadow](pasture.png) and [winter meadow](snow.png) share a 16 by 10
play space, a path to the south and a clear area for the coop. The
[yard sheet](yard.png) pairs the two buildings above the two gates.
The [hen sheet](hens.png) has three rows of idle, stepping, pecking and
sleeping poses. The last row pairs empty and full feeders and nests.
The scene and care book use the same sprites. A hen's daily progress
comes from the simulation. The native presenter animates the flock
between dawns and lights the roost in the evening.

## A Barn of Our Own · L4

The [summer paddock](barnfield.png) and [snowy paddock](barnfrost.png)
have the same south path as the meadow. A dry stone wall, hawthorn hedge
and stone trough distinguish this yard. The [barn sheet](barn.png)
contains both buildings, the east sign and the manger.

The [dairy sheet](dairy.png) supplies the calf, kid and adult goat. Each
row has a standing, walking, feeding and sleeping pose. The original
adult cow's tail crossed the boundary between two frames. A separate
[adult cow sheet](cow.png) gives each pose extra space. The game loads
the original PNGs and selects the frames in TinyFarmVillageArt.

## Greener Pastures · L5

The [pasture sheet](leys.png) supplies five kinds of forage, stubble,
a silo, a compost bin and a tied bale. TinyFarmVillageArt selects the
individual frames. The paddock book and the yard share them. Standing
cover tracks meals left, with snow hiding dormant crops. The hurdles
reuse the farm fence.

## Milk & Rennet · C9

The [rennet sheet](rennet.png) supplies the milk bottle, starter pot,
thistle rennet, yogurt, stamped butter, fresh cheese, press and two
wheel ages. The dairy book and cellar tables share these frames.
The original PNG is loaded by hash in TinyFarmVillageArt.

## Wool & Whiskers · L6

[Wool](wool.png) has three rows of animal poses, from the duckling to
the shorn ewe. [Distaff](distaff.png) provides the tools, three fibres
and natural, Rose and Leaf skeins. The pasture and the book use the
same frames. [Spinner's Green](green.png) uses the barnfield plate as
a composition reference. Its [winter view](whitegreen.png) uses
the warm plate to keep the pond, cottage and return path in place.

## The Woodland Forager · L7

The [forager sheet](forager.png) contains four hog poses, four alpaca
poses, two fibres, a brush, a basket, three woodland finds and the
mound. [Whisper Wood](oakwood.png) and its [snowy counterpart](snowwood.png)
share three landmarks and a south path. The game draws the mounds,
companion, basket and current find over each clearing.

## The Provisioner's Guild · L8

[The guild sheet](guild.png) supplies the two basket states, bell,
sample, meat, jelly, rations, pack, both smokehouse states, scales
and green banner. [The Smoke Yard](smokeyard.png) leaves the walking
floor and south entrance open. The game layers each house separately
with light while smoking and a floating dish when ready.

## Generations · L9

[Willow Common](common.png) has an open nursery and a south gate. The
game places the waiting youngster in the shelter and up to six retirees
in the meadow. [Young animals](babies.png) and [adults](coats.png) share
a sheet layout. Each species has a chestnut blaze and a dapple variant.
Read the pairs across each row in order from hen to cow, goat to duck,
rabbit to sheep, then alpaca to pig. Native founders use the original
art. The game maps the same inherited markings to home, pedigree and
retirement portraits.

## The Willowmere Livestock Show · L10

[Show art](show.png) contains the bronze, silver and gold rosettes,
the garland arch, judges' table and pennant, a trophy, the egg basket
and an honours book. The portrait and parade reuse the actual family
coat. Product cards use the dairy and spinner sheets.

## Generation prompts

### Show

Square transparent game sprite atlas for an original cozy storybook farming RPG. Exactly NINE separate isolated cutout illustrations centered in a regular invisible 3 by 3 grid with wide empty transparent space around each, three rows and three columns, each sprite fills 80 percent of its own square cell. No shadows or floor. Hand painted gouache, luminous honey highlights and rich teal and red tones, precise sepia ink edges, delightfully detailed legible silhouettes and three-quarter slightly overhead perspective. No writing or letters.
Row one three distinct large prize rosettes with two trailing ribbons, each has a round metal center embossed with a tiny sheep face. 1 russet copper bronze rosette, 2 pale blue and silver rosette, 3 golden yellow and deep teal champion rosette.
Row two three rustic village livestock show props. 1 a small freestanding wooden ceremonial arch garlanded with green and gold pennants and marigolds, open and transparent in middle, no backdrop. 2 a wooden trestle table with dark teal cloth and a display of milk bottles, eggs and cheese, 3 a teal vertical pennant on a wooden pole in a wooden base, decorated with a big golden sheep emblem.
Row three three icons. 1 a golden livestock trophy on dark wooden plinth with a little golden cow on top, 2 a woven basket of fresh brown chicken eggs lined with straw, 3 a dark teal leather village keepsake album with a gilded horseshoe and a red ribbon bookmark. Nine isolated full objects, three per row, no text, transparent.

### common

Original game background art, landscape 16:10, full bleed overhead three-quarter top down view, cozy medieval European farm RPG, exquisite storybook painted gouache with fine warm ink edges, clear sunlit midsummer palette. An enchanting communal retirement pasture with a tiny nursery. Game map. The LOWER TWO THIRDS is a large, absolutely empty, open, walkable grassy meadow, with a subtle soft worn trail from the gate at bottom center up to the nursery, specks of clover, tiny wildflowers and dappled sunlight. Around the very edges rustic low split rail fences enclose this broad clearing except for an open gate in the middle of bottom edge. Along the TOP QUARTER ONLY sits a charming small rustic red shingle roof nursery stable with an open straw bed in a shade shelter, garlands of flowers and a big red heart on its gable, a tiny trough, hay bales. To the left, an ancient willow with cascading branches. To the right a couple of flowering apple trees. Behind the barn a narrow strip of distant green rolling fields. Let light fall from upper left. The whole meadow MUST be empty for placing game characters later. NO animals, NO people, NO text or numbers, NO UI, NO overlay, NO border, no grid.

### coats

Square sprite atlas, TRANSPARENT background. Original cozy farming RPG, hand-painted soft gouache and precise dark sepia ink outlines, charming luminous warm colors, small squat chibi proportions, detailed fur, elevated 3/4 side view facing LEFT. SIXTEEN isolated full-body cute adult farm animals arranged in an EXACT REGULAR 4 by 4 invisible grid. Equal square cells. Center each creature within its cell, with ample clear transparent padding on all sides, no ground, no scenery, no shadows, no overlap, no frames, no text or letters. Strong clear silhouettes. Two hereditary coat patterns: Chestnut has a warm cinnamon brown body with one bright creamy white forehead blaze. Dapple has a pale cream body with very distinctive large dark charcoal round patches. Every row consists of two pairs, chestnut then dapple.
TOP ROW left to right: 1 chestnut chicken hen with red comb, 2 white and black spotted hen with red comb, 3 chestnut dairy cow with horns, 4 black and white spotted dairy cow with horns.
SECOND ROW: 1 chestnut goat with little horns and beard, 2 black and white spotted goat, 3 cinnamon brown duck with orange bill, 4 white and black patched duck with orange bill.
THIRD ROW: 1 chestnut fluffy angora rabbit, 2 white and black spotted rabbit, 3 cinnamon fluffy woolly sheep, 4 white woolly sheep with large charcoal spots.
BOTTOM ROW: 1 chestnut fluffy alpaca with long neck, 2 white long neck alpaca with black patches, 3 russet brown pig with pink snout and curly tail, 4 pale pink pig with very clear large charcoal spots and pink snout. Strictly four animals per row and exactly four rows.

### babies

Square sprite atlas, TRANSPARENT background. Original cozy farming RPG, hand-painted soft gouache and precise dark sepia ink outlines, charming luminous warm colors, small squat chibi proportions, detailed fur, elevated 3/4 side view facing LEFT. SIXTEEN isolated full-body tiny adorable BABY farm animals arranged in an EXACT REGULAR 4 by 4 invisible grid. Equal square cells. Center each creature within its cell, with ample clear transparent padding on all sides, no ground, no scenery, no shadows, no overlap, no frames, no text or letters. Strong clear silhouettes. Two hereditary coat patterns: Chestnut has a warm cinnamon brown body with one bright creamy white forehead blaze. Dapple has a pale cream body with very distinctive large dark charcoal round patches. Every row consists of two pairs, chestnut then dapple.
TOP ROW left to right: 1 a cinnamon fluffy chick, 2 a white chick with black spots, 3 a baby chestnut calf, 4 a black and white patchy calf.
SECOND ROW: 1 a cinnamon baby goat kid, 2 a black and white spotted baby goat kid, 3 a little honey cinnamon duckling with orange bill, 4 a white and black duckling with orange bill.
THIRD ROW: 1 tiny cinnamon bunny, 2 little white and black bunny, 3 fluffy chestnut lamb, 4 white and black spotted lamb.
BOTTOM ROW: 1 chestnut baby alpaca cria, 2 white and black spotted baby alpaca, 3 chestnut piglet with pink snout, 4 pink piglet with charcoal spots. All are babies, sweet, curious, fluffy, round, big heads and tiny feet. Exactly FOUR animals per row, four rows.

### guild

Square transparent 4x4 sprite atlas for an original cozy European farming RPG, SIXTEEN hand-painted objects. High-end watercolor gouache, fine dark warm ink contours, luminous rich colors, charming intricate detail, legible small silhouettes. Three quarter front slightly elevated view, no characters, no text or lettering, no numbers, no tiles or grid lines, no background. Exactly 4 rows of 4 objects each placed centrally in a regular invisible square grid with wide transparent clear gutters between all objects. Each sprite fills 75 percent of its square.
TOP ROW: 1 a small woven hazel bird trap propped open on a stick with golden grains, 2 a closed wicker trap with long green and red pheasant feathers poking out, 3 a rugged mossy boulder with glowing turquoise crystals and a brass handbell, 4 a sealed cloudy turquoise blob sample in a round glass jar, wax stopper and question mark tag without words.
SECOND ROW: 1 wild game meat wrapped in butcher paper tied with twine adorned with a beautiful pheasant feather, 2 two small neat pink pheasant breast fillets on a wooden cutting board with rosemary, 3 a glass pot of clear amber monster jelly with a tiny teal leaf seal, 4 smoked deep russet pheasant breast slices on rustic wooden platter.
THIRD ROW: 1 a slab of amber glazed smoked pork on a board, 2 a rustic smoked meat and lettuce sandwich in a crusty bread roll tied in gingham paper, 3 an ornate golden raised hand pie with a shield shape baked on top and sprig of thyme, 4 a packed expedition rucksack with a bed roll and canteen.
BOTTOM ROW: 1 quaint squat half timbered stone meat smokehouse hut, red tiled roof, short chimney and planked wooden door, 2 same smokehouse working with open doors, hanging meats, warm orange glow and small puff of smoke, 3 a brass butcher's balance scale with two pans, 4 green wool guild banner with golden crossed knife and fork emblem on a wooden pole. True transparent background. All items fully visible, no cropped edges.

### smokeyard

Original full bleed 16:10 landscape video game background plate for a cozy detailed hand painted farming RPG. A sheltered, open-sided guild courtyard in a rustic half-timbered medieval provisioner's workshop, high overhead almost top down 3/4 view. Beautiful atmospheric storybook gouache with warm ink outlines and fine painterly texture, rustic ochre and walnut timber, lanterns and amber firelight against teal shadows. This is an EMPTY room for a game to add equipment sprites. Entire floor occupies bottom 80% of picture. Broad open floor of pale warm worn irregular cobblestones clean and empty. At upper edge a back wall with a wide high window onto the glowing green countryside and sunlit pine trees, a few garlic braids, herbs and copper pans hanging along the top. A large wooden prep table with loaves, red gingham cloth, a flour bag and neat wrapping paper at the TOP CENTER x50%, y24%, base ends at 34% down. Thin framing oak pillars on the extreme sides, baskets, woodpiles and kegs only at extreme edges x0-10%, x90-100%. At bottom edge low stone wall with an open exit at BOTTOM CENTER facing viewer. Scattered sun patches and worn paths on stone. Leave two broad EMPTY symmetrical areas centered at (25% across, 40% down) and (75% across, 40% down) for the game's two large machines to be overlaid later. No characters, no animals, NO ovens, buildings or machines in the room, no text, no UI. Richly rendered, charming.

### forager

Original cozy European farming RPG. A single SQUARE TRANSPARENT sprite atlas of SIXTEEN hand painted sprites in an invisible regular 4x4 grid. Bright golden storybook gouache, crisp brown outlines, friendly black bead eyes, blush. Slightly elevated three-quarter side view, animals all face RIGHT. Each object centered, scaled to 77% of its own square cell leaving wide clear transparent gutters. No floors, ground shadows, background, letters, frames or lines.
Row 1: tiny pink piglet with a ginger patch on its back, plump adult pink hog with a ginger patch on its back and little teal bandanna, same adult hog sniffing the ground snout down, same hog sitting proudly snout up.
Row 2: a baby fluffy cinnamon alpaca with cream face, tall thick-fleeced cinnamon alpaca cream face wearing a woven red collar and gold bell, same adult alpaca freshly shorn slender body fluffy head, same adult with thick fleece grazing neck low.
Row 3: bundle of copper brown pig bristles bound with ribbon, roll of cinnamon alpaca fleece tied with twine, short rustic wooden bristle brush, woven mushroom basket with a small digging trowel.
Row 4: cluster of wrinkled black truffles, one precious knobbly ivory truffle with tiny gold sparkles, a pair of golden chanterelle mushrooms, a little mound of freshly dug earth with fallen leaves. Exactly 4 rows and 4 columns. All complete isolated cutouts.

### oakwood

Full bleed 16:10 landscape background for a cozy 2D fantasy farming RPG, viewed from high overhead at a slight tilt, ground fills the entire picture. An enchanted quiet woodland truffle clearing, mossy and lush. Detailed warm luminous painterly gouache with delicate ink, shafts of sunlight falling from the upper left, glints of golden pollen floating on the air. Rich deep teal woodland foliage around the edges. Composition for a game: a massive gnarled ancient oak with curling roots at the top center, spreading canopy framing the top edge, base of the trunk at x50% y32%. At left edge x12% y54% a hollow log covered in velvet moss. At right edge x88% y54% a cluster of silver birch trunks with white bark. Tiny mushrooms, ferns, bracken, fallen copper leaves and small flowers around the perimeter. Broad sunny open soft clearing in the middle and lower two thirds, with short grass, patches of warm golden earth, only slight dappled shadow. A footpath into the scene from the BOTTOM CENTER. Keep the center 70 percent wide from y35% down open for character movement. No animals, no people, no signs or markers, UI or lettering. Make it an inviting and beautiful place.

### snowwood

Paint exactly the same game scene in winter. Keep the 16:10 camera, the bottom center exit path, hollow log, oak and birch placements and all proportions identical. Beautiful snow on the ground crossed by cool blue shadows and sparse brown oak leaves, bare branches covered with clumps of snow. Rich clear, magical winter sunrise light in the clearing. No characters, animals, tracks or text.

### wool

Original cozy European farming RPG sprite atlas. A single square TRANSPARENT PNG. PRECISE 3 by 3 invisible regular square grid of NINE full-body animal sprites each isolated. All facing right, slight top-down three-quarter side view. Clear silhouettes, sweet black bead eyes, blush, rich warm storybook gouache and watercolour, fine brown ink outlines, golden light, crisp even at small size. CENTER each animal in its cell. Make each 76% of the cell. Wide clear transparent gutters between all items. All feet and ears visible. NO shadows, grass, scenery, words, frames or lines. TOP row left to right: one baby fluffy yellow duckling standing, one healthy adult white farm duck standing with an orange beak and orange feet, one same white duck walking with its head low dabbling and tail up. MIDDLE row left to right: one adorable little gray-and-cream bunny sitting up, one large adult fluffy cream Angora rabbit with smoky gray upright ears and gray nose and feet sitting, one same adult rabbit after combing with a short cream coat and gray ears and face hopping stretched out. BOTTOM row left to right: one little white lamb with a cocoa-brown face and feet, one big plump mature ewe sheep with very thick curly cloud-white fleece and a cocoa brown face and feet wearing a red collar and brass bell, one same mature ewe freshly shorn with very short ivory coat and cocoa face and feet with red collar and brass bell grazing. EXACTLY 3 evenly aligned rows and columns. Charming high-end game art.

### distaff

Square transparent sprite atlas. Original rustic European farming RPG. Exactly NINE separate hand painted objects in an invisible 3 by 3 regular grid. Charming high quality luminous watercolor and gouache illustration, warm golden highlights, crisp brown ink outlines, three-quarter front slightly overhead view. Bold simplified readable silhouettes. Each item is centered and fills about 76 percent of its square cell, generous TRANSPARENT empty gutters, no object crosses any cell edge, complete separate cutouts. No shadows, no floor, no text or letters, no frames. TOP ROW left to right: 1. a quaint spinning wheel made of polished golden wood with one big spoked wheel, legs and foot treadle. 2. a low wooden stave dyer's tub filled with magenta dye, wooden stirring stick and a rose-red skein draped over the edge. 3. a pair of old steel sheep shears with red loop handles on a little tuft of white wool. MIDDLE ROW: 4. small bundle of soft ivory white duck down feathers tied with a green ribbon. 5. fluffy pearl grey angora rabbit fibre with a little wooden comb. 6. large cream curled sheep fleece bundled with brown twine. BOTTOM ROW: 7. thick twisted hank of unbleached cream yarn bound with a leather band. 8. identical hank of deep cranberry red yarn. 9. identical hank of rich leafy green yarn. Keep a precise grid with evenly spaced rows and columns. No background anywhere.

### green

Create one beautiful original 16:10 landscape background plate for a high-end cozy 2D fantasy farming game using the reference for camera, art style and play area geometry. Full bleed orthographic top-down woodland clearing with bright mossy green grass and fine speckled flowers. Theme is a spinner's glade. Replace top center with a single small, charming rustic half-timbered English shepherd's cottage, steep weathered blue shingle roof, warm oak cross beams, white plaster, golden lantern, fine climbing roses, tiny round window and red-brown open barn doors. Cottage occupies top center third from top to 39 percent of image height. A clear turquoise duck pond fringed by reeds, rocks, lily pads and white water lilies on far LEFT center from x 7% to 28%, y 34% to 63%. One very short low split rail fence at far right, small flowers. Corners framed by trees. Keep the center and lower 55 percent open sunny green lawn for character movement. Broad footworn golden dirt path along center from cottage straight down through the BOTTOM CENTER exit, old wooden rail fence on either side along bottom edge. Warm golden morning. NO animals, people, labels, tools, UI or text. Highly detailed painterly soft-edged gouache pixel art, warm and inviting. Match composition ratio of reference.

### whitegreen

Edit the supplied 16:10 game background to be the same place in WINTER with softly glowing golden lights, snug snow on the cottage roof and snow on the ground, bare branches, frost, icicles, soft blue shadows on white snow and a clear walkable path. The pond is icy. Preserve the exact placements, size, camera, cottage and pond and path geometry. Keep the broad bottom center exit through the fence open. Winter morning light, cozy and inviting. No animals, people, text, UI, falling flakes or other objects.

### rennet

Square transparent sprite atlas for an original cozy 2D farming RPG. PRECISE 3 by 3 invisible square grid. Exactly nine isolated separate items centered in equal square cells, easy to crop. Each object fills 75 percent of cell, transparent empty gutters on all sides. No shadows, floor, lettering, border, frames, or background. Charming rustic European fantasy kitchen art, slightly elevated front view, warm luminous hand-painted gouache with crisp fine brown ink contours and bold color, clear at 80px. TOP ROW left to right: 1. glass milk bottle with a red gingham cloth cap tied with twine, 2. small blue and white patterned lidded ceramic crock for starter culture, 3. tiny green glass potion vial of golden rennet with a cork and purple thistle flower tied to it. MIDDLE ROW: 4. small blue ceramic bowl heaped with swirled white yogurt, 5. golden yellow butter pat embossed with a flower on a green leaf, 6. small soft white round fresh goat cheese with a little rosemary sprig on top. BOTTOM ROW: 7. traditional wooden screw cheese press with small circular wooden mold, 8. whole bright golden cylindrical cheese wheel with smooth rind, 9. a large aged cheese wheel with a dark russet rind and a wedge cut out revealing deep golden interior. Each object completely separate and whole. STRICT transparent background.

### leys

Square transparent sprite sheet, exactly 9 separate objects on a regular 3 columns x 3 rows invisible grid. Original charming farming videogame assets, warm rich gouache and watercolor paintings with crisp brown outlines, bright sunlit highlights, rustic European farm. Slight overhead front view as in a cozy 2D RPG. Center each object within its own cell with 15 percent clear transparent margins around it, NO overlapping across cells. No words, no frames, no shadow. Top row left to right: one dense tuft of lush emerald pasture grass blades, one dense patch of three-leaved clover with pink and cream pompom flowers, one cluster of green alfalfa with violet flower spires. Middle row left to right: one dense cluster of bright meadow wildflowers with gold daisies red poppies and blue cornflowers, one dense tuft of tall golden rye stalks with golden seed heads, one patch of low cropped grass stubble over bare brown earth. Bottom row left to right: a tall rustic cylindrical wooden hay silo with a teal conical roof and golden straw spilling out the little door, a square timber compost bin full of dark earth with little green sprouts and pitchfork, a single golden bale of hay bound with twine. Transparent background throughout. Keep every icon complete.

### barn

Square TRANSPARENT game sprite sheet. Original hand painted fantasy farming videogame assets for a cozy 2D RPG. Beautiful saturated watercolor & gouache, dark brown ink outlines, fine sunlit highlights. PRECISE grid 2 columns 2 rows. No ground, shadows, labels, text or borders. Fully separate each sprite with transparent gutter. Each building faces directly toward viewer, slightly from above. TOP LEFT a wide derelict old wooden cow barn, broken hay loft and sagging mossy roof, boarded up, wildflowers and ivy. TOP RIGHT the SAME wide barn lovingly repaired, with large open dark doorway and huge red plank white-trimmed sliding barn doors slid fully open to each side, hay peeking out of the loft, peaked teal shingle roof, copper cow bell hanging on roof, daisies at foot. BOTTOM LEFT rustic little wooden signpost with oversized painted wooden brown cow head and small brass bell pointing to a barn. BOTTOM RIGHT golden straw bale with wooden manger full of fresh-cut green grass and hay. Warm, highly readable, charming and detailed. All four objects separate and complete. Each fills about 88% of its quadrant.

### dairy

A square 4 by 4 transparent sprite sheet for a beautiful cozy 2D farming RPG. EXACTLY SIXTEEN isolated painted animal sprites in a precise regular grid of four rows of four equal cells. High-detail watercolor and gouache with warm rich brown ink outlines, slightly chunky shapes, adorable faces, rustic sunlight. Side view facing RIGHT, slightly from above, the whole body and all four legs visible. Ample fully transparent padding between sprites, animals centered in their cells, occupy 83% of each cell, no shadows or base. ROW ONE a round cinnamon-brown and white piebald CALF wearing a tiny red bell collar. ROW TWO her adult form, a beautiful plump brown and white dairy COW with pink udder, butter-colored little horns and red bell collar. ROW THREE a little cream goat KID with cocoa ears and green ribbon. ROW FOUR her grown form, a lively cream and caramel nanny GOAT with curled horns, green collar, short tail, small udder. In EACH row the 4 columns are poses of that same individual in this order: 1 standing alert facing right, 2 striding right with foreleg extended, 3 grazing with head lowered to ground facing right, 4 resting tucked up lying down asleep eyes closed facing right. No text, no borders, no ground, no grid lines. True transparent background.

### cow

Create a new companion sheet for this game's dairy animal sprites. A perfectly square TRANSPARENT 2x2 grid of precisely FOUR poses of ONLY the adult brown cow from the SECOND row of the reference, big cinnamon patches, white blaze, red bell collar, little golden horns, rosy udder. Four separate full animals seen in side profile facing RIGHT, fantasy farming videogame illustration in the exact same painted warm gouache and brown ink style, slightly from above. IMPORTANT space them MUCH farther apart. Each animal about 72% of the width of its quadrant, centered in its own quadrant, at least 14% transparent border around every figure on all sides including generous horizontal gutters, no touching, no fragments. Top left standing alert, top right striding with one foreleg forward mid walk, bottom left head down grazing, bottom right lying curled up asleep. No ground, no words, no grid lines or borders, no shadows.

### barnfield

Make a second map in the exact same hand painted cozy fantasy RPG style and camera as this image. Maintain the aspect ratio landscape 16:10, entrance at BOTTOM CENTER and thin boundary fence lined up exactly with the outermost edges as in the original. This is a dairy paddock, NO BUILDINGS, NO PEOPLE, NO ANIMALS, no text or UI. Replace top fence with mossy low dry stone wall flanked by tall Lombardy poplars along top corners. A beautiful dark green dense hawthorn hedge with tiny red berries lines the right fence. On the far left edge add a tiny spring fountain with mossy stone trough and some white daisies. In the center the yellow-brown earthy clearing should be wider, trampled ochre straw and dusty ground extends along a curved path to bottom center. Beautiful lush emerald meadows with patches of soft white clover in the entire lower left quadrant, scattered tiny buttercups. Mostly clear open space like the reference, bright gentle summer morning sunshine, subtle speckled leaf shadows. Keep the center clear for adding a building and sprites later. Full bleed no frame.

### barnfrost

Paint the WINTER snow version of this same 2D RPG background. EXACTLY same layout, perspective, scale, fence and every object's placement, same aspect ratio landscape 16:10, no extra objects. Cold blue shadows and warm peach light, freshly fallen white snow on the ground, snow capped stone wall and fences. Bare poplars, snowy hawthorn hedge with berries on the right edge. A little patch of frosted green grass pokes through the snow at lower left instead of flowers. Keep the trampled golden straw clearing in center, light dusting of snow at the edges, a path and opening in fence to bottom center. No falling snow, no animals, no buildings, no UI, no writing.

### pasture

Paint an original full bleed landscape 16:10 2D JRPG farming game MAP, straight-down high angle orthographic view slightly seeing south facing sides of objects like a top down 2D fantasy farming game. No horizon, no sky. An entirely EMPTY, broad, sunlit meadow paddock in late spring with soft ochre green grass. Exquisite warm gouache and watercolor with crisp hand ink details like an illustrated storybook. The EMPTY lawn covers 85% image, space to place game sprites, open short grass throughout with flecks, small subtle patches of daisies and clover. Soft leaf shadows at outer edges. Borders strictly in the outermost 8%: weathered chestnut split rail fences with pink wild roses, tiny white daisies, a few soft overhanging leafy tree crowns in corners. A gap exactly at bottom center in fence for a walking entrance with a pale golden worn grass footpath leading straight up from bottom center to an empty softly worn oval of earth at center. Mossy stones at edges. No buildings, no structures except fences, no animals, no farm objects, no people, no UI or text. Bright clear saturated pastoral greens, inviting, lush.

### yard

Transparent game prop sprite sheet on a perfectly SQUARE canvas, a 2 by 2 invisible grid of FOUR separated sprites each isolated in a square quadrant with transparent margin, zero overlap. Beautiful classic JRPG farming village game art like a lovingly painted watercolor picture book. Warm gouache shaded volume, fine ink contours consistent thin dark umber outlines, clear crisp readable silhouettes, orthographic view facing the fronts looking down from slightly above. Upper LEFT: a derelict small rustic wooden chicken coop with dilapidated crooked tiled roof, patched weathered grey brown planks, door boarded shut, weeds. Upper RIGHT: the same coop fully restored, handsome red clapboard coop, honey wood detailing with white trim, little round window, teal tiled roof and a small carved golden chicken weathervane, dark open chicken hatch with short ramp toward viewer, daisies. Bottom LEFT: a short broken wood farm gate with two posts, drooping old boards covered in ivy and an old rusty bell. Bottom RIGHT: a newly fixed decorative open farm gate with two chestnut wooden posts, a polished brass bell and carved hen silhouette sign, daisies, open path in center. All four sprites separated, each with margins. No ground tiles or base, no external shadow, no animals, no text, no background.

### hens

A SQUARE transparent 4x4 sprite sheet of SIXTEEN individual separated hand painted sprites for an original cozy farming RPG. Strict 4 equally spaced columns by 4 equally spaced rows across entire square with invisible guide lines, transparent gutters. Every subject contained and centered in own square with 10 percent clear padding. Consistent three quarter view looking slightly down from above. Warm hand inked watercolor and gouache texture, fine dark umber outlines, crisp readable silhouettes, vibrant colors, charming small black bead eyes. ROW ONE: FOUR poses of the same small fluffy golden yellow baby chicken chick, side facing RIGHT, idle, walking, head down pecking ground, asleep curled up. ROW TWO: FOUR poses of the same plump adult russet red brown hen with a red comb and darker tail facing RIGHT, idle, walking, head down pecking, asleep with eyes closed nesting. ROW THREE: FOUR poses of the same plump cream white adult hen with a red comb and black tail facing RIGHT, idle, walking, head down pecking, asleep with eyes closed nesting. ROW FOUR: Four props: empty low wooden grain feeding trough, same trough full of gold corn grain, woven round straw nest empty, same straw nest with three beautiful pale brown eggs. All fully isolated cutouts in 4 by 4 grid. No frame, no ground shadows, no labels, no text, no extra objects.

### snow

Create the winter season version of this exact top down farming RPG map. Preserve perfectly the perspective, composition, every fence post, trees on edges, fence opening exactly at bottom center, path and empty flat central lawn. Turn the grass into pristine softly shaded powder snow with occasional tufts of winter grass. Ground remains very plain empty and walkable. Keep the central soft pale beige trampled path and earth patch visible. Snow resting on the top of all wooden railings, red berries in the bare bushes, soft blue shadows and sunny light. Match hand-painted gouache technique exactly. NO animals or people, no buildings, no words, no additional props. Landscape 16:10 map.

### breakfast

A transparent slightly portrait 3:4 game asset sprite sheet, exactly THREE columns by FOUR rows of 12 beautiful isolated finished breakfast food icons for a handcrafted classic fantasy village farming RPG. Even invisible square cells. Read left to right top to bottom. Consistent slightly elevated three-quarter front view, dimensional hand-painted gouache, vibrant local colors, luminous warm golden highlights, crisp thin dark umber ink outlines and intricate rustic crockery. Richly appetizing, lovingly made. Leave generous transparent padding all around each icon inside each cell. No words, no frames or grid, no table, no background, no steam, no cast shadows or detached garnish. Each dish centered on a compact round plate or bowl of its own and fully visible.
TOP ROW: 1. golden folded omelette filled with bright leafy spinach on a small sage green plate. 2. golden folded omelette filled with red smoked sausage slices and ham on a dark red edged plate. 3. very tall fluffy golden souffle omelette split open with a sunny soft buttery yellow center on a blue plate.
SECOND ROW: 4. A small rustic terracotta bowl of plump pale soybeans and bright root vegetable soup. 5. a black iron pot of thick brown beef stew with diced carrots and tender meat chunks. 6. a blue ceramic bowl of white creamy chicken stew with herbs.
THIRD ROW: 7. Individual plain sunny egg pudding with a golden blistered top in a fluted ivory ramekin. 8. A glass pedestal dessert cup of yellow custard topped with a fan of apple slices and grapes. 9. A golden caramel flan with amber syrup on a flower shaped turquoise saucer.
BOTTOM ROW: 10. A triangular golden puff pastry turnover showing sweet red fruit filling, white powdered sugar. 11. A crescent shaped savoury meat hand pie with braided crimped edge, shiny golden crust, one corner revealing diced meat. 12. Two little overlapping rolled cheese pastry pinwheels with golden cheese centers and tiny flecks of green herbs.
Maintain strict three by four grid, seamless transparent gutters, all 12 icons equally sized, each mouth-watering individual dish fully separated.

### walk-sheet

Create an original transparent 4x4 square walking animation sprite sheet. First reference provides exact poses ONLY. Second shows chibi style, alignment, size, detailed painted fantasy farming RPG style, dark lines. Replace her in ALL 16 poses with Hilda, a sturdy broad-shouldered friendly village butcher in her early forties with rosy freckled cheeks, lively grey-green eyes, copper auburn bangs and thick auburn plait tied behind her head, teal kerchief with one tiny yellow daisy tucked over an ear, cream blouse rolled at the elbows, a distinctive red-and-cream vertically striped butcher's apron with a tan leather belt over a teal skirt, brown boots. Same one character in each cell. Row 1 front, row 2 back, row 3 pure left profile, row 4 pure right profile. Each row columns 1 standing, 2 left foot forward opposite arm, 3 feet together passing, 4 right foot forward opposite arm. Keep complete figures centered in cells at 80% cell height with transparent gutters. No shadows, text, objects or grid lines.

### portrait

Create ONE square bust portrait of Hilda, a sturdy broad-shouldered friendly village butcher in her early forties with rosy freckled cheeks, lively grey-green eyes, copper auburn bangs and thick auburn plait tied behind her head, teal kerchief with one tiny yellow daisy tucked over an ear, cream blouse rolled at the elbows, a distinctive red-and-cream vertically striped butcher's apron with a tan leather belt over a teal skirt, brown boots. Reference is for STYLE and framing only, draw a mature woman about 42, with an infectious smile, laugh lines and a wide jaw. Looking toward viewer's right. Luminous detailed watercolor gouache storybook RPG illustration, rich dark outlines and expressive face. Face large in frame, top of hair fully inside canvas, shoulders and upper chest cropped at bottom. Isolated on transparent background. No text.

### room

Paint one full-bleed background map for an original 2D top-down fantasy farming JRPG, ratio 11:8 landscape. A cozy rustic village butcher and dairy provisions shop, warm glowing gouache storybook illustration, rich sepia outlines, teal shadows and vermilion highlights, golden sunlight streaming through paned side windows. Perfectly frontal orthographic RPG map, camera high looking steeply DOWN, straight horizontal walls and straight floorboards. Back wall ONLY TOP THIRD of canvas, lined with tidy teal painted wooden shelves displaying cheese wheels, ceramic milk jugs, ropes of sausages, smoked hams, copper pots, glowing glass lanterns, daisies, ledger, blue and white dishes, red and white striped valance. A tiny counter at top left with a brass scale and eggs. Center and bottom TWO THIRDS of canvas MUST be clear walkable honey colored wooden floor. Only tiny crates tucked against very edges. Beautiful small deep red woven rectangular rug at very bottom middle for entrance. Bottom edge cut open, no front wall. No people, no writing, no UI, no black margins. No isometric, no perspective, no vanishing point.

### facades

A very wide 2:1 transparent game building sprite sheet, TWO adjacent identical rural European fantasy butcher shops, each an isolated cutout in a separate square half. LEFT is summer, RIGHT identical in winter with snow heaped on roof and awning. Both straight head-on, horizontal baseline, no isometric, slightly elevated top down front RPG view. Quaint small square two storey stone and honey timbered village shop with steep asymmetrical teal tile roof, round attic window and chimney, ivory plaster, glowing latticed windows, a single deep vermilion red door exactly centered under a red and ivory striped fabric awning, a dangling sign with golden cleaver silhouette, barrels and daisy planters. Beautifully detailed hand painted warm watercolor gouache storybook fantasy 2D farming game sprites, sepia ink outlines, warm lighting, teal shadows. Both fully visible with generous transparent gutters. No ground, no shadows, no letters or text, no people.

### beans

Landscape 2:1 transparent sprite sheet. EXACTLY four columns and two rows with eight square cells. 2D farming RPG soybean crop growth stages isolated on transparent. Consistent camera slightly looking down from front, warm hand-painted watercolor gouache with dark crisp outlines, vibrant emerald, lime green and honey yellow. First row ordinary soybeans from left to right: tiny two-leaf sprout; young trifoliate leafy bush; round green bush with lilac flowers; full mature bush bearing many clear bright green edamame pea pods. Second row GIANT magic varieties same four stages from left to right with gold sparkle accents and warm golden edged green leaves, final stage a huge bright lime soybean pod full of beans resting on leaves. Each plant separately centered, ample transparent gutters, no soil, no ground, no shadows. NO text, no cell dividers, NO background.

### goods

A perfectly square TRANSPARENT 4x4 inventory sprite sheet, 16 separate icons of food in even square cells for a fantasy farming game. Isolated warm hand-painted detailed gouache sprites with dark brown outlines and vivid golden highlights, 3/4 view slightly from above. Each object centered in its own square cell at 74% size with generous transparent margins on all sides. Precise order. TOP ROW: beef steak; pork chop; roast chicken; lamb rack. SECOND ROW: a milk bottle; golden cream in a blue jug; butter pats; golden cheese wedge. THIRD ROW: three brown eggs in a nest; bacon strips; two linked sausages; whole smoked ham. BOTTOM ROW: open green bag of soybeans; open yellow bag of corn; open red sack of mixed beans and corn; skillet of bacon and fried eggs. No shadows, labels, text or grid lines. Transparent background.

### dish

A single isolated illustration for a fantasy farming role playing game on fully transparent background, perfect square, close-up of a shallow rustic teal glazed earthenware bowl full of plump bright green shelled soybeans tossed with melted golden butter, a small ridged pat of butter stamped with a daisy melting on top, a few white daisy flowers tucked at front left, a small folded red and white striped gingham napkin under the bowl. Vivid warm gouache detailed fantasy game inventory icon, crisp dark reddish brown ink outlines, inviting hand-painted ceramic details and golden edge light. Slight top down 3/4 angle, fill 85% of canvas, whole object within image, no shadow, transparent background. No words or border.
