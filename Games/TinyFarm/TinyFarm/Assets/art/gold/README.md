# Fields of Gold · E5

Five original PNG atlases made with the built-in ImageGen tool. The
[art loader](../../../TinyFarmSliceArt.cs) pins their hashes. The
[renderer](../../../TinyFarmCalendarPresenter.cs) uses the field art for the
packet strip, Almanac, growing beds and giant previews.

| File | Contents |
| --- | --- |
| [staples.png](staples.png) | Maize, squash, beans and chili. Rows 8–11. |
| [press.png](press.png) | Sweet potato, peanut, sunflower and bell pepper. Rows 12–15. |
| [prize-staples.png](prize-staples.png) | Giant varieties of rows 8–11. |
| [prize-press.png](prize-press.png) | Giant varieties of rows 12–15. |
| [larder.png](larder.png) | Cornmeal, peanut butter, oil, relish, beans, sauce, jam, Harvest Bowl and peppers in oil. |

The crop sheets use a 4 × 4 grid. Growth runs left to right from the first
shoot to harvest. The 3 × 3 larder sheet follows [the processing list](../../../../TinyFarm.Core/TinyFarmProcessing.cs)
in row order. All five textures are 1254 × 1254 with alpha. The regular grid importer
rounds shared edges to integer coordinates and trims empty space.

## Generation prompts

### staples.png

Original fantasy farm RPG sprite atlas, hand painted jewel toned gouache with rich dark outline contours, emerald shaded leaves, dappled golden highlights, plump rounded shapes, very legible at tiny size. SQUARE transparent PNG. Exactly SIXTEEN fully isolated plant sprites, on a precise regular FOUR column by FOUR row invisible square grid, centers x and y 12.5%,37.5%,62.5%,87.5%. No connecting vines. Each plant fits fully inside one square cell with plenty of clear transparent margin on all sides. No ground, no cast shadows, no pots, no numbers or text or framing. Slightly overhead front view. Each row is one crop in FOUR successive distinct stages. Column 1 small two leaf sprout, column 2 young leafy plant, column 3 flowering with immature green fruit, column 4 harvest ready laden with ripe produce.  ROW 1: MAIZE with tall upright ribbon leaves, tassel, plump bright yellow kernel corn ear peeling out of green husk. ROW 2: SQUASH with round leaves and yellow blossom and ribbed orange ripe winter squash. ROW 3: climbing BEANS with pink flowers curling up small wooden stake and long hanging emerald green bean pods. ROW 4: hot CHILI with white flowers then long curved vivid red chili pepper against dark green leaves.

### press.png

Original fantasy farm RPG sprite atlas, hand painted jewel toned gouache with rich dark outline contours, emerald shaded leaves, dappled golden highlights, plump rounded shapes, very legible at tiny size. SQUARE transparent PNG. Exactly SIXTEEN fully isolated plant sprites, on a precise regular FOUR column by FOUR row invisible square grid, centers x and y 12.5%,37.5%,62.5%,87.5%. No connecting vines. Each plant fits fully inside one square cell with plenty of clear transparent margin on all sides. No ground, no cast shadows, no pots, no numbers or text or framing. Slightly overhead front view. Each row is one crop in FOUR successive distinct stages. Column 1 small two leaf sprout, column 2 young leafy plant, column 3 flowering with immature green fruit, column 4 harvest ready laden with ripe produce.  ROW 1: SWEET POTATO. Heart shaped vine leaves, purple flowers, plump elongated pink-purple sweet potato tuber with yellow tip beneath the foliage when ripe. ROW 2: PEANUT, oval paired leaves yellow flowers, golden tan peanut shells dangling from roots in final frame. ROW 3: SUNFLOWER, broad leaves and round green bud opening to huge bright golden yellow sunflower with large dark seed center in final frame. ROW 4: GREEN BELL PEPPER, white flowers and big glossy blocky green sweet pepper with pale highlights amid leaves.

### prize-staples.png

Original fantasy farm RPG sprite atlas, hand painted jewel toned gouache with rich dark outline contours, emerald shaded leaves, dappled golden highlights, plump rounded shapes, very legible at tiny size. SQUARE transparent PNG. Exactly SIXTEEN fully isolated plant sprites, on a precise regular FOUR column by FOUR row invisible square grid, centers x and y 12.5%,37.5%,62.5%,87.5%. No connecting vines. Each plant fits fully inside one square cell with plenty of clear transparent margin on all sides. No ground, no cast shadows, no pots, no numbers or text or framing. Slightly overhead front view. Each row is one crop in FOUR successive distinct stages. Column 1 small two leaf sprout, column 2 young leafy plant, column 3 flowering with immature green fruit, column 4 harvest ready laden with ripe produce. Giant prize varieties: a single enormous ripe fruit per plant, filling last cell, crowned in foliage with a few tiny golden sparkles. Thick vigorous earlier stages, shiny golden seed sprouts. ROW 1: MAIZE with tall upright ribbon leaves, tassel, plump bright yellow kernel corn ear peeling out of green husk. ROW 2: SQUASH with round leaves and yellow blossom and ribbed orange ripe winter squash. ROW 3: climbing BEANS with pink flowers curling up small wooden stake and long hanging emerald green bean pods. ROW 4: hot CHILI with white flowers then long curved vivid red chili pepper against dark green leaves.

### prize-press.png

Original fantasy farm RPG sprite atlas, hand painted jewel toned gouache with rich dark outline contours, emerald shaded leaves, dappled golden highlights, plump rounded shapes, very legible at tiny size. SQUARE transparent PNG. Exactly SIXTEEN fully isolated plant sprites, on a precise regular FOUR column by FOUR row invisible square grid, centers x and y 12.5%,37.5%,62.5%,87.5%. No connecting vines. Each plant fits fully inside one square cell with plenty of clear transparent margin on all sides. No ground, no cast shadows, no pots, no numbers or text or framing. Slightly overhead front view. Each row is one crop in FOUR successive distinct stages. Column 1 small two leaf sprout, column 2 young leafy plant, column 3 flowering with immature green fruit, column 4 harvest ready laden with ripe produce. Giant prize varieties: a single enormous ripe fruit per plant, filling last cell, crowned in foliage with a few tiny golden sparkles. Thick vigorous earlier stages, shiny golden seed sprouts. ROW 1: SWEET POTATO. Heart shaped vine leaves, purple flowers, plump elongated pink-purple sweet potato tuber with yellow tip beneath the foliage when ripe. ROW 2: PEANUT, oval paired leaves yellow flowers, golden tan peanut shells dangling from roots in final frame. ROW 3: SUNFLOWER, broad leaves and round green bud opening to huge bright golden yellow sunflower with large dark seed center in final frame. ROW 4: GREEN BELL PEPPER, white flowers and big glossy blocky green sweet pepper with pale highlights amid leaves.

### larder.png

Original cozy fantasy farming RPG sprite sheet. Transparent square PNG. Exactly nine separate hand illustrated inventory icons. A precise THREE by THREE regular grid, all crisply isolated on clear background, NO ground, text, letters or borders. Full silhouettes with generous clear margin on all sides, centered at x and y 16.67%,50%,83.33%. Front three quarter view. Rustic richly shaded painterly gouache, warm golden light, emerald shadows, jewel colors. TOP LEFT an open linen sack overflowing with golden cornmeal and a fresh ear of yellow maize. TOP MIDDLE a peanut butter jar with a spoon and peanuts. TOP RIGHT a glass bottle of golden sunflower oil with a yellow sunflower bloom beside. MIDDLE LEFT a glass jar of orange squash chutney with a cut wedge of winter squash beside it. CENTER a preserving jar of upright fresh pickled green beans. MIDDLE RIGHT a bottle of scarlet hot sauce with a chili pepper. BOTTOM LEFT a pretty jam jar of purple sweet potato conserve with a slice of sweet potato. BOTTOM MIDDLE a rustic blue bowl of yellow cornmeal porridge with braised green bean pods and golden cubes of squash. BOTTOM RIGHT a glass jar of green bell pepper strips in golden oil with a green pepper beside. Cloth covers, twine and wax seals for preserves. No printed labels.
