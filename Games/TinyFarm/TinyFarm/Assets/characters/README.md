# Willowmere character art

The three V2 residents use the same atlas convention as the [original cast](../../../../../docs/research/tinyfarm-cast-art-pass.md).
Each resident has one RGBA walking sheet and one portrait made with built-in ImageGen.
The walk rows face down, up, left and right. The first column is the standing pose.
The native renderer crops the four columns during movement. The portrait appears in the
character panel and during passing greetings.

The walk references, in order, were the [pose template](../../../../../docs/research/assets/tinyfarm-characters/blank-walk-template-v2.png)
and [Elias's sheet](elias-v1/walk-sheet.png). Each portrait used the resident's own new walk
sheet followed by [Elias's portrait](elias-v1/portrait.png). The game checks the final art in
[art-slots.json](../art/art-slots.json) and [TinyFarmCharacterPortraits.cs](../../TinyFarmCharacterPortraits.cs).

## The last ferry

[Six memory illustrations](memories-v3.png) share one 1536 by 1024 atlas made
with built-in ImageGen. The native portrait layer samples a square per event.
Mara, Elias and Sela are in the top row. Ada, Bram and Nell are below them.
The sheet is pinned alongside the portraits. The game insets the tile edges
to avoid sampling the neighbouring painting.

> Create ONE 3:2 landscape game texture atlas containing six square storybook illustration tiles, EXACTLY THREE COLUMNS and TWO ROWS of equal size, full bleed edge to edge with no margins gutters or borders. Each square is its own independent, beautifully composed detailed warm painterly gouache still life for a cozy fantasy farming RPG. Think rich oil and watercolor, golden dappled rim light, deep petrol shadows, forest greens, honey amber and vivid accents. Objects large and clear at thumbnail size, keep central subject in middle 70% of each square with scenery painted to the edges. No characters, lettering, words, logos or labels. 
> TOP LEFT a chipped white porcelain teacup with blue floral pattern full of dirt, one tiny cutting with a single vivid pink rose growing out of it on a sunlit garden bench, petals scattered. TOP CENTER an old open linen-bound river journal with a beautiful hand-painted map of a winding blue river, a feather quill, ink pot and compass, on the deck beside a misty river. TOP RIGHT an open small ornate wooden seed box with brass hinges, paper seed packets and golden seeds, nasturtiums and a green striped canvas awning above an outdoor market.
> BOTTOM LEFT close view of a great wooden watermill wheel splashing clear water, a single distinctive weathered BLUE painted wooden paddle on the wheel, warm sunset. BOTTOM CENTER a rustic ceramic bowl of golden vegetable soup steaming next to a round brown loaf in golden firelight, a row of other bowls behind on a long wooden tavern table. BOTTOM RIGHT a big beautiful antique bronze bell with braided rope framed by the arch of a chapel belfry overlooking an atmospheric foggy blue river at dawn with a small wooden ferry in the distance. A cohesive set of six distinct little paintings. Fill every pixel, exact grid.

## Ada

[Walk sheet](ada-v2/walk-sheet.png)

> Create an original transparent 4x4 square walking animation sprite sheet. First image provides poses ONLY. Second shows exact chibi art style, frame alignment, costume detail, sizes. Replace the scholar in ALL 16 poses with Ada, the young adult millwright. Brown skin, thick black curls bound back with a saffron yellow headscarf knotted at back, amber eyes, rolled ivory sleeves, dark teal blue overalls with leather tool belt and short walnut boots. Same one character every cell. Carefully hand painted fantasy farming RPG style, warm rich colors, distinct dark outlines. Match all 16 poses and positions. In row 1 all face viewer, row 2 all backs to viewer, row 3 all pure left profile, row 4 all pure right profile. In EACH row column 1 standing neutral, 2 left leg forward in long stride with opposite arm, 3 feet close together passing, 4 right leg forward with opposite arm. Keep complete figures centered, at 80% of cell height with transparent gutters in all directions including around hair and feet. No shadows, no extra objects, no text or grid lines. Transparent background.

[Portrait](ada-v2/portrait.png)

> Make ONE beautifully illustrated square bust portrait on transparent background of the ONE character in the FIRST reference, a walk sprite sheet. Ada, the young adult millwright. Brown skin, thick black curls bound back with a saffron yellow headscarf knotted at back, amber eyes, rolled ivory sleeves, dark teal blue overalls with leather tool belt and short walnut boots. Show them looking to our right, intelligent and friendly, a little smile. Use SECOND reference for art style, rendering, age-appropriate adult proportions, and framing ONLY. Hand-painted detailed warm gouache fantasy storybook RPG, high definition expressive face. From chest up, face fills most of the image, hair fully inside canvas, shoulders cropped by bottom. Transparent isolated character. No text, no frame, no background. No full-body figure or sprite grid.

## Bram

[Walk sheet](bram-v2/walk-sheet.png)

> Create an original transparent 4x4 square walking animation sprite sheet. First image provides poses ONLY. Second shows exact chibi art style, frame alignment, costume detail, sizes. Replace the scholar in ALL 16 poses with Bram, a cheerful broad middle-aged tavern cook, ruddy pale skin, short red hair, big ginger beard, dark forest green shirt with rolled sleeves, warm ivory full bib apron and wide brown belt, dark trousers, sturdy brown boots. Same one character every cell. Carefully hand painted fantasy farming RPG style, warm rich colors, distinct dark outlines. Match all 16 poses and positions. In row 1 all face viewer, row 2 all backs to viewer, row 3 all pure left profile, row 4 all pure right profile. In EACH row column 1 standing neutral, 2 left leg forward in long stride with opposite arm, 3 feet close together passing, 4 right leg forward with opposite arm. Keep complete figures centered, at 80% of cell height with transparent gutters in all directions including around hair and feet. No shadows, no extra objects, no text or grid lines. Transparent background.

[Portrait](bram-v2/portrait.png)

> Make ONE beautifully illustrated square bust portrait on transparent background of the ONE character in the FIRST reference, a walk sprite sheet. Bram, a cheerful broad middle-aged tavern cook, ruddy pale skin, short red hair, big ginger beard, dark forest green shirt with rolled sleeves, warm ivory full bib apron and wide brown belt, dark trousers, sturdy brown boots. Show them looking to our right, intelligent and friendly, a little smile. Use SECOND reference for art style, rendering, age-appropriate adult proportions, and framing ONLY. Hand-painted detailed warm gouache fantasy storybook RPG, high definition expressive face. From chest up, face fills most of the image, hair fully inside canvas, shoulders cropped by bottom. Transparent isolated character. No text, no frame, no background. No full-body figure or sprite grid.

## Nell

[Walk sheet](nell-v2/walk-sheet.png)

> Create an original transparent 4x4 square walking animation sprite sheet. First image provides poses ONLY. Second shows exact chibi art style, frame alignment, costume detail, sizes. Replace the scholar in ALL 16 poses with Nell, an elderly smiling woman who keeps the chapel bells. Deep warm brown skin, little round brass spectacles, silver white hair in a neat high bun, indigo long sleeved dress under a short lavender cape fastened with a little golden bell brooch. Brown ankle boots. Same one character every cell. Carefully hand painted fantasy farming RPG style, warm rich colors, distinct dark outlines. Match all 16 poses and positions. In row 1 all face viewer, row 2 all backs to viewer, row 3 all pure left profile, row 4 all pure right profile. In EACH row column 1 standing neutral, 2 left leg forward in long stride with opposite arm, 3 feet close together passing, 4 right leg forward with opposite arm. Keep complete figures centered, at 80% of cell height with transparent gutters in all directions including around hair and feet. No shadows, no extra objects, no text or grid lines. Transparent background.

[Portrait](nell-v2/portrait.png)

> Make ONE beautifully illustrated square bust portrait on transparent background of the ONE character in the FIRST reference, a walk sprite sheet. Nell, an elderly smiling woman who keeps the chapel bells. Deep warm brown skin, little round brass spectacles, silver white hair in a neat high bun, indigo long sleeved dress under a short lavender cape fastened with a little golden bell brooch. Brown ankle boots. Show them looking to our right, intelligent and friendly, a little smile. Use SECOND reference for art style, rendering, age-appropriate adult proportions, and framing ONLY. Hand-painted detailed warm gouache fantasy storybook RPG, high definition expressive face. From chest up, face fills most of the image, hair fully inside canvas, shoulders cropped by bottom. Transparent isolated character. No text, no frame, no background. No full-body figure or sprite grid.
