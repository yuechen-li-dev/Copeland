using Copeland.TS.Backend.CSharp;
using Copeland.TS.Compiler;
using Copeland.TS.Tests.TestSupport;
using Xunit;

namespace Copeland.TS.Backend.CSharp.Tests.Runtime;

public sealed class TensorCsrMatVecRuntimeTests
{
    [Fact]
    public void Sealed_csr_reads_follow_the_matching_batch_and_keep_the_checked_fallbacks()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(CsrBatchCases.Source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation emitted = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(emitted.Diagnostics);
        Assert.Contains("batch.WeightProven(entry)", emitted.SourceText);
        Assert.Contains("batch.ValueProven(start, entry)", emitted.SourceText);
        Assert.Contains("__cope_native_CsrWeight(other, entry)", emitted.SourceText);
        Assert.Contains("__cope_native_CsrValue(other, start, entry)", emitted.SourceText);
        RoslynCompileResult compiled = RoslynCompileHelper.CompileGeneratedSource(emitted.SourceText);
        Assert.True(compiled.Success, string.Join(Environment.NewLine, compiled.Diagnostics));
        object? Run(string function, params object?[] args)
            => GeneratedModuleInvoker.Invoke(compiled.Assembly!, function, args);

        object? batch = Run("make");
        object? other = Run("tiny");
        Assert.Equal(33.0, Assert.IsType<double>(Run("sum", batch)));
        Assert.False(Assert.IsType<bool>(Run("missVector")));
        Assert.False(Assert.IsType<bool>(Run("invalidColumn")));
        Assert.Throws<InvalidOperationException>(() => Run("appendAgain", batch));
        Assert.Throws<ArgumentOutOfRangeException>(() => Run("mismatched", batch, other));
        Assert.Throws<ArgumentOutOfRangeException>(() => Run("mismatchedBase", batch, other));
    }

    [Fact]
    public void Csr_bulk_load_checks_both_ranges_and_preserves_wrapping_affine_values()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(CsrBatchCases.Source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation emitted = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(emitted.Diagnostics);
        RoslynCompileResult compiled = RoslynCompileHelper.CompileGeneratedSource(emitted.SourceText);
        Assert.True(compiled.Success, string.Join(Environment.NewLine, compiled.Diagnostics));

        object? Invoke(string function, params object?[] args)
            => GeneratedModuleInvoker.Invoke(compiled.Assembly!, function, args);

        object? batch = Invoke("bulkTarget");
        int[] input = [99, int.MinValue, 52];
        foreach ((int start, int count) in new[] { (-1, 1), (2, 2), (0, 3), (0, -1) })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Invoke("loadScaled", batch, input, start, count));
        }

        Invoke("loadScaled", batch, input, input.Length, 0);
        Invoke("loadScaled", batch, input, 1, 1);
        input[1] = 0;
        Assert.True(Assert.IsType<bool>(Invoke("finishBulk", batch)));
        Assert.Equal(2147483653.0, Assert.IsType<double>(Invoke("sum", batch)));
        Assert.Throws<InvalidOperationException>(() => Invoke("loadScaled", batch, input, 0, 0));
    }

    [Fact]
    public void Multiplies_rectangular_csr_in_entry_order_and_rejects_invalid_storage()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function run(offsets: int[], indices: MutableArray<int>, values: float[],
                vectors: MutableArray<float>, columns: int, count: int): float[] {
                return Tensor.CsrMatVec(offsets, indices, values, vectors, columns, count);
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation emitted = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(emitted.Diagnostics);
        RoslynCompileResult compiled = RoslynCompileHelper.CompileGeneratedSource(emitted.SourceText);
        Assert.True(compiled.Success, string.Join(Environment.NewLine, compiled.Diagnostics));

        double[] Run(int[] offsets, int[] indices, double[] values, double[] vectors, int columns, int count)
            => Assert.IsType<double[]>(GeneratedModuleInvoker.Invoke(
                compiled.Assembly!, "run", offsets, indices, values, vectors, columns, count));

        int[] offsets = [0, 3, 3, 5];
        int[] indices = [0, 3, 0, 1, 0];
        double[] values = [1e16, 1, -1e16, -2, 2];
        double[] vectors = [1, 3, 4, 1, 2, -1, 5, 0.5];
        Assert.Equal([0, 0, -4, 0, 0, 6], Run(offsets, indices, values, vectors, 4, 2));
        Assert.Equal([0, 0, 0, 0], Run([0, 0, 0], [], [], [], 0, 2));
        Assert.Empty(Run([0], [], [], [], 0, int.MaxValue));
        Assert.Empty(Run([0, 1], [0], [1], [], 1, 0));
        Assert.Equal([0, 3, 3, 5], offsets);
        Assert.Equal([0, 3, 0, 1, 0], indices);
        Assert.Equal([1e16, 1, -1e16, -2, 2], values);
        Assert.Equal([1, 3, 4, 1, 2, -1, 5, 0.5], vectors);

        const int tiledRows = 20;
        const int tiledEntries = 97;
        int[] tiledOffsets = Enumerable.Repeat(tiledEntries, tiledRows + 1).ToArray();
        tiledOffsets[0] = 0;
        tiledOffsets[1] = 3;
        tiledOffsets[2] = 5;
        tiledOffsets[3] = 6;
        var tiledIndices = new int[tiledEntries];
        int[] populatedIndices = [0, 0, 0, 1, 2, 0, 3];
        populatedIndices.CopyTo(tiledIndices, 0);
        double epsilon = Math.ScaleB(1.0, -27);
        var tiledWeights = new double[tiledEntries];
        double[] populatedWeights = [1e16, 1, -1e16, -1, 1 + epsilon, -0.0, 2];
        populatedWeights.CopyTo(tiledWeights, 0);

        // Both vector widths have a scalar tail; row 1 detects fused multiply/add.
        foreach (int count in new[] { 5, 9 })
        {
            var tiledVectors = new double[count * 4];
            var expected = new double[count * tiledRows];
            for (int vector = 0; vector < count; vector++)
            {
                int start = vector * 4;
                tiledVectors[start] = 1;
                tiledVectors[start + 1] = 1;
                tiledVectors[start + 2] = 1 - epsilon;
                tiledVectors[start + 3] = vector + 1;
                expected[vector * tiledRows + 3] = 2 * (vector + 1);
            }
            double[] actual = Run(tiledOffsets, tiledIndices, tiledWeights, tiledVectors, 4, count);
            Assert.Equal(expected.Select(BitConverter.DoubleToInt64Bits), actual.Select(BitConverter.DoubleToInt64Bits));

            tiledIndices[^1] = 4;
            Assert.Throws<ArgumentException>(() => Run(tiledOffsets, tiledIndices, tiledWeights, tiledVectors, 4, count));
            tiledIndices[^1] = 0;
        }

        Assert.Throws<ArgumentException>(() => Run([], [], [], [], 0, 0));
        Assert.Throws<ArgumentException>(() => Run([1, 1], [0], [1], [1], 1, 1));
        Assert.Throws<ArgumentException>(() => Run([0, 0], [0], [1], [1], 1, 1));
        Assert.Throws<ArgumentException>(() => Run([0, 1, 0, 1], [0], [1], [1], 1, 1));
        Assert.Throws<ArgumentException>(() => Run([0, 2, 1], [0], [1], [1], 1, 1));
        Assert.Throws<ArgumentException>(() => Run([0, 1], [-1], [1], [1], 1, 1));
        Assert.Throws<ArgumentException>(() => Run([0, 1], [1], [1], [], 1, 0));
        Assert.Throws<ArgumentException>(() => Run([0, 1], [0], [], [1], 1, 1));
        Assert.Throws<ArgumentException>(() => Run([0, 1], [0], [1], [], 1, 1));
        Assert.Throws<ArgumentException>(() => Run([0], [], [], [], int.MaxValue, 2));
        Assert.Throws<ArgumentException>(() => Run([0, 0, 0], [], [], [], 0, int.MaxValue));
    }
}
