using System.Security.Cryptography;
using System.Text.Json;
using Aurelian.Rendering.Contracts.Shaders;
using Aurelian.Shaders.Graphics;
using Aurelian.Shaders.Language.External.Dxc;
using Aurelian.Shaders.Library;
using Copeland.TS.Gpu;
using Copeland.TS.Gpu.VdMir;

namespace Aurelian.Games;

/// <summary>Explicit built-in assets and compiled-program cache; no repository paths at runtime.</summary>
public sealed class GameAssets
{
    /// <summary>Authoring operation: import HDR, integrate on the supplied GPU and save once.</summary>
    public Aurelian.Rendering.Contracts.Models.EnvironmentLighting CompileEnvironment(
        Aurelian.Graphics.Vulkan.Device.AurelianVulkanPlant plant, string hdrPath, string artifactPath)
    {
        var source = Aurelian.Assets.Lighting.RadianceEnvironmentImporter.Load(hdrPath);
        var environment = Aurelian.Graphics.Vulkan.Native3D.VulkanEnvironmentCompiler.Compile(
            plant, Shader("EnvironmentCompile3D.v.ts"), source.Width, source.Height, source.Rgba.AsSpan());
        Aurelian.Assets.Lighting.EnvironmentLightingAsset.Save(artifactPath, environment);
        return environment;
    }

    public Aurelian.Rendering.Contracts.Models.EnvironmentLighting LoadEnvironment(string path)
    {
        return Aurelian.Assets.Lighting.EnvironmentLightingAsset.Load(path);
    }
    public Aurelian.Rendering.Contracts.Lighting.StaticDiffuseLighting Lighting(string path, string sceneKey) =>
        Aurelian.Assets.Lighting.StaticDiffuseLightingAsset.Load(path, sceneKey);
    private readonly Dictionary<string, CompiledGraphicsProgram> programs = new(StringComparer.Ordinal);
    private readonly BuiltinComputeShaderCache computePrograms = new();
    private readonly string? graphicsPackDirectory;
    private readonly bool bakeGraphicsPack;
    private bool CacheOnDemand { get; init; }
    private readonly Dictionary<string, byte[]> cachedCompute = new(StringComparer.Ordinal);
    public Action<string>? ShaderProgress { get; set; }
    public int ShaderCacheHits { get; private set; }
    public int ShaderCompilations { get; private set; }

    public GameAssets() { }

    /// <summary>Load an explicit graphics shader pack, or populate it from shader sources.</summary>
    public GameAssets(string graphicsPackDirectory, bool bakeGraphicsPack = false)
    {
        this.graphicsPackDirectory = Path.GetFullPath(graphicsPackDirectory);
        this.bakeGraphicsPack = bakeGraphicsPack;
        if (bakeGraphicsPack)
        {
            Directory.CreateDirectory(this.graphicsPackDirectory);
        }
    }

    /// <summary>Opt-in, rebuildable local cache. Explicit deployment packs remain strict.</summary>
    public static GameAssets WithShaderCache(string root)
    {
        // Built-in sources (including imports) are embedded. A rebuild of any
        // shader/compiler module invalidates the pack, gameplay edits do not.
        var compiler = DxcExecutableResolver.Resolve();
        if (!compiler.Success) return new GameAssets();
        var dxc = new FileInfo(compiler.ExecutablePath!);
        string identity = string.Join('|', typeof(BuiltinShaderLibrary).Module.ModuleVersionId,
            typeof(GpuGraphicsBinder).Module.ModuleVersionId, typeof(VdMirGraphicsBackend).Module.ModuleVersionId,
            typeof(CompiledGraphicsProgram).Module.ModuleVersionId, typeof(GameAssets).Module.ModuleVersionId,
            dxc.FullName, dxc.Length, dxc.LastWriteTimeUtc.Ticks);
        string key = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(identity)));
        string directory = Path.Combine(root, key);
        try
        {
            Directory.CreateDirectory(directory);
            return new GameAssets(directory) { CacheOnDemand = true };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Shader cache unavailable: {error.Message}");
            return new GameAssets();
        }
    }

    private sealed record ComputeEntry(string Name, byte[] Spirv, string Sha256);

    public byte[] ComputeShader(string name)
    {
        // Closed variant names are private to the compute compiler.
        if (!CacheOnDemand || !BuiltinShaderLibrary.Sources.Any(s => s.Name == name && s.Kind == ShaderSourceKind.Compute))
            return computePrograms.Get(name);
        if (cachedCompute.TryGetValue(name, out var cached)) return cached;
        ShaderProgress?.Invoke(name);
        string path = Path.Combine(graphicsPackDirectory!, name + ".compute.json");
        var entry = ReadProgram<ComputeEntry>(path);
        if (entry?.Name == name && entry.Spirv is { Length: >= 20 } &&
            entry.Sha256 == Convert.ToHexString(SHA256.HashData(entry.Spirv)))
        {
            ShaderCacheHits++;
            cachedCompute.Add(name, entry.Spirv);
            return entry.Spirv;
        }
        byte[] bytes = computePrograms.Get(name);
        ShaderCompilations++;
        WriteProgram(path, new ComputeEntry(name, bytes, Convert.ToHexString(SHA256.HashData(bytes))));
        cachedCompute.Add(name, bytes);
        return bytes;
    }

    private T? ReadProgram<T>(string path, Action<T, string>? validate = null) where T : class
    {
        if (CacheOnDemand && !File.Exists(path)) return null;
        try
        {
            using var stream = File.OpenRead(path);
            var program = JsonSerializer.Deserialize<T>(stream)
                ?? throw new InvalidDataException($"Empty shader program in '{path}'.");
            validate?.Invoke(program, path);
            return program;
        }
        catch (Exception error) when (CacheOnDemand &&
            error is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            Console.Error.WriteLine($"Rebuilding shader cache entry {path}: {error.Message}");
            return null;
        }
    }

    public CompiledGraphicsProgram Shader(string name)
    {
        BuiltinShaderLibrary.RequireKind(name, ShaderSourceKind.Graphics);
        if (programs.TryGetValue(name, out CompiledGraphicsProgram? cached))
        {
            return cached;
        }
        ShaderProgress?.Invoke(name);
        string? packPath = graphicsPackDirectory is null ? null : Path.Combine(graphicsPackDirectory, name + ".json");
        if (packPath is not null && !bakeGraphicsPack)
        {
            var packed = ReadProgram<CompiledGraphicsProgram>(packPath, ValidateProgram);
            if (packed != null)
            {
                programs.Add(name, packed);
                ShaderCacheHits++;
                return packed;
            }
        }
        IReadOnlyList<GpuSourceFile> sources = BuiltinShaderLibrary.LoadSources(name);
        var module = GpuGraphicsBinder.Compile(new GpuCompilationRequest(sources));
        if (!module.Success)
        {
            throw new InvalidOperationException(string.Join("; ", module.Diagnostics.Select(item => item.Message)));
        }
        // Core graphics needs no optional Vulkan 1.3 demote feature; MASK lowers to the core discard instruction.
        var backend = VdMirGraphicsBackend.Compile(module, targetEnvironment: "vulkan1.2");
        if (!backend.Vertex.SpirvValidated || !backend.Pixel.SpirvValidated)
        {
            throw new InvalidOperationException($"Shader '{name}' failed validation: "
                + backend.Vertex.DxcOutput + backend.Vertex.SpirvValidationOutput
                + backend.Pixel.DxcOutput + backend.Pixel.SpirvValidationOutput);
        }
        CompiledGraphicsProgram program = CompiledGraphicsProgramExporter.Export(module, backend);
        ShaderCompilations++;
        if (packPath is not null) WriteProgram(packPath, program);
        programs.Add(name, program);
        return program;
    }

    private static void ValidateProgram(CompiledGraphicsProgram packed, string path)
    {
        if (packed.FormatVersion != CompiledGraphicsProgram.CurrentFormatVersion ||
            packed.Shaders?.Stages is not { Count: 2 } stages)
            throw new InvalidDataException($"Unsupported compiled graphics program in '{path}'.");
        foreach (CompiledShaderStage stage in stages)
        {
            if (stage?.SpirvBytes is not { Length: > 0 } bytes ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), stage.SpirvSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SPIR-V content hash does not match '{path}' ({stage?.Stage}).");
        }
    }

    private void WriteProgram<T>(string packPath, T program)
    {
        try
        {
            string temporary = packPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = File.Create(temporary))
                {
                    JsonSerializer.Serialize(stream, program);
                }
                File.Move(temporary, packPath, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
        catch (Exception error) when (CacheOnDemand && error is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not cache shader: {error.Message}");
        }
    }

    public string FontDirectory()
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Aurelian", "assets");
        foreach (string name in new[] { "CrimsonText-Regular.ttf", "SpaceMono-Regular.ttf" })
        {
            using Stream stream = Open(name);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            byte[] bytes = buffer.ToArray();
            string hash = Convert.ToHexString(SHA256.HashData(bytes));
            // Both fonts share a versioned directory; hashes verify cached bytes before reuse.
            string directory = Path.Combine(root, "starter-v1");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, name);
            if (!File.Exists(path) || Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) != hash)
            {
                string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temporary, bytes);
                File.Move(temporary, path, overwrite: true);
            }
        }
        return Path.Combine(root, "starter-v1");
    }

    private static Stream Open(string name) => typeof(GameAssets).Assembly.GetManifestResourceStream("Aurelian.Games." + name)
        ?? throw new FileNotFoundException($"Built-in game asset '{name}' is unavailable.");

}
