using Aurelian.Games;
using Xunit;

namespace Aurelian.Games.Tests;

public sealed class BuiltinGameShaderTests
{
    [Fact]
    public void LocalCacheReusesBothPipelinesAndRepairsDamageWithoutRelaxingDeploymentPacks()
    {
        using var folder = new TemporaryShaderCache();
        const string graphics = "ToneMap3D.v.ts";
        const string compute = "VisibilityScan3D.v.ts";
        var bake = GameAssets.WithShaderCache(folder.Path);
        var expected = bake.Shader(graphics);
        var bytes = bake.ComputeShader(compute);
        Assert.Equal(2, bake.ShaderCompilations);

        var warm = GameAssets.WithShaderCache(folder.Path);
        Assert.Equal(expected.VdMirSha256, warm.Shader(graphics).VdMirSha256);
        Assert.Equal(bytes, warm.ComputeShader(compute));
        Assert.Equal(2, warm.ShaderCacheHits);
        Assert.Equal(0, warm.ShaderCompilations);

        var pack = Assert.Single(Directory.GetDirectories(folder.Path));
        File.WriteAllText(Path.Combine(pack, graphics + ".json"), "{}");
        File.WriteAllText(Path.Combine(pack, compute + ".compute.json"), "{");
        Assert.Throws<InvalidDataException>(() => new GameAssets(pack).Shader(graphics));
        var repair = GameAssets.WithShaderCache(folder.Path);
        Assert.Equal(expected.VdMirSha256, repair.Shader(graphics).VdMirSha256);
        Assert.Equal(bytes, repair.ComputeShader(compute));
        Assert.Equal(2, repair.ShaderCompilations);
        Assert.Equal(expected.VdMirSha256, new GameAssets(pack).Shader(graphics).VdMirSha256);
    }

    private sealed class TemporaryShaderCache : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("mountain-pass-").FullName;

        public void Dispose()
        {
            Directory.Delete(Path, recursive: true);
        }
    }

    [Fact]
    public void GameAssetsCompileAndCacheEngineSourcesWithoutEmbeddingTheirOwnShaderCopies()
    {
        var assets = new GameAssets();
        var graphics = assets.Shader("SurfaceResolve3D.v.ts");
        Assert.Same(graphics, assets.Shader("SurfaceResolve3D.v.ts"));
        byte[] rayQuery = assets.ComputeShader("RayQuery.v.ts");
        Assert.NotEmpty(rayQuery);
        Assert.Same(rayQuery, assets.ComputeShader("RayQuery.v.ts"));
        Assert.DoesNotContain(typeof(GameAssets).Assembly.GetManifestResourceNames(),
            name => name.EndsWith(".v.ts", StringComparison.Ordinal));
    }

    [Fact]
    public void GameAssetRequestsRejectSharedModulesAndMismatchedPipelineKindsBeforeCompilation()
    {
        var assets = new GameAssets();
        Assert.StartsWith("AUR-SHADER-LIBRARY-003:", Assert.Throws<ArgumentException>(() => assets.Shader("Lighting3D.v.ts")).Message);
        Assert.StartsWith("AUR-SHADER-LIBRARY-003:", Assert.Throws<ArgumentException>(() => assets.ComputeShader("ToneMap3D.v.ts")).Message);
    }
}
