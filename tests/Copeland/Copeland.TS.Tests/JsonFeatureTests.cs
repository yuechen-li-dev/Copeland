using Copeland.TS.Compiler;
using Copeland.TS.Mir;
using Xunit;

namespace Copeland.TS.Tests;

// CTS-JSON-M0a frontend rules: what has a JSON mapping, the reserved names, and that only programs
// that use JSON get the compiler-owned JSON types.
public sealed class JsonFeatureTests
{
    private const string Types = """
        record Item { sku: string; qty: int; price?: float; }
        enum Status { Paid, Open }
        """;

    [Fact]
    public void Intrinsics_lower_to_typed_native_calls_in_ordinary_result_positions()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(Types + """
            function encode(item: Item): string ! JsonEncodeError { return jsonEncode(item); }
            function propagate(item: Item): string ! JsonEncodeError {
                const text: string = jsonEncode(item)?;
                return text;
            }
            function decode(text: string): Item ! JsonDecodeError { return jsonDecode<Item>(text); }
            function strict(text: string): Item[] ! JsonDecodeError { return jsonDecodeStrict<Item[]>(text); }
            function path(text: string): string {
                return match jsonDecode<Status>(text) { ok(status) => "ok", err(error) => error.path + error.expected, };
            }
            """);

        Assert.True(compilation.Success, Describe(compilation));
        MirProgram program = compilation.MirCompilation!.Program!;
        Assert.Contains(program.Enums, definition => definition.Name == MirJson.EncodeErrorEnum);
        Assert.Contains(program.Enums, definition => definition.Name == MirJson.DecodeErrorKindEnum);
        MirRecordDefinition error = Assert.Single(program.Records, record => record.Name == MirJson.DecodeErrorRecord);
        Assert.Equal(new[] { "kind", "path", "expected" }, error.Fields.Select(field => field.Name));
        Assert.Contains("call jsonEncode(item)", compilation.MirText, StringComparison.Ordinal);
        Assert.Contains("call jsonDecodeStrict(text)", compilation.MirText, StringComparison.Ordinal);
    }

    [Fact]
    public void Programs_that_do_not_use_json_get_no_json_types()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(Types + """
            function main(item: Item): int { return item.qty; }
            """);

        Assert.True(compilation.Success, Describe(compilation));
        MirProgram program = compilation.MirCompilation!.Program!;
        Assert.DoesNotContain(program.Records, record => record.Name == MirJson.DecodeErrorRecord);
        Assert.DoesNotContain(program.Enums, definition => definition.Name.StartsWith("Json", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("long", "'long'")]
    [InlineData("(value: int) => int", "no JSON mapping")]
    [InlineData("MutableMap<string, int>", "is mutable")]
    [InlineData("MutableSet<int>", "is mutable")]
    [InlineData("int ! string", "no JSON mapping")]
    public void Types_without_a_json_mapping_are_reported_with_their_path(string fieldType, string message)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir($$"""
            record Holder { inner: Inner; }
            record Inner { value: {{fieldType}}; }
            function encode(holder: Holder): string ! JsonEncodeError { return jsonEncode(holder); }
            """);

        var diagnostic = Assert.Single(compilation.Diagnostics, item => item.Id == "COPE-JSON-0001");
        Assert.Contains("$.inner.value", diagnostic.Message, StringComparison.Ordinal);
        Assert.Contains(message, diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Decode_targets_are_checked_like_encode_operands()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            record Holder { values: long[]; }
            function decode(text: string): Holder ! JsonDecodeError { return jsonDecode<Holder>(text); }
            """);

        var diagnostic = Assert.Single(compilation.Diagnostics, item => item.Id == "COPE-JSON-0001");
        Assert.Contains("$.values[]", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_payload_or_union_member_field_named_kind_collides_with_the_tag()
    {
        CopelandCompilation payload = CopelandCompiler.CompileToMir("""
            enum Event { Click(kind: int), Close }
            function encode(event: Event): string ! JsonEncodeError { return jsonEncode(event); }
            """);
        Assert.Contains(payload.Diagnostics, item => item.Id == "COPE-JSON-0002");

        CopelandCompilation union = CopelandCompiler.CompileToMir("""
            record Circle { kind: string; radius: float; }
            record Square { side: int; }
            type Shape = Circle | Square;
            function encode(shape: Shape): string ! JsonEncodeError { return jsonEncode(shape); }
            """);
        Assert.Contains(union.Diagnostics, item => item.Id == "COPE-JSON-0002");

        CopelandCompilation record = CopelandCompiler.CompileToMir("""
            record Plain { kind: string; }
            function encode(plain: Plain): string ! JsonEncodeError { return jsonEncode(plain); }
            """);
        Assert.True(record.Success, Describe(record));
    }

    [Fact]
    public void Nested_options_are_rejected()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            record Holder { value: Option<Option<int>>; }
            function encode(holder: Holder): string ! JsonEncodeError { return jsonEncode(holder); }
            """);

        Assert.Contains(compilation.Diagnostics, item => item.Id == "COPE-JSON-0003");
    }

    [Theory]
    [InlineData("function jsonEncode(value: int): int { return value; }")]
    [InlineData("record JsonDecodeError { message: string; }")]
    [InlineData("enum JsonEncodeError { Failed }")]
    [InlineData("function main(): int { const jsonDecode: int = 1; return jsonDecode; }")]
    [InlineData("function main(jsonDecodeStrict: int): int { return jsonDecodeStrict; }")]
    [InlineData("function main(): int { const encoder = jsonEncode; return 0; }")]
    [InlineData("function main(): string { return jsonEncode(1, 2)!; }")]
    [InlineData("function main(): int { return jsonDecode<int, int>(\"1\")!; }")]
    public void Reserved_names_and_wrong_shapes_are_rejected(string source)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);

        Assert.Contains(compilation.Diagnostics, item => item.Id == "COPE-JSON-0004");
    }

    [Fact]
    public void Decoding_requires_an_explicit_target_type()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            record Item { sku: string; }
            function decode(text: string): Item ! JsonDecodeError { return jsonDecode(text); }
            """);

        var diagnostic = Assert.Single(compilation.Diagnostics, item => item.Id == "COPE-JSON-0005");
        Assert.Contains("jsonDecode<Order[]>(text)", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Generic_type_parameters_have_no_json_mapping()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function encode<T>(value: T): string ! JsonEncodeError { return jsonEncode(value); }
            """);

        Assert.Contains(compilation.Diagnostics, item => item.Id == "COPE-JSON-0001" && item.Message.Contains("concrete type", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{\"sku\":\"a\",\"qty\":1,\"qtty\":1}", "UnknownField at $.qtty, expected no field")]
    [InlineData("{\"sku\":\"a\"}", "MissingField at $.qty, expected int")]
    [InlineData("{\"sku\":\"a\",\"qty\":1.5}", "OutOfRange at $.qty, expected int")]
    [InlineData("{\"sku\":null,\"qty\":1}", "NullNotAllowed at $.sku, expected string")]
    public void Compile_time_json_assets_report_strict_decode_errors(string json, string message)
    {
        CopelandCompilation compilation = CompileWithAsset("""
            record Item { sku: string; qty: int; }
            function main(): int { const item: Item = jsonAsset("item.json"); return item.qty; }
            """, json);

        var diagnostic = Assert.Single(compilation.Diagnostics, item => item.Id == "COPE-JSON-ASSET-0003");
        Assert.Contains(message, diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Compile_time_json_asset_syntax_errors_are_reported()
    {
        CopelandCompilation compilation = CompileWithAsset("""
            record Item { sku: string; }
            function main(): string { const item: Item = jsonAsset("item.json"); return item.sku; }
            """, "{\"sku\":");

        Assert.Contains(compilation.Diagnostics, item => item.Id == "COPE-JSON-ASSET-0003" && item.Message.Contains("not valid JSON", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("record Holder { counts: Map<string, int>; } function main(): int { const holder: Holder = jsonAsset(\"item.json\"); return 0; }", "COPE-JSON-ASSET-0001")]
    [InlineData("record Item { sku: string; } function main(): int { const value: Item = { sku: jsonAsset(\"item.json\") }; return 0; }", "COPE-JSON-ASSET-0001")]
    [InlineData("record Item { sku: string; } function main(): int { let item: Item = jsonAsset(\"item.json\"); return 0; }", "COPE-JSON-ASSET-0001")]
    [InlineData("record Item { sku: string; } function main(): int { const item: Item = jsonAsset(\"item.tson\"); return 0; }", "COPE-JSON-ASSET-0002")]
    [InlineData("record Item { sku: string; } function main(): int { const item: Item = jsonAsset(\"missing.json\"); return 0; }", "COPE-JSON-ASSET-0002")]
    public void Compile_time_json_assets_reject_unsupported_uses(string source, string id)
    {
        CopelandCompilation compilation = CompileWithAsset(source, "{\"sku\":\"a\"}");

        Assert.Contains(compilation.Diagnostics, item => item.Id == id);
    }

    [Fact]
    public void Tson_assets_point_json_files_to_json_asset()
    {
        CopelandCompilation compilation = CompileWithAsset("""
            const $schema: string = "copeland://tests/json-asset";
            record Item { sku: string; }
            function main(): string { const item: Item = tsonAsset("item.json"); return item.sku; }
            """, "{\"sku\":\"a\"}");

        Assert.Contains(compilation.Diagnostics, item => item.Id == "COPE-TSON-ASSET-0002" && item.Message.Contains("jsonAsset", StringComparison.Ordinal));
    }

    private static CopelandCompilation CompileWithAsset(string source, string json)
        => CopelandCompiler.CompileToMir(source, new CopelandCompilationOptions
        {
            SourcePath = "/project/main.ts",
            ProjectRoot = "/project",
            AssetSource = new MemoryAssetSource(("/project/item.json", json)),
        });

    private sealed class MemoryAssetSource(params (string Path, string Text)[] files) : ICopelandAssetSource
    {
        private readonly Dictionary<string, string> files = files.ToDictionary(file => Path.GetFullPath(file.Path), file => file.Text);

        public bool TryRead(string normalizedPath, out string? sourceText)
            => files.TryGetValue(Path.GetFullPath(normalizedPath), out sourceText);
    }

    private static string Describe(CopelandCompilation compilation)
        => string.Join(Environment.NewLine, compilation.Diagnostics.Select(diagnostic => $"{diagnostic.Id}: {diagnostic.Message}"));
}
