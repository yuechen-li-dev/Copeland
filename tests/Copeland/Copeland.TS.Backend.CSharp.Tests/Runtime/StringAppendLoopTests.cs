using System.Reflection;
using Copeland.TS.Backend.CSharp;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.CSharp.Tests.Runtime;

public sealed class StringAppendLoopTests
{
    [Fact]
    public void Buffers_discarded_appends_and_preserves_branch_order_and_loop_exits()
    {
        (string emitted, Assembly assembly) = Compile("""
            function fragment(log: MutableArray<int>, digit: int, text: string): string {
                log[0] = log[0] * 10 + digit;
                return text;
            }

            function buffered(limit: int, log: MutableArray<int>): string {
                let text: string = "";
                for (let index: int = 0; index < limit; index = index + 1) {
                    if (index == 1) {
                        continue;
                    }
                    if (index == 3) {
                        break;
                    }
                    if (index == 0) {
                        text = text + fragment(log, 1, "é");
                    } else {
                        text = text + fragment(log, 2, "🐈");
                        text = text + fragment(log, 3, "!");
                    }
                }
                return text;
            }

            function countedWhile(limit: int): string {
                let index: int = 0;
                let text: string = "";
                while (index < limit) {
                    text = text + "x";
                    index = index + 1;
                }
                return text;
            }
            """);

        Assert.Contains("new global::System.Text.StringBuilder()", emitted, StringComparison.Ordinal);
        Assert.Contains(".Append(fragment(", emitted, StringComparison.Ordinal);
        Assert.Contains(".Append(\"x\")", emitted, StringComparison.Ordinal);
        Assert.DoesNotContain("text = (text +", emitted, StringComparison.Ordinal);

        int[] log = [0];
        Assert.Equal("", GeneratedModuleInvoker.Invoke(assembly, "buffered", 0, log));
        Assert.Equal(0, log[0]);
        Assert.Equal("é🐈!", GeneratedModuleInvoker.Invoke(assembly, "buffered", 5, log));
        Assert.Equal(123, log[0]);
        Assert.Equal("xxx", GeneratedModuleInvoker.Invoke(assembly, "countedWhile", 3));
    }

    [Fact]
    public void Preserves_immutable_assignments_when_the_loop_observes_partial_text()
    {
        (string emitted, Assembly assembly) = Compile("""
            function readPrefix(limit: int): string {
                let text: string = "";
                for (let index: int = 0; index < limit; index = index + 1) {
                    text = text + "x";
                    if (text.length == 2) {
                        return text;
                    }
                }
                return text;
            }

            function useAssignedValue(limit: int): string {
                let text: string = "";
                for (let index: int = 0; index < limit; index = index + 1) {
                    const snapshot: string = (text = text + "xy");
                    if (snapshot == "xyxy") {
                        break;
                    }
                }
                return text;
            }
            """);

        Assert.DoesNotContain("new global::System.Text.StringBuilder()", emitted, StringComparison.Ordinal);
        Assert.Equal("xx", GeneratedModuleInvoker.Invoke(assembly, "readPrefix", 5));
        Assert.Equal("xyxy", GeneratedModuleInvoker.Invoke(assembly, "useAssignedValue", 5));
    }

    [Fact]
    public void Buffer_name_stays_distinct_from_authored_locals_and_callees()
    {
        (string emitted, Assembly assembly) = Compile("""
            function __cope_string_builder_1(): string { return "ok"; }

            function build(limit: int, __cope_string_builder_0: string): string {
                let text: string = "";
                for (let index: int = 0; index < limit; index = index + 1) {
                    text = text + (__cope_string_builder_0 + __cope_string_builder_1());
                }
                return text;
            }
            """);

        Assert.Contains("var __cope_string_builder_2 = new global::System.Text.StringBuilder()", emitted, StringComparison.Ordinal);
        Assert.Equal("-ok-ok", GeneratedModuleInvoker.Invoke(assembly, "build", 2, "-"));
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
