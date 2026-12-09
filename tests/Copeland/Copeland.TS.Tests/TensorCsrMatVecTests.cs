using Copeland.TS.Compiler;
using Copeland.TS.Mir;
using Xunit;

namespace Copeland.TS.Tests;

public sealed class TensorCsrMatVecTests
{
    [Theory]
    [InlineData("Tensor.CsrMatVec([0], [], [], [], 0)", "COPE-TENSOR-0001")]
    [InlineData("Tensor.CsrMatVec([0], invalid, [], [], 0, 0)", "COPE-TENSOR-0002")]
    [InlineData("Tensor.CsrMatVec([0], [], invalid, [], 0, 0)", "COPE-TENSOR-0002")]
    [InlineData("Tensor.CsrMatVec([0], [], [], [], -1, 0)", "COPE-TENSOR-0003")]
    public void Reports_invalid_signatures(string expression, string diagnostic)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(
            $"function run(invalid: string[]): float[] {{ return {expression}; }}");

        Assert.Contains(compilation.Diagnostics, item => item.Id == diagnostic);
    }

    [Fact]
    public void Lowers_fixed_array_operands_and_rejects_malformed_mir()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function run(offsets: int[], indices: MutableArray<int>, values: float[],
                vectors: MutableArray<float>, count: int): float[] {
                return Tensor.CsrMatVec(offsets, indices, values, vectors, 2, count);
            }
            """);

        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        MirFunction function = Assert.Single(compilation.MirCompilation!.Program!.Functions, item => item.Name == "run");
        var returned = Assert.IsType<MirReturnStatement>(Assert.Single(function.Body));
        var call = Assert.IsType<MirCallExpression>(returned.Expression);
        Assert.Equal(MirNativeOperation.TensorCsrMatVec, call.NativeOperation);
        Assert.True(MirNativeOperations.IsValid(call));
        Assert.False(MirNativeOperations.IsValid(call with { Arguments = call.Arguments.Take(5).ToArray() }));

        MirExpression[] operands = call.Arguments.ToArray();
        operands[2] = operands[0];
        Assert.False(MirNativeOperations.IsValid(call with { Arguments = operands }));
    }
}
