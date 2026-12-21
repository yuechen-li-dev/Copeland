using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using TinyFarm.Core;
using TinyFarm.InputMan;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private string PierPose() => TinyFarmFerry.Stage(game.State) switch
    {
        LandingStage.Ruins or LandingStage.Crew or LandingStage.Beam => "broken",
        LandingStage.Framing or LandingStage.Supper or LandingStage.Decking => "joists",
        _ => "jetty"
    };

    private void PresentLanding(NativeLayerFrameContext context)
    {
        var sheet = light.Season switch
        {
            FarmSeason.Winter => village.WinterRiver,
            FarmSeason.Autumn => village.AutumnRiver,
            _ => village.River
        };
        var bounds = new Native2DRect(left - 2 * scale, top, 20 * scale, 11 * scale);
        context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
            bounds, Native2DUvRect.Full, painterlyResources.Get(sheet.Id), Native2DTint.White)));
        context.Present(atmosphere, pass =>
        {
            Pool(pass, 8.5f, 5.95f, 4, 1.28f, new Native2DTint(.09f, .14f, .13f, .68f));
            Pool(pass, 8.6f, 4.39f, 3.8f, 3.9f, new Native2DTint(.02f, .18f, .24f, .7f));
            if (TinyFarmFerry.Visitor(game.State) is not null)
            {
                Pool(pass, FerryX(), 3.28f, 5.7f, 1.33f, new Native2DTint(.04f, .15f, .21f, .84f));
            }
        });
    }

    private float FerryX()
    {
        float remaining = (float)game.FerryApproach / 3;
        return 8.5f + 13 * remaining * remaining;
    }

    private void AddLanding(TimeSpan elapsed)
    {
        double t = game.State.Slice!.Tick / 60.0;
        VillageProp("return", "sign", .59, 7.29, elapsed, mirror: true);
        VillageProp("jetty", PierPose(), 8.5, 6.44, elapsed, depth: 5.5);
        if (game.State.Slice.Harbour?.Charter is { } charter)
        {
            VillageProp("harbour-stall", "stall-" + (int)charter, 12, 7.08, elapsed);
        }
        if (TinyFarmFerry.Visitor(game.State) is RiverVisitor visitor)
        {
            double bob = .045 * Math.Sin(t * 2.35) + .022 * Math.Cos(t * 3.9);
            VillageProp("boat-home", "ferry", FerryX(), 3.35 + bob, elapsed);
            double walk = Math.Clamp(1 - game.FerryApproach * 1.8, 0, 1);
            double height = Math.Abs(Math.Sin(walk * Math.PI * 4)) * .09;
            if (TinyFarmHarbour.Unlocked(game.State))
            {
                var guest = TinyFarmHarbour.Passenger(game.State, TinyFarmCommerce.Today(game.State));
                VillageProp("specialist", "specialist-" + (int)guest, 6.48, 6.69 + .014 * Math.Sin(t * 2), elapsed);
            }
            double x = FerryX();
            if (TinyFarmExchange.Visiting(game.State))
            {
                VillageProp("grower", "Amaru", x + .56, 5.98, elapsed, depth: 6.02);
                x -= .53;
            }
            VillageProp("visitor", visitor.ToString(), x, 2.91 + walk * 2.91 + bob * (1 - walk) - height,
                elapsed, depth: 5.91);
        }
    }

    private void LandingLights(VulkanOrderedQuadRenderer pass, float time)
    {
        bool moored = TinyFarmFerry.Visitor(game.State) is not null;
        float boatX = FerryX();
        for (int i = 0; i < 56; i++)
        {
            float phase = (i * .37f + time * .49f) % 1;
            float x = ((i * 7.33f + time * .22f) % 18) - 1;
            float y = .84f + (i * 1.83f % 4.55f) + MathF.Sin(i + time) * .06f;
            if (x is > 6 and < 11 || moored && Math.Abs(x - boatX) < 2.3f)
            {
                continue;
            }
            float glint = MathF.Sin(phase * MathF.PI);
            Pool(pass, x, y, .32f * glint, .058f, new Native2DTint(.83f, 1, .99f, glint * .86f));
        }
        if (PierPose() == "jetty")
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = 8.5f + side * 1.08f;
                Pool(pass, x, 4.68f, 2.5f, 2.51f, new Native2DTint(1, .5f, .08f, .23f + light.Night * .48f));
                Pool(pass, x, 4.68f, .29f, .38f, new Native2DTint(1, .91f, .44f, .85f));
            }
        }
    }

    private void PresentLogPicture(NativeLayerFrameContext context)
    {
        if (game.HarbourOpen)
        {
            int index = (int)game.SelectedRoute;
            string kind = game.HarbourPage switch
            {
                HarbourButton.Visitors => "portrait-",
                HarbourButton.Charter => "stall-",
                _ => "port-"
            };
            LogIllustration(context, kind + index, new Native2DRect(95, 187, 298, 298));
            LogIllustration(context, "import-" + index, new Native2DRect(463, 494, 70, 70));
            return;
        }
        string pose = PierPose();
        int next = TinyFarmFerry.NextVisit(game.State);
        if (next > 0)
        {
            pose = TinyFarmFerry.Passenger(game.State.Slice!.Ferry!.Opened, next) + "-face";
        }
        var frame = village.Frame(pose);
        float width = 294f * frame.Width / frame.Height;
        LogIllustration(context, pose, new Native2DRect(249 - width / 2, 167, width, 294));
    }

    private void LogIllustration(NativeLayerFrameContext context, string pose, Native2DRect bounds)
    {
        var frame = village.Frame(pose);
        var region = frame.Uv;
        var uv = new Native2DUvRect((float)region.U0, (float)region.V0, (float)region.U1, (float)region.V1);
        var rect = getLayout().UiRect(bounds);
        context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
            rect, uv, painterlyResources.Get(village.Texture(pose)), Native2DTint.White)));
    }
}
