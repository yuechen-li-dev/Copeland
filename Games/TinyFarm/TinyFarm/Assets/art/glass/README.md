# The Glass Gardens · E7 art

Original TinyFarm artwork created with the built-in image generator.
[Village atlas](../../../TinyFarmVillageArt.cs) verifies the four shipped PNG hashes
and maps the sprites. [Bench renderer](../../../TinyFarmGlassPresenter.cs) layers the
selected growth poses on the same background as the curing and confectionery pages.
The farm renderer uses the exterior at the east end of the fence.

| File | Pixels | Role |
| --- | --- | --- |
| [canopy.png](canopy.png) | 1672 × 941 | Glasshouse interior and bare workbench |
| [house.png](house.png) | 1536 × 1024 | Transparent exterior and glazier's plan |
| [botany.png](botany.png) | 1448 × 1086 | Cacao, vanilla and pineapple rows, four stages per row |
| [sweets.png](sweets.png) | 1254 × 1254 | Fresh harvests, cured ingredients, finished confections |

The original plant sheet had a milky translucent background. A second imagegen
pass supplied clean transparency. Only the final sheet ships. The bottom row of
the sweets sheet uses individual bounds so the plates stay separate.

## Generation prompts

### canopy.png

Original environmental illustration for a lush cozy fantasy farming JRPG. Wide landscape 16:9 full bleed. View from INSIDE a Victorian botanical greenhouse at sunrise straight toward the far glass wall. Central hero is a single EMPTY honey-oak potting bench across the entire width in the foreground, flat horizontal bare wooden planks, seen from slightly above. Bench surface takes up the lowest quarter of the image. NO items, plants or pots on the table, totally clear space to add game objects later. Behind it, a verdigris wrought-iron glasshouse, arching beams, leafy ferns, hanging planters tucked at the far outer edges, a winding path into the distance. Pale teal-blue softly lit panes behind the middle area, hazy forested hills beyond, little dew drops, pale golden shafts of morning sun from upper left. Subtle atmospheric depth, softly muted midground contrast to leave foreground legible. Painterly gouache, delicate detail, premium illustrated Japanese storybook game background, warm glowing highlights and cool leaf shadows. No people, interface, typography or border.

### botany.png · initial generation

Original gorgeous hand-painted game art. Landscape 4:3 PNG TRANSPARENT BACKGROUND sprite atlas, EXACTLY 12 isolated paintings in a STRICT 4 columns × 3 rows grid with even equal square cells. Leave generous transparent padding within each cell. Three botanical growth sequences. Each picture shows ONE SMALL TROPICAL PLANT in a round burnt terracotta flower pot, visible soil, decorative turquoise stripe around pot rim. Front view slightly from above, every pot bottom at same baseline within row. From left to right:
TOP ROW four cacao plants: 1 tiny sapling with 3 copper leaves, 2 vigorous rounded tree with broad shiny green leaves, 3 same miniature tree with tiny ivory blossoms and little green ridged pods on trunk, 4 same tree loaded with conspicuous LARGE scarlet and golden elongated ribbed cacao pods growing on trunk.
MIDDLE ROW four vanilla vines: 1 short glossy green cutting, 2 climbing a bamboo hoop, 3 lush vine on hoop blooming in several large creamy yellow orchid flowers, 4 vine on hoop with many long hanging lime green bean pods, no flowers.
BOTTOM ROW four pineapples: 1 small green spiky crown, 2 bushy rosette of blue green sword-like leaves, 3 tall pink conical flower in rosette center, 4 large golden ripe pineapple fruit with a green crown in center of leaves.
Chunky readable silhouettes. Polished cozy storybook JRPG watercolor gouache, dark warm ink contours, bright morning sun from top left. No text, letters, ground, shadows, extra props or panels. Each of the twelve potted plants fits completely inside its own square.

### botany.png · transparency edit

Edit this game sprite atlas. Remove the entire milky white background including white between leaves and inside vanilla hoops. Give it clean full alpha transparency. Preserve the twelve distinct original plants, their colours and the same fixed 4x3 cell layout. All pots, leaves, flowers, branches, fruits and hoops stay solid and opaque. Only the objects. No ground shadow or glow. Each object separately isolated with truly transparent pixels everywhere around it. Transparent PNG, 4:3 ratio.

### sweets.png

Square transparent PNG sprite sheet of exactly NINE different illustrated food game icons, each isolated in its own equally sized cell in a precise 3 columns by 3 rows grid with generous transparent margins. Delicious, richly saturated hand-painted watercolor gouache and crisp umber ink linework for a polished cozy farming JRPG, front view slightly from above, golden highlights from upper left. No text, no markers, no background, no cast shadows, no frames. Top row raw harvests: left two red-and-yellow elongated ribbed CACAO PODS with one split open to show white pulp. Center bundle of long GREEN vanilla pods tied with yellow ribbon and ivory vanilla flower. Right one golden PINEAPPLE with fresh crown. Middle row cured ingredients: left little bowl full of deep brown cacao beans. Center bundle of long wrinkled black cured vanilla sticks bound with red ribbon. Right stack of translucent amber dried pineapple rings. Bottom row confections: left a scored dark chocolate bar partially wrapped in teal paper and gold foil. Center cluster of three round chocolate truffles drizzled in white chocolate on a dainty china saucer with a vanilla flower. Right three pineapple rings half dipped in glossy chocolate arranged beautifully on a white china plate with mint and flower. Make all nine distinct, readable and contained in their own cells.

### house.png

Single transparent background PNG game environment sprite for a cozy illustrated farming JRPG, landscape 3:2 composition. One compact ornate Victorian greenhouse building viewed from the FRONT slightly from above, top down RPG perspective, isolated with transparent margin around entire silhouette. Jewel-like sea green iron frames, glass roof with a raised lantern dome, glowing honey yellow light through aqua glass panes with big leafy tropical plants just visible inside, red brick half walls, arched wooden front double doors in center, warm brass door hardware, little weather vane, a couple of terracotta pots on either side of doorway. Hand painted gouache and warm dark brown ink contours, chunky readable shapes at miniature scale, golden sunlight from upper left. No ground plane, no cast shadows, no surrounding landscape, no lettering or people. Entire building fully visible.
