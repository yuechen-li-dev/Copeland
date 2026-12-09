using Copeland.TS.Backend.CSharp;
using Copeland.TS.Backend.JavaScript;
using Copeland.TS.Compiler;
using Copeland.TS.Mir;
using Xunit;

namespace Copeland.TS.Tests;

public sealed class GuardedArrayViewTests
{
    [Fact]
    public void Validated_siblings_share_their_extent_without_proving_different_views()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function matching(size: int, first: int, last: int): int {
                const columns: MutableArray<int> = MutableArray<int>(size);
                const weights: MutableArray<int> = MutableArray<int>(size);
                const columnView = columns[first .. last];
                const weightView = weights[first .. last];
                let sum: int = 0;
                for (const entry of 0 .. weightView.length) {
                    sum = sum + columnView[entry] + weightView[entry];
                }
                return sum;
            }

            function different(size: int, first: int, last: int, other: int): int {
                const columns: MutableArray<int> = MutableArray<int>(size);
                const weights: MutableArray<int> = MutableArray<int>(size);
                const columnView = columns[first .. other];
                const weightView = weights[first .. last];
                let sum: int = 0;
                for (const entry of 0 .. weightView.length) {
                    sum = sum + columnView[entry];
                }
                return sum;
            }

            function dynamicIndex(size: int, first: int, last: int, index: int): int {
                const values: MutableArray<int> = MutableArray<int>(size);
                const view = values[first .. last];
                if (index < 0 || index >= view.length) { return -1; }
                return view[index];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        MirProgram program = compilation.MirCompilation!.Program!;
        CSharpCompilation csharp = CSharpBackend.Emit(program);
        JavaScriptCompilation js = JavaScriptBackend.Emit(program,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.Empty(csharp.Diagnostics);
        Assert.True(js.Success, string.Join(Environment.NewLine, js.Diagnostics));

        foreach (string source in new[] { csharp.SourceText, js.SourceText! })
        {
            int matchingStart = source.IndexOf(" matching(", StringComparison.Ordinal);
            int differentStart = source.IndexOf(" different(", StringComparison.Ordinal);
            int dynamicStart = source.IndexOf(" dynamicIndex(", StringComparison.Ordinal);
            string matching = source[matchingStart..differentStart];
            string different = source[differentStart..dynamicStart];
            Assert.Contains("__cope_native_ArrayRangeLength(", matching, StringComparison.Ordinal);
            Assert.DoesNotContain("__cope_native_ArrayRangeIndex(", matching, StringComparison.Ordinal);
            Assert.Contains("__cope_native_ArrayRangeIndex(", different, StringComparison.Ordinal);
            Assert.Matches(@"return .*__cope_native_ArrayRangeIndex\(", source[dynamicStart..]);
        }
    }

    [Fact]
    public void A_successful_read_covers_a_later_store_at_the_same_offset()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function update(values: MutableArray<int>, index: int): int {
                const storage: MutableArray<int> = values;
                const old: int = storage[index + 1];
                storage[index + 1] = old + 1;
                return old;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(csharp.Diagnostics);
        Assert.Contains("CopeArray.Get(storage, unchecked((index + 1)))", csharp.SourceText, StringComparison.Ordinal);
        Assert.Contains("(storage)[unchecked((index + 1))] = ", csharp.SourceText, StringComparison.Ordinal);
    }
}
