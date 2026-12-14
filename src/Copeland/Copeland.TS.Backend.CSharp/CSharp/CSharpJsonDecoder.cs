using Copeland.TS.Mir;

namespace Copeland.TS.Backend.CSharp;

// Streaming JSON decoding for .NET (CTS-JSON). Generated readers walk a Utf8JsonReader once, in text
// order, without building a document. JavaScript decodes a finished JSON.parse tree in declaration
// order, so these readers reproduce its decisions exactly:
//
// - a record reads its properties in text order but remembers a field's failure instead of throwing,
//   restoring a reader snapshot and skipping the value; afterwards it reports the first failure or
//   missing field in declaration order. A repeated key replaces both value and failure (last wins).
// - a Map collects its entries, then checks and builds them in ECMAScript property order.
// - a tagged enum finds its "kind" with a snapshot scan before reading the case's fields.
// - an array reports the element limit before any element error, as JavaScript checks length first.
// - a semantic failure that reaches the root is reported only if the whole text is valid JSON;
//   otherwise it is a Syntax error, because JSON.parse rejects the text before anything is decoded.
public static partial class CSharpBackend
{
    private sealed partial class CSharpJsonGenerator
    {
        private const string Reader = "global::System.Text.Json.Utf8JsonReader";
        private const string Token = "global::System.Text.Json.JsonTokenType";

        private void EmitDecodeRuntime(CSharpTextWriter writer)
        {
            writer.WriteLine($$"""
                private static string __cope_json_mismatch(ref {{Reader}} reader)
                    => reader.TokenType == {{Token}}.Null ? "NullNotAllowed" : "WrongType";

                private static int __cope_json_int(ref {{Reader}} reader)
                {
                    if (reader.TokenType != {{Token}}.Number) throw __cope_json_fail(__cope_json_mismatch(ref reader), "int");
                    if (!reader.TryGetDouble(out double number) || number != global::System.Math.Floor(number) || number < -2147483648 || number > 2147483647)
                    {
                        throw __cope_json_fail("OutOfRange", "int");
                    }
                    return (int)number;
                }

                private static double __cope_json_float(ref {{Reader}} reader)
                {
                    if (reader.TokenType != {{Token}}.Number) throw __cope_json_fail(__cope_json_mismatch(ref reader), "float");
                    if (!reader.TryGetDouble(out double number) || !double.IsFinite(number)) throw __cope_json_fail("OutOfRange", "float");
                    return number;
                }

                private static string __cope_json_string(ref {{Reader}} reader)
                {
                    if (reader.TokenType != {{Token}}.String) throw __cope_json_fail(__cope_json_mismatch(ref reader), "string");
                    try
                    {
                        return reader.GetString()!;
                    }
                    catch (global::System.InvalidOperationException)
                    {
                        throw __cope_json_fail("InvalidUnicode", "string");
                    }
                }

                private static bool __cope_json_boolean(ref {{Reader}} reader)
                {
                    if (reader.TokenType == {{Token}}.True) return true;
                    if (reader.TokenType == {{Token}}.False) return false;
                    throw __cope_json_fail(__cope_json_mismatch(ref reader), "boolean");
                }

                private static void __cope_json_object(ref {{Reader}} reader, string expected, int depth)
                {
                    if (reader.TokenType != {{Token}}.StartObject) throw __cope_json_fail(__cope_json_mismatch(ref reader), expected);
                    if (depth > {{MirJson.MaximumDepth}}) throw __cope_json_fail("LimitExceeded", expected);
                }

                private static void __cope_json_array(ref {{Reader}} reader, string expected, int depth)
                {
                    if (reader.TokenType != {{Token}}.StartArray) throw __cope_json_fail(__cope_json_mismatch(ref reader), expected);
                    if (depth > {{MirJson.MaximumDepth}}) throw __cope_json_fail("LimitExceeded", expected);
                }

                // The current property's position among the declared names, or -1 when it is not one.
                private static int __cope_json_field(ref {{Reader}} reader, byte[][] names)
                {
                    for (int index = 0; index < names.Length; index++)
                    {
                        bool matches;
                        try
                        {
                            matches = reader.ValueTextEquals(names[index]);
                        }
                        catch (global::System.InvalidOperationException)
                        {
                            return -1;
                        }
                        if (matches) return index;
                    }
                    return -1;
                }

                // The current property name, or null when it is not well-formed Unicode.
                private static string? __cope_json_name(ref {{Reader}} reader)
                {
                    try
                    {
                        return reader.GetString();
                    }
                    catch (global::System.InvalidOperationException)
                    {
                        return null;
                    }
                }

                // Strict decoding: a key that is not well-formed fails first, then the first unknown key
                // in ECMAScript property order.
                private static void __cope_json_unknown(bool malformed, global::System.Collections.Generic.List<string>? unknown)
                {
                    if (malformed) throw __cope_json_fail("InvalidUnicode", "string");
                    if (unknown is null) return;
                    string first = unknown[__cope_json_property_positions(unknown)[0]];
                    throw __cope_json_fail_at("UnknownField", "no field", __cope_json_key(first));
                }

                // Skips the rest of an array whose current element has not been read.
                private static void __cope_json_skip_rest(ref {{Reader}} reader)
                {
                    reader.Skip();
                    while (reader.Read() && reader.TokenType != {{Token}}.EndArray) reader.Skip();
                }

                private static bool __cope_json_well_formed(string text)
                {
                    int index = global::System.MemoryExtensions.IndexOfAnyInRange(global::System.MemoryExtensions.AsSpan(text), '\uD800', '\uDFFF');
                    if (index < 0) return true;
                    for (; index < text.Length; index++)
                    {
                        char character = text[index];
                        if (char.IsHighSurrogate(character))
                        {
                            if (index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
                            {
                                index++;
                                continue;
                            }
                            return false;
                        }
                        if (char.IsLowSurrogate(character)) return false;
                    }
                    return true;
                }

                private static bool __cope_json_valid_syntax(global::System.ReadOnlySpan<byte> json, global::System.Text.Json.JsonReaderOptions options)
                {
                    var reader = new {{Reader}}(json, options);
                    try
                    {
                        while (reader.Read())
                        {
                        }
                        return true;
                    }
                    catch (global::System.Text.Json.JsonException)
                    {
                        return false;
                    }
                }
                """);
        }

        private static string ReaderName(int index) => "__cope_json_r" + Number(index);

        // A call that reads one value of a type at the reader's current token.
        private string ReadValue(MirType type, string depth)
        {
            switch (type)
            {
                case MirNamedType { Identifier: "int" }:
                    return "__cope_json_int(ref reader)";
                case MirNamedType { Identifier: "float" or "number" }:
                    return "__cope_json_float(ref reader)";
                case MirNamedType { Identifier: "string" }:
                    return "__cope_json_string(ref reader)";
                case MirNamedType { Identifier: "boolean" }:
                    return "__cope_json_boolean(ref reader)";
                default:
                    return $"{ReaderName(readerIndexes[type])}(ref reader, {depth}, strict)";
            }
        }

        // The expected type JavaScript reports when a value of this type is missing.
        private static string MissingExpected(MirType type) => type switch
        {
            MirNamedType { Identifier: "float" or "number" } => "float",
            _ => type.Name,
        };

        private string ReaderSignature(MirType type, string name)
            => $"private static {MapType(type)} {name}(ref {Reader} reader, int depth, bool strict)";

        private string DeclareNames(CSharpTextWriter writer, IEnumerable<string> names)
        {
            string name = "__cope_json_names" + Number(knownKeySets);
            knownKeySets++;
            string bytes = string.Join(", ", names.Select(key => $"global::System.Text.Encoding.UTF8.GetBytes({Literal(key)})"));
            writer.WriteLine($"private static readonly byte[][] {name} = [{bytes}];");
            return name;
        }

        private void EmitReader(CSharpTextWriter writer, MirType type, int index)
        {
            writer.WriteLine();
            string expected = Literal(type.Name);
            switch (type)
            {
                case MirRecordType recordType:
                {
                    MirRecordDefinition record = recordsById[recordType.RecordTypeId];
                    EmitObjectReader(
                        writer, ReaderName(index), type, expected,
                        record.Fields.Select(field => (field.Name, field.Type)).ToArray(),
                        withTag: false,
                        fieldValues => ConstructRecord(record, fieldValues));
                    return;
                }
                case MirArrayType array:
                    EmitSequenceReader(writer, type, index, expected, array.ElementType, isSet: false);
                    return;
                case MirSetType set:
                    EmitSequenceReader(writer, type, index, expected, set.ElementType, isSet: true);
                    return;
                case MirMapType map:
                    EmitMapReader(writer, type, index, expected, map);
                    return;
                case MirNamedType named when FindEnum(named.Identifier) is MirEnum definition:
                    if (definition.IsOption)
                    {
                        EmitOptionReader(writer, definition, type, index);
                    }
                    else if (MirJson.IsStringEnum(definition))
                    {
                        EmitStringEnumReader(writer, definition, type, index, expected);
                    }
                    else
                    {
                        EmitTaggedEnumReader(writer, definition, type, index, expected);
                    }
                    return;
                default:
                    throw new InvalidOperationException($"JSON has no reader for '{type.Name}'.");
            }
        }

        private static string ConstructRecord(MirRecordDefinition record, IReadOnlyList<string> values)
            => $"new {RecordTypeName(record.Id)}({string.Join(", ", values)})";

        // Reads one JSON object's named fields (and, for a tagged case, skips its "kind").
        private void EmitObjectReader(
            CSharpTextWriter writer,
            string name,
            MirType resultType,
            string expected,
            IReadOnlyList<(string Name, MirType Type)> fields,
            bool withTag,
            Func<IReadOnlyList<string>, string> construct)
        {
            IEnumerable<string> declared = fields.Select(field => field.Name);
            string names = DeclareNames(writer, withTag ? declared.Prepend(MirJson.TagKey) : declared);
            int offset = withTag ? 1 : 0;
            writer.WriteLine(ReaderSignature(resultType, name));
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"__cope_json_object(ref reader, {expected}, depth);");
            for (int fieldIndex = 0; fieldIndex < fields.Count; fieldIndex++)
            {
                string suffix = Number(fieldIndex);
                writer.WriteLine($"{MapType(fields[fieldIndex].Type)} field{suffix} = default!;");
                writer.WriteLine($"bool has{suffix} = false;");
                writer.WriteLine($"__CopeJsonFailure? failure{suffix} = null;");
            }
            writer.WriteLine("global::System.Collections.Generic.List<string>? unknown = null;");
            writer.WriteLine("bool malformed = false;");
            writer.WriteLine($"while (reader.Read() && reader.TokenType != {Token}.EndObject)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"int field = __cope_json_field(ref reader, {names});");
            writer.WriteLine("if (field < 0 && strict)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("string? key = __cope_json_name(ref reader);");
            writer.WriteLine("if (key is null) malformed = true;");
            writer.WriteLine("else (unknown ??= new()).Add(key);");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("reader.Read();");
            writer.WriteLine("switch (field)");
            writer.WriteLine("{");
            writer.Indent();
            for (int fieldIndex = 0; fieldIndex < fields.Count; fieldIndex++)
            {
                string suffix = Number(fieldIndex);
                writer.WriteLine($"case {Number(fieldIndex + offset)}:");
                writer.WriteLine("{");
                writer.Indent();
                writer.WriteLine("var saved = reader;");
                writer.WriteLine("try");
                writer.WriteLine("{");
                writer.Indent();
                writer.WriteLine($"field{suffix} = {ReadValue(fields[fieldIndex].Type, "depth + 1")};");
                writer.WriteLine($"failure{suffix} = null;");
                writer.Unindent();
                writer.WriteLine("}");
                writer.WriteLine("catch (__CopeJsonFailure failure)");
                writer.WriteLine("{");
                writer.Indent();
                writer.WriteLine($"failure{suffix} = failure;");
                writer.WriteLine("reader = saved;");
                writer.WriteLine("reader.Skip();");
                writer.Unindent();
                writer.WriteLine("}");
                writer.WriteLine($"has{suffix} = true;");
                writer.WriteLine("break;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.WriteLine("default:");
            writer.Indent();
            writer.WriteLine("reader.Skip();");
            writer.WriteLine("break;");
            writer.Unindent();
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
            // JavaScript reads fields in declaration order: report the first that failed or is missing.
            for (int fieldIndex = 0; fieldIndex < fields.Count; fieldIndex++)
            {
                string suffix = Number(fieldIndex);
                string segment = Literal(JsonPathSegment(fields[fieldIndex].Name));
                writer.WriteLine($"if (failure{suffix} is not null) throw __cope_json_at(failure{suffix}, {segment});");
                if (FindEnum(fields[fieldIndex].Type.Identifier) is { IsOption: true })
                {
                    writer.WriteLine($"if (!has{suffix}) field{suffix} = {OptionCaseValue(fields[fieldIndex].Type, "None", [])};");
                }
                else
                {
                    writer.WriteLine($"if (!has{suffix}) throw __cope_json_fail_at(\"MissingField\", {Literal(MissingExpected(fields[fieldIndex].Type))}, {segment});");
                }
            }
            writer.WriteLine("if (strict) __cope_json_unknown(malformed, unknown);");
            writer.WriteLine($"return {construct(fields.Select((_, fieldIndex) => "field" + Number(fieldIndex)).ToArray())};");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitSequenceReader(CSharpTextWriter writer, MirType type, int index, string expected, MirType elementType, bool isSet)
        {
            writer.WriteLine(ReaderSignature(type, ReaderName(index)));
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"__cope_json_array(ref reader, {expected}, depth);");
            writer.WriteLine(isSet
                ? $"var items = new {MapType(type)}();"
                : $"var items = new global::System.Collections.Generic.List<{MapType(elementType)}>();");
            writer.WriteLine("int index = 0;");
            writer.WriteLine($"while (reader.Read() && reader.TokenType != {Token}.EndArray)");
            writer.WriteLine("{");
            writer.Indent();
            // JavaScript checks an array's length before reading any element.
            writer.WriteLine($"if (index >= {MirJson.MaximumElements})");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("__cope_json_skip_rest(ref reader);");
            writer.WriteLine($"throw __cope_json_fail(\"LimitExceeded\", {expected});");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("var saved = reader;");
            writer.WriteLine("try");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"items.Add({ReadValue(elementType, "depth + 1")});");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("catch (__CopeJsonFailure failure)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("int failedAt = index;");
            writer.WriteLine("reader = saved;");
            writer.WriteLine("reader.Skip();");
            writer.WriteLine($"while (reader.Read() && reader.TokenType != {Token}.EndArray)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("reader.Skip();");
            writer.WriteLine("index++;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"if (index >= {MirJson.MaximumElements}) throw __cope_json_fail(\"LimitExceeded\", {expected});");
            writer.WriteLine("throw __cope_json_at(failure, __cope_json_index(failedAt));");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("index++;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine(isSet ? "return items;" : "return items.ToArray();");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitMapReader(CSharpTextWriter writer, MirType type, int index, string expected, MirMapType map)
        {
            string valueType = MapValueStorageType(map.ValueType);
            writer.WriteLine(ReaderSignature(type, ReaderName(index)));
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"__cope_json_object(ref reader, {expected}, depth);");
            writer.WriteLine("var keys = new global::System.Collections.Generic.List<string>();");
            writer.WriteLine($"var values = new global::System.Collections.Generic.List<{valueType}>();");
            writer.WriteLine("var failures = new global::System.Collections.Generic.List<__CopeJsonFailure?>();");
            writer.WriteLine("var positions = new global::System.Collections.Generic.Dictionary<string, int>(global::System.StringComparer.Ordinal);");
            writer.WriteLine("bool malformed = false;");
            writer.WriteLine($"while (reader.Read() && reader.TokenType != {Token}.EndObject)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("string? key = __cope_json_name(ref reader);");
            writer.WriteLine("reader.Read();");
            writer.WriteLine("if (key is null)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("malformed = true;");
            writer.WriteLine("reader.Skip();");
            writer.WriteLine("continue;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("var saved = reader;");
            writer.WriteLine($"{valueType} value = default!;");
            writer.WriteLine("__CopeJsonFailure? valueFailure = null;");
            writer.WriteLine("try");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"value = {ReadValue(map.ValueType, "depth + 1")};");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("catch (__CopeJsonFailure failure)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("valueFailure = failure;");
            writer.WriteLine("reader = saved;");
            writer.WriteLine("reader.Skip();");
            writer.Unindent();
            writer.WriteLine("}");
            // A repeated key keeps its first position and takes its last value.
            writer.WriteLine("if (positions.TryGetValue(key, out int position))");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("values[position] = value;");
            writer.WriteLine("failures[position] = valueFailure;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("else");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("positions.Add(key, keys.Count);");
            writer.WriteLine("keys.Add(key);");
            writer.WriteLine("values.Add(value);");
            writer.WriteLine("failures.Add(valueFailure);");
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("if (malformed) throw __cope_json_fail(\"InvalidUnicode\", \"string\");");
            writer.WriteLine($"if (keys.Count > {MirJson.MaximumElements}) throw __cope_json_fail(\"LimitExceeded\", {expected});");
            writer.WriteLine($"var items = new {MapType(type)}();");
            writer.WriteLine("foreach (int ordered in __cope_json_property_positions(keys))");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("string key = keys[ordered];");
            string mapKey = "key";
            if (map.KeyType.Identifier == "int")
            {
                writer.WriteLine("if (!__cope_json_is_int_key(key)) throw __cope_json_fail_at(\"WrongType\", \"int key\", __cope_json_key(key));");
                mapKey = "int.Parse(key, global::System.Globalization.CultureInfo.InvariantCulture)";
            }
            writer.WriteLine("if (failures[ordered] is { } failure) throw __cope_json_at(failure, __cope_json_key(key));");
            writer.WriteLine($"items[{mapKey}] = values[ordered];");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("return items;");
            writer.Unindent();
            writer.WriteLine("}");
        }

        // null is None. (An absent record field is handled by the record reader.)
        private void EmitOptionReader(CSharpTextWriter writer, MirEnum option, MirType type, int index)
        {
            MirEnumCase some = SomeCase(option);
            writer.WriteLine(ReaderSignature(type, ReaderName(index)));
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"if (reader.TokenType == {Token}.Null) return {OptionCaseValue(type, "None", [])};");
            writer.WriteLine($"return {OptionCaseValue(type, some.Name, [ReadValue(some.PayloadFields[0].Type, "depth")])};");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitStringEnumReader(CSharpTextWriter writer, MirEnum definition, MirType type, int index, string expected)
        {
            writer.WriteLine(ReaderSignature(type, ReaderName(index)));
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"if (reader.TokenType != {Token}.String) throw __cope_json_fail(__cope_json_mismatch(ref reader), {expected});");
            writer.WriteLine("switch (__cope_json_name(ref reader))");
            writer.WriteLine("{");
            writer.Indent();
            foreach (MirEnumCase enumCase in definition.Cases)
            {
                writer.WriteLine($"case {Literal(enumCase.Name)}: return {CaseValue(definition, enumCase, [])};");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"throw __cope_json_fail(\"UnknownCase\", {expected});");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private IReadOnlyList<(string Name, MirType Type)> CaseFields(MirEnumCase enumCase)
        {
            if (MirJson.IsFlattenedCase(enumCase))
            {
                MirRecordDefinition record = recordsById[((MirRecordType)enumCase.PayloadFields[0].Type).RecordTypeId];
                return record.Fields.Select(field => (field.Name, field.Type)).ToArray();
            }
            return enumCase.PayloadFields.Select(field => (field.Name, field.Type)).ToArray();
        }

        // A tagged object: find "kind" first (the last one wins), then read that case's fields.
        private void EmitTaggedEnumReader(CSharpTextWriter writer, MirEnum definition, MirType type, int index, string expected)
        {
            string tagNames = DeclareNames(writer, [MirJson.TagKey]);
            string tagSegment = Literal(JsonPathSegment(MirJson.TagKey));
            var caseReaders = new List<(MirEnumCase Case, string Reader)>();
            for (int caseIndex = 0; caseIndex < definition.Cases.Count; caseIndex++)
            {
                MirEnumCase enumCase = definition.Cases[caseIndex];
                string caseReader = ReaderName(index) + "_case" + Number(caseIndex);
                caseReaders.Add((enumCase, caseReader));
                Func<IReadOnlyList<string>, string> construct = MirJson.IsFlattenedCase(enumCase)
                    ? fieldValues => CaseValue(definition, enumCase, [ConstructRecord(recordsById[((MirRecordType)enumCase.PayloadFields[0].Type).RecordTypeId], fieldValues)])
                    : fieldValues => CaseValue(definition, enumCase, fieldValues);
                EmitObjectReader(writer, caseReader, type, expected, CaseFields(enumCase), withTag: true, construct);
                writer.WriteLine();
            }

            writer.WriteLine(ReaderSignature(type, ReaderName(index)));
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"__cope_json_object(ref reader, {expected}, depth);");
            writer.WriteLine("var start = reader;");
            writer.WriteLine("string tagFailure = \"MissingField\";");
            writer.WriteLine("string? tag = null;");
            writer.WriteLine($"while (reader.Read() && reader.TokenType != {Token}.EndObject)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"bool isTag = __cope_json_field(ref reader, {tagNames}) == 0;");
            writer.WriteLine("reader.Read();");
            writer.WriteLine("if (isTag)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"tagFailure = reader.TokenType == {Token}.String ? \"\" : __cope_json_mismatch(ref reader);");
            writer.WriteLine($"tag = reader.TokenType == {Token}.String ? __cope_json_name(ref reader) : null;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("reader.Skip();");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"if (tagFailure.Length > 0) throw __cope_json_fail_at(tagFailure, \"string\", {tagSegment});");
            writer.WriteLine("switch (tag)");
            writer.WriteLine("{");
            writer.Indent();
            foreach ((MirEnumCase enumCase, string caseReader) in caseReaders)
            {
                writer.WriteLine($"case {Literal(enumCase.Name)}:");
                writer.Indent();
                writer.WriteLine("reader = start;");
                writer.WriteLine($"return {caseReader}(ref reader, depth, strict);");
                writer.Unindent();
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"throw __cope_json_fail_at(\"UnknownCase\", {expected}, {tagSegment});");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitDecodeRoot(CSharpTextWriter writer, MirType root, int index)
        {
            MirRecordDefinition errorRecord = program.Records.Single(record => record.Name == MirJson.DecodeErrorRecord);
            MirEnum kind = FindEnum(MirJson.DecodeErrorKindEnum)
                ?? throw new InvalidOperationException("JSON decoding requires the compiler-owned JsonDecodeErrorKind enum.");
            string errorType = RecordTypeName(errorRecord.Id);
            string resultType = $"CopeResult<{MapType(root)}, {errorType}>";
            string expected = Literal(root.Name);
            string KindValue(string name) => CaseValue(kind, kind.Cases.Single(candidate => candidate.Name == name), []);
            string Error(string kindName) => $"{resultType}.Err(new {errorType}({KindValue(kindName)}, \"$\", {expected}))";

            writer.WriteLine();
            writer.WriteLine($"internal static {resultType} __cope_json_decode_{Number(index)}(string text, bool strict)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"if (text.Length > {MirJson.MaximumInputLength}) return {Error("LimitExceeded")};");
            writer.WriteLine($"if (!__cope_json_well_formed(text)) return {Error("InvalidUnicode")};");
            // JSON.parse does not skip a byte-order mark.
            writer.WriteLine($"if (text.Length > 0 && text[0] == '\\uFEFF') return {Error("Syntax")};");
            writer.WriteLine("byte[] buffer = global::System.Buffers.ArrayPool<byte>.Shared.Rent(global::System.Text.Encoding.UTF8.GetMaxByteCount(text.Length));");
            writer.WriteLine("try");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("int length = global::System.Text.Encoding.UTF8.GetBytes(text, 0, text.Length, buffer, 0);");
            writer.WriteLine("var json = new global::System.ReadOnlySpan<byte>(buffer, 0, length);");
            writer.WriteLine("var options = new global::System.Text.Json.JsonReaderOptions { MaxDepth = int.MaxValue };");
            writer.WriteLine($"var reader = new {Reader}(json, options);");
            writer.WriteLine($"{MapType(root)} value;");
            writer.WriteLine("try");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"if (!reader.Read()) return {Error("Syntax")};");
            writer.WriteLine($"value = {ReadValue(root, "0")};");
            writer.WriteLine($"if (reader.Read()) return {Error("Syntax")};");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("catch (global::System.Text.Json.JsonException)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"return {Error("Syntax")};");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("catch (__CopeJsonFailure failure)");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("// JSON.parse rejects invalid text before anything is decoded.");
            writer.WriteLine($"if (!__cope_json_valid_syntax(json, options)) return {Error("Syntax")};");
            writer.WriteLine($"{CSharpNameMangler.Mangle(kind.Name)} kind = failure.Kind switch");
            writer.WriteLine("{");
            writer.Indent();
            foreach (string kindName in MirJson.DecodeErrorKinds)
            {
                writer.WriteLine($"{Literal(kindName)} => {KindValue(kindName)},");
            }
            writer.WriteLine("_ => throw new global::System.InvalidOperationException(\"Copeland JSON produced an unknown failure kind.\"),");
            writer.Unindent();
            writer.WriteLine("};");
            writer.WriteLine($"return {resultType}.Err(new {errorType}(kind, __cope_json_path(failure.Segments), failure.Expected));");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"return {resultType}.Ok(value);");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("finally");
            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine("global::System.Buffers.ArrayPool<byte>.Shared.Return(buffer);");
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
        }
    }
}
