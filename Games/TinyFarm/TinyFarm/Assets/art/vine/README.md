# Fruit of the Vine · C4 artwork

Five original PNGs made with the built-in image generator. The [atlas](../../../TinyFarmVillageArt.cs)
pins the source hashes, applies the sprite alpha thresholds and maps the
painted silhouettes to world units. The [orchard presenter](../../../TinyFarmVinePresenter.cs)
uses the same sprites for the walkable orchard and the fruit book.
The book borrows the C2 bench and the Glass Gardens pineapple and pot.

| File | Contents |
| --- | --- |
| [orchard.png](orchard.png) | 1536 × 1024 orchard clearing with a farm gate, 18 × 12 scene |
| [trees.png](trees.png) | 1254 × 1254 grape, apple and pear rows, young, bloom or fruit set, ripe |
| [regrowth.png](regrowth.png) | 2172 × 724 mature vine, apple tree and pear tree after picking |
| [fruit.png](fruit.png) | 1254 × 1254 fresh fruit, four bottles, vinegar jar and press |
| [juice.png](juice.png) | 1536 × 1024 four juices, Orchard Slaw and the farm gate |

## Generation prompts

### Orchard

Original gorgeous cozy farming RPG background painting. Landscape 3:2 image. Orthographic high three-quarter top down game map of a secluded sunny hillside orchard clearing. Almost the entire lower TWO THIRDS is EMPTY OPEN UNINTERRUPTED flat meadow floor of soft grassy green small blades, dappled leaf shadows, a few subtle wildflowers, scattered tiny buttercups on the edges. NO trees or structures in that open part, room for gameplay sprites. A narrow horizontal aged wooden rail fence along the upper third with exactly one OPEN gate at its middle, leading out of the meadow, a rustic path beyond the gate winding up to a distant sunlit pastoral village, blue hills and a white windmill high in the background. Border of overhanging dark leaves and bushes along extreme left and right edges only. Honey golden light, teal shadows, elegant fantasy Japanese role-playing game hand-painted gouache background, extremely fine whimsical detail. No characters, UI, text, borders, grids or lettering.

### Growth stages

A SQUARE transparent fantasy farming game sprite sheet in a strict THREE BY THREE equal cell grid with NINE separate isolated plant sprites. ALL objects fully visible with clear empty separating gutters, no labels. Top row is GRAPE VINES on short wooden trellises: left a young grapevine with just three leaves climbing a bare wooden support, middle lush grapevine with green immature fruit on a trellis, right gorgeous full lush green vine laden with many conspicuous PURPLE grape bunches hanging on a trellis. Second row APPLE TREES: left a tiny young apple sapling with sparse green leaves secured by a stake, middle a mature rounded apple tree absolutely full of white pink blossoms, right full green apple tree covered with big bright RED APPLES. Bottom row PEAR TREES: left a tiny pear sapling with a forked stem and a few leaves, middle a mature pear tree covered in cream blossoms with pale green leaves, right full mature green pear tree with lots of big golden YELLOW PEARS. All from the same slightly high three-quarter angle, leafy shapes, thick trunks. Transparent background, no soil or grass. Rich painterly gouache fantasy game sprites, storybook anime fruit trees, warm brown edges, richly layered emerald leaves gold highlights and teal shadows. Clear distinctive silhouettes visible small. Absolutely no text.

### Regrowth

Based on the right column of [trees.png](trees.png). The renderer keys out the light backing between the leaves.

Create a new transparent sprite strip of the THREE plants from the rightmost column of this reference AFTER harvest. Arrange these THREE sprites in ONE horizontal row. Wide 3:1 landscape. Left is a mature grapevine with twisting brown stem and bright green leaves on rope-bound brown wooden trellis, center is the rounded apple tree with dark round green leaves on a thick forked trunk, right is the taller pear tree with light yellow green leaves and strong slanted trunk. Purely leafy plants with NO fruit or flowers at all, no grapes, no apples, no pears. Same leafy silhouettes, rich gouache painterly texture and warm light as reference. Space the sprites clearly apart with transparent gutters, never touching each other or edges. Isolated sprites with no ground or lettering.

### Fruit and bottles

A square transparent sprite sheet of NINE isolated farming game icons in exactly THREE columns and THREE rows of equal square cells, clear margins. Lovely hand-painted fantasy anime gouache, warm sepia outlines, jewel colours, exaggerated highlights, artisan quality, clearly readable small. Top row three individual fruit icons: left a bunch of plump purple grapes with leaf, center bright ruby red APPLE with green leaf, right ripe golden PEAR with leaf. Middle row THREE ornate corked crystal bottles: left dark burgundy grape wine bottle with a little purple grape bunch, center round amber cider bottle with tiny red apple and green bow, right light yellow pear wine bottle with pear and yellow ribbon. Bottom row: left ornate bright gold PINEAPPLE WINE bottle with green pineapple crown motif and pineapple charm, center a rustic red brown stoneware VINEGAR JUG with a red cloth lid, right a complete large wooden cider PRESS with vertical screw, oak slat barrel, two timber uprights and juice dripping out into a cup. High quality charming detailed miniatures. One whole distinct object per cell. No lettering, no labels, backgrounds, people or grid lines.

### Juices, slaw and gate

Create a beautiful hand-painted fantasy farming JRPG transparent game inventory sprite sheet with SIX isolated objects, STRICT THREE columns by TWO rows. Landscape 3:2 format. Leave generous transparent margins between objects. TOP ROW left to right: small magical purple grape juice jug in glass with cork, small yellow apple juice jug in glass with a red apple emblem and red ribbon, small light green pear juice jug with green ribbon. BOTTOM ROW left to right: small bright yellow pineapple juice jug with pineapple leaves, a lovely blue and white bowl heaped with fresh apple slaw of sliced red apple on shredded white cabbage and green herbs, and a rustic wooden garden gate in a flowering low wooden arch covered in grape vines and purple grape bunches for an orchard entrance game portal. Facing viewer from slightly above, same scale. Cute stylized gouache anime game graphics luminous gem colors with warm honey highlights, fine brown ink contours, exquisite detail. No people, no writing, no letters, no labels, no scenery or backdrops, NO grid lines.
