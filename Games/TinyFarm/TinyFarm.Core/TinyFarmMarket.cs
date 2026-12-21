namespace TinyFarm.Core;

/// <summary>One premium crop for each week of the calendar. Prices are fixed at pickup.</summary>
public static class TinyFarmMarket
{
    private static readonly string[] Requests =
    [
        "radish", "cabbage", "carrot", "turnip",
        "eggplant", "radish", "eggplant", "cabbage",
        "carrot", "radish", "turnip", "carrot",
        "spinach", "turnip", "spinach", "eggplant"
    ];

    public static int NextPickup(TinyFarmState state)
    {
        return state.Day + (state.Minute % 1440 < TinyFarmContainers.CollectionMinute ? 0 : 1);
    }

    public static int NextWeek(int pickupDay) => (pickupDay - 1) / 7 * 7 + 8;

    public static ProductId Featured(int pickupDay)
    {
        int week = (pickupDay - 1) % TinyFarmCalendar.YearLength / 7;
        return new ProductId(Requests[week]);
    }

    public static int Price(ItemDefinition item, int pickupDay)
    {
        return item.Id == Featured(pickupDay) ? item.SellPrice + item.SellPrice / 2 : item.SellPrice;
    }

    public static int PickupPrice(TinyFarmState state, ItemDefinition item, int pickupDay) =>
        Price(item, pickupDay) + TinyFarmHarbour.KitchenBonus(state, item.Id);

    public static int NextPrice(TinyFarmState state, ItemDefinition item)
    {
        return state.Version >= TinyFarmState.EconomySaveVersion ? PickupPrice(state, item, NextPickup(state)) : item.SellPrice;
    }

    // Sow now, water daily, pick and ship before 09:00 on each harvest morning.
    public static CropReturn Forecast(TinyFarmDefinitions definitions, CropDefinition crop, int today, int seedLevel = 1)
    {
        int day = today;
        int first = 0;
        int revenue = 0;
        ItemDefinition product = definitions.Item(crop.HarvestItemId);
        for (int pick = 0; pick < crop.Picks; pick++)
        {
            day = TinyFarmCalendar.HarvestDay(crop, pick == 0 ? 0 : crop.RegrowthStart, day,
                TinyFarmFields.SeedBonus(seedLevel));
            if (pick == 0)
            {
                first = day;
            }
            revenue += Price(product, day) * TinyFarmFields.Yield(crop, seedLevel);
        }
        int cost = definitions.Item(crop.SeedItemId).BuyPrice;
        return new CropReturn(first, day, revenue - cost);
    }
}

public readonly record struct CropReturn(int FirstDay, int LastDay, int NetCoins);
