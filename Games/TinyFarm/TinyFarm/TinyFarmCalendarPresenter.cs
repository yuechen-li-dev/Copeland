using Aurelian.GameWorld2D;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private static readonly (int Left, int Top, int Right, int Bottom)[] SoybeanStages =
    [
        (108, 188, 330, 365), (475, 77, 794, 373), (879, 35, 1295, 379), (1310, 0, 1774, 390),
        (0, 539, 385, 846), (385, 457, 823, 847), (823, 437, 1286, 848), (1286, 401, 1774, 887)
    ];

    private void DrawCrop(VulkanOrderedQuadRenderer pass, CropDefinition crop, int stage,
        float center, float bottom, float extent, Native2DTint tint, bool giant = false)
    {
        int row = crop.Seasons!.ArtRow;
        if (crop.Id == TinyFarmProvisioner.Soy)
        {
            var bean = SoybeanStages[stage + (giant ? 4 : 0)];
            float w = (bean.Right - bean.Left) * extent / 475;
            float h = (bean.Bottom - bean.Top) * extent / 475;
            pass.SubmitQuad(new NativeQuadSubmission(
                new Native2DRect(center - w / 2, bottom - h, w, h),
                new Native2DUvRect(bean.Left / 1774f, bean.Top / 887f, bean.Right / 1774f, bean.Bottom / 887f),
                painterlyResources.Get(village.Texture("heritage-6")), tint));
            return;
        }
        // The imported varieties follow soy in the catalogue, but keep their original artwork.
        if (TinyFarmProvisioner.Enabled(game.State) && TinyFarmExchange.Imported(crop.Id))
        {
            row--;
        }
        var poses = giant ? sliceArt.GiantPoses : sliceArt.CropPoses;
        var sheets = giant ? sliceArt.GiantSheets : sliceArt.CropSheets;
        SpriteFrameMetadata pose = poses[row * 4 + stage];
        UvRect uv = pose.Uv;
        int sheet = row < 8 ? row / 3 : 3 + (row - 8) / 4;
        float size = extent * 4 / sheets[sheet].Width;
        float width = pose.Width * size;
        float height = pose.Height * size;
        pass.SubmitQuad(new NativeQuadSubmission(
            new Native2DRect(center - width / 2, bottom - height, width, height),
            new Native2DUvRect((float)uv.U0, (float)uv.V0, (float)uv.U1, (float)uv.V1),
            painterlyResources.Get(sheets[sheet].Id), tint));
    }

    private void PresentHouseDish(NativeLayerFrameContext context, Native2DRect rect, HouseRecipe recipe)
    {
        int index = (int)recipe - 1;
        float left = index % 2 * .5f;
        float top = index / 2 * .5f;
        var uv = new Native2DUvRect(left, top, left + .5f, top + .5f);
        context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
            rect, uv, painterlyResources.Get(village.Specials.Id), Native2DTint.White)));
    }

    private void PresentAlmanacPicture(NativeLayerFrameContext context)
    {
        if (game.AlmanacPage == AlmanacButton.Guide)
        {
            bool cover = game.GuidePatch is null;
            string art = cover ? "rowan-bust" : "plate-" + (game.GuideIndex - 1);
            var frame = village.Frame(art).Uv;
            var picture = new Native2DUvRect((float)frame.U0, (float)frame.V0, (float)frame.U1, (float)frame.V1);
            var area = getLayout().UiRect(cover ? new Native2DRect(116, 152, 270, 322)
                : new Native2DRect(91, 152, 320, 320));
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                area, picture, painterlyResources.Get(village.Texture(art)), Native2DTint.White)));
            return;
        }
        if (game.InspectedBed is { } bed)
        {
            context.Present(painterly, pass =>
            {
                for (int i = 0; i < FarmPlotState.Capacity; i++)
                {
                    if (bed.PlantAt(i) is not { } plant)
                    {
                        continue;
                    }
                    var variety = bed.GrowthCrop(game.Definitions, plant);
                    int stage = TinyFarmCalendar.ArtStage(variety, plant.GrowthStage);
                    var box = bed.Giant is null
                        ? new Native2DRect(94 + i % 2 * 210, 165 + i / 2 * 210, 156, 156)
                        : new Native2DRect(97, 162, 362, 362);
                    var area = getLayout().UiRect(box);
                    DrawCrop(pass, variety, stage, area.X + area.Width / 2, area.Y + area.Height,
                        area.Width, Native2DTint.White, bed.Giant is not null);
                }
            });
            return;
        }
        var crop = game.AlmanacCrop;
        var rect = getLayout().UiRect(new Native2DRect(90, 151, 318, 318));
        if (game.AlmanacPage == AlmanacButton.Table)
        {
            int column = game.TableCrop == TinyFarmExchange.Potato ? 0 : 1;
            if (game.ConfirmStyle is { } style)
            {
                var chosen = TinyFarmTable.Choice(game.TableCrop, style);
                PresentHouseDish(context, rect, chosen.Recipe);
                return;
            }
            int row = game.TableLine.Batch == 0 ? 0 : 1;
            var picture = new Native2DUvRect(column * .5f + .006f, row * .5f + .006f,
                column * .5f + .494f, row * .5f + .494f);
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                rect, picture, painterlyResources.Get(village.Cooking.Id), Native2DTint.White)));
            return;
        }
        if (game.AlmanacPage == AlmanacButton.Crops)
        {
            if (!TinyFarmTable.Supports(crop.Id))
            {
                context.Present(painterly, pass => DrawCrop(pass, crop, 3, rect.X + rect.Width / 2,
                    rect.Y + rect.Height, rect.Width, Native2DTint.White));
                return;
            }
            float left = crop.Id == TinyFarmExchange.Potato ? 0 : .5f;
            var plate = new Native2DUvRect(left, 0, left + .5f, 1);
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                rect, plate, painterlyResources.Get(village.Plates.Id), Native2DTint.White)));
            return;
        }

        string pose = "Amaru-face";
        var state = game.State;
        if (game.AlmanacPage == AlmanacButton.Fields)
        {
            pose = "Amaru-face";
        }
        else if (!TinyFarmExchange.Known(state, TinyFarmExchange.Potato)
            && !(TinyFarmExchange.Visiting(state) && TinyFarmFerry.AtPier(state)))
        {
            pose = PierPose();
        }
        else if (game.AlmanacPage == AlmanacButton.Letters && state.Slice!.Exchange?.Letter is { } letter)
        {
            pose = "seed-" + letter.ReturnCrop.Value;
        }
        var region = village.Frame(pose).Uv;
        var uv = new Native2DUvRect((float)region.U0, (float)region.V0, (float)region.U1, (float)region.V1);
        context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
            rect, uv, painterlyResources.Get(village.Texture(pose)), Native2DTint.White)));
    }

    private void PresentPackets(NativeLayerFrameContext context)
    {
        TinyFarmPresentationLayout layout = getLayout();
        context.Present(shapes, pass =>
        {
            foreach (CropDefinition crop in game.Definitions.Crops.Where(row => TinyFarmExchange.Known(game.State, row.Id)))
            {
                Native2DRect rect = layout.PacketRect(crop.Seasons!.ArtRow);
                uint color = crop.Id == game.State.SelectedCrop ? 0xFFDF91FFu : 0x243628EDu;
                Rect(pass, rect.X, rect.Y, rect.Width, rect.Height, color, 7 * layout.UiScale);
            }
        });
        context.Present(painterly, pass =>
        {
            foreach (CropDefinition crop in game.Definitions.Crops.Where(row => TinyFarmExchange.Known(game.State, row.Id)))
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
        if (game.Screen == TinyFarmScreen.Nursery)
        {
            PresentNursery(context);
            return;
        }
        if (game.Screen == TinyFarmScreen.Wool)
        {
            PresentWool(context);
            return;
        }
        if (game.Screen == TinyFarmScreen.Barn)
        {
            if (game.PaddockBook)
            {
                PresentPaddocks(context);
                return;
            }
            int pose = game.Stall == DairyKind.Cow ? 0 : 8;
            if (game.BarnAnimal is { } animal)
            {
                LogIllustration(context, CoatFrame(TinyFarmNursery.Home(animal.Kind), animal.Adult) ?? "dairy-" + DairyPose(animal), new Native2DRect(136, 245, 215, 210));
            }
            else
            {
                LogIllustration(context, "barn", new Native2DRect(100, 206, 285, 273));
                LogIllustration(context, "dairy-" + pose, new Native2DRect(943, 195, 209, 204));
            }
            return;
        }
        if (game.Screen == TinyFarmScreen.Pasture && game.State.Slice?.Pasture is { } yard)
        {
            if (yard.Coop > 0)
            {
                var bird = yard.Flock[game.BirdIndex];
                int pose = HenPose(game.BirdIndex, bird);
                LogIllustration(context, CoatFrame((AnimalHome)game.BirdIndex, bird.Adult) ?? "bird-" + pose, new Native2DRect(138, 188, 203, 203));
                LogIllustration(context, yard.Feed.Count > 0 ? "bird-13" : "bird-12", new Native2DRect(867, 132, 108, 108));
                LogIllustration(context, bird.Eggs > 0 ? "bird-15" : "bird-14", new Native2DRect(1070, 132, 108, 108));
            }
            else if (yard.Gate > 0)
            {
                LogIllustration(context, "coop", new Native2DRect(111, 165, 257, 292));
            }
            return;
        }
        if (game.Screen == TinyFarmScreen.Cellar)
        {
            PresentCellar(context);
            return;
        }
        if (game.Screen == TinyFarmScreen.Feast)
        {
            PresentFeast(context);
            return;
        }
        if (game.Screen == TinyFarmScreen.Glass)
        {
            PresentGlass(context);
        }
        if (game.Screen == TinyFarmScreen.Almanac)
        {
            PresentAlmanacPicture(context);
        }
        if (game.Screen == TinyFarmScreen.Ferry)
        {
            PresentLogPicture(context);
        }
        if (game.Screen == TinyFarmScreen.Lane)
        {
            string pose = (light.Snow ? "snow-" : "") + game.Project;
            var frame = village.Frame(pose);
            var region = frame.Uv;
            var uv = new Native2DUvRect((float)region.U0, (float)region.V0, (float)region.U1, (float)region.V1);
            float height = 293f * frame.Height / frame.Width;
            var rect = getLayout().UiRect(new Native2DRect(104, 489 - height, 293, height));
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                rect, uv, painterlyResources.Get(village.Texture(pose)), Native2DTint.White)));
        }
        if (game.Screen == TinyFarmScreen.Trade)
        {
            var selected = game.TradeRows.ElementAtOrDefault(game.TradeIndex);
            if (selected?.Intent.Action == TradeAction.Breakfast && selected.Output is ProductId plate)
            {
                LogIllustration(context, plate.Value, new Native2DRect(82, 181, 312, 312));
                return;
            }
            if (game.ShopPage is TradePage.Guild or TradePage.Smoke && selected is not null)
            {
                string id = selected.Intent.Product!.Value.Value;
                if (selected.Intent.Action == TradeAction.Identify && TinyFarmGuild.Progress(game.State).Identified == 0)
                {
                    id = "burrow-sample";
                }
                var art = village.Frame(id);
                float fit = 268f / Math.Max(art.Width, art.Height);
                float width = art.Width * fit;
                float height = art.Height * fit;
                LogIllustration(context, id, new Native2DRect(238 - width / 2, 331 - height / 2, width, height));
                return;
            }
            if (game.ShopPage == TradePage.Butcher)
            {
                LogIllustration(context, "supply-" + game.TradeIndex, new Native2DRect(99, 181, 273, 273));
                return;
            }
            for (int i = 0; i < TinyFarmProvisioner.Feeds.Count; i++)
            {
                if (selected?.Intent.Product == TinyFarmProvisioner.Feeds[i].Output)
                {
                    LogIllustration(context, "supply-" + (12 + i), new Native2DRect(82, 181, 312, 312));
                    return;
                }
            }
            int import = selected?.Intent.Action switch
            {
                TradeAction.Nursery => 0,
                TradeAction.Parcel => 1,
                TradeAction.HoneyCake => 2,
                _ => -1
            };
            if (import >= 0)
            {
                LogIllustration(context, "import-" + import, new Native2DRect(82, 181, 312, 312));
                return;
            }
            if (selected is not null && TinyFarmProcessing.Find(selected.Intent.Product) is { } batch)
            {
                int index = TinyFarmProcessing.Batches.ToList().IndexOf(batch);
                float x = index % 3;
                float y = index / 3;
                var icon = new Native2DUvRect((x + .008f) / 3, (y + .008f) / 3, (x + .992f) / 3, (y + .992f) / 3);
                var box = getLayout().UiRect(new Native2DRect(82, 181, 312, 312));
                context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                    box, icon, painterlyResources.Get(sliceArt.Larder.Id), Native2DTint.White)));
                return;
            }
            if (selected?.Intent.Action == TradeAction.HouseMeal)
            {
                var dish = TinyFarmTable.Specials.Single(item => item.Item == selected.Output);
                PresentHouseDish(context, getLayout().UiRect(new Native2DRect(78, 177, 320, 320)), dish.Recipe);
                return;
            }
            int column = (int)game.ShopPage % 3;
            int row = (int)game.ShopPage / 3;
            var uv = new Native2DUvRect((column + .01f) / 3, (row + .01f) / 2, (column + .99f) / 3, (row + .99f) / 2);
            var rect = getLayout().UiRect(new Native2DRect(78, 177, 320, 320));
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                rect, uv, painterlyResources.Get(sliceArt.Commerce.Id), Native2DTint.White)));
        }
        if (game.Screen == TinyFarmScreen.Container && game.CatalogueOpen)
        {
            TinyFarmPresentationLayout layout = getLayout();
            context.Present(painterly, pass =>
            {
                foreach (CropDefinition crop in TinyFarmExchange.LocalCrops(game.Definitions))
                {
                    var rect = layout.UiRect(new Native2DRect(72, 192 + crop.Seasons!.ArtRow * 43, 42, 42));
                    DrawCrop(pass, crop, 3, rect.X + rect.Width / 2, rect.Y + rect.Height, rect.Width, Native2DTint.White);
                }
            });
        }
        if (game.Screen == TinyFarmScreen.Fair && game.ContestOpen)
        {
            PresentContest(context);
            return;
        }
        if (game.Screen == TinyFarmScreen.Fair && game.ProgrammeOpen)
        {
            var season = TinyFarmCalendar.Date(TinyFarmFair.Today(game.State)).Season;
            var sheet = village.Texture("tub-" + season);
            float topEdge = (int)season * .25f;
            var uv = new Native2DUvRect(.713f, topEdge + .002f, 1, topEdge + .248f);
            var rect = getLayout().UiRect(new Native2DRect(310, 483, 94, 82));
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                rect, uv, painterlyResources.Get(sheet), Native2DTint.White)));
            return;
        }
        if (game.Screen == TinyFarmScreen.Fair)
        {
            var layout = getLayout();
            FairProgress fair = game.State.Slice!.Fair!;
            context.Present(painterly, pass =>
            {
                CropId crop = TinyFarmFair.Request(game.State).Crop;
                var icon = layout.UiRect(new Native2DRect(86, 188, 92, 92));
                DrawCrop(pass, game.Definitions.Crop(crop), 3, icon.X + icon.Width / 2,
                    icon.Y + icon.Height, icon.Width, Native2DTint.White);
                if (fair.Last is FairResult last)
                {
                    DrawFairArt(pass, (int)last.Ribbon, layout.UiRect(new Native2DRect(78, 408, 131, 131)));
                }
                if (game.FairItem is null && game.EnteredToday)
                {
                    DrawFairArt(pass, (int)fair.Last!.Ribbon, layout.UiRect(new Native2DRect(571, 167, 182, 182)));
                }
                else
                {
                    var table = layout.UiRect(new Native2DRect(568, 203, 187, 187));
                    DrawTable(pass, table, game.FairItem?.Specimen);
                }
            });
        }
        if (game.Screen == TinyFarmScreen.Giants)
        {
            var layout = getLayout();
            context.Present(painterly, pass =>
            {
                foreach (CropDefinition crop in game.GiantRows)
                {
                    int spacing = game.KnownCropCount > 6 ? 57 : 76;
                    GiantIcon(crop, 3, 74, 142 + (crop.Seasons!.ArtRow - game.GiantOffset) * spacing, spacing - 7);
                }
                for (int stage = 0; stage < 4; stage++)
                {
                    GiantIcon(game.GiantCrop, stage, 468 + stage * 186, 147, 145);
                }
                if (game.SelectedSpecimen is not null)
                {
                    GiantIcon(game.GiantCrop, 3, 453, 483, 105);
                }

                void GiantIcon(CropDefinition crop, int stage, float x, float y, float size)
                {
                    var rect = layout.UiRect(new Native2DRect(x, y, size, size));
                    DrawCrop(pass, crop, stage, rect.X + rect.Width / 2, rect.Y + rect.Height,
                        rect.Width, Native2DTint.White, giant: true);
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
        if (game.AtBreakfast)
        {
            LogIllustration(context, game.BreakfastDish.Id, new Native2DRect(112, 218, 238, 238));
            return;
        }
        if (game.Experimenting)
        {
            context.Present(painterly, PresentKitchen);
            return;
        }
        if (game.Screen == TinyFarmScreen.Crafting)
        {
            context.Present(painterly, pass =>
            {
                int row = 0;
                foreach (CookingRecipeDefinition recipe in game.StoveRecipes)
                {
                    DrawDish(pass, recipe.Id, 67, 193 + row * 51, 49);
                    row++;
                }
                if (game.CraftQuote.Recipe is CookingRecipeDefinition selected)
                {
                    DrawDish(pass, selected.Id, 952, 216, 118);
                }
            });
        }
    }

    private void PresentKitchen(VulkanOrderedQuadRenderer pass)
    {
        for (int i = 0; i < 4; i++)
        {
            Draw(i, 2, 70 + 289 * i, 100, 58);
        }
        int row = 0;
        foreach (var page in game.KitchenPages)
        {
            if (game.Learned(page.Id))
            {
                Draw(page.Note!.Illustration, 3, 81, 217 + row * 41, 41);
            }
            else
            {
                Draw((int)page.Note!.Technique - 1, 2, 85, 221 + row * 41, 33);
            }
            row++;
        }
        if (game.VisibleDish?.Note is { } dish)
        {
            Draw(dish.Illustration, 3, 919, 218, 168);
        }
        else
        {
            Draw((int)game.Technique - 1, 2, 935, 235, 135);
        }

        void Draw(int index, int columns, int x, int y, int size)
        {
            var sheet = columns == 2 ? sliceArt.Techniques : sliceArt.Discoveries;
            int col = index % columns;
            int line = index / columns;
            // The board extends slightly into the skillet cell at the bottom of the atlas.
            float left = (col + .002f) / columns;
            float right = (col + .998f) / columns;
            if (columns == 2 && line == 1)
            {
                const float divide = 588f / 1254;
                left = col == 1 ? divide : left;
                right = col == 0 ? divide : right;
            }
            var uv = new Native2DUvRect(left, (line + .002f) / columns, right, (line + .998f) / columns);
            var rect = getLayout().UiRect(new Native2DRect(x, y, size, size));
            pass.SubmitQuad(new NativeQuadSubmission(rect, uv, painterlyResources.Get(sheet.Id), Native2DTint.White));
        }
    }

    private void DrawFairArt(VulkanOrderedQuadRenderer pass, int index, Native2DRect rect)
    {
        float u = index % 2 * .5f;
        float v = index / 2 * .5f;
        var uv = new Native2DUvRect(u, v, u + .5f, v + .5f);
        pass.SubmitQuad(new NativeQuadSubmission(rect, uv, painterlyResources.Get(sliceArt.Fair.Id), Native2DTint.White));
    }

    private void DrawTable(VulkanOrderedQuadRenderer pass, Native2DRect table, GiantSpecimen? specimen)
    {
        DrawFairArt(pass, 0, table);
        if (specimen is not null)
        {
            DrawCrop(pass, game.Definitions.Crop(specimen.Crop), 3, table.X + table.Width * .5f,
                table.Y + table.Height * .40f, table.Width * .64f, Native2DTint.White, giant: true);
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
        if (TinyFarmBreakfast.Find(recipe) is { } plate)
        {
            var region = village.Frame(plate.Id).Uv;
            var area = getLayout().UiRect(new Native2DRect(x, y, size, size));
            var dish = new Native2DUvRect((float)region.U0, (float)region.V0, (float)region.U1, (float)region.V1);
            pass.SubmitQuad(new NativeQuadSubmission(area, dish, painterlyResources.Get(village.Texture(plate.Id)), Native2DTint.White));
            return;
        }
        if (recipe == TinyFarmProvisioner.Breakfast)
        {
            var bounds = getLayout().UiRect(new Native2DRect(x, y, size, size));
            var skillet = new Native2DUvRect(.75f, .75f, 1, 1);
            pass.SubmitQuad(new NativeQuadSubmission(bounds, skillet,
                painterlyResources.Get(village.Texture("supply-15")), Native2DTint.White));
            return;
        }
        if (recipe == TinyFarmVine.Slaw)
        {
            var bounds = getLayout().UiRect(new Native2DRect(x, y, size, size));
            var dish = new Native2DUvRect(450f / 1536, .5f, 958f / 1536, 1);
            pass.SubmitQuad(new NativeQuadSubmission(bounds, dish, painterlyResources.Get(village.Texture("slaw")), Native2DTint.White));
            return;
        }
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
}
