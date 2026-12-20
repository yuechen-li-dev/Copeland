using Aurelian.GameWorld2D;
using Aurelian.Graphics.Vulkan.Native2D;

namespace TinyFarm.Native;

/// <summary>One scalable UI canvas over a world-owned fixed projection.</summary>
internal sealed record TinyFarmPresentationLayout(int Width, int Height)
{
    public float UiScale => Math.Min(Width / 1280f, Height / 720f);
    public float UiLeft => (Width - 1280 * UiScale) / 2;
    public float UiTop => (Height - 720 * UiScale) / 2;
    // Fit 16 x 11 metres: a 16 x 10 scene plus a metre of canopy. The meadow extends into aspect space visually.
    private const float WorldHeight = 11;
    public float WorldScale => Math.Min(Width / 16f, Height / WorldHeight);
    public PixelRect WorldViewport => new(Math.Max(0, (Width - 16 * WorldScale) / 2), Math.Max(0, (Height - WorldHeight * WorldScale) / 2),
        16 * WorldScale, WorldHeight * WorldScale);

    public Native2DUvRect CoverUv(int imageWidth, int imageHeight)
    {
        float scale = Math.Max(Width / (float)imageWidth, Height / (float)imageHeight);
        float visibleWidth = Math.Clamp(Width / (imageWidth * scale), 0, 1);
        float visibleHeight = Math.Clamp(Height / (imageHeight * scale), 0, 1);
        return new Native2DUvRect((1 - visibleWidth) / 2, (1 - visibleHeight) / 2,
            (1 + visibleWidth) / 2, (1 + visibleHeight) / 2);
    }

    public Native2DRect UiRect(Native2DRect rect)
    {
        return new Native2DRect(UiLeft + rect.X * UiScale, UiTop + rect.Y * UiScale,
            rect.Width * UiScale, rect.Height * UiScale);
    }

    public Native2DRect PacketRect(int index)
    {
        return UiRect(new Native2DRect(24 + index * 42, 142, 38, 38));
    }
}
