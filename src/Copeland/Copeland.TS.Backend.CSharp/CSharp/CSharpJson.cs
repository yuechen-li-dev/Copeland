using System.Globalization;
using Copeland.TS.Mir;

namespace Copeland.TS.Backend.CSharp;

// JSON encode and decode (CTS-JSON-M0a). The structure mirrors the JavaScript backend: one root
// method per call-site type, one generated reader or writer per reachable type, and a private
// failure exception that collects path segments while it unwinds. Decoding walks a JsonDocument,
// the same tree shape JSON.parse gives JavaScript, so both backends make the same decisions in the
// same order. Encoding writes text that is byte-identical to JSON.stringify.
public static partial class CSharpBackend
{
    private static readonly AsyncLocal<JsonRootSet?> CurrentJsonRoots = new();

    private sealed class JsonRootSet
    {
        private readonly Dictionary<MirType, int> encodeIndexes = [];
        private readonly Dictionary<MirType, int> decodeIndexes = [];

        public List<MirType> EncodeRoots { get; } = [];
        public List<MirType> DecodeRoots { get; } = [];

        public int UseEncode(MirType type) => Use(type, EncodeRoots, encodeIndexes);

        public int UseDecode(MirType type) => Use(type, DecodeRoots, decodeIndexes);

        private static int Use(MirType type, List<MirType> roots, Dictionary<MirType, int> indexes)
        {
            if (!indexes.TryGetValue(type, out int index))
            {
                index = roots.Count;
                roots.Add(type);
                indexes.Add(type, index);
            }
            return index;
        }
    }

    private static string EmitJsonCall(MirCallExpression call, IReadOnlyList<string> arguments)
    {
        JsonRootSet roots = CurrentJsonRoots.Value
            ?? throw new InvalidOperationException("JSON calls require an active C# program emission.");
        MirType root = MirJson.RootType(call);
        string index;
        switch (call.NativeOperation)
        {
            case MirNativeOperation.JsonEncode:
                index = roots.UseEncode(root).ToString(CultureInfo.InvariantCulture);
                return $"{ModuleClassName}.__cope_json_encode_{index}({arguments[0]})";
            case MirNativeOperation.JsonDecode:
                index = roots.UseDecode(root).ToString(CultureInfo.InvariantCulture);
                return $"{ModuleClassName}.__cope_json_decode_{index}({arguments[0]}, false)";
            default:
                index = roots.UseDecode(root).ToString(CultureInfo.InvariantCulture);
                return $"{ModuleClassName}.__cope_json_decode_{index}({arguments[0]}, true)";
        }
    }

    private static void EmitJsonRuntime(CSharpTextWriter writer, MirProgram program, IReadOnlyDictionary<MirRecordTypeId, MirRecordDefinition> recordsById)
    {
        JsonRootSet? roots = CurrentJsonRoots.Value;
        if (roots is null || roots.EncodeRoots.Count == 0 && roots.DecodeRoots.Count == 0)
        {
            return;
        }
        new CSharpJsonGenerator(program, recordsById, roots).Emit(writer);
    }

    private sealed partial class CSharpJsonGenerator
    {
        private const string Json = "global::System.Text.Json";
        private const string Text = "global::System.Text.StringBuilder";

        private readonly MirProgram program;
        private readonly IReadOnlyDictionary<MirRecordTypeId, MirRecordDefinition> recordsById;
        private readonly JsonRootSet roots;
        private readonly IReadOnlyList<MirType> writerTypes;
        private readonly IReadOnlyList<MirType> readerTypes;
        private readonly Dictionary<MirType, int> writerIndexes = [];
        private readonly Dictionary<MirType, int> readerIndexes = [];
        private readonly Dictionary<MirType, bool> canFail = [];
        private int knownKeySets;

        public CSharpJsonGenerator(MirProgram program, IReadOnlyDictionary<MirRecordTypeId, MirRecordDefinition> recordsById, JsonRootSet roots)
        {
            this.program = program;
            this.recordsById = recordsById;
            this.roots = roots;
            writerTypes = MirJson.Reachable(roots.EncodeRoots, id => recordsById[id], FindEnum);
            readerTypes = MirJson.Reachable(roots.DecodeRoots, id => recordsById[id], FindEnum);
            for (int index = 0; index < writerTypes.Count; index++)
            {
                writerIndexes.Add(writerTypes[index], index);
            }
            for (int index = 0; index < readerTypes.Count; index++)
            {
                readerIndexes.Add(readerTypes[index], index);
            }
        }

        public void Emit(CSharpTextWriter writer)
        {
            EmitSharedRuntime(writer);
            for (int index = 0; index < writerTypes.Count; index++)
            {
                EmitWriter(writer, writerTypes[index], index);
            }
            for (int index = 0; index < readerTypes.Count; index++)
            {
                EmitReader(writer, readerTypes[index], index);
            }
            for (int index = 0; index < roots.EncodeRoots.Count; index++)
            {
                EmitEncodeRoot(writer, roots.EncodeRoots[index], index);
            }
            for (int index = 0; index < roots.DecodeRoots.Count; index++)
            {
                EmitDecodeRoot(writer, roots.DecodeRoots[index], index);
            }
        }

        private MirEnum? FindEnum(string name) => program.Enums.FirstOrDefault(candidate => candidate.Name == name);

        private static string Literal(string value) => CSharpLiteralWriter.Write(value);

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

        private void EmitSharedRuntime(CSharpTextWriter writer)
        {
            writer.WriteLine($$"""
                private sealed class __CopeJsonFailure(string kind, string expected) : global::System.Exception(kind)
                {
                    internal string Kind { get; } = kind;
                    internal string Expected { get; } = expected;
                    internal global::System.Collections.Generic.List<string> Segments { get; } = new();
                }

                private static __CopeJsonFailure __cope_json_fail(string kind, string expected) => new(kind, expected);

                private static __CopeJsonFailure __cope_json_fail_at(string kind, string expected, string segment)
                {
                    var failure = new __CopeJsonFailure(kind, expected);
                    failure.Segments.Add(segment);
                    return failure;
                }

                private static __CopeJsonFailure __cope_json_at(__CopeJsonFailure failure, string segment)
                {
                    failure.Segments.Add(segment);
                    return failure;
                }

                private static string __cope_json_path(global::System.Collections.Generic.List<string> segments)
                {
                    var path = new {{Text}}("$");
                    for (int index = segments.Count - 1; index >= 0; index--) path.Append(segments[index]);
                    return path.ToString();
                }

                private static string __cope_json_key(string key)
                {
                    bool identifier = key.Length > 0 && (char.IsAsciiLetter(key[0]) || key[0] == '_' || key[0] == '$');
                    for (int index = 1; identifier && index < key.Length; index++)
                    {
                        char character = key[index];
                        identifier = char.IsAsciiLetterOrDigit(character) || character == '_' || character == '$';
                    }
                    if (identifier) return "." + key;
                    var segment = new {{Text}}("[");
                    __cope_json_quote(segment, key);
                    return segment.Append(']').ToString();
                }

                private static string __cope_json_index(int index)
                    => "[" + index.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + "]";

                private static bool __cope_json_is_array_index(string key)
                {
                    if (key.Length == 0 || key.Length > 10) return false;
                    if (key[0] == '0') return key.Length == 1;
                    foreach (char character in key)
                    {
                        if (character < '0' || character > '9') return false;
                    }
                    return ulong.Parse(key, global::System.Globalization.CultureInfo.InvariantCulture) <= 4294967294UL;
                }

                private static bool __cope_json_is_int_key(string key)
                {
                    if (key == "0") return true;
                    int start = key.StartsWith('-') ? 1 : 0;
                    if (key.Length == start || key.Length - start > 10 || key[start] < '1' || key[start] > '9') return false;
                    for (int index = start; index < key.Length; index++)
                    {
                        if (key[index] < '0' || key[index] > '9') return false;
                    }
                    long number = long.Parse(key, global::System.Globalization.CultureInfo.InvariantCulture);
                    return number >= -2147483648L && number <= 2147483647L;
                }

                // The positions of keys in ECMAScript property order, the order JavaScript gives an
                // object's keys: array-index keys ascending, then the others in their existing order.
                private static int[] __cope_json_property_positions(global::System.Collections.Generic.List<string> keys)
                {
                    var indexKeys = new global::System.Collections.Generic.List<int>();
                    var otherKeys = new global::System.Collections.Generic.List<int>();
                    for (int position = 0; position < keys.Count; position++)
                    {
                        if (__cope_json_is_array_index(keys[position])) indexKeys.Add(position);
                        else otherKeys.Add(position);
                    }
                    indexKeys.Sort((left, right) => uint.Parse(keys[left], global::System.Globalization.CultureInfo.InvariantCulture).CompareTo(uint.Parse(keys[right], global::System.Globalization.CultureInfo.InvariantCulture)));
                    indexKeys.AddRange(otherKeys);
                    return indexKeys.ToArray();
                }

                // A Map's entries in ECMAScript property order, the order JSON.stringify gives the
                // equivalent JavaScript object.
                private static global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, TValue>> __cope_json_property_order<TKey, TValue>(
                    global::System.Collections.Generic.IEnumerable<global::System.Collections.Generic.KeyValuePair<TKey, TValue>> map)
                    where TKey : notnull
                {
                    var keys = new global::System.Collections.Generic.List<string>();
                    var values = new global::System.Collections.Generic.List<TValue>();
                    foreach (var entry in map)
                    {
                        keys.Add(entry.Key is int number
                            ? number.ToString(global::System.Globalization.CultureInfo.InvariantCulture)
                            : (string)(object)entry.Key);
                        values.Add(entry.Value);
                    }
                    var ordered = new global::System.Collections.Generic.List<global::System.Collections.Generic.KeyValuePair<string, TValue>>(keys.Count);
                    foreach (int position in __cope_json_property_positions(keys)) ordered.Add(new(keys[position], values[position]));
                    return ordered;
                }

                // Escapes a string exactly as JSON.stringify does.
                private static void __cope_json_quote({{Text}} text, string value)
                {
                    text.Append('"');
                    int start = 0;
                    for (int index = 0; index < value.Length; index++)
                    {
                        char character = value[index];
                        string? escape = null;
                        if (character == '"') escape = "\\\"";
                        else if (character == '\\') escape = "\\\\";
                        else if (character < 0x20)
                        {
                            escape = character switch
                            {
                                '\b' => "\\b",
                                '\f' => "\\f",
                                '\n' => "\\n",
                                '\r' => "\\r",
                                '\t' => "\\t",
                                _ => "\\u" + ((int)character).ToString("x4", global::System.Globalization.CultureInfo.InvariantCulture),
                            };
                        }
                        else if (char.IsSurrogate(character))
                        {
                            if (char.IsHighSurrogate(character) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
                            {
                                index++;
                                continue;
                            }
                            escape = "\\u" + ((int)character).ToString("x4", global::System.Globalization.CultureInfo.InvariantCulture);
                        }
                        if (escape is null) continue;
                        text.Append(value, start, index - start);
                        text.Append(escape);
                        start = index + 1;
                    }
                    text.Append(value, start, value.Length - start);
                    text.Append('"');
                }

                private static void __cope_json_int_text({{Text}} text, int value)
                {
                    text.Append(value.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
                }

                // ECMAScript Number::toString: the shortest round-trip digits, written plainly when the
                // decimal exponent is from -6 through 20 and in exponent form otherwise.
                private static void __cope_json_float_text({{Text}} text, double value)
                {
                    if (!double.IsFinite(value)) throw __cope_json_fail("NonFiniteNumber", "float");
                    if (value == 0)
                    {
                        text.Append('0');
                        return;
                    }
                    string roundTrip = global::System.Math.Abs(value).ToString("R", global::System.Globalization.CultureInfo.InvariantCulture);
                    int exponentMark = roundTrip.IndexOf('E');
                    string mantissa = exponentMark < 0 ? roundTrip : roundTrip[..exponentMark];
                    int exponent = exponentMark < 0 ? 0 : int.Parse(roundTrip[(exponentMark + 1)..], global::System.Globalization.CultureInfo.InvariantCulture);
                    int point = mantissa.IndexOf('.');
                    if (point < 0) point = mantissa.Length;
                    string digits = mantissa.Replace(".", string.Empty, global::System.StringComparison.Ordinal);
                    int leadingZeros = 0;
                    while (leadingZeros < digits.Length - 1 && digits[leadingZeros] == '0') leadingZeros++;
                    digits = digits[leadingZeros..].TrimEnd('0');
                    int n = point - leadingZeros + exponent;
                    int k = digits.Length;
                    if (value < 0) text.Append('-');
                    if (k <= n && n <= 21)
                    {
                        text.Append(digits).Append('0', n - k);
                    }
                    else if (0 < n && n <= 21)
                    {
                        text.Append(digits, 0, n).Append('.').Append(digits, n, k - n);
                    }
                    else if (-6 < n && n <= 0)
                    {
                        text.Append("0.").Append('0', -n).Append(digits);
                    }
                    else
                    {
                        int written = n - 1;
                        text.Append(digits[0]);
                        if (k > 1) text.Append('.').Append(digits, 1, k - 1);
                        text.Append('e').Append(written < 0 ? '-' : '+').Append(global::System.Math.Abs(written).ToString(global::System.Globalization.CultureInfo.InvariantCulture));
                    }
                }
                """);
            if (roots.DecodeRoots.Count > 0)
            {
                EmitDecodeRuntime(writer);
            }
        }

        // ---- Shared shape helpers -------------------------------------------------------------

        private IEnumerable<MirType> ChildTypes(MirType type)
        {
            switch (type)
            {
                case MirArrayType array:
                    return [array.ElementType];
                case MirSetType set:
                    return [set.ElementType];
                case MirMapType map:
                    return [map.ValueType];
                case MirRecordType record:
                    return recordsById[record.RecordTypeId].Fields.Select(field => field.Type);
                case MirNamedType named when FindEnum(named.Identifier) is MirEnum definition:
                    return definition.Cases.SelectMany(enumCase => enumCase.PayloadFields).Select(field => field.Type);
                default:
                    return [];
            }
        }

        private bool CanFail(MirType type)
        {
            if (canFail.TryGetValue(type, out bool known))
            {
                return known;
            }
            canFail[type] = false;
            bool result = MirJson.IsFloat(type) || ChildTypes(type).Any(CanFail);
            canFail[type] = result;
            return result;
        }

        private static MirEnumCase SomeCase(MirEnum option) => option.Cases.Single(candidate => candidate.PayloadFields.Count == 1);

        private static string CaseType(MirEnum definition, MirEnumCase enumCase)
            => $"{CSharpNameMangler.Mangle(definition.Name)}.{CSharpNameMangler.Mangle(enumCase.Name)}";

        private static string CaseValue(MirEnum definition, MirEnumCase enumCase, IReadOnlyList<string> payload)
        {
            if (definition.IsOption)
            {
                return OptionCaseValue(new MirNamedType(definition.Name), enumCase.Name, payload);
            }
            if (enumCase.PayloadFields.Count == 0)
            {
                return CaseType(definition, enumCase) + ".__Singleton";
            }
            return $"new {CaseType(definition, enumCase)}({string.Join(", ", payload)})";
        }

        private static string PayloadRead(MirEnum definition, MirEnumCase enumCase, string value, MirEnumPayloadField field)
            => $"(({CaseType(definition, enumCase)}){value}).{CSharpNameMangler.Mangle(field.Name)}";

        private static string JsonStringLiteral(string text)
        {
            var builder = new System.Text.StringBuilder("\"");
            foreach (char character in text)
            {
                if (character == '"') builder.Append("\\\"");
                else if (character == '\\') builder.Append("\\\\");
                else if (character < 0x20) builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                else builder.Append(character);
            }
            return builder.Append('"').ToString();
        }

        private static string JsonPathSegment(string key)
        {
            bool identifier = key.Length > 0
                && (char.IsAsciiLetter(key[0]) || key[0] is '_' or '$')
                && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '$');
            return identifier ? "." + key : "[" + JsonStringLiteral(key) + "]";
        }

        private static string SegmentTable(IEnumerable<string> keys)
            => "new string[] { " + string.Join(", ", keys.Select(key => Literal(JsonPathSegment(key)))) + " }";

        // ---- Encoding -------------------------------------------------------------------------

        private static string WriterName(int index) => "__cope_json_w" + Number(index);

        private static string FieldsWriterName(int index) => "__cope_json_f" + Number(index);

        // A statement that appends one value of a type.
        private string WriteValue(MirType type, string value)
        {
            switch (type)
            {
                case MirNamedType { Identifier: "int" }:
                    return $"__cope_json_int_text(text, {value});";
                case MirNamedType { Identifier: "float" or "number" }:
                    return $"__cope_json_float_text(text, {value});";
                case MirNamedType { Identifier: "string" }:
                    return $"__cope_json_quote(text, {value});";
                case MirNamedType { Identifier: "boolean" }:
                    return $"text.Append({value} ? \"true\" : \"false\");";
                default:
                    return $"{WriterName(writerIndexes[type])}(text, {value});";
            }
        }

        private void EmitWriter(CSharpTextWriter writer, MirType type, int index)
        {
            writer.WriteLine();
            switch (type)
            {
                case MirRecordType recordType:
                    EmitRecordWriter(writer, recordsById[recordType.RecordTypeId], type, index);
                    return;
                case MirArrayType array:
                    EmitSequenceWriter(writer, type, index, array.ElementType);
                    return;
                case MirSetType set:
                    EmitSequenceWriter(writer, type, index, set.ElementType);
                    return;
                case MirMapType map:
                    EmitMapWriter(writer, type, index, map);
                    return;
                case MirNamedType named when FindEnum(named.Identifier) is MirEnum definition:
                    if (definition.IsOption)
                    {
                        EmitOptionWriter(writer, definition, type, index);
                    }
                    else if (MirJson.IsStringEnum(definition))
                    {
                        EmitStringEnumWriter(writer, definition, type, index);
                    }
                    else
                    {
                        EmitTaggedEnumWriter(writer, definition, type, index);
                    }
                    return;
                default:
                    throw new InvalidOperationException($"JSON has no writer for '{type.Name}'.");
            }
        }

        // A record writes "{" + fields + "}". The fields method appends each field with a leading
        // comma when something was written before it, and returns whether anything was written.
        private void EmitRecordWriter(CSharpTextWriter writer, MirRecordDefinition record, MirType type, int index)
        {
            writer.WriteLine($"private static void {WriterName(index)}({Text} text, {MapType(type)} value)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("text.Append('{');");
            writer.WriteLine($"{FieldsWriterName(index)}(text, value, false);");
            writer.WriteLine("text.Append('}');");
            writer.Unindent();
            writer.WriteLine("}");

            bool fails = CanFail(type);
            writer.WriteLine($"private static bool {FieldsWriterName(index)}({Text} text, {MapType(type)} value, bool wrote)");
            writer.WriteLine("{");
            writer.Indent();
            if (fails)
            {
                writer.WriteLine("int at = 0;");
                writer.WriteLine("try");
                writer.WriteLine("{");
                writer.Indent();
            }
            for (int fieldIndex = 0; fieldIndex < record.Fields.Count; fieldIndex++)
            {
                MirRecordFieldDefinition field = record.Fields[fieldIndex];
                if (fails)
                {
                    writer.WriteLine($"at = {Number(fieldIndex)};");
                }
                string read = $"value.{RecordFieldName(field.Id)}";
                string key = Literal(JsonStringLiteral(field.Name) + ":");
                if (FindEnum(field.Type.Identifier) is { IsOption: true } option)
                {
                    // A None field is left out of the object.
                    MirEnumCase some = SomeCase(option);
                    var optionType = new MirNamedType(option.Name);
                    writer.WriteLine($"if ({read} is {EnumCasePattern(optionType, some.Name, [$"present{Number(fieldIndex)}"])})");
                    writer.WriteLine("{");
                    writer.Indent();
                    writer.WriteLine("if (wrote) text.Append(',');");
                    writer.WriteLine("wrote = true;");
                    writer.WriteLine($"text.Append({key});");
                    string payload = $"present{Number(fieldIndex)}";
                    writer.WriteLine(WriteValue(some.PayloadFields[0].Type, payload));
                    writer.Unindent();
                    writer.WriteLine("}");
                }
                else
                {
                    writer.WriteLine("if (wrote) text.Append(',');");
                    writer.WriteLine("wrote = true;");
                    writer.WriteLine($"text.Append({key});");
                    writer.WriteLine(WriteValue(field.Type, read));
                }
            }
            writer.WriteLine("return wrote;");
            if (fails)
            {
                writer.Unindent();
                writer.WriteLine("}");
                writer.WriteLine("catch (__CopeJsonFailure failure)");
                writer.WriteLine("{");
                writer.Indent();
                writer.WriteLine($"failure.Segments.Add({SegmentTable(record.Fields.Select(field => field.Name))}[at]);");
                writer.WriteLine("throw;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitSequenceWriter(CSharpTextWriter writer, MirType type, int index, MirType elementType)
        {
            bool fails = CanFail(type);
            writer.WriteLine($"private static void {WriterName(index)}({Text} text, {MapType(type)} value)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("text.Append('[');");
            writer.WriteLine("int index = 0;");
            if (fails)
            {
                writer.WriteLine("try");
                writer.WriteLine("{");
                writer.Indent();
            }
            writer.WriteLine("foreach (var element in value)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("if (index > 0) text.Append(',');");
            writer.WriteLine(WriteValue(elementType, "element"));
            writer.WriteLine("index++;");
            writer.Unindent();
            writer.WriteLine("}");
            if (fails)
            {
                writer.Unindent();
                writer.WriteLine("}");
                writer.WriteLine("catch (__CopeJsonFailure failure)");
                writer.WriteLine("{");
                writer.Indent();
                writer.WriteLine("failure.Segments.Add(\"[\" + index.ToString(global::System.Globalization.CultureInfo.InvariantCulture) + \"]\");");
                writer.WriteLine("throw;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.WriteLine("text.Append(']');");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitMapWriter(CSharpTextWriter writer, MirType type, int index, MirMapType map)
        {
            bool fails = CanFail(type);
            writer.WriteLine($"private static void {WriterName(index)}({Text} text, {MapType(type)} value)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("text.Append('{');");
            writer.WriteLine("bool first = true;");
            writer.WriteLine("string key = \"\";");
            if (fails)
            {
                writer.WriteLine("try");
                writer.WriteLine("{");
                writer.Indent();
            }
            writer.WriteLine("foreach (var entry in __cope_json_property_order(value))");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("if (!first) text.Append(',');");
            writer.WriteLine("first = false;");
            writer.WriteLine("key = entry.Key;");
            writer.WriteLine("__cope_json_quote(text, key);");
            writer.WriteLine("text.Append(':');");
            writer.WriteLine(WriteValue(map.ValueType, "entry.Value"));
            writer.Unindent();
            writer.WriteLine("}");
            if (fails)
            {
                writer.Unindent();
                writer.WriteLine("}");
                writer.WriteLine("catch (__CopeJsonFailure failure)");
                writer.WriteLine("{");
                writer.Indent();
                writer.WriteLine("failure.Segments.Add(__cope_json_key(key));");
                writer.WriteLine("throw;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.WriteLine("text.Append('}');");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitOptionWriter(CSharpTextWriter writer, MirEnum option, MirType type, int index)
        {
            MirEnumCase some = SomeCase(option);
            writer.WriteLine($"private static void {WriterName(index)}({Text} text, {MapType(type)} value)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"if (value is {EnumCasePattern(new MirNamedType(option.Name), some.Name, ["present"])})");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine(WriteValue(some.PayloadFields[0].Type, "present"));
            writer.WriteLine("return;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("text.Append(\"null\");");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitStringEnumWriter(CSharpTextWriter writer, MirEnum definition, MirType type, int index)
        {
            writer.WriteLine($"private static void {WriterName(index)}({Text} text, {MapType(type)} value)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("switch (value)");
            writer.WriteLine("{");
            writer.Indent();
            foreach (MirEnumCase enumCase in definition.Cases)
            {
                writer.WriteLine($"case {CaseType(definition, enumCase)}: text.Append({Literal(JsonStringLiteral(enumCase.Name))}); return;");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"throw new global::System.InvalidOperationException(\"Copeland JSON received an unknown {definition.Name} case.\");");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitTaggedEnumWriter(CSharpTextWriter writer, MirEnum definition, MirType type, int index)
        {
            bool fails = CanFail(type);
            writer.WriteLine($"private static void {WriterName(index)}({Text} text, {MapType(type)} value)");
            writer.WriteLine("{");
            writer.Indent();
            if (fails)
            {
                writer.WriteLine("string at = \"\";");
                writer.WriteLine("try");
                writer.WriteLine("{");
                writer.Indent();
            }
            writer.WriteLine("switch (value)");
            writer.WriteLine("{");
            writer.Indent();
            foreach (MirEnumCase enumCase in definition.Cases)
            {
                string prefix = Literal("{" + JsonStringLiteral(MirJson.TagKey) + ":" + JsonStringLiteral(enumCase.Name));
                writer.WriteLine($"case {CaseType(definition, enumCase)} matched:");
                writer.WriteLine("{");
                writer.Indent();
                writer.WriteLine($"text.Append({prefix});");
                if (MirJson.IsFlattenedCase(enumCase))
                {
                    var recordType = (MirRecordType)enumCase.PayloadFields[0].Type;
                    string payload = $"matched.{CSharpNameMangler.Mangle(enumCase.PayloadFields[0].Name)}";
                    writer.WriteLine($"{FieldsWriterName(writerIndexes[recordType])}(text, {payload}, true);");
                }
                else
                {
                    foreach (MirEnumPayloadField field in enumCase.PayloadFields)
                    {
                        if (fails)
                        {
                            writer.WriteLine($"at = {Literal(JsonPathSegment(field.Name))};");
                        }
                        writer.WriteLine($"text.Append({Literal("," + JsonStringLiteral(field.Name) + ":")});");
                        writer.WriteLine(WriteValue(field.Type, $"matched.{CSharpNameMangler.Mangle(field.Name)}"));
                    }
                }
                writer.WriteLine("text.Append('}');");
                writer.WriteLine("return;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"throw new global::System.InvalidOperationException(\"Copeland JSON received an unknown {definition.Name} case.\");");
            if (fails)
            {
                writer.Unindent();
                writer.WriteLine("}");
                writer.WriteLine("catch (__CopeJsonFailure failure)");
                writer.WriteLine("{");
                writer.Indent();
                writer.WriteLine("if (at.Length > 0) failure.Segments.Add(at);");
                writer.WriteLine("throw;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitEncodeRoot(CSharpTextWriter writer, MirType root, int index)
        {
            MirEnum error = FindEnum(MirJson.EncodeErrorEnum)
                ?? throw new InvalidOperationException("JSON encoding requires the compiler-owned JsonEncodeError enum.");
            MirEnumCase errorCase = error.Cases.Single(candidate => candidate.Name == MirJson.EncodeErrorCase);
            string resultType = $"CopeResult<string, {CSharpNameMangler.Mangle(error.Name)}>";
            writer.WriteLine();
            writer.WriteLine($"internal static {resultType} __cope_json_encode_{Number(index)}({MapType(root)} value)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"var text = new {Text}();");
            writer.WriteLine("try");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine(WriteValue(root, "value"));
            writer.WriteLine($"return {resultType}.Ok(text.ToString());");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("catch (__CopeJsonFailure failure)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"return {resultType}.Err({CaseValue(error, errorCase, ["__cope_json_path(failure.Segments)"])});");
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
        }
    }
}
