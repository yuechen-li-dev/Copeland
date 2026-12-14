using System.Diagnostics;
using System.Text;
using Copeland.TS.Backend.JavaScript;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.JavaScript.Tests;

// Loop versioning: a guard checked at loop entry selects a copy of the loop without the bounds checks
// it proves. When a guard fails, the original checked loop runs, so errors and partial effects are
// exactly those of the unversioned program.
public sealed class LoopVersioningTests
{
    private const string Source = """
        function matrix(left: MutableArray<int>, right: MutableArray<int>, size: int): int {
            let total: int = 0;
            for (let row: int = 0; row < size; row = row + 1) {
                for (let inner: int = 0; inner < size; inner = inner + 1) {
                    total = total + left[row * size + inner] * right[inner * size + row];
                }
            }
            return total;
        }

        function window(values: MutableArray<float>, start: int, end: int): float {
            let total: float = 0.0;
            for (let index: int = start; index < end; index = index + 1) {
                total = total + values[index];
            }
            return total;
        }

        function copyShifted(source: MutableArray<int>, target: MutableArray<int>, count: int): int {
            for (let index: int = 0; index < count; index = index + 1) {
                target[index] = source[index + 1];
            }
            return count;
        }
        """;

    [Fact]
    public async Task Production_versions_loops_whose_guards_prove_their_accesses()
    {
        string source = Emit(JavaScriptEmissionProfile.Production);
        Assert.Contains("(size * size <= (left).length) && (size * size <= (right).length)", source, StringComparison.Ordinal);
        Assert.Contains("(index >= 0 && end <= (values).length)", source, StringComparison.Ordinal);
        Assert.Contains("(index + 1 >= 0 && count + 1 <= (source).length)", source, StringComparison.Ordinal);

        string output = await RunNode(source + """

            const left = [1, 2, 3, 4];
            const right = [5, 6, 7, 8];
            console.log(matrix(left, right, 2));
            console.log(window([0.5, 1.5, 2.5, 3.5], 1, 3));
            const target = [0, 0, 0];
            console.log(copyShifted([9, 8, 7, 6], target, 3), target.join(","));
            """);
        Assert.Equal("69\n4\n3 8,7,6\n", output);
    }

    [Fact]
    public async Task Production_falls_back_to_checked_loops_when_a_guard_fails()
    {
        string output = await RunNode(Emit(JavaScriptEmissionProfile.Production) + """

            function attempt(label, action) {
                try { console.log(label, action()); } catch (error) { console.log(label, error instanceof RangeError); }
            }
            // size * size wraps in int arithmetic at 65536; the guard compares the true product.
            attempt("wrapping product", () => matrix([1, 2, 3, 4], [5, 6, 7, 8], 65536));
            attempt("short matrix", () => matrix([1, 2, 3], [5, 6, 7, 8], 2));
            attempt("negative start", () => window([0.5, 1.5], -1, 1));
            attempt("end past length", () => window([0.5, 1.5], 0, 3));
            attempt("empty window", () => window([0.5, 1.5], 5, 2));
            // The checked loop writes target[0] and target[1] before source[3] fails.
            const target = [0, 0, 0, 0, 0];
            attempt("partial effects", () => copyShifted([9, 8, 7], target, 4));
            console.log(target.join(","));
            """);
        Assert.Equal(
            "wrapping product true\nshort matrix true\nnegative start true\nend past length true\nempty window 0\npartial effects true\n8,7,0,0,0\n",
            output);
    }

    [Fact]
    public void Checked_profiles_do_not_version_loops()
    {
        string source = Emit(JavaScriptEmissionProfile.Diagnostic);
        Assert.DoesNotContain("<= (left).length", source, StringComparison.Ordinal);
        Assert.DoesNotContain("<= (values).length", source, StringComparison.Ordinal);
    }

    private static string Emit(JavaScriptEmissionProfile profile)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(Source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = profile });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        return Assert.IsType<string>(emitted.SourceText);
    }

    private static async Task<string> RunNode(string script)
    {
        string directory = Path.Combine(Path.GetTempPath(), "copeland-loop-versioning-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "program.js");
            await File.WriteAllTextAsync(path, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var startInfo = new ProcessStartInfo("node")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add(path);
            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start Node.js.");
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await process.WaitForExitAsync(timeout.Token);
            Assert.True(process.ExitCode == 0, await errors);
            return (await output).Replace("\r\n", "\n", StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
