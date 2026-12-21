# TinyFarm through the year

The [season study](../../../../season-study.png) sets the color keys for one view of the garden. The playable farm keeps its original footprint. Strong seasonal color lives on the ground and at the edges of the scene so that sprouts, tools, harvests and character silhouettes read against it.

## Rendering

- [SeasonalMeadow](../../Shaders/SeasonalMeadow.v.ts) samples the original painted ground. It estimates the path mask from the difference between green and red and reuses the paint values for depth and texture. The material's four tint channels select spring, summer, autumn and winter in order. If the terrain bake changes, check that paths still read as earth.
- [Atmosphere](../../Shaders/Atmosphere.v.ts) uses the UV range of a white quad to select a soft light or shadow, vignette, sunbeam, rain streak, drifting shade or petal. The order matches `Brush` in [TinyFarmAtmosphere.cs](../../../TinyFarmAtmosphere.cs). Shadows sit below the sprites. Weather and lighting draw before the HUD.
- The farm clock sets daylight and the fixed simulation tick moves particles. Sleep changes the seasonal artwork at farm dawn. A wet winter day shows heavier snow and waters beds as usual.
- [TinyFarmSliceArt.cs](../../../TinyFarmSliceArt.cs) pins the imported PNGs. Canopies and tufts use row-major season order. [TinyFarmWoodland.cs](../../../TinyFarmWoodland.cs) uses individual UV bounds for the bridge, mine, stones and quartz.

## Review

Run the [native lighting tour](../../../../Playtests/lighting-native.json) from the repository root. It uses the bed and clock to reach each season, toggles the HUD for a snowy forecast, then crosses the bridge and enters Old Burrow. Compare the path, fence, house entrance, bed edges and character silhouettes across the captures.

```powershell
.\Play-TinyFarm.cmd --playtest-script Games/TinyFarm/Playtests/lighting-native.json --output artifacts/local/tinyfarm-light --save-root artifacts/local/tinyfarm-light/saves
```

## Built-in ImageGen prompts

The four transparent game sheets and the opaque concept board are the generated PNGs. The winter house was an edit of the [original farmhouse](../../m25/farmhouse-three-quarter.png). The other images were generated from text.

### [season-study.png](../../../../season-study.png)

> Original concept art for TinyFarm, a sumptuous cozy farming RPG. A square 2x2 visual development board showing four beautiful in-game environment color keys, no labels. Same orthographic top down three-quarter hand-painted game view four times: little cream stucco cottage with red tiled roof left, a short split rail fence and stone spring in middle, two little square garden beds, little farmer in straw hat, path and large oak on right. No game UI. Bold clustering and detailed edges like exquisite hand painted gouache book illustration, touches of glowing fantasy. Top left SPRING, vivid fresh mint and pear meadow, speckles of little pink white flowers, blush cherry blossom canopy, soft dappled cloud shadows and drifting petals. Top right SUMMER deep jade grass, powerful golden sunlight, rich emerald trees, blue wildflowers, pollen. Bottom left AUTUMN at sunset, honey ochre ground, rich crimson and copper foliage, pools of amber lamplight, plum shadows. Bottom right WINTER blue hour, packed snow drifts against cool red cottage roof and fences, indigo shadows in snow, laden boughs, softly falling flakes, warm amber windows and light spills. No text, no borders, high fidelity fantasy game production art.

### [canopies.png](canopies.png)

> Create an actual production transparent sprite atlas PNG, square, exactly 2 columns by 2 rows of FOUR separate full deciduous oak tree sprites. For a beautiful hand painted cozy fantasy farming JRPG, orthographic slightly top down front view. Same recognizable tree over four seasons. Stout twisted brown trunk, exposed spreading roots, broad asymmetrical billowy rounded clusters of leaves, broken edges dotted with small leaves, dappled sunshine from upper left, pronounced deep cool shadows, luscious gouache brush strokes and individual leaf clusters. Rich warm highlights. Top left pink blooming cherry blossom tree with some fresh mint green tips. Top right dense green emerald oak with sunny chartreuse tips. Bottom left brilliant red and orange maple tree with golden sunlit tips. Bottom right bare dark twisting branches with thick billowing heaps of cool blue white fresh snow on the boughs, magical icy detailing. Each tree is exactly the same height and same size, fits completely in its own square quadrant, centered in that quadrant with trunk base at bottom center of cell. Each tree has at least 5% padding to quadrant edges, strong clean opaque silhouettes. Four separate isolated transparent background cutouts. NO ground, NO shadow underneath, NO scenery, no text, no grid lines or frame.

### [tufts.png](tufts.png)

> Professional game asset sprite sheet. 2 columns by 2 rows, square canvas with a real transparent background. Exactly FOUR separate small low landscape props. Each isolated sprite fits in its quadrant with very generous transparent gutters. Four varied tufts of ground cover for a gorgeous cozy farming JRPG, looking slightly down at them from above. Painterly gouache and delicate details, strong forms, cool dark shadows in leaves, warm golden light from upper left. Each tuft spreads horizontally, about 2.4 times wider than high, with a very irregular silhouette, tapers at ends. Top left: patch of little pink and white daisies, a few yellow buttercups, narrow fresh spring grass and tiny fern leaves. Top right: little vivid cobalt blue and blue violet wildflowers and small golden yellow flowers among rich jade green tufts of grass and little leaves. Bottom left: low tuft of tall golden autumn grasses and red maple leaves, a few tiny russet mushrooms and red berries. Bottom right: a lumpy mound of fluffy pure white snow over a little cluster of bluish rocks and small twigs with bright red berries. No soil bases, no cutaway, no sunlight halo, no ground shadows or backdrops. No lettering. No borders. Clean cutouts.

### [cottage.png](cottage.png)

> Winter variant of this exact game sprite. Preserve the existing transparent canvas, same aspect ratio, exact same scale, edges, alignment, viewpoint and silhouette, identical position of chimney and door, same red tiled roof and painted style. Snow has settled in thick piles and patches over most of the roof, a few delicate short icicles hang from the eaves. Pale ivory sunlit snow with powder blue shadows, some red tiles show through. Dust the awning and chimney cap with snow. In place of the daisies on the windowsills and by the door, snow-dusted evergreen leaves and little red winter berries. Both windows glow warmly with amber indoor light. Keep bare stone steps. No other changes. No smoke, no backdrop, no ground plane, no ground shadow, no falling snow, no lettering, isolated cutout of the same cottage.

### [woodland.png](woodland.png)

> Square transparent production game sprite atlas, 2 columns 2 rows. Four individual isolated props; all quadrants separated by generous transparent margins, no background, no lettering. Beautiful hand-painted high detail fantasy farming adventure JRPG tileset. Slightly top-down straight-on front view like a Zelda style overhead map, warm highlights, cool shadows, richly textured gouache brush work. Top left: a short wooden footbridge spanning from LEFT to RIGHT, horizontal rectangular deck made of chestnut planks, viewed from high above so you can see entire floor, with low wooden railings with rope on top and bottom edges, paths open at left and right ends. No water or banks. Top right: a little fantasy mine entrance, centered dark round cave doorway in a mound of grey mossy boulders framed with rustic wooden beams, two glowing golden lanterns by the door. Bottom left: simple horizontal row of grouped chunky dark blue grey boulders with some moss on top, for a cave wall border tile, height half of width. Bottom right: brilliant luminous turquoise quartz crystal cluster on small dark stone base, magical, sharply faceted. All pieces consistent, crisp silhouettes, tightly painted, not glowing outside silhouettes, ample empty transparent gutters. Entirely contained in each quadrant. No isometric tilt, no horizon, no backdrop, no text, no grid lines.
