using TinyFarm.Native;
using Xunit;

namespace TinyFarm.Core.Tests;

public sealed class TinyFarmLightingTests
{
    [Theory]
    [InlineData("SeasonalMeadow.v.ts")]
    [InlineData("Atmosphere.v.ts")]
    public void WorldShadersCompile(string name)
    {
        TinyFarmShaders.Compile(Path.Combine(AppContext.BaseDirectory, "Assets", "Shaders", name));
    }

    [Theory]
    [InlineData(1, FarmSeason.Spring)]
    [InlineData(29, FarmSeason.Summer)]
    [InlineData(57, FarmSeason.Autumn)]
    [InlineData(85, FarmSeason.Winter)]
    public void LightFollowsFarmDawn(int day, FarmSeason season)
    {
        int start = (day - 1) * 1440;
        var dawn = TinyFarmLight.At(start + TinyFarmCalendar.Dawn);
        Assert.Equal(season, dawn.Season);
        Assert.Equal(TinyFarmCalendar.Rains(day), dawn.Wet);
        for (int minute = 0; minute < 1440; minute++)
        {
            var light = TinyFarmLight.At(start + TinyFarmCalendar.Dawn + minute);
            Assert.InRange(light.WindowGlow, 0f, 1f);
        }
        Assert.Equal(0f, TinyFarmLight.At(start + 720).Night);
        Assert.Equal(1f, TinyFarmLight.At(start + 1319).Night);
        Assert.Equal(season, TinyFarmLight.At(start + 28 * 1440 + 359).Season);
    }
}
