namespace TinyFarm.Core;

public enum GlassCrop { Cacao, Vanilla, Pineapple }
public enum GlassAction { Build, Plant, Sun, Tend, Pick, Prepare, Turn, Collect, Make, SpecialCare }
public enum GlassStage { Empty, Rooting, Growing, Flowering, Setting, Ripe }

public sealed record GlassIntent(GlassAction Action, GlassCrop Crop, int Day) : GameIntent;

// A phase only advances to the next hands-on task. Months away cannot kill a plant
// or advance a batch past the point where the player needs to turn it.
public sealed record GlassPlant(int Planted, int Cycle, int Tended = 0, int Light = 0, int Picks = 0,
    bool Special = false);
public sealed record CuringTray(GlassCrop Crop, int Started, int Turned = 0);
public sealed record GlassGarden(int Built, GlassPlant? Cacao = null, GlassPlant? Vanilla = null,
    GlassPlant? Pineapple = null, int SunDay = 0, CuringTray? Tray = null, int FirstSweet = 0)
{
    public GlassPlant? Plant(GlassCrop crop) => crop switch
    {
        GlassCrop.Cacao => Cacao,
        GlassCrop.Vanilla => Vanilla,
        GlassCrop.Pineapple => Pineapple,
        _ => throw new ArgumentOutOfRangeException(nameof(crop))
    };

    public GlassGarden Set(GlassCrop crop, GlassPlant plant) => crop switch
    {
        GlassCrop.Cacao => this with { Cacao = plant },
        GlassCrop.Vanilla => this with { Vanilla = plant },
        GlassCrop.Pineapple => this with { Pineapple = plant },
        _ => throw new ArgumentOutOfRangeException(nameof(crop))
    };
}

public sealed record GlassVariety(string Name, string Start, int Bloom, int Repeat, int Ripen,
    string Care, string Advice, ProductId Raw, string Harvest, int Yield, int Price);
public sealed record GlassTreatment(string Name, ProductId? Supply, int Spirit, int ExtraDays, int ExtraYield);
public sealed record GlassCure(string Method, string Turn, string Story, int First, int Finish,
    ProductId Output, string Name, int Count, int Value);
public sealed record GlassSweet(ProductId Output, string Name, int Value, TinyFarmFoodEffect Food,
    string Story, IReadOnlyList<CookingRecipeInput> Ingredients);

public static class TinyFarmGlass
{
    public const string Prefix = "tinyfarm-glass-gardens-e7;";
    public const int Construction = 48;
    public const int Pockets = 8;
    public static readonly ProductId Chocolate = new("dark-chocolate");

    // Columns of the harvest, curing and confectionery sheet follow GlassCrop.
    public static readonly IReadOnlyList<GlassVariety> Plants =
    [
        new("Cacao", "Pot sapling", 4, 2, 3, "Thin pods",
            "Nima leaves the strongest pods on the trunk. Thin the rest and refill the water wick.",
            new("cacao-pod"), "Cacao pod", 1, 12),
        new("Vanilla", "Train cutting", 3, 2, 2, "Pollinate",
            "Lift the flower's little hood and brush pollen onto the tip. The vine stays on its hoop for the next flush.",
            new("green-vanilla"), "Green vanilla", 2, 7),
        new("Pineapple", "Set crown", 5, 3, 3, "Brace fruit",
            "Brace the heavy flower spike. Keep the side shoot when you cut the fruit. It bears the next pineapple.",
            new("pineapple"), "Pineapple", 1, 14)
    ];

    public static readonly IReadOnlyList<GlassTreatment> Treatments =
    [
        new("Shade cloth", TinyFarmHarbour.Indigo, 2, 1, 1),
        new("Extra bloom", null, 4, 1, 1),
        new("Shell mulch", TinyFarmHarbour.Shell, 2, -2, 0)
    ];

    public static readonly IReadOnlyList<GlassCure> Cures =
    [
        new("Ferment", "Turn beans", "Wrap the pulp in leaves. Turn the beans when warm, then spread them to dry.",
            2, 1, new("cacao-beans"), "Cacao beans", 3, 7),
        new("Sweat pods", "Air pods", "Tuck a green pod into warm cloth overnight. Unwrap it and air it until fragrant.",
            1, 2, new("cured-vanilla"), "Cured vanilla", 1, 16),
        new("Slice fruit", "", "Cut thin rings and leave them in the warm air above the flue until translucent.",
            1, 0, new("pineapple-rings"), "Dried rings", 2, 10)
    ];

    public static readonly IReadOnlyList<GlassSweet> Sweets =
    [
        new(Chocolate, "Dark chocolate", 11, new(3, 7),
            "Lale roasts the beans and grinds them to a glossy paste. Temper a bar on cold marble.",
            [new(Cures[0].Output, 1)]),
        new(new("vanilla-truffles"), "Vanilla truffles", 39, new(10, 18),
            "Split the fragrant pod. Fold the seeds through melted chocolate and roll the soft centres in cocoa.",
            [new(Chocolate, 1), new(Cures[1].Output, 1)]),
        new(new("dipped-rings"), "Dipped rings", 31, new(8, 14),
            "Leave one half of each ring golden. The first bite snaps and the second tastes of sunshine.",
            [new(Chocolate, 1), new(Cures[2].Output, 1)])
    ];

    public static bool Enabled(TinyFarmState state) => TinyFarmFeast.Enabled(state)
        || state.Slice?.Fair is not null
        && state.DefinitionSetId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    public static bool Invited(TinyFarmState state) => Enabled(state) && state.Slice!.Harbour is { Completed: >= 2 };

    public static bool AtHome(TinyFarmState state) =>
        state.CurrentScene == TinyFarmSceneIds.Farm || state.CurrentScene == TinyFarmSceneIds.Residence;

    public static bool Open(TinyFarmState state) =>
        state.Slice?.Glass is { } garden && TinyFarmCommerce.Today(state) > garden.Built;

    public static int BloomDays(GlassCrop crop, GlassPlant plant)
    {
        var variety = Plants[(int)crop];
        return plant.Picks == 0 ? variety.Bloom : variety.Repeat;
    }

    public static int Yield(GlassCrop crop, GlassPlant? plant) =>
        Plants[(int)crop].Yield + (plant is { Special: true } ? Treatments[(int)crop].ExtraYield : 0);

    private static int FastestRipening(GlassCrop crop) =>
        Plants[(int)crop].Ripen + Math.Min(0, Treatments[(int)crop].ExtraDays);

    public static int Due(GlassCrop crop, GlassPlant plant)
    {
        if (plant.Tended == 0)
        {
            return plant.Cycle + BloomDays(crop, plant) - plant.Light;
        }
        return plant.Tended + Plants[(int)crop].Ripen + (plant.Special ? Treatments[(int)crop].ExtraDays : 0);
    }

    public static GlassStage Stage(TinyFarmState state, GlassCrop crop)
    {
        if (state.Slice?.Glass?.Plant(crop) is not { } plant)
        {
            return GlassStage.Empty;
        }
        int day = TinyFarmCommerce.Today(state);
        if (plant.Tended > 0)
        {
            return day >= Due(crop, plant) ? GlassStage.Ripe : GlassStage.Setting;
        }
        if (day >= Due(crop, plant))
        {
            return GlassStage.Flowering;
        }
        if (plant.Picks == 0 && day - plant.Cycle + plant.Light < 2)
        {
            return GlassStage.Rooting;
        }
        return GlassStage.Growing;
    }

    public static bool CanSun(TinyFarmState state, GlassCrop crop) =>
        Stage(state, crop) is GlassStage.Rooting or GlassStage.Growing
        && state.Slice!.Glass!.SunDay != TinyFarmCommerce.Today(state);

    public static int TrayDue(CuringTray tray)
    {
        var cure = Cures[(int)tray.Crop];
        return tray.Turned == 0 ? tray.Started + cure.First : tray.Turned + cure.Finish;
    }

    public static bool NeedsTurn(CuringTray tray) => tray.Turned == 0 && Cures[(int)tray.Crop].Finish > 0;

    public static int Spirit(GlassAction action, GlassCrop crop) => action switch
    {
        GlassAction.SpecialCare => Treatments[(int)crop].Spirit,
        GlassAction.Tend => 2,
        GlassAction.Plant or GlassAction.Sun or GlassAction.Make => 1,
        _ => 0
    };

    public static void Validate(TinyFarmState state)
    {
        if (state.Slice?.Glass is not { } garden)
        {
            return;
        }
        int day = TinyFarmCommerce.Today(state);
        int earliest = TinyFarmExchange.Entry(state, TinyFarmGold.Pepper).Arrived + 2 * TinyFarmFerry.Interval;
        if (!Invited(state) || garden.Built < earliest || garden.Built > day
            || garden.SunDay != 0 && (garden.SunDay <= garden.Built || garden.SunDay > day)
            || garden.FirstSweet != 0 && (garden.Cacao is not { Picks: > 0 }
                || garden.FirstSweet < garden.Cacao.Planted + 8 || garden.FirstSweet > day))
        {
            throw new InvalidDataException("Invalid conservatory history.");
        }
        foreach (var crop in Enum.GetValues<GlassCrop>())
        {
            if (garden.Plant(crop) is not { } plant)
            {
                continue;
            }
            var variety = Plants[(int)crop];
            int bloom = BloomDays(crop, plant);
            int first = plant.Planted + variety.Bloom / 2 + FastestRipening(crop);
            int repeat = variety.Repeat / 2 + FastestRipening(crop);
            int lastLight = plant.Tended == 0 ? day : plant.Tended;
            if (plant.Planted <= garden.Built || plant.Cycle < plant.Planted || plant.Cycle > day
                || plant.Picks < 0 || plant.Picks == 0 && plant.Planted != plant.Cycle
                || plant.Picks > 0 && plant.Cycle < first + (plant.Picks - 1L) * repeat
                || plant.Light < 0 || plant.Light > (bloom + 1) / 2
                || plant.Light > 0 && Math.Min(garden.SunDay, lastLight) - plant.Cycle + 1 < plant.Light
                || plant.Special && plant.Tended == 0
                || plant.Tended != 0 && (plant.Tended < plant.Cycle + bloom - plant.Light || plant.Tended > day))
            {
                throw new InvalidDataException($"Invalid {crop} care history.");
            }
        }
        if (garden.Tray is { } tray)
        {
            if (!Enum.IsDefined(tray.Crop) || garden.Plant(tray.Crop) is not { Picks: > 0 } source
                || tray.Started > day || tray.Started < source.Planted + Plants[(int)tray.Crop].Bloom / 2 + FastestRipening(tray.Crop)
                || tray.Turned != 0 && (Cures[(int)tray.Crop].Finish == 0 || tray.Turned > day
                    || tray.Turned < tray.Started + Cures[(int)tray.Crop].First))
            {
                throw new InvalidDataException("Invalid curing tray.");
            }
        }
    }

    public static VillageCommission? Order(TinyFarmState state, int day)
    {
        int first = state.Slice?.Glass?.FirstSweet ?? 0;
        if (first == 0 || day <= first || (day - first) % 6 != 1)
        {
            return null;
        }
        int index = (day - first) / 6 % Sweets.Count;
        var sweet = Sweets[index];
        string request = index switch
        {
            0 => "Lale says a good bar snaps like a twig. Bring me one for the kitchen and we'll put it to the test.",
            1 => "A box of vanilla truffles for the boat crew. They saved me a place by the stove all winter.",
            _ => "Some chocolate rings for the little ones. They want to know how a pineapple fits under glass."
        };
        return new VillageCommission(TinyFarmFestival.Bram, sweet.Output, 1, sweet.Value + 10,
            request, "I've saved the last piece for the grower who made this possible.");
    }
}
