using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal readonly record struct TinyFarmLight(FarmSeason Season, bool Wet, float Warmth, float Night, float ShadowOffset)
{
    public bool Snow => Season == FarmSeason.Winter;
    public bool SunlitInterior => !Wet && Night < .5f;
    public float WindowGlow
    {
        get
        {
            float snowLight = Snow ? .27f : 0;
            return Math.Min(1, Night + .25f * Warmth + snowLight);
        }
    }

    public Native2DTint MeadowWeights => Season switch
    {
        FarmSeason.Spring => new(1, 0, 0, 0),
        FarmSeason.Summer => new(0, 1, 0, 0),
        FarmSeason.Autumn => new(0, 0, 1, 0),
        FarmSeason.Winter => new(0, 0, 0, 1),
        _ => throw new ArgumentOutOfRangeException()
    };

    public static TinyFarmLight At(int minute)
    {
        int day = TinyFarmCalendar.FarmDay(minute);
        var season = TinyFarmCalendar.Date(day).Season;
        float hour = minute % 1440 / 60f;
        float sunset = season switch
        {
            FarmSeason.Winter => 16.6f,
            FarmSeason.Autumn => 17.7f,
            FarmSeason.Summer => 19.6f,
            _ => 18.5f
        };
        float dawn = season == FarmSeason.Winter ? 7.2f : 6.15f;
        float evening = Smooth(sunset - .55f, sunset + 1.55f, hour);
        float night = Math.Max(1 - Smooth(dawn - 1.3f, dawn + .45f, hour), evening);
        float warmth = Math.Max(0, 1 - Math.Min(Math.Abs(hour - dawn), Math.Abs(hour - sunset)) / 2.6f);
        return new TinyFarmLight(season, TinyFarmCalendar.Rains(day), warmth, night, Math.Clamp((13 - hour) / 6, -1, 1));
    }

    private static float Smooth(float start, float end, float value)
    {
        float t = Math.Clamp((value - start) / (end - start), 0, 1);
        return t * t * (3 - 2 * t);
    }
}

internal sealed partial class TinyFarmWorldPresenter
{
    private enum Brush { Soft, Vignette, Sunbeam, Rain, Cloud, Petal }

    private void Paint(VulkanOrderedQuadRenderer pass, Brush brush, Native2DRect rect, Native2DTint ink)
    {
        // Tint is part of the Vulkan material cache key. Reuse a finite set of fades.
        float opacity = MathF.Round(ink.Alpha * 128) / 128;
        ink = ink with { Alpha = opacity };
        float u = (int)brush * 2;
        pass.SubmitQuad(new NativeQuadSubmission(rect, new Native2DUvRect(u, 0, u + 1, 1), white, ink));
    }

    private void Pool(VulkanOrderedQuadRenderer pass, float x, float y, float width, float height, Native2DTint ink)
    {
        var bounds = new Native2DRect(left + (x - width / 2) * scale, top + (y - height / 2) * scale,
            width * scale, height * scale);
        Paint(pass, Brush.Soft, bounds, ink);
    }

    private void PresentShadows(NativeLayerFrameContext context, TinyFarmFrame frame)
    {
        context.Present(atmosphere, pass =>
        {
            float slant = light.ShadowOffset;
            float opacity = light.Wet ? .33f : .59f;
            var contact = new Native2DTint(.09f, .09f, .19f, .68f);
            var penumbra = new Native2DTint(.11f, .13f, .28f, opacity);
            if (frame.ActiveScene == TinyFarmSceneIds.Farm && TinyFarmGlass.Open(game.State))
            {
                Pool(pass, 12.63f + .45f * slant, 4.19f, 5.1f, 2.3f, penumbra);
                Pool(pass, 12.63f, 4.4f, 4.9f, 1.28f, contact);
            }
            foreach (TinyFarmActorView actor in frame.Actors)
            {
                float x = actor.Position.X / 1024f;
                float y = actor.Position.Y / 1024f;
                Pool(pass, x, y, 1.28f, .48f, contact);
                Pool(pass, x + slant * .24f, y + .04f, 1.48f, .62f, penumbra);
            }
            foreach (TinyFarmSceneObjectView item in frame.SceneObjects ?? [])
            {
                float x = item.Position.X + item.Width * .5f;
                float y = item.Position.Y + item.Height;
                if (item.Id.Value == "farmhouse")
                {
                    Pool(pass, x + .54f * slant, y - .38f, 6.7f, 3.6f, penumbra);
                    Pool(pass, x, y, 6.1f, 1.45f, contact);
                }
                else if (frame.ActiveScene == TinyFarmSceneIds.Town && item.Kind != SceneObjectKind.Portal)
                {
                    float span = item.Width + 1.7f;
                    Pool(pass, x + .56f * slant, y - .25f, span + 1, 2.81f, penumbra);
                    Pool(pass, x, y, span, 1.59f, contact);
                }
                else if (item.Kind == SceneObjectKind.Tree && !item.Depleted)
                {
                    Pool(pass, x + .86f * slant, y - .25f, 6.2f, 3.35f, penumbra);
                    Pool(pass, x, y, 1.96f, .66f, contact);
                }
                else if (item.Id.Value == "fence")
                {
                    for (int i = 0; i < item.Width; i++)
                    {
                        Pool(pass, item.Position.X + i + .55f + .18f * slant, y, 2.7f, .95f, penumbra);
                    }
                }
                else if (item.Kind is SceneObjectKind.Bed or SceneObjectKind.CookingStation or SceneObjectKind.Forage)
                {
                    Pool(pass, x, y, item.Width * 2.2f, .83f, contact);
                }
            }
            foreach (TinyFarmPlotView bed in frame.Plots)
            {
                Pool(pass, bed.Position.X + .55f, bed.Position.Y + .68f, 2.25f, 1.85f, penumbra);
            }
        });
    }

    private void PresentAtmosphere(NativeLayerFrameContext context, TinyFarmFrame frame, bool cave, bool house)
    {
        float width = context.TargetWidth;
        float height = context.TargetHeight;
        var screen = new Native2DRect(0, 0, width, height);
        float time = game.State.Slice!.Tick / 60f;
        if (!house && !cave)
        {
            context.Present(shapes, pass =>
            {
                if (light.Wet)
                {
                    Rect(pass, 0, 0, width, height, 0x1B35623D, 0);
                }
                else if (light.Warmth > 0)
                {
                    Rect(pass, 0, 0, width, height, 0xFF9C3700u + (uint)(light.Warmth * 25), 0);
                }
                if (light.Night > 0)
                {
                    Rect(pass, 0, 0, width, height, 0x10184300u + (uint)(light.Night * 181), 0);
                }
            });
        }
        context.Present(atmosphere, pass =>
        {
            if (house)
            {
                Hearth(pass, frame, time);
            }
            else if (cave)
            {
                Burrow(pass, frame, time);
            }
            else
            {
                Skylight(pass, frame, time);
                Weather(pass, width, height, time);
            }
            VillageLights(pass, frame, time);
            // Warm lights guide the player to the same exits in daylight and darkness.
            foreach (TinyFarmSceneObjectView portal in frame.SceneObjects ?? [])
            {
                if (portal.Kind != SceneObjectKind.Portal)
                {
                    continue;
                }
                float x = portal.Position.X + portal.Width * .5f;
                float y = portal.Position.Y + portal.Height * .55f;
                Pool(pass, x, y, 1.42f, .49f, new Native2DTint(1, .83f, .38f, .43f));
                for (int i = 0; i < 3; i++)
                {
                    float phase = (time * .65f + i / 3f) % 1;
                    float size = .115f * MathF.Sin(phase * MathF.PI);
                    Pool(pass, x + (i - 1) * .17f, y - .36f * phase, size, size,
                        new Native2DTint(1, .95f, .65f, .96f));
                }
            }
            float edge = .45f;
            if (house || cave)
            {
                edge = .74f;
            }
            Paint(pass, Brush.Vignette, screen, new Native2DTint(.075f, .059f, .17f, edge));
        });
    }

    private void Skylight(VulkanOrderedQuadRenderer pass, TinyFarmFrame frame, float time)
    {
        float sun = light.Wet ? 0 : 1 - light.Night;
        if (sun > 0)
        {
            float drift = MathF.Sin(time * .059f) * 2.15f;
            Paint(pass, Brush.Cloud, new Native2DRect(left - (7 + drift) * scale, top - 5 * scale,
                (frame.SceneWidth + 14) * scale, (frame.SceneHeight + 10) * scale),
                new Native2DTint(.12f, .16f, .33f, .28f * sun));
            var shaft = new Native2DTint(1, .92f, .66f, .185f * sun);
            for (int i = 0; i < 4; i++)
            {
                float x = left + (i * 7 - 4 + .43f * MathF.Sin(time * .13f + i)) * scale;
                Paint(pass, Brush.Sunbeam, new Native2DRect(x, top - 2 * scale, 9 * scale, 12 * scale), shaft);
            }
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Overworld)
        {
            Pool(pass, 18.66f, 2.4f, 1.36f, 1.33f, new Native2DTint(1, .6f, .14f, .51f));
            Pool(pass, 20.41f, 2.4f, 1.36f, 1.33f, new Native2DTint(1, .6f, .14f, .51f));
        }
        if (frame.ActiveScene == TinyFarmBarn.Yard && game.State.Slice?.Barn is not null)
        {
            float glow = light.WindowGlow * (.92f + .08f * MathF.Sin(time * 3));
            Pool(pass, 8, 2.35f, 1.4f, 1.2f, new Native2DTint(1, .65f, .22f, .65f * glow));
            Pool(pass, 8, 4.15f, 3.5f, 2.4f, new Native2DTint(1, .62f, .15f, .52f * glow));
        }
        if (frame.ActiveScene == TinyFarmPasture.Meadow && game.State.Slice?.Pasture is { Coop: > 0 })
        {
            float glow = light.WindowGlow * (.94f + .06f * MathF.Sin(time * 3));
            Pool(pass, 8, 2.39f, .84f, .84f, new Native2DTint(1, .76f, .25f, .89f * glow));
            Pool(pass, 8, 3.44f, 1.32f, 1.54f, new Native2DTint(1, .64f, .18f, .75f * glow));
            Pool(pass, 8, 4.44f, 3.6f, 1.95f, new Native2DTint(1, .69f, .26f, .41f * glow));
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Farm)
        {
            float power = light.WindowGlow;
            if (power > 0)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float x = 4.5f + side * .94f;
                    Pool(pass, x, 2.93f, 1.72f, 1.63f, new Native2DTint(1, .55f, .075f, .38f * power));
                    for (int pane = 0; pane < 4; pane++)
                    {
                        float dx = (pane % 2 - .5f) * .15f;
                        float dy = (pane / 2 - .5f) * .15f;
                        Pool(pass, x + dx, 2.91f + dy, .29f, .29f, new Native2DTint(1, .87f, .38f, .95f * power));
                    }
                }
                Pool(pass, 4.5f, 4.25f, 3.45f, 2.27f, new Native2DTint(1, .61f, .18f, .36f * power));
            }
            for (int i = 0; i < 6; i++)
            {
                float age = (time * .19f + i / 6f) % 1;
                float size = .26f + age * 1.23f;
                Pool(pass, 5.68f + age * age * .62f + MathF.Sin(age * 8) * .07f,
                    .92f - age * 1.87f, size, size, new Native2DTint(.97f, .95f, .94f, .22f * (1 - age)));
            }
        }
    }

    private void Hearth(VulkanOrderedQuadRenderer pass, TinyFarmFrame frame, float time)
    {
        foreach (TinyFarmSceneObjectView item in frame.SceneObjects ?? [])
        {
            if (item.Kind == SceneObjectKind.CookingStation)
            {
                float x = item.Position.X + item.Width * .5f;
                float y = item.Position.Y + item.Height - .28f;
                float flicker = .14f * MathF.Sin(time * 5) + .08f * MathF.Sin(time * 11);
                Pool(pass, x, y, 5 + flicker, 4 + flicker, new Native2DTint(1, .57f, .14f, .29f));
                Pool(pass, x, y, .8f + flicker, .71f, new Native2DTint(1, .77f, .24f, .57f));
            }
        }
        if (light.SunlitInterior)
        {
            Paint(pass, Brush.Sunbeam, new Native2DRect(left + scale, top, 6 * scale, 8 * scale),
                new Native2DTint(1, .93f, .68f, .34f * (1 - light.Night)));
        }
    }

    private void Burrow(VulkanOrderedQuadRenderer pass, TinyFarmFrame frame, float time)
    {
        foreach (TinyFarmActorView actor in frame.Actors)
        {
            if (actor.IsPlayer)
            {
                Pool(pass, actor.Position.X / 1024f, actor.Position.Y / 1024f - .35f,
                    5.6f, 4.3f, new Native2DTint(1, .69f, .33f, .17f));
            }
        }
        foreach (var (x, y, size) in Crystals)
        {
            float extent = size * (3.5f + .25f * MathF.Sin(time + x));
            Pool(pass, x, y - .32f, extent, extent, new Native2DTint(.06f, .91f, 1, .38f));
        }
        for (int i = 0; i < 32; i++)
        {
            float phase = time * .76f + i;
            float x = 1.5f + i * 5.86f % 13 + .16f * MathF.Sin(phase);
            float y = 1.2f + i * 3.28f % 9 + .24f * MathF.Cos(phase);
            float size = .056f + .025f * MathF.Sin(phase);
            Pool(pass, x, y, .5f, .46f, new Native2DTint(.19f, .92f, .89f, .15f));
            Pool(pass, x, y, size, size, new Native2DTint(.61f, 1, .94f, .84f));
        }
    }

    private void Weather(VulkanOrderedQuadRenderer pass, float width, float height, float time)
    {
        if (light.Wet && !light.Snow)
        {
            for (int i = 0; i < 270; i++)
            {
                float life = (i * .618f + time * (1.06f + i % 5 * .11f)) % 1;
                float x = (i * .75488f + 1 - life * .047f) % 1 * width;
                float length = (.15f + i % 4 * .055f) * scale;
                Paint(pass, Brush.Rain, new Native2DRect(x, life * height, length * .32f, length),
                    new Native2DTint(.73f, .88f, 1, .56f));
                if (i % 5 == 0)
                {
                    float age = (i * .15f + time * 2.1f) % 1;
                    float span = (.05f + age * .31f) * scale;
                    Paint(pass, Brush.Soft, new Native2DRect(x, i * .67237f % 1 * height, span, span * .28f),
                        new Native2DTint(.76f, .92f, 1, .48f * (1 - age)));
                }
            }
            return;
        }
        int count = 68;
        if (light.Snow)
        {
            count = light.Wet ? 280 : 107;
        }
        Native2DTint color = light.Season switch
        {
            FarmSeason.Spring => new(1, .76f, .84f, .94f),
            FarmSeason.Summer => new(1, .96f, .49f, .92f),
            FarmSeason.Autumn => new(1, .47f, .065f, .94f),
            _ => Native2DTint.White
        };
        for (int i = 0; i < count; i++)
        {
            float phase = time * (.9f + i % 3 * .24f) + i;
            float life = (i * .723f + time * (.047f + i % 6 * .007f)) % 1;
            float x = width * ((i * .3819f + phase * .009f) % 1) + MathF.Sin(phase) * scale * .32f;
            float y = life * height;
            float size = scale * (.07f + i % 4 * .023f);
            float aspect = .42f + .37f * MathF.Abs(MathF.Sin(phase));
            if (light.Season == FarmSeason.Summer)
            {
                y = height - y;
                size *= .67f + .29f * MathF.Sin(phase);
                Paint(pass, Brush.Soft, new Native2DRect(x - size, y - size, size * 3, size * 3),
                    new Native2DTint(1, .93f, .38f, .19f));
            }
            else if (light.Snow)
            {
                aspect = 1;
                size *= .82f;
            }
            Brush brush = light.Season is FarmSeason.Autumn or FarmSeason.Spring ? Brush.Petal : Brush.Soft;
            Paint(pass, brush, new Native2DRect(x, y, size, size * aspect), color);
        }
    }
}
