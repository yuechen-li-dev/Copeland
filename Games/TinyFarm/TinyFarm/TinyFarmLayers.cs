using System.Diagnostics;
using System.Numerics;
using Aurelian.Composition;
using Aurelian.Effects2D;
using Aurelian.Effects2D.Graphics;
using Aurelian.GameHost;
using Aurelian.GameWorld2D;
using Aurelian.Graphics.Plants;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.Diagnostics;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.Graphics.Vulkan.Presentation;
using Aurelian.Graphics.Vulkan.Resources.Textures;
using Aurelian.Machina;
using Aurelian.NativeComposition;
using Aurelian.Profile.Graphics;
using Aurelian.Rendering.Contracts.Shaders;
using Aurelian.Spatial2D;
using Aurelian.Shaders.Graphics;
using Copeland.TS.Gpu;
using Copeland.TS.Gpu.VdMir;
using Copeland.TS.Profiles;
using Copeland.Profile;
using Machina.Core.Styling;
using Machina.Layout.Geometry;
using Machina.Presentation;
using TinyFarm.Core;
using TinyFarm.InputMan;
using Silk.NET.Windowing;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter(
    LayerId layer,
    AurelianVulkanPlant plant,
    CompiledGraphicsProgram analytic,
    CompiledGraphicsProgram shockwave,
    CompiledGraphicsProgram textured,
    CompiledGraphicsProgram fieldProgram,
    CompiledGraphicsProgram meadowProgram,
    CompiledGraphicsProgram atmosphereProgram,
    TinyFarmSpriteAtlas spriteAtlas,
    TinyFarmM24Assets m24Assets,
    TinyFarmArtSlots artSlots,
    TinyFarmGame game,
    Func<TinyFarmFrame> getFrame,
    Func<TinyFarmPresentationLayout> getLayout,
    TinyFarmTerrainMode terrainMode = TinyFarmTerrainMode.Legacy) : INativeLayerPresenter
{
    private VulkanOrderedQuadRenderer shapes = null!;
    private VulkanOrderedQuadRenderer meadow = null!;
    private NativeSpriteResourceScope meadowResources = null!;
    private VulkanOrderedQuadRenderer atmosphere = null!;
    private Native2DTextureHandle white;
    private TinyFarmLight light;
    private TinyFarmSliceArt sliceArt = null!;
    private TinyFarmVillageArt village = null!;
    private TinyFarmTerrainStudy? terrainStudy;
    private readonly Dictionary<ActorId, TinyFarmPoint> lastActorPositions = [];
    private VulkanOrderedQuadRenderer waves = null!;
    private VulkanOrderedQuadRenderer sprites = null!;
    private VulkanOrderedQuadRenderer painterly = null!;
    private NativeSpriteResourceScope painterlyResources = null!;
    private readonly HashSet<Native2DTextureHandle> linearTextures = [];
    public double TreeScale { get; set; } = TinyFarmPainterlyPolicy.TreeVisualScale;
    private VulkanOrderedQuadRenderer field = null!;
    private Native2DTextureHandle fieldTexture;
    private readonly TinyFarmRiverProjection riverProjection = new();
    private long projectedFieldGeneration = -1;
    private NativeSpriteResourceScope spriteResources = null!;
    private readonly SpritePlaybackState playback = new();
    private readonly WorldSpriteProjectionAdapter spriteProjection = new();
    private readonly Dominatus.SpriteForge.SpriteForgeResolver spriteResolver = new();
    private readonly World2DUnitScale worldScale = new(1, 48);
    private float scale;
    private float left;
    private float top;
    private readonly List<ParticleSnapshot> particleSnapshots = new(256);
    private readonly List<EffectQuadSnapshot> quadSnapshots = new(32);
    private readonly List<WorldSprite> worldSpriteScratch = new(512);
    private readonly List<PreparedWorldSprite> orderedSpriteScratch = new(512);
    private readonly List<WorldSprite> playerSpriteScratch = new(1);
    private readonly List<PreparedWorldSprite> playerProjectionScratch = new(1);
    private readonly SemanticWorldScene m24Scene = TinyFarmSemanticSpatialScene.Create();
    private long fieldProjectionTicks;
    public double FieldProjectionMilliseconds => Stopwatch.GetElapsedTime(0, fieldProjectionTicks).TotalMilliseconds;
    private long snapshotAllocatedBytes;
    private long spriteProjectionAllocatedBytes;
    private long nativeSubmissionAllocatedBytes;
    public LayerId Layer => layer;
    public int ShaderQuads { get; private set; }
    public long AllocatedBytes { get; private set; }
    public int LastSpriteCount { get; private set; }
    public Camera2DSnapshot? LastCamera { get; private set; }
    public string SamplerDescription => $"Meadow {m24Assets.Meadow.Sampling}; house {m24Assets.Farmhouse.Sampling}; tree {m24Assets.Tree.Sampling}; pixel atlas {spriteAtlas.Resource.Sampling}; text MSDF"
        + "; opening cutouts/floors/brushes/art slots Linear";
    public object TextureFacts => new
    {
        painterly = m24Assets.Resources.Select(resource => new
        {
            id = resource.Id.Value,
            resource.Width,
            resource.Height,
            resource.ContentHash,
            sampling = resource.Sampling.ToString(),
            rgbaBytes = resource.Rgba8.Length,
        }).ToArray(),
        pixelAtlas = new
        {
            spriteAtlas.Resource.Width,
            spriteAtlas.Resource.Height,
            sampling = spriteAtlas.Resource.Sampling.ToString(),
            rgbaBytes = spriteAtlas.Resource.Rgba8.Length
        },
        field = new
        {
            width = TinyFarmRiverProjection.Width,
            height = TinyFarmRiverProjection.Height,
            sampling = "Linear UNORM"
        },
        SpriteTextureUploads,
        FieldTextureUploads,
        FieldUploadBytes,
    };
    public uint TreeSourceHeight => m24Assets.Tree.Height;
    public uint FarmhouseSourceHeight => m24Assets.Farmhouse.Height;
    public int SpriteTextureUploads => (spriteResources?.TextureUploads ?? 0) + (painterlyResources?.TextureUploads ?? 0) + (meadowResources?.TextureUploads ?? 0);
    public string SpriteAtlasHash => spriteAtlas.Resource.ContentHash;
    public SpriteAlphaCleanupFacts SpriteAlphaCleanup => spriteAtlas.AlphaCleanup;
    public IReadOnlyDictionary<string, string> M24AssetHashes { get; } = new Dictionary<string, string>
    {
        ["meadow-slab.png"] = m24Assets.Meadow.ContentHash,
        [m24Assets.Farmhouse.Id.Value] = m24Assets.Farmhouse.ContentHash,
        ["tree.png"] = m24Assets.Tree.ContentHash,
    };
    public int FieldTextureUploads { get; private set; }
    public long FieldUploadBytes { get; private set; }
    public long SnapshotAllocatedBytes => snapshotAllocatedBytes;
    public long SpriteProjectionAllocatedBytes => spriteProjectionAllocatedBytes;
    public long NativeSubmissionAllocatedBytes => nativeSubmissionAllocatedBytes;

    public void ResetPerformanceMetrics()
    {
        AllocatedBytes = 0;
        fieldProjectionTicks = 0;
        snapshotAllocatedBytes = 0;
        spriteProjectionAllocatedBytes = 0;
        nativeSubmissionAllocatedBytes = 0;
    }

    public void Attach(VulkanNativeFrameTarget target)
    {
        shapes = new VulkanOrderedQuadRenderer(plant, analytic, target, Native2DPipelineOptions.AnalyticShape2D);
        waves = new VulkanOrderedQuadRenderer(plant, shockwave, target, Native2DPipelineOptions.SoftShockwave);
        sprites = new VulkanOrderedQuadRenderer(plant, textured, target, Native2DPipelineOptions.SpriteNearest);
        field = new VulkanOrderedQuadRenderer(
            plant,
            fieldProgram,
            target,
            new Native2DPipelineOptions(
                Native2DPipelineKind.Textured,
                EnableStraightAlphaBlend: true,
                EnableLinearFiltering: true,
                InputsAreSrgb: false));
        painterly = new VulkanOrderedQuadRenderer(plant, textured, target, Native2DPipelineOptions.SpriteLinear);
        meadow = new VulkanOrderedQuadRenderer(plant, meadowProgram, target, Native2DPipelineOptions.SpriteLinear);
        meadowResources = new NativeSpriteResourceScope(meadow, SpriteSampling.Linear);
        atmosphere = new VulkanOrderedQuadRenderer(plant, atmosphereProgram, target, Native2DPipelineOptions.SpriteLinear);
        white = atmosphere.CreateTexture(1, 1, new byte[] { 255, 255, 255, 255 });
        painterlyResources = new NativeSpriteResourceScope(painterly, SpriteSampling.Linear);
        spriteResources = new NativeSpriteResourceScope(sprites, SpriteSampling.Nearest);
        spriteResources.Resolve(spriteAtlas.Resource);
        foreach (SpriteAtlasResource resource in m24Assets.Resources)
        {
            Native2DTextureHandle texture = ResourceScope(resource).Resolve(resource);
            if (resource.Sampling == SpriteSampling.Linear)
            {
                linearTextures.Add(texture);
            }
        }
        {
            sliceArt = new TinyFarmSliceArt();
            village = new TinyFarmVillageArt();
            linearTextures.Add(painterlyResources.Resolve(village.Cooking));
            linearTextures.Add(painterlyResources.Resolve(village.Specials));
            linearTextures.Add(painterlyResources.Resolve(village.Plates));
            linearTextures.Add(painterlyResources.Resolve(village.River));
            linearTextures.Add(painterlyResources.Resolve(village.AutumnRiver));
            linearTextures.Add(painterlyResources.Resolve(village.WinterRiver));
            linearTextures.Add(painterlyResources.Resolve(village.Cottages));
            linearTextures.Add(painterlyResources.Resolve(village.Provisions));
            linearTextures.Add(painterlyResources.Resolve(village.Rooms));
            linearTextures.Add(painterlyResources.Resolve(village.Lane));
            foreach (var resource in village.Sprites)
            {
                linearTextures.Add(painterlyResources.Resolve(resource));
            }
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Title));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Supper));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Garden));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.HearthHouse));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.HearthRain));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Gardener));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Slime));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Mara));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.FarmPath));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.WoodPath));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Bank));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.River));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Props));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Floors));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Commerce));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Larder));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.FieldTools));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Fair));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Woodland));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Canopies));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Tufts));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.SnowHouse));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Dishes));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Techniques));
            linearTextures.Add(painterlyResources.Resolve(sliceArt.Discoveries));
            foreach (SpriteAtlasResource sheet in sliceArt.CropSheets.Concat(sliceArt.GiantSheets))
            {
                linearTextures.Add(painterlyResources.Resolve(sheet));
            }
        }
        if (terrainMode != TinyFarmTerrainMode.Legacy)
        {
            SpriteAtlasResource dirt = TinyFarmTerrainBake.LoadDirt(Path.Combine(AppContext.BaseDirectory, "Assets"));
            terrainStudy = new TinyFarmTerrainStudy(terrainMode, m24Assets.Meadow, dirt,
                Path.Combine(AppContext.BaseDirectory, "Assets", "shoreline", "ground"));
        }
        foreach (SpriteAtlasResource slot in artSlots.Resources)
        {
            linearTextures.Add(painterlyResources.Resolve(slot));
        }
        byte[] pixels = ProjectFieldPixels(game.Host.Session.Field);
        fieldTexture = field.CreateTexture(TinyFarmRiverProjection.Width, TinyFarmRiverProjection.Height, pixels);
        projectedFieldGeneration = game.Host.Session.Field.ProjectionGeneration;
        FieldTextureUploads++;
        FieldUploadBytes += pixels.Length;
    }

    public void Resize(VulkanNativeFrameTarget target)
    {
        shapes.Retarget(target);
        waves.Retarget(target);
        sprites.Retarget(target);
        painterly.Retarget(target);
        field.Retarget(target);
        meadow.Retarget(target);
        atmosphere.Retarget(target);
    }

    public void Present(NativeLayerFrameContext context)
    {
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        TinyFarmFrame frame = getFrame();
        if (game.Screen == TinyFarmScreen.Title || game.ShowingSupper)
        {
            var picture = game.ShowingSupper ? sliceArt.Supper : sliceArt.Title;
            context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
                new Native2DRect(0, 0, context.TargetWidth, context.TargetHeight),
                getLayout().CoverUv((int)picture.Width, (int)picture.Height),
                painterlyResources.Get(picture.Id), Native2DTint.White)));
            LastSpriteCount = 1;
            AllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            return;
        }
        light = TinyFarmLight.At(frame.Minute);
        bool cave = frame.ActiveScene == TinyFarmSceneIds.DungeonEntrance;
        bool house = frame.ActiveScene == TinyFarmSceneIds.Residence || frame.ActiveScene == TinyFarmCellar.Room
            || frame.ActiveScene == TinyFarmBrewing.Room || frame.ActiveScene == TinyFarmVault.Room
            || frame.ActiveScene == TinyFarmMaster.Room
            || TinyFarmSceneIds.IsVillageInterior(frame.ActiveScene);
        context.Present(shapes, pass =>
        {
            Rect(pass, 0, 0, context.TargetWidth, context.TargetHeight, cave ? 0x1C302FFFu : house ? 0x26382FFFu : 0x426B3FFFu, 0);
        });

        Camera2D camera = CreateCamera(frame);
        scale = getLayout().WorldScale;
        left = (float)camera.Viewport.X - (float)camera.Position.X * scale;
        top = (float)camera.Viewport.Y - (float)camera.Position.Y * scale;
        long snapshotAllocationStart = GC.GetAllocatedBytesForCurrentThread();
        WorldPresentationSnapshot snapshot = BuildSpriteSnapshot(frame, context.FrameId, cave, house);
        snapshotAllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - snapshotAllocationStart;
        long spriteProjectionAllocationStart = GC.GetAllocatedBytesForCurrentThread();
        spriteProjection.ProjectPreparedInto(
            snapshot,
            camera.Snapshot(),
            worldScale,
            ResolveTexture,
            ResolveFrame,
            orderedSpriteScratch);
        spriteProjectionAllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - spriteProjectionAllocationStart;
        long nativeSubmissionAllocationStart = GC.GetAllocatedBytesForCurrentThread();
        IReadOnlyList<PreparedWorldSprite> ordered = orderedSpriteScratch;
        LastCamera = camera.Snapshot();
        LastSpriteCount = ordered.Count;
        bool showField = frame.ActiveScene == game.Host.Session.Field.Definition.Scene;
        PresentSliceGround(context, frame, cave, house);
        if (showField)
        {
            // Riverside's water is the simulated field (wading, ripples, charged water), painted by its own shader.
            PresentField(context, frame);
        }
        PresentShadows(context, frame);
        PresentOrdered(context, ordered, ground: true);
        PresentSliceCrops(context, frame);
        PresentSliceTelegraph(context, frame);
        PresentOrdered(context, ordered, ground: false);
        if (frame.ActiveScene == TinyFarmSceneIds.Farm && TinyFarmSpring.IsRestored(game.State))
        {
            PresentSpringWater(context);
        }
        PresentSliceSword(context, frame);
        PresentOccludedPlayer(context, snapshot, camera.Snapshot());
        PresentBedMarkers(context, frame);
        var effectCamera = new EffectCameraTransform(Vector2.Zero, new Vector2(left, top), scale / 1024, 1);
        game.Effects.CopyParticleDrawData(particleSnapshots);
        if (particleSnapshots.Count > 0)
        {
            context.Present(shapes, pass =>
            {
                foreach (ParticleSnapshot particle in particleSnapshots)
                {
                    pass.SubmitAnalyticShape(EffectNativeProjection.Particle(particle, effectCamera));
                }
            });
        }
        game.Effects.CopyQuadDrawData(quadSnapshots);
        IReadOnlyList<NativeSoftShockwaveSubmission> shockwaves = EffectNativeProjection.Shockwaves(quadSnapshots, effectCamera);
        ShaderQuads = shockwaves.Count;
        if (ShaderQuads > 0)
        {
            context.Present(waves, pass =>
            {
                foreach (NativeSoftShockwaveSubmission wave in shockwaves)
                {
                    pass.SubmitSoftShockwave(wave);
                }
            });
        }
        PresentAtmosphere(context, frame, cave, house);
        if (game.ShowPackets)
        {
            PresentPackets(context);
        }
        nativeSubmissionAllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - nativeSubmissionAllocationStart;
        AllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
    }

    private void PresentOccludedPlayer(NativeLayerFrameContext context, WorldPresentationSnapshot snapshot, Camera2DSnapshot camera)
    {
        playerSpriteScratch.Clear();
        foreach (WorldSprite sprite in snapshot.Sprites)
        {
            if (sprite.StableId.Value == "actor-" + TinyFarmIds.Player.Value)
            {
                playerSpriteScratch.Add(sprite);
                break;
            }
        }
        if (playerSpriteScratch.Count == 0)
        {
            return;
        }
        spriteProjection.ProjectPreparedInto(new WorldPresentationSnapshot(playerSpriteScratch), camera,
            worldScale, ResolveTexture, ResolveFrame, playerProjectionScratch);
        NativeQuadSubmission player = playerProjectionScratch[0].Submission;
        Native2DRect bounds = player.Destination;
        foreach (PreparedWorldSprite sprite in orderedSpriteScratch)
        {
            Native2DRect cover = sprite.Submission.Destination;
            if (linearTextures.Contains(sprite.Submission.Texture)
                && cover.Y + cover.Height > bounds.Y + bounds.Height
                && cover.X < bounds.X + bounds.Width && cover.X + cover.Width > bounds.X
                && cover.Y < bounds.Y + bounds.Height)
            {
                // A restrained translucent silhouette makes the player locatable through foreground art.
                context.Present(RendererFor(player.Texture), pass => pass.SubmitQuad(player with
                {
                    Tint = new Native2DTint(1, 1, 0.85f, 0.65f),
                }));
                break;
            }
        }
    }

    private NativeSpriteResourceScope ResourceScope(SpriteAtlasResource resource)
    {
        return resource.Sampling == SpriteSampling.Linear ? painterlyResources : spriteResources;
    }

    private Native2DTextureHandle ResolveTexture(SpriteAssetId id)
    {
        if (id == sliceArt.Gardener.Id || id == sliceArt.Slime.Id || id == sliceArt.Mara.Id || id == sliceArt.Props.Id
            || id == sliceArt.Canopies.Id || id == sliceArt.Tufts.Id || id == sliceArt.SnowHouse.Id
            || id == sliceArt.Garden.Id || artSlots.Owns(id) || village.Owns(id))
        {
            return painterlyResources.Get(id);
        }
        if (id == spriteAtlas.Resource.Id)
        {
            return spriteResources.Get(id);
        }
        SpriteAtlasResource resource = m24Assets.Resources.Single(item => item.Id == id);
        return ResourceScope(resource).Get(id);
    }

    private VulkanOrderedQuadRenderer RendererFor(Native2DTextureHandle texture)
    {
        return linearTextures.Contains(texture) ? painterly : sprites;
    }

    private void PresentOrdered(NativeLayerFrameContext context, IReadOnlyList<PreparedWorldSprite> ordered, bool? ground)
    {
        // Contiguous sampler runs preserve mixed-resource feet-Y order exactly.
        int index = 0;
        while (index < ordered.Count)
        {
            PreparedWorldSprite first = ordered[index];
            bool isGround = first.Layer == WorldSpriteLayer.Ground;
            if (ground.HasValue && ground.Value != isGround)
            {
                index++;
                continue;
            }
            VulkanOrderedQuadRenderer renderer = RendererFor(first.Submission.Texture);
            context.Present(renderer, pass =>
            {
                while (index < ordered.Count)
                {
                    PreparedWorldSprite sprite = ordered[index];
                    if (RendererFor(sprite.Submission.Texture) != renderer
                        || ground.HasValue && ground.Value != (sprite.Layer == WorldSpriteLayer.Ground))
                    {
                        break;
                    }
                    pass.SubmitQuad(sprite.Submission);
                    index++;
                }
            });
        }
    }

    private Camera2D CreateCamera(TinyFarmFrame frame)
    {
        var camera = new Camera2D(
            new WorldPoint2(0, 0),
            getLayout().WorldViewport,
            getLayout().WorldScale / 48.0,
            new WorldRect(0, 0, Math.Max(frame.SceneWidth, 1), Math.Max(frame.SceneHeight, 1)));
        double boundsX = Math.Min(0, (frame.SceneWidth - 16) / 2.0);
        double boundsY = Math.Min(0, (frame.SceneHeight - 11) / 2.0);
        double boundsHeight = Math.Max(11, frame.SceneHeight);
        bool followAbove = frame.ActiveScene == TinyFarmSceneIds.Farm || frame.ActiveScene == TinyFarmSceneIds.Town;
        if (followAbove)
        {
            boundsY = -2;
            boundsHeight += 2;
        }
        camera.SetBounds(new WorldRect(boundsX, boundsY, Math.Max(16, frame.SceneWidth), boundsHeight), worldScale);
        TinyFarmActorView? player = frame.Actors.FirstOrDefault(actor => actor.IsPlayer);
        if (player is not null)
        {
            camera.Follow(
                new WorldPoint2(player.Position.X / 1024.0, player.Position.Y / 1024.0 - (followAbove ? 2 : 0)),
                worldScale);
        }
        return camera;
    }

    private byte[] ProjectFieldPixels(TinyFarmFieldRuntime runtime)
    {
        long started = Stopwatch.GetTimestamp();
        byte[] pixels = riverProjection.Project(runtime);
        fieldProjectionTicks += Stopwatch.GetTimestamp() - started;
        return pixels;
    }

    private void PresentField(NativeLayerFrameContext context, TinyFarmFrame frame)
    {
        TinyFarmFieldRuntime runtime = game.Host.Session.Field;
        if (frame.ActiveScene != runtime.Definition.Scene)
        {
            return;
        }
        if (projectedFieldGeneration != runtime.ProjectionGeneration)
        {
            byte[] pixels = ProjectFieldPixels(runtime);
            field.UpdateTexture(
                fieldTexture,
                TinyFarmRiverProjection.Width,
                TinyFarmRiverProjection.Height,
                pixels);
            projectedFieldGeneration = runtime.ProjectionGeneration;
            FieldTextureUploads++;
            FieldUploadBytes += pixels.Length;
        }
        float x = left + (float)TinyFarmRiverProjection.Left * scale;
        float y = top + (float)TinyFarmRiverProjection.Top * scale;
        float width = (float)TinyFarmRiverProjection.WorldWidth * scale;
        float height = (float)TinyFarmRiverProjection.WorldHeight * scale;
        context.Present(field, pass => pass.SubmitQuad(new NativeQuadSubmission(
            new Native2DRect(x, y, width, height),
            Native2DUvRect.Full,
            fieldTexture,
            Native2DTint.White)));
    }

    private WorldPresentationSnapshot BuildSpriteSnapshot(
        TinyFarmFrame frame,
        ulong frameId,
        bool cave,
        bool house)
    {
        TimeSpan elapsed = TimeSpan.FromSeconds(frameId / 60.0);
        worldSpriteScratch.Clear();
        AddSliceObjects(frame, elapsed);

        foreach (TinyFarmActorView actor in frame.Actors)
        {
            double x = actor.Position.X / 1024.0;
            double y = actor.Position.Y / 1024.0;
            Native2DTint tint = actor.IsPlayer ? Native2DTint.White : new Native2DTint(1, 0.82f, 0.72f, 1);
            TinyFarmAgentSprite appearance = actor.Appearance?.OverworldSprite
                ?? (actor.Id == TinyFarmIds.Mara ? TinyFarmAgentSprite.Mara : TinyFarmAgentSprite.Gardener);
            double visualScale = (actor.Appearance?.ScalePercent ?? 100) / 100.0;
            if (actor.IsPlayer && actor.Facing == ActorFacing.Up && frame.ActiveScene == TinyFarmSceneIds.Farm
                && !game.CapturesGameplay)
            {
                // Keep the front two planting spots visible through the broad straw hat.
                HoePreview ahead = TinyFarmCultivation.Preview(game.State, game.Definitions.Scenes);
                if (game.Presentation.HudVisible && ahead.Bed is not null && (ahead.Action != HoeAction.Till || ShowingHoe(frame)))
                {
                    tint = new Native2DTint(1, 1, 1, .36f);
                }
            }
            if (appearance == TinyFarmAgentSprite.Chest)
            {
                int pose = game.State.Actor(actor.Id).Agent?.ObjectPose == TinyFarmObjectPose.Open ? 1 : 0;
                worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("actor-" + actor.Id.Value),
                    new WorldPoint2(x, y), sliceArt.Garden.Id, pose.ToString(), null, elapsed, false, visualScale,
                    Native2DTint.White, WorldSpriteLayer.Actors, y, false));
                continue;
            }
            if (appearance == TinyFarmAgentSprite.ObjectMarker)
            {
                WorldSprite marker = Sprite("actor-" + actor.Id.Value, "well", new WorldPoint2(x, y),
                    elapsed, WorldSpriteLayer.Actors, y, Native2DTint.White);
                worldSpriteScratch.Add(marker with { Scale = visualScale });
                continue;
            }
            if (appearance == TinyFarmAgentSprite.Gardener && artSlots.TryGet("actor." + actor.Id.Value, out SpriteAtlasResource sheet))
            {
                worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("actor-" + actor.Id.Value),
                    new WorldPoint2(x, y), sheet.Id, WalkFrame(actor).ToString(), null,
                    elapsed, false, visualScale, actor.IsPlayer ? tint : Native2DTint.White, WorldSpriteLayer.Actors, y, false));
                continue;
            }
            if (appearance == TinyFarmAgentSprite.Gardener)
            {
                if (actor.IsPlayer && game.State.Slice!.HurtTicks > 0 && game.State.Slice.Tick % 8 < 4)
                {
                    tint = new Native2DTint(1, .62f, .48f, .85f);
                }
                worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("actor-" + actor.Id.Value),
                    new WorldPoint2(x, y), sliceArt.Gardener.Id, WalkFrame(actor).ToString(), null,
                    elapsed, false, visualScale, tint, WorldSpriteLayer.Actors, y, false));
                continue;
            }
            if (appearance == TinyFarmAgentSprite.Mara)
            {
                worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("actor-" + actor.Id.Value),
                    new WorldPoint2(x, y), sliceArt.Mara.Id, WalkFrame(actor).ToString(), null, elapsed, false, visualScale,
                    Native2DTint.White, WorldSpriteLayer.Actors, y, false));
                continue;
            }
            worldSpriteScratch.Add(Sprite("actor-" + actor.Id.Value, "farmer", new WorldPoint2(x, y), elapsed, WorldSpriteLayer.Actors, y, tint, "walk-down"));
        }

        foreach (TinyFarmEnemyView enemy in frame.Enemies ?? [])
        {
            if (enemy.Lifecycle != EnemyLifecycle.Alive)
            {
                continue;
            }
            double x = enemy.Position.X / 1024.0;
            double y = enemy.Position.Y / 1024.0;
            {
                int pose = game.State.Slice!.SlimePhase switch
                {
                    SlimePhase.Windup => 1,
                    SlimePhase.Lunge => 2,
                    SlimePhase.Recover => 3,
                    _ => 0
                };
                worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("enemy-" + enemy.Id.Value),
                    new WorldPoint2(x, y), sliceArt.Slime.Id, pose.ToString(), null, elapsed, false, 1,
                    Native2DTint.White, WorldSpriteLayer.Actors, y, false));
            }
        }
        return new WorldPresentationSnapshot(worldSpriteScratch);
    }

    /// <summary>A cell of a 4 x 4 walk sheet: rows face down, up, left, right; columns step while the actor moves.</summary>
    private int WalkFrame(TinyFarmActorView actor)
    {
        ActorFacing facing = actor.Facing;
        if (game.Remark?.Speaker == actor.Id && game.Host.Session.NavigationTargetFor(actor.Id) is null)
        {
            var player = game.State.ActorScene(TinyFarmIds.Player).WorldPosition;
            int dx = player.XUnits - actor.Position.X;
            int dy = player.YUnits - actor.Position.Y;
            if (Math.Abs(dx) > Math.Abs(dy))
            {
                facing = dx < 0 ? ActorFacing.Left : ActorFacing.Right;
            }
            else
            {
                facing = dy < 0 ? ActorFacing.Up : ActorFacing.Down;
            }
        }
        int row = facing switch
        {
            ActorFacing.Up => 1,
            ActorFacing.Left => 2,
            ActorFacing.Right => 3,
            _ => 0
        };
        bool moving = lastActorPositions.TryGetValue(actor.Id, out TinyFarmPoint previous) && previous != actor.Position;
        lastActorPositions[actor.Id] = actor.Position;
        bool animates = actor.Appearance?.WalkingAnimation != false;
        int column = moving && animates ? (int)(game.State.Slice!.Tick / 8 % 4) : 0;
        return row * 4 + column;
    }

    private void AddTree(string stableId, double x, double y, TimeSpan elapsed, double spriteScale)
    {
        FarmSeason canopy = light.Season;
        // Keep some green among the flowering and russet trees.
        if (stableId.StartsWith("grove-", StringComparison.Ordinal)
            && (canopy == FarmSeason.Spring && (int)x % 3 != 1 || canopy == FarmSeason.Autumn && (int)x % 4 == 0))
        {
            canopy = FarmSeason.Summer;
        }
        worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId(stableId), new WorldPoint2(x, y),
            sliceArt.Canopies.Id, ((int)canopy).ToString(), null, elapsed, false, spriteScale * TreeScale,
            Native2DTint.White, WorldSpriteLayer.Actors, y, false));
    }

    private WorldSprite M24Sprite(
        string stableId,
        SpriteAssetId assetId,
        WorldPoint2 anchor,
        TimeSpan elapsed,
        double feetY,
        double spriteScale = 1)
    {
        return new WorldSprite(
            new WorldPresentationId(stableId),
            anchor,
            assetId,
            "full",
            ClipId: null,
            elapsed,
            Restart: false,
            Scale: spriteScale,
            Native2DTint.White,
            WorldSpriteLayer.Actors,
            feetY);
    }

    private SpriteFrameMetadata ResolveFrame(WorldSprite sprite)
    {
        if (village.Owns(sprite.AssetId))
        {
            return village.Frame(sprite.SpriteId);
        }
        if (artSlots.Owns(sprite.AssetId))
        {
            return artSlots.Frame(sprite.AssetId, sprite.SpriteId);
        }
        if (sprite.AssetId == sliceArt.SnowHouse.Id)
        {
            return sliceArt.SnowHousePose;
        }
        if (sprite.AssetId == sliceArt.Canopies.Id || sprite.AssetId == sliceArt.Tufts.Id)
        {
            var poses = sprite.AssetId == sliceArt.Canopies.Id ? sliceArt.CanopyPoses : sliceArt.TuftPoses;
            return poses[int.Parse(sprite.SpriteId, System.Globalization.CultureInfo.InvariantCulture)];
        }
        if (sprite.AssetId == sliceArt.Gardener.Id)
        {
            return sliceArt.Poses[int.Parse(sprite.SpriteId, System.Globalization.CultureInfo.InvariantCulture)];
        }
        if (sprite.AssetId == sliceArt.Slime.Id)
        {
            return sliceArt.SlimePoses[int.Parse(sprite.SpriteId, System.Globalization.CultureInfo.InvariantCulture)];
        }
        if (sprite.AssetId == sliceArt.Mara.Id)
        {
            return sliceArt.MaraPoses[int.Parse(sprite.SpriteId, System.Globalization.CultureInfo.InvariantCulture)];
        }
        if (sprite.AssetId == sliceArt.Garden.Id)
        {
            return sliceArt.GardenPoses[int.Parse(sprite.SpriteId, System.Globalization.CultureInfo.InvariantCulture)];
        }
        if (sprite.AssetId == sliceArt.Props.Id)
        {
            return sliceArt.PropPoses[int.Parse(sprite.SpriteId, System.Globalization.CultureInfo.InvariantCulture)];
        }
        return sprite.AssetId == spriteAtlas.Resource.Id
            ? playback.Resolve(sprite, spriteAtlas.Metadata, spriteResolver)
            : m24Assets.Frame(sprite.AssetId);
    }

    private WorldSprite Sprite(
        string stableId,
        string spriteId,
        WorldPoint2 anchor,
        TimeSpan elapsed,
        WorldSpriteLayer layer,
        double feetY,
        Native2DTint tint,
        string? clipId = null)
    {
        return new WorldSprite(
            new WorldPresentationId(stableId),
            anchor,
            spriteAtlas.Resource.Id,
            spriteId,
            clipId,
            elapsed,
            Restart: false,
            Scale: 1,
            tint,
            layer,
            feetY);
    }

    private void DrawObject(VulkanOrderedQuadRenderer pass, TinyFarmSceneObjectView item, bool cave)
    {
        float x = item.Position.X;
        float y = item.Position.Y;
        switch (item.Kind)
        {
            case SceneObjectKind.Portal:
                Tile(pass, x - .1f, y - .1f, item.Width + .2f, item.Height + .2f, 0xD8CCA0FF, 7);
                Tile(pass, x + .12f, y + .1f, .76f, .76f, 0x385A43FF, 6);
                Tile(pass, x + .42f, y + .2f, .16f, .5f, 0xF2D795FF, 2);
                Tile(pass, x + .3f, y + .47f, .4f, .12f, 0xF2D795FF, 2);
                break;
            case SceneObjectKind.Plot:
                Tile(pass, x, y, 1, 1, 0x72563FFF, 4);
                for (int i = 0; i < 3; i++)
                {
                    Tile(pass, x + .12f, y + .15f + i * .25f, .76f, .08f, 0xA58559FF, 2);
                }
                break;
            case SceneObjectKind.Tree:
                Tile(pass, x + .35f, y + .3f, .3f, .65f, 0x71573FFF, 2);
                if (!item.Depleted)
                {
                    Tile(pass, x - .32f, y - .55f, 1.65f, 1.3f, 0x355C45FF, 18);
                    Tile(pass, x - .16f, y - .7f, 1.3f, .9f, 0x4D7950FF, 14);
                }
                break;
            case SceneObjectKind.Forage:
                Tile(pass, x + .2f, y + .3f, .16f, .4f, 0xE2D5A5FF, 2);
                Tile(pass, x + .05f, y + .1f, .6f, .32f, 0xD3A27AFF, 6);
                Tile(pass, x + .55f, y + .45f, .13f, .3f, 0xE2D5A5FF, 2);
                Tile(pass, x + .42f, y + .33f, .46f, .25f, 0xDBB485FF, 5);
                break;
            case SceneObjectKind.CookingStation:
                Tile(pass, x, y, 1, 1, 0x4D4940FF, 5);
                Tile(pass, x + .14f, y + .45f, .7f, .35f, 0xE6AE62FF, 5);
                Tile(pass, x + .18f, y + .1f, .64f, .24f, 0x242F2BFF, 7);
                break;
            case SceneObjectKind.Enemy:
                break;
            default:
                uint color = item.Id.Value == "river" ? 0x649BFFF : cave ? 0x243934FF : 0xA18A64FF;
                if (item.Id.Value == "fence")
                {
                    Tile(pass, x + .18f, y, .12f, item.Height, 0xD4BC88FF, 2);
                    Tile(pass, x + .68f, y, .12f, item.Height, 0xD4BC88FF, 2);
                    for (int i = 0; i <= item.Height; i++)
                    {
                        Tile(pass, x + .07f, y + i - .08f, .84f, .17f, 0xE1CCA0FF, 2);
                    }
                }
                else if (item.Id.Value == "well")
                {
                    Tile(pass, x, y, 2, 2, 0x778577FF, 30);
                    Tile(pass, x + .25f, y + .25f, 1.5f, 1.5f, 0x385B59FF, 24);
                    Tile(pass, x + .85f, y - .2f, .2f, 2.4f, 0xC0AA76FF, 3);
                    Tile(pass, x + .3f, y + .4f, .5f, .5f, 0x9CBFB0FF, 8);
                }
                else if (item.Id.Value == "market-stall")
                {
                    Tile(pass, x, y + .7f, item.Width, 1.3f, 0x8E7150FF, 3);
                    for (int i = 0; i < item.Width * 2; i++)
                    {
                        Tile(pass, x + i * .5f, y, .5f, .8f,
                            i % 2 == 0 ? 0xD6C48CFF : 0xAA6F52FF, 3);
                    }
                    Tile(pass, x + .25f, y + 1, .6f, .35f, 0x98B671FF, 4);
                    Tile(pass, x + 1.15f, y + 1, .6f, .35f, 0xD4A46CFF, 4);
                }
                else if (item.Kind == SceneObjectKind.Bed)
                {
                    Tile(pass, x, y, item.Width, item.Height, 0x694F3CFF, 4);
                    Tile(pass, x + .12f, y + .12f, .45f, item.Height - .24f, 0xE4D8ACFF, 4);
                    Tile(pass, x + .65f, y + .1f, item.Width - .8f, item.Height - .2f, 0x79947FFF, 3);
                }
                else if (item.Id.Value == "farmhouse")
                {
                    Tile(pass, x, y, item.Width, item.Height, 0xD3BF8DFF, 4);
                    for (int i = 0; i < 6; i++)
                    {
                        Tile(pass, x - .12f + i * .15f, y - i * .13f, item.Width + .24f - i * .3f, .25f, 0x9B6351FF, 2);
                    }
                    Tile(pass, x + .7f, y + 1.2f, .7f, .7f, 0xEFD894FF, 3);
                    Tile(pass, x + 2.4f, y + 1.2f, .7f, .7f, 0xEFD894FF, 3);
                }
                else
                {
                    Tile(pass, x, y, item.Width, item.Height, color, 5);
                    if (item.Id.Value == "river")
                    {
                        for (int i = 0; i < item.Height; i++)
                        {
                            Tile(pass, x + .4f + i % 3, y + i + .3f, 1.4f, .07f, 0xAED2B6FF, 2);
                        }
                    }
                }
                break;
        }
    }

    private void Tile(VulkanOrderedQuadRenderer pass, float x, float y, float width, float height, uint color, float radius)
    {
        Rect(pass, left + x * scale, top + y * scale, width * scale, height * scale, color, radius);
    }

    private static void Rect(VulkanOrderedQuadRenderer pass, float x, float y, float width, float height, uint color, float radius)
    {
        var tint = new Native2DTint((color >> 24) / 255f, ((color >> 16) & 255) / 255f, ((color >> 8) & 255) / 255f, (color & 255) / 255f);
        pass.SubmitAnalyticShape(new NativeAnalyticShapeSubmission(new Native2DRect(x, y, width, height),
            new Native2DSize(width, height), Native2DUvRect.Full, NativeAnalyticShapeKind.RoundedRect,
            tint, Math.Min(radius, Math.Min(width, height) / 2), tint, 0));
    }

    public void Detach()
    {
        meadowResources?.Dispose();
        meadow?.Dispose();
        atmosphere?.Dispose();
        painterlyResources?.Dispose();
        painterly?.Dispose();
        spriteResources?.Dispose();
        field?.Dispose();
        sprites?.Dispose();
        shapes?.Dispose();
        waves?.Dispose();
    }
}

internal sealed class TinyFarmNativeOverlay(
    LayerId layer,
    AurelianVulkanPlant plant,
    CompiledGraphicsProgram analyticProgram,
    CompiledGraphicsProgram msdfProgram,
    TinyFarmNativeUiFont font,
    Func<TinyFarmUiResources> presentation,
    Func<TinyFarmPresentationLayout, MachinaPresentationFrame> inspectorPresentation,
    TinyFarmGame game,
    Func<TinyFarmPresentationLayout> getLayout,
    Func<Camera2DSnapshot?> getCamera,
    Action<NativeLayerFrameContext> presentMenuArt) : INativeLayerPresenter
{
    private VulkanOrderedQuadRenderer shapes = null!;
    private VulkanOrderedQuadRenderer text = null!;
    private AurelianMsdfAtlasCache atlasCache = null!;
    private MachinaPresentationFrame? inspectorSource;
    private TinyFarmNativeUiSegments inspectorSegments = TinyFarmNativeUiSegments.Empty;
    private MachinaPresentationFrame? baseSource;
    private MachinaPresentationFrame? clockSource;
    private MachinaPresentationFrame? promptSource;
    private TinyFarmNativeUiSegments baseSegments = TinyFarmNativeUiSegments.Empty;
    private TinyFarmNativeUiSegments clockSegments = TinyFarmNativeUiSegments.Empty;
    private TinyFarmNativeUiSegments promptSegments = TinyFarmNativeUiSegments.Empty;
    public LayerId Layer => layer;
    public long AllocatedBytes { get; private set; }
    public int NativePrimitiveCount =>
        baseSegments.NativePrimitiveCount + clockSegments.NativePrimitiveCount + promptSegments.NativePrimitiveCount;
    public int FallbackRasterPrimitiveCount =>
        baseSegments.FallbackCount + clockSegments.FallbackCount + promptSegments.FallbackCount;
    public int FontAtlasUploads => atlasCache?.UploadCount ?? 0;
    public int TextGeometryCacheEntries => font.CachedTextRunCount;
    public int TextGeometryCacheCapacity => font.CachedTextRunCapacity;
    public int GeometryRebuilds { get; private set; }

    public void ResetPerformanceMetrics()
    {
        AllocatedBytes = 0;
    }

    public void Attach(VulkanNativeFrameTarget target)
    {
        shapes = new VulkanOrderedQuadRenderer(plant, analyticProgram, target, Native2DPipelineOptions.AnalyticShape2D);
        text = new VulkanOrderedQuadRenderer(plant, msdfProgram, target, Native2DPipelineOptions.MsdfText);
        atlasCache = new AurelianMsdfAtlasCache(text);
        foreach (AurelianMsdfAtlasResource resource in font.Resources)
        {
            atlasCache.Resolve(resource);
        }
        WarmCurrentPresentation();
    }

    public void Resize(VulkanNativeFrameTarget target)
    {
        shapes.Retarget(target);
        text.Retarget(target);
        baseSource = null;
        clockSource = null;
        promptSource = null;
        inspectorSource = null;
    }

    public void Present(NativeLayerFrameContext context)
    {
        if (game.Presentation.HostMenus && game.Screen is TinyFarmScreen.Title or TinyFarmScreen.Paused)
        {
            // The host's own menu is drawn over the world; TinyFarm's would duplicate it.
            return;
        }
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        TinyFarmUiResources current = presentation();
        UpdateRealization(current);

        if (game.Screen != TinyFarmScreen.Playing && !game.Dialogue.IsActive)
        {
            context.Present(shapes, pass => pass.SubmitAnalyticShape(new NativeAnalyticShapeSubmission(
                new Native2DRect(0, 0, context.TargetWidth, context.TargetHeight),
                new Native2DSize(context.TargetWidth, context.TargetHeight), Native2DUvRect.Full,
                NativeAnalyticShapeKind.RoundedRect, new Native2DTint(.04f, .10f, .08f, game.Screen == TinyFarmScreen.Title ? .08f : .6f),
                0, default, 0)));
        }
        if (game.Presentation.HudVisible || game.Screen is TinyFarmScreen.Cellar or TinyFarmScreen.Feast or TinyFarmScreen.Nursery or TinyFarmScreen.Wool or TinyFarmScreen.Barn or TinyFarmScreen.Pasture or TinyFarmScreen.Glass or TinyFarmScreen.Almanac or TinyFarmScreen.Ferry or TinyFarmScreen.Lane or TinyFarmScreen.Trade or TinyFarmScreen.Friends or TinyFarmScreen.Fair or TinyFarmScreen.Giants or TinyFarmScreen.Fields or TinyFarmScreen.Inventory or TinyFarmScreen.Stats or TinyFarmScreen.Crafting or TinyFarmScreen.Container or TinyFarmScreen.Paused or TinyFarmScreen.Title)
        {
            PresentSegment(context, baseSegments.Base);
        }
        if (game.Presentation.HudVisible && game.Screen == TinyFarmScreen.Playing && !game.ShowingSupper)
        {
            PresentSegment(context, clockSegments.Base);
        }
        PresentSegment(context, baseSegments.Overlay);
        presentMenuArt(context);
        if (game.Presentation.HudVisible && getCamera() is { } camera)
        {
            ScenePosition player = game.State.ActorScene(TinyFarmIds.Player).WorldPosition;
            TinyFarmPresentationLayout layout = getLayout();
            float x = ((float)camera.Viewport.X + (player.XUnits / 1024f - (float)camera.Position.X) * layout.WorldScale - layout.UiLeft) / layout.UiScale;
            float y = ((float)camera.Viewport.Y + (player.YUnits / 1024f - (float)camera.Position.Y) * layout.WorldScale - layout.UiTop) / layout.UiScale;
            float rightLimit = 1272 - current.PromptWidth;
            PresentSegment(context, promptSegments.Base, offsetX: Math.Clamp(x + 16, 8, rightLimit), offsetY: Math.Clamp(y + 12, 8, 620));
        }
        if (game.Presentation.InspectorVisible)
        {
            PresentInspector(context);
        }
        AllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
    }

    private void PresentInspector(NativeLayerFrameContext context)
    {
        MachinaPresentationFrame prepared = inspectorPresentation(getLayout());
        if (!ReferenceEquals(prepared, inspectorSource))
        {
            inspectorSource = prepared;
            inspectorSegments = Realize(prepared, 0, 0, splitOverlay: false);
        }
        PresentSegment(context, inspectorSegments.Base, offsetX: 16, offsetY: 16);
    }

    private void WarmCurrentPresentation()
    {
        UpdateRealization(presentation());
    }

    private void UpdateRealization(TinyFarmUiResources current)
    {
        if (!ReferenceEquals(baseSource, current.Base))
        {
            baseSource = current.Base;
            baseSegments = Realize(current.Base, 0, 0, splitOverlay: true);
        }
        if (!ReferenceEquals(clockSource, current.Clock))
        {
            clockSource = current.Clock;
            clockSegments = Realize(current.Clock, 856, 24, splitOverlay: false);
        }
        if (!ReferenceEquals(promptSource, current.Prompt))
        {
            promptSource = current.Prompt;
            promptSegments = current.Prompt is null
                ? TinyFarmNativeUiSegments.Empty
                : Realize(current.Prompt, 0, 0, splitOverlay: false);
        }
    }

    private TinyFarmNativeUiSegments Realize(
        MachinaPresentationFrame frame,
        float offsetX,
        float offsetY,
        bool splitOverlay)
    {
        GeometryRebuilds++;
        var baseShapes = new List<NativeAnalyticShapeSubmission>();
        var baseText = new List<NativeMsdfQuadSubmission>();
        var overlayShapes = new List<NativeAnalyticShapeSubmission>();
        var overlayText = new List<NativeMsdfQuadSubmission>();
        var clips = new Stack<Rect>();
        int fallbackCount = 0;

        foreach (MachinaPresentationOperation operation in frame.Operations)
        {
            if (operation is PushRectangularClipOperation push)
            {
                Rect translated = Offset(push.Rect, offsetX, offsetY);
                clips.Push(clips.Count == 0 ? translated : Intersect(clips.Peek(), translated));
                continue;
            }
            if (operation is PopClipOperation)
            {
                clips.Pop();
                continue;
            }

            bool overlay = splitOverlay && IsOverlay(operation);
            List<NativeAnalyticShapeSubmission> shapeTarget = overlay ? overlayShapes : baseShapes;
            List<NativeMsdfQuadSubmission> textTarget = overlay ? overlayText : baseText;
            Rect? clip = clips.Count == 0 ? null : clips.Peek();

            MachinaAnalyticShapePrimitive? shape = operation switch
            {
                MachinaAnalyticShapePrimitive analytic => Offset(analytic, offsetX, offsetY),
                FillRectangleOperation fill => new MachinaAnalyticShapePrimitive(
                    fill.SourceId,
                    MachinaAnalyticShapeKind.RoundedRect,
                    Offset(fill.Rect, offsetX, offsetY),
                    fill.Color),
                StrokeRectangleOperation stroke => new MachinaAnalyticShapePrimitive(
                    stroke.SourceId,
                    MachinaAnalyticShapeKind.RoundedRect,
                    Offset(stroke.Rect, offsetX, offsetY),
                    ColorToken.Hex(0x00000000),
                    borderColor: stroke.Color,
                    borderWidth: stroke.Thickness),
                _ => null,
            };
            if (shape is not null)
            {
                NativeAnalyticShapeSubmission? submission = AurelianAnalyticShapePresentationAdapter.Adapt(shape, clip);
                if (submission.HasValue)
                {
                    shapeTarget.Add(submission.Value);
                }
                continue;
            }

            if (operation is PositionedTextOperation sourceText)
            {
                PositionedTextOperation positioned = Offset(font.Qualify(sourceText), offsetX, offsetY);
                AurelianMsdfAtlasResource atlas = font.ResourceFor(positioned);
                AurelianMsdfTextPresentationAdapter.AdaptInto(positioned, atlas, atlasCache, textTarget, clip);
                continue;
            }

            fallbackCount++;
        }

        return new TinyFarmNativeUiSegments(
            new TinyFarmNativeUiSegment(baseShapes.ToArray(), baseText.ToArray()),
            new TinyFarmNativeUiSegment(overlayShapes.ToArray(), overlayText.ToArray()),
            fallbackCount);
    }

    private void PresentSegment(
        NativeLayerFrameContext context,
        TinyFarmNativeUiSegment segment,
        float offsetX = 0, float offsetY = 0)
    {
        if (segment.Shapes.Length > 0)
        {
            context.Present(shapes, pass =>
            {
                foreach (NativeAnalyticShapeSubmission submission in segment.Shapes)
                {
                    TinyFarmPresentationLayout layout = getLayout();
                    pass.SubmitAnalyticShape(submission with
                    {
                        Destination = layout.UiRect(submission.Destination with { X = submission.Destination.X + offsetX, Y = submission.Destination.Y + offsetY }),
                        ShapeSize = new Native2DSize(submission.ShapeSize.Width * layout.UiScale, submission.ShapeSize.Height * layout.UiScale),
                        Radius = submission.Radius * layout.UiScale,
                        BorderWidth = submission.BorderWidth * layout.UiScale,
                    });
                }
            });
        }
        if (segment.Text.Length > 0)
        {
            context.Present(text, pass =>
            {
                foreach (NativeMsdfQuadSubmission submission in segment.Text)
                {
                    TinyFarmPresentationLayout layout = getLayout();
                    pass.SubmitMsdfQuad(submission with
                    {
                        Destination = layout.UiRect(submission.Destination with { X = submission.Destination.X + offsetX, Y = submission.Destination.Y + offsetY }),
                        Msdf = submission.Msdf with { FieldScale = submission.Msdf.FieldScale * layout.UiScale },
                    });
                }
            });
        }
    }

    private static bool IsOverlay(MachinaPresentationOperation operation)
    {
        string? sourceId = operation switch
        {
            MachinaAnalyticShapePrimitive shape => shape.SourceId,
            FillRectangleOperation fill => fill.SourceId,
            StrokeRectangleOperation stroke => stroke.SourceId,
            PositionedTextOperation positionedText => positionedText.SourceId,
            _ => null,
        };
        if (sourceId is null)
        {
            return false;
        }
        var node = new Machina.Layout.Rows.NodeId(sourceId);
        return node.IsWithin(TinyFarmUiIds.Nodes[TinyFarmUiNode.Dialogue])
            || node.IsWithin(TinyFarmUiIds.Nodes[TinyFarmUiNode.DialogueBody])
            || node.IsWithin(TinyFarmUiIds.Nodes[TinyFarmUiNode.Speaker])
            || node.IsWithin(TinyFarmUiIds.Nodes[TinyFarmUiNode.DialogueHint]);
    }

    private static MachinaAnalyticShapePrimitive Offset(
        MachinaAnalyticShapePrimitive source,
        float offsetX,
        float offsetY)
    {
        return new MachinaAnalyticShapePrimitive(
            source.SourceId,
            source.Kind,
            Offset(source.DestinationRect, offsetX, offsetY),
            source.FillColor,
            source.Radius,
            source.BorderColor,
            source.BorderWidth);
    }

    private static PositionedTextOperation Offset(PositionedTextOperation source, float offsetX, float offsetY)
    {
        return new PositionedTextOperation(
            source.SourceId,
            Offset(source.Rect, offsetX, offsetY),
            source.Text,
            source.Style,
            source.Color,
            source.Primitive);
    }

    private static Rect Offset(Rect source, float offsetX, float offsetY)
    {
        return new Rect(source.X + offsetX, source.Y + offsetY, source.Width, source.Height);
    }

    private static Rect Intersect(Rect left, Rect right)
    {
        double x = Math.Max(left.X, right.X);
        double y = Math.Max(left.Y, right.Y);
        double rightEdge = Math.Min(left.X + left.Width, right.X + right.Width);
        double bottomEdge = Math.Min(left.Y + left.Height, right.Y + right.Height);
        return new Rect(x, y, Math.Max(0, rightEdge - x), Math.Max(0, bottomEdge - y));
    }

    public void Detach()
    {
        atlasCache?.Dispose();
        text?.Dispose();
        shapes?.Dispose();
    }
}

internal sealed record TinyFarmNativeUiSegments(
    TinyFarmNativeUiSegment Base,
    TinyFarmNativeUiSegment Overlay,
    int FallbackCount)
{
    public static TinyFarmNativeUiSegments Empty { get; } = new(
        TinyFarmNativeUiSegment.Empty,
        TinyFarmNativeUiSegment.Empty,
        0);

    public int NativePrimitiveCount => Base.NativePrimitiveCount + Overlay.NativePrimitiveCount;
}

internal sealed record TinyFarmNativeUiSegment(
    NativeAnalyticShapeSubmission[] Shapes,
    NativeMsdfQuadSubmission[] Text)
{
    public static TinyFarmNativeUiSegment Empty { get; } = new([], []);

    public int NativePrimitiveCount => Shapes.Length + Text.Length;
}
