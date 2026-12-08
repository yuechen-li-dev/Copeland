using Copeland.TS.Backend.CSharp;
using Copeland.TS.Backend.JavaScript;
using Copeland.TS.Compiler;
using Copeland.TS.Mir;
using Xunit;

namespace Copeland.TS.Tests;

public sealed class TensorMatMulTests
{
    [Theory]
    [InlineData("Tensor.MatMul([1], [1], 1, 1)", "COPE-TENSOR-0001")]
    [InlineData("Tensor.MatMul(left, [1], 1, 1, 1)", "COPE-TENSOR-0002")]
    [InlineData("Tensor.MatMul([], [], -1, 0, 2)", "COPE-TENSOR-0003")]
    [InlineData("Tensor.MatMul([], [], 65536, 0, 65536)", "COPE-TENSOR-0003")]
    [InlineData("Tensor.MatMul([1], [1, 2], 1, 2, 1)", "COPE-TENSOR-0004")]
    public void Reports_invalid_types_and_provable_shape_errors(string expression, string diagnostic)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(
            $"function run(left: string[]): int[] {{ return {expression}; }}");

        Assert.Contains(compilation.Diagnostics, item => item.Id == diagnostic);
    }

    [Fact]
    public void Explicit_static_contraction_embeds_the_result_when_inputs_are_known()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function run(): int[] {
                return static Tensor.MatMul([1, 2, 3, 4, 5, 6], [7, 8, 9, 10, 11, 12], 2, 3, 2);
            }
            """);

        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        MirProgram program = compilation.MirCompilation!.Program!;
        MirFunction function = Assert.Single(program.Functions, item => item.Name == "run");
        var returned = Assert.IsType<MirReturnStatement>(Assert.Single(function.Body));
        var embedded = Assert.IsType<MirArrayExpression>(returned.Expression);
        Assert.Equal([58, 64, 139, 154], embedded.Elements
            .Cast<MirLiteralExpression>().Select(value => Assert.IsType<int>(value.Value)));
        Assert.DoesNotContain("__cope_native_TensorMatMul", CSharpBackend.Emit(program).SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("__cope_native_TensorMatMul", JavaScriptBackend.Emit(program).SourceText, StringComparison.Ordinal);
    }

    [Fact]
    public void Existing_enum_case_takes_precedence_over_the_tensor_intrinsic()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            enum Tensor { MatMul(value: int) }
            function run(): Tensor { return Tensor.MatMul(3); }
            """);

        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        MirFunction function = Assert.Single(compilation.MirCompilation!.Program!.Functions, item => item.Name == "run");
        var returned = Assert.IsType<MirReturnStatement>(Assert.Single(function.Body));
        Assert.IsType<MirEnumValueExpression>(returned.Expression);
    }

    [Fact]
    public void Runtime_contraction_keeps_typed_operands_and_shape_in_mir()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function run(left: MutableArray<int>, right: int[], inner: int): int[] {
                return Tensor.MatMul(left, right, 2, inner, 3);
            }
            """);

        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        MirFunction function = Assert.Single(compilation.MirCompilation!.Program!.Functions, item => item.Name == "run");
        var returned = Assert.IsType<MirReturnStatement>(Assert.Single(function.Body));
        var call = Assert.IsType<MirCallExpression>(returned.Expression);
        Assert.Equal(MirNativeOperation.TensorMatMul, call.NativeOperation);
        Assert.True(MirNativeOperations.IsValid(call));
        Assert.False(MirNativeOperations.IsValid(call with { Arguments = call.Arguments.Take(4).ToArray() }));
    }
}
