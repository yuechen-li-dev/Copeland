using System.Reflection;
using Copeland.TS.Backend.CSharp;
using Copeland.TS.Backend.JavaScript;
using Copeland.TS.Compiler;
using Copeland.TS.InstinctCorpus;
using Copeland.TS.Mir;
using Xunit;

namespace Copeland.TS.Tests;

public sealed class ScratchListLoweringTests
{
    private const string Source = """
        function make(count: int, seed: int): MutableList<int> {
            const result: MutableList<int> = MutableList<int>();
            for (let index: int = 0; index < count; index = index + 1) {
                result.append(seed + index);
            }
            return result;
        }

        function replay(): int {
            let total: int = 0;
            for (let index: int = 0; index < 3; index = index + 1) {
                const result: MutableList<int> = make(2 - index, index * 10);
                total = total + result.length;
                for (let position: int = 0; position < result.length; position = position + 1) {
                    total = total + result[position];
                }
            }
            return total;
        }

        function stale(index: int): int {
            let total: int = 0;
            for (let cycle: int = 0; cycle < 2; cycle = cycle + 1) {
                const result: MutableList<int> = make(1 - cycle, 42);
                total = total + result[index];
            }
            return total;
        }

        function retained(): int {
            let first: MutableList<int> = make(1, 90);
            for (let index: int = 0; index < 2; index = index + 1) {
                const result: MutableList<int> = make(1, index);
                if (index == 0) {
                    first = result;
                }
            }
            return first[0];
        }
        """;

    [Fact]
    public void Reuses_only_read_only_loop_results_and_leaves_the_producer_available()
    {
        MirProgram input = Compile();
        MirProgram lowered = MirScratchListLowering.Apply(input);
        Assert.Empty(MirValidator.Validate(lowered));
        Assert.Single(lowered.Functions, function => function.IsCompilerGenerated);
        Assert.Same(Find(input, "make"), Find(lowered, "make"));
        Assert.Same(Find(input, "retained"), Find(lowered, "retained"));
        Assert.IsType<MirVariableDeclarationStatement>(Find(lowered, "replay").Body[0]);
        Assert.Single(Find(lowered, "replay").Locals,
            local => local.Name == "result" && local.Type.Identifier == "int");
    }

    [Fact]
    public async Task Generated_backends_preserve_reply_sizes_aliases_and_bounds_traps()
    {
        MirProgram program = Compile();
        CSharpCompilation csharp = CSharpBackend.Emit(program);
        Assert.Empty(csharp.Diagnostics);
        Type module = CorpusRunner.CompileCSharp(csharp.SourceText).GetType("Copeland.Generated.CopelandModule", throwOnError: true)!;
        Assert.Contains("private static int __cope_scratch_producer_", csharp.SourceText, StringComparison.Ordinal);
        Assert.Equal(14, module.GetMethod("replay")!.Invoke(null, []));
        Assert.Equal(0, module.GetMethod("retained")!.Invoke(null, []));
        var failure = Assert.Throws<TargetInvocationException>(() => module.GetMethod("stale")!.Invoke(null, [0]));
        Assert.IsType<IndexOutOfRangeException>(failure.InnerException);

        JavaScriptCompilation javascript = JavaScriptBackend.Emit(program,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(javascript.Success, string.Join(Environment.NewLine, javascript.Diagnostics));
        Assert.Contains("__cope_scratch_producer_", javascript.SourceText, StringComparison.Ordinal);
        string output = await CorpusRunner.RunNode(javascript.SourceText + """

            console.log(replay(), retained());
            try { stale(0); } catch (error) { console.log(error instanceof RangeError); }
            """);
        Assert.Equal("14 0\ntrue", output.Replace("\r\n", "\n", StringComparison.Ordinal).Trim());
    }

    private static MirProgram Compile()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(Source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        return compilation.MirCompilation!.Program!;
    }

    private static MirFunction Find(MirProgram program, string name)
        => Assert.Single(program.Functions, function => function.Name == name);
}
