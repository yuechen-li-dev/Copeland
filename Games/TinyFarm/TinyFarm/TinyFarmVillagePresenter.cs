using Aurelian.GameWorld2D;
using Aurelian.Graphics.Vulkan.Native2D;
using Aurelian.NativeComposition;
using Aurelian.Spatial2D;
using TinyFarm.Core;

namespace TinyFarm.Native;

internal sealed partial class TinyFarmWorldPresenter
{
    private static readonly (float X, float Y)[] Lamps =
    [
        (1.57f, 6.14f), (6.93f, 5.13f), (13.76f, 5.16f), (18.74f, 6.07f),
        (6.46f, 11.55f), (12.62f, 11.55f), (14.66f, 11.29f)
    ];

    private void PresentVillageGround(NativeLayerFrameContext context, TinyFarmFrame frame)
    {
        if (frame.ActiveScene == TinyFarmSceneIds.Town)
        {
            var paving = meadowResources.Resolve(village.Paving);
            var square = new Native2DRect(left - .5f * scale, top - .5f * scale,
                (frame.SceneWidth + 1) * scale, (frame.SceneHeight + 1) * scale);
            context.Present(meadow, pass => pass.SubmitQuad(new NativeQuadSubmission(
                square, new Native2DUvRect(2, 0, 3, 1), paving, light.MeadowWeights)));
            return;
        }

        bool lower = frame.ActiveScene == TinyFarmSceneIds.GeneralStore || frame.ActiveScene == TinyFarmSceneIds.Mill;
        bool right = frame.ActiveScene == TinyFarmSceneIds.Chapel || frame.ActiveScene == TinyFarmSceneIds.Mill;
        float u = right ? .5f : 0;
        float v = lower ? .5f : 0;
        var room = new Native2DUvRect(u + .002f, v + .002f, u + .498f, v + .498f);
        var sheet = village.Rooms;
        if (frame.ActiveScene == TinyFarmLane.Orchard.Home || frame.ActiveScene == TinyFarmLane.Harbour.Home)
        {
            sheet = village.Cottages;
            v = frame.ActiveScene == TinyFarmLane.Orchard.Home ? 0 : .5f;
            room = new Native2DUvRect(.002f, v + .002f, .998f, v + .498f);
        }
        if (frame.ActiveScene == TinyFarmProvisioner.Shop)
        {
            sheet = village.Provisions;
            room = new Native2DUvRect(0, 0, 1, 1);
        }
        var floor = new Native2DRect(left, top, frame.SceneWidth * scale, frame.SceneHeight * scale);
        context.Present(painterly, pass => pass.SubmitQuad(new NativeQuadSubmission(
            floor, room, painterlyResources.Get(sheet.Id), Native2DTint.White)));
    }

    private void AddTableDecorations(SceneId? scene, TimeSpan elapsed)
    {
        int day = TinyFarmCommerce.Today(game.State);
        foreach (var special in TinyFarmTable.OnMenu(game.State))
        {
            bool tomato = special.Crop == TinyFarmExchange.Tomato;
            var line = TinyFarmTable.Line(game.State, special.Crop);
            string shelf = special.Crop.Value + "-shelf";
            if (scene == TinyFarmSceneIds.Tavern)
            {
                VillageProp(shelf, shelf, tomato ? 8.55 : 1.2, 4.55, elapsed, size: .81);
            }
            if (!TinyFarmTable.Established(line, day))
            {
                continue;
            }
            if (scene == TinyFarmSceneIds.Town)
            {
                string bed = special.Crop.Value + "-bed";
                VillageProp(bed, bed, tomato ? 12.25 : 7.75, 5.17, elapsed);
            }
            if (scene == TinyFarmSceneIds.Residence || scene == TinyFarmSceneIds.GeneralStore)
            {
                VillageProp(shelf, shelf, tomato ? 8.45 : 1.45, 3.35, elapsed, size: .82);
            }
        }
    }

    private void AddVillageSprites(TinyFarmFrame frame, TimeSpan elapsed)
    {
        if (TinyFarmGuild.Enabled(game.State))
        {
            AddGuildSprites(frame.ActiveScene, elapsed);
        }
        if (frame.ActiveScene == TinyFarmCellar.Room)
        {
            if (TinyFarmBrewing.Enabled(game.State))
            {
                VillageProp("brew-door", "brew-door", 12.5, 4.45, elapsed, depth: 3.5);
            }
            if (TinyFarmMaster.Enabled(game.State))
            {
                VillageProp("ice-door", "ice-door", 2.5, 4.45, elapsed, depth: 3.5);
            }
            AddCrocks(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmMaster.Room)
        {
            AddWorkshop(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmBrewing.Room)
        {
            if (TinyFarmVine.Enabled(game.State))
            {
                VillageProp("press", "fruit-press", 2.5, 4.77, elapsed, depth: 3.6);
                if (TinyFarmVine.Progress(game.State).Jar is not null)
                {
                    VillageProp("souring", "vinegar", 3.33, 4.9, elapsed, depth: 3.7);
                }
            }
            if (TinyFarmVault.Enabled(game.State))
            {
                VillageProp("vault-door", "vault-door", 12.5, 4.45, elapsed, depth: 3.5);
            }
            AddVats(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmVault.Room)
        {
            AddVault(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Residence && TinyFarmCellar.Enabled(game.State))
        {
            VillageProp("cellar-hatch", "hatch", 9.5, 5.04, elapsed, depth: 3.5);
        }
        if (frame.ActiveScene is SceneId scene && TinyFarmWild.Enabled(game.State))
        {
            AddWildPatches(scene, elapsed);
        }
        if (frame.ActiveScene == TinyFarmWoodland.Wood)
        {
            if (!TinyFarmWild.OnFoot(game.State))
            {
                AddWoodland(elapsed);
            }
            return;
        }
        if (frame.ActiveScene == TinyFarmNursery.Common)
        {
            AddCommon(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmWool.Green)
        {
            AddGreen(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmBarn.Yard)
        {
            AddBarnyard(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmPasture.Meadow)
        {
            AddPasture(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmVine.Room)
        {
            AddOrchard(elapsed);
            return;
        }
        AddTableDecorations(frame.ActiveScene, elapsed);
        if (frame.ActiveScene == TinyFarmFerry.Landing)
        {
            AddLanding(elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Farm)
        {
            if (TinyFarmPasture.Enabled(game.State))
            {
                bool open = game.State.Slice?.Pasture is { Gate: > 0 };
                VillageProp("pasture", open ? "gate-open" : "gate-ruin", 2.5, 7.85, elapsed);
            }
            if (TinyFarmGlass.Open(game.State))
            {
                VillageProp("conservatory", "glasshouse", 12.63, 4.43, elapsed);
            }
            if (TinyFarmVine.Enabled(game.State))
            {
                VillageProp("vine-gate", "vine-gate", 16.35, 3.95, elapsed, depth: 3.48);
            }
            VillageProp("lane", "sign", 16.88, 8.75, elapsed);
            AddTuft("lane-flowers", 17.26, 8.8, elapsed, .83, false);
            return;
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Overworld)
        {
            VillageProp("woods", "sign", 10.77, 4.66, elapsed);
            VillageProp("river-road", "river-sign", 19.15, 8.8, elapsed);
            return;
        }
        if (frame.ActiveScene == TinyFarmSceneIds.GeneralStore)
        {
            VillageProp("scales", "shop-counter", 5.5, 3.05, elapsed);
            return;
        }
        if (frame.ActiveScene != TinyFarmSceneIds.Town)
        {
            return;
        }

        if (TinyFarmFeast.SetUp(game.State))
        {
            VillageProp("banquet", "supper", 4.5, 7.52, elapsed);
            VillageProp("guest-amaru", "Amaru", 2.86, 6.24, elapsed);
            int seat = 0;
            foreach (var visitor in TinyFarmFeast.Visitors(game.State.Slice!.Feast!.Ports))
            {
                string pose = "specialist-" + (int)visitor;
                VillageProp("guest-" + pose, pose, 4 + seat * 1.08, 6.24, elapsed);
                seat++;
            }
            string swag = "swag-" + TinyFarmCalendar.Date(TinyFarmCommerce.Today(game.State)).Season;
            VillageProp("supper-swag", swag, 3.5, 3.53, elapsed, depth: 4.62);
        }
        AddGrove(frame, elapsed);
        AddTree("grove-tavern", 6.76, 1.76, elapsed, 1.18);
        AddTree("grove-chapel", 13.92, 1.43, elapsed, 1.27);
        AddTree("grove-belfry", 12.96, .72, elapsed, .89);
        AddTree("grove-west-wall", .39, 1.71, elapsed, 1.04);
        AddTree("grove-west-gate", -.59, 5.49, elapsed, 1.09);
        AddTree("grove-west", -.45, 11.8, elapsed, 1.33);
        AddTree("grove-southwest", 1.13, 14.42, elapsed, 1.23);
        AddTree("grove-southeast", 19.32, 15.43, elapsed, 1.2);
        if (TinyFarmLane.Enabled(game.State))
        {
            AddLaneSprites(elapsed);
        }
        else
        {
            AddTree("grove-mill", 20.68, 8.8, elapsed, 1.4);
        }
        AddTree("grove-shop", 20.57, 4.23, elapsed, 1.22);
        VillageProp("lane-home", "sign", .87, 6.92, elapsed, mirror: true);

        foreach (var item in frame.SceneObjects ?? [])
        {
            string id = item.Id.Value;
            double x = item.Position.X + item.Width / 2.0;
            double y = item.Position.Y + item.Height;
            if (id.EndsWith("-wall", StringComparison.Ordinal))
            {
                if (id == "mill-wall")
                {
                    x -= 1;
                }
                string pose = light.Snow ? "snow-" + id : id;
                VillageProp(id, pose, x, y + .37, elapsed);
                AddTuft(id + "-left", x - 1.84, y + .32, elapsed, 1.52, false);
                AddTuft(id + "-right", x + 1.76, y + .33, elapsed, 1.2, true);
            }
            else if (id is "market-stall" or "well")
            {
                VillageProp(id, id, x, y + .12, elapsed);
            }
            else if (id == "rose-bed")
            {
                VillageProp(id, light.Snow ? "snow-roses" : "roses", x, y + .1, elapsed);
            }
        }
        if (SquareDressed())
        {
            AddFestivalTrim(elapsed);
        }
        for (int i = 0; i < Lamps.Length; i++)
        {
            var (x, y) = Lamps[i];
            VillageProp("light-" + i, "lamp", x, y, elapsed, mirror: i % 2 == 1);
            AddTuft("light-bed-" + i, x, y + .06, elapsed, 1.12, i % 2 == 0);
        }
    }

    private static readonly double[] LaneLamps = [21.35, 28, 34.45];

    private void AddLaneSprites(TimeSpan elapsed)
    {
        if (TinyFarmFerry.Enabled(game.State))
        {
            VillageProp("ferry-road", "sign", 34.37, 7.45, elapsed);
            VillageProp("ferry-marker", "ferry", 34.43, 6.56, elapsed, size: .16);
        }
        AddTree("lane-elms", 28, 3.85, elapsed, 1.32);
        AddTree("lane-wall", 34.95, 4.66, elapsed, 1.41);
        AddTree("lane-south", 27.97, 13.83, elapsed, 1.11);
        AddTree("lane-east", 35.61, 13.3, elapsed, 1.12);
        AddTree("lane-mill", 20.52, 13.67, elapsed, 1.18);
        VillageProp("east-sign", "sign", 20.72, 6.26, elapsed);
        for (int i = 0; i < LaneLamps.Length; i++)
        {
            VillageProp("lane-light-" + i, "lamp", LaneLamps[i], 5.76, elapsed);
            AddTuft("lane-lilies-" + i, LaneLamps[i], 5.89, elapsed, .86, true);
        }
        string season = light.Snow ? "snow-" : "";
        foreach (var house in TinyFarmLane.Houses)
        {
            double x = house == TinyFarmLane.Orchard ? 24.5 : 31.5;
            string key = house.Resident.Value;
            var plan = TinyFarmLane.Work(game.State, house);
            string pose = plan is null ? "boarded" : "frame";
            if (plan is not null && TinyFarmLane.MovedIn(game.State, house))
            {
                pose = key + "-house";
                VillageProp(key + "-yard", season + plan.Project, x, 10.12, elapsed);
            }
            else
            {
                VillageProp(key + "-bed", season + "roses", x, 10.05, elapsed, size: .66);
            }
            VillageProp(key, season + pose, x, 5.28, elapsed);
            AddTuft(key + "-west", x - 2, 5.44, elapsed, 1.46, false);
            AddTuft(key + "-east", x + 1.91, 5.34, elapsed, 1.28, true);
            AddTuft(key + "-bank", x + 1.48, 10.22, elapsed, .91, false);
        }
    }

    private bool SquareDressed()
    {
        int date = TinyFarmCalendar.Date(TinyFarmFair.Today(game.State)).Day;
        return TinyFarmFestival.InSquare(game.State) && (date == TinyFarmFair.ShowDay - 1 || TinyFarmFair.Open(game.State));
    }

    private void AddFestivalTrim(TimeSpan elapsed)
    {
        var season = TinyFarmCalendar.Date(TinyFarmFair.Today(game.State)).Season;
        string swag = "swag-" + season;
        string tub = "tub-" + season;
        foreach (var (name, x) in new[] { ("inn", 3.5), ("chapel", 10.5), ("shop", 17.5) })
        {
            VillageProp("bunting-" + name, swag, x, 3.53, elapsed, depth: 4.62);
        }
        VillageProp("bunting-mill", swag, 16.5, 10.36, elapsed, depth: 11.58);
        VillageProp("bunting-stall", swag, 4.5, 8.64, elapsed, depth: 10.18, size: .74);
        for (int i = 0; i < Lamps.Length; i++)
        {
            var (x, y) = Lamps[i];
            VillageProp("festival-tub-" + i, tub, x - .12, y + .24, elapsed);
        }
        if (TinyFarmFair.Open(game.State))
        {
            VillageProp("long-table", "feast", 4.22, 7.02, elapsed);
            AddVintagePrizes(elapsed);
            AddShow(elapsed);
            if (game.State.Minute % 1440 >= TinyFarmFestival.Dusk)
            {
                float time = game.State.Slice!.Tick / 60f;
                for (int i = 0; i < BoatCount; i++)
                {
                    var (x, y) = BoatPosition(time, i);
                    VillageProp("boat-" + i, "boat", x, y + .20f, elapsed, depth: 8.15 + y * .001);
                }
            }
        }
        VillageProp("west-blooms", tub, 9.08, 8.22, elapsed, size: .81);
        VillageProp("east-blooms", tub, 10.92, 8.22, elapsed, mirror: true, size: .81);
        VillageProp("stall-blooms", tub, 3.28, 10.28, elapsed);
    }

    private void AddVintagePrizes(TimeSpan elapsed)
    {
        if (game.State.Slice?.Grand is not { } book)
        {
            return;
        }
        int today = TinyFarmFair.Today(game.State);
        foreach (var row in book.Album)
        {
            if (row.Day != today)
            {
                break;
            }
            if (row.Page is GrandPage.Garden or GrandPage.Cellar)
            {
                int medal = (int)TinyFarmGrand.Medal(row.Entry, row.Day) - 1;
                double x = row.Page == GrandPage.Garden ? 4.05 : 4.95;
                VillageProp("ribbon-" + row.Page, "prize-" + medal, x, 9.17, elapsed, depth: 10.19, size: .73);
            }
            else if (row.Page == GrandPage.Toast)
            {
                VillageProp("raised-glasses", "prize-5", 4.22, 6.50, elapsed, depth: 7.05, size: .72);
            }
        }
    }

    private void VillageProp(string id, string pose, double x, double y, TimeSpan elapsed, bool mirror = false,
        double? depth = null, double size = 1)
    {
        worldSpriteScratch.Add(new WorldSprite(new WorldPresentationId("village-" + id),
            new WorldPoint2(x, y), village.Texture(pose), pose, null, elapsed, mirror, size,
            Native2DTint.White, WorldSpriteLayer.Actors, depth ?? y, false));
    }

    private const int BoatCount = 5;

    private static (float X, float Y) BoatPosition(float time, int index)
    {
        float phase = time * .26f + MathF.Tau * index / BoatCount;
        return (10 + .88f * MathF.Cos(phase), 6.98f + .27f * MathF.Sin(phase));
    }

    private void FestivalLights(VulkanOrderedQuadRenderer pass, float time)
    {
        // Little lights orbit the basin. A wish sets a second stream of sparks adrift.
        string? wish = game.Celebration.Wish;
        Native2DTint halo = wish switch
        {
            "river" => new(.14f, .85f, 1, .68f),
            "roots" => new(1, .33f, .48f, .65f),
            _ => new(1, .53f, .09f, .69f)
        };
        for (int i = 0; i < BoatCount; i++)
        {
            var (x, y) = BoatPosition(time, i);
            Pool(pass, x, y, .76f, .69f, halo);
            Pool(pass, x, y, .17f, .21f, new Native2DTint(1, .94f, .55f, .86f));
        }
        if (wish is null)
        {
            return;
        }
        for (int i = 0; i < 38; i++)
        {
            float age = (time * .08f + i * .618f) % 1;
            float x = 10 + (1 + 10 * age) * MathF.Cos(i * 2.4f) + .33f * MathF.Sin(time + i);
            float y = 7.1f - 6.75f * age + .48f * MathF.Sin(i);
            float size = .25f * MathF.Sin(MathF.PI * age);
            Pool(pass, x, y, size * 2, size * 2, halo);
            Pool(pass, x, y, size * .35f, size * .54f, new Native2DTint(1, .94f, .67f, .94f));
        }
    }

    private void VillageLights(VulkanOrderedQuadRenderer pass, TinyFarmFrame frame, float time)
    {
        if (frame.ActiveScene == TinyFarmGuild.Yard)
        {
            var book = TinyFarmGuild.Progress(game.State);
            int day = TinyFarmCommerce.Today(game.State);
            float glow = .17f + .03f * MathF.Sin(time * 5);
            var tint = new Native2DTint(1, .46f, .13f, glow);
            if (book.Alder == day)
            {
                Pool(pass, 4, 5.72f, 2.8f, 1.6f, tint);
            }
            if (book.Oak > 0 && book.Oak + 2 > day)
            {
                Pool(pass, 12, 5.72f, 2.8f, 1.6f, tint);
            }
            return;
        }
        if (frame.ActiveScene == TinyFarmCellar.Room)
        {
            CellarLights(pass, time);
            return;
        }
        if (frame.ActiveScene == TinyFarmBrewing.Room)
        {
            BrewhouseLights(pass, time);
            return;
        }
        if (frame.ActiveScene == TinyFarmVault.Room)
        {
            VaultLights(pass, time);
            return;
        }
        if (frame.ActiveScene == TinyFarmMaster.Room)
        {
            ChamberLights(pass, time);
            return;
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Farm && TinyFarmGlass.Open(game.State))
        {
            float warmth = .045f + .33f * light.Night;
            Pool(pass, 12.63f, 4.65f, 3.2f, 1.48f, new Native2DTint(1, .58f, .17f, warmth));
            Pool(pass, 12.63f, 2.95f, 2.4f, 1.75f, new Native2DTint(1, .79f, .31f, warmth));
            Pool(pass, 11.45f, 3.82f, 1.66f, .98f, new Native2DTint(1, .73f, .28f, warmth));
            Pool(pass, 13.81f, 3.82f, 1.66f, .98f, new Native2DTint(1, .73f, .28f, warmth));
            return;
        }
        if (frame.ActiveScene == TinyFarmFerry.Landing)
        {
            LandingLights(pass, time);
            return;
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Tavern)
        {
            float size = 4.2f + .26f * MathF.Sin(time * 7);
            Pool(pass, 1.98f, 2.04f, size, size, new Native2DTint(1, .45f, .07f, .42f));
        }
        if (frame.ActiveScene == TinyFarmSceneIds.Chapel)
        {
            Pool(pass, 5.5f, 2, 6, 4, new Native2DTint(.43f, .77f, 1, .22f));
        }
        if (frame.ActiveScene != TinyFarmSceneIds.Town)
        {
            return;
        }
        if (TinyFarmFestival.Playing(game.State) && game.State.Minute % 1440 >= TinyFarmFestival.Dusk)
        {
            FestivalLights(pass, time);
        }
        float power = .14f + .86f * light.Night;
        foreach (var (x, y) in Lamps)
        {
            Pool(pass, x, y, 3.54f, 1.52f, new Native2DTint(1, .58f, .17f, .32f * power));
            Pool(pass, x, y - 1.83f, 2.98f, 3.03f, new Native2DTint(1, .47f, .09f, .41f * power));
            Pool(pass, x, y - 1.83f, .55f, .66f, new Native2DTint(1, .91f, .42f, .86f * power));
        }
        foreach (var item in frame.SceneObjects ?? [])
        {
            if (item.Kind == SceneObjectKind.Portal && item.Id.Value.EndsWith("-entrance", StringComparison.Ordinal))
            {
                if (item.Id.Value == "iona-entrance" && !TinyFarmLane.MovedIn(game.State, TinyFarmLane.Orchard)
                    || item.Id.Value == "corin-entrance" && !TinyFarmLane.MovedIn(game.State, TinyFarmLane.Harbour))
                {
                    continue;
                }
                float x = item.Position.X + .5f;
                float y = item.Position.Y;
                Pool(pass, x, y + .55f, 4.75f, 2.26f, new Native2DTint(1, .59f, .14f, .4f * power));
                for (int side = -1; side <= 1; side += 2)
                {
                    Pool(pass, x + side * .69f, y - .85f, 1.35f, 1.44f, new Native2DTint(1, .63f, .16f, .66f * power));
                }
            }
        }
        if (TinyFarmLane.Enabled(game.State))
        {
            foreach (float x in LaneLamps)
            {
                Pool(pass, x, 3.94f, 2.98f, 3.03f, new Native2DTint(1, .47f, .09f, .41f * power));
                Pool(pass, x, 3.94f, .55f, .66f, new Native2DTint(1, .91f, .42f, .86f * power));
            }
            foreach (var house in TinyFarmLane.Houses)
            {
                if (TinyFarmLane.MovedIn(game.State, house))
                {
                    float x = house == TinyFarmLane.Orchard ? 24.5f : 31.5f;
                    Pool(pass, x, 8.85f, 3.8f, 2.1f, new Native2DTint(1, .59f, .14f, .31f * power));
                }
            }
        }
        Pool(pass, 10, 7.2f, 3.4f, 1.85f, new Native2DTint(.07f, .83f, .89f, .26f * power));
        for (int i = 0; i < 9; i++)
        {
            float age = (i * .39f + time * .8f) % 1;
            float x = 10 + .82f * MathF.Sin(i * 5.87f);
            float y = 6.64f + age * .47f;
            Pool(pass, x, y, .085f, .14f, new Native2DTint(.83f, .99f, 1, .92f));
        }
    }
}
