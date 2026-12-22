using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace Aurelian.Games.Tests;

public sealed class MountainPassTests
{
    private static string Summit => Path.Combine(AppContext.BaseDirectory, "Routes", "summit.json");

    [Fact]
    public void TourChangesTreesTerrainAndDrivingRouteAndReturnsToSummit()
    {
        var first = ForestClearing.RoutePack.Load(Summit);
        var second = ForestClearing.RoutePack.Load(first.Next!);
        Assert.Equal(Summit, second.Next);
        Assert.NotEqual(first.Name, second.Name);
        Assert.NotEqual(first.Seed, second.Seed);
        Assert.False(first.Trees.SequenceEqual(second.Trees));
        Assert.NotEqual(first.RidgeHeight, second.RidgeHeight);
        Assert.NotEqual(File.ReadAllText(first.Road), File.ReadAllText(second.Road));
        Assert.NotEqual(File.ReadAllText(first.Surfaces), File.ReadAllText(second.Surfaces));
    }

    [Fact]
    public void CopyUsesLocalFilesAndFeathersTreesOutsideTheClearing()
    {
        var folder = Directory.CreateTempSubdirectory("mountain-pass-");
        try
        {
            var path = Path.Combine(folder.FullName, "copy.json");
            var copy = ForestClearing.RoutePack.Load(Summit) with
            {
                Road = "route.json",
                Surfaces = "surface.json",
                Trees = ["spruce"],
                TreeCatalog = "woodland/trees.toml",
                Clearings = [[100, 200]],
                Next = null,
            };
            File.WriteAllText(path, JsonSerializer.Serialize(copy));
            var loaded = ForestClearing.RoutePack.Load(path);
            Assert.Equal(Path.Combine(folder.FullName, "route.json"), loaded.Road);
            Assert.Equal(Path.Combine(folder.FullName, "surface.json"), loaded.Surfaces);
            Assert.Null(loaded.Next);
            Assert.Equal(Path.Combine(folder.FullName, "woodland", "trees.toml"), loaded.TreeCatalog);
            Assert.Equal("spruce", Assert.Single(loaded.Trees));
            Assert.Equal(0, loaded.Opening(50));
            Assert.Equal(.5f, loaded.Opening(79));
            Assert.Equal(1, loaded.Opening(150));
            Assert.Equal(.5f, loaded.Opening(221));
            Assert.Equal(0, loaded.Opening(250));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("Trees", "[]")]
    [InlineData("Trees", "[\"unknown\"]")]
    [InlineData("Clearings", "[[18, 12]]")]
    [InlineData("Density", "1.2")]
    [InlineData("Sun", "[0, 0, 0]")]
    [InlineData("GrassColor", "[1, 0]")]
    [InlineData("Road", "\"\"")]
    public void InvalidRouteDataFailsBeforeGraphicsStartup(string field, string value)
    {
        var data = JsonNode.Parse(File.ReadAllText(Summit))!;
        data[field] = JsonNode.Parse(value);
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, data.ToJsonString());
            Assert.Throws<InvalidDataException>(() => ForestClearing.RoutePack.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
