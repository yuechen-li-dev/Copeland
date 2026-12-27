using Aurelian.GameWorld2D;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private void AddSliceObjects(TinyFarmFrame frame, TimeSpan elapsed)
    {
        foreach (TinyFarmSceneObjectView item in frame.SceneObjects ?? [])
        {
            if (item.Id.Value == "farmhouse")
            {
                TinyFarmSceneObjectView doorway = frame.SceneObjects!.Single(candidate => candidate.Id.Value == "residence-entrance");
                SpriteAssetId cottage = light.Season == FarmSeason.Winter ? sliceArt.SnowHouse.Id : m24Assets.Farmhouse.Id;
                worldSpriteScratch.Add(M24Sprite("opening-house", cottage,
                    new WorldPoint2(doorway.Position.X + doorway.Width / 2.0, item.Position.Y + item.Height),
                    elapsed, doorway.Position.Y, .78));
            }
            else if (item.Kind is SceneObjectKind.Bed or SceneObjectKind.CookingStation)
            {
                int pose = item.Kind == SceneObjectKind.Bed ? 0 : 1;
                double feetY = item.Position.Y + item.Height;
                worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("opening-prop-" + item.Id.Value),
                    new WorldPoint2(item.Position.X + item.Width / 2.0, feetY), sliceArt.Props.Id,
                    pose.ToString(), null, elapsed, false, 1, Native2DTint.White,
                    WorldSpriteLayer.Actors, feetY, false));
            }
            else if (item.Id.Value == "hill")
            {
                for (int tree = 0; tree < 3; tree++)
                {
                    AddTree("opening-thicket-" + tree, item.Position.X + .5 + tree,
                        item.Position.Y + item.Height, elapsed, .7);
                }
            }
            else if (item.Id.Value == "fence")
            {
                for (int section = 0; section < 4; section++)
                {
                    double x = item.Position.X + .75 + section * 1.5;
                    double feetY = item.Position.Y + 1;
                    // Seat the spring inside the existing solid fence, leaving both plot approaches open.
                    if (section == 1 && frame.ActiveScene == TinyFarmSceneIds.Farm)
                    {
                        string pose = TinyFarmSpring.IsRestored(game.State) ? "3" : "2";
                        worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("garden-spring"),
                            new WorldPoint2(x, feetY + .14), sliceArt.Garden.Id, pose, null, elapsed, false, 1.32,
                            Native2DTint.White, WorldSpriteLayer.Actors, feetY, false));
                        continue;
                    }
                    worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("opening-fence-" + section),
                        new WorldPoint2(x, feetY), sliceArt.Props.Id, "3", null, elapsed, false, 1,
                        Native2DTint.White, WorldSpriteLayer.Actors, feetY, false));
                }
            }
            else if (item.Kind == SceneObjectKind.Tree && !item.Depleted)
            {
                AddTree("opening-" + item.Id.Value, item.Position.X + .5, item.Position.Y + 1, elapsed, .72);
            }
            else if (SlotFor(item) is string slot)
            {
                AddSlot("object-" + item.Id.Value, slot, item.Position.X + item.Width / 2.0, item.Position.Y + item.Height, elapsed);
            }
        }
        foreach (TinyFarmPlotView bed in frame.Plots)
        {
            Native2DTint tint = bed.WateredToday ? new Native2DTint(.59f, .73f, .9f, 1) : Native2DTint.White;
            AddBed(bed.Id.Value, bed.Position.X, bed.Position.Y, elapsed, tint);
        }
        if (ShowingHoe(frame))
        {
            HoePreview preview = TinyFarmCultivation.Preview(game.State, game.Definitions.Scenes);
            if (preview.Action == HoeAction.Till)
            {
                AddBed("preview", preview.Tile.X, preview.Tile.Y, elapsed, new Native2DTint(.8f, 1, .82f, .62f));
            }
        }
        foreach (TinyFarmItemView item in frame.GroundItems)
        {
            AddSlot("ground-item-" + item.Id.Value, "item." + item.Id.Value, item.Position.X / 1024.0,
                item.Position.Y / 1024.0 + .3, elapsed);
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Riverside)
        {
            // Presentation-only: the bench Elias sits on. It stands just behind the anchor so he sits in front of it.
            ScenePosition bench = game.Definitions.Scenes.GetAnchor(TinyFarmAnchorIds.EliasRiversideBench).Position;
            AddSlot("riverside-bench", "prop.riverside-bench", bench.XUnits / 1024.0, bench.YUnits / 1024.0 - .05, elapsed);
        }
        AddLandscapeClutter(frame, elapsed);
        AddVillageSprites(frame, elapsed);
        // Keep the grove decorative. Navigation and the harvestable trees stay authoritative.
        if (frame.ActiveScene == TinyFarmSceneIds.Farm || frame.ActiveScene == TinyFarmSceneIds.Overworld
            || frame.ActiveScene == TinyFarmSceneIds.Riverside)
        {
            AddGrove(frame, elapsed);
        }
    }

    /// <summary>The art slot that dresses a scene object, if any (see TinyFarmArtSlots for the naming).</summary>
    private string? SlotFor(TinyFarmSceneObjectView item)
    {
        string id = item.Kind == SceneObjectKind.Forage
            ? "forage." + item.Id.Value + (item.Depleted ? ".depleted" : "")
            : "object." + item.Id.Value;
        return artSlots.TryGet(id, out _) ? id : null;
    }

    private void AddSlot(string stableId, string slot, double x, double feetY, TimeSpan elapsed,
        double size = 1, bool mirror = false)
    {
        if (slot == "prop.bank-grass")
        {
            AddTuft(stableId, x, feetY, elapsed, size * .84, mirror);
            return;
        }
        if (!artSlots.TryGet(slot, out SpriteAtlasResource resource))
        {
            return;
        }
        worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId(stableId), new WorldPoint2(x, feetY), resource.Id,
            "0", null, elapsed, mirror, size, Native2DTint.White, WorldSpriteLayer.Actors, feetY, false));
    }

    private void PresentSliceGround(NativeLayerFrameContext context, TinyFarmFrame frame, bool cave, bool house)
    {
        if (frame.ActiveScene == TinyFarmCellar.Room || frame.ActiveScene == TinyFarmBrewing.Room
            || frame.ActiveScene == TinyFarmVine.Room || frame.ActiveScene == TinyFarmVault.Room
            || frame.ActiveScene == TinyFarmPasture.Meadow || frame.ActiveScene == TinyFarmBarn.Yard || frame.ActiveScene == TinyFarmWool.Green
            || frame.ActiveScene == TinyFarmNursery.Common
            || frame.ActiveScene == TinyFarmGuild.Yard
            || frame.ActiveScene == TinyFarmWoodland.Wood || frame.ActiveScene == TinyFarmWild.Glade
            || frame.ActiveScene == TinyFarmMaster.Room)
        {
            var bounds = new Native2DRect(left, top, frame.SceneWidth * scale, frame.SceneHeight * scale);
            string room = "cellar-room";
            if (frame.ActiveScene == TinyFarmWild.Glade)
            {
                room = light.Snow ? "snowglade" : "glade";
            }
            if (frame.ActiveScene == TinyFarmNursery.Common)
            {
                room = "common";
            }
            if (frame.ActiveScene == TinyFarmGuild.Yard)
            {
                room = "smoke-yard";
            }
            if (frame.ActiveScene == TinyFarmWoodland.Wood)
            {
                room = light.Snow ? "snowwood" : "oakwood";
            }
            if (frame.ActiveScene == TinyFarmWool.Green)
            {
                room = light.Snow ? "whitegreen" : "green";
            }
            if (frame.ActiveScene == TinyFarmPasture.Meadow)
            {
                room = light.Snow ? "meadow-snow" : "meadow";
            }
            if (frame.ActiveScene == TinyFarmBarn.Yard)
            {
                room = light.Snow ? "paddock-snow" : "paddock";
            }
            if (frame.ActiveScene == TinyFarmBrewing.Room)
            {
                room = "brewhouse";
            }
            if (frame.ActiveScene == TinyFarmVine.Room)
            {
                room = "orchard";
            }
            if (frame.ActiveScene == TinyFarmVault.Room)
            {
                room = "vault-hall";
            }
            if (frame.ActiveScene == TinyFarmMaster.Room)
            {
                room = "ice-room";
            }
            var texture = painterlyResources.Get(village.Texture(room));
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                bounds, Native2DUvRect.Full, texture, Native2DTint.White)));
            return;
        }
        if (frame.ActiveScene == TinyFarmFerry.Landing)
        {
            PresentLanding(context);
            return;
        }
        bool studiedGround = terrainStudy is not null && TinyFarmTerrainStudy.Supports(frame.ActiveScene);
        if (!cave && !house)
        {
            SpriteAtlasResource ground = studiedGround ? terrainStudy!.Get(frame, game.Host.Session.Field) : m24Assets.Meadow;
            var texture = meadowResources.Resolve(ground);
            const int padding = TinyFarmTerrainStudy.Padding;
            var bounds = new Native2DRect(left - padding * scale, top - padding * scale,
                (frame.SceneWidth + padding * 2) * scale, (frame.SceneHeight + padding * 2) * scale);
            context.Present(meadow, pass => pass.SubmitQuad(new NativeQuadSubmission(
                bounds, Native2DUvRect.Full, texture, light.MeadowWeights)));
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Town || TinyFarmSceneIds.IsVillageInterior(frame.ActiveScene))
        {
            PresentVillageGround(context, frame);
            return;
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Residence)
        {
            var hearth = light.SunlitInterior ? sliceArt.HearthHouse : sliceArt.HearthRain;
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                new Native2DRect(left, top - scale, frame.SceneWidth * scale, (frame.SceneHeight + 1) * scale),
                Native2DUvRect.Full, painterlyResources.Get(hearth.Id), Native2DTint.White)));
        }
        else if (cave || house)
        {
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                new Native2DRect(left, top, frame.SceneWidth * scale, frame.SceneHeight * scale),
                cave ? new Native2DUvRect(.5f, 0, 1, 1) : new Native2DUvRect(0, 0, .5f, 1),
                painterlyResources.Get(sliceArt.Floors.Id), Native2DTint.White)));
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Overworld)
        {
            foreach (SpriteAtlasResource patch in new[] { sliceArt.Bank, sliceArt.River })
            {
                context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                    new Native2DRect(left, top, frame.SceneWidth * scale, frame.SceneHeight * scale),
                    Native2DUvRect.Full, painterlyResources.Get(patch.Id), Native2DTint.White)));
            }
        }
        if (!studiedGround && (frame.ActiveScene == TinyFarmSceneIds.Farm || frame.ActiveScene == TinyFarmSceneIds.Overworld))
        {
            SpriteAtlasResource path = frame.ActiveScene == TinyFarmSceneIds.Farm ? sliceArt.FarmPath : sliceArt.WoodPath;
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                new Native2DRect(left, top, frame.SceneWidth * scale, frame.SceneHeight * scale),
                Native2DUvRect.Full, painterlyResources.Get(path.Id), Native2DTint.White)));
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Farm)
        {
            var lane = new Native2DRect(left, top, frame.SceneWidth * scale, frame.SceneHeight * scale);
            var tint = light.Snow ? new Native2DTint(1, 1, 1, .51f) : Native2DTint.White;
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                lane, Native2DUvRect.Full, painterlyResources.Get(village.Lane.Id), tint)));
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Overworld)
        {
            PresentWoodland(context, frame);
        }
        if (cave)
        {
            PresentBurrowWalls(context);
        }
        context.Present(shapes, pass =>
        {
            foreach (TinyFarmSceneObjectView item in frame.SceneObjects ?? [])
            {
                if (item.Id.Value == "shipping-chest-footprint")
                {
                    continue;
                }
                if (item.Id.Value.StartsWith("opening-river-", StringComparison.Ordinal) || item.Id.Value == "hill")
                {
                    continue;
                }
                // Riverside water is the field; dressed objects are sprites.
                if (item.Id.Value == "river" || SlotFor(item) is not null)
                {
                    continue;
                }
                if (item.Id.Value == "farmhouse" || item.Kind is SceneObjectKind.Tree or SceneObjectKind.Enemy)
                {
                    continue;
                }
                if (item.Kind == SceneObjectKind.Portal)
                {
                    // Painted thresholds and the guiding lights mark exits.
                    continue;
                }
                if (item.Id.Value == "fence" || item.Kind is SceneObjectKind.Bed or SceneObjectKind.CookingStation or SceneObjectKind.Plot)
                {
                    continue;
                }
                if (!cave || !item.Id.Value.EndsWith("-wall", StringComparison.Ordinal))
                {
                    DrawObject(pass, item, cave);
                }
            }
        });
    }

    private bool ShowingHoe(TinyFarmFrame frame)
    {
        return frame.ActiveScene == TinyFarmSceneIds.Farm && !game.CapturesGameplay
            && game.State.SelectedHotbarSlot == TinyFarmCultivation.HoeSlot;
    }

    private void AddBed(string id, int x, int y, TimeSpan elapsed, Native2DTint tint)
    {
        worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("bed-" + id),
            new WorldPoint2(x + .5, y + .98), sliceArt.Props.Id, "2", null, elapsed, false, .96,
            tint, WorldSpriteLayer.Ground, y + 1, false));
    }

    private void DrawIrrigation(VulkanOrderedQuadRenderer pass)
    {
        int tier = game.State.Slice?.Fields?.Irrigation ?? 0;
        if (tier == 0)
        {
            return;
        }

        // Branch only as far as the last tilled bed in each column.
        float southLeft = 8.35f;
        float southRight = tier >= 2 ? 11.6f : 8.5f;
        float westLeft = 4.5f;
        for (int x = 1; x <= 12; x++)
        {
            int first = 8;
            int end = 8;
            foreach (FarmPlotState bed in game.State.FarmPlots)
            {
                if (bed.Anchor is GridPosition tile && tile.X == x && TinyFarmFields.Supplied(tile, tier))
                {
                    first = Math.Min(first, tile.Y);
                    end = Math.Max(end, tile.Y + 1);
                }
            }
            if (end == first)
            {
                continue;
            }
            if (x <= 3)
            {
                westLeft = Math.Min(westLeft, x);
            }
            else
            {
                southLeft = Math.Min(southLeft, x);
                southRight = Math.Max(southRight, x);
            }
            Furrow(x, first, end - first, vertical: true);
        }
        Furrow(southLeft, 8, southRight - southLeft, vertical: false);
        if (westLeft < 4.5f)
        {
            Furrow(westLeft, 8, 4.5f - westLeft, vertical: false);
        }

        void Furrow(float x, float y, float length, bool vertical)
        {
            Strip(0, length, .135f, 0x3C291CAA);
            Strip(0, length, .095f, 0x85572DFF);
            Strip(0, length, .065f, 0x179DA1FF);
            float flow = game.State.Slice!.Tick % 90 / 180f;
            for (float d = flow; d + .13f < length; d += .5f)
            {
                Strip(d, .13f, .023f, 0xB8FAF1CD);
            }
            for (float d = .04f; d < length; d += .35f)
            {
                float adjacent = MathF.Sin(d * 19) * .015f;
                float dx = vertical ? adjacent + .055f : d;
                float dy = vertical ? d : adjacent + .055f;
                Tile(pass, x + dx - .027f, y + dy - .025f, .06f, .05f, 0xD6AC6AD9, scale * .025f);
            }

            void Strip(float offset, float span, float width, uint tint)
            {
                float dx = vertical ? 0 : offset;
                float dy = vertical ? offset : 0;
                Tile(pass, x + dx - width / 2, y + dy - width / 2, vertical ? width : span + width,
                    vertical ? span + width : width, tint, scale * width / 2);
            }
        }
    }

    private void PresentSliceCrops(NativeLayerFrameContext context, TinyFarmFrame frame)
    {
        if (TinyFarmFestival.InSquare(game.State) && (SquareDressed() || game.State.Slice?.Fair?.Display is not null))
        {
            var fair = game.State.Slice!.Fair!;
            var table = new Native2DRect(left + 11.32f * scale, top + 6.64f * scale, 1.8f * scale, 1.8f * scale);
            context.Present(painterly, pass =>
            {
                DrawTable(pass, table, fair.Display is ItemId id ? game.State.Item(id).Specimen : null);
                if (fair.Last?.Day == TinyFarmFair.Today(game.State))
                {
                    DrawFairArt(pass, (int)fair.Last.Ribbon, new Native2DRect(
                        table.X + .46f * scale, table.Y + .30f * scale, .88f * scale, .88f * scale));
                }
            });
            return;
        }
        if (frame.ActiveScene != TinyFarmSceneIds.Farm)
        {
            return;
        }
        context.Present(shapes, pass =>
        {
            DrawIrrigation(pass);
            foreach (TinyFarmPlotView bed in frame.Plots)
            {
                if (bed.Giant is not null)
                {
                    Tile(pass, bed.Position.X + .08f, bed.Position.Y + .66f, .84f, .23f, 0x26171599, scale * .11f);
                    continue;
                }
                for (int cell = 0; cell < FarmPlotState.Capacity; cell++)
                {
                    float x = bed.Position.X + .27f + .46f * (cell % 2);
                    float y = bed.Position.Y + .36f + .42f * (cell / 2);
                    Tile(pass, x - .17f, y - .075f, .34f, .15f, 0x26171599, scale * .075f);
                }
            }
        });
        context.Present(painterly, pass =>
        {
            if (!TinyFarmFestival.Enabled(game.State) && game.State.Slice?.Fair is FairProgress fair)
            {
                int day = TinyFarmFair.Today(game.State);
                int date = TinyFarmCalendar.Date(day).Day;
                if (fair.Display is not null || date == TinyFarmFair.ShowDay - 1 || date == TinyFarmFair.ShowDay)
                {
                    var table = new Native2DRect(left + 4.84f * scale, top + 6.27f * scale, 1.32f * scale, 1.32f * scale);
                    DrawTable(pass, table, fair.Display is ItemId id ? game.State.Item(id).Specimen : null);
                    if (fair.Last?.Day == day)
                    {
                        DrawFairArt(pass, (int)fair.Last.Ribbon, new Native2DRect(
                            table.X + .35f * scale, table.Y + .35f * scale, .62f * scale, .62f * scale));
                    }
                }
            }
            foreach (TinyFarmPlotView bed in frame.Plots)
            {
                if (bed.Giant is not null && bed.Crop is CropId variety)
                {
                    CropDefinition giant = TinyFarmGiants.Cycle(game.Definitions.Crop(variety));
                    int pose = TinyFarmCalendar.ArtStage(giant, bed.GrowthStage);
                    float extent = pose switch { 0 => .94f, 1 => .98f, 2 => 1.08f, _ => 1.2f };
                    DrawCrop(pass, giant, pose, left + (bed.Position.X + .5f) * scale,
                        top + (bed.Position.Y + .86f) * scale, extent * scale, Native2DTint.White, giant: true);
                    continue;
                }
                for (int cell = 0; cell < FarmPlotState.Capacity; cell++)
                {
                    if (TinyFarmFields.Covered(game.State, bed.Id))
                    {
                        float cloverX = bed.Position.X + .035f + .42f * (cell % 2);
                        float cloverY = bed.Position.Y - .05f + .4f * (cell / 2);
                        DrawFieldArt(pass, FieldAction.Clover, new Native2DRect(left + cloverX * scale,
                            top + cloverY * scale, .53f * scale, .53f * scale));
                        continue;
                    }
                    if (bed.Cells?[cell] is not FarmPlant plant)
                    {
                        continue;
                    }
                    CropDefinition crop = game.Definitions.Crop(plant.Crop);
                    int stage = TinyFarmCalendar.ArtStage(crop, plant.GrowthStage);
                    float x = bed.Position.X + .27f + .46f * (cell % 2);
                    float y = bed.Position.Y + .43f + .42f * (cell / 2);
                    DrawCrop(pass, crop, stage, left + x * scale, top + y * scale, .49f * scale, Native2DTint.White);
                }
            }
            int irrigation = game.State.Slice?.Fields?.Irrigation ?? 0;
            if (irrigation >= 1)
            {
                Waterwork(FieldAction.Channel, 8, 7.04f);
            }
            if (irrigation >= 2)
            {
                Waterwork(FieldAction.Wheel, 11.15f, 7.04f);
            }
            if (irrigation >= 3)
            {
                Waterwork(FieldAction.Reservoir, 3.96f, 8);
            }

            void Waterwork(FieldAction action, float x, float y)
            {
                DrawFieldArt(pass, action, new Native2DRect(left + x * scale, top + y * scale, scale, scale));
            }
        });
    }

    private void PresentBedMarkers(NativeLayerFrameContext context, TinyFarmFrame frame)
    {
        if (frame.ActiveScene != TinyFarmSceneIds.Farm || !game.Presentation.HudVisible)
        {
            return;
        }
        FarmPlotId? focus = TinyFarmSpatialQueries.SelectInteractionTarget(
            game.State, TinyFarmIds.Player, game.Definitions.Scenes)?.Plot;
        context.Present(shapes, pass =>
        {
            foreach (TinyFarmPlotView bed in frame.Plots)
            {
                if (bed.WateredToday)
                {
                    Tile(pass, bed.Position.X + .21f, bed.Position.Y + .88f, .58f, .04f, 0x93DDEAFF, scale * .02f);
                }
                if (TinyFarmFields.Covered(game.State, bed.Id))
                {
                    continue;
                }
                if (!game.CapturesGameplay && !ShowingHoe(frame) && bed.Id == focus)
                {
                    FarmPlotState plot = game.State.FarmPlots.Single(item => item.Id == bed.Id);
                    if (bed.Giant is not null)
                    {
                        uint outline = bed.Harvestable ? 0xFFDA72FF : 0xB5E7D9FF;
                        Corners(pass, bed.Position.X + .5f, bed.Position.Y + .5f, .5f, outline);
                        continue;
                    }
                    if (game.SelectedCell(bed.Id) is int selected)
                    {
                        CellCorners(pass, bed, selected, 0xFFF4C4FF);
                        continue;
                    }
                    int ripe = plot.FirstRipe(game.Definitions);
                    int empty = plot.FirstEmpty();
                    if (ripe >= 0)
                    {
                        CellCorners(pass, bed, ripe, 0xFFDA72FF);
                    }
                    if (game.State.SelectedHotbarSlot == 1 && empty >= 0)
                    {
                        CellCorners(pass, bed, empty, 0xC3F6ABFF);
                    }
                }
            }
            if (game.ChargeSeconds > 0)
            {
                SceneDefinition farm = game.Definitions.Scenes.Get(TinyFarmSceneIds.Farm);
                uint glow = game.ChargeSeconds >= .45 ? 0x95FBEEFF : 0xFFF0C588;
                foreach (FarmPlotState bed in TinyFarmFields.Targets(game.State, game.Definitions.Scenes, game.ChargeTier))
                {
                    GridPosition tile = bed.Position(farm);
                    Corners(pass, tile.X + .5f, tile.Y + .5f, .46f, glow);
                }
                return;
            }
            if (ShowingHoe(frame))
            {
                SceneDefinition farm = game.Definitions.Scenes.Get(TinyFarmSceneIds.Farm);
                // Mark workable ground only while the hoe is out.
                for (int y = 0; y < farm.Height; y++)
                {
                    for (int x = 0; x < farm.Width; x++)
                    {
                        var tile = new GridPosition(x, y);
                        if (TinyFarmCultivation.IsMeadow(farm, tile)
                            && !frame.Plots.Any(plot => plot.Position.X == x && plot.Position.Y == y))
                        {
                            bool supplied = TinyFarmFields.Supplied(tile, game.State.Slice?.Fields?.Irrigation ?? 0);
                            uint dot = supplied ? 0x79F4FFFF : 0xEFFEB885;
                            Tile(pass, x + .46f, y + .46f, .08f, .08f, dot, scale * .04f);
                        }
                    }
                }
                HoePreview preview = TinyFarmCultivation.Preview(game.State, game.Definitions.Scenes);
                uint color = preview.Action switch
                {
                    HoeAction.Till => 0xC3F6ABFF,
                    HoeAction.Lift => 0xFFDA72FF,
                    _ => 0xFF947EFF
                };
                Corners(pass, preview.Tile.X + .5f, preview.Tile.Y + .5f, .5f, color);
                if (preview.Action == HoeAction.Till)
                {
                    Tile(pass, preview.Tile.X + .49f, preview.Tile.Y + .1f, .02f, .8f, 0xEBFFBCA0, .01f * scale);
                    Tile(pass, preview.Tile.X + .1f, preview.Tile.Y + .49f, .8f, .02f, 0xEBFFBCA0, .01f * scale);
                }
            }
        });
    }

    private void CellCorners(VulkanOrderedQuadRenderer pass, TinyFarmPlotView bed, int cell, uint color)
    {
        float x = bed.Position.X + .27f + .46f * (cell % 2);
        float y = bed.Position.Y + .29f + .42f * (cell / 2);
        Corners(pass, x, y, .2f, color);
    }

    private void Corners(VulkanOrderedQuadRenderer pass, float x, float y, float half, uint color)
    {
        float arm = half * .45f;
        for (int corner = 0; corner < 4; corner++)
        {
            float leftX = x + (corner % 2 == 0 ? -half : half);
            float topY = y + (corner < 2 ? -half : half);
            Tile(pass, leftX - (corner % 2 == 0 ? 0 : arm) - .015f, topY - .015f,
                arm + .03f, .03f, color, .015f * scale);
            Tile(pass, leftX - .015f, topY - (corner < 2 ? 0 : arm) - .015f,
                .03f, arm + .03f, color, .015f * scale);
        }
    }

    // The painted spout and pool are in the second fence section. Keep the flow
    // on the simulation clock so the spray freezes while the chest is open.
    private void PresentSpringWater(NativeLayerFrameContext context)
    {
        float time = game.State.Slice!.Tick % 3600 / 60f;
        context.Present(shapes, pass =>
        {
            const float spoutX = 9.25f;
            const float poolY = 3.53f;
            for (int drop = 0; drop < 8; drop++)
            {
                float phase = (time * 3 + drop / 8f) % 1;
                float side = drop % 2 == 0 ? -1 : 1;
                float x = spoutX + side * phase * (.1f + drop * .014f);
                float y = poolY - .34f * phase * (1 - phase);
                Tile(pass, x, y, .025f, .035f, 0xD7FCFACC, .015f * scale);
            }
            for (int glint = 0; glint < 3; glint++)
            {
                float phase = (time + glint / 3f) % 1;
                float x = spoutX + (glint - 1) * .24f;
                float y = poolY + .04f + glint % 2 * .09f;
                float size = .045f * MathF.Sin(phase * MathF.PI);
                if (size < .008f)
                {
                    continue;
                }
                Tile(pass, x - size, y, 2 * size, .016f, 0xFDFFE3D0, .008f * scale);
                Tile(pass, x, y - size, .016f, 2 * size, 0xFDFFE3D0, .008f * scale);
            }
        });
    }

    private void PresentSliceTelegraph(NativeLayerFrameContext context, TinyFarmFrame frame)
    {
        if (frame.ActiveScene != TinyFarmSceneIds.DungeonEntrance
            || game.State.Enemy(TinyFarmIds.DungeonSlime).Lifecycle != EnemyLifecycle.Alive)
        {
            return;
        }
        TinyFarmSliceState slice = game.State.Slice!;
        context.Present(shapes, pass =>
        {
            float x = slice.SlimePosition.XUnits / 1024f;
            float y = slice.SlimePosition.YUnits / 1024f;
            Tile(pass, x - .45f, y - .1f, .9f, .25f, 0x132B2B80, scale * .12f);
            if (slice.SlimePhase == SlimePhase.Windup)
            {
                float dx = slice.SlimeDirection.XUnits;
                float dy = slice.SlimeDirection.YUnits;
                float length = Math.Max(1, MathF.Sqrt(dx * dx + dy * dy));
                for (int point = 0; point < 9; point++)
                {
                    float amount = point * .19f;
                    Tile(pass, x + dx / length * amount - .18f, y + dy / length * amount - .1f,
                        .36f, .2f, point % 2 == 0 ? 0xF2C078C0u : 0xF2C07860u, scale * .1f);
                }
            }
            Tile(pass, x - .3f, y - 1.2f, .6f, .055f, 0x203532FF, 0);
            Tile(pass, x - .3f, y - 1.2f,
                .6f * game.State.Enemy(TinyFarmIds.DungeonSlime).CurrentHealth / 4, .055f, 0xE2CD93FF, 0);
        });
    }

    private void PresentSliceSword(NativeLayerFrameContext context, TinyFarmFrame frame)
    {
        TinyFarmSliceState slice = game.State.Slice!;
        if (slice.SwordTicks < 5)
        {
            return;
        }
        TinyFarmActorView player = frame.Actors.Single(actor => actor.IsPlayer);
        float direction = player.Facing switch
        {
            ActorFacing.Up => -MathF.PI / 2,
            ActorFacing.Left => MathF.PI,
            ActorFacing.Right => 0,
            _ => MathF.PI / 2
        };
        float sweep = (18 - slice.SwordTicks) / 13f;
        context.Present(shapes, pass =>
        {
            for (int trail = 0; trail < 7; trail++)
            {
                float angle = direction - .9f + Math.Clamp(sweep - trail * .04f, 0, 1) * 1.8f;
                float x = player.Position.X / 1024f + MathF.Cos(angle) * .95f;
                float y = player.Position.Y / 1024f + MathF.Sin(angle) * .95f;
                Tile(pass, x - .11f, y - .14f, .22f, .28f, trail == 0 ? 0xFFF4CDFFu : 0xEAF4DD60u, scale * .11f);
            }
        });
    }
}
