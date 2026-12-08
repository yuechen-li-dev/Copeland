using Copeland.TS.Backend.CSharp;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.CSharp.Tests.Runtime;

public sealed class TensorMatMulRuntimeTests
{
    [Fact]
    public void Contraction_matches_scalar_reference_for_rectangles_tails_and_wrapping()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function run(left: MutableArray<int>, right: int[], rows: int, inner: int, columns: int): int[] {
                return Tensor.MatMul(left, right, rows, inner, columns);
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation emitted = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(emitted.Diagnostics);
        RoslynCompileResult compiled = RoslynCompileHelper.CompileGeneratedSource(emitted.SourceText);
        Assert.True(compiled.Success, string.Join(Environment.NewLine, compiled.Diagnostics));

        int[] Run(int[] left, int[] right, int rows, int inner, int columns)
            => Assert.IsType<int[]>(GeneratedModuleInvoker.Invoke(compiled.Assembly!, "run", left, right, rows, inner, columns));

        foreach (int inner in new[] { 0, 1, 3, 8, 17, 33 })
        {
            int[] left = Enumerable.Range(0, 3 * inner).Select(index => int.MaxValue - index).ToArray();
            int[] right = Enumerable.Range(0, inner * 5).Select(index => index % 11 - 4).ToArray();
            int[] expected = new int[15];
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 5; column++)
                {
                    for (int k = 0; k < inner; k++)
                    {
                        expected[row * 5 + column] = unchecked(expected[row * 5 + column]
                            + left[row * inner + k] * right[k * 5 + column]);
                    }
                }
            }
            Assert.Equal(expected, Run(left, right, 3, inner, 5));
            Assert.Equal(Enumerable.Range(0, 3 * inner).Select(index => int.MaxValue - index), left);
            Assert.Equal(Enumerable.Range(0, inner * 5).Select(index => index % 11 - 4), right);
        }

        Assert.Empty(Run([], [], int.MaxValue, 0, 0));
        Assert.Throws<ArgumentException>(() => Run([], [], 65536, 0, 65536));
        Assert.Throws<ArgumentException>(() => Run([], [], -1, 0, 0));
        Assert.Throws<ArgumentException>(() => Run([1], [], 1, 1, 1));
    }
}
