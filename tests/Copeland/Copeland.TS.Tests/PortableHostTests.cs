using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Tests;

public sealed class PortableHostTests
{
    [Theory]
    [InlineData("import { log } from \"copeland:sys\"; export function Run(): void {}", "COPE-WEB-0001")]
    [InlineData("import { missing } from \"copeland:web\"; export function Run(): void {}", "COPE-WEB-0002")]
    [InlineData("import { log } from \"copeland:web\"; export function Run(): void { log(1); }", "COPE-TYPE-0005")]
    [InlineData("import { log } from \"copeland:web\"; export function Run(): void { const output = log; }", "COPE-WEB-0003")]
    [InlineData("import { randomUUID } from \"copeland:web\"; export function Run(): string[] { return batch [1] as item { return randomUUID(); }; }", "COPE-WEB-0004")]
    public void Rejects_invalid_portable_host_use(string source, string diagnostic)
    {
        CopelandCompilation result = CopelandCompiler.CompileToMir(source, new CopelandCompilationOptions { SourcePath = "sample.ts" });

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, error => error.Id == diagnostic);
        Assert.DoesNotContain(result.Diagnostics, error => error.Id == "COPE-NPM-0001");
    }

    [Fact]
    public void Rejects_host_access_during_static_evaluation()
    {
        CopelandCompilation result = CopelandCompiler.CompileToMir("""
            import { randomUUID } from "copeland:web";
            function AllocateId(): string { return randomUUID(); }
            export function Run(): string { return static AllocateId(); }
            """, new CopelandCompilationOptions { SourcePath = "sample.ts" });

        var diagnostic = Assert.Single(result.Diagnostics, error => error.Id == "COPE-STATIC-0012");
        Assert.Contains("portable web host call", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_host_calls_reached_through_project_batch_helpers()
    {
        CopelandProjectCompilation result = CopelandProjectCompiler.CompileToMir([
            new CopelandProjectSource("Host.ts", "Host.ts", """
                import { randomUUID } from "copeland:web";

                function AllocateId(): string { return randomUUID(); }
                export function TaskId(item: int): string {
                    return `task-${item}-${AllocateId()}`;
                }
                """),
            new CopelandProjectSource("Main.ts", "Main.ts", """
                import { TaskId } from "./Host";
                export function Run(): string[] {
                    return batch [1, 2] as item {
                        return TaskId(item);
                    };
                }
                """),
        ]);

        Assert.False(result.Success);
        var diagnostic = Assert.Single(result.Diagnostics, error => error.Id == "COPE-WEB-0004");
        Assert.Equal("Main.ts", diagnostic.SourcePath);
        Assert.Contains("TaskId", diagnostic.Message, StringComparison.Ordinal);
    }
}
