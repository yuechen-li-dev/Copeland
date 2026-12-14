using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Copeland.TS.Backend.JavaScript;
using Copeland.TS.Compiler;
using Copeland.TS.Mir;
using Copeland.TS.Tests.TestSupport;
using Xunit;

namespace Copeland.TS.Backend.JavaScript.Tests;

public sealed class JavaScriptRuntimeTests
{
    [Fact]
    public async Task Production_int_array_allocation_preserves_dense_zeros_and_length_errors()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function allocate(length: int): MutableArray<int> {
                return MutableArray<int>(length);
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        // Node 26 fills a fresh array into packed elements, so no per-element append loop is needed.
        Assert.DoesNotContain("values.push(0)", emitted.SourceText, StringComparison.Ordinal);
        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            // Node 26 is the JavaScript target; there, filling a fresh array must leave packed elements.
            require("node:v8").setFlagsFromString("--allow-natives-syntax");
            const hasHoles = new Function("values", "return %HasHoleyElements(values);");
            const targetNode = Number(process.versions.node.split(".")[0]) >= 26;
            for (const length of [0, 1023, 1024, 131072, 131073]) {
                const values = allocate(length);
                const dense = Object.keys(values).length === length;
                // An empty fill never transitions, so only non-empty arrays are required to be packed.
                // A fixed array never grows, so an empty one has no element to read either way.
                const packed = !targetNode || length === 0 || !hasHoles(values);
                console.log(Array.isArray(values) && values.length === length && dense && packed && values.every(value => value === 0));
            }
            for (const length of [-1, 1024.5]) {
                try {
                    allocate(length);
                    console.log(false);
                } catch (error) {
                    console.log(error instanceof RangeError);
                }
            }
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("true\ntrue\ntrue\ntrue\ntrue\ntrue\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task Production_masks_proven_nonnegative_remainders_and_checks_wrapping_updates()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function bucketProbe(text: string): int {
                const values = MutableArray<int>(64);
                let offset: int = 0;
                let hash: int = 0;
                while (offset < text.length) {
                    const code = String.CodeAt(text, offset);
                    hash = (hash * 31 + code) % 64;
                    values[hash] = values[hash] + 1;
                    offset = offset + 1;
                }
                let slot: int = hash;
                while (values[slot] != 0) {
                    slot = (slot + 1) % 64;
                }
                return slot;
            }

            function wrapping(text: string): int {
                const values = MutableArray<int>(64);
                let offset: int = 0;
                let hash: int = 0;
                while (offset < text.length) {
                    const code = String.CodeAt(text, offset);
                    hash = (hash * 2147483647 + code) % 64;
                    values[hash] = 1;
                    offset = offset + 1;
                }
                return hash;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string good = source[..source.IndexOf("function wrapping(", StringComparison.Ordinal)];
        Assert.Contains("& 63", good, StringComparison.Ordinal);
        Assert.Contains("(values)[slot]", good, StringComparison.Ordinal);
        Assert.DoesNotContain("_idx_", good, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            console.log(bucketProbe(""), bucketProbe("ab"), wrapping("a"));
            try {
                console.log(wrapping("ab"));
            } catch (error) {
                console.log(error instanceof RangeError);
            }
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("0 34 33\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task String_index_of_accepts_a_clamped_utf16_start()
    {
        JavaScriptCompilation emitted = Emit("""
            function find(value: string, needle: string, start: int): int {
                return String.IndexOf(value, needle, start);
            }

            function findFirst(value: string, needle: string): int {
                return String.IndexOf(value, needle);
            }
            """);
        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            const value = "a" + String.fromCharCode(0xd83d, 0xde00) + "a" + String.fromCharCode(0) + "A";
            console.log(find(value, "a", -2147483648), find(value, "a", 1), find(value, "a", 4));
            console.log(find(value, String.fromCharCode(0xde00), 2), find(value, String.fromCharCode(0), 3));
            console.log(find(value, "", 2147483647), find(value, "A", 6), find("", "", -1), findFirst(value, "a"));
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("0 3 -1\n2 4\n6 -1 0 0\n", result.StdOut);
    }

    [Fact]
    public async Task Production_proves_private_array_parameters_from_all_direct_callers()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function tick(log: MutableArray<int>): int {
                log[0] = log[0] + 1;
                return 7;
            }

            function write(cursor: MutableArray<int>, log: MutableArray<int>): int {
                cursor[1] = tick(log);
                return cursor[1];
            }

            function forward(cursor: MutableArray<int>, log: MutableArray<int>): int {
                return write(cursor, log);
            }

            export function local(log: MutableArray<int>, large: boolean): int {
                const smaller = MutableArray<int>(2);
                const larger = MutableArray<int>(4);
                if (large) {
                    return forward(larger, log);
                }
                return forward(smaller, log);
            }

            function checkedWrite(cursor: MutableArray<int>, log: MutableArray<int>): int {
                cursor[1] = tick(log);
                return cursor[1];
            }

            export function maybeShort(log: MutableArray<int>, small: boolean): int {
                const smaller = MutableArray<int>(1);
                const larger = MutableArray<int>(2);
                if (small) {
                    return checkedWrite(smaller, log);
                }
                return checkedWrite(larger, log);
            }

            function readPassedArray(cursor: MutableArray<int>): int {
                return cursor[1];
            }

            export function fromHost(cursor: MutableArray<int>): int {
                return readPassedArray(cursor);
            }

            export function exportedRead(cursor: MutableArray<int>): int {
                return cursor[1];
            }

            export function callExport(): int {
                const cursor = MutableArray<int>(2, 5);
                return exportedRead(cursor);
            }

            function readBoth(cursor: MutableArray<int>, index: int): int {
                const smaller = MutableArray<int>(2, 5);
                return cursor[index] + smaller[index];
            }

            export function differentLengths(large: boolean, index: int): int {
                const smaller = MutableArray<int>(2, 5);
                const larger = MutableArray<int>(4, 5);
                if (large) {
                    return readBoth(larger, index);
                }
                return readBoth(smaller, index);
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions
            {
                Profile = JavaScriptEmissionProfile.Production,
                KnownModuleExports = new HashSet<string>(StringComparer.Ordinal)
                    { "local", "maybeShort", "fromHost", "exportedRead", "callExport", "differentLengths" },
            });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string write = source[source.IndexOf("function write(", StringComparison.Ordinal)
            ..source.IndexOf("function forward(", StringComparison.Ordinal)];
        Assert.Contains("(cursor)[1] = tick(log)", write, StringComparison.Ordinal);
        Assert.Contains("return (cursor)[1];", write, StringComparison.Ordinal);

        JavaScriptCompilation standalone = JavaScriptBackend.Emit(compilation.MirCompilation.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(standalone.Success, string.Join(Environment.NewLine, standalone.Diagnostics));
        Assert.DoesNotContain("(cursor)[1] = tick(log)", standalone.SourceText!, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            const log = [0];
            console.log(local(log, false), local(log, true), maybeShort(log, false), log[0], callExport(), differentLengths(true, 1));
            for (const read of [() => maybeShort(log, true), () => fromHost([0]), () => exportedRead([0]), () => differentLengths(true, 3)]) {
                try {
                    console.log(read());
                } catch (error) {
                    console.log(error instanceof RangeError, log[0]);
                }
            }
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("7 7 7 3 5 10\ntrue 3\ntrue 3\ntrue 3\ntrue 3\n", result.StdOut);
    }

    [Fact]
    public async Task Production_proves_loops_over_array_parameters_and_across_closed_calls()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function scale(value: int): int { return value * 3; }

            export function sumReadonly(input: int[]): int {
                let total: int = 0;
                for (let index: int = 0; index < input.length; index = index + 1) { total = total + input[index]; }
                return total;
            }

            export function sumFixed(trace: MutableArray<int>): int {
                let total: int = 0;
                for (let index: int = 0; index < trace.length; index = index + 1) { total = total + trace[index]; }
                return total;
            }

            export function fillScaled(input: int[], width: int): int {
                if (input.length != width) { return -1; }
                const output: MutableArray<int> = MutableArray<int>(width);
                for (let index: int = 0; index < width; index = index + 1) { output[index] = scale(input[index]); }
                return output[width - 1];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions
            {
                Profile = JavaScriptEmissionProfile.Production,
                KnownModuleExports = new HashSet<string>(StringComparer.Ordinal) { "sumReadonly", "sumFixed", "fillScaled" },
            });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        Assert.Contains("(input)[index]", source, StringComparison.Ordinal);
        Assert.Contains("(trace)[index]", source, StringComparison.Ordinal);
        // The store into the local array stays proven across the closed call. The input read still needs the
        // length equality from the early return, which the analysis does not track, so it stays presence-checked.
        Assert.Matches(@"\(\(output\)\[index\] = scale\(__cope_m3_present_\d+\(\(input\)\[index\]\)\)\)", source);
        Assert.DoesNotContain("nonnegative_idx", source, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            console.log(sumReadonly([1, 2, 3]), sumFixed([4, 5]), fillScaled([1, 2], 2), fillScaled([1], 2));
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("6 9 6 -1\n", result.StdOut);
    }

    [Fact]
    public async Task Production_store_is_covered_by_an_unconditional_read_of_the_same_element()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function bump(value: int): int { return value + 1; }

            export function covered(slot: int): int {
                const counts: MutableArray<int> = MutableArray<int>(4);
                counts[slot] = counts[slot] + 1;
                return counts[slot];
            }

            export function throughCall(slot: int): int {
                const counts: MutableArray<int> = MutableArray<int>(4);
                counts[slot] = bump(counts[slot]);
                return counts[slot];
            }

            export function throughDivision(slot: int, divisor: int): int {
                const counts: MutableArray<int> = MutableArray<int>(4);
                counts[slot] = counts[slot] / divisor;
                return counts[slot];
            }

            export function otherElement(slot: int): int {
                const counts: MutableArray<int> = MutableArray<int>(4);
                counts[slot] = counts[slot + 1] + 1;
                return counts[slot];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions
            {
                Profile = JavaScriptEmissionProfile.Production,
                KnownModuleExports = new HashSet<string>(StringComparer.Ordinal)
                    { "covered", "throughCall", "throughDivision", "otherElement" },
            });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);

        Assert.Matches(@"\(\(counts\)\[slot\] = \(\(__cope_m3_present_\d+\(\(counts\)\[slot\]\) \+ 1\) \| 0\)\)", FunctionText(source, "covered"));
        Assert.DoesNotContain("(counts)[slot] =", FunctionText(source, "throughCall"), StringComparison.Ordinal);
        Assert.DoesNotContain("(counts)[slot] =", FunctionText(source, "throughDivision"), StringComparison.Ordinal);
        Assert.DoesNotContain("(counts)[slot] =", FunctionText(source, "otherElement"), StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            const outcomes = [];
            for (const slot of [0, 3, 4, -1, 2147483647, -2147483648]) {
                try { outcomes.push(String(covered(slot))); }
                catch (error) { outcomes.push(error instanceof RangeError ? "R" : "X"); }
            }
            console.log(outcomes.join(" "));
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("1 1 R R R R\n", result.StdOut);
    }

    private static string FunctionText(string source, string name)
    {
        int start = source.IndexOf($"function {name}(", StringComparison.Ordinal);
        int end = source.IndexOf("\n}\n", start, StringComparison.Ordinal);
        return source[start..end];
    }

    [Fact]
    public async Task Production_presence_checked_reads_reject_every_out_of_bounds_index()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            export function readInt(values: int[], index: int): int { return values[index]; }
            export function readFloat(values: MutableArray<float>, index: int): float { return values[index]; }
            export function readFlag(values: MutableArray<boolean>, index: int): boolean { return values[index]; }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions
            {
                Profile = JavaScriptEmissionProfile.Production,
                KnownModuleExports = new HashSet<string>(StringComparer.Ordinal) { "readInt", "readFloat", "readFlag" },
            });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string readInt = source[source.IndexOf("function readInt(", StringComparison.Ordinal)..source.IndexOf("function readFloat(", StringComparison.Ordinal)];
        string readFlag = source[source.IndexOf("function readFlag(", StringComparison.Ordinal)..];
        Assert.Contains("__cope_m3_present_", readInt, StringComparison.Ordinal);
        // Boolean arrays use generic elements, so they keep the explicit bounds check.
        Assert.DoesNotContain("__cope_m3_present_", readFlag[..readFlag.IndexOf("\n}", StringComparison.Ordinal)], StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            const outcomes = [];
            for (const [read, values] of [[readInt, [7, 8]], [readFloat, [0.5, 1.5]], [readFlag, [false, true]]]) {
                for (const index of [0, 1, 2, -1, 2147483647, -2147483648]) {
                    try { outcomes.push(String(read(values, index))); }
                    catch (error) { outcomes.push(error instanceof RangeError ? "R" : "X"); }
                }
            }
            console.log(outcomes.join(" "));
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("7 8 R R R R 0.5 1.5 R R R R false true R R R R\n", result.StdOut);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Production_preserves_private_array_facts_across_appends_to_owned_lists(bool ownedByCallers)
    {
        string caller = ownedByCallers
            ? "return emit(scratch, local, index) + local.length;"
            : "if (index < 0) { return emit(scratch, local, index); } return emit(scratch, supplied, index) + supplied.length;";
        CopelandCompilation compilation = CopelandCompiler.CompileToMir($$"""
            function emit(scratch: MutableArray<int>, output: MutableList<int>, index: int): int {
                for (let i: int = 0; i < 4; i = i + 1) { scratch[i] = i + 10; }
                output.append(scratch[3]);
                return scratch[index];
            }

            export function run(index: int, supplied: MutableList<int>): int {
                const scratch = MutableArray<int>(4);
                const local = MutableList<int>();
                {{caller}}
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions
            {
                Profile = JavaScriptEmissionProfile.Production,
                KnownModuleExports = new HashSet<string>(StringComparer.Ordinal) { "run" },
            });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string helper = source[source.IndexOf("function emit(", StringComparison.Ordinal)
            ..source.IndexOf("function run(", StringComparison.Ordinal)];
        // A proven read is bare. An unproven one is either staged behind an explicit check or
        // wrapped in the presence check, so it never appears unwrapped.
        bool bareRead = System.Text.RegularExpressions.Regex.IsMatch(helper, @"(?<!__cope_m3_present_\d+\()\(scratch\)\[3\]");
        Assert.Equal(ownedByCallers, bareRead);

        ProcessResult result = await RunNodeAsync(source + """

            const supplied = [];
            console.log(run(1, supplied));
            try {
                run(4, supplied);
            } catch (error) {
                console.log(error instanceof RangeError);
            }
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("12\ntrue\n", result.StdOut);
    }

    [Theory]
    [InlineData(JavaScriptEmissionProfile.Diagnostic)]
    [InlineData(JavaScriptEmissionProfile.Symbolic)]
    [InlineData(JavaScriptEmissionProfile.Production)]
    public async Task String_code_at_reads_utf16_code_units_and_traps_out_of_bounds(JavaScriptEmissionProfile profile)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function codeAt(value: string, index: int): int {
                return String.CodeAt(value, index);
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = profile });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            const text = String.fromCharCode(0, 0xd83d, 0xde00, 0xffff);
            console.log(codeAt(text, 0), codeAt(text, 1), codeAt(text, 2), codeAt(text, 3));
            for (const [value, index] of [[text, -1], [text, text.length], ["", 0]]) {
                try {
                    console.log(codeAt(value, index));
                } catch (error) {
                    console.log(error.message);
                }
            }
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("0 55357 56832 65535\n"
            + "String index is out of bounds.\nString index is out of bounds.\nString index is out of bounds.\n", result.StdOut);
    }

    [Fact]
    public async Task Production_proves_filled_array_slots_and_reuses_a_dominating_check()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            record Key { index: int; }

            function ring(count: int): int {
                const values = MutableArray<int>(8, 7);
                let digest: int = 0;
                for (let index: int = 0; index < count; index = index + 1) {
                    const slot: int = index % 8;
                    digest = digest + values[slot];
                    values[slot] = 9;
                }
                return digest;
            }

            function checkedWrite(raw: int): int {
                const key: Key = { index: raw % 8 };
                const small = MutableArray<int>(8, 0);
                const large = MutableArray<int>(10, 0);
                small[key.index] = 4;
                large[key.index] = 7;
                return small[key.index] + large[key.index];
            }

            function conditional(raw: int, skip: boolean): int {
                const small = MutableArray<int>(2);
                const large = MutableArray<int>(3);
                if (skip || small[raw] == 0) {
                    return large[raw];
                }
                return 1;
            }
            """);

        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string ring = source[source.IndexOf("function ring(", StringComparison.Ordinal)
            ..source.IndexOf("function checkedWrite(", StringComparison.Ordinal)];
        Assert.Contains("(values)[slot]", ring, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"__cope_\w+_(?:get|idx)_", ring);
        string guarded = source[source.IndexOf("function checkedWrite(", StringComparison.Ordinal)
            ..source.IndexOf("function conditional(", StringComparison.Ordinal)];
        Assert.Matches(@"small\[__cope_\w+_nonnegative_idx_\d+\(", guarded);
        Assert.Contains("(large)[(key).index] = 7", guarded, StringComparison.Ordinal);
        ProcessResult result = await RunNodeAsync(source + """

            console.log(ring(9), checkedWrite(13), checkedWrite(-8), conditional(2, true));
            try { checkedWrite(-1); } catch (error) { console.log(error instanceof RangeError); }
            try { conditional(3, true); } catch (error) { console.log(error instanceof RangeError); }
            """);
        Assert.Equal("65 11 11 0\ntrue\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task Production_preserves_boolean_values_and_negative_checks_with_private_byte_storage()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function flags(limit: int, start: int, step: int): boolean {
                const values = MutableArray<boolean>(limit + 1);
                for (let index: int = start; index <= limit; index = index + step) {
                    values[index] = true;
                }
                return values[0];
            }

            function snapshot(): boolean[] {
                const values = MutableArray<boolean>(2);
                values[1] = true;
                return values.freeze();
            }
            """);

        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        Assert.Contains("new globalThis.Uint8Array(length)", source, StringComparison.Ordinal);
        Assert.Matches(@"values\[__cope_\w+_nonnegative_idx_\d+\(index\)\]", source);
        ProcessResult result = await RunNodeAsync(source + """

            console.log(flags(2, 0, 2), typeof flags(2, 0, 2), flags(2, 1, 2));
            const data = snapshot();
            console.log(Array.isArray(data), data[0], data[1], Object.isFrozen(data));
            try { flags(2, 1, 2147483647); } catch (error) { console.log(error instanceof RangeError); }
            """);
        // Production leaves immutable arrays unfrozen; the type system keeps them immutable.
        Assert.Equal("true boolean false\ntrue false true false\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task Production_records_are_plain_objects_with_declared_fields()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            record Cell { value: int; }

            function local(value: int): int {
                const buffer = MutableArray<Cell>(1, { value: value });
                for (let index: int = 0; index < buffer.length; index = index + 1) {
                    buffer[index] = { value: value };
                }
                return buffer[0].value;
            }

            function store(value: int, output: MutableArray<Cell>): int {
                const buffer = MutableArray<Cell>(1, { value: value });
                output[0] = buffer[0];
                return value;
            }

            function returned(value: int): Cell {
                const buffer = MutableArray<Cell>(1, { value: value });
                return buffer[0];
            }
            """);

        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string local = source[source.IndexOf("function local(", StringComparison.Ordinal)
            ..source.IndexOf("function store(", StringComparison.Ordinal)];
        Assert.Contains("({ value: value })", local, StringComparison.Ordinal);
        Assert.DoesNotContain("record_make", local, StringComparison.Ordinal);
        Assert.DoesNotContain("_carrier", source, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            const output = [null];
            console.log(local(7), store(11, output), output[0].value);
            console.log(Object.getPrototypeOf(output[0]) === Object.prototype, JSON.stringify(returned(13)));
            """);
        // Local or escaping, a record is the object TypeScript would write: declared keys, plain prototype.
        Assert.Equal("7 11 11\ntrue {\"value\":13}\n", result.StdOut);
    }

    [Fact]
    public async Task Production_constant_arithmetic_preserves_wrapping_and_canonical_zero()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function residue(value: int): int { return value % 65521; }
            function advance(value: int): int {
                let current: int = value;
                current = (current * 3 + 0) % 65521;
                return current;
            }
            function narrowProduct(value: int): int { return value * 4194304; }
            function wideProduct(value: int): int { return value * 4194305; }
            """);

        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Contains("((value % 65521) | 0)", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("% 65521) || 0", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("((value * 4194304) | 0)", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("Math.imul(value, 4194305)", emitted.SourceText, StringComparison.Ordinal);
        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            console.log(Object.is(residue(-65521), 0), residue(-65522), residue(65522), residue(-2147483648));
            const extreme = 2147483647;
            console.log(Object.is(advance(-65521), 0), advance(extreme) === ((Math.imul(extreme, 3) % 65521) | 0));
            console.log(narrowProduct(extreme) === Math.imul(extreme, 4194304),
                wideProduct(extreme) === Math.imul(extreme, 4194305), Object.is(narrowProduct(-2147483648), 0));
            """);
        Assert.Equal("true -1 1 -32873\ntrue true\ntrue true true\n", result.StdOut);
    }

    [Fact]
    public async Task TensorMatMul_preserves_wrapping_shape_guards_and_argument_order()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function dimension(log: MutableArray<int>, digit: int, value: int): int {
                log[0] = log[0] * 10 + digit;
                return value;
            }
            function run(left: MutableArray<int>, right: int[], rows: int, inner: int, columns: int): int[] {
                return Tensor.MatMul(left, right, rows, inner, columns);
            }
            function ordered(log: MutableArray<int>): int[] {
                return Tensor.MatMul([3], [7],
                    dimension(log, 1, 1), dimension(log, 2, 1), dimension(log, 3, 1));
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            const left = [2147483647, 2, 3, 4, 5, 6];
            const right = [7, 8, 9, 10, 11, 12];
            console.log(run(left, right, 2, 3, 2).join(","));
            console.log(left.join(","), right.join(","));
            const log = [0];
            console.log(ordered(log)[0], log[0]);
            console.log(run([], [], 1, 0, 3).join(","));
            console.log(run([], [], 2147483647, 0, 0).length);
            for (const shape of [[65536, 0, 65536], [-1, 0, 0], [1, 1, 1]]) {
                try { run([], [], ...shape); }
                catch (error) { console.log(error instanceof RangeError); }
            }
            """);
        Assert.Equal("-2147483604,48,139,154\n2147483647,2,3,4,5,6 7,8,9,10,11,12\n21 123\n0,0,0\n0\ntrue\ntrue\ntrue\n",
            result.StdOut);
    }

    [Fact]
    public async Task BoundsVerdict_proves_only_guarded_regions_in_production()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function read(length: int, index: int): int {
                const values: MutableArray<int> = MutableArray<int>(length);
                if (index >= 0 && index < values.length) {
                    values[index] = 11;
                    return values[index];
                }
                return -1;
            }

            function afterGuard(length: int, index: int): int {
                const values: MutableArray<int> = MutableArray<int>(length);
                if (index < 0 || index >= values.length) {
                    return -1;
                }
                values[index] = 29;
                return values[index];
            }

            function outside(length: int, index: int): int {
                const values: MutableArray<int> = MutableArray<int>(length);
                if (index >= 0 && index < values.length) {
                    values[index] = 7;
                }
                return values[index];
            }

            function disproven(): int {
                const values: MutableArray<int> = MutableArray<int>(4);
                return values[-1];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        string source = Assert.IsType<string>(emitted.SourceText);
        string proven = source[source.IndexOf("function read(", StringComparison.Ordinal)
            ..source.IndexOf("function outside(", StringComparison.Ordinal)];
        Assert.Contains("((values)[index] = 11)", proven, StringComparison.Ordinal);
        Assert.Contains("((values)[index] = 29)", proven, StringComparison.Ordinal);
        Assert.DoesNotContain("Verdict", source, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            console.log(read(4, 0), read(4, -1), read(0, 0));
            console.log(afterGuard(4, 3), afterGuard(4, 4), afterGuard(0, 0));
            console.log(outside(4, 3));
            for (const read of [() => outside(4, 4), () => outside(4, -1), disproven]) {
                try { read(); } catch (error) { console.log(error instanceof RangeError); }
            }
            """);
        Assert.Equal("11 -1 -1\n29 -1 -1\n7\ntrue\ntrue\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task Decoder_owned_csr_uses_raw_reads_only_with_the_matching_batch_proof()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(CsrBatchCases.Source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        int start = source.IndexOf("function sum(", StringComparison.Ordinal);
        int end = source.IndexOf("function mismatched(", start, StringComparison.Ordinal);
        string loop = source[start..end];
        Assert.Contains("_csr_weights_", loop);
        Assert.Contains("_csr_vectors_", loop);
        Assert.DoesNotContain("__cope_native_CsrWeight(", loop);
        Assert.DoesNotContain("__cope_native_CsrValue(", loop);
        Assert.Contains("__cope_native_CsrWeight(other, entry)", source);
        Assert.Contains("__cope_native_CsrValue(other, start, entry)", source);

        ProcessResult result = await RunNodeAsync(source + """

            const batch = make();
            const other = tiny();
            console.log(sum(batch), missVector(), invalidColumn());
            for (const attempt of [() => appendAgain(batch), () => mismatched(batch, other),
                                   () => mismatchedBase(batch, other)]) {
                try { attempt(); console.log(false); }
                catch (error) { console.log(error instanceof RangeError); }
            }
            """);
        Assert.Equal("33 false false\ntrue\ntrue\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task Proven_csr_dot_loop_scores_tile_widths_and_preserves_scalar_tails()
    {
        const string dot = """
            function dot(batch: CsrBatch, seed: int): MutableArray<float> {
                if (!Tensor.CsrValid(batch)) {
                    return MutableArray<float>(1, -1.0);
                }
                const rows: int = Tensor.CsrRows(batch);
                const count: int = Tensor.CsrVectorCount(batch);
                const output: MutableArray<float> = MutableArray<float>(1 + rows * count);
                output[0] = Float.From(seed);
                for (let vector: int = 0; vector < count; vector = vector + 1) {
                    const base: int = vector * rows;
                    const vectorBase: int = Tensor.CsrVectorBase(batch, vector);
                    for (let row: int = 0; row < rows; row = row + 1) {
                        let sum: float = 0.0;
                        const end: int = Tensor.CsrRowEnd(batch, row);
                        for (let entry: int = Tensor.CsrRowStart(batch, row); entry < end; entry = entry + 1) {
                            sum = sum + Tensor.CsrWeight(batch, entry) * Tensor.CsrValue(batch, vectorBase, entry);
                        }
                        output[base + row + 1] = sum;
                    }
                }
                return output;
            }
            """;
        string scalar = dot.Replace("function dot(", "function scalar(", StringComparison.Ordinal)
            .Replace("1 + rows * count", "rows * count + 1", StringComparison.Ordinal);
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(dot + "\n" + scalar);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        int dotStart = source.IndexOf("function dot(", StringComparison.Ordinal);
        int scalarStart = source.IndexOf("function scalar(", StringComparison.Ordinal);
        int runtimeStart = source.IndexOf("function __cope_native_csrAccumulate(", StringComparison.Ordinal);
        Assert.Contains("__cope_native_csrProvenMultiply(", source[dotStart..scalarStart]);
        Assert.DoesNotContain("__cope_native_csrProvenMultiply(", source[scalarStart..runtimeStart]);

        ProcessResult result = await RunNodeAsync(source + """

            function matrix(rows, pairs, count) {
                const batch = __cope_native_CsrCreate(rows, 4, rows * pairs, count);
                for (let row = 0; row < rows; row++) {
                    batch.startRow();
                    for (let entry = 0; entry < pairs; entry++) {
                        const weight = entry < 3 ? [1e16, 1, -1e16][entry] : -0;
                        if (!batch.append(entry < 3 ? 0 : 3, weight)) throw Error("Invalid entry");
                    }
                }
                for (let vector = 0; vector < count; vector++) {
                    for (const value of [1, 1, 0, vector]) batch.appendVector(value);
                }
                if (!batch.seal()) throw Error("Invalid fixture");
                return batch;
            }
            function equal(batch) {
                const original = scalar(batch, 17);
                const optimized = dot(batch, 17);
                return original.length === optimized.length && original.every((value, i) => Object.is(value, optimized[i]));
            }
            const clock = globalThis.performance;
            globalThis.performance = undefined;
            console.log([0, 1, 3, 4, 5, 7, 8, 9, 31, 32].every(count => equal(matrix(3, 4, count))));
            globalThis.performance = clock;

            function calibrate(rows, faster) {
                const batch = matrix(rows, 880, 9);
                const widths = [8, 4, 4, 8, 8, 4];
                let reads = 0;
                globalThis.performance = {
                    now() {
                        const pair = reads >> 1;
                        const started = (reads++ % 2) === 0;
                        return 100 * pair + (started ? 0 : widths[pair] === faster ? 1 : 3);
                    }
                };
                let correct = true;
                for (let call = 0; call < 10; call++) correct = equal(batch) && correct;
                const key = rows + ":4:" + rows * 880 + ":9";
                const chosen = __cope_native_csrProvenMultiply.plans.get(key).width;
                console.log(correct, chosen, reads);
                globalThis.performance = clock;
            }
            calibrate(17, 8);
            calibrate(18, 4);
            """);
        Assert.Equal("true\ntrue 8 12\ntrue 4 12\n", result.StdOut);
    }

    [Fact]
    public async Task Csr_bulk_load_checks_both_ranges_and_preserves_wrapping_affine_values()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(CsrBatchCases.Source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            const batch = bulkTarget();
            const input = [99, -2147483648, 52];
            for (const [start, count] of [[-1, 1], [2, 2], [0, 3], [0, -1]]) {
                try { loadScaled(batch, input, start, count); console.log(false); }
                catch (error) { console.log(error instanceof RangeError); }
            }
            loadScaled(batch, input, input.length, 0);
            loadScaled(batch, input, 1, 1);
            input[1] = 0;
            console.log(finishBulk(batch), sum(batch));
            try { loadScaled(batch, input, 0, 0); console.log(false); }
            catch (error) { console.log(error instanceof RangeError); }
            """);
        Assert.Equal("true\ntrue\ntrue\ntrue\ntrue 2147483653\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task TensorCsrMatVec_preserves_entry_order_checks_storage_and_evaluates_arguments_once()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function dimension(log: MutableArray<int>, digit: int, extent: int): int {
                log[0] = log[0] * 10 + digit;
                return extent;
            }
            function run(offsets: int[], indices: MutableArray<int>, values: float[],
                vectors: MutableArray<float>, columns: int, count: int): float[] {
                return Tensor.CsrMatVec(offsets, indices, values, vectors, columns, count);
            }
            function ordered(log: MutableArray<int>): float[] {
                return Tensor.CsrMatVec([0, 1], [0], [3.0], [7.0],
                    dimension(log, 1, 1), dimension(log, 2, 1));
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            const offsets = [0, 3, 3, 5];
            const indices = [0, 3, 0, 1, 0];
            const values = [1e16, 1, -1e16, -2, 2];
            const vectors = [1, 3, 4, 1, 2, -1, 5, 0.5];
            console.log(run(offsets, indices, values, vectors, 4, 2).join(","));
            console.log(offsets.join(","), indices.join(","), values.join(","), vectors.join(","));
            const log = [0];
            console.log(ordered(log)[0], log[0]);
            console.log(run([0, 0, 0], [], [], [], 0, 2).join(","));
            console.log(run([0], [], [], [], 0, 2147483647).length);
            console.log(run([0, 1], [0], [1], [], 1, 0).length);
            const tiledRows = 20;
            const tiledEntries = 97;
            const tiledOffsets = new Array(tiledRows + 1).fill(tiledEntries);
            tiledOffsets.splice(0, 4, 0, 3, 5, 6);
            const tiledIndices = [0, 0, 0, 1, 2, 0, 3, ...new Array(90).fill(0)];
            const epsilon = 2 ** -27;
            const tiledWeights = [1e16, 1, -1e16, -1, 1 + epsilon, -0, 2, ...new Array(90).fill(0)];
            for (const [count, tile] of [[5, 4], [9, 8]]) {
                const tiledVectors = Array.from({ length: count }, (_, vector) => [1, 1, 1 - epsilon, vector + 1]).flat();
                const actual = run(tiledOffsets, tiledIndices, tiledWeights, tiledVectors, 4, count);
                const matches = actual.length === count * tiledRows && actual.every((value, index) => {
                    const expected = index % tiledRows === 3 ? 2 * (Math.floor(index / tiledRows) + 1) : 0;
                    return Object.is(value, expected);
                });
                console.log(__cope_native_csrTile(tiledRows, tiledEntries, count) === tile && matches);
            }
            const invalid = [
                [[], [], [], [], 0, 0],
                [[1, 1], [0], [1], [1], 1, 1],
                [[0, 0], [0], [1], [1], 1, 1],
                [[0, 1, 0, 1], [0], [1], [1], 1, 1],
                [[0, 2, 1], [0], [1], [1], 1, 1],
                [[0, 0.5, 1], [0], [1], [1], 1, 1],
                [[0, 1], [-1], [1], [1], 1, 1],
                [[0, 1], [1], [1], [], 1, 0],
                [[0, 1], [0.5], [1], [1], 1, 1],
                [[0, 1], [0], [], [1], 1, 1],
                [[0, 1], [0], [1], [], 1, 1],
                [[0], [], [], [], 2147483647, 2],
                [[0, 0, 0], [], [], [], 0, 2147483647],
            ];
            console.log(invalid.every(args => {
                try { run(...args); return false; }
                catch (error) { return error instanceof RangeError; }
            }));
            """);
        Assert.Equal("0,0,-4,0,0,6\n0,3,3,5 0,3,0,1,0 10000000000000000,1,-10000000000000000,-2,2 1,3,4,1,2,-1,5,0.5\n21 12\n0,0,0,0\n0\n0\ntrue\ntrue\ntrue\n",
            result.StdOut);
    }

    [Fact]
    public async Task Production_proves_fixed_array_indices_in_counted_and_descending_loops()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function sortDense(size: int): int {
                const values = MutableArray<int>(size);
                for (let index: int = 0; index < size; index = index + 1) {
                    values[index] = size - index;
                }
                for (let index: int = 1; index < size; index = index + 1) {
                    const pivot: int = values[index];
                    let slot: int = index;
                    while (slot > 0 && values[slot - 1] > pivot) {
                        values[slot] = values[slot - 1];
                        slot = slot - 1;
                    }
                    values[slot] = pivot;
                }
                let digits: int = 0;
                for (let index: int = 0; index < size; index = index + 1) {
                    digits = digits * 10 + values[index];
                }
                return digits;
            }
            function unsafeCursor(size: int, start: int): int {
                const values = MutableArray<int>(size);
                let slot: int = start;
                while (slot > 0 && values[slot - 1] == 0) {
                    slot = slot - 1;
                }
                return slot;
            }
            function reboundLength(): int {
                let size: int = 1;
                const values = MutableArray<int>(size);
                size = 2;
                for (let index: int = 0; index < size; index = index + 1) {
                    values[index] = index;
                }
                return 0;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string kernel = source[source.IndexOf("function sortDense(", StringComparison.Ordinal)
            ..source.IndexOf("function unsafeCursor(", StringComparison.Ordinal)];
        Assert.Contains("(values)[slot] = (values)[", kernel, StringComparison.Ordinal);
        Assert.DoesNotContain("Copeland array index is out of bounds", kernel, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"__cope_\w+_(?:get|idx)_", kernel);

        ProcessResult result = await RunNodeAsync(source + """

            console.log(sortDense(0), sortDense(4));
            try { unsafeCursor(1, 2); } catch (error) { console.log(error instanceof RangeError); }
            try { reboundLength(); } catch (error) { console.log(error instanceof RangeError); }
            """);
        Assert.Equal("0 1234\ntrue\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task Production_direct_capture_evaluates_all_factory_arguments_and_preserves_escaping_values()
    {
        const string source = """
            type Operation = (value: int) => int;

            function mark(log: MutableArray<int>, digit: int, value: int): int {
                log[0] = log[0] * 10 + digit;
                return value;
            }
            function make(left: int, unused: int, right: int): Operation {
                return capture { right, left } (value: int) => left * 100 + right * 10 + value;
            }
            function run(log: MutableArray<int>): int {
                let left: int = 2;
                const operation = make(mark(log, 1, left), mark(log, 2, 0), mark(log, 3, 4));
                left = 9;
                return operation(mark(log, 4, 5));
            }
            function escape(): Operation {
                const exposed = make(3, 0, 7);
                return exposed;
            }
            function useEscaped(): int { return escape()(8); }
            """;
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.DoesNotContain("const operation = make(", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("const exposed = make(", emitted.SourceText, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            const log = [0];
            console.log(run(log), log[0], useEscaped());
            """);
        Assert.Equal("245 1234 378\n", result.StdOut);
    }

    [Fact]
    public async Task Production_exact_integer_arithmetic_keeps_signed_truncation_and_unproven_traps()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function half(value: int): int { return Int.Truncate(Float.From(value) / 2.0); }
            function modSeven(value: int): int { return value % 7; }
            function overflow(value: int): int { return Int.Truncate(Float.From(value) / -1.0); }
            function divide(value: int, divisor: int): int { return value / divisor; }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Contains("(value / 2)", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("(value % 7)", emitted.SourceText, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            console.log(half(-2147483648), half(-7), half(2147483647), modSeven(-12));
            try { overflow(-2147483648); } catch (error) { console.log(error instanceof RangeError); }
            try { divide(1, 0); } catch (error) { console.log(error.message); }
            """);
        Assert.Equal("-1073741824 -3 1073741823 -5\ntrue\nInteger division by zero.\n", result.StdOut);
    }

    [Fact]
    public async Task Checked_float_conversions_preserve_traps_and_evaluation_order_in_node()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function floorValue(value: float): int { return Int.Floor(value); }
            function ceilValue(value: float): int { return Int.Ceil(value); }
            function truncValue(value: float): int { return Int.Truncate(value); }
            function roundValue(value: float): int { return Int.Round(value); }
            function tick(log: MutableArray<int>, digit: int, value: float): float {
                log[0] = log[0] * 10 + digit;
                return value;
            }
            function convert(log: MutableArray<int>): int {
                return Int.Floor(tick(log, 1, 2.75)) + Int.Round(tick(log, 2, -4.5));
            }
            function afterTrap(log: MutableArray<int>, value: float): int {
                return Int.Floor(tick(log, 3, value)) + Int.Ceil(tick(log, 4, 8.5));
            }
            function shortCircuit(log: MutableArray<int>, enabled: boolean, value: float): boolean {
                return enabled && Int.Truncate(tick(log, 5, value)) == 0;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        string source = Assert.IsType<string>(emitted.SourceText);
        string floor = source[source.IndexOf("function floorValue(", StringComparison.Ordinal)
            ..source.IndexOf("function ceilValue(", StringComparison.Ordinal)];
        Assert.Contains("= Math.floor(value);", floor, StringComparison.Ordinal);
        Assert.DoesNotContain("=>", floor, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            const conversions = [floorValue, ceilValue, truncValue, roundValue];
            console.log(conversions.map(fn => fn(-2.5)).join(","));
            console.log(floorValue(2147483647.75), ceilValue(-2147483648.75), truncValue(-2147483648.75));
            console.log(conversions.map(fn => Object.is(fn(-0), -0)).join(","));
            const bad = [NaN, Infinity, -Infinity, 2147483648, -2147483649];
            console.log(conversions.every(fn => bad.every(value => {
                try { fn(value); return false; }
                catch (error) { return error instanceof RangeError; }
            })));
            const log = [0];
            console.log(convert(log), log[0]);
            try { afterTrap(log, Infinity); } catch (error) { console.log(error instanceof RangeError, log[0]); }
            console.log(shortCircuit(log, false, NaN), log[0]);
            console.log(shortCircuit(log, true, 0.75), log[0]);
            """);
        Assert.Equal("-3,-2,-2,-3\n2147483647 -2147483648 -2147483648\ntrue,true,true,false\ntrue\n-3 12\ntrue 123\nfalse 123\ntrue 1235\n",
            result.StdOut);
    }

    [Fact]
    public async Task Production_array_checks_preserve_operand_order_and_assignment_value()
    {
        var compilation = CopelandCompiler.CompileToMir("""
            function tick(log: MutableArray<int>, digit: int, value: int): int {
                log[0] = log[0] * 10 + digit;
                return value;
            }
            function store(log: MutableArray<int>, index: int): int {
                const output = MutableArray<int>(1);
                return output[tick(log, 1, index)] = tick(log, 2, 9);
            }
            function source(log: MutableArray<int>): int[] {
                tick(log, 1, 0);
                return [7];
            }
            function read(log: MutableArray<int>): int {
                return source(log)[tick(log, 2, 0)];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Equal(2, Regex.Matches(emitted.SourceText!, "Copeland array index is out of bounds").Count);

        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            const valid = [0];
            const invalid = [0];
            const readOrder = [0];
            console.log(store(valid, 0), valid[0]);
            try { store(invalid, 1); } catch (error) { console.log(error instanceof RangeError, invalid[0]); }
            console.log(read(readOrder), readOrder[0]);
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("9 12\ntrue 1\n7 12\n", result.StdOut);
    }

    [Fact]
    public async Task Production_inlines_loop_array_checks_and_preserves_operand_order()
    {
        var compilation = CopelandCompiler.CompileToMir("""
            function tick(log: MutableArray<int>, digit: int, value: int): int {
                log[0] = log[0] * 10 + digit;
                return value;
            }
            function target(log: MutableArray<int>, output: MutableArray<int>): MutableArray<int> {
                tick(log, 1, 0);
                return output;
            }
            function store(output: MutableArray<int>, input: int[], log: MutableArray<int>, index: int, enabled: boolean): int {
                while (enabled) {
                    return target(log, output)[tick(log, 2, index)] = input[tick(log, 3, 0)];
                }
                return -1;
            }
            function hasValue(input: int[], index: int, enabled: boolean): boolean {
                for (let iteration: int = 0; iteration < 1; iteration = iteration + 1) {
                    if (enabled && input[index] != 0) { return true; }
                }
                return false;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string store = source[source.IndexOf("function store(", StringComparison.Ordinal)
            ..source.IndexOf("function hasValue(", StringComparison.Ordinal)];
        Assert.Contains("Copeland array index is out of bounds.", store, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"__cope_\w+_(?:get|idx)_", store);

        ProcessResult result = await RunNodeAsync(source + """

            for (const [index, input, enabled] of [[0, [7], true], [-1, [], true], [1, [], true], [0, [], true], [-1, [], false]]) {
                const output = [0];
                const log = [0];
                try {
                    console.log(store(output, input, log, index, enabled), output[0], log[0]);
                } catch (error) {
                    console.log(error instanceof RangeError, output[0], log[0]);
                }
            }
            console.log(hasValue([], 0, false), hasValue([7], 0, true));
            try { hasValue([], 0, true); } catch (error) { console.log(error instanceof RangeError); }
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("7 7 123\ntrue 0 12\ntrue 0 12\ntrue 0 123\n-1 0 0\nfalse true\ntrue\n", result.StdOut);
    }

    [Fact]
    public async Task Array_ranges_lower_without_a_view_allocation_or_proven_index_checks()
    {
        var compilation = CopelandCompiler.CompileToMir("""
            function stamp(log: MutableArray<int>, digit: int, value: int): int {
                log[0] = log[0] * 10 + digit;
                return value;
            }
            function receiver(values: MutableArray<int>, log: MutableArray<int>): MutableArray<int> {
                stamp(log, 1, 0);
                return values;
            }
            function write(values: MutableArray<int>, log: MutableArray<int>, end: int, index: int): int {
                const view = receiver(values, log)[stamp(log, 2, 1)..stamp(log, 3, end)];
                return view[index] = stamp(log, 4, 9);
            }
            function sum(values: int[], begin: int, end: int): int {
                const view = values[begin .. end];
                let result: int = 0;
                for (const index of 0 .. view.length) {
                    result = result + view[index];
                }
                return result;
            }
            function offsets(values: int[], begin: int): int {
                const base: int = begin;
                const view = values[base .. base + 4];
                let result: int = 0;
                for (const index of 0 .. 2) {
                    result = result + view[index + 2];
                }
                return result;
            }
            function count(log: MutableArray<int>, first: int, last: int): int {
                let count: int = 0;
                for (const index of stamp(log, 1, first) .. stamp(log, 2, last)) {
                    if (index < 0) { continue; }
                    count = count + 1;
                    if (index == 1) { break; }
                }
                return count;
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        string source = Assert.IsType<string>(emitted.SourceText);
        string loops = source[source.IndexOf("function sum(", StringComparison.Ordinal)
            ..source.IndexOf("function count(", StringComparison.Ordinal)];
        Assert.Contains("__cope_native_ArrayRangeLength(", loops, StringComparison.Ordinal);
        Assert.DoesNotContain("__cope_native_ArrayRangeIndex(", loops, StringComparison.Ordinal);
        Assert.DoesNotContain(".slice(", loops, StringComparison.Ordinal);

        ProcessResult result = await RunNodeAsync(source + """

            for (const [end, index] of [[3, 1], [3, -1], [3, 2], [4, 0], [0, 0], [1, 0]]) {
                const values = [1, 2, 3];
                const log = [0];
                try { console.log(write(values, log, end, index), log[0], values.join(',')); }
                catch (error) { console.log(error instanceof RangeError, log[0], values.join(',')); }
            }
            console.log(sum([1, 2, 3], 1, 3), sum([1, 2, 3], 3, 3), offsets([1, 2, 3, 4, 5], 1));
            for (const [first, last] of [[-1, 3], [3, 1], [2, 2], [2147483646, 2147483647]]) {
                const log = [0];
                console.log(count(log, first, last), log[0]);
            }
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("9 1234 1,2,9\ntrue 123 1,2,3\ntrue 123 1,2,3\ntrue 123 1,2,3\n"
            + "true 123 1,2,3\ntrue 123 1,2,3\n5 0 9\n2 12\n0 12\n0 12\n1 12\n", result.StdOut);
    }

    [Theory]
    [InlineData("const view = data[0..1]; return view;", "COPE-RANGE-0006")]
    [InlineData("let view = data[0..1]; return data;", "COPE-RANGE-0003")]
    [InlineData("const view = data[0.5..1]; return data;", "COPE-RANGE-0001")]
    [InlineData("const view = data[0..1]; view[0] = 7; return data;", "COPE-ARRAY-0004")]
    [InlineData("const list = MutableList<int>(); const view = list[0..0]; return data;", "COPE-RANGE-0004")]
    [InlineData("for (const view = data[0..1]; false;) { } return data;", "COPE-RANGE-0003")]
    public void Array_ranges_enforce_local_fixed_storage(string body, string diagnostic)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("function check(data: int[]): int[] { " + body + " }");
        Assert.Contains(compilation.Diagnostics, item => item.Id == diagnostic);
    }

    [Fact]
    public async Task Production_folds_constant_branches_and_proven_array_reads()
    {
        var compilation = CopelandCompiler.CompileToMir("""
            function mark(log: MutableArray<int>, digit: int): int {
                log[0] = log[0] * 10 + digit;
                return digit;
            }
            function fold(log: MutableArray<int>): int {
                if (false) { mark(log, 7); }
                return if (true) { [31, 47][1] } else { mark(log, 8) };
            }
            function effects(log: MutableArray<int>): int {
                return [mark(log, 1), mark(log, 2)][1];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.Contains("return 47;", emitted.SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("if (false)", emitted.SourceText, StringComparison.Ordinal);
        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            const log = [0];
            console.log(fold(log), log[0]);
            console.log(effects(log), log[0]);
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("47 0\n2 12\n", result.StdOut);
    }

    [Theory]
    [InlineData(JavaScriptEmissionProfile.Diagnostic)]
    [InlineData(JavaScriptEmissionProfile.Symbolic)]
    [InlineData(JavaScriptEmissionProfile.Production)]
    public async Task Discarded_array_assignments_check_bounds_before_evaluating_the_value(JavaScriptEmissionProfile profile)
    {
        var compilation = CopelandCompiler.CompileToMir("""
            record Operand { value: int; }

            function recordOperand(log: MutableArray<int>, digit: int, value: int): Operand {
                log[0] = log[0] * 10 + digit;
                return { value };
            }

            function receiver(log: MutableArray<int>, output: MutableArray<int>): MutableArray<int> {
                recordOperand(log, 1, 0);
                return output;
            }

            function store(log: MutableArray<int>, output: MutableArray<int>, index: int): void {
                receiver(log, output)[recordOperand(log, 2, index).value] = recordOperand(log, 3, 9).value;
            }

            function storeInIncrement(log: MutableArray<int>, output: MutableArray<int>, index: int): void {
                for (let count: int = 0; count < 1; receiver(log, output)[recordOperand(log, 2, index).value] = recordOperand(log, 3, 9).value) {
                    count = count + 1;
                    continue;
                }
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = profile });
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        ProcessResult result = await RunNodeAsync(emitted.SourceText + """

            for (const write of [store, storeInIncrement]) {
                for (const index of [0, -1, 1]) {
                    const log = [0];
                    const output = [0];
                    try {
                        write(log, output, index);
                        console.log(output[0], log[0]);
                    } catch (error) {
                        console.log(error instanceof RangeError, output[0], log[0]);
                    }
                }
            }
            """);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("9 123\ntrue 0 12\ntrue 0 12\n9 123\ntrue 0 12\ntrue 0 12\n", result.StdOut);
        Assert.DoesNotMatch(@"return \w*array_value_\d+", emitted.SourceText!);
    }

    [Fact]
    public async Task Node_executes_Option_optional_fields_chaining_and_lazy_coalescing_without_truthiness()
    {
        JavaScriptCompilation emitted = Emit("""
            record Address { city?: string; }
            record User { address?: Address; }

            function presentFalse(): boolean { const value: Option<boolean> = Some(false); return value ?? true; }
            function presentZero(): int { const value: Option<int> = 0; return value ?? 7; }
            function missing(): string { const value: Option<string> = None; return value ?? "fallback"; }
            function nested(): string {
                const user: User = { address: { city: "Paris" } };
                return user.address?.city ?? "Unknown";
            }
            function stringLength(): int {
                const value: Option<string> = Some("");
                return value?.length ?? 7;
            }
            function optionalCall(): int {
                const value: Option<MutableArray<int>> = MutableArray<int>(2);
                return value?.freeze()?.length ?? 0;
            }
            function fallback(buffer: MutableArray<int>): int {
                buffer[0] = buffer[0] + 1;
                return 9;
            }
            function lazyFallback(): int {
                const buffer: MutableArray<int> = MutableArray<int>(1);
                const value: Option<int> = Some(0);
                const selected: int = value ?? fallback(buffer);
                return selected + buffer[0];
            }
            function make(buffer: MutableArray<int>): Option<int> {
                buffer[0] = buffer[0] + 1;
                return 2;
            }
            function onceLeft(): int {
                const buffer: MutableArray<int> = MutableArray<int>(1);
                const selected: int = make(buffer) ?? 0;
                return selected + buffer[0];
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(
            emitted.SourceText + "console.log(presentFalse()); console.log(presentZero()); console.log(missing()); console.log(nested()); console.log(stringLength()); console.log(optionalCall()); console.log(lazyFallback()); console.log(onceLeft());\n");

        Assert.Equal("false\n0\nfallback\nParis\n0\n2\n0\n3\n", result.StdOut);
        Assert.DoesNotContain("undefined", emitted.SourceText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Node_executes_pipeline_as_ordinary_calls()
    {
        JavaScriptCompilation emitted = Emit("""
            function increment(value: number): number { return value + 1; }
            function double(value: number): number { return value * 2; }
            function main(): number { return 20 |> increment |> double; }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        Assert.DoesNotContain("Pipeline", emitted.SourceText, StringComparison.Ordinal);
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(main());\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("42\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_executes_array_length_indexing_and_for_of()
    {
        JavaScriptCompilation emitted = Emit("""
            function main(): number {
                const values: number[] = [2, 3, 5];
                let total: number = 0;
                for (const value of values) { total = total + value; }
                return Float.From(values.length) + values[0] + total;
            }
            function invalid(): number {
                const values: number[] = [2];
                return values[1];
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(main()); try { invalid(); } catch (error) { console.log(error.message); }\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("15\nCopeland array index is out of bounds.\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_executes_mutable_numeric_storage_and_freezes_a_snapshot()
    {
        JavaScriptCompilation emitted = Emit("""
            function main(): int {
                const values: MutableArray<int> = MutableArray<int>(5);
                let index: int = 0;
                while (index < values.length) {
                    values[index] = index * index;
                    index = index + 1;
                }
                const frozen: int[] = values.freeze();
                values[2] = 99;
                return frozen[2] + values[2];
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(main());\n");

        Assert.Equal("103\n", result.StdOut);
        Assert.Contains("Object.freeze", emitted.SourceText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Node_executes_an_embedded_static_table_without_runtime_reconstruction()
    {
        JavaScriptCompilation emitted = Emit("""
            function makeSquares(size: int): int[] {
                const values: MutableArray<int> = MutableArray<int>(size);
                let index: int = 0;
                while (index < values.length) {
                    values[index] = index * index;
                    index = index + 1;
                }
                return values.freeze();
            }
            function answer(): int {
                const values: int[] = static makeSquares(5);
                return values[4];
            }
            """);

        string sourceText = Assert.IsType<string>(emitted.SourceText);
        ProcessResult result = await RunNodeAsync(sourceText + "console.log(answer());\n");

        Assert.Equal("16\n", result.StdOut);
        Assert.Equal(1, sourceText.Split("makeSquares(", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public async Task Node_runs_a_lazy_generator_with_aliases_and_delegation()
    {
        JavaScriptCompilation emitted = Emit("""
            function* tail(): Iterable<number> {
                yield return 3;
            }
            export function* values(): Iterable<number> {
                yield 1;
                yield return 2;
                yield* tail();
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "const iterator = values(); console.log(iterator.next().value); console.log([...iterator].join(',')); console.log([...values()].join(','));\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("1\n2,3\n1,2,3\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_generator_advancement_completion_close_and_failure_follow_the_iterator_contract()
    {
        JavaScriptCompilation emitted = Emit("""
            function* values(): Iterable<number> {
                yield 1;
                yield return 2;
            }

            function* delegated(): Iterable<number> {
                yield 0;
                yield* values();
            }

            function* emptyReturn(): Iterable<number> {
                return;
            }

            function* emptyBreak(): Iterable<number> {
                yield break;
            }

            function failed(): number ! string {
                return err("broken");
            }

            function* faulty(): Iterable<number> {
                yield 1;
                const ignored: number = failed()!;
            }
            """);

        const string suffix = """
            const first = values();
            const second = values();
            console.log(first.next().value);
            console.log(second.next().value);
            console.log(first.next().value);
            console.log(first.next().done);
            console.log(first.next().done);
            console.log(emptyReturn().next().done);
            console.log(emptyBreak().next().done);
            const delegatedIterator = delegated();
            console.log(delegatedIterator.next().value);
            console.log(delegatedIterator.next().value);
            console.log(delegatedIterator.return().done);
            console.log(delegatedIterator.next().done);
            const faultyIterator = faulty();
            console.log(faultyIterator.next().value);
            try { faultyIterator.next(); } catch { console.log("failed"); }
            let reentrant;
            function* nativeReentrant() { reentrant.next(); yield 1; }
            reentrant = nativeReentrant();
            try { reentrant.next(); } catch (error) { console.log(error instanceof TypeError); }
            """;
        ProcessResult result = await RunNodeAsync(emitted.SourceText + suffix);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("1\n1\n2\ntrue\ntrue\ntrue\ntrue\n0\n1\ntrue\ntrue\n1\nfailed\ntrue\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_propagates_a_result_after_await_without_host_rejection()
    {
        JavaScriptCompilation emitted = Emit("""
            async function parse(value: number): number ! string { return value + 1; }
            async function load(value: number): number ! string {
                const pending: Async<number ! string> = parse(value);
                const parsed: number = await pending?;
                return parsed + 1;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "const result = load(40).value; console.log(result.$tag); console.log(result.$payload[0]);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("ok\n42\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_constructs_and_reads_an_inferred_record_after_await()
    {
        JavaScriptCompilation emitted = Emit("""
            async function load(value: number): number ! string {
                return value + 1;
            }

            async function compose(value: number): number ! string {
                const pending: Async<number ! string> = load(value);
                const loaded: number = await pending?;
                const local = { value: loaded, doubled: loaded * 2 };
                return local.value + local.doubled;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(
            emitted.SourceText + "const result = compose(13).value; console.log(result.$tag); console.log(result.$payload[0]);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("ok\n42\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_propagates_a_result_error_after_await_without_host_rejection()
    {
        JavaScriptCompilation emitted = Emit("""
            async function parse(value: number): number ! string {
                if (value < 0) { return err("negative"); }
                return value + 1;
            }
            async function load(value: number): number ! string {
                const pending: Async<number ! string> = parse(value);
                const parsed: number = await pending?;
                return parsed + 1;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "const result = load(-1).value; console.log(result.$tag); console.log(result.$payload[0]);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("err\nnegative\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_propagates_an_awaited_result_inside_a_return_expression()
    {
        const string source = """
            async function parse(value: number): number ! string {
                if (value < 0) { return err("negative"); }
                return value + 1;
            }
            async function load(value: number): number ! string {
                return (await parse(value)?) + 1;
            }
            """;
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation symbolic = JavaScriptBackend.Emit(compilation.MirCompilation.Program!, new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Symbolic });

        Assert.True(diagnostic.Success, string.Join(Environment.NewLine, diagnostic.Diagnostics));
        Assert.True(symbolic.Success, string.Join(Environment.NewLine, symbolic.Diagnostics));
        const string suffix = "const ok = load(40).value; const err = load(-1).value; console.log(ok.$tag); console.log(ok.$payload[0]); console.log(err.$tag); console.log(err.$payload[0]);\n";
        ProcessResult result = await RunNodeAsync(diagnostic.SourceText + suffix);
        ProcessResult symbolicResult = await RunNodeAsync(symbolic.SourceText + suffix);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("ok\n42\nerr\nnegative\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
        Assert.Equal(result, symbolicResult);
    }

    [Fact]
    public async Task Node_recovers_a_typed_result_through_an_async_try_except_handler()
    {
        const string source = """
            async function parse(value: number): number ! string { return value + 1; }
            function failed(): number ! string { return err("negative"); }
            async function load(value: number): number {
                return try {
                    const parsed: number = await parse(value)?;
                    parsed + 1
                } except (error) {
                    0
                };
            }
            """;
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation symbolic = JavaScriptBackend.Emit(
            compilation.MirCompilation.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Symbolic });

        Assert.True(diagnostic.Success, string.Join(Environment.NewLine, diagnostic.Diagnostics));
        Assert.True(symbolic.Success, string.Join(Environment.NewLine, symbolic.Diagnostics));
        const string suffix = """
            const delayed = __cope_async_pending();
            parse = () => delayed;
            const suspended = load(40);
            console.log(suspended.completed);
            delayed.resolve(failed());
            console.log(suspended.completed);
            console.log(suspended.value);
            """;
        ProcessResult result = await RunNodeAsync(diagnostic.SourceText + suffix);
        ProcessResult symbolicResult = await RunNodeAsync(symbolic.SourceText + suffix);

        Assert.Equal("false\ntrue\n0\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
        Assert.Equal(result, symbolicResult);
    }

    [Fact]
    public async Task Node_executes_nested_await_expressions_and_short_circuiting()
    {
        const string source = """
            async function read(value: number): number { return value + 1; }
            async function truth(): boolean { return true; }
            async function falsehood(): boolean { return false; }
            async function combine(value: number): number {
                return (await read(value)) + (await read(1));
            }
            async function shortCircuit(flag: boolean): boolean {
                return flag && await truth();
            }
            async function fallback(flag: boolean): boolean {
                return flag || await falsehood();
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation symbolic = JavaScriptBackend.Emit(compilation.MirCompilation.Program!, new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Symbolic });

        Assert.True(diagnostic.Success, string.Join(Environment.NewLine, diagnostic.Diagnostics));
        Assert.True(symbolic.Success, string.Join(Environment.NewLine, symbolic.Diagnostics));
        const string suffix = "console.log(combine(40).value); console.log(shortCircuit(false).value); console.log(shortCircuit(true).value); console.log(fallback(true).value); console.log(fallback(false).value);\n";
        ProcessResult result = await RunNodeAsync(diagnostic.SourceText + suffix);
        ProcessResult symbolicResult = await RunNodeAsync(symbolic.SourceText + suffix);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("43\nfalse\ntrue\ntrue\nfalse\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
        Assert.Equal(result, symbolicResult);
    }

    [Fact]
    public async Task Node_reenters_an_async_loop_condition()
    {
        JavaScriptCompilation emitted = Emit("""
            async function below(value: number): boolean { return value < 3; }
            async function count(): number {
                let value: number = 0;
                while (await below(value)) {
                    value = value + 1;
                }
                return value;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(count().value);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("3\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_executes_async_for_with_continue_through_increment_state()
    {
        JavaScriptCompilation emitted = Emit("""
            async function count(): number {
                let total: number = 0;
                for (let index: number = 0; index < 5; index = index + 1) {
                    if (index == 2) { continue; }
                    total = total + index;
                }
                return total;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(count().value);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("8\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_executes_async_while_with_explicit_loop_state()
    {
        JavaScriptCompilation emitted = Emit("""
            async function count(): number {
                let value: number = 0;
                while (value < 3) { value = value + 1; }
                return value;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(count().value);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("3\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_resumes_an_await_inside_an_explicit_loop_state()
    {
        JavaScriptCompilation emitted = Emit("""
            async function next(value: number): number { return value + 1; }
            async function count(): number {
                let value: number = 0;
                while (value < 3) {
                    const pending: Async<number> = next(value);
                    value = await pending;
                }
                return value;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(count().value);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("3\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_executes_async_loop_break_and_continue_as_state_jumps()
    {
        JavaScriptCompilation emitted = Emit("""
            async function count(): number {
                let value: number = 0;
                let total: number = 0;
                while (value < 5) {
                    value = value + 1;
                    if (value == 2) { continue; }
                    if (value == 4) { break; }
                    total = total + value;
                }
                return total;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(count().value);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("4\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_executes_async_if_through_explicit_state_transition()
    {
        JavaScriptCompilation emitted = Emit("""
            async function choose(flag: boolean): number {
                if (flag) { return 1; }
                return 2;
            }
            """);

        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(choose(true).value); console.log(choose(false).value);\n");

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("1\n2\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Internal_async_pending_seam_arbitrates_terminal_outcomes_once()
    {
        JavaScriptCompilation emitted = Emit("async function value(): number { return 1; }");
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        const string suffix = """
            const pending = __cope_async_pending();
            let resumed = 0;
            let cancelled = 0;
            pending.subscribe(() => resumed += 1, () => cancelled += 1, () => { throw new Error("unexpected panic"); });
            pending.cancel();
            pending.resolve(99);
            pending.cancel();
            console.log(pending.completed);
            console.log(pending.cancelled);
            console.log(pending.panicked);
            console.log(resumed);
            console.log(cancelled);
            """;

        ProcessResult result = await RunNodeAsync(emitted.SourceText + suffix);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("true\ntrue\nfalse\n0\n1\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_executes_explicit_async_state_machine_in_both_profiles()
    {
        const string source = """
            async function read(value: number): number { return value + 1; }
            async function load(value: number): number {
                const pending: Async<number> = read(value);
                const result: number = await pending;
                return result + 1;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation symbolic = JavaScriptBackend.Emit(compilation.MirCompilation.Program!, new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Symbolic });
        Assert.True(diagnostic.Success, string.Join(Environment.NewLine, diagnostic.Diagnostics));
        Assert.True(symbolic.Success, string.Join(Environment.NewLine, symbolic.Diagnostics));
        Assert.Contains("switch (frame.__cope_state)", diagnostic.SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("async function", diagnostic.SourceText, StringComparison.Ordinal);

        const string suffix = """
            const pending = load(40);
            console.log(pending.completed);
            console.log(pending.value);
            console.log(pending.value);
            const delayed = __cope_async_pending();
            read = () => delayed;
            const suspended = load(40);
            console.log(suspended.completed);
            delayed.cancel();
            console.log(suspended.completed);
            console.log(suspended.cancelled);
            """;
        ProcessResult diagnosticResult = await RunNodeAsync(diagnostic.SourceText + suffix);
        ProcessResult symbolicResult = await RunNodeAsync(symbolic.SourceText + suffix);

        Assert.Equal(0, diagnosticResult.ExitCode);
        Assert.Equal("true\n42\n42\nfalse\ntrue\ntrue\n", diagnosticResult.StdOut);
        Assert.Equal(string.Empty, diagnosticResult.StdErr);
        Assert.Equal(diagnosticResult, symbolicResult);
    }

    [Fact]
    public async Task Node_executes_lifted_noncapturing_arrows_with_the_callable_carrier()
    {
        JavaScriptCompilation emitted = Emit("""
            type Operation = (value: number) => number;
            function main(): number {
                const double = (value: number) => value * 2;
                const increment: Operation = value => value + 1;
                return increment(double(20));
            }
            """);

        string script = emitted.SourceText + "console.log(main());\n";
        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal(0, first.ExitCode);
        Assert.Equal("41\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_executes_explicit_capture_through_a_private_immutable_environment()
    {
        JavaScriptCompilation emitted = Emit("""
            function makeAdder(base: number): (value: number) => number {
                return capture { base } (value: number) => base + value;
            }
            function main(): number { return makeAdder(20)(22); }
            """);

        Assert.Contains("__cope_callable_capture", emitted.SourceText, StringComparison.Ordinal);
        Assert.Contains("Object.create(null)", emitted.SourceText, StringComparison.Ordinal);
        string script = emitted.SourceText + "console.log(main());\n";
        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal(0, first.ExitCode);
        Assert.Equal("42\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_explicit_capture_snapshots_a_rebound_let_at_construction_time()
    {
        JavaScriptCompilation emitted = Emit("""
            type Operation = (value: number) => number;
            function make(): Operation {
                let base: number = 10;
                const add = capture { base } (value: number) => base + value;
                base = 20;
                return add;
            }
            function main(): number { return make()(5); }
            """);

        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(main());\n");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("15\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Diagnostic_and_symbolic_profiles_share_explicit_capture_semantics()
    {
        const string source = """
            type Operation = (value: number) => number;
            function make(base: number): Operation { return capture { base } (value: number) => base + value; }
            function main(): number { return make(20)(22); }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation symbolic = JavaScriptBackend.Emit(
            compilation.MirCompilation.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Symbolic });

        ProcessResult first = await RunNodeAsync(diagnostic.SourceText + "console.log(main());\n");
        ProcessResult second = await RunNodeAsync(symbolic.SourceText + "console.log(main());\n");
        Assert.Equal(0, first.ExitCode);
        Assert.Equal(first.StdOut, second.StdOut);
        Assert.Equal("42\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(string.Empty, second.StdErr);
    }

    [Fact]
    public async Task Node_callable_values_survive_array_record_and_enum_storage()
    {
        JavaScriptCompilation emitted = Emit("""
            type Operation = (value: number) => number;
            record Box { operation: Operation; }
            enum Choice { Value(operation: Operation), }
            function makeAdder(base: number): Operation { return capture { base } (value: number) => base + value; }
            function main(): number {
                const values: Operation[] = [makeAdder(1)];
                const box: Box = { operation: makeAdder(2) };
                const choice: Choice = Choice.Value(box.operation);
                return match choice { Value(operation) => operation(40), };
            }
            """);

        ProcessResult result = await RunNodeAsync(emitted.SourceText + "console.log(main());\n");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("42\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_Executes_Foundational_Control_Flow_Repeatedly()
    {
        const string source = """
            function main(): number {
                let total: number = 0;
                for (let index: number = 0; index < 5; index = index + 1) {
                    if (index == 2) { continue; }
                    total = total + index;
                }
                while (total < 8) { total = total + 1; }
                return total;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        string script = emitted.SourceText + "console.log(main());\n";
        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal(0, first.ExitCode);
        Assert.Equal("8\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_executes_callable_reference_and_rejects_a_plain_host_function()
    {
        const string source = """
            type Operation = (value: number) => number;
            function increment(value: number): number { return value + 1; }
            function apply(operation: Operation, value: number): number { return operation(value); }
            function main(): number { const operation = increment; return apply(operation, 4); }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        string script = emitted.SourceText + """
            console.log(main());
            try {
              __cope_callable_invoke(function () { return 1; }, "(named:number)->named:number", [1]);
              console.log("counterfeit");
            } catch (error) {
              console.log("rejected");
            }
            """;
        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal(0, first.ExitCode);
        Assert.Equal("5\nrejected\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_rejects_callable_carrier_counterfeits_and_preserves_private_provenance()
    {
        const string source = """
            type Operation = (value: number) => number;
            function increment(value: number): number { return value + 1; }
            function main(): number { const operation: Operation = increment; return operation(4); }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));

        string script = emitted.SourceText + """
            const signature = "(named:number)->named:number";
            const carrier = __cope_callable_ref(signature, increment);
            function category(value, requestedSignature) {
              try { __cope_callable_invoke(value, requestedSignature, [1]); return "accepted"; }
              catch (error) { return "rejected"; }
            }
            const copied = Object.create(null);
            for (const symbol of Object.getOwnPropertySymbols(carrier)) { copied[symbol] = carrier[symbol]; }
            Object.freeze(copied);
            let mutation = "accepted";
            try { carrier.extra = 1; delete carrier.extra; } catch (error) { mutation = "rejected"; }
            console.log(main());
            console.log(Object.getPrototypeOf(carrier) === null);
            console.log(Object.isFrozen(carrier));
            console.log(Object.getOwnPropertyNames(carrier).length === 0 && Object.getOwnPropertySymbols(carrier).length === 0);
            console.log(category(function () { return 1; }, signature));
            console.log(category({}, signature));
            console.log(category(Object.freeze(Object.create(null)), signature));
            console.log(category(copied, signature));
            console.log(category(carrier, "()->named:number"));
            console.log(mutation);
            console.log(category(carrier, signature));
            """;

        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal("5\ntrue\ntrue\ntrue\nrejected\nrejected\nrejected\nrejected\nrejected\nrejected\naccepted\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_Proves_ordinary_arrays_are_mutable_ordered_and_evaluate_selected_elements_once()
    {
        JavaScriptCompilation emitted = Emit("""
            record Entry { label: string; }
            enum State { Off, On(value: number), }
            function first(): number { return 1; }
            function second(): number { return 2; }
            function selected(): number { return 3; }
            function unselected(): number { return 99; }
            function values(): number[][] {
                return [[first(), second()], if true { [selected()] } else { [unselected()] }];
            }
            function entries(): Entry[] { return [{ label: "first" }, { label: "second" }]; }
            function states(): State[] { return [State.Off, State.On(4)]; }
            """);

        string script = emitted.SourceText + """
            const trace = [];
            function wrap(original, name) {
              return (...args) => { trace.push(name); return original(...args); };
            }
            first = wrap(first, "first");
            second = wrap(second, "second");
            selected = wrap(selected, "selected");
            unselected = wrap(unselected, "unselected");
            const rows = values();
            const entryValues = entries();
            const stateValues = states();
            const field = value => value[Object.getOwnPropertySymbols(value)[1]];
            console.log(trace.join(","));
            console.log(JSON.stringify(rows));
            console.log(!Object.isFrozen(rows) && !Object.isFrozen(rows[0]));
            console.log([field(entryValues[0]), field(entryValues[1])].join(","));
            console.log(stateValues.map(value => value.$tag).join(","));
            console.log(stateValues[1].$payload[0]);
            """;

        ProcessResult firstRun = await RunNodeAsync(script);
        ProcessResult secondRun = await RunNodeAsync(script);

        Assert.Equal("first,second,selected\n[[1,2],[3]]\ntrue\nfirst,second\nOff,On\n4\n", firstRun.StdOut);
        Assert.Equal(string.Empty, firstRun.StdErr);
        Assert.Equal(firstRun, secondRun);
    }

    [Fact]
    public async Task Node_Proves_Table_Columnar_Immutability_Nominality_And_Bounds()
    {
        JavaScriptCompilation emitted = Emit("""
            record table First {
                x: number = [-0.0, 2];
                label: string = ["zero", "two"];
            }
            record table Second {
                x: number = [-0.0, 2];
                label: string = ["zero", "two"];
            }
            function first(): First { return First; }
            function again(): First { return First; }
            function getColumn(): column number { return First.x; }
            function read(index: number): number ! TableBoundsError { return First.x[index]; }
            function row(index: number): First.Row ! TableBoundsError { return First[index]; }
            function field(): number { const value: First.Row = First[1]!; return value.x; }
            function other(): Second.Row ! TableBoundsError { return Second[0]; }
            function readFirst(value: First.Row): number { return value.x; }
            """);

        string script = emitted.SourceText + """
            const table = first();
            const same = again();
            const columnValue = getColumn();
            const tableSymbols = Object.getOwnPropertySymbols(table);
            const columnSymbols = Object.getOwnPropertySymbols(columnValue);
            function category(action) {
              try { action(); return "accepted"; } catch (error) { return error.message; }
            }
            console.log(table === same);
            console.log(Object.getPrototypeOf(table) === null && Object.isFrozen(table));
            console.log(Object.getPrototypeOf(columnValue) === null && Object.isFrozen(columnValue));
            console.log(Array.isArray(columnValue));
            console.log(tableSymbols.every((symbol) => {
              const descriptor = Object.getOwnPropertyDescriptor(table, symbol);
              return descriptor.writable === false && descriptor.configurable === false;
            }));
            console.log(columnSymbols.every((symbol) => {
              const descriptor = Object.getOwnPropertyDescriptor(columnValue, symbol);
              return descriptor.writable === false && descriptor.configurable === false;
            }));
            console.log(read(0).$payload[0]);
            console.log(Object.is(read(-0).$payload[0], -0));
            console.log(read(NaN).$payload[0].$tag);
            console.log(read(Infinity).$payload[0].$tag);
            console.log(read(0.5).$payload[0].$tag);
            console.log(read(-1).$payload[0].$tag);
            console.log(read(2).$payload[0].$tag);
            console.log(field());
            try { table.extra = 1; } catch (error) {}
            try { columnValue.extra = 1; } catch (error) {}
            console.log(!Object.prototype.hasOwnProperty.call(table, "extra"));
            console.log(!Object.prototype.hasOwnProperty.call(columnValue, "extra"));
            console.log(category(() => readFirst(other(0).$payload[0])));
            """;

        ProcessResult firstRun = await RunNodeAsync(script);
        ProcessResult secondRun = await RunNodeAsync(script);

        string invariant = "Copeland JavaScript backend invariant failure.\n";
        Assert.Equal(
            "true\ntrue\ntrue\nfalse\ntrue\ntrue\n-0\ntrue\nInvalidIndex\nInvalidIndex\nInvalidIndex\nOutOfBounds\nOutOfBounds\n2\ntrue\ntrue\n"
            + invariant,
            firstRun.StdOut);
        Assert.Equal(string.Empty, firstRun.StdErr);
        Assert.Equal(firstRun, secondRun);
    }

    [Fact]
    public async Task Node_executes_frozen_inferred_record_shapes_with_generic_reuse_and_with_updates()
    {
        JavaScriptCompilation emitted = Emit("""
            function identity<T>(value: T): T { return value; }
            function main(): int {
                const original = { x: 1, y: 2 };
                const peer = identity({ x: 3, y: 4 });
                const moved = original with { x: peer.x + 37 };
                const nested = { point: moved };
                return nested.point.x + nested.point.y;
            }
            """);

        ProcessResult result = await RunNodeAsync(emitted.SourceText + "\nconsole.log(main());\n");

        Assert.Equal("42\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Node_Proves_Record_Nominality_Immutability_And_Representation_Isolation()
    {
        JavaScriptCompilation emitted = Emit("""
            record First { x: number; y: number; }
            record Second { x: number; y: number; }
            record Nested { value: First; }
            enum Box { Value(value: First), }
            function makeFirst(): First { return { x: 40, y: 2 }; }
            function makeSecond(): Second { return { x: 40, y: 2 }; }
            function makeNested(): Nested { return { value: { x: 40, y: 2 } }; }
            function makeBox(): Box { return Box.Value({ x: 40, y: 2 }); }
            function makeResult(): First ! string { return ok({ x: 40, y: 2 }); }
            function bad(): First ! string { return err("bad"); }
            function fallback(): First { return { x: 40, y: 2 }; }
            function handled(): First { return try { bad()? } except (error) { fallback() }; }
            function goodNumber(): number ! string { return ok(1); }
            function guarded(value: First): number { return try { goodNumber()?; value.x } except (error) { 0 }; }
            function readFirst(value: First): number { return value.x + value.y; }
            function readBox(value: Box): number { return match value { Value(item) => item.x, }; }
            function readResult(value: First ! string): number { return match value { ok(item) => item.x, err(error) => 0, }; }
            """);

        Match flowFactory = Regex.Match(emitted.SourceText!, @"function (?<name>__cope_m3_flow_value_\d+)\(");
        Assert.True(flowFactory.Success, emitted.SourceText);
        string script = (emitted.SourceText + """
            const first = makeFirst();
            const second = makeSecond();
            const nested = makeNested();
            const symbols = Object.getOwnPropertySymbols(first);
            const descriptorsAreFixed = symbols.every((symbol) => {
              const descriptor = Object.getOwnPropertyDescriptor(first, symbol);
              return descriptor.writable === false && descriptor.configurable === false;
            });
            function category(action) {
              try { action(); return "accepted"; } catch (error) { return error.message; }
            }
            const ordinary = { x: 40, y: 2 };
            const frozen = Object.freeze({ x: 40, y: 2 });
            const nullPrototype = Object.freeze(Object.assign(Object.create(null), { "$record": "r1", "$field": 40 }));
            const copiedRecord = Object.create(null);
            for (const symbol of Object.getOwnPropertySymbols(first)) { copiedRecord[symbol] = first[symbol]; }
            Object.freeze(copiedRecord);
            const box = makeBox();
            const copiedEnum = Object.create(null);
            for (const symbol of Object.getOwnPropertySymbols(box)) { copiedEnum[symbol] = box[symbol]; }
            Object.freeze(copiedEnum);
            console.log(Object.getPrototypeOf(first) === null);
            console.log(Object.isFrozen(first));
            console.log(descriptorsAreFixed);
            console.log(Object.isFrozen(nested) && Object.isFrozen(nested[Object.getOwnPropertySymbols(nested)[1]]));
            console.log(category(() => readFirst(second)));
            console.log(category(() => readFirst(ordinary)));
            console.log(category(() => readFirst(frozen)));
            console.log(category(() => readFirst(nullPrototype)));
            console.log(category(() => readFirst(makeBox())));
            console.log(category(() => readFirst(makeResult())));
            console.log(category(() => readFirst(__FLOW_FACTORY__(first))));
            console.log(category(() => readFirst(copiedRecord)));
            console.log(category(() => guarded(second)));
            console.log(category(() => readBox(first)));
            console.log(category(() => readBox(copiedEnum)));
            console.log(category(() => readResult(first)));
            try { first[symbols[1]] = 0; } catch (error) {}
            try { first.extra = 1; } catch (error) {}
            try { delete first[symbols[1]]; } catch (error) {}
            console.log(readFirst(first));
            """).Replace("__FLOW_FACTORY__", flowFactory.Groups["name"].Value, StringComparison.Ordinal);

        ProcessResult firstRun = await RunNodeAsync(script);
        ProcessResult secondRun = await RunNodeAsync(script);
        string invariant = "Copeland JavaScript backend invariant failure.\n";
        Assert.Equal("true\ntrue\ntrue\ntrue\n" + string.Concat(Enumerable.Repeat(invariant, 12)) + "42\n", firstRun.StdOut);
        Assert.Equal(string.Empty, firstRun.StdErr);
        Assert.Equal(firstRun, secondRun);
    }

    [Fact]
    public async Task Node_Proves_Record_Order_ExactlyOnce_With_And_Selected_Branches()
    {
        JavaScriptCompilation emitted = Emit("""
            record Point { x: number; y: number; }
            function first(): number { return 40; }
            function second(): number { return 2; }
            function source(): Point { return { x: 1, y: 1 }; }
            function receiver(): Point { return { x: 42, y: 0 }; }
            function selected(): Point { return { x: 42, y: 0 }; }
            function unselected(): Point { return { x: 0, y: 0 }; }
            function construct(): Point { return { y: second(), x: first() }; }
            function update(): Point { return source() with { y: second(), x: first() }; }
            function read(): number { return receiver().x; }
            function choose(): Point { return if true { selected() } else { unselected() }; }
            function main(): number {
              let point: Point = construct();
              point = point with { y: 2, x: 40 };
              return point.x + point.y;
            }
            """);

        string script = emitted.SourceText + """
            const trace = [];
            function wrap(original, name) {
              return (...args) => { trace.push(name); return original(...args); };
            }
            first = wrap(first, "first");
            second = wrap(second, "second");
            source = wrap(source, "source");
            receiver = wrap(receiver, "receiver");
            selected = wrap(selected, "selected");
            unselected = wrap(unselected, "unselected");
            const original = source();
            trace.length = 0;
            const changed = update();
            console.log(trace.join(","));
            trace.length = 0;
            console.log(read());
            console.log(trace.join(","));
            trace.length = 0;
            const choice = choose();
            console.log(choice[Object.getOwnPropertySymbols(choice)[1]]);
            console.log(trace.join(","));
            console.log(original !== changed);
            console.log(main());
            """;

        ProcessResult firstRun = await RunNodeAsync(script);
        ProcessResult secondRun = await RunNodeAsync(script);
        Assert.Equal("source,second,first\n42\nreceiver\n42\nselected\ntrue\n42\n", firstRun.StdOut);
        Assert.Equal(string.Empty, firstRun.StdErr);
        Assert.Equal(firstRun, secondRun);
    }

    [Fact]
    public async Task Node_Proves_Propagation_Unwrap_And_Selected_Handler_Operands_Run_Exactly_Once()
    {
        JavaScriptCompilation emitted = Emit("""
            function good(): number ! string { return ok(4); }
            function bad(): number ! string { return err("bad"); }
            function recover(): number { return 5; }
            function success(): number {
              return try { good()? } except (error) { recover() };
            }
            function handled(): number {
              return try { bad()? } except (error) { recover() };
            }
            function unwrap(): number { return good()!; }
            """);

        string script = emitted.SourceText + """
            let goodCalls = 0;
            let badCalls = 0;
            let recoverCalls = 0;
            const originalGood = good;
            const originalBad = bad;
            const originalRecover = recover;
            good = () => { goodCalls += 1; return originalGood(); };
            bad = () => { badCalls += 1; return originalBad(); };
            recover = () => { recoverCalls += 1; return originalRecover(); };
            console.log(success());
            console.log(handled());
            console.log(unwrap());
            console.log(`${goodCalls},${badCalls},${recoverCalls}`);
            """;

        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal("4\n5\n4\n2,1,1\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_Executes_Typed_Try_Except_And_Nested_Bubbling_Repeatedly()
    {
        JavaScriptCompilation emitted = Emit("""
            function good(): number ! string { return ok(4); }
            function bad(): number ! string { return err("bad"); }
            function badText(): string ! string { return err("bad"); }

            function success(): number {
              return try {
                const value: number = good()?;
                value + 1
              } except (error) {
                0
              };
            }

            function handled(): string {
              return try {
                badText()?
              } except (error) {
                error
              };
            }

            function nested(): number {
              return try {
                try {
                  bad()?
                } except (inner) {
                  bad()?
                }
              } except (outer) {
                7
              };
            }

            function toFunction(): number ! string {
              return try {
                good()?;
                bad()?
              } except (error) {
                bad()?
              };
            }

            function inspect(value: number ! string): string {
              return match value {
                ok(numberValue) => "ok",
                err(error) => error,
              };
            }
            """);

        string script = emitted.SourceText + "console.log(success());\nconsole.log(handled());\nconsole.log(nested());\nconsole.log(inspect(toFunction()));\n";
        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal("5\nbad\n7\nbad\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_Executes_Main_Returning_42_Repeatedly()
    {
        const string source = """
            function add(left: number, right: number): number {
              return left + right;
            }

            function main(): number {
              const answer: number = add(40, 2);
              return if true {
                answer
              } else {
                0
              };
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(emitted.Success);

        string executableScript = emitted.SourceText + "console.log(main());\n";
        ProcessResult first = await RunNodeAsync(executableScript);
        ProcessResult second = await RunNodeAsync(executableScript);

        Assert.Equal(0, first.ExitCode);
        Assert.Equal("42\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_Executes_Primitive_Equality_Edge_Cases_Repeatedly()
    {
        const string source = """
            function booleanEqual(): boolean { return true == true; }
            function booleanNotEqual(): boolean { return true != false; }
            function booleanFalse(): boolean { return false == true; }
            function numberEqual(): boolean { return 42 == 42; }
            function numberNotEqual(): boolean { return 42 != 41; }
            function nanEqual(): boolean {
              const nan: number = 0.0 / 0.0;
              return nan == nan;
            }
            function nanNotEqual(): boolean {
              const nan: number = 0.0 / 0.0;
              return nan != nan;
            }
            function signedZeroEqual(): boolean {
              const positiveZero: number = 0.0;
              const negativeZero: number = 0.0 * (0.0 - 1.0);
              return positiveZero == negativeZero;
            }
            function signedZeroNotEqual(): boolean {
              const positiveZero: number = 0.0;
              const negativeZero: number = 0.0 * (0.0 - 1.0);
              return positiveZero != negativeZero;
            }
            function stringEqual(): boolean { return "same" == "same"; }
            function stringNotEqual(): boolean { return "same" != "different"; }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(emitted.Success);

        string executableScript = emitted.SourceText + """
            console.log(booleanEqual());
            console.log(booleanNotEqual());
            console.log(booleanFalse());
            console.log(numberEqual());
            console.log(numberNotEqual());
            console.log(nanEqual());
            console.log(nanNotEqual());
            console.log(signedZeroEqual());
            console.log(signedZeroNotEqual());
            console.log(stringEqual());
            console.log(stringNotEqual());
            """;

        ProcessResult first = await RunNodeAsync(executableScript);
        ProcessResult second = await RunNodeAsync(executableScript);

        Assert.Equal(0, first.ExitCode);
        Assert.Equal("true\ntrue\nfalse\ntrue\ntrue\nfalse\ntrue\ntrue\nfalse\ntrue\ntrue\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_Executes_Payload_Enum_Match_Repeatedly()
    {
        const string source = """
            enum Inner {
              None,
              Number(value: number),
            }

            enum Outer {
              Empty,
              Pair(first: number, second: string),
              Nested(value: Inner),
            }

            function main(): string {
              const outer: Outer = Outer.Nested(Inner.Number(9));
              return match outer {
                Empty => "empty",
                Pair(first, second) => second,
                Nested(inner) => match inner {
                  None => "none",
                  Number(value) => "nested",
                },
              };
            }
            """;

        JavaScriptCompilation emitted = Emit(source);
        Assert.True(emitted.Success);

        string script = emitted.SourceText + "console.log(main());\n";
        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal("nested\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_Executes_Nominal_Union_Contextual_Construction_And_Match_Repeatedly()
    {
        const string source = """
            record Circle { radius: number; }
            record Rectangle { width: number; height: number; }
            type Shape = Circle | Rectangle;
            function area(): number {
              const circle: Circle = { radius: 4 };
              const shape: Shape = circle;
              return match shape {
                Circle(value) => value.radius * value.radius,
                Rectangle(value) => value.width * value.height,
              };
            }
            """;

        JavaScriptCompilation emitted = Emit(source);
        Assert.True(emitted.Success);

        string script = emitted.SourceText + "console.log(area());\n";
        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal("16\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Node_Executes_Result_Construction_Matching_Forwarding_And_Propagation_Repeatedly()
    {
        const string source = """
            enum Box {
              Value(outcome: number ! string),
            }

            function good(): number ! string { return ok(4); }
            function bad(): number ! string { return err("bad"); }
            function forward(value: number ! string): number ! string { return value; }

            function observe(value: number ! string): number {
              return match value {
                ok(value) => value,
                err(error) => 0,
              };
            }

            function propagatedGood(): number ! string {
              const value: number = good()?;
              return value + 1;
            }

            function propagatedBad(): number ! string {
              const value: number = bad()?;
              return value + 1;
            }

            function stored(): number ! string {
              const value: number ! string = good();
              const numberValue: number = value?;
              return numberValue + 2;
            }

            function boxed(): Box { return Box.Value(good()); }

            function inspectBox(value: Box): number {
              return match value {
                Value(outcome) => observe(outcome),
              };
            }

            function nested(): (number ! string) ! string { return ok(ok(7)); }

            function inspectNested(): number {
              return match nested() {
                ok(inner) => observe(inner),
                err(error) => 0,
              };
            }

            function saved(): void ! string { return; }

            function inspectSaved(): number {
              return match saved() {
                ok(value) => 1,
                err(error) => 0,
              };
            }
            """;

        JavaScriptCompilation emitted = Emit(source);
        string script = emitted.SourceText + """
            console.log(observe(good()));
            console.log(observe(bad()));
            console.log(observe(forward(bad())));
            console.log(observe(propagatedGood()));
            console.log(observe(propagatedBad()));
            console.log(observe(stored()));
            console.log(inspectBox(boxed()));
            console.log(inspectNested());
            console.log(inspectSaved());
            """;

        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal("4\n0\n0\n5\n0\n6\n4\n7\n1\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Result_Match_Panics_Deterministically_For_Malformed_Private_Values()
    {
        JavaScriptCompilation emitted = Emit("""
            function good(): number ! string { return ok(1); }
            function other(): string ! string { return ok("other"); }
            function inspect(value: number ! string): number {
              return match value {
                ok(payload) => payload,
                err(error) => 0,
              };
            }
            """);

        string script = emitted.SourceText + """
            const valid = good();
            const malformedTag = Object.freeze(Object.assign(Object.create(null), {
              $type: valid.$type, $tag: "unknown", $payload: Object.freeze([1]),
            }));
            const malformedPayload = Object.freeze(Object.assign(Object.create(null), {
              $type: valid.$type, $tag: "ok", $payload: Object.freeze(["wrong"]),
            }));
            for (const value of [other(), malformedTag, malformedPayload]) {
              try { inspect(value); } catch (error) { console.log(error.message); }
            }
            """;

        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal("Copeland JavaScript backend invariant failure.\nCopeland JavaScript backend invariant failure.\nCopeland JavaScript backend invariant failure.\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Match_Scrutinee_Is_Emitted_Once_And_Invalid_Tag_Panics_Deterministically()
    {
        const string source = """
            enum Choice {
              A,
              B(value: number),
            }

            enum Other {
              A,
            }

            function make(): Choice {
              return Choice.A;
            }

            function inspect(choice: Choice): number {
              return match choice {
                A => 1,
                B(value) => value,
              };
            }

            function other(): Other {
              return Other.A;
            }

            function main(): number {
              return match make() {
                A => 1,
                B(value) => value,
              };
            }
            """;

        JavaScriptCompilation emitted = Emit(source);
        Assert.True(emitted.Success);
        Assert.Single(Regex.Matches(emitted.SourceText!, @"const __cope_m3_match_\d+ = make\(\);").Cast<Match>());
        Assert.Matches(@"default:\s*return __cope_m3_panic_", emitted.SourceText);

        string script = emitted.SourceText + """
            console.log(main());
            try {
              inspect(other());
            } catch (error) {
              console.log(error.message);
            }
            const valid = make();
            const invalid = Object.freeze(Object.assign(Object.create(null), {
              $type: valid.$type,
              $tag: "Unknown",
              $payload: Object.freeze([]),
            }));
            try {
              inspect(invalid);
            } catch (error) {
              console.log(error.message);
            }
            const malformed = Object.freeze(Object.assign(Object.create(null), {
              $type: valid.$type,
              $tag: "B",
              $payload: Object.freeze([]),
            }));
            try {
              inspect(malformed);
            } catch (error) {
              console.log(error.message);
            }
            """;
        ProcessResult first = await RunNodeAsync(script);
        ProcessResult second = await RunNodeAsync(script);

        Assert.Equal("1\nCopeland JavaScript backend invariant failure.\nCopeland JavaScript backend invariant failure.\nCopeland JavaScript backend invariant failure.\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Recursive_payload_enums_run_in_both_profiles_without_deep_validation()
    {
        const string source = """
            enum List {
              End,
              Cons(head: int, tail: List),
            }

            enum Tree {
              Leaf(value: int),
              Node(left: Tree, right: Tree),
            }

            enum Even { Zero, NextOdd(odd: Odd), }
            enum Odd { NextEven(even: Even), }

            function total(list: List): int {
              let sum: int = 0;
              let cursor: List = list;
              let running: boolean = true;
              while (running) {
                const next: List = match cursor {
                  End => cursor,
                  Cons(head, tail) => tail,
                };
                sum = sum + match cursor { End => 0, Cons(head, tail) => head, };
                running = match cursor { End => false, Cons(head, tail) => true, };
                cursor = next;
              }
              return sum;
            }

            function build(depth: int, seed: int): Tree {
              if (depth == 0) {
                return Tree.Leaf(seed);
              }
              return Tree.Node(build(depth - 1, seed * 2), build(depth - 1, seed * 2 + 1));
            }

            function sumTree(tree: Tree): int {
              return match tree {
                Leaf(value) => value,
                Node(left, right) => sumTree(left) + sumTree(right),
              };
            }

            function parity(value: Even): int {
              return match value {
                Zero => 0,
                NextOdd(odd) => match odd { NextEven(even) => 2 + parity(even), },
              };
            }

            function main(): int {
              let list: List = List.End;
              for (let index: int = 0; index < 200000; index = index + 1) {
                list = List.Cons(index % 7, list);
              }
              let even: Even = Even.Zero;
              for (let index: int = 0; index < 50; index = index + 1) {
                even = Even.NextOdd(Odd.NextEven(even));
              }
              return total(list) + sumTree(build(10, 1)) + parity(even);
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation production = JavaScriptBackend.Emit(
            compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        Assert.True(diagnostic.Success, string.Join(Environment.NewLine, diagnostic.Diagnostics));
        Assert.True(production.Success, string.Join(Environment.NewLine, production.Diagnostics));

        // A recursive payload is checked by brand, so no validator calls itself on a child value.
        foreach (string text in new[] { diagnostic.SourceText!, production.SourceText! })
        {
            foreach (Match validator in Regex.Matches(text, @"function (__cope_m3_validate_\d+)\(value\) \{(?:(?!\nfunction ).)*", RegexOptions.Singleline).Cast<Match>())
            {
                string name = validator.Groups[1].Value;
                Assert.DoesNotContain(name + "(value.", validator.Value, StringComparison.Ordinal);
            }
            Assert.DoesNotMatch(@"\(\(\) => \{ const __cope_m3_match", text);
        }

        // sum of index % 7 below 200000 is 599994; leaves 1024..2047 sum to 1572352; parity is 100.
        ProcessResult diagnosticResult = await RunNodeAsync(diagnostic.SourceText + "\nconsole.log(main());\n");
        ProcessResult productionResult = await RunNodeAsync(production.SourceText + "\nconsole.log(main());\n");
        Assert.Equal("2172446\n", diagnosticResult.StdOut);
        Assert.Equal(string.Empty, diagnosticResult.StdErr);
        Assert.Equal(diagnosticResult, productionResult);
    }

    [Fact]
    public async Task Production_callables_are_direct_functions_with_snapshot_captures()
    {
        const string source = """
            type Operation = (value: int) => int;
            record Box { operation: Operation; }
            enum Choice { Value(operation: Operation), }

            function triple(value: int): int { return value * 3; }

            function makeAdder(base: int): Operation {
                return capture { base } (value: int) => base + value;
            }

            function apply(operation: Operation, value: int): int {
                return operation(value);
            }

            function main(): int {
                let base: int = 1;
                const adder: Operation = capture { base } (value: int) => base + value;
                base = 100;
                const box: Box = { operation: makeAdder(10) };
                const choice: Choice = Choice.Value(triple);
                const fromChoice: int = match choice { Value(operation) => operation(2), };
                return apply(adder, 1) * 10000 + box.operation(5) * 100 + fromChoice + apply(triple, 0);
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation production = JavaScriptBackend.Emit(
            compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(production.Success, string.Join(Environment.NewLine, production.Diagnostics));
        string apply = Regex.Match(production.SourceText!, @"function apply\(operation, value\) \{[^}]*\}").Value;
        Assert.Equal("function apply(operation, value) {\n    return (operation)(value);\n}", apply);

        // The capture snapshots base = 1; the later assignment of 100 is not observed.
        string script = """
            console.log(main());
            console.log(__cope_callable_instances.has(makeAdder(1)), typeof makeAdder(1));
            try { __cope_callable_invoke(makeAdder(1), "(named:int)->named:boolean", [1]); } catch (error) { console.log(error.message); }
            """;
        ProcessResult productionResult = await RunNodeAsync(production.SourceText + "\n" + script);
        Assert.Equal("21506\ntrue function\nCOPE-PANIC-CALLABLE: invalid callable\n", productionResult.StdOut);
        Assert.Equal(string.Empty, productionResult.StdErr);
        ProcessResult diagnosticResult = await RunNodeAsync(diagnostic.SourceText + "\nconsole.log(main());\n");
        Assert.Equal("21506\n", diagnosticResult.StdOut);
    }

    [Fact]
    public void Option_null_niche_is_an_allow_list_of_types_that_are_never_null()
    {
        var shape = new MirEnum("Shape", [new MirEnumCase("Dot", [])]);
        var innerOption = OptionOf("Option_int", new MirNamedType("int"));
        var enums = new Dictionary<string, MirEnum>
        {
            ["Shape"] = shape,
            ["Option_int"] = innerOption,
        };
        MirEnum? Lookup(string name) => enums.GetValueOrDefault(name);

        MirType[] allowed =
        [
            new MirNamedType("int"),
            new MirNamedType("float"),
            new MirNamedType("boolean"),
            new MirNamedType("string"),
            new MirNamedType("long"),
            new MirNamedType("Shape"),
            new MirRecordType(new MirRecordTypeId("Item"), "Item"),
            new MirArrayType(new MirNamedType("int")),
            new MirMapType(new MirNamedType("string"), new MirNamedType("int"), IsMutable: false),
            new MirSetType(new MirNamedType("int"), IsMutable: false),
            new MirResultType(new MirNamedType("int"), new MirNamedType("string")),
            new MirCallableType([], new MirNamedType("int")),
        ];
        MirType[] excluded =
        [
            new MirNamedType("void"),
            new MirNamedType("Option_int"),
            // External and host types might be null on the JS side, so they keep the tag.
            new MirNamedType("ReactNode"),
            new MirNamedType("Document"),
            new MirAsyncType(new MirNamedType("int")),
        ];

        foreach (MirType payload in allowed)
        {
            Assert.True(JavaScriptBackend.IsNicheOptionDefinition(OptionOf("Option_x", payload), Lookup), payload.Name);
        }
        foreach (MirType payload in excluded)
        {
            Assert.False(JavaScriptBackend.IsNicheOptionDefinition(OptionOf("Option_x", payload), Lookup), payload.Name);
        }
    }

    private static MirEnum OptionOf(string name, MirType payload)
        => new(name, [new MirEnumCase("None", []), new MirEnumCase("Some", [new MirEnumPayloadField("value", payload)])])
        {
            IsOption = true,
        };

    [Fact]
    public async Task Production_options_use_null_and_the_bare_value_except_when_nested()
    {
        const string source = """
            record Item { id: int; label: string; }
            enum Shape { Dot, Circle(radius: int), }

            function find(items: Item[], id: int): Option<Item> {
              for (const item of items) {
                if (item.id == id) { return Some(item); }
              }
              return None;
            }

            function maybeInt(value: int): Option<int> {
              if (value % 2 == 0) { return Some(value); }
              return None;
            }

            function nested(value: int): Option<Option<int>> {
              if (value == 0) { return None; }
              if (value == 1) { return Some(None); }
              return Some(Some(value));
            }

            function depth(value: Option<Option<int>>): int {
              return match value { None => 0, Some(inner) => match inner { None => 1, Some(v) => 10 + v, }, };
            }

            function shape(value: Option<Shape>): int {
              return match value { None => -1, Some(s) => match s { Dot => 0, Circle(r) => r, }, };
            }

            function run(size: int, seed: int): int {
              const items: Item[] = [{ id: 1, label: "a" }, { id: 2, label: "bb" }];
              const found: Option<Item> = find(items, size % 3);
              const label: string = found?.label ?? "none";
              const flag: boolean = false;
              const asBool: Option<boolean> = Some(flag);
              let total: int = label.length + (maybeInt(size) ?? 100) + depth(nested(size % 3)) + shape(Some(Shape.Circle(7))) + shape(None);
              total = total + match asBool { None => 1000, Some(b) => 2000, };
              return total + seed;
            }

            function main(): string {
              return `${run(0, 0)} ${run(1, 0)} ${run(2, 0)} ${run(3, 0)} ${run(4, 0)} ${run(5, 0)}`;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation production = JavaScriptBackend.Emit(
            compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(production.Success, string.Join(Environment.NewLine, production.Diagnostics));

        // Option<Item>, Option<int>, Option<boolean> and Option<Shape> need no wrapper; the outer
        // Option of Option<Option<int>> keeps its tag so Some(None) stays distinct from None.
        string script = """
            console.log(main());
            console.log(find([], 1), maybeInt(4), maybeInt(3), JSON.stringify(nested(1).$tag), nested(1).$p0, nested(0).$tag);
            """;
        ProcessResult productionResult = await RunNodeAsync(production.SourceText + "\n" + script);
        Assert.Equal("2010 2108 2022 2110 2012 2120\nnull 4 null \"Some\" null None\n", productionResult.StdOut);
        Assert.Equal(string.Empty, productionResult.StdErr);
        ProcessResult diagnosticResult = await RunNodeAsync(diagnostic.SourceText + "\nconsole.log(main());\n");
        Assert.Equal("2010 2108 2022 2110 2012 2120\n", diagnosticResult.StdOut);
    }

    [Fact]
    public async Task Records_recursive_through_option_and_arrays_run_with_linear_validation()
    {
        const string source = """
            record TreeNode { left: Option<TreeNode>; right: Option<TreeNode>; }
            record Folder { name: string; children: Folder[]; }

            function bottomUp(depth: int): TreeNode {
              if (depth == 0) { return { left: None, right: None }; }
              return { left: Some(bottomUp(depth - 1)), right: Some(bottomUp(depth - 1)) };
            }

            function check(node: TreeNode): int {
              return match node.left {
                None => 1,
                Some(left) => match node.right { None => 1, Some(right) => 1 + check(left) + check(right), },
              };
            }

            function count(folder: Folder): int {
              let total: int = 1;
              for (const child of folder.children) { total = total + count(child); }
              return total;
            }

            function run(size: int, seed: int): int {
              const leaf: Folder = { name: "leaf", children: [] };
              const root: Folder = { name: "root", children: [leaf, { name: "mid", children: [leaf, leaf] }] };
              return check(bottomUp(size)) * 100 + count(root) + seed;
            }

            function main(): string {
              return `${run(0, 0)} ${run(3, 0)} ${run(14, 0)}`;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        foreach (JavaScriptEmissionProfile profile in new[] { JavaScriptEmissionProfile.Diagnostic, JavaScriptEmissionProfile.Production })
        {
            JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!, new JavaScriptEmissionOptions { Profile = profile });
            Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
            // 2^(n+1) - 1 tree nodes times 100, plus the 5 folders.
            ProcessResult result = await RunNodeAsync(emitted.SourceText + "\nconsole.log(main());\n");
            Assert.Equal("105 1505 3276705\n", result.StdOut);
            Assert.Equal(string.Empty, result.StdErr);
        }
    }

    [Fact]
    public async Task Match_in_expression_position_keeps_order_laziness_and_loop_reevaluation()
    {
        const string source = """
            enum Choice {
              Off,
              On(value: int),
            }

            function note(log: MutableArray<int>, mark: int, choice: Choice): Choice {
              log[0] = log[0] * 10 + mark;
              return choice;
            }

            function weight(log: MutableArray<int>, mark: int): int {
              log[0] = log[0] * 10 + mark;
              return mark;
            }

            function main(): int {
              const log: MutableArray<int> = MutableArray<int>(1);
              const ordered: int = weight(log, 1) + match note(log, 2, Choice.On(5)) { Off => 0, On(value) => value, };
              const skipped: boolean = false && match note(log, 9, Choice.Off) { Off => true, On(value) => false, };
              let remaining: Choice = Choice.On(3);
              let loops: int = 0;
              while (match remaining { Off => false, On(value) => value > 0, }) {
                remaining = match remaining { Off => Choice.Off, On(value) => Choice.On(value - 1), };
                loops = loops + 1;
              }
              let flag: int = 0;
              if (!skipped) {
                flag = 1;
              }
              return log[0] * 1000 + ordered * 100 + loops * 10 + flag;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        foreach (JavaScriptEmissionProfile profile in new[] { JavaScriptEmissionProfile.Diagnostic, JavaScriptEmissionProfile.Production })
        {
            JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!, new JavaScriptEmissionOptions { Profile = profile });
            Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
            Assert.DoesNotMatch(@"\(\(\) => \{ const __cope_m3_match", emitted.SourceText!);
            ProcessResult result = await RunNodeAsync(emitted.SourceText + "\nconsole.log(main());\n");
            // log 12: weight before note and the skipped note never runs; ordered 6; three loops; flag 1.
            Assert.Equal("12631\n", result.StdOut);
            Assert.Equal(string.Empty, result.StdErr);
        }
    }

    [Fact]
    public async Task Node_executes_pure_classes_with_private_provenance_and_no_javascript_class_runtime()
    {
        const string source = """
            class Person {
                public name: string;
                private normalizedName: string;
                public age: number;
                constructor(name: string, age: number): Person {
                    return { name, normalizedName: Person.normalize(name), age };
                }
                private normalize(name: string): string { return name; }
                birthday(person: Person): Person { return person with { age: person.age + 1 }; }
            }
            function main(): number {
                const operation: (person: Person) => Person = Person.birthday;
                return operation(Person("Ada", 41)).age;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation symbolic = JavaScriptBackend.Emit(
            compilation.MirCompilation.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Symbolic });
        Assert.DoesNotContain("class ", diagnostic.SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("new Person", diagnostic.SourceText, StringComparison.Ordinal);
        Assert.Contains("new WeakSet()", diagnostic.SourceText, StringComparison.Ordinal);
        string suffix = """
            console.log(main());
            try { Person__birthday(Object.freeze(Object.create(null))); }
            catch (error) { console.log(error.message); }
            """;
        ProcessResult first = await RunNodeAsync(diagnostic.SourceText + suffix);
        ProcessResult second = await RunNodeAsync(symbolic.SourceText + suffix);

        Assert.Equal("42\nCopeland JavaScript backend invariant failure.\n", first.StdOut);
        Assert.Equal(string.Empty, first.StdErr);
        Assert.Equal(first.StdOut, second.StdOut);
        Assert.Equal(string.Empty, second.StdErr);
    }

    [Fact]
    public async Task Node_resumes_a_delayed_tson_transport_response_once()
    {
        JavaScriptCompilation emitted = Emit("""
            const $schema: string = "copeland://transport/test";
            record Request { value: number; }
            record Response { value: number; label: string; }
            record RemoteError { message: string; }
            function makeRequest(value: number): Request { return { value }; }
            function makeResponse(): Response { return { value: 42, label: "ok" }; }
            function readResponse(response: Response): number { return response.value; }
            async function load(value: number): Response ! RemoteError {
                const request: Request = makeRequest(value);
                const pending: Async<Response ! RemoteError> = tsonCall<Response, RemoteError>("double", request);
                return await pending;
            }
            """);

        Match tsonRuntime = Regex.Match(emitted.SourceText!, @"const (?<name>__cope_[A-Za-z0-9_]+) = \(\(\) => \{\r?\n\s+function makeWriter");
        Assert.True(tsonRuntime.Success);
        string script = emitted.SourceText + """
            let request = "";
            __cope_tson_transport.setDispatch(value => { request = value; });
            const pending = load(21);
            console.log(pending.completed);
            const payload = __TSON_RUNTIME__["tson1"](makeResponse()).$payload[0];
            console.log(readResponse(__TSON_RUNTIME__["tson1"].decode(payload)));
            console.log(__cope_tson_transport.receive(__cope_tson_transport.envelope("1", "ok", "", payload)));
            console.log(__cope_tson_transport.receive(__cope_tson_transport.envelope("1", "ok", "", payload)));
            console.log(pending.completed);
            console.log(readResponse(pending.value.$payload[0]));
            console.log(request.includes("copeland://interop/transport/v1"));
            """.Replace("__TSON_RUNTIME__", tsonRuntime.Groups["name"].Value, StringComparison.Ordinal);
        ProcessResult result = await RunNodeAsync(script);

        Assert.Equal("false\n42\ntrue\nfalse\ntrue\n42\ntrue\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Production_profile_uses_trusted_stable_values_and_retains_boundary_rejection()
    {
        const string source = """
            record Point { count: int; enabled: boolean; }
            record OtherPoint { count: int; enabled: boolean; }
            enum Event { Tick, Add(value: int), }
            enum OtherEvent { Tick, }
            function boundary(value: Point): int { return value.count; }
            function main(): int {
                let point: Point = { count: 1, enabled: true };
                point = point with { count: point.count + 1 };
                const event: Event = Event.Add(point.count);
                return match event {
                    Tick => 0,
                    Add(value) => value,
                };
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics.Select(diagnostic => diagnostic.Message)));
        JavaScriptCompilation validated = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation production = JavaScriptBackend.Emit(
            compilation.MirCompilation.Program!,
            new JavaScriptEmissionOptions
            {
                Profile = JavaScriptEmissionProfile.Production,
                BoundaryFunctionNames = new HashSet<string>(["boundary"], StringComparer.Ordinal),
            });

        Assert.True(validated.Success, string.Join(Environment.NewLine, validated.Diagnostics));
        Assert.True(production.Success, string.Join(Environment.NewLine, production.Diagnostics));
        Assert.Contains("return { count: field0, enabled: field1 };", production.SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("_carrier", production.SourceText, StringComparison.Ordinal);
        Assert.Contains("$p0", production.SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("new WeakSet()", production.SourceText, StringComparison.Ordinal);
        Assert.DoesNotContain("Object.defineProperties", production.SourceText, StringComparison.Ordinal);

        ProcessResult validatedResult = await RunNodeAsync(validated.SourceText + "console.log(main());\n");
        ProcessResult productionResult = await RunNodeAsync(production.SourceText + "console.log(main());\n");
        Assert.Equal("2\n", validatedResult.StdOut);
        Assert.Equal(validatedResult.StdOut, productionResult.StdOut);

        Match recordConstructor = Regex.Match(production.SourceText!, @"function (?<name>__cope_m3_record_make_r1_\d+)\(");
        Match recordValidator = Regex.Match(production.SourceText!, @"function (?<name>__cope_m3_record_require_r1_\d+)\(");
        Match enumValidator = Regex.Match(production.SourceText!, @"function (?<name>__cope_m3_validate_\d+)\(");
        Assert.True(recordConstructor.Success);
        Assert.True(recordValidator.Success);
        Assert.True(enumValidator.Success);

        string adversarialScript = production.SourceText + $$"""
            const trusted = {{recordConstructor.Groups["name"].Value}}(1, true);
            trusted.count = "forged";
            try { {{recordValidator.Groups["name"].Value}}(trusted); console.log("record-accepted"); }
            catch (error) { console.log("record-rejected"); }
            try { {{recordValidator.Groups["name"].Value}}({ count: 1, enabled: true }); console.log("plain-record-accepted"); }
            catch (error) { console.log("plain-record-rejected"); }
            try { {{recordValidator.Groups["name"].Value}}({ count: 1 }); console.log("missing-field-accepted"); }
            catch (error) { console.log("missing-field-rejected"); }
            try { {{recordValidator.Groups["name"].Value}}({ count: 1, enabled: true, extra: 0 }); console.log("extra-field-accepted"); }
            catch (error) { console.log("extra-field-rejected"); }
            try { {{enumValidator.Groups["name"].Value}}({ $type: Symbol("forged"), $tag: "Tick" }); console.log("enum-accepted"); }
            catch (error) { console.log("enum-rejected"); }
            """;
        ProcessResult adversarialResult = await RunNodeAsync(adversarialScript);
        // Production records carry no brand: validation is structural (exact own fields and their
        // types), so an object of the right shape is a record. The diagnostic profile stays nominal.
        Assert.Equal("record-rejected\nplain-record-accepted\nmissing-field-rejected\nextra-field-rejected\nenum-rejected\n", adversarialResult.StdOut);
        Assert.Equal(string.Empty, adversarialResult.StdErr);
    }

    [Fact]
    public async Task Production_profile_constructs_payload_enums_in_table_constants()
    {
        const string source = """
            enum ReadingState { Missing, Present(value: number), }
            record table Readings { state: ReadingState = [ReadingState.Present(3)]; }
            function main(): number {
                const row: Readings.Row = Readings[0]!;
                const value: number = match row.state {
                    Missing => 0,
                    Present(value) => value,
                };
                const bounds: number = match Readings.state[9] {
                    ok(state) => 0,
                    err(error) => match error {
                        InvalidIndex(index) => 100,
                        OutOfBounds(index, rowCount) => rowCount,
                    },
                };
                return value + bounds;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation production = JavaScriptBackend.Emit(
            compilation.MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });

        Assert.True(production.Success, string.Join(Environment.NewLine, production.Diagnostics));
        ProcessResult result = await RunNodeAsync(production.SourceText + "console.log(main());\n");

        Assert.Equal("4\n", result.StdOut);
        Assert.Equal(string.Empty, result.StdErr);
    }

    [Fact]
    public async Task Production_tables_use_one_trusted_scaffold_and_preserve_bounds_parity_and_nominality()
    {
        const string source = """
            record Cell { value: int; }
            enum State { Ready, Value(value: int), }
            record table First {
                amount: int = [1, 2];
                cell: Cell = [{ value: 3 }, { value: 4 }];
                state: State = [State.Ready, State.Value(5)];
                result: int ! string = [ok(6), err("bad")];
            }
            record table Second { amount: int = [1, 2]; }
            function read(index: number): int ! TableBoundsError { return First.amount[index]; }
            function row(index: number): First.Row ! TableBoundsError { return First[index]; }
            function other(): Second.Row { return Second[0]!; }
            function readFirst(value: First.Row): int { return value.amount; }
            function payload(): int {
                const value: First.Row = First[1]!;
                const state: int = match value.state { Ready => 0, Value(payload) => payload, };
                const result: int = match value.result { ok(payload) => payload, err(error) => 7, };
                return value.cell.value + state + result;
            }
            """;

        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation diagnostic = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        JavaScriptCompilation production = JavaScriptBackend.Emit(
            compilation.MirCompilation.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });
        JavaScriptCompilation repeated = JavaScriptBackend.Emit(
            compilation.MirCompilation.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production });

        Assert.True(diagnostic.Success, string.Join(Environment.NewLine, diagnostic.Diagnostics));
        Assert.True(production.Success, string.Join(Environment.NewLine, production.Diagnostics));
        Assert.Equal(production.SourceText, repeated.SourceText);
        Assert.Single(Regex.Matches(production.SourceText!, @"function __cope_table_trusted_column\("));
        Assert.Equal(5, Regex.Matches(production.SourceText!, @"= __cope_table_trusted_column\(").Count);
        Assert.DoesNotContain("__cope_table_trusted_column", JavaScriptBackend.Emit(
            CopelandCompiler.CompileToMir("function main(): int { return 0; }").MirCompilation!.Program!,
            new JavaScriptEmissionOptions { Profile = JavaScriptEmissionProfile.Production }).SourceText, StringComparison.Ordinal);

        const string suffix = """
            for (const index of [-0, NaN, Infinity, -Infinity, 0.5, -1, 2, 9007199254740991]) {
                const value = read(index);
                console.log(value.$tag === "ok" ? Object.is(value.$payload[0], -0) : value.$payload[0].$tag);
            }
            console.log(payload());
            try { readFirst(other()); console.log("counterfeit-accepted"); }
            catch (error) { console.log("counterfeit-rejected"); }
            """;
        ProcessResult diagnosticResult = await RunNodeAsync(diagnostic.SourceText + suffix);
        ProcessResult productionResult = await RunNodeAsync(production.SourceText + suffix);

        Assert.Equal(diagnosticResult, productionResult);
        Assert.Equal(
            "false\nInvalidIndex\nInvalidIndex\nInvalidIndex\nInvalidIndex\nOutOfBounds\nOutOfBounds\nOutOfBounds\n16\ncounterfeit-rejected\n",
            productionResult.StdOut);
        Assert.Equal(string.Empty, productionResult.StdErr);
    }

    private static JavaScriptCompilation Emit(string source)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir(source);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        JavaScriptCompilation emitted = JavaScriptBackend.Emit(compilation.MirCompilation!.Program!);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        return emitted;
    }

    private static async Task<ProcessResult> RunNodeAsync(string script)
    {
        string directory = Path.Combine(Path.GetTempPath(), "copeland-javascript-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string scriptPath = Path.Combine(directory, "program.js");
        try
        {
            await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            var startInfo = new ProcessStartInfo
            {
                FileName = "node",
                WorkingDirectory = directory,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            startInfo.ArgumentList.Add(scriptPath);

            using Process process = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Failed to start Node.js for JavaScript backend execution.");
            process.StandardInput.Close();
            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                KillProcessTree(process);
                await process.WaitForExitAsync();
                throw new TimeoutException(BuildFailureMessage("Node.js timed out", process.ExitCode, await stdoutTask, await stderrTask));
            }

            string stdout = await stdoutTask;
            string stderr = await stderrTask;
            if (process.ExitCode != 0)
            {
                throw new Xunit.Sdk.XunitException(BuildFailureMessage("Node.js failed", process.ExitCode, stdout, stderr));
            }

            return new ProcessResult(process.ExitCode, stdout, stderr);
        }
        finally
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, recursive: true);
                }
            }
            catch (IOException)
            {
                // Temporary test artifacts are cleaned up best-effort.
            }
            catch (UnauthorizedAccessException)
            {
                // Temporary test artifacts are cleaned up best-effort.
            }
        }
    }

    private static string BuildFailureMessage(string heading, int exitCode, string stdout, string stderr)
    {
        var message = new StringBuilder();
        message.AppendLine(heading);
        message.AppendLine($"Exit code: {exitCode}");
        message.AppendLine("stdout:");
        message.AppendLine(stdout);
        message.AppendLine("stderr:");
        message.AppendLine(stderr);
        return message.ToString();
    }

    private static void KillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // The process exited between HasExited and Kill.
        }
    }

    private sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);
}
