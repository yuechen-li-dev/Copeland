using System.Diagnostics;
using System.Text;
using Copeland.TS.Backend.CSharp;
using Copeland.TS.Backend.JavaScript;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.CSharp.Tests.Runtime;

public sealed class ResultBackendParityTests
{
    [Fact]
    public async Task Transparent_alias_program_has_csharp_and_node_runtime_parity()
    {
        const string source = """
            type Count = number;
            type Counter = Count;
            function add(left: Count, right: Counter): number { return left + right; }
            function main(): Count { return add(40, 2); }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));

        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation.Program!);
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        Assert.Empty(csharp.Diagnostics);

        ProcessResult node = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));

        Assert.Equal("42\n", node.StdOut);
        Assert.Equal(42d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
    }

    [Fact]
    public async Task Maps_and_sets_have_insertion_order_and_option_lookup_parity()
    {
        const string source = """
            function tally(words: string[]): Map<string, int> {
              const counts: MutableMap<string, int> = MutableMap<string, int>();
              for (const word of words) {
                counts.set(word, (counts.get(word) ?? 0) + 1);
              }
              return counts.freeze();
            }

            function distinct(values: int[]): Set<int> {
              const seen: MutableSet<int> = MutableSet<int>();
              for (const value of values) { seen.add(value); }
              return seen.freeze();
            }

            function nested(): int {
              const lookup: MutableMap<int, Option<int>> = MutableMap<int, Option<int>>();
              lookup.set(1, None);
              lookup.set(2, Some(5));
              const a: int = match lookup.get(1) { None => -1, Some(inner) => match inner { None => 10, Some(v) => v, }, };
              const b: int = match lookup.get(2) { None => -1, Some(inner) => match inner { None => 10, Some(v) => v, }, };
              const c: int = match lookup.get(3) { None => -1, Some(inner) => match inner { None => 10, Some(v) => v, }, };
              return a * 100 + b * 10 + c;
            }

            function run(size: int, seed: int): int {
              const counts: Map<string, int> = tally(["b", "a", "b", "c", "b", "a"]);
              let order: string = "";
              for (const key of counts.keys()) { order = order + key; }
              const unique: Set<int> = distinct([3, 1, 3, 2, 1]);
              let sum: int = 0;
              for (const value of unique.values()) { sum = sum * 10 + value; }
              const hasB: boolean = counts.has("b");
              let flag: int = 0;
              if (hasB && !unique.has(7)) { flag = 1; }
              return order.length * 1000000 + (counts.get("b") ?? 0) * 100000 + counts.size * 10000 + unique.size * 1000 + sum + flag + nested() * 0 + seed + size * 0;
            }

            function nestedRun(size: int, seed: int): int { return nested() + size + seed; }

            function main(): string { return `${run(0, 0)} ${nestedRun(0, 0)}`; }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        // Keys in insertion order "bac"; b counted 3 times; sizes 3 and 3; set values 3, 1, 2; nested lookups 10, 5, -1.
        const string expected = "3333313 1049";
        Assert.Equal(expected, Assert.IsType<string>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
        foreach (JavaScriptEmissionProfile profile in new[] { JavaScriptEmissionProfile.Diagnostic, JavaScriptEmissionProfile.Production })
        {
            JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation.Program!, new JavaScriptEmissionOptions { Profile = profile });
            Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
            ProcessResult node = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
            Assert.Equal(expected + "\n", node.StdOut);
        }
    }

    [Fact]
    public async Task Collect_blocks_append_yields_in_order_on_both_backends()
    {
        const string source = """
            function evensSquared(values: int[]): int[] {
              return collect (const value of values) {
                if (value % 2 == 0) {
                  yield value * value;
                }
              };
            }

            function run(size: int, seed: int): int {
              const source: MutableArray<int> = MutableArray<int>(size);
              for (let index: int = 0; index < size; index = index + 1) { source[index] = (index * 7 + seed) % 1000; }
              const values: int[] = source.freeze();
              let seen: int = 0;
              const kept: int[] = collect (const value of values) {
                const scaled: int = value * 3 + seed;
                seen = seen + 1;
                if (scaled % 3 != 0) {
                  yield scaled;
                }
              };
              const pairs: int[] = collect (const value of kept) {
                if (value % 5 == 0) {
                  yield value;
                  yield value >> 1;
                }
              };
              let sum: int = 0;
              for (const value of kept) { sum = (sum + value) % 1000003; }
              return (sum + pairs.length * 7 + evensSquared([1, 2, 3, 4]).length + seen) % 1000003;
            }

            function main(): string { return `${run(10, 7)} ${run(200000, 7)}`; }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        // Reference values from the same computation written as plain JavaScript loops.
        const string expected = "1265 859099";
        Assert.Equal(expected, Assert.IsType<string>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
        foreach (JavaScriptEmissionProfile profile in new[] { JavaScriptEmissionProfile.Diagnostic, JavaScriptEmissionProfile.Production })
        {
            JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation.Program!, new JavaScriptEmissionOptions { Profile = profile });
            Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
            if (profile == JavaScriptEmissionProfile.Production)
            {
                // One loop per collect: no closure and no copy of the compiler-owned list.
                string text = javaScript.SourceText!;
                string body = text[text.IndexOf("function run(", StringComparison.Ordinal)..];
                Assert.DoesNotContain("(() =>", body, StringComparison.Ordinal);
                Assert.Contains(".push(", body, StringComparison.Ordinal);
            }
            ProcessResult node = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
            Assert.Equal(expected + "\n", node.StdOut);
        }
    }

    [Fact]
    public async Task Intent_builtins_compute_the_same_results_on_both_backends()
    {
        const string source = """
            record Item { id: int; label: string; score: int; weight: float; }

            function items(seed: int): Item[] {
              return [
                { id: 1, label: "b", score: 5 + seed, weight: 1.5 },
                { id: 2, label: "a", score: 9, weight: 0.5 },
                { id: 3, label: "c", score: 5 + seed, weight: 2.0 },
                { id: 4, label: "a", score: 1, weight: 1.0 },
              ];
            }

            function run(size: int, seed: int): string {
              const all: Item[] = items(seed);
              const threshold: int = 4 + size;
              const above: int = Count(all, item => item.score > threshold);
              const total: int = Sum(all, item => item.score);
              const mass: float = Sum(all, item => item.weight);
              const anyNine: boolean = Any(all, item => item.score == 9);
              const allPositive: boolean = All(all, item => item.score > 0);
              const firstA: int = match Find(all, item => item.label == "a") { None => -1, Some(found) => found.id, };
              const lowest: int = match MinBy(all, item => item.score) { None => -1, Some(found) => found.id, };
              const highest: int = match MaxBy(all, item => item.score) { None => -1, Some(found) => found.id, };
              let byLabel: string = "";
              for (const item of SortedBy(all, item => item.label)) { byLabel = `${byLabel}${item.id}`; }
              let byScore: string = "";
              for (const item of SortedByDescending(all, item => item.score)) { byScore = `${byScore}${item.id}`; }
              let top: string = "";
              for (const item of Top(all, 2, item => item.score)) { top = `${top}${item.id}`; }
              const labels: Map<string, int> = Tally(all, item => item.label);
              const groups: Map<string, Item[]> = GroupBy(all, item => item.label);
              const index: Map<int, Item> = IndexBy(all, item => item.id);
              let tally: string = "";
              for (const key of labels.keys()) { tally = `${tally}${key}${labels.get(key) ?? 0}`; }
              let grouped: string = "";
              for (const key of groups.keys()) {
                const members: Item[] = groups.get(key) ?? [];
                grouped = `${grouped}${key}${members.length}`;
              }
              const third: string = match index.get(3) { None => "?", Some(found) => found.label, };
              return `${above} ${total} ${mass} ${anyNine} ${allPositive} ${firstA} ${lowest} ${highest} ${byLabel} ${byScore} ${top} ${tally} ${grouped} ${third}`;
            }

            function main(): string { return `${run(0, 0)} | ${run(1, 1)}`; }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        // Count, Sum (int and float), Any, All, Find, MinBy, MaxBy, stable SortedBy and
        // SortedByDescending, Top, Tally and GroupBy in first-appearance order, IndexBy.
        const string expected = "3 20 5 true true 2 4 2 2413 2134 21 b1a2c1 b1a2c1 c | 3 22 5 true true 2 4 2 2413 2134 21 b1a2c1 b1a2c1 c";
        Assert.Equal(expected, Assert.IsType<string>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
        foreach (JavaScriptEmissionProfile profile in new[] { JavaScriptEmissionProfile.Diagnostic, JavaScriptEmissionProfile.Production })
        {
            JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation.Program!, new JavaScriptEmissionOptions { Profile = profile });
            Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
            ProcessResult node = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
            Assert.Equal(expected + "\n", node.StdOut);
        }
    }

    [Fact]
    public async Task Ascii_case_mapping_and_portable_patterns_match_on_both_backends()
    {
        const string source = """
            function run(size: int, seed: int): string {
              const text: string = "The quick, brown FOX. The fox's den\nÉcole 42 and the end";
              const lower: string = String.AsciiLower(text);
              const words: string[] = String.Matches(lower, "[a-z]+");
              const digits: string[] = String.Matches(text, "\d+");
              const tally: Map<string, int> = Tally(words, word => word);
              let top: string = "";
              for (const word of Top(tally.keys(), 2, word => tally.get(word) ?? 0)) { top = `${top}${word},`; }
              return `${String.AsciiUpper("abcÉ")} ${lower.length} ${words.length} ${String.Join(words, "|")} ${digits.length} ${top}`;
            }

            function main(): string { return run(0, 0); }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        // Copeland string literals keep backslashes, so the text holds a literal "\n" and the É is
        // left alone by ASCII case mapping on both backends.
        const string expected = "ABCÉ 57 13 the|quick|brown|fox|the|fox|s|den|n|cole|and|the|end 1 the,fox,";
        Assert.Equal(expected, Assert.IsType<string>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
        foreach (JavaScriptEmissionProfile profile in new[] { JavaScriptEmissionProfile.Diagnostic, JavaScriptEmissionProfile.Production })
        {
            JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation.Program!, new JavaScriptEmissionOptions { Profile = profile });
            Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
            ProcessResult node = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
            Assert.Equal(expected + "\n", node.StdOut);
        }
    }

    [Fact]
    public async Task JavaScript_And_CSharp_Table_Vertical_Program_Returns_8_Repeatedly()
    {
        const string source = """
            record Point { x: number; }
            enum State { Value(point: Point), Empty, }
            record table Values {
                point: Point = [{ x: 2 }];
                state: State = [State.Value({ x: 3 })];
                result: number ! string = [ok(6)];
            }
            function main(): number {
                const cell: number ! string = Values.result[0]!;
                const value: number = match cell { ok(payload) => payload, err(error) => 0, };
                const row: Values.Row = Values[0]!;
                return value + row.point.x;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));

        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation.Program!);
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        Assert.Empty(csharp.Diagnostics);

        ProcessResult firstNode = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
        ProcessResult secondNode = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));

        Assert.Equal("8\n", firstNode.StdOut);
        Assert.Equal(firstNode, secondNode);
        Assert.Equal(8d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
        Assert.Equal(8d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
    }

    [Fact]
    public async Task JavaScript_And_CSharp_Record_Closeout_Matrix_Preserves_Control_Flow_And_Exactly_Once_Order()
    {
        const string source = """
            record Point { x: number; y: number; }
            record Box { point: Point; }
            enum Choice { Some(point: Point), None, }

            function make(x: number, y: number): Point { return { x: x, y: y }; }
            function good(): Point ! string { return ok({ x: 40, y: 2 }); }
            function bad(): Point ! string { return err("bad"); }
            function consume(point: Point, later: number): number { return point.x + point.y + later; }

            function main(): number {
              let trace: number = 0;
              const nested: Box = {
                point: {
                  y: trace = trace * 10 + 2,
                  x: trace = trace * 10 + 1,
                },
              };
              const argumentOrder: number = consume(
                { x: trace = trace * 10 + 3, y: 0 },
                trace = trace * 10 + 4
              );
              const conditionalAccess: number = (if true { make(5, 0) } else { bad()! }).x;
              const enumAccess: number = (match Choice.Some(make(6, 0)) {
                Some(point) => point,
                None => bad()!,
              }).x;
              const resultAccess: number = (match good() {
                ok(point) => point,
                err(error) => bad()!,
              }).x;
              const unwrapAccess: number = good()!.y;
              const handlerAccess: number = (try { good()? } except (error) { bad()! }).x;
              const original: Point = { x: 7, y: 8 };
              const updated: Point = (original with { x: 9 }) with { y: 10 };
              const withArgument: number = consume(updated, 1);
              const shortCircuited: boolean = false && bad()!.x == 0;
              const branchValue: number = if shortCircuited { bad()!.x } else { 0 };
              return trace
                + nested.point.x + nested.point.y
                + argumentOrder
                + conditionalAccess
                + enumAccess
                + resultAccess
                + unwrapAccess
                + handlerAccess
                + original.x + original.y
                + updated.x + updated.y
                + withArgument
                + branchValue;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));

        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation.Program!);
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        Assert.Empty(csharp.Diagnostics);

        ProcessResult firstNode = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
        ProcessResult secondNode = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));

        Assert.Equal("4651\n", firstNode.StdOut);
        Assert.Equal(firstNode, secondNode);
        Assert.Equal(4651d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
        Assert.Equal(4651d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
    }

    [Fact]
    public async Task JavaScript_And_CSharp_Record_Vertical_Program_Returns_42_Repeatedly()
    {
        const string source = """
            record ScreenPoint { x: number; y: number; }
            record WorldPoint { x: number; y: number; }
            record Envelope { point: ScreenPoint; }
            enum Event { Moved(point: ScreenPoint), }
            function bad(): ScreenPoint ! string { return err("bad"); }
            function fallback(): ScreenPoint { return { x: 40, y: 2 }; }
            function recovered(): ScreenPoint { return try { bad()? } except (error) { fallback() }; }
            function moved(point: ScreenPoint): ScreenPoint {
              let updated: ScreenPoint = point;
              updated = updated with { y: 2, x: 40 };
              return updated;
            }
            function main(): number {
              const other: WorldPoint = { x: 40, y: 2 };
              const envelope: Envelope = { point: moved({ x: 1, y: 1 }) };
              const event: Event = Event.Moved(recovered());
              const recoveredPoint: ScreenPoint = match event { Moved(point) => point, };
              return envelope.point.x + recoveredPoint.y;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));

        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        ProcessResult firstNode = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");
        ProcessResult secondNode = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");

        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));

        Assert.Equal("42\n", firstNode.StdOut);
        Assert.Equal(firstNode, secondNode);
        Assert.Equal(42d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
        Assert.Equal(42d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
    }

    [Fact]
    public async Task JavaScript_And_CSharp_Preserve_Argument_And_Record_Initializer_Order()
    {
        const string source = """
            record Point { x: number; }
            function combine(first: number, point: Point): number { return first * 1000 + point.x * 10; }
            function main(): number {
              let trace: number = 0;
              const result: number = combine(
                trace = trace * 10 + 1,
                { x: trace = trace * 10 + 2 }
              );
              return result + trace;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        ProcessResult node = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");

        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));

        Assert.Equal("1132\n", node.StdOut);
        Assert.Equal(1132d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
    }

    [Fact]
    public async Task JavaScript_And_CSharp_Repeat_The_Ratified_Fallibility_Matrix_Deterministically()
    {
        const string source = """
            function good(): number ! string { return ok(4); }
            function bad(): number ! string { return err("bad"); }
            function forward(value: number ! string): number ! string { return value; }
            function inspect(value: number ! string): number {
              return match value { ok(resultValue) => resultValue, err(error) => 0, };
            }
            function successWithoutRecovery(): number {
              return try { good()? } except (error) { 90 };
            }
            function localRecovery(): number {
              return try { bad()? } except (error) { 5 };
            }
            function nestedInnerRecovery(): number {
              return try { good()?; try { bad()? } except (inner) { 6 } } except (outer) { 91 };
            }
            function outerRecovery(): number {
              return try { try { bad()? } except (inner) { bad()? } } except (outer) { 7 };
            }
            function handlerToFunction(): number ! string {
              return try { bad()? } except (error) { bad()? };
            }
            function main(): number {
              const matched: number = match good() { ok(value) => value, err(error) => 0, };
              return successWithoutRecovery() + localRecovery() + nestedInnerRecovery() + outerRecovery() + inspect(handlerToFunction()) + inspect(forward(bad())) + matched + good()!;
            }
            """;

        CopelandCompilation firstCompilation = CopelandCompiler.CompileToMir(source);
        CopelandCompilation secondCompilation = CopelandCompiler.CompileToMir(source);
        Assert.True(firstCompilation.Success, string.Join(Environment.NewLine, firstCompilation.Diagnostics));
        Assert.True(secondCompilation.Success, string.Join(Environment.NewLine, secondCompilation.Diagnostics));
        Assert.Equal(firstCompilation.MirText, secondCompilation.MirText);

        JavaScriptCompilation firstJavaScript = JavaScriptBackend.Emit(firstCompilation.MirCompilation!.Program!);
        JavaScriptCompilation secondJavaScript = JavaScriptBackend.Emit(secondCompilation.MirCompilation!.Program!);
        Assert.True(firstJavaScript.Success, string.Join(Environment.NewLine, firstJavaScript.Diagnostics));
        Assert.Equal(firstJavaScript.SourceText, secondJavaScript.SourceText);
        Assert.DoesNotContain("catch", firstJavaScript.SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("export ", firstJavaScript.SourceText, StringComparison.Ordinal);

        ProcessResult firstNode = await RunNodeAsync(firstJavaScript.SourceText + "console.log(main());\n");
        ProcessResult secondNode = await RunNodeAsync(firstJavaScript.SourceText + "console.log(main());\n");
        Assert.Equal("30\n", firstNode.StdOut);
        Assert.Equal(string.Empty, firstNode.StdErr);
        Assert.Equal(firstNode, secondNode);

        CSharpCompilation firstCSharp = CSharpBackend.Emit(firstCompilation.MirCompilation.Program!);
        CSharpCompilation secondCSharp = CSharpBackend.Emit(secondCompilation.MirCompilation.Program!);
        Assert.Empty(firstCSharp.Diagnostics);
        Assert.Equal(firstCSharp.SourceText, secondCSharp.SourceText);
        Assert.DoesNotMatch(@"\btry\s*\{", firstCSharp.SourceText);
        Assert.DoesNotMatch(@"\bcatch\s*\(", firstCSharp.SourceText);

        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(firstCSharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        Assert.Equal(30d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
        Assert.Equal(30d, Assert.IsType<double>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main")));
    }

    [Fact]
    public async Task JavaScript_And_CSharp_Observe_The_Same_Typed_Try_Except_Behavior()
    {
        const string source = """
            function bad(): number ! string { return err("bad"); }
            function main(): number {
              return try {
                try { bad()? } except (inner) { bad()? }
              } except (outer) {
                7
              };
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));

        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        ProcessResult node = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");

        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        object? csharpResult = GeneratedModuleInvoker.Invoke(generated.Assembly!, "main");

        Assert.Equal(7d, Assert.IsType<double>(csharpResult));
        Assert.Equal("7\n", node.StdOut);
        Assert.Equal(string.Empty, node.StdErr);
    }

    [Fact]
    public async Task JavaScript_And_CSharp_Classify_Unwrap_Panic_The_Same_Way()
    {
        const string source = """
            function bad(): number ! string { return err("bad"); }
            function main(): number { return bad()!; }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));

        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        ProcessResult node = await RunNodeAsync(javaScript.SourceText + "try { main(); } catch (error) { console.log(error.message); }\n");

        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        Exception panic = Assert.ThrowsAny<Exception>(() => GeneratedModuleInvoker.Invoke(generated.Assembly!, "main"));

        Assert.Equal("COPE-PANIC-UNWRAP: Result unwrap encountered err", panic.Message);
        Assert.Equal("COPE-PANIC-UNWRAP: Result unwrap encountered err\n", node.StdOut);
        Assert.Equal(string.Empty, node.StdErr);
    }

    [Fact]
    public async Task JavaScript_And_CSharp_Observe_The_Same_Result_Behavior()
    {
        const string source = """
            enum Box { Value(outcome: number ! string), }
            function good(): number ! string { return ok(4); }
            function bad(): number ! string { return err("bad"); }
            function forward(value: number ! string): number ! string { return value; }
            function observe(value: number ! string): number {
              return match value { ok(resultValue) => resultValue, err(error) => 0, };
            }
            function stored(): number ! string {
              const outcome: number ! string = good();
              const value: number = outcome?;
              return value + 1;
            }
            function failedPropagation(): number ! string {
              const value: number = bad()?;
              return value + 1;
            }
            function boxed(): Box { return Box.Value(good()); }
            function inspectBox(box: Box): number {
              return match box { Value(outcome) => observe(outcome), };
            }
            function nested(): (number ! string) ! string { return ok(ok(7)); }
            function inspectNested(): number {
              return match nested() { ok(inner) => observe(inner), err(error) => 0, };
            }
            function saved(): void ! string { return; }
            function inspectSaved(): number {
              return match saved() { ok(value) => 1, err(error) => 0, };
            }
            function main(): number {
              return observe(forward(good())) + observe(bad()) + observe(stored()) + observe(failedPropagation()) + inspectBox(boxed()) + inspectNested() + inspectSaved();
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));

        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        ProcessResult node = await RunNodeAsync(javaScript.SourceText + "console.log(main());\n");

        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        object? csharpResult = GeneratedModuleInvoker.Invoke(generated.Assembly!, "main");

        Assert.Equal(21d, Assert.IsType<double>(csharpResult));
        Assert.Equal("21\n", node.StdOut);
        Assert.Equal(string.Empty, node.StdErr);
    }

    private static async Task<ProcessResult> RunNodeAsync(string source)
    {
        string directory = Path.Combine(Path.GetTempPath(), "copeland-result-parity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string scriptPath = Path.Combine(directory, "program.js");
        try
        {
            await File.WriteAllTextAsync(scriptPath, source, new UTF8Encoding(false));
            var startInfo = new ProcessStartInfo("node")
            {
                WorkingDirectory = directory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add(scriptPath);
            using Process process = Process.Start(startInfo)!;
            string stdout = await process.StandardOutput.ReadToEndAsync();
            string stderr = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.Equal(0, process.ExitCode);
            return new ProcessResult(stdout, stderr);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    private sealed record ProcessResult(string StdOut, string StdErr);
}
