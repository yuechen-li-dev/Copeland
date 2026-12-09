using Copeland.TS.Backend.CSharp;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.CSharp.Tests.Runtime;

public sealed class TensorCsrMatVecRuntimeTests
{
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
