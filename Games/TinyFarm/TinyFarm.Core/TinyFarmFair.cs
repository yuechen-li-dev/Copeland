namespace TinyFarm.Core;

public sealed record FillRequestIntent(CropId Crop) : GameIntent;
public sealed record DisplayGiantIntent(ItemId Item, bool Show) : GameIntent;
public sealed record EnterFairIntent(ItemId Item) : GameIntent;

public enum FairRibbon { Bronze = 1, Silver, Gold }

public sealed record FairResult(int Day, GiantSpecimen Entry, FairRibbon Ribbon, int Coins);
public sealed record FairProgress(int DeliveryDay = 0, ItemId? Display = null, FairResult? Last = null, int Ribbons = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    FestivalDay? Festival = null);
public sealed record VillageRequest(ActorId Villager, CropId Crop, string Note)
{
    public const int Quantity = 2;

    public int Reward(TinyFarmDefinitions definitions)
    {
        return definitions.Item(definitions.Crop(Crop).HarvestItemId).SellPrice * (Quantity + 1);
    }
}

public readonly record struct FairScore(int Size, int Care, int Rarity)
{
    public int Points => Size + Care + Rarity;
    public FairRibbon Ribbon => Points switch
    {
        >= 110 => FairRibbon.Gold,
        >= 100 => FairRibbon.Silver,
        _ => FairRibbon.Bronze
    };

    public int Bonus => 10 * (int)Ribbon;
}

public static class TinyFarmFair
{
    public const int ShowDay = 21;
    public const int Closing = TinyFarmCalendar.Bedtime;

    public static int Today(TinyFarmState state) => TinyFarmCalendar.FarmDay(state.Minute);

    public static int NextShow(TinyFarmState state)
    {
        int day = Today(state);
        int show = day + ShowDay - TinyFarmCalendar.Date(day).Day;
        if (show < day || show == day && !Open(state))
        {
            show += TinyFarmCalendar.SeasonLength;
        }
        return show;
    }

    public static bool Open(TinyFarmState state)
    {
        int time = state.Minute % 1440;
        return TinyFarmCalendar.Date(Today(state)).Day == ShowDay
            && time >= TinyFarmCalendar.Dawn && time < Closing;
    }

    public static bool Delivered(TinyFarmState state)
    {
        int firstDay = Today(state) - TinyFarmCalendar.Date(Today(state)).Day + 1;
        return state.Slice?.Fair?.DeliveryDay >= firstDay;
    }

    public static VillageRequest Request(TinyFarmState state)
    {
        return TinyFarmCalendar.Date(Today(state)).Season switch
        {
            FarmSeason.Spring => new(TinyFarmIds.Mara, new("turnip"), "Small, sweet roots for my spring broth."),
            FarmSeason.Summer => new(TinyFarmIds.Sela, new("eggplant"), "I roast these over coals after market."),
            FarmSeason.Autumn => new(TinyFarmIds.Mara, new("carrot"), "My stew needs a little sweetness."),
            _ => new(TinyFarmIds.Sela, new("spinach"), "Fresh greens sell out by noon!")
        };
    }

    public static FairScore Judge(TinyFarmDefinitions definitions, GiantSpecimen entry, int show)
    {
        // Normalize across species and seed levels so spinach can beat a cabbage.
        int size = entry.Grams * 100 / TinyFarmGiants.StandardGrams(entry.Crop, entry.Level);
        int care = Math.Max(0, 5 - 2 * entry.Care.Dry) + entry.Level - 1;
        CropSeasons seasons = definitions.Crop(entry.Crop).Seasons!;
        bool unusual = seasons.Slow == TinyFarmCalendar.Date(show).Season && entry.Care.SeasonTotal < 0;
        return new FairScore(size, care, unusual ? 10 : 0);
    }

    public static string Mara(GiantSpecimen entry)
    {
        if (entry.Care.Dry > 0)
        {
            return "A dry spell left its mark. Water every day.";
        }
        if (entry.Level > 1)
        {
            return "Fine seed stock. I'd save that line!";
        }
        return "Never missed a watering. Look at that skin!";
    }

    public static string Sela(FairScore score)
    {
        if (score.Rarity > 0)
        {
            return "In this season? Now that's a rarity!";
        }
        if (score.Size >= 105)
        {
            return "I'll need a bigger scale for this one!";
        }
        return score.Size >= 100 ? "A good, solid market weight." : "A little light for its variety.";
    }
}
