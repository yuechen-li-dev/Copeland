using System.Reflection;
using Copeland.TS.Backend.CSharp;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.CSharp.Tests.Runtime;

public sealed class IntegerHotLoopTests
{
    [Fact]
    public void Constant_remainder_fast_path_preserves_signed_values_and_evaluates_once()
    {
        (string source, Assembly assembly) = Compile("""
            function read(log: MutableArray<int>, value: int): int {
                log[0] = log[0] + 1;
                return value;
            }

            function residue(log: MutableArray<int>, value: int): int {
                return read(log, value) % 65521;
            }

            function dynamicResidue(value: int, divisor: int): int {
                return value % divisor;
            }
            """);

        Assert.Contains("__cope_int_ConstantRemainder(read(log, value), 65521)", source, StringComparison.Ordinal);
        int[] log = [0];
        int[] inputs = [int.MinValue, -65522, -65521, -1, 0, 65521, 65522, int.MaxValue];
        foreach (int input in inputs)
        {
            Assert.Equal(input % 65521, GeneratedModuleInvoker.Invoke(assembly, "residue", log, input));
        }
        Assert.Equal(inputs.Length, log[0]);
        Assert.Equal(0, GeneratedModuleInvoker.Invoke(assembly, "dynamicResidue", int.MinValue, -1));
        Assert.Throws<InvalidOperationException>(() => GeneratedModuleInvoker.Invoke(assembly, "dynamicResidue", 3, 0));
    }

    [Fact]
    public void Field_only_records_use_scalars_and_preserve_authored_field_order()
    {
        (string source, Assembly assembly) = Compile("""
            record Pair { first: int; second: int; }

            function local(index: int, divisor: int): int {
                const values = MutableArray<int>(2, 7);
                const pair: Pair = { second: 48 / divisor, first: values[index] };
                return pair.first * 10 + pair.second;
            }

            function escaped(value: int): Pair {
                const values = MutableArray<int>(1, value);
                const pair: Pair = { first: values[0], second: 1 };
                return pair;
            }
            """);

        string local = source[source.IndexOf("int local(", StringComparison.Ordinal)
            ..source.IndexOf(" escaped(", StringComparison.Ordinal)];
        Assert.DoesNotContain("new __CopeRecord", local, StringComparison.Ordinal);
        Assert.Contains("return pair;", source, StringComparison.Ordinal);
        Assert.Contains("new __CopeRecord", source, StringComparison.Ordinal);
        Assert.Equal(76, GeneratedModuleInvoker.Invoke(assembly, "local", 1, 8));
        Assert.Throws<InvalidOperationException>(() => GeneratedModuleInvoker.Invoke(assembly, "local", -1, 0));
        Assert.Throws<IndexOutOfRangeException>(() => GeneratedModuleInvoker.Invoke(assembly, "local", -1, 8));
    }

    private static (string Source, Assembly Assembly) Compile(string source)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation emitted = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(emitted.Diagnostics);
        RoslynCompileResult compiled = RoslynCompileHelper.CompileGeneratedSource(emitted.SourceText);
        Assert.True(compiled.Success, string.Join(Environment.NewLine, compiled.Diagnostics));
        return (emitted.SourceText, compiled.Assembly!);
    }
}
