using System.Diagnostics;
using System.Text;
using Copeland.TS.Lowering;
using Copeland.TS.Mir;
using Copeland.TS.Syntax;
using Copeland.TS.Tests.TestSupport;
using Xunit;

namespace Copeland.TS.Backend.JavaScript.Tests;

public sealed class FlowExecutionRuntimeTests
{
    [Fact]
    public void Local_replay_lowers_to_scalars_and_observed_frames_keep_the_snapshot_path()
    {
        var compilation = MirLowerer.Lower(SyntaxTree.Parse(FlowExecutionCases.LocalReplay));
        Assert.Empty(compilation.Diagnostics);
        var original = compilation.Program!;
        var optimized = MirLocalFlowLowering.Apply(original);
        Assert.Empty(MirValidator.Validate(optimized));
        Assert.Contains(original.Functions.Single(function => function.Name == "Replay").Locals,
            local => local.Type is MirRecordType { DisplayName: "AdvanceFrame" });
        Assert.DoesNotContain(optimized.Functions.Single(function => function.Name == "Replay").Locals,
            local => local.Type is MirRecordType { DisplayName: "AdvanceFrame" });
        Assert.Same(original.Functions.Single(function => function.Name == "Observe"),
            optimized.Functions.Single(function => function.Name == "Observe"));
        Assert.Same(original.Functions.Single(function => function.Name == "NestedReplay"),
            optimized.Functions.Single(function => function.Name == "NestedReplay"));
    }

    [Theory]
    [MemberData(nameof(FlowExecutionCases.All), MemberType = typeof(FlowExecutionCases))]
    public Task Typed_steps_run_in_node(string source, int expected) => RunInNode(source, expected);

    [Fact]
    public Task Production_flow_preserves_update_order_and_snapshot_aliases()
        => RunInNode(FlowExecutionCases.LocalReplay, FlowExecutionCases.LocalReplayExpected,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });

    [Fact]
    public async Task Production_flow_scalarizes_enum_payloads_with_a_closed_decoder()
    {
        var compilation = MirLowerer.Lower(SyntaxTree.Parse(FlowExecutionCases.EnumReplay));
        Assert.Empty(compilation.Diagnostics);
        var original = compilation.Program!;
        var optimized = MirLocalFlowLowering.Apply(original);
        Assert.Empty(MirValidator.Validate(optimized));
        Assert.DoesNotContain(optimized.Functions.Single(function => function.Name == "ReplayEnum").Locals,
            local => local.Type is MirRecordType { DisplayName: "CounterFrame" });
        foreach (string name in new[] { "ObserveEnum", "ReplayAudited" })
        {
            Assert.Same(original.Functions.Single(function => function.Name == name),
                optimized.Functions.Single(function => function.Name == name));
        }

        await RunInNode(FlowExecutionCases.EnumReplay, FlowExecutionCases.EnumReplayExpected,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
    }

    private static async Task RunInNode(string source, int expected, JavaScriptEmissionOptions? options = null)
    {
        var lowered = MirLowerer.Lower(SyntaxTree.Parse(source));
        Assert.Empty(lowered.Diagnostics);
        var emitted = JavaScriptBackend.Emit(lowered.Program!, options);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string path = Path.Combine(Path.GetTempPath(), "copeland-execution-" + Guid.NewGuid().ToString("N") + ".js");
        try
        {
            await File.WriteAllTextAsync(path, emitted.SourceText + "\nconsole.log(main());\n", new UTF8Encoding(false));
            using var process = Process.Start(new ProcessStartInfo("node", '"' + path + '"')
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            })!;
            string stdout = await process.StandardOutput.ReadToEndAsync();
            string stderr = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.Equal(0, process.ExitCode);
            Assert.Equal(string.Empty, stderr);
            Assert.Equal(expected.ToString() + "\n", stdout.Replace("\r\n", "\n", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
