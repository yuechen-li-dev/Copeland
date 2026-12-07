using Aurelian.Shaders.Compute;
using Aurelian.Shaders.Library;
using Copeland.TS.Gpu;
using Copeland.TS.Gpu.VdMir;
using Xunit;

namespace Aurelian.Shaders.Tests;

public sealed class ComputeWorkgroupTests
{
    private static VdMirComputeModule Compile(string body, string helpers = "", string shared = "@workgroup readwrite Shared: WorkgroupArray<f32, 64>,") =>
        GpuComputeBinder.Compile(new([new GpuSourceFile("workgroup.v.ts", $$"""
            {{helpers}}
            @compute @numthreads(64, 1, 1)
            function Main(@builtin(groupId) group: uint3, @builtin(groupIndex) lane: u32,
                {{shared}}
                @binding(0) readwrite Output: StorageBuffer<f32>): void {
                {{body}}
            }
            """)]));

    [Fact]
    public void PackedHalfConversionUsesCoreSpirvAndRequiresUnsignedBits()
    {
        var module = Compile("Output[lane] = UnpackFloat16(lane);", shared: "");
        Assert.True(module.Success);
        var backend = VdMirComputeBackend.Compile(module);
        Assert.True(backend.SpirvValidated, backend.DxcOutput + backend.SpirvValidationOutput);
        Assert.Contains("UnpackHalf2x16", backend.SpirvDisassembly);
        var invalid = Compile("Output[lane] = UnpackFloat16(1.0);", shared: "");
        Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Code == "COPE-GPU-CALL-0001");
    }

    [Fact]
    public void SharedStorageAndRealGroupBuiltinsProduceValidatedControlBarriers()
    {
        var module = Compile("""
            Shared[lane] = Convert<f32>(lane);
            WorkgroupBarrier();
            if (lane == 0) { Output[group.x] = Shared[63]; }
            """);
        Assert.True(module.Success, string.Join("; ", module.Diagnostics.Select(item => item.Message)));
        Assert.Single(module.WorkgroupArrays!);
        var backend = VdMirComputeBackend.Compile(module);
        Assert.True(backend.SpirvValidated, backend.DxcOutput + backend.SpirvValidationOutput);
        Assert.Contains("OpControlBarrier", backend.SpirvDisassembly);
        Assert.Contains("groupshared float Shared[64]", backend.Hlsl);
        Assert.Contains("SV_GroupID", backend.Hlsl);
        Assert.Contains("SV_GroupIndex", backend.Hlsl);
        Assert.DoesNotContain("Shared :", backend.Hlsl);
    }

    [Theory]
    [InlineData("if (lane == 0) { WorkgroupBarrier(); }")]
    [InlineData("if (lane == 0) { return; } WorkgroupBarrier();")]
    [InlineData("Wait();", "function Wait(): void { WorkgroupBarrier(); }")]
    public void DivergentOrHelperWaitsHaveAnExactRepair(string body, string helpers = "")
    {
        var module = Compile(body, helpers);
        Assert.False(module.Success);
        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "COPE-GPU-WORKGROUP-0002");
    }

    [Theory]
    [InlineData("@workgroup readonly Shared: WorkgroupArray<f32,64>,")]
    [InlineData("@workgroup readwrite Shared: WorkgroupArray<f32,0>,")]
    [InlineData("@workgroup @binding(1) readwrite Shared: WorkgroupArray<f32,64>,")]
    [InlineData("@workgroup readwrite Shared: WorkgroupArray<float3,64>,")]
    [InlineData("@workgroup readwrite Shared: WorkgroupArray<f32,4096>, @workgroup readwrite Other: WorkgroupArray<f32,1>,")]
    public void SharedStorageRequiresItsBoundedEntryContract(string shared)
    {
        var module = Compile("Output[lane] = 0.0;", shared: shared);
        Assert.False(module.Success);
        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "COPE-GPU-WORKGROUP-0001");
    }

    [Theory]
    [InlineData("Exp(1.0)", true)]
    [InlineData("Sin(1.0)", true)]
    [InlineData("Cos(1.0)", true)]
    [InlineData("Pow(2.0, 3.0)", true)]
    [InlineData("Exp2(Log2(2.0)) + RoundEven(2.5)", true)]
    [InlineData("RoundEven(2)", false)]
    [InlineData("Exp(1)", false)]
    [InlineData("Sin(1.0, 2.0)", false)]
    [InlineData("Cos()", false)]
    [InlineData("Pow(2.0)", false)]
    public void TranscendentalsHaveTypedDxcLowering(string expression, bool admitted)
    {
        var module = Compile("Output[lane] = " + expression + ";");
        Assert.Equal(admitted, module.Success);
        if (admitted)
        {
            var backend = VdMirComputeBackend.Compile(module);
            Assert.True(backend.SpirvValidated, backend.DxcOutput);
        }
        else
        {
            Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "COPE-GPU-CALL-0001");
        }
    }

    [Theory]
    [InlineData("lane")]
    [InlineData("group.x")]
    public void CooperativeDimensionsCannotDependOnInvocationOrGroupIdentity(string dimension)
    {
        string source = $$"""
            @compute @numthreads(32,1,1)
            function Main(@builtin(groupId) group: uint3, @builtin(groupIndex) lane: u32,
                @binding(0) readonly A: StorageBuffer<u32>, @binding(1) readonly B: StorageBuffer<u32>,
                @binding(2) readwrite C: StorageBuffer<f32>): void {
                CooperativeMatMul(A, B, C, group, lane, 16, 16, {{dimension}});
            }
            """;
        var module = GpuComputeBinder.Compile(new([new GpuSourceFile("cooperative.v.ts", source)]));
        Assert.False(module.Success);
        Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "COPE-GPU-COOPERATIVE-0002");
    }

    [Fact]
    public void LiteralSharedIndicesAndOpaqueCopiesAreRejected()
    {
        var indexing = Compile("Output[lane] = Shared[64];");
        Assert.Contains(indexing.Diagnostics, diagnostic => diagnostic.Code == "COPE-GPU-WORKGROUP-0001");
        var copying = Compile("let copy = Shared;");
        Assert.Contains(copying.Diagnostics, diagnostic => diagnostic.Code == "COPE-GPU-STORAGE-0002");
    }

    [Theory]
    [InlineData("16", "group", "lane", "16", "COPE-GPU-WORKGROUP-0001")]
    [InlineData("32", "group", "lane + 1", "16", "COPE-GPU-COOPERATIVE-0001")]
    [InlineData("32", "group", "lane", "1.0", "COPE-GPU-COOPERATIVE-0001")]
    public void CooperativeCommandsRequireTheExactInvocationContract(string threads, string group, string lane,
        string inner, string diagnostic)
    {
        string source = $$"""
            @compute @numthreads({{threads}},1,1)
            function Main(@builtin(groupId) group: uint3, @builtin(groupIndex) lane: u32,
                @binding(0) readonly A: StorageBuffer<u32>, @binding(1) readonly B: StorageBuffer<u32>,
                @binding(2) readwrite C: StorageBuffer<f32>): void {
                CooperativeMatMul(A, B, C, {{group}}, {{lane}}, 16, 16, {{inner}});
            }
            """;
        var module = GpuComputeBinder.Compile(new([new GpuSourceFile("cooperative.v.ts", source)]));
        Assert.False(module.Success);
        Assert.Contains(module.Diagnostics, item => item.Code == diagnostic);
    }

    [Fact]
    public void CooperativeTilesCanReadSampledLatentsInTheSameKernel()
    {
        var module = GpuComputeBinder.Compile(new(BuiltinShaderLibrary.LoadSources("TextureNeuralSample.v.ts")));
        Assert.True(module.Success, string.Join(" ", module.Diagnostics.Select(item => item.Message)));
        Assert.Equal("compute.cooperative.m1", module.FeatureLevel);
        var backend = VdMirComputeBackend.Compile(module);
        Assert.True(backend.SpirvValidated, backend.DxcOutput + backend.SpirvValidationOutput);
        Assert.Equal(2, backend.SpirvDisassembly!.Split("OpCooperativeMatrixMulAddKHR").Length - 1);
        Assert.Contains("OpImageSampleExplicitLod", backend.SpirvDisassembly);
    }

    [Theory]
    [InlineData("8", true)]
    [InlineData("16", true)]
    [InlineData("4", false)]
    [InlineData("lane", false)]
    public void SampledCooperativeTileWeightsRequireAStaticSupportedWidth(string width, bool valid)
    {
        string source = $$"""
            @compute @numthreads(32,1,1)
            function Main(@builtin(groupIndex) lane: u32,
                @binding(0) readonly Weights: StorageBuffer<u32>,
                @binding(1) readwrite Output: StorageBuffer<f32>,
                @workgroup readwrite A: WorkgroupArray<f32,256>,
                @workgroup readwrite B: WorkgroupArray<f32,256>): void {
                CooperativeMatMul(A, Weights, B, lane, 0, {{width}});
                Output[lane] = B[lane];
            }
            """;
        var module = GpuComputeBinder.Compile(new([new GpuSourceFile("scaled-weights.v.ts", source)]));
        Assert.Equal(valid, module.Success);
        if (!valid)
        {
            Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == "COPE-GPU-COOPERATIVE-0001");
            return;
        }
        var backend = VdMirComputeBackend.Compile(module);
        Assert.True(backend.SpirvValidated, backend.DxcOutput + backend.SpirvValidationOutput);
        Assert.Contains("OpCooperativeMatrixMulAddKHR", backend.SpirvDisassembly);
        Assert.Equal(width == "8", backend.Hlsl.Contains("::DecodeE4M3(code) * weightScale", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("CooperativeMatMul(A, B, C, true);", 32, true)]
    [InlineData("CooperativeMatMul(A, B, C, true);", 64, false)]
    [InlineData("CooperativeMatMul(A, B, C, false);", 32, false)]
    [InlineData("if (lane < 8) { CooperativeMatMul(A, B, C, true); }", 32, false)]
    public void PackedSharedProductsRequireUniformSubgroupsAndMatchingTiles(string body, int lanes, bool valid)
    {
        string source = $$"""
            @compute @numthreads({{lanes}},1,1)
            function Main(@builtin(groupIndex) lane: u32,
                @workgroup readwrite A: WorkgroupArray<u32,512>,
                @workgroup readwrite B: WorkgroupArray<u32,512>,
                @workgroup readwrite C: WorkgroupArray<f32,256>): void {
                for (let tile of BoundedIndices<2>(2)) { {{body}} }
            }
            """;
        var module = GpuComputeBinder.Compile(new([new GpuSourceFile("packed-shared-tile.v.ts", source)]));
        Assert.Equal(valid, module.Success);
        if (valid)
        {
            Assert.Equal("compute.cooperative.m1", module.FeatureLevel);
        }
    }

    [Theory]
    [InlineData("32", true)]
    [InlineData("64", true)]
    [InlineData("48", false)]
    [InlineData("lane", false)]
    public void WideCooperativeTilesRequireSupportedUniformWidth(string width, bool valid)
    {
        string source = $$"""
            @compute @numthreads(32,1,1)
            function Main(@builtin(groupIndex) lane: u32,
                @workgroup readwrite A: WorkgroupArray<u32,512>,
                @workgroup readwrite B: WorkgroupArray<u32,2048>,
                @workgroup readwrite C: WorkgroupArray<f32,1024>): void {
                for (let i of BoundedIndices<2>(2)) { CooperativeMatMul(A, B, C, true, {{width}}); }
            }
            """;
        var module = GpuComputeBinder.Compile(new([new GpuSourceFile("wide-cooperative.v.ts", source)]));
        Assert.Equal(valid, module.Success);
    }

    [Theory]
    [InlineData("CooperativeMatMul(A, Weights, B, lane, lane);", "COPE-GPU-COOPERATIVE-0002")]
    [InlineData("if (lane < 16) { CooperativeMatMul(A, Weights, B, lane, 0); }", "COPE-GPU-WORKGROUP-0002")]
    public void CooperativeTilesRejectDivergentOffsetsAndBarriers(string body, string diagnostic)
    {
        string source = $$"""
            @compute @numthreads(32,1,1)
            function Main(@builtin(groupIndex) lane: u32,
                @binding(0) readonly Weights: StorageBuffer<u32>,
                @workgroup readwrite A: WorkgroupArray<f32,256>,
                @workgroup readwrite B: WorkgroupArray<f32,256>): void {
                {{body}}
            }
            """;
        var module = GpuComputeBinder.Compile(new([new GpuSourceFile("cooperative-tile.v.ts", source)]));
        Assert.False(module.Success);
        Assert.Contains(module.Diagnostics, item => item.Code == diagnostic);
    }

    [Theory]
    [InlineData(256, "readonly", "32", true)]
    [InlineData(128, "readonly", "32", false)]
    [InlineData(256, "readwrite", "32", false)]
    [InlineData(256, "readonly", "lane", false)]
    public void PackedWindowProductRequiresTheExactSharedShapeAndUniformWeightBase(
        int words, string access, string offset, bool valid)
    {
        string source = $$"""
            @compute @numthreads(32,1,1)
            function Main(@builtin(groupIndex) lane: u32,
                @workgroup readwrite Window: WorkgroupArray<u32,{{words}}>,
                @workgroup readwrite Filtered: WorkgroupArray<f32,256>,
                @binding(0) {{access}} Weights: StorageBuffer<u32>,
                @binding(1) readwrite Output: StorageBuffer<f32>): void {
                static for (let i of Indices<8>()) {
                    Window[lane + i * 32] = PackFloat16Pair(1.0, 2.0);
                }
                WorkgroupBarrier();
                CooperativeMatMul(Window, Weights, Filtered, {{offset}});
                WorkgroupBarrier();
                Output[lane] = Filtered[lane];
            }
            """;
        var module = GpuComputeBinder.Compile(new([new GpuSourceFile("packed-window.v.ts", source)]));
        Assert.Equal(valid, module.Success);
        if (!valid)
        {
            string code = offset == "lane" ? "COPE-GPU-COOPERATIVE-0002" : "COPE-GPU-COOPERATIVE-0001";
            Assert.Contains(module.Diagnostics, diagnostic => diagnostic.Code == code);
            return;
        }
        Assert.Equal("compute.cooperative.m1", module.FeatureLevel);
        var backend = VdMirComputeBackend.Compile(module);
        Assert.True(backend.SpirvValidated, backend.DxcOutput + backend.SpirvValidationOutput);
        Assert.Equal(2, backend.SpirvDisassembly!.Split("OpCooperativeMatrixMulAddKHR").Length - 1);
        Assert.Equal(4, backend.SpirvDisassembly.Split("OpCooperativeMatrixLoadKHR").Length - 1);
    }
}
