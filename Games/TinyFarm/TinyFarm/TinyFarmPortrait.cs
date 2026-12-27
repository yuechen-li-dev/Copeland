using Aurelian.Composition;
using Aurelian.GameWorld2D;
using Aurelian.Graphics.Vulkan.Device;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using Aurelian.Rendering.Contracts.Shaders;
using TinyFarm.InputMan;
using TinyFarm.Core;

namespace TinyFarm.Native;

/// <summary>
/// Identity portraits for dialogue speakers and the selected agent's character panel.
/// </summary>
internal sealed class TinyFarmPortrait(
    LayerId layer,
    AurelianVulkanPlant plant,
    CompiledGraphicsProgram texturedProgram,
    TinyFarmGame game,
    TinyFarmCharacterPortraits portraits,
    Func<TinyFarmPresentationLayout> getLayout) : INativeLayerPresenter
{
    private VulkanOrderedQuadRenderer? renderer;
    private NativeSpriteResourceScope? resources;

    public LayerId Layer => layer;

    public void Attach(VulkanNativeFrameTarget target)
    {
        renderer = new VulkanOrderedQuadRenderer(plant, texturedProgram, target, Native2DPipelineOptions.SpriteLinear);
        resources = new NativeSpriteResourceScope(renderer, SpriteSampling.Linear);
    }

    public void Resize(VulkanNativeFrameTarget target)
    {
        renderer?.Retarget(target);
    }

    public void Present(NativeLayerFrameContext context)
    {
        if (game.Screen == TinyFarmScreen.Pasture && game.State.Slice?.Pasture is { Gate: 0 })
        {
            Seat(context, TinyFarmProvisioner.Hilda, 115, 193, 240);
            return;
        }
        if (game.Screen == TinyFarmScreen.Cellar && game.BookPage == CellarPage.Grand)
        {
            if (game.ToastGuest is { } guest)
            {
                Seat(context, guest, 126, 209, 223);
            }
            return;
        }
        if (game.Screen == TinyFarmScreen.Cellar && game.BookPage == CellarPage.Circle)
        {
            if (game.CircleTab is CellarButton.Together or CellarButton.Palates)
            {
                Seat(context, game.Coauthor.Guest, 145, 196, 229);
            }
            else if (game.CircleTab == CellarButton.Serve || game.Party is not null)
            {
                Seat(context, game.FirstGuest, 123, 222, 198);
                Seat(context, game.SecondGuest, 475, 222, 198);
            }
            return;
        }
        ActorId? selected = SelectedActor(game);
        if (renderer is null || resources is null || selected is not ActorId actor
            || !portraits.TryGet(game.State.Actor(actor), out SpriteAtlasResource resource))
        {
            return;
        }
        Native2DUvRect uv = Native2DUvRect.Full;
        var bounds = new Native2DRect(24, 398, 224, 224);
        if (game.Screen == TinyFarmScreen.Stats)
        {
            bounds = new Native2DRect(908, 60, 96, 96);
        }
        else if (game.Screen == TinyFarmScreen.Fair && game.ProgrammeOpen)
        {
            bounds = new Native2DRect(88, 197, 314, 314);
        }
        else if (game.Screen == TinyFarmScreen.Feast)
        {
            bounds = new Native2DRect(318, 214, 190, 190);
        }
        else if (game.Screen == TinyFarmScreen.Friends)
        {
            bounds = new Native2DRect(94, 132, 320, 320);
            if (game.Story.Speaker != TinyFarmProvisioner.Hilda && game.FriendPage is FriendView.Story or FriendView.Ending)
            {
                bool east = game.FriendIndex >= TinyFarmStories.Original.Count;
                resource = east ? portraits.LaneMemories : portraits.Memories;
                int columns = east ? 2 : 3;
                int rows = east ? 1 : 2;
                int index = east ? game.FriendIndex - TinyFarmStories.Original.Count : game.FriendIndex;
                int column = index % columns;
                int row = index / columns;
                // Inset the painted divider by a few texels for linear sampling.
                uv = new Native2DUvRect((column + .01f) / columns, (row + .01f) / rows,
                    (column + .99f) / columns, (row + .99f) / rows);
            }
        }
        Native2DTextureHandle texture = resources.Resolve(resource);
        Native2DRect rect = getLayout().UiRect(bounds);
        context.Present(renderer, pass => pass.SubmitQuad(new NativeQuadSubmission(rect, uv, texture, Native2DTint.White)));
    }

    private void Seat(NativeLayerFrameContext context, ActorId guest, int x, int y, int size)
    {
        if (renderer is null || resources is null || !portraits.TryGet(game.State.Actor(guest), out var portrait))
        {
            return;
        }
        var texture = resources.Resolve(portrait);
        var rect = getLayout().UiRect(new Native2DRect(x, y, size, size));
        context.Present(renderer, pass => pass.SubmitQuad(
            new NativeQuadSubmission(rect, Native2DUvRect.Full, texture, Native2DTint.White)));
    }

    internal static ActorId? SelectedActor(TinyFarmGame game)
    {
        ActorId? actor = null;
        if (game.Screen == TinyFarmScreen.Fair && game.ProgrammeOpen)
        {
            actor = game.JoinedChoice?.Friend ?? TinyFarmFestival.Host(game.Activity);
        }
        else if (game.Screen == TinyFarmScreen.Feast && game.Supper is { } menu)
        {
            actor = game.FeastPage switch
            {
                FeastButton.Friend => menu.Friend,
                FeastButton.Roots => TinyFarmIds.Mara,
                FeastButton.Tavern => TinyFarmFestival.Bram,
                FeastButton.Sweets when !game.LaleAttends => TinyFarmFestival.Bram,
                _ => null
            };
        }
        else if (game.Screen == TinyFarmScreen.Friends)
        {
            actor = game.Story.Speaker;
        }
        else if (game.Screen == TinyFarmScreen.Stats)
        {
            actor = game.Menus.StatsAgent;
        }
        else if (game.Dialogue.IsActive && !game.ShowingSupper && game.Presentation.HudVisible)
        {
            actor = game.Dialogue.SpeakingActor;
        }
        else if (game.Screen == TinyFarmScreen.Playing && game.Presentation.HudVisible)
        {
            actor = game.Remark?.Speaker;
        }
        if (actor is not ActorId id || TinyFarmAgentPolicy.IsObject(game.State.Actor(id)))
        {
            return null;
        }
        return id;
    }

    public void Detach()
    {
        resources?.Dispose();
        renderer?.Dispose();
        resources = null;
        renderer = null;
    }
}
