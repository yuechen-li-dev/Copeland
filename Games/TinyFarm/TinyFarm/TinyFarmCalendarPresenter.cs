using Aurelian.GameWorld2D;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void DrawCrop(VulkanOrderedQuadRenderer pass, CropDefinition crop, int stage,
        float center, float bottom, float extent, Native2DTint tint)
    {
        int row = crop.Seasons!.ArtRow;
        SpriteFrameMetadata pose = sliceArt.CropPoses[row * 4 + stage];
        UvRect uv = pose.Uv;
        float size = extent * 4 / sliceArt.CropSheets[row / 3].Width;
        float width = pose.Width * size;
        float height = pose.Height * size;
        pass.SubmitQuad(new NativeQuadSubmission(
            new Native2DRect(center - width / 2, bottom - height, width, height),
            new Native2DUvRect((float)uv.U0, (float)uv.V0, (float)uv.U1, (float)uv.V1),
            painterlyResources.Get(sliceArt.CropSheets[row / 3].Id), tint));
    }

    private void PresentPackets(NativeLayerFrameContext context)
    {
        TinyFarmPresentationLayout layout = getLayout();
        context.Present(shapes, pass =>
        {
            foreach (CropDefinition crop in game.Definitions.Crops)
            {
                Native2DRect rect = layout.PacketRect(crop.Seasons!.ArtRow);
                uint color = crop.Id == game.State.SelectedCrop ? 0xFFDF91FFu : 0x243628EDu;
                Rect(pass, rect.X, rect.Y, rect.Width, rect.Height, color, 7 * layout.UiScale);
            }
        });
        context.Present(painterly, pass =>
        {
            foreach (CropDefinition crop in game.Definitions.Crops)
            {
                Native2DRect rect = layout.PacketRect(crop.Seasons!.ArtRow);
                bool available = game.State.ProductCount(TinyFarmIds.Player, crop.SeedItemId) > 0;
                Native2DTint tint = available || crop.Id == game.State.SelectedCrop
                    ? Native2DTint.White : new Native2DTint(.85f, .85f, .85f, .54f);
                DrawCrop(pass, crop, 3, rect.X + rect.Width / 2, rect.Y + rect.Height * .94f, rect.Width * .9f, tint);
            }
        });
    }

    public void PresentMenuArt(NativeLayerFrameContext context)
    {
        if (game.Screen == TinyFarmScreen.Container && game.CatalogueOpen)
        {
            TinyFarmPresentationLayout layout = getLayout();
            context.Present(painterly, pass =>
            {
                foreach (CropDefinition crop in game.Definitions.Crops)
                {
                    var rect = layout.UiRect(new Native2DRect(72, 198 + crop.Seasons!.ArtRow * 49, 46, 46));
                    DrawCrop(pass, crop, 3, rect.X + rect.Width / 2, rect.Y + rect.Height, rect.Width, Native2DTint.White);
                }
            });
        }
        if (game.Screen == TinyFarmScreen.Fields)
        {
            context.Present(painterly, pass =>
            {
                for (int i = 0; i < 6; i++)
                {
                    float x = 79 + i % 3 * 384;
                    float y = 237 + i / 3 * 161;
                    DrawFieldArt(pass, (FieldAction)i, getLayout().UiRect(new Native2DRect(x, y, 82, 82)));
                }
            });
        }
        if (game.Screen == TinyFarmScreen.Crafting)
        {
            context.Present(painterly, pass =>
            {
                int row = 0;
                foreach (CookingRecipeDefinition recipe in game.StoveRecipes)
                {
                    DrawDish(pass, recipe.Id, 67, 195 + row * 57, 49);
                    row++;
                }
                if (game.CraftQuote.Recipe is CookingRecipeDefinition selected)
                {
                    DrawDish(pass, selected.Id, 952, 216, 118);
                }
            });
        }
    }

    private void DrawFieldArt(VulkanOrderedQuadRenderer pass, FieldAction art, Native2DRect rect)
    {
        int col = (int)art % 3;
        int row = (int)art / 3;
        var uv = new Native2DUvRect(col / 3f, row / 2f, (col + 1) / 3f, (row + 1) / 2f);
        pass.SubmitQuad(new NativeQuadSubmission(rect, uv, painterlyResources.Get(sliceArt.FieldTools.Id), Native2DTint.White));
    }

    private void DrawDish(VulkanOrderedQuadRenderer pass, CookingRecipeId recipe, float x, float y, float size)
    {
        int index = TinyFarmGame.DishArt(recipe);
        if (index < 0)
        {
            return;
        }
        int col = index % 3;
        int row = index / 3;
        // The stew bowl's left handle extends just past the grid line on the lower row.
        float left = index == 4 ? 498f / sliceArt.Dishes.Width : col / 3f;
        float right = index == 3 ? 498f / sliceArt.Dishes.Width : (col + 1) / 3f;
        var uv = new Native2DUvRect(left, row / 2f, right, (row + 1) / 2f);
        pass.SubmitQuad(new NativeQuadSubmission(getLayout().UiRect(new Native2DRect(x, y, size, size)),
            uv, painterlyResources.Get(sliceArt.Dishes.Id), Native2DTint.White));
    }

    private void PresentWeather(NativeLayerFrameContext context)
    {
        int today = TinyFarmCalendar.FarmDay(game.State.Minute);
        FarmSeason season = TinyFarmCalendar.Date(today).Season;
        bool rain = TinyFarmCalendar.Rains(today);
        if (!rain && season == FarmSeason.Spring)
        {
            return;
        }
        float width = context.TargetWidth;
        float height = context.TargetHeight;
        float time = game.State.Slice!.Tick / 60f;
        context.Present(shapes, pass =>
        {
            uint light = season switch
            {
                FarmSeason.Summer => 0xFFCB5B14,
                FarmSeason.Autumn => 0xD86B202D,
                FarmSeason.Winter => 0xC2E5F445,
                _ => 0
            };
            Rect(pass, 0, 0, width, height, light, 0);
            if (rain)
            {
                Rect(pass, 0, 0, width, height, 0x14345F44, 0);
                for (int i = 0; i < 235; i++)
                {
                    float life = (i * .618f + time * (1.1f + i % 5 * .1f)) % 1;
                    float x = (i * .75488f + 1 - life * .043f) % 1 * width;
                    float y = life * height;
                    Rect(pass, x, y, .015f * scale, (.09f + i % 4 * .025f) * scale, 0xC0E7FF77, .01f * scale);
                }
            }
            if (season == FarmSeason.Autumn || season == FarmSeason.Winter)
            {
                for (int i = 0; i < 52; i++)
                {
                    float phase = time * (1 + i % 3 * .24f) + i;
                    float x = width * ((i * .3819f + phase * .007f) % 1) + MathF.Sin(phase) * scale * .32f;
                    float y = height * ((i * .723f + phase * .058f) % 1);
                    if (season == FarmSeason.Autumn)
                    {
                        Rect(pass, x, y, .09f * scale, (.02f + .04f * MathF.Abs(MathF.Sin(phase))) * scale,
                            i % 2 == 0 ? 0xFFC14AD0u : 0xD25B21D0u, .03f * scale);
                    }
                    else if (!rain)
                    {
                        Rect(pass, x, y, .04f * scale, .04f * scale, 0xFCFFFFFF, .02f * scale);
                    }
                }
            }
        });
    }
}
