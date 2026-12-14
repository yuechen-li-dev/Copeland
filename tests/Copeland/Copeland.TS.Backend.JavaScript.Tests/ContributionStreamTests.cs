using System.Diagnostics;
using Copeland.TS.Backend.JavaScript;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.JavaScript.Tests;

public sealed class ContributionStreamTests
{
    private const string Layouts = """
        layout Wide<0px, 0px> {
            width: fill; height: fit;
            row root {
                slot list { width: 300px; height: fit; }
                slot detail { width: fill; height: fit; }
            }
        }
        layout Stacked<0px, 0px> {
            width: fill; height: fit;
            column root {
                slot list { height: fit; }
                slot detail { height: fit; }
            }
        }
        """;

    [Theory]
    [InlineData(JavaScriptEmissionProfile.Diagnostic)]
    [InlineData(JavaScriptEmissionProfile.Symbolic)]
    [InlineData(JavaScriptEmissionProfile.Production)]
    public async Task Local_channels_construct_once_in_authored_order_and_bind_without_reconstruction(JavaScriptEmissionProfile profile)
    {
        CopelandProjectCompilation compilation = Compile(Layouts + """
            function Leaf(text: string): ReactNode { return <span>{text}</span>; }
            export function Main(stacked: boolean): ReactNode {
                stream Content { list: Leaf("list"); detail: Leaf("detail"); }
                const wide = bind Wide using Content;
                const compact = bind Stacked using Content;
                if (stacked) { return compact; }
                return wide;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        Assert.Equal(2, Assert.Single(compilation.Modules).BoundCompilation!.Program.LayoutBindings.Count);
        JavaScriptCompilation emission = JavaScriptBackend.Emit(compilation.MirProjectGraph!.AggregateProgram,
            new JavaScriptEmissionOptions { Profile = profile });
        Assert.True(emission.Success, string.Join(Environment.NewLine, emission.Diagnostics));
        string script = RemoveReactImport(emission.SourceText!) + """
            const wide = Main(false);
            const compact = Main(true);
            console.log(JSON.stringify(calls));
            console.log(wide.children.length + ":" + compact.children.length);
            """;
        string output = await RunNode(script);
        Assert.Equal("[\"list\",\"detail\",\"list\",\"detail\"]\n2:2", output);
    }

    [Fact]
    public async Task Module_and_class_streams_initialize_once_and_local_streams_initialize_per_invocation()
    {
        CopelandProjectCompilation compilation = Compile(Layouts + """
            function Leaf(text: string): ReactNode { return <span>{text}</span>; }
            stream Shared { list: Leaf("module"); detail: Leaf("module detail"); }
            class Palette {
                count: int;
                constructor(): Palette { return { count: 0 }; }
                stream Content { list: Leaf("class"); detail: Leaf("class detail"); }
                View(): ReactNode { return bind Wide using Palette.Content; }
            }
            export function Main(): ReactNode {
                const first = bind Wide using Shared;
                const second = bind Stacked using Shared;
                const third = Palette.View();
                stream Content { list: Leaf("local"); detail: Leaf("local detail"); }
                return bind Wide using Content;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        Assert.Equal(2, compilation.MirProjectGraph!.AggregateProgram.ModuleValues.Count);
        JavaScriptCompilation emission = JavaScriptBackend.Emit(compilation.MirProjectGraph.AggregateProgram);
        Assert.True(emission.Success, string.Join(Environment.NewLine, emission.Diagnostics));
        string output = await RunNode(RemoveReactImport(emission.SourceText!) + "Main(); Main(); console.log(JSON.stringify(calls));");
        Assert.Equal("[\"module\",\"module detail\",\"class\",\"class detail\",\"local\",\"local detail\",\"local\",\"local detail\"]", output);
    }

    [Fact]
    public async Task Project_import_aliases_read_the_origin_owned_module_stream_without_duplicating_initialization()
    {
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Content.tsx", "Content.tsx", """
                import { createElement } from "react";
                export stream Shared { list: <span>List</span>; detail: <span>Detail</span>; }
                """),
            new CopelandProjectSource("Main.tsx", "Main.tsx", """
                import { createElement } from "react";
                import { Shared as Content } from "./Content";
                """ + Layouts + """
                export function Main(): ReactNode { return bind Wide using Content; }
                """)
        ], Options());
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string storage = Assert.Single(compilation.MirProjectGraph!.AggregateProgram.ModuleValues).Name;
        Assert.Contains("const " + storage + " = ", emitted.Files["Content.js"], StringComparison.Ordinal);
        Assert.DoesNotContain("const " + storage + " = ", emitted.Files["Main.js"], StringComparison.Ordinal);
        Assert.Contains("import { Shared as ", emitted.Files["Main.js"], StringComparison.Ordinal);
        var files = new Dictionary<string, string>(emitted.Files)
        {
            ["package.json"] = "{\"type\":\"module\"}",
            ["node_modules/react/package.json"] = "{\"type\":\"module\",\"exports\":\"./index.js\"}",
            ["node_modules/react/index.js"] = """
                export function createElement(type, props, ...children) {
                    globalThis.calls ??= [];
                    if (type === "span") globalThis.calls.push(children[0]);
                    return { type, props, children };
                }
                """,
        };
        string output = await RunNode("import { Main } from './Main.js'; Main(); Main(); console.log(JSON.stringify(globalThis.calls));", files);
        Assert.Equal("[\"List\",\"Detail\"]", output);
    }

    [Fact]
    public void Module_stream_initializers_reject_transitive_reads_of_later_module_values()
    {
        CopelandProjectCompilation compilation = Compile("""
            function ReadLater(): ReactNode { return Later.item; }
            stream First { item: ReadLater(); }
            stream Later { item: <span>Later</span>; }
            """);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Id == "COPE-STREAM-CONTENT-0007"
            && diagnostic.Message.Contains("before initialization", StringComparison.Ordinal));
    }

    [Fact]
    public void Private_class_streams_retain_class_access_control()
    {
        CopelandProjectCompilation compilation = Compile(Layouts + """
            class Palette {
                count: int;
                constructor(): Palette { return { count: 0 }; }
                private stream Content { list: <span>List</span>; detail: <span>Detail</span>; }
            }
            export function Main(): ReactNode { return bind Wide using Palette.Content; }
            """);
        Assert.Equal("COPE-CLASS-0009", Assert.Single(compilation.Diagnostics).Id);
    }

    [Theory]
    [InlineData(JavaScriptEmissionProfile.Diagnostic)]
    [InlineData(JavaScriptEmissionProfile.Symbolic)]
    [InlineData(JavaScriptEmissionProfile.Production)]
    public async Task Named_capture_initializers_use_outer_scope_and_ordered_once_only_snapshots(JavaScriptEmissionProfile profile)
    {
        CopelandProjectCompilation compilation = Compile("""
            export function main(): number {
                let current: number = 1;
                const renamed: number = 7;
                const value = capture {
                    renamed: current = current + 1,
                    second: current = current + 1,
                    outer: renamed
                } () => renamed * 100 + second * 10 + outer;
                current = 99;
                return value() + value();
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirProjectGraph!.AggregateProgram,
            new JavaScriptEmissionOptions { Profile = profile });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Equal("474", await RunNode(RemoveReactImport(emitted.SourceText!) + "console.log(main());"));
    }

    [Theory]
    [InlineData("stream Content { list: <span>First</span>; list: <span>Second</span>; }", "COPE-STREAM-CONTENT-0002")]
    [InlineData("stream Content { list: 1; detail: <span>Detail</span>; }", "COPE-STREAM-CONTENT-0003")]
    [InlineData("stream Content { list: <span>List</span>; }", "COPE-STREAM-CONTENT-0006")]
    [InlineData("stream Content { list: <span>List</span>; detail: <span>Detail</span>; extra: <span>Extra</span>; }", "COPE-STREAM-CONTENT-0005")]
    [InlineData("const Content = 1;", "COPE-STREAM-CONTENT-0004")]
    public void Invalid_channels_have_named_diagnostics(string declaration, string expected)
    {
        CopelandProjectCompilation compilation = Compile(Layouts + $$"""
            export function Main(): ReactNode {
                {{declaration}}
                return bind Wide using Content;
            }
            """);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Id == expected);
    }

    [Fact]
    public void Contribution_layouts_use_existing_spacing_and_fixed_track_css()
    {
        CopelandProjectCompilation compilation = Compile(Layouts + """
            export function Main(): ReactNode {
                stream Content { list: <span>List</span>; detail: <span>Detail</span>; }
                return bind Wide using Content;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = LayoutJavaScriptProjectEmitter.AddLayouts(
            JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!), compilation.Modules);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Contains("flex: 0 0 300px;", emitted.Files["generated/layouts.css"], StringComparison.Ordinal);
    }

    [Fact]
    public void Matching_channels_do_not_bypass_an_explicit_layout_topology_contract()
    {
        CopelandProjectCompilation compilation = Compile("""
            layout type Shell { row root { slot body; } }
            layout Invalid<0px, 0px> satisfies Shell {
                width: fill; height: fit;
                column root { slot body { height: fit; } }
            }
            stream Content { body: <span>Body</span>; }
            export function Main(): ReactNode { return bind Invalid using Content; }
            """);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Id.StartsWith("COPE-LAYOUT-TYPE-", StringComparison.Ordinal));
        Assert.Null(compilation.MirProjectGraph);
    }

    [Fact]
    public void Fixed_layout_binding_reuses_the_existing_projection_dimensions_and_origin()
    {
        CopelandProjectCompilation compilation = Compile("""
            layout Offset<24px, 12px> {
                width: 640px; height: 480px;
                column root { slot body { height: fill; } }
            }
            stream Content { body: <span>Body</span>; }
            export function Main(): ReactNode { return bind Offset using Content; }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = LayoutJavaScriptProjectEmitter.AddLayouts(
            JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!), compilation.Modules);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string css = emitted.Files["generated/layouts.css"];
        Assert.Contains("width: 640px;", css, StringComparison.Ordinal);
        Assert.Contains("height: 480px;", css, StringComparison.Ordinal);
        Assert.Contains("left: 24px;", css, StringComparison.Ordinal);
        Assert.Contains("top: 12px;", css, StringComparison.Ordinal);
        Assert.DoesNotContain("m-component-", css, StringComparison.Ordinal);
    }

    [Fact]
    public void Contribution_channels_can_use_layout_property_or_container_words()
    {
        CopelandProjectCompilation compilation = Compile("""
            layout Page<0px, 0px> {
                width: fill; height: fit;
                column root { slot width { height: fit; } slot column { height: fit; } }
            }
            stream Content { width: <span>Width</span>; column: <span>Column</span>; }
            export function Main(): ReactNode { return bind Page using Content; }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
    }

    [Theory]
    [InlineData(JavaScriptEmissionProfile.Diagnostic)]
    [InlineData(JavaScriptEmissionProfile.Symbolic)]
    [InlineData(JavaScriptEmissionProfile.Production)]
    public async Task Enum_and_option_values_keep_nominal_identity_across_emitted_modules(JavaScriptEmissionProfile profile)
    {
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("State.ts", "State.ts", """
                export enum Page { Reading, Choices }
                export record State { page: Page; selected: Option<int>; }
                export function Initial(): State { return { page: Page.Choices, selected: Some(42) }; }
                """),
            new CopelandProjectSource("Main.ts", "Main.ts", """
                import { State, Initial } from "./State";
                export function Main(): int {
                    const state: State = Initial();
                    const selected: int = match state.selected { Some(id) => id, None => 0 };
                    return match state.page { Reading => 0, Choices => selected };
                }
                """)
        ], Options());
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!,
            new JavaScriptEmissionOptions { Profile = profile });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        var files = new Dictionary<string, string>(emitted.Files) { ["package.json"] = "{\"type\":\"module\"}" };
        Assert.Equal("42", await RunNode("import { Main } from './Main.js'; console.log(Main());", files));
    }

    [Theory]
    [InlineData(JavaScriptEmissionProfile.Diagnostic)]
    [InlineData(JavaScriptEmissionProfile.Symbolic)]
    [InlineData(JavaScriptEmissionProfile.Production)]
    public async Task Imported_collection_helpers_evaluate_callbacks_once_and_freeze_snapshots_in_checked_profiles(JavaScriptEmissionProfile profile)
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Copeland.slnx")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        string collections = File.ReadAllText(Path.Combine(directory!.FullName,
            "samples/copeland-ts/react-friction-m0/src/Collections.ts"));
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Collections.ts", "Collections.ts", collections),
            new CopelandProjectSource("Main.ts", "Main.ts", """
                import { Map, Filter, Append, Reverse } from "./Collections";
                export function Main(counts: MutableArray<int>): int[] {
                    const source: int[] = [1, 2, 3];
                    const mapped: int[] = Map<int, int>(source, capture { counts } (value: int) => {
                        counts[0] = counts[0] + 1;
                        return value * 2;
                    });
                    const filtered: int[] = Filter<int>(mapped, capture { counts } (value: int) => {
                        counts[1] = counts[1] + 1;
                        return value != 4;
                    });
                    const empty: int[] = Map<int, int>([], capture { counts } (value: int) => {
                        counts[0] = counts[0] + 1;
                        return value;
                    });
                    return Reverse<int>(Append<int>(filtered, 8));
                }
                """)
        ], Options());
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!,
            new JavaScriptEmissionOptions { Profile = profile });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        var files = new Dictionary<string, string>(emitted.Files) { ["package.json"] = "{\"type\":\"module\"}" };
        string output = await RunNode("""
            import { Main } from './Main.js';
            const counts = [0, 0];
            const result = Main(counts);
            console.log(JSON.stringify({ result, counts, frozen: Object.isFrozen(result) }));
            """, files);
        // Production relies on the type system for array immutability and leaves arrays unfrozen,
        // which keeps V8's fast paths for join, spread and copying.
        string frozen = profile == JavaScriptEmissionProfile.Production ? "false" : "true";
        Assert.Equal($"{{\"result\":[8,6,2],\"counts\":[3,3],\"frozen\":{frozen}}}", output);
    }

    [Fact]
    public async Task Node_facades_project_record_snapshots_and_validate_demand_driven_callbacks()
    {
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Data.ts", "Data.ts", """
                export record Item { id: int; labels: string[]; }
                export function __cope_node_export_0(): int { return 31; }
                export function arg0(value: int): int { return value; }
                export function braces(): string { return "literal } function Main("; }
                export function Update(item: Item, transform: (value: Item) => Item): Item {
                    if (item.id < 0) {
                        return item;
                    }
                    return transform(item);
                }
                """),
            new CopelandProjectSource("Main.ts", "Main.ts", """
                import { Item, Update } from "./Data";
                export record Packet { items: Item[]; }
                export function Main(packet: Packet, transform: (value: Item) => Item): Packet {
                    const items = MutableList<Item>();
                    for (const item of packet.items) {
                        items.append(Update(item, transform));
                    }
                    return { items: items.freeze() };
                }
                """)
        ], Options());
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        var options = new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production };
        Assert.DoesNotContain("Main.node.js", JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!, options).Files.Keys);
        JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(
            compilation.MirProjectGraph!, options with { EmitNodeInterop = true });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Contains("function __cope_callable_invoke", emitted.Files["__copeland-runtime.js"], StringComparison.Ordinal);
        Assert.DoesNotContain("function __cope_callable_invoke", emitted.Files["Main.js"], StringComparison.Ordinal);
        Assert.Contains("from \"./__copeland-runtime.js\"", emitted.Files["Main.js"], StringComparison.Ordinal);
        var reserved = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!, options with
        {
            EmitNodeInterop = true,
            ProjectEntryOutputPath = "__copeland-runtime.js",
        });
        Assert.DoesNotContain("__copeland-runtime.js", reserved.Files.Keys);
        Assert.Contains("from \"./__copeland-runtime-1.js\"", reserved.Files["Main.js"], StringComparison.Ordinal);
        var files = new Dictionary<string, string>(emitted.Files) { ["package.json"] = "{\"type\":\"module\"}" };
        Assert.Equal("ok", await RunNode("""
            import assert from 'node:assert/strict';
            import { Main } from './Main.node.js';
            import { __cope_node_export_0, arg0, braces } from './Data.node.js';
            assert.equal(__cope_node_export_0(), 31);
            assert.equal(arg0(42), 42);
            assert.equal(braces(), 'literal } function Main(');
            const packet = { items: [{ id: -1, labels: [] }, { id: 4, labels: ['original'] }] };
            const visited = [];
            const result = Main(packet, item => {
                visited.push(item.id);
                assert.deepEqual(Reflect.ownKeys(item), ['id', 'labels']);
                item.labels.push('changed');
                return { id: item.id + 1, labels: item.labels };
            });
            assert.deepEqual(visited, [4]);
            assert.deepEqual(result, { items: [{ id: -1, labels: [] }, { id: 5, labels: ['original', 'changed'] }] });
            assert.deepEqual(packet.items[1].labels, ['original']);
            assert.throws(() => Main(packet, () => ({ id: false, labels: [] })), /expected int/);
            assert.throws(() => Main(packet, 7), /expected function/);
            assert.throws(() => Main({ items: [{ id: 4 }] }, value => value), /expected fields for Item/);
            assert.throws(() => Main({ items: new Array(1) }, value => value), /expected a dense array/);
            console.log('ok');
            """, files));
    }

    [Fact]
    public async Task Node_facade_materializes_text_documents_and_evaluates_text_slots_once()
    {
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Main.tsx", "Main.tsx", """
                export function Page(next: () => string): Document {
                    return <Document>
                        <Heading level="2">Hello, {next()}</Heading>
                        <Paragraph>Use the author's **semantics** and [links](/guide/).</Paragraph>
                        <CodeBlock language="tsx">
                export function Example() {
                <Box>{example}</Box>
                }
                        </CodeBlock>
                    </Document>;
                }
                """),
        ], new CopelandCompilationOptions { ProjectTypes = CopelandProjectTypeSet.TextDocuments });
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production, EmitNodeInterop = true });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Contains("ReadonlyArray<Readonly<", emitted.Files["Main.node.d.ts"], StringComparison.Ordinal);
        var files = new Dictionary<string, string>(emitted.Files) { ["package.json"] = "{\"type\":\"module\"}" };
        Assert.Equal("ok", await RunNode("""
            import assert from 'node:assert/strict';
            import { Page } from './Main.node.js';
            let calls = 0;
            const parts = Page(() => { calls++; return 'Copeland'; });
            assert.equal(calls, 1);
            assert.ok(Object.isFrozen(parts));
            assert.ok(parts.every(Object.isFrozen));
            assert.ok(parts.some(part => part.tag === 'Open' && part.payload.node.tag === 'Heading' && part.payload.node.payload.level === '2'));
            assert.ok(parts.some(part => part.tag === 'Open' && part.payload.node.tag === 'Link' && part.payload.node.payload.target === '/guide/'));
            assert.ok(parts.some(part => part.tag === 'Run' && part.payload.text.includes("author's")));
            assert.ok(parts.some(part => part.tag === 'Run' && part.payload.text.replaceAll('\r\n', '\n') === 'export function Example() {\n<Box>{example}</Box>\n}'));
            assert.ok(parts.some(part => part.tag === 'Run' && part.payload.text === 'Copeland'));
            console.log('ok');
            """, files));
    }

    [Fact]
    public async Task Node_array_snapshot_fusion_preserves_raw_freeze_and_boundary_isolation()
    {
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Main.ts", "Main.ts", """
                export function Snapshot(input: int[], combine: (a: int, b: int, c: int, d: int) => int): int[] {
                    const buffer = MutableArray<int>(2);
                    buffer[0] = input[0];
                    buffer[1] = combine(buffer[0], 2, 3, 4);
                    buffer[0] = input[0];
                    return buffer.freeze();
                }

                export function MaybeCopy(input: int[], useInput: boolean): int[] {
                    const buffer = MutableArray<int>(1);
                    if (useInput) { return input; }
                    buffer[0] = input[0];
                    return buffer.freeze();
                }

                export function Fresh(value: int): int[] { return [value, 2]; }

                export function Captured(value: int): int {
                    const thunk: () => int = capture { value } () => value + 1;
                    return thunk();
                }
                """),
        ], Options());
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production, EmitNodeInterop = true });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string main = emitted.Files["Main.js"];
        Assert.Matches(@"function Snapshot\([^)]* = undefined\)", main);
        Assert.DoesNotMatch(@"function MaybeCopy\([^)]* = undefined\)", main);
        Assert.DoesNotContain("__cope_callable_invoke(combine,", main, StringComparison.Ordinal);

        var files = new Dictionary<string, string>(emitted.Files) { ["package.json"] = "{\"type\":\"module\"}" };
        files["Main.js"] += "\nexport { __cope_callable_ref as testCarrier };\n";
        Assert.Equal("ok", await RunNode("""
            import assert from 'node:assert/strict';
            import { Snapshot as rawSnapshot, testCarrier } from './Main.js';
            import { Snapshot, MaybeCopy, Fresh, Captured } from './Main.node.js';
            let reads = 0;
            let value = 1;
            const input = [];
            Object.defineProperty(input, 0, { get() { reads++; return value; } });
            const first = Snapshot(input, (...args) => {
                assert.deepEqual(args, [1, 2, 3, 4]);
                value = -1;
                return 10;
            });
            assert.equal(reads, 1);
            assert.deepEqual(first, [1, 10]);
            first[0] = 7;
            assert.deepEqual(Snapshot(input, () => 9), [-1, 9]);
            assert.throws(() => Snapshot(new Array(1), () => assert.fail()), /expected a dense array/);
            assert.throws(() => Snapshot([1], () => 'bad'), /expected int/);
            assert.equal(rawSnapshot.length, 2);
            assert.throws(() => rawSnapshot([1], () => 2, true), /invariant failure/);
            const signature = '(named:int,named:int,named:int,named:int)->named:int';
            const carrier = testCarrier(signature, (a, b, c, d) => a + b + c + d);
            const wrong = testCarrier('()->named:int', () => assert.fail());
            assert.throws(() => rawSnapshot([1], wrong), /invariant failure/);
            const raw = rawSnapshot([1], carrier, true);
            assert.deepEqual(raw, [1, 10]);
            assert.equal(Object.isFrozen(raw), true);
            const plain = [3];
            const copied = MaybeCopy(plain, true);
            assert.notEqual(copied, plain);
            assert.deepEqual(copied, [3]);
            assert.equal(Object.isFrozen(MaybeCopy(plain, false)), false);
            const fresh = Fresh(8);
            assert.deepEqual(fresh, [8, 2]);
            fresh[0] = 0;
            assert.deepEqual(Fresh(8), [8, 2]);
            assert.equal(Captured(4), 5);
            assert.equal(Captured(8), 9);
            console.log('ok');
            """, files));
    }

    [Fact]
    public async Task Node_facades_project_tagged_values_across_modules_and_callback_boundaries()
    {
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Data.ts", "Data.ts", """
                export enum Choice { Stop, Message(text: string, attempts: int) }

                export function Transform(input: Option<Choice>,
                    handler: (value: Choice) => Option<Choice> ! string): Option<Choice> ! string {
                    return match input {
                        Some(choice) => handler(choice),
                        None => ok(None),
                    };
                }
                """),
            new CopelandProjectSource("Main.ts", "Main.ts", """
                import { Choice, Transform } from "./Data";

                export function RoundTrip(input: Option<Choice>,
                    handler: (value: Choice) => Option<Choice> ! string): Option<Choice> ! string {
                    return Transform(input, handler);
                }

                export function Save(accept: boolean): void ! string {
                    if (accept) { return; }
                    return err("failed");
                }
                """)
        ], Options());
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production, EmitNodeInterop = true });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string declarations = emitted.Files["Main.node.d.ts"];
        Assert.Contains("tag: \"None\"", declarations, StringComparison.Ordinal);
        Assert.Contains("tag: \"Message\"; payload: { \"text\": string; \"attempts\": number }", declarations, StringComparison.Ordinal);
        Assert.Contains("tag: \"err\"; \"error\": string", declarations, StringComparison.Ordinal);
        var files = new Dictionary<string, string>(emitted.Files) { ["package.json"] = "{\"type\":\"module\"}" };
        Assert.Equal("ok", await RunNode("""
            import assert from 'node:assert/strict';
            import { RoundTrip, Save } from './Main.node.js';
            const none = { tag: 'None' };
            const message = { tag: 'Message', payload: { text: '', attempts: 3 } };
            const some = { tag: 'Some', value: message };
            assert.deepEqual(RoundTrip(none, () => assert.fail()), { tag: 'ok', value: none });
            assert.deepEqual(RoundTrip(some, value => {
                assert.deepEqual(value, message);
                return { tag: 'ok', value: { tag: 'Some', value } };
            }), { tag: 'ok', value: some });
            assert.deepEqual(RoundTrip(some, () => ({ tag: 'err', error: 'host' })), { tag: 'err', error: 'host' });
            assert.deepEqual(Save(true), { tag: 'ok' });
            assert.deepEqual(Save(false), { tag: 'err', error: 'failed' });
            assert.throws(() => RoundTrip({ tag: 'Unknown' }, () => assert.fail()), /unknown tag/);
            assert.throws(() => RoundTrip({ tag: 'Some' }, () => assert.fail()), /payload fields/);
            assert.throws(() => RoundTrip(some, () => ({ tag: 'err', error: 9 })), /expected string/);
            assert.throws(() => RoundTrip({ tag: 'Some', value: { tag: 'Message', payload: {} } }, () => assert.fail()), /payload fields/);
            console.log('ok');
            """, files));
    }

    [Fact]
    public async Task Option_type_parameters_with_the_same_spelling_retain_their_generic_owner()
    {
        CopelandProjectCompilation compilation = Compile("""
            function First<T>(value: T): Option<T> { return Some(value); }
            function Second<T>(value: T): Option<T> { return Some(value); }
            export function Main(): int {
                const first: Option<int> = First<int>(41);
                const second: Option<string> = Second<string>("yes");
                const selectedNumber: int = match first { Some(value) => value, None => 0 };
                const extra: int = match second { Some(value) => if value == "yes" { 1 } else { 0 }, None => 0 };
                return selectedNumber + extra;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirProjectGraph!.AggregateProgram);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Equal("42", await RunNode(RemoveReactImport(emitted.SourceText!) + "console.log(Main());"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Generic_parameter_shadowing_does_not_expose_private_module_types(bool outsideGenericScope)
    {
        string outside = outsideGenericScope ? "function Invalid(value: Item): int { return 0; }" : "";
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Hidden.ts", "Hidden.ts", "record Item { id: int; }"),
            new CopelandProjectSource("Main.ts", "Main.ts", """
                export function Identity<Item>(value: Item): Item { return value; }
                export function Main(): int { return Identity<int>(42); }
                """ + outside)
        ], Options());
        if (outsideGenericScope)
        {
            Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Id == "COPE-MODULE-0007");
        }
        else
        {
            Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        }
    }

    [Fact]
    public void Imported_generic_external_binding_conflicts_receive_an_exact_repair()
    {
        var options = new CopelandCompilationOptions
        {
            TsXmlProfile = CopelandTsXmlProfile.ReactM0,
            NpmPackages = Options().NpmPackages.Concat([
                new CopelandNpmPackageContract("other", "1.0.0", [new CopelandNpmFunctionContract("createElement", [], "ReactNode")])
            ]).ToArray(),
        };
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("UI.tsx", "UI.tsx", """
                import { createElement } from "react";
                export function Label<T>(value: T): ReactNode { return <span>Label</span>; }
                """),
            new CopelandProjectSource("Main.tsx", "Main.tsx", """
                import { createElement } from "other";
                import { Label } from "./UI";
                export function Main(): ReactNode { return Label<int>(42); }
                """)
        ], options);
        Assert.Contains(compilation.Diagnostics, diagnostic => diagnostic.Id == "COPE-GENERIC-0010"
            && diagnostic.Message.Contains("Rename the conflicting external import", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Production_node_facade_never_lets_null_or_undefined_stand_in_for_an_option_or_value()
    {
        // Production stores None as null internally, so the facade must be the only way JS values
        // enter: absence has to arrive as an explicit { tag: "None" }, never as null or undefined.
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Main.ts", "Main.ts", """
                export record Item { id: int; note: Option<string>; }

                export function Describe(item: Option<Item>): string {
                    return match item {
                        None => "none",
                        Some(found) => match found.note { None => `${found.id}:-`, Some(text) => `${found.id}:${text}`, },
                    };
                }

                export function Id(item: Item): int { return item.id; }

                export function Ask(source: () => Option<int>): int {
                    return match source() { None => -1, Some(value) => value, };
                }

                export function Lookup(id: int): Option<Item> {
                    if (id == 0) { return None; }
                    return Some({ id: id, note: None });
                }
                """),
        ], Options());
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production, EmitNodeInterop = true });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        var files = new Dictionary<string, string>(emitted.Files) { ["package.json"] = "{\"type\":\"module\"}" };
        Assert.Equal("ok", await RunNode("""
            import assert from 'node:assert/strict';
            import { Describe, Id, Ask, Lookup } from './Main.node.js';

            assert.equal(Describe({ tag: 'None' }), 'none');
            assert.equal(Describe({ tag: 'Some', value: { id: 4, note: { tag: 'None' } } }), '4:-');
            assert.equal(Describe({ tag: 'Some', value: { id: 4, note: { tag: 'Some', value: 'x' } } }), '4:x');
            for (const absent of [undefined, null]) {
                assert.throws(() => Describe(absent), TypeError);
                assert.throws(() => Describe({ tag: 'Some', value: absent }), TypeError);
                assert.throws(() => Describe({ tag: 'Some', value: { id: 4, note: absent } }), TypeError);
                assert.throws(() => Id(absent), TypeError);
                assert.throws(() => Ask(() => absent), TypeError);
            }
            assert.throws(() => Describe({ tag: 'Some' }), TypeError);
            assert.throws(() => Describe({ tag: 'Nothing' }), TypeError);
            assert.equal(Ask(() => ({ tag: 'None' })), -1);
            assert.equal(Ask(() => ({ tag: 'Some', value: 9 })), 9);
            assert.deepEqual(Lookup(0), { tag: 'None' });
            assert.deepEqual(Lookup(3), { tag: 'Some', value: { id: 3, note: { tag: 'None' } } });
            console.log('ok');
            """, files));
    }

    [Fact]
    public async Task Json_intrinsics_work_in_several_modules_of_one_project()
    {
        CopelandProjectCompilation compilation = CopelandProjectCompiler.CompileToMir(
        [
            new CopelandProjectSource("Model.ts", "Model.ts", """
                export record Item { sku: string; qty: int; }
                export function parseItem(text: string): Item ! JsonDecodeError { return jsonDecode<Item>(text); }
                export function itemText(item: Item): string { return jsonEncode(item)!; }
                """),
            new CopelandProjectSource("Main.ts", "Main.ts", """
                import { Item, parseItem, itemText } from "./Model";
                export function Main(): string {
                    const items: Item[] ! JsonDecodeError = jsonDecode<Item[]>(`[{"sku":"a","qty":1}]`);
                    const first: string = match items { ok(list) => jsonEncode(list)!, err(error) => error.path, };
                    const second: string = match parseItem(`{"sku":"b"}`) { ok(item) => itemText(item), err(error) => error.path, };
                    return first + " " + second;
                }
                """),
        ], Options());
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        foreach (JavaScriptEmissionProfile profile in new[] { JavaScriptEmissionProfile.Diagnostic, JavaScriptEmissionProfile.Production })
        {
            JavaScriptProjectCompilation emitted = JavaScriptProjectEmitter.Emit(compilation.MirProjectGraph!, new JavaScriptEmissionOptions { Profile = profile });
            Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
            var files = new Dictionary<string, string>(emitted.Files) { ["package.json"] = "{\"type\":\"module\"}" };
            Assert.Equal("[{\"sku\":\"a\",\"qty\":1}] $.qty", await RunNode("""
                import { Main } from './Main.js';
                console.log(Main());
                """, files));
        }
    }

    private static CopelandProjectCompilation Compile(string source)
        => CopelandProjectCompiler.CompileToMir(
            [new CopelandProjectSource("Main.tsx", "Main.tsx", "import { createElement } from \"react\";\n" + source)], Options());

    private static CopelandCompilationOptions Options() => new()
    {
        TsXmlProfile = CopelandTsXmlProfile.ReactM0,
        NpmPackages = [new CopelandNpmPackageContract("react", "19.2.7", [new CopelandNpmFunctionContract("createElement", [], "ReactNode")])],
    };

    // This small host measures generated evaluation counts. Real React/DOM
    // interaction is qualified separately by the friction browser corpus.
    private static string RemoveReactImport(string source)
    {
        string code = string.Join("\n", source.Split('\n').Where(line => !line.StartsWith("import ", StringComparison.Ordinal)));
        return """
            const calls = [];
            function createElement(type, props, ...children) {
                if (type === "span") calls.push(children[0]);
                return { type, props, children };
            }
            """ + "\n" + code;
    }

    private static async Task<string> RunNode(string source, IReadOnlyDictionary<string, string>? files = null)
    {
        string directory = Path.Combine(Path.GetTempPath(), "copeland-stream-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            if (files is not null)
            {
                foreach ((string fileName, string text) in files)
                {
                    string target = Path.GetFullPath(Path.Combine(directory, fileName));
                    Assert.StartsWith(directory + Path.DirectorySeparatorChar, target, StringComparison.OrdinalIgnoreCase);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    await File.WriteAllTextAsync(target, text);
                }
            }
            string path = Path.Combine(directory, "probe.mjs");
            await File.WriteAllTextAsync(path, source);
            var start = new ProcessStartInfo("node") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            start.ArgumentList.Add(path);
            using Process process = Process.Start(start)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
                throw new TimeoutException("The generated stream probe did not complete within 30 seconds.");
            }
            Assert.True(process.ExitCode == 0, await errors);
            return (await output).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
