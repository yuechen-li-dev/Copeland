using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    // Tight UVs exclude the neighbouring stones that extend past the nominal half-sheet.
    private static readonly Native2DUvRect Bridge = new(.032f, .165f, .474f, .449f);
    private static readonly Native2DUvRect Mine = new(.49f, .04f, .999f, .499f);
    private static readonly Native2DUvRect Rocks = new(.012f, .691f, .506f, .861f);
    private static readonly Native2DUvRect Crystal = new(.59f, .56f, .93f, .92f);

    private static readonly (float X, float Y, float Size)[] Crystals =
    [
        (1.14f, 3.16f, .93f), (3.3f, 1.35f, .62f), (9.6f, 1.15f, .93f),
        (14.94f, 4.46f, .84f), (14.71f, 10.15f, 1.16f), (4.92f, 10.95f, .72f),
        (1.08f, 9.27f, .83f)
    ];

    private void Scenery(VulkanOrderedQuadRenderer pass, Native2DUvRect uv,
        float x, float y, float width, float height, Native2DTint tint)
    {
        var rect = new Native2DRect(left + (x - width / 2) * scale, top + (y - height) * scale,
            width * scale, height * scale);
        pass.SubmitQuad(new NativeQuadSubmission(rect, uv, painterlyResources.Get(sliceArt.Woodland.Id), tint));
    }

    private void PresentWoodland(NativeLayerFrameContext context, TinyFarmFrame frame)
    {
        // Keep the crossing clear and flow visible on both sides of the planks.
        context.Present(atmosphere, pass =>
        {
            float time = game.State.Slice!.Tick / 60f;
            for (int i = 0; i < 54; i++)
            {
                float phase = i + time * 1.8f;
                float x = 14.24f + i * .711f % 1.52f;
                float y = (i * 1.827f + time * .49f) % frame.SceneHeight;
                Pool(pass, x, y, .47f + .23f * MathF.Sin(phase), .065f, new Native2DTint(.74f, .99f, 1, .52f));
            }
            Pool(pass, 15, 8.4f, 4.7f, 4.1f, new Native2DTint(.06f, .12f, .19f, .76f));
            Pool(pass, 19.5f, 3.4f, 6, 2.4f, new Native2DTint(.04f, .08f, .14f, .76f));
        });
        context.Present(painterly, pass =>
        {
            Scenery(pass, Bridge, 15, 9.09f, 3.16f, 2.21f, Native2DTint.White);
            Scenery(pass, Mine, 19.5f, 3.57f, 3.7f, 3.34f, Native2DTint.White);
        });
    }

    private void PresentBurrowWalls(NativeLayerFrameContext context)
    {
        // The four authored wall strips are solid. Preserve the opening beside the west exit.
        context.Present(painterly, pass =>
        {
            var stone = new Native2DTint(.59f, .75f, .86f, 1);
            for (int i = 0; i < 13; i++)
            {
                float y = i * .94f + .63f;
                if (i is < 5 or > 7)
                {
                    Scenery(pass, Rocks, .09f, y, 2.34f, 1.45f, stone);
                }
                Scenery(pass, Rocks, 15.94f, y, 2.15f, 1.37f, stone);
            }
            for (int i = 0; i < 6; i++)
            {
                float x = i * 2.79f + 1.02f;
                Scenery(pass, Rocks, x, 1.02f + .12f * MathF.Sin(i * 9), 3.51f, 1.49f, stone);
                Scenery(pass, Rocks, x, 12.14f, 3.48f, 1.26f + .17f * MathF.Cos(i * 7), stone);
            }
            foreach (var (x, y, size) in Crystals)
            {
                Scenery(pass, Crystal, x, y, size, size, Native2DTint.White);
            }
        });
    }
}
