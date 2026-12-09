using Copeland.TS.Backend.CSharp;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.CSharp.Tests.Runtime;

public sealed class ArrayBoundsVerdictRuntimeTests
{
    [Fact]
    public void Guarded_access_uses_managed_indexing_and_unknown_access_retains_its_trap()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function guarded(length: int, index: int): int {
                const values: MutableArray<int> = MutableArray<int>(length);
                if (index < 0 || index >= values.length) {
                    return -1;
                }
                values[index] = 73;
                return values[index];
            }

            function unknown(length: int, index: int): int {
                const values: MutableArray<int> = MutableArray<int>(length);
                return values[index];
            }

            function disproven(): int {
                const values: MutableArray<int> = MutableArray<int>(4);
                return values[4];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation emitted = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(emitted.Diagnostics);
        Assert.Contains("(values)[index] = 73;", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("return (values)[index];", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("return CopeArray.Get(values, index);", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("return CopeArray.Get(values, 4);", emitted.SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("Verdict", emitted.SourceText, StringComparison.Ordinal);

        RoslynCompileResult compiled = RoslynCompileHelper.CompileGeneratedSource(emitted.SourceText);
        Assert.True(compiled.Success, string.Join(Environment.NewLine, compiled.Diagnostics));
        Assert.Equal(73, GeneratedModuleInvoker.Invoke(compiled.Assembly!, "guarded", 4, 0));
        Assert.Equal(-1, GeneratedModuleInvoker.Invoke(compiled.Assembly!, "guarded", 4, -1));
        Assert.Equal(-1, GeneratedModuleInvoker.Invoke(compiled.Assembly!, "guarded", 4, 4));
        Assert.Equal(-1, GeneratedModuleInvoker.Invoke(compiled.Assembly!, "guarded", 0, 0));
        Assert.Throws<IndexOutOfRangeException>(() => GeneratedModuleInvoker.Invoke(compiled.Assembly!, "unknown", 4, -1));
        Assert.Throws<IndexOutOfRangeException>(() => GeneratedModuleInvoker.Invoke(compiled.Assembly!, "disproven"));
    }
}
