using System.Diagnostics;
using System.Text;
using Copeland.TS.Backend.CSharp;
using Copeland.TS.Backend.JavaScript;
using Copeland.TS.Compiler;
using Xunit;

namespace Copeland.TS.Backend.CSharp.Tests.Runtime;

// CTS-JSON-M1..M3: jsonEncode and jsonDecode produce the same text, values and errors on .NET and on
// both JavaScript profiles, and encoded text is byte-identical to JSON.stringify.
public sealed class JsonBackendParityTests
{
    private const string SampleDeclarations = """
        record Point { x: float; y: float; }
        record Circle { radius: float; }
        record Square { side: int; }
        type Shape = Circle | Square;
        enum Color { Red, Green }
        enum Event { Click(at: Point, button: int), Close }
        record Sample {
          name: string;
          note?: string;
          missing?: int;
          color: Color;
          shapes: Shape[];
          events: Event[];
          counts: Map<string, int>;
          byId: Map<int, string>;
          tags: Set<int>;
          maybe: Option<int>[];
          floats: float[];
          ints: int[];
        }

        function sampleText(): string {
          return "q" + String.FromCode(34) + "b" + String.FromCode(92) + String.FromCode(10) + String.FromCode(1)
            + String.FromCode(31) + String.FromCode(127) + String.FromCode(8232) + "é"
            + String.FromCode(55357) + String.FromCode(56832) + String.FromCode(55296) + "z" + String.FromCode(57343);
        }

        function sample(): Sample {
          const counts = MutableMap<string, int>();
          counts.set("b", 1);
          counts.set("10", 2);
          counts.set("2", 3);
          counts.set("a b", 4);
          const byId = MutableMap<int, string>();
          byId.set(7, "seven");
          byId.set(-1, "minus");
          const tags = MutableSet<int>();
          tags.add(3);
          tags.add(1);
          tags.add(3);
          const circle: Circle = { radius: 1.5 };
          const square: Square = { side: 2 };
          const first: Shape = circle;
          const second: Shape = square;
          return {
            name: sampleText(),
            note: "hi",
            color: Color.Green,
            shapes: [first, second],
            events: [Event.Click({ x: 0.1, y: 2.0 }, 1), Event.Close],
            counts: counts.freeze(),
            byId: byId.freeze(),
            tags: tags.freeze(),
            maybe: [Some(1), None],
            floats: [0.1, 1e21, 1e20, 1.5e-7, 0.000001, 0.0 * -1.0, 123456789012345680000.0, 5e-324,
              1.7976931348623157e308, 100.0, -3.25, 1e-7, 0.30000000000000004, 2.5e25, -1e-10],
            ints: [-2147483648, 0, 2147483647],
          };
        }
        """;

    // The same value as a plain JavaScript object, for comparison with JSON.stringify. A Map is the
    // object Object.fromEntries builds from it, so array-index keys come first.
    private const string SamplePlainJavaScript = """
        const sampleName = "q\"b\\" + String.fromCharCode(10, 1, 31, 127, 8232) + "é" + String.fromCharCode(55357, 56832, 55296) + "z" + String.fromCharCode(57343);
        const plain = {
          name: sampleName, note: "hi", color: "Green",
          shapes: [{ kind: "Circle", radius: 1.5 }, { kind: "Square", side: 2 }],
          events: [{ kind: "Click", at: { x: 0.1, y: 2 }, button: 1 }, { kind: "Close" }],
          counts: Object.fromEntries([["b", 1], ["10", 2], ["2", 3], ["a b", 4]]),
          byId: Object.fromEntries([["7", "seven"], ["-1", "minus"]]),
          tags: [3, 1], maybe: [1, null],
          floats: [0.1, 1e21, 1e20, 1.5e-7, 0.000001, -0, 123456789012345680000, 5e-324,
            1.7976931348623157e308, 100, -3.25, 1e-7, 0.30000000000000004, 2.5e25, -1e-10],
          ints: [-2147483648, 0, 2147483647],
        };
        const stringified = JSON.stringify(plain);
        if (!stringified.includes('"counts":{"2":3,"10":2,"b":1,"a b":4}')) throw new Error("unexpected Map order");
        """;

    [Fact]
    public async Task Encoding_is_byte_identical_to_json_stringify_on_both_backends()
    {
        string source = SampleDeclarations + """

            function main(): string {
              return jsonEncode(sample())!;
            }
            """;
        string csharp = RunCSharp(source);
        foreach (JavaScriptEmissionProfile profile in Profiles)
        {
            string node = await RunJavaScript(source, profile, SamplePlainJavaScript + """
                const encoded = main();
                if (encoded !== stringified) throw new Error("JSON.stringify differs:\n" + encoded + "\n" + stringified);
                process.stdout.write(encoded);
                """);
            Assert.Equal(csharp, node);
        }
    }

    [Fact]
    public async Task Float_text_matches_ecmascript_number_to_string_across_magnitudes()
    {
        // Values across the whole binary64 range, including subnormals, exact powers of ten and
        // values just beside the plain/exponent thresholds.
        const string source = """
            function main(): string {
              const values = MutableList<float>();
              let state: int = 12345;
              let scale: float = 1.0;
              for (let step: int = 0; step < 330; step = step + 1) {
                scale = scale / 10.0;
              }
              for (let exponent: int = -330; exponent < 310; exponent = exponent + 1) {
                for (let sample: int = 0; sample < 6; sample = sample + 1) {
                  state = (state * 25173 + 13849) % 65521;
                  const fraction: float = Float.From(state) / 65521.0;
                  values.append(scale * (1.0 + fraction * 9.0));
                  values.append(-scale * fraction);
                }
                values.append(scale);
                values.append(scale * 3.0);
                scale = scale * 10.0;
              }
              const frozen: float[] = values.freeze();
              return jsonEncode(frozen)!;
            }
            """;
        string csharp = RunCSharp(source);
        foreach (JavaScriptEmissionProfile profile in Profiles)
        {
            string node = await RunJavaScript(source, profile, """
                const encoded = main();
                const reparsed = JSON.parse(encoded);
                if (JSON.stringify(reparsed) !== encoded) throw new Error("not canonical JSON.stringify text");
                process.stdout.write(encoded);
                """);
            Assert.Equal(node, csharp);
        }
    }

    [Fact]
    public async Task Non_finite_floats_fail_encoding_with_their_path()
    {
        const string source = """
            record Reading { label: string; values: float[]; }
            record Batch { readings: Reading[]; }

            function describe(result: string ! JsonEncodeError): string {
              return match result {
                ok(text) => "ok " + text,
                err(error) => match error { NonFiniteNumber(path) => "err " + path, },
              };
            }

            function main(): string {
              const zero: float = 0.0;
              const good: Batch = { readings: [{ label: "a", values: [1.0, 2.5] }] };
              const bad: Batch = { readings: [{ label: "a", values: [1.0] }, { label: "b", values: [3.0, zero / zero] }] };
              const infinite: float[] = [1.0 / zero];
              return describe(jsonEncode(good)) + " | " + describe(jsonEncode(bad)) + " | " + describe(jsonEncode(infinite));
            }
            """;
        const string expected = "ok {\"readings\":[{\"label\":\"a\",\"values\":[1,2.5]}]} | err $.readings[1].values[1] | err $[0]";
        await AssertParity(source, expected);
    }

    // One corpus of valid, invalid and hostile inputs. Every backend must print the same line for
    // every input: the re-encoded value, or the error kind, path and expected type.
    private const string DecodeCorpus = """"
        record Point { x: float; y: float; }
        record Circle { radius: float; }
        record Square { side: int; }
        type Shape = Circle | Square;
        enum Status { Paid, Open }
        enum Event { Click(at: Point, button: int), Close }
        record Item { sku: string; qty: int; price?: float; }
        record Doc {
          id: int;
          status: Status;
          items: Item[];
          tags: Set<string>;
          counts: Map<string, int>;
          byId: Map<int, string>;
          shape: Shape;
          events: Event[];
          note: Option<string>;
          scores: Option<float>[];
        }
        record Tree { children: Tree[]; }
        record Proto { constructor: int; toString?: int; }

        function bs(): string { return String.FromCode(92); }

        function kindName(kind: JsonDecodeErrorKind): string {
          return match kind {
            Syntax => "Syntax",
            WrongType => "WrongType",
            MissingField => "MissingField",
            NullNotAllowed => "NullNotAllowed",
            OutOfRange => "OutOfRange",
            UnknownCase => "UnknownCase",
            UnknownField => "UnknownField",
            InvalidUnicode => "InvalidUnicode",
            LimitExceeded => "LimitExceeded",
          };
        }

        function describeError(error: JsonDecodeError): string {
          return "err " + kindName(error.kind) + " " + error.path + " " + error.expected;
        }

        function doc(text: string): string {
          return match jsonDecode<Doc>(text) { ok(value) => "ok " + jsonEncode(value)!, err(error) => describeError(error), };
        }

        function strictDoc(text: string): string {
          return match jsonDecodeStrict<Doc>(text) { ok(value) => "ok", err(error) => describeError(error), };
        }

        function base(): string { return `"status":"Paid","items":[{"sku":"a","qty":2,"price":1.5},{"sku":"b","qty":1}],"tags":["x","y","x"],"counts":{"b":1,"10":2,"2":3,"a":4},"byId":{"-5":"m","3":"t"},"shape":{"kind":"Circle","radius":2},"events":[{"kind":"Click","at":{"x":1,"y":2},"button":1},{"kind":"Close"}],"scores":[1.5,null]`; }

        function main(): string {
          const lines = MutableList<string>();
          lines.append(doc(`{"id":1,` + base() + `}`));
          lines.append(doc(`{"id":1}`));
          lines.append(doc(`{"id":1.5,` + base() + `}`));
          lines.append(doc(`{"id":2147483648,` + base() + `}`));
          lines.append(doc(`{"id":-0,` + base() + `}`));
          lines.append(doc(`{"id":1e2,` + base() + `}`));
          lines.append(doc(`{"id":"1",` + base() + `}`));
          lines.append(doc(`{"id":null,` + base() + `}`));
          lines.append(doc(`{"id":1,"note":"n",` + base() + `}`));
          lines.append(doc(`{"id":1,"note":null,` + base() + `}`));
          lines.append(doc(`{"status":"Closed","id":1}`));
          lines.append(doc(`{"id":1,"status":3}`));
          lines.append(doc(`{"id":1,"status":"Open","items":[{"sku":"a","qty":2},{"sku":"b"}]}`));
          lines.append(doc(`{"id":1,"status":"Open","items":{}}`));
          lines.append(doc(`{"id":1,` + base() + `,"shape":{"kind":"Triangle"}}`));
          lines.append(doc(`{"id":1,` + base() + `,"shape":{"radius":1}}`));
          lines.append(doc(`{"id":1,` + base() + `,"events":[{"kind":"Click","at":{"x":1,"y":"2"},"button":1}]}`));
          lines.append(doc(`{"id":1,` + base() + `,"counts":{"a":1,"a":2,"b":3}}`));
          lines.append(doc(`{"id":1,` + base() + `,"counts":{"a b":"x"}}`));
          lines.append(doc(`{"id":1,` + base() + `,"byId":{"01":"x"}}`));
          lines.append(doc(`{"id":1,` + base() + `,"note":"` + bs() + `ud800"}`));
          lines.append(doc(`{"id":1,` + base() + `,"note":"` + bs() + `ud83d` + bs() + `ude00` + bs() + `u00e9` + bs() + `n` + bs() + `"` + bs() + bs() + `"}`));
          lines.append(doc(`{"id":1,` + base() + `,"scores":[1e400]}`));
          lines.append(doc(`{"id":1,` + base() + `,"extra":{"deep":[1,2,{"x":null}]}}`));
          lines.append(doc(`{"id":1,` + base() + `,"items":[{"sku":"a","qty":2,"price":null,"other":1}]}`));
          lines.append(match jsonDecode<Map<string, int>>(`{"a` + bs() + `u0062":1,"` + bs() + `ud800x":2}`) { ok(value) => "ok", err(error) => describeError(error), });
          lines.append(match jsonDecode<Map<string, int>>(`{"a` + bs() + `u0062":1}`) { ok(value) => "ok " + jsonEncode(value)!, err(error) => describeError(error), });
          lines.append(strictDoc(`{"id":1,` + base() + `,"` + bs() + `ud800":1}`));
          lines.append(doc(`{"id":1,`));
          lines.append(doc(`[1,]`));
          lines.append(doc(`{'id':1}`));
          lines.append(doc(`/*x*/{}`));
          lines.append(doc(`NaN`));
          lines.append(doc(String.FromCode(65279) + `{}`));
          lines.append(doc(`  {"id":1,` + base() + `}  `));
          lines.append(doc(`{"id":1,` + base() + `} x`));
          lines.append(doc(``));
          lines.append(doc(`[]`));
          lines.append(strictDoc(`{"id":1,` + base() + `,"note":"n"}`));
          lines.append(strictDoc(`{"id":1,` + base() + `,"zzz":1}`));
          lines.append(strictDoc(`{"id":1,` + base() + `,"shape":{"kind":"Square","side":1,"radius":3}}`));
          lines.append(strictDoc(`{"id":1,` + base() + `,"items":[{"sku":"a","qty":1,"bad key":1}]}`));
          let deep: string = `{"children":[]}`;
          for (let level: int = 0; level < 70; level = level + 1) {
            deep = `{"children":[` + deep + `]}`;
          }
          lines.append(match jsonDecode<Tree>(deep) { ok(value) => "ok tree", err(error) => "err " + kindName(error.kind) + " depth" + String.FromCode(32) + error.expected, });
          lines.append(match jsonDecode<Proto>(`{}`) { ok(value) => "ok", err(error) => describeError(error), });
          lines.append(match jsonDecode<Proto>(`{"constructor":4}`) { ok(value) => "ok " + jsonEncode(value)!, err(error) => describeError(error), });
          lines.append(match jsonDecode<int[]>(`[1,2,3]`) { ok(value) => "ok " + jsonEncode(value)!, err(error) => describeError(error), });
          lines.append(match jsonDecode<string>(`"plain"`) { ok(value) => "ok " + value, err(error) => describeError(error), });
          lines.append(match jsonDecode<Option<int>>(`null`) { ok(value) => "ok " + jsonEncode(value)!, err(error) => describeError(error), });
          lines.append(match jsonDecode<Map<string, Option<int>>>(`{"a":null,"b":1}`) { ok(value) => "ok " + jsonEncode(value)!, err(error) => describeError(error), });
          lines.append(match jsonDecode<Status[]>(`["Open",null]`) { ok(value) => "ok", err(error) => describeError(error), });
          lines.append(match jsonDecode<Item>(`{"sku":"a","qty":1,"qty":2}`) { ok(value) => "ok " + jsonEncode(value)!, err(error) => describeError(error), });
          lines.append(match jsonDecode<Item>(`{"sku":"a","` + bs() + `ud800":0,"qty":3}`) { ok(value) => "ok " + jsonEncode(value)!, err(error) => describeError(error), });
          lines.append(doc(`{"id":1,` + base() + `,"note":"` + String.FromCode(55296) + `"}`));
          lines.append(doc(`{"zz":` + String.FromCode(56320) + `}`));
          lines.append(match jsonDecode<Item>(`{"qty":"bad","sku":1}`) { ok(value) => "ok", err(error) => describeError(error), });
          lines.append(match jsonDecode<Map<string, int>>(`{"b":"x","1":"y"}`) { ok(value) => "ok", err(error) => describeError(error), });
          lines.append(match jsonDecode<Item[]>(`[{"sku":"a","qty":1},{"sku":2,"qty":1},{"sku":"c"`) { ok(value) => "ok", err(error) => describeError(error), });
          const frozen: string[] = lines.freeze();
          return String.Join(frozen, String.FromCode(10));
        }
        """";

    [Fact]
    public async Task Decoding_gives_the_same_values_and_errors_on_both_backends()
    {
        string csharp = RunCSharp(DecodeCorpus);
        foreach (JavaScriptEmissionProfile profile in Profiles)
        {
            Assert.Equal(csharp, await RunJavaScript(DecodeCorpus, profile, "process.stdout.write(main());"));
        }

        string[] lines = csharp.Split('\n');
        // Map keys follow JSON.parse property order: array-index keys ascending, then text order.
        Assert.Contains("\"counts\":{\"2\":3,\"10\":2,\"b\":1,\"a\":4},\"byId\":{\"3\":\"t\",\"-5\":\"m\"}", lines[0], StringComparison.Ordinal);
        // A repeated key keeps its first position and its last value.
        Assert.Contains("\"counts\":{\"a\":2,\"b\":3}", lines[17], StringComparison.Ordinal);
        Assert.Equal("err MissingField $.status Status", lines[1]);
        Assert.Equal("err OutOfRange $.id int", lines[2]);
        Assert.Equal("err OutOfRange $.id int", lines[3]);
        Assert.StartsWith("ok {\"id\":0,", lines[4], StringComparison.Ordinal);
        Assert.Equal("err WrongType $.id int", lines[6]);
        Assert.Equal("err NullNotAllowed $.id int", lines[7]);
        Assert.Contains("\"note\":\"n\"", lines[8], StringComparison.Ordinal);
        Assert.DoesNotContain("\"note\"", lines[9], StringComparison.Ordinal);
        Assert.Equal("err UnknownCase $.status Status", lines[10]);
        Assert.Equal("err MissingField $.items[1].qty int", lines[12]);
        Assert.Equal("err UnknownCase $.shape.kind Shape", lines[14]);
        Assert.Equal("err MissingField $.shape.kind string", lines[15]);
        Assert.Equal("err WrongType $.events[0].at.y float", lines[16]);
        Assert.Equal("err WrongType $.counts[\"a b\"] int", lines[18]);
        Assert.Equal("err WrongType $.byId[\"01\"] int key", lines[19]);
        Assert.Equal("err InvalidUnicode $.note string", lines[20]);
        Assert.Contains("\"note\":\"\U0001F600é\\n\\\"\\\\\"", lines[21], StringComparison.Ordinal);
        Assert.Equal("err OutOfRange $.scores[0] float", lines[22]);
        Assert.Equal("err InvalidUnicode $ string", lines[25]);
        Assert.Equal("ok {\"ab\":1}", lines[26]);
        Assert.Equal("err InvalidUnicode $ string", lines[27]);
        Assert.All(lines[28..34], line => Assert.Equal("err Syntax $ Doc", line));
        Assert.StartsWith("ok ", lines[34], StringComparison.Ordinal);
        Assert.Equal("err Syntax $ Doc", lines[35]);
        Assert.Equal("err Syntax $ Doc", lines[36]);
        Assert.Equal("err WrongType $ Doc", lines[37]);
        Assert.Equal("ok", lines[38]);
        Assert.Equal("err UnknownField $.zzz no field", lines[39]);
        Assert.Equal("err UnknownField $.shape.radius no field", lines[40]);
        Assert.Equal("err UnknownField $.items[0][\"bad key\"] no field", lines[41]);
        Assert.Equal("err LimitExceeded depth Tree[]", lines[42]);
        Assert.Equal("err MissingField $.constructor int", lines[43]);
        Assert.Equal("ok {\"constructor\":4}", lines[44]);
        Assert.Equal("ok [1,2,3]", lines[45]);
        Assert.Equal("ok plain", lines[46]);
        Assert.Equal("ok null", lines[47]);
        Assert.Equal("ok {\"a\":null,\"b\":1}", lines[48]);
        Assert.Equal("err NullNotAllowed $[1] Status", lines[49]);
        Assert.Equal("ok {\"sku\":\"a\",\"qty\":2}", lines[50]);
        Assert.Equal("ok {\"sku\":\"a\",\"qty\":3}", lines[51]);
        // Text that is not well-formed UTF-16 is rejected as a whole.
        Assert.Equal("err InvalidUnicode $ Doc", lines[52]);
        Assert.Equal("err InvalidUnicode $ Doc", lines[53]);
        // Field errors are reported in declaration order, Map errors in property order.
        Assert.Equal("err WrongType $.sku string", lines[54]);
        Assert.Equal("err WrongType $[\"1\"] int", lines[55]);
        // A semantic error before a syntax error: JSON.parse rejects the text first.
        Assert.Equal("err Syntax $ Item[]", lines[56]);
    }

    [Fact]
    public async Task Hostile_sizes_hit_limits_or_are_ignored_the_same_way_on_both_backends()
    {
        // Deep nesting inside an ignored field is parsed and skipped; deep nesting inside the
        // decoded value stops at the depth limit; one array past the element limit is rejected.
        const string source = """
            record Item { sku: string; }

            function kindName(kind: JsonDecodeErrorKind): string {
              return match kind {
                Syntax => "syntax", WrongType => "wrong", MissingField => "missing", NullNotAllowed => "null",
                OutOfRange => "range", UnknownCase => "case", UnknownField => "field", InvalidUnicode => "unicode",
                LimitExceeded => "limit",
              };
            }

            function describe(result: Item ! JsonDecodeError): string {
              return match result {
                ok(value) => "ok " + value.sku,
                err(error) => kindName(error.kind) + " " + error.path,
              };
            }

            function main(): string {
              const open = MutableList<string>();
              const close = MutableList<string>();
              for (let level: int = 0; level < 20000; level = level + 1) {
                open.append("[");
                close.append("]");
              }
              const openText: string[] = open.freeze();
              const closeText: string[] = close.freeze();
              const deep: string = String.Join(openText, "") + String.Join(closeText, "");
              const ignored: string = describe(jsonDecode<Item>(`{"sku":"a","extra":` + deep + `}`));
              const zeros = MutableList<string>();
              for (let index: int = 0; index < 1048577; index = index + 1) {
                zeros.append("0");
              }
              const zeroText: string[] = zeros.freeze();
              const tooMany: string = match jsonDecode<int[]>("[" + String.Join(zeroText, ",") + "]") {
                ok(value) => "ok",
                err(error) => kindName(error.kind) + " " + error.path,
              };
              return ignored + " | " + tooMany;
            }
            """;
        await AssertParity(source, "ok a | limit $");
    }

    // CTS-JSON-M5: a compile-time asset and a runtime jsonDecodeStrict of the same text agree, and
    // both re-encode to JSON.stringify(JSON.parse(text)).
    private const string AssetText = """
        {"id":7,"title":"Atlas ✓ 🚀","ratio":0.1,"tiny":5e-324,"big":1e21,"status":"Open",
         "shape":{"kind":"Circle","radius":2.5},
         "events":[{"kind":"Click","at":{"x":1,"y":-0.5},"button":2},{"kind":"Close"}],
         "note":"present","items":[{"sku":"a","qty":1},{"sku":"b","qty":2,"price":9.75}]}
        """;

    private const string AssetSource = """
        record Point { x: float; y: float; }
        record Circle { radius: float; }
        record Square { side: int; }
        type Shape = Circle | Square;
        enum Status { Paid, Open }
        enum Event { Click(at: Point, button: int), Close }
        record Item { sku: string; qty: int; price?: float; }
        record Doc {
          id: int; title: string; ratio: float; tiny: float; big: float; status: Status;
          shape: Shape; events: Event[]; note: Option<string>; items: Item[];
        }

        function main(): string {
          const fromAsset: Doc = jsonAsset("data.json");
          const fromText: Doc = jsonDecodeStrict<Doc>(`TEXT`)!;
          const assetText: string = jsonEncode(fromAsset)!;
          const runtimeText: string = jsonEncode(fromText)!;
          return if assetText == runtimeText { assetText } else { "differs " + assetText + " " + runtimeText };
        }
        """;

    [Fact]
    public async Task Compile_time_json_assets_match_runtime_strict_decoding()
    {
        string source = AssetSource.Replace("TEXT", AssetText.Trim(), StringComparison.Ordinal);
        var options = new CopelandCompilationOptions
        {
            SourcePath = "/project/main.ts",
            ProjectRoot = "/project",
            AssetSource = new MemoryAssetSource(("/project/data.json", AssetText)),
        };
        string csharp = RunCSharp(source, options);
        string driver = "const fileText = " + System.Text.Json.JsonSerializer.Serialize(AssetText) + """
            ;
            const encoded = main();
            if (encoded !== JSON.stringify(JSON.parse(fileText))) throw new Error("asset differs from JSON.stringify: " + encoded);
            process.stdout.write(encoded);
            """;
        foreach (JavaScriptEmissionProfile profile in Profiles)
        {
            Assert.Equal(csharp, await RunJavaScript(source, profile, driver, options));
        }
        // The asset is compiled in: no JSON parsing for it remains in the program.
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source, options);
        Assert.Equal(1, CountOccurrences(compilation.MirText!, "call jsonDecodeStrict("));
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
    }

    private sealed class MemoryAssetSource(params (string Path, string Text)[] files) : ICopelandAssetSource
    {
        private readonly Dictionary<string, string> files = files.ToDictionary(file => Path.GetFullPath(file.Path), file => file.Text);

        public bool TryRead(string normalizedPath, out string? sourceText)
            => files.TryGetValue(Path.GetFullPath(normalizedPath), out sourceText);
    }

    private static readonly JavaScriptEmissionProfile[] Profiles =
    [
        JavaScriptEmissionProfile.Diagnostic,
        JavaScriptEmissionProfile.Production,
    ];

    private static async Task AssertParity(string source, string expected)
    {
        Assert.Equal(expected, RunCSharp(source));
        foreach (JavaScriptEmissionProfile profile in Profiles)
        {
            Assert.Equal(expected, await RunJavaScript(source, profile, "process.stdout.write(main());"));
        }
    }

    private static string RunCSharp(string source, CopelandCompilationOptions? options = null)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source, options);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        CSharpCompilation csharp = CSharpBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.Empty(csharp.Diagnostics);
        RoslynCompileResult generated = RoslynCompileHelper.CompileGeneratedSource(csharp.SourceText);
        Assert.True(generated.Success, string.Join(Environment.NewLine, generated.Diagnostics));
        return Assert.IsType<string>(GeneratedModuleInvoker.Invoke(generated.Assembly!, "main"));
    }

    private static async Task<string> RunJavaScript(string source, JavaScriptEmissionProfile profile, string driver, CopelandCompilationOptions? options = null)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source, options);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation javaScript = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!, new JavaScriptEmissionOptions { Profile = profile });
        Assert.True(javaScript.Success, string.Join(Environment.NewLine, javaScript.Diagnostics));
        return await RunNodeAsync(javaScript.SourceText + Environment.NewLine + driver + Environment.NewLine);
    }

    private static async Task<string> RunNodeAsync(string source)
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".js");
        await File.WriteAllTextAsync(path, source, new UTF8Encoding(false));
        try
        {
            using var process = Process.Start(new ProcessStartInfo("node", "\"" + path + "\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
            }) ?? throw new InvalidOperationException("Failed to start Node.");
            string stdout = await process.StandardOutput.ReadToEndAsync();
            string stderr = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            Assert.True(process.ExitCode == 0, stderr);
            return stdout;
        }
        finally
        {
            File.Delete(path);
        }
    }
}
