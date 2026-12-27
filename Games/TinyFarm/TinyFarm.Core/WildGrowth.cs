namespace TinyFarm.Core;

public enum WildStage { Dormant, Frozen, Hot, Dry, Resting, Ready, Flush }

/// <summary>Reconstruct the last showers from the same dates used to water farm plots.</summary>
public readonly record struct WildWeather(int Temperature, int Moisture, bool AfterRain)
{
    public static WildWeather At(SceneId scene, int day)
    {
        var season = TinyFarmCalendar.Date(day).Season;
        bool wood = scene == TinyFarmWoodland.Wood;
        bool bank = scene == TinyFarmSceneIds.Riverside;
        int temperature = season switch
        {
            FarmSeason.Summer => 26,
            FarmSeason.Autumn => 12,
            FarmSeason.Winter => 3,
            _ => 14
        };
        if (wood)
        {
            temperature -= 2;
        }
        if (TinyFarmCalendar.Rains(day))
        {
            temperature -= 4;
        }

        // Stream banks never dry out. Shade keeps the rain for two extra mornings.
        // Snow locks the ground on the day it falls, then feeds the next thaw.
        int floor = bank ? 2 : 1;
        int wetDays = wood ? 5 : 3;
        if (season == FarmSeason.Summer)
        {
            wetDays--;
            if (!wood && !bank)
            {
                floor = 0;
            }
        }
        int moisture = floor;
        for (int age = 0; age < wetDays && day > age; age++)
        {
            if (TinyFarmCalendar.Rains(day - age))
            {
                moisture = Math.Max(floor, wetDays - age);
                break;
            }
        }
        return new WildWeather(temperature, moisture, day > 1 && TinyFarmCalendar.Rains(day - 1));
    }
}

public readonly record struct WildGrowth(WildStage Stage, int Pressure)
{
    // Picking on back-to-back mornings leaves two mornings of stubble.
    public const int PickCost = 3;
    public const int MaxPressure = 2 * PickCost - 1;

    public int Yield => Stage switch
    {
        WildStage.Flush => 2,
        WildStage.Ready => 1,
        _ => 0
    };

    public ForageNodeAvailability Availability => Yield > 0
        ? ForageNodeAvailability.Available : ForageNodeAvailability.Depleted;

    public static WildGrowth Observe(TinyFarmState state, WildPatch patch) =>
        At(patch, TinyFarmCalendar.FarmDay(state.Minute), state.ForageNode(patch.Node.Id).Pressure);

    public bool DoublesTomorrow(WildPatch patch, int day) =>
        Stage == WildStage.Ready && At(patch, day + 1, Math.Max(0, Pressure - 1)).Stage == WildStage.Flush;

    public static WildGrowth At(WildPatch patch, int day, int pressure)
    {
        if (!patch.GrowsIn(TinyFarmCalendar.Date(day).Season))
        {
            return new(WildStage.Dormant, pressure);
        }
        if (pressure >= PickCost)
        {
            return new(WildStage.Resting, pressure);
        }
        var weather = WildWeather.At(patch.Node.Scene, day);
        if (weather.Temperature < 0)
        {
            return new(WildStage.Frozen, pressure);
        }
        if (weather.Temperature > patch.MaxHeat)
        {
            return new(WildStage.Hot, pressure);
        }
        if (weather.Moisture < patch.Moisture)
        {
            return new(WildStage.Dry, pressure);
        }
        bool flush = weather.AfterRain && pressure == 0;
        return new(flush ? WildStage.Flush : WildStage.Ready, pressure);
    }
}
