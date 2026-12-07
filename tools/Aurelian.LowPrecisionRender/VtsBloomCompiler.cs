using Aurelian.Shaders.Compute;
using Copeland.TS.Gpu;

namespace Aurelian.LowPrecisionRender;

internal static class VtsBloomCompiler
{
    public static byte[] Compile(string outputDirectory, Mode mode)
    {
        string shaders = Path.Combine(AppContext.BaseDirectory, "Shaders");
        int samples = 32 / mode.Bits;
        string scaled = mode.Scaled ? "true" : "false";
        string constants = FormattableString.Invariant($"""
            export const Bits: u32 = {mode.Bits};
            export const WordSamples: u32 = {samples};
            export const WordsPerLane: u32 = {8 / samples};
            export const BlockScaled: bool = {scaled};
            """);
        var module = GpuComputeBinder.Compile(new([
            new("BloomBlur.v.ts", File.ReadAllText(Path.Combine(shaders, "BloomBlur.v.ts"))),
            new("BloomPacking.v.ts", File.ReadAllText(Path.Combine(shaders, "BloomPacking.v.ts"))),
            new("BloomFormat.v.ts", constants),
        ]));
        GpuExperiment.Require(module.Success, string.Join(Environment.NewLine,
            module.Diagnostics.Select(diagnostic => $"{diagnostic.Code} {diagnostic.PrimarySpan}: {diagnostic.Message}")));

        var compiled = VdMirComputeBackend.Compile(module, pushConstantRecord: (0, 3));
        string artifact = Path.Combine(outputDirectory, mode.Name);
        File.WriteAllText(artifact + ".hlsl", compiled.Hlsl);
        File.WriteAllText(artifact + ".format.v.ts", constants);
        GpuExperiment.Require(compiled.SpirvValidated && compiled.SpirvDisassembly is not null,
            compiled.DxcOutput + Environment.NewLine + compiled.SpirvValidationOutput);
        File.WriteAllBytes(artifact + ".spv", compiled.Spirv);
        File.WriteAllText(artifact + ".spvasm", compiled.SpirvDisassembly!);
        return compiled.Spirv;
    }
}
