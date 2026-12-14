using Copeland.TS.Mir;

namespace Copeland.TS.Backend.JavaScript;

// JSON encode and decode (CTS-JSON-M0a). Each call site calls one root function; the root
// functions call one generated function per reachable type. Encoding builds a plain JavaScript
// mirror of the value (object literals in declaration order, None fields as undefined) and hands
// it to JSON.stringify once: V8's native serializer is several times faster than building the
// text in JavaScript, and the bytes are JSON.stringify's by construction. Decoding walks the
// JSON.parse tree. Failures throw a private failure object that collects path segments while it
// unwinds, so the success path builds no path strings. Only types that can fail get a try block.
public static partial class JavaScriptBackend
{
    private const string JsonFailure = "__cope_json_failure";

    // Records which JSON roots a program uses and returns the call text for one JSON native call.
    private static string EmitJsonCall(MirCallExpression call, IReadOnlyList<string> arguments, GeneratedNames names)
    {
        MirType root = MirJson.RootType(call);
        switch (call.NativeOperation)
        {
            case MirNativeOperation.JsonEncode:
                return $"{JsonEncodeRootName(names.UseJsonEncodeRoot(root))}({arguments[0]})";
            case MirNativeOperation.JsonDecode:
                return $"{JsonDecodeRootName(names.UseJsonDecodeRoot(root))}({arguments[0]}, false)";
            default:
                return $"{JsonDecodeRootName(names.UseJsonDecodeRoot(root))}({arguments[0]}, true)";
        }
    }

    private static string JsonEncodeRootName(int index) => "__cope_json_encode_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string JsonDecodeRootName(int index) => "__cope_json_decode_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static void EmitJsonRuntime(JavaScriptTextWriter writer, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        if (names.JsonEncodeRoots.Count == 0 && names.JsonDecodeRoots.Count == 0)
        {
            return;
        }
        var generator = new JavaScriptJsonGenerator(catalog, results, names);
        generator.Emit(writer);
    }

    private sealed class JavaScriptJsonGenerator
    {
        private readonly EnumCatalog catalog;
        private readonly ResultCatalog results;
        private readonly GeneratedNames names;
        private readonly IReadOnlyList<MirType> writerTypes;
        private readonly IReadOnlyList<MirType> readerTypes;
        private readonly Dictionary<MirType, int> writerIndexes = [];
        private readonly Dictionary<MirType, int> readerIndexes = [];
        private readonly Dictionary<MirType, bool> canFail = [];

        public JavaScriptJsonGenerator(EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
        {
            this.catalog = catalog;
            this.results = results;
            this.names = names;
            writerTypes = MirJson.Reachable(names.JsonEncodeRoots, catalog.GetRecord, FindEnumDefinition);
            readerTypes = MirJson.Reachable(names.JsonDecodeRoots, catalog.GetRecord, FindEnumDefinition);
            for (int index = 0; index < writerTypes.Count; index++)
            {
                writerIndexes.Add(writerTypes[index], index);
            }
            for (int index = 0; index < readerTypes.Count; index++)
            {
                readerIndexes.Add(readerTypes[index], index);
            }
        }

        public void Emit(JavaScriptTextWriter writer)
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
            for (int index = 0; index < names.JsonEncodeRoots.Count; index++)
            {
                EmitEncodeRoot(writer, names.JsonEncodeRoots[index], index);
            }
            for (int index = 0; index < names.JsonDecodeRoots.Count; index++)
            {
                EmitDecodeRoot(writer, names.JsonDecodeRoots[index], index);
            }
        }

        private MirEnum? FindEnumDefinition(string name) => FindEnum(name)?.Definition;

        private EnumInfo? FindEnum(string name) => catalog.Enums.FirstOrDefault(candidate => candidate.Definition.Name == name);

        private void EmitSharedRuntime(JavaScriptTextWriter writer)
        {
            writer.WriteLine($$"""
                class {{JsonFailure}} {
                    constructor(kind, expected) {
                        this.kind = kind;
                        this.expected = expected;
                        this.segments = [];
                    }
                }
                function __cope_json_fail(kind, expected) {
                    throw new {{JsonFailure}}(kind, expected);
                }
                // Why a value does not have the expected JSON type. JSON.parse never produces
                // undefined, so undefined always means an absent object key.
                function __cope_json_mismatch(value) {
                    if (value === undefined) return "MissingField";
                    if (value === null) return "NullNotAllowed";
                    return "WrongType";
                }
                function __cope_json_at(error, segment) {
                    if (error instanceof {{JsonFailure}}) error.segments.push(segment);
                    return error;
                }
                function __cope_json_path(segments) {
                    let path = "$";
                    for (let index = segments.length - 1; index >= 0; index--) path += segments[index];
                    return path;
                }
                function __cope_json_key(key) {
                    return /^[A-Za-z_$][A-Za-z0-9_$]*$/.test(key) ? "." + key : "[" + JSON.stringify(key) + "]";
                }
                function __cope_json_int(value) {
                    if (typeof value !== "number") __cope_json_fail(__cope_json_mismatch(value), "int");
                    if (!Number.isInteger(value) || value < -2147483648 || value > 2147483647) __cope_json_fail("OutOfRange", "int");
                    return value === 0 ? 0 : value;
                }
                function __cope_json_float(value) {
                    if (typeof value !== "number") __cope_json_fail(__cope_json_mismatch(value), "float");
                    if (!Number.isFinite(value)) __cope_json_fail("OutOfRange", "float");
                    return value;
                }
                function __cope_json_string(value) {
                    if (typeof value !== "string") __cope_json_fail(__cope_json_mismatch(value), "string");
                    if (!value.isWellFormed()) __cope_json_fail("InvalidUnicode", "string");
                    return value;
                }
                function __cope_json_boolean(value) {
                    if (typeof value !== "boolean") __cope_json_fail(__cope_json_mismatch(value), "boolean");
                    return value;
                }
                function __cope_json_object(value, expected, depth) {
                    if (typeof value !== "object" || value === null || Array.isArray(value)) __cope_json_fail(__cope_json_mismatch(value), expected);
                    if (depth > {{MirJson.MaximumDepth}}) __cope_json_fail("LimitExceeded", expected);
                }
                // Whether an object's own keys are exactly the given names, in order. Such an object
                // already has a production record's shape and hidden class.
                function __cope_json_exact(value, keys) {
                    let index = 0;
                    for (const key in value) {
                        if (key !== keys[index]) return false;
                        index++;
                    }
                    return index === keys.length;
                }
                function __cope_json_array(value, expected, depth) {
                    if (!Array.isArray(value)) __cope_json_fail(__cope_json_mismatch(value), expected);
                    if (depth > {{MirJson.MaximumDepth}} || value.length > {{MirJson.MaximumElements}}) __cope_json_fail("LimitExceeded", expected);
                }
                // Strict decoding rejects keys the target type does not declare.
                function __cope_json_strict(value, known) {
                    const keys = __cope_json_keys(value);
                    for (const key of keys) {
                        if (!known.has(key)) throw __cope_json_at(new {{JsonFailure}}("UnknownField", "no field"), __cope_json_key(key));
                    }
                }
                // Object keys in property order. A key that is not well-formed Unicode fails before any
                // value is read, the same point where .NET fails to read the key.
                function __cope_json_keys(value) {
                    const keys = Object.keys(value);
                    for (const key of keys) {
                        if (!key.isWellFormed()) __cope_json_fail("InvalidUnicode", "string");
                    }
                    return keys;
                }
                function __cope_json_finite_array(value) {
                    const length = value.length;
                    for (let index = 0; index < length; index++) {
                        if (!Number.isFinite(value[index])) throw __cope_json_at(new {{JsonFailure}}("NonFiniteNumber", "float"), "[" + index + "]");
                    }
                    return value;
                }
                function __cope_json_finite(value) {
                    if (!Number.isFinite(value)) throw new {{JsonFailure}}("NonFiniteNumber", "float");
                    return value;
                }
                """);
        }

        // ---- Encoding -------------------------------------------------------------------------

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
                    return catalog.GetRecord(record.RecordTypeId).Fields.Select(field => field.Type);
                case MirNamedType named when FindEnum(named.Identifier) is EnumInfo info:
                    return info.Definition.Cases.SelectMany(enumCase => enumCase.PayloadFields).Select(field => field.Type);
                default:
                    return [];
            }
        }

        private static string TreeName(int index) => "__cope_json_t" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // An array of strings, ints or booleans is already JSON.stringify input; it needs no copy.
        private static bool IsPassThroughArray(MirType type)
            => type is MirArrayType { ElementType: MirNamedType { Identifier: "int" or "string" or "boolean" } };

        private static bool IsFloatArray(MirType type)
            => type is MirArrayType array && MirJson.IsFloat(array.ElementType);

        private readonly Dictionary<MirType, bool> readyTypes = [];

        // A production value that JSON.stringify already writes correctly: an int, string or boolean, a
        // record whose fields are all such values (production records keep declared field names in
        // declaration order), or an array of them. Floats need a finiteness check, Options must be
        // left out when None, and enums and collections change shape, so those are not ready.
        private bool IsJsonReady(MirType type)
        {
            if (type is MirNamedType { Identifier: "int" or "string" or "boolean" })
            {
                return true;
            }
            if (!IsProduction(names))
            {
                return false;
            }
            if (readyTypes.TryGetValue(type, out bool known))
            {
                return known;
            }
            // A recursive record is ready when everything else about it is ready.
            readyTypes[type] = true;
            bool ready = type switch
            {
                MirArrayType array => IsJsonReady(array.ElementType),
                MirRecordType recordType => catalog.GetRecord(recordType.RecordTypeId).Fields
                    .All(field => HasDeclaredPropertyName(field) && IsJsonReady(field.Type)),
                _ => false,
            };
            readyTypes[type] = ready;
            return ready;
        }

        // The JSON.stringify input for one value of a type.
        private string TreeValue(MirType type, string value)
        {
            if (IsPassThroughArray(type) || IsJsonReady(type))
            {
                return value;
            }
            if (IsFloatArray(type))
            {
                return $"__cope_json_finite_array({value})";
            }
            switch (type)
            {
                case MirNamedType { Identifier: "int" or "string" or "boolean" }:
                    return value;
                case MirNamedType { Identifier: "float" or "number" }:
                    return $"__cope_json_finite({value})";
                default:
                    return $"{TreeName(writerIndexes[type])}({value})";
            }
        }

        private void EmitWriter(JavaScriptTextWriter writer, MirType type, int index)
        {
            writer.WriteLine();
            switch (type)
            {
                case MirRecordType recordType:
                    // A ready record still needs its fields function when a union case flattens it.
                    EmitRecordTree(writer, catalog.GetRecord(recordType.RecordTypeId), type, index);
                    return;
                case MirArrayType when IsJsonReady(type):
                    return;
                case MirArrayType array:
                    EmitArrayTree(writer, type, index, array.ElementType);
                    return;
                case MirSetType set:
                    EmitSetTree(writer, type, index, set.ElementType);
                    return;
                case MirMapType map:
                    EmitMapTree(writer, type, index, map);
                    return;
                case MirNamedType named when FindEnum(named.Identifier) is EnumInfo info:
                    if (info.Definition.IsOption)
                    {
                        EmitOptionTree(writer, info, index);
                    }
                    else if (MirJson.IsStringEnum(info.Definition))
                    {
                        EmitStringEnumTree(writer, info, index);
                    }
                    else
                    {
                        EmitTaggedEnumTree(writer, info, type, index);
                    }
                    return;
                default:
                    throw new InvalidOperationException($"JSON has no encoder for '{type.Name}'.");
            }
        }

        private string RecordFieldRead(MirRecordDefinition record, MirRecordFieldDefinition field, string receiver)
        {
            if (IsProduction(names))
            {
                return $"{receiver}.{ProductionRecordFieldName(record, field)}";
            }
            return $"{receiver}[{names.RecordFieldSlot(field)}]";
        }

        // An object literal key. A plain or quoted "__proto__" key would set the prototype, so that
        // name is written as a computed key, which creates an own property like JSON.parse does.
        private static string ObjectKey(string name)
        {
            string literal = JavaScriptLiteralWriter.WriteString(name);
            return name == "__proto__" ? "[" + literal + "]" : literal;
        }

        private string OptionIsSome(EnumInfo option, string value)
        {
            if (UsesNicheOption(option, names))
            {
                return $"{value} !== null";
            }
            return $"{value}.$tag !== \"None\"";
        }

        // The tree value of a record field. A None field becomes undefined, which JSON.stringify omits.
        private string FieldTreeValue(MirType type, string value)
        {
            if (FindEnum(type.Identifier) is EnumInfo { Definition.IsOption: true } option)
            {
                MirType payloadType = option.Definition.Cases.Single(candidate => candidate.PayloadFields.Count == 1).PayloadFields[0].Type;
                return $"({OptionIsSome(option, value)} ? {TreeValue(payloadType, EnumPayloadAccess(option, value, 0, names))} : undefined)";
            }
            return TreeValue(type, value);
        }

        // Writes "return { key: value, ... };" for named fields read from a receiver. When a field can
        // fail, the values are computed first so a failure can name the field being encoded.
        private void EmitObjectReturn(JavaScriptTextWriter writer, IReadOnlyList<(string Key, MirType Type, string Read)> fields, string? tag, bool fails)
        {
            var properties = new List<string>();
            if (tag is not null)
            {
                properties.Add($"{ObjectKey(MirJson.TagKey)}: {JavaScriptLiteralWriter.WriteString(tag)}");
            }
            if (!fails)
            {
                properties.AddRange(fields.Select(field => $"{ObjectKey(field.Key)}: {FieldTreeValue(field.Type, field.Read)}"));
                writer.WriteLine($"return {{ {string.Join(", ", properties)} }};");
                return;
            }
            writer.WriteLine("let at = 0;");
            writer.WriteLine("try {");
            writer.Indent();
            for (int fieldIndex = 0; fieldIndex < fields.Count; fieldIndex++)
            {
                if (fieldIndex > 0)
                {
                    writer.WriteLine($"at = {fieldIndex};");
                }
                writer.WriteLine($"const field{fieldIndex} = {FieldTreeValue(fields[fieldIndex].Type, fields[fieldIndex].Read)};");
            }
            properties.AddRange(fields.Select((field, fieldIndex) => $"{ObjectKey(field.Key)}: field{fieldIndex}"));
            writer.WriteLine($"return {{ {string.Join(", ", properties)} }};");
            writer.Unindent();
            writer.WriteLine("} catch (error) {");
            writer.Indent();
            writer.WriteLine($"throw __cope_json_at(error, {FieldSegmentTable(fields.Select(field => field.Key))}[at]);");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private IReadOnlyList<(string Key, MirType Type, string Read)> RecordFields(MirRecordDefinition record, string receiver)
            => record.Fields.Select(field => (field.Name, field.Type, RecordFieldRead(record, field, receiver))).ToArray();

        private void EmitRecordTree(JavaScriptTextWriter writer, MirRecordDefinition record, MirType type, int index)
        {
            writer.WriteLine($"function {TreeName(index)}(value) {{");
            writer.Indent();
            if (!IsProduction(names))
            {
                writer.WriteLine($"{names.RecordValidator(record)}(value);");
            }
            EmitObjectReturn(writer, RecordFields(record, "value"), tag: null, CanFail(type));
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitLoopTree(JavaScriptTextWriter writer, MirType type, int index, string[] setup, string loop, string store, string segment)
        {
            bool fails = CanFail(type);
            writer.WriteLine($"function {TreeName(index)}(value) {{");
            writer.Indent();
            foreach (string line in setup)
            {
                writer.WriteLine(line);
            }
            if (fails)
            {
                writer.WriteLine("try {");
                writer.Indent();
            }
            writer.WriteLine($"{loop} {store}");
            if (fails)
            {
                writer.Unindent();
                writer.WriteLine("} catch (error) {");
                writer.Indent();
                writer.WriteLine($"throw __cope_json_at(error, {segment});");
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.WriteLine("return items;");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitArrayTree(JavaScriptTextWriter writer, MirType type, int index, MirType elementType)
        {
            if (IsPassThroughArray(type) || IsFloatArray(type))
            {
                // TreeValue uses the array itself, so no function is generated.
                return;
            }
            EmitLoopTree(
                writer, type, index,
                ["const length = value.length;", "const items = new Array(length);", "let index = 0;"],
                "for (; index < length; index++)",
                $"items[index] = {TreeValue(elementType, "value[index]")};",
                "\"[\" + index + \"]\"");
        }

        private void EmitSetTree(JavaScriptTextWriter writer, MirType type, int index, MirType elementType)
        {
            EmitLoopTree(
                writer, type, index,
                ["const items = [];", "let index = 0;"],
                "for (const element of value)",
                $"{{ items.push({TreeValue(elementType, "element")}); index++; }}",
                "\"[\" + index + \"]\"");
        }

        // A Map becomes a null-prototype object, so every key (even "__proto__") is an own property.
        // JSON.stringify then writes it in ECMAScript property order: array-index keys ascending, then
        // the others in insertion order. That is the order JSON.parse gives the decoder.
        private void EmitMapTree(JavaScriptTextWriter writer, MirType type, int index, MirMapType map)
        {
            string key = map.KeyType.Identifier == "int" ? "\"\" + mapKey" : "mapKey";
            EmitLoopTree(
                writer, type, index,
                ["const items = Object.create(null);", "let key = \"\";"],
                "for (const [mapKey, element] of value)",
                $"{{ key = {key}; items[key] = {TreeValue(map.ValueType, "element")}; }}",
                "__cope_json_key(key)");
        }

        // Outside a record field, an Option is null or its payload.
        private void EmitOptionTree(JavaScriptTextWriter writer, EnumInfo option, int index)
        {
            MirType payloadType = option.Definition.Cases.Single(candidate => candidate.PayloadFields.Count == 1).PayloadFields[0].Type;
            writer.WriteLine($"function {TreeName(index)}(value) {{");
            writer.Indent();
            writer.WriteLine($"return {OptionIsSome(option, "value")} ? {TreeValue(payloadType, EnumPayloadAccess(option, "value", 0, names))} : null;");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitStringEnumTree(JavaScriptTextWriter writer, EnumInfo info, int index)
        {
            writer.WriteLine($"function {TreeName(index)}(value) {{");
            writer.Indent();
            writer.WriteLine($"switch ({EnumDiscriminant(info, "value", names)}) {{");
            writer.Indent();
            foreach (MirEnumCase enumCase in info.Definition.Cases)
            {
                writer.WriteLine($"case {EnumCaseLabel(info, enumCase.Name, names)}: return {JavaScriptLiteralWriter.WriteString(enumCase.Name)};");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"throw new Error(\"Copeland JSON received an unknown {info.Definition.Name} case.\");");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitTaggedEnumTree(JavaScriptTextWriter writer, EnumInfo info, MirType type, int index)
        {
            writer.WriteLine($"function {TreeName(index)}(value) {{");
            writer.Indent();
            writer.WriteLine($"switch ({EnumDiscriminant(info, "value", names)}) {{");
            writer.Indent();
            foreach (MirEnumCase enumCase in info.Definition.Cases)
            {
                writer.WriteLine($"case {EnumCaseLabel(info, enumCase.Name, names)}: {{");
                writer.Indent();
                IReadOnlyList<(string Key, MirType Type, string Read)> fields;
                bool fails;
                if (MirJson.IsFlattenedCase(enumCase))
                {
                    var recordType = (MirRecordType)enumCase.PayloadFields[0].Type;
                    MirRecordDefinition record = catalog.GetRecord(recordType.RecordTypeId);
                    writer.WriteLine($"const payload = {EnumPayloadAccess(info, "value", 0, names)};");
                    if (!IsProduction(names))
                    {
                        writer.WriteLine($"{names.RecordValidator(record)}(payload);");
                    }
                    fields = RecordFields(record, "payload");
                    fails = CanFail(recordType);
                }
                else
                {
                    fields = enumCase.PayloadFields
                        .Select((field, fieldIndex) => (field.Name, field.Type, EnumPayloadAccess(info, "value", fieldIndex, names)))
                        .ToArray();
                    fails = enumCase.PayloadFields.Any(field => CanFail(field.Type));
                }
                EmitObjectReturn(writer, fields, enumCase.Name, fails);
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"throw new Error(\"Copeland JSON received an unknown {info.Definition.Name} case.\");");
            writer.Unindent();
            writer.WriteLine("}");
        }

        // A JSON string literal for a declared name, escaped the way JSON.stringify escapes it.
        private static string JsonStringLiteral(string text)
        {
            var builder = new System.Text.StringBuilder("\"");
            foreach (char character in text)
            {
                switch (character)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    default:
                        if (character < 0x20)
                        {
                            builder.Append("\\u").Append(((int)character).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(character);
                        }
                        break;
                }
            }
            return builder.Append('"').ToString();
        }

        private static string FieldSegmentTable(IEnumerable<string> fieldNames)
            => "[" + string.Join(", ", fieldNames.Select(name => JavaScriptLiteralWriter.WriteString(JsonPathSegment(name)))) + "]";

        private static string JsonPathSegment(string key)
        {
            bool identifier = key.Length > 0
                && (char.IsAsciiLetter(key[0]) || key[0] is '_' or '$')
                && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '$');
            return identifier ? "." + key : "[" + JsonStringLiteral(key) + "]";
        }

        private void EmitEncodeRoot(JavaScriptTextWriter writer, MirType root, int index)
        {
            var resultType = new MirResultType(new MirNamedType("string"), new MirNamedType(MirJson.EncodeErrorEnum));
            var resultToken = names.TypeToken(results.Get(resultType));
            EnumInfo error = FindEnum(MirJson.EncodeErrorEnum)
                ?? throw new InvalidOperationException("JSON encoding requires the compiler-owned JsonEncodeError enum.");
            writer.WriteLine();
            writer.WriteLine($"function {JsonEncodeRootName(index)}(value) {{");
            writer.Indent();
            writer.WriteLine("try {");
            writer.Indent();
            writer.WriteLine($"return {names.MakeValue}({resultToken}, \"ok\", [JSON.stringify({TreeValue(root, "value")})]);");
            writer.Unindent();
            writer.WriteLine("} catch (failure) {");
            writer.Indent();
            writer.WriteLine($"if (!(failure instanceof {JsonFailure})) throw failure;");
            string errorValue = EnumConstructionText(error, MirJson.EncodeErrorCase, ["__cope_json_path(failure.segments)"], names);
            writer.WriteLine($"return {names.MakeValue}({resultToken}, \"err\", [{errorValue}]);");
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
        }

        // ---- Decoding -------------------------------------------------------------------------

        private static string ReaderName(int index) => "__cope_json_r" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        // Keys JSON.parse objects inherit from Object.prototype must be read as own properties only.
        private static readonly HashSet<string> InheritedKeys = new(StringComparer.Ordinal)
        {
            "__proto__", "constructor", "hasOwnProperty", "isPrototypeOf", "propertyIsEnumerable",
            "toLocaleString", "toString", "valueOf", "__defineGetter__", "__defineSetter__",
            "__lookupGetter__", "__lookupSetter__",
        };

        private static string ReadKey(string receiver, string key)
        {
            string literal = JavaScriptLiteralWriter.WriteString(key);
            if (InheritedKeys.Contains(key))
            {
                return $"(Object.hasOwn({receiver}, {literal}) ? {receiver}[{literal}] : undefined)";
            }
            return $"{receiver}[{literal}]";
        }

        // The Copeland value of one JSON value of a type.
        private string ReadValue(MirType type, string value, string depth)
        {
            switch (type)
            {
                case MirNamedType { Identifier: "int" }:
                    return $"__cope_json_int({value})";
                case MirNamedType { Identifier: "float" or "number" }:
                    return $"__cope_json_float({value})";
                case MirNamedType { Identifier: "string" }:
                    return $"__cope_json_string({value})";
                case MirNamedType { Identifier: "boolean" }:
                    return $"__cope_json_boolean({value})";
                default:
                    return $"{ReaderName(readerIndexes[type])}({value}, {depth}, strict)";
            }
        }

        private void EmitReader(JavaScriptTextWriter writer, MirType type, int index)
        {
            writer.WriteLine();
            string expected = JavaScriptLiteralWriter.WriteString(type.Name);
            switch (type)
            {
                case MirRecordType recordType:
                    EmitRecordReader(writer, catalog.GetRecord(recordType.RecordTypeId), index, expected);
                    return;
                case MirArrayType array:
                    EmitArrayReader(writer, index, expected, array.ElementType);
                    return;
                case MirSetType set:
                    EmitSetReader(writer, index, expected, set.ElementType);
                    return;
                case MirMapType map:
                    EmitMapReader(writer, index, expected, map);
                    return;
                case MirNamedType named when FindEnum(named.Identifier) is EnumInfo info:
                    if (info.Definition.IsOption)
                    {
                        EmitOptionReader(writer, info, index);
                    }
                    else if (MirJson.IsStringEnum(info.Definition))
                    {
                        EmitStringEnumReader(writer, info, index, expected);
                    }
                    else
                    {
                        EmitTaggedEnumReader(writer, info, index, expected);
                    }
                    return;
                default:
                    throw new InvalidOperationException($"JSON has no reader for '{type.Name}'.");
            }
        }

        private int knownKeySets;

        // Strict decoding compares object keys against one module-level set per object shape.
        private string KnownKeys(JavaScriptTextWriter writer, IEnumerable<string> keys)
        {
            string name = "__cope_json_k" + knownKeySets.ToString(System.Globalization.CultureInfo.InvariantCulture);
            knownKeySets++;
            writer.WriteLine($"const {name} = new Set([{string.Join(", ", keys.Select(JavaScriptLiteralWriter.WriteString))}]);");
            return name;
        }

        // Reads named fields of one JSON object into locals field0..fieldN, recording which field
        // was being read so a failure can name it.
        private void EmitFieldReads(JavaScriptTextWriter writer, IReadOnlyList<(string Name, MirType Type)> fields, string receiver)
        {
            if (fields.Count == 0)
            {
                return;
            }
            writer.WriteLine($"let {string.Join(", ", fields.Select((_, fieldIndex) => "field" + fieldIndex))};");
            writer.WriteLine("let at = 0;");
            writer.WriteLine("try {");
            writer.Indent();
            for (int fieldIndex = 0; fieldIndex < fields.Count; fieldIndex++)
            {
                if (fieldIndex > 0)
                {
                    writer.WriteLine($"at = {fieldIndex};");
                }
                writer.WriteLine($"field{fieldIndex} = {ReadValue(fields[fieldIndex].Type, ReadKey(receiver, fields[fieldIndex].Name), "depth + 1")};");
            }
            writer.Unindent();
            writer.WriteLine("} catch (error) {");
            writer.Indent();
            writer.WriteLine($"throw __cope_json_at(error, {FieldSegmentTable(fields.Select(field => field.Name))}[at]);");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private string DeclareKeyOrder(JavaScriptTextWriter writer, IEnumerable<string> keys)
        {
            string name = "__cope_json_order" + knownKeySets.ToString(System.Globalization.CultureInfo.InvariantCulture);
            knownKeySets++;
            writer.WriteLine($"const {name} = [{string.Join(", ", keys.Select(JavaScriptLiteralWriter.WriteString))}];");
            return name;
        }

        private void EmitInPlaceFieldReads(JavaScriptTextWriter writer, MirRecordDefinition record)
        {
            if (record.Fields.Count == 0)
            {
                return;
            }
            writer.WriteLine("let at = 0;");
            writer.WriteLine("try {");
            writer.Indent();
            for (int fieldIndex = 0; fieldIndex < record.Fields.Count; fieldIndex++)
            {
                MirRecordFieldDefinition field = record.Fields[fieldIndex];
                if (fieldIndex > 0)
                {
                    writer.WriteLine($"at = {fieldIndex};");
                }
                string property = $"value.{ProductionRecordFieldName(record, field)}";
                writer.WriteLine($"{property} = {ReadValue(field.Type, property, "depth + 1")};");
            }
            writer.Unindent();
            writer.WriteLine("} catch (error) {");
            writer.Indent();
            writer.WriteLine($"throw __cope_json_at(error, {FieldSegmentTable(record.Fields.Select(field => field.Name))}[at]);");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private string ConstructRecord(MirRecordDefinition record)
        {
            string arguments = string.Join(", ", record.Fields.Select((_, fieldIndex) => "field" + fieldIndex));
            return $"{RecordConstructionName(record, names)}({arguments})";
        }

        private void EmitRecordReader(JavaScriptTextWriter writer, MirRecordDefinition record, int index, string expected)
        {
            string known = KnownKeys(writer, record.Fields.Select(field => field.Name));
            bool inPlace = IsProduction(names) && record.Fields.All(HasDeclaredPropertyName);
            string? order = inPlace
                ? DeclareKeyOrder(writer, record.Fields.Select(field => field.Name))
                : null;
            writer.WriteLine($"function {ReaderName(index)}(value, depth, strict) {{");
            writer.Indent();
            writer.WriteLine($"__cope_json_object(value, {expected}, depth);");
            if (inPlace)
            {
                // The parsed object already is this record when its keys match: check and convert each
                // field in place and keep the object. Writing a field back keeps its key, and so its shape.
                writer.WriteLine($"if (__cope_json_exact(value, {order})) {{");
                writer.Indent();
                EmitInPlaceFieldReads(writer, record);
                writer.WriteLine("return value;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            EmitFieldReads(writer, record.Fields.Select(field => (field.Name, field.Type)).ToArray(), "value");
            writer.WriteLine($"if (strict) __cope_json_strict(value, {known});");
            writer.WriteLine($"return {ConstructRecord(record)};");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitArrayReader(JavaScriptTextWriter writer, int index, string expected, MirType elementType)
        {
            writer.WriteLine($"function {ReaderName(index)}(value, depth, strict) {{");
            writer.Indent();
            writer.WriteLine($"__cope_json_array(value, {expected}, depth);");
            writer.WriteLine("const length = value.length;");
            // Production checks and converts the parsed array in place; the diagnostic profile copies.
            writer.WriteLine(IsProduction(names) ? "const items = value;" : "const items = [];");
            writer.WriteLine("let index = 0;");
            writer.WriteLine("try {");
            writer.Indent();
            string store = IsProduction(names)
                ? $"items[index] = {ReadValue(elementType, "value[index]", "depth + 1")};"
                : $"items.push({ReadValue(elementType, "value[index]", "depth + 1")});";
            writer.WriteLine($"for (; index < length; index++) {store}");
            writer.Unindent();
            writer.WriteLine("} catch (error) {");
            writer.Indent();
            writer.WriteLine("throw __cope_json_at(error, \"[\" + index + \"]\");");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine(IsProduction(names) ? "return items;" : "return Object.freeze(items);");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitSetReader(JavaScriptTextWriter writer, int index, string expected, MirType elementType)
        {
            writer.WriteLine($"function {ReaderName(index)}(value, depth, strict) {{");
            writer.Indent();
            writer.WriteLine($"__cope_json_array(value, {expected}, depth);");
            writer.WriteLine("const length = value.length;");
            writer.WriteLine("const items = new Set();");
            writer.WriteLine("let index = 0;");
            writer.WriteLine("try {");
            writer.Indent();
            writer.WriteLine($"for (; index < length; index++) items.add({ReadValue(elementType, "value[index]", "depth + 1")});");
            writer.Unindent();
            writer.WriteLine("} catch (error) {");
            writer.Indent();
            writer.WriteLine("throw __cope_json_at(error, \"[\" + index + \"]\");");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("return items;");
            writer.Unindent();
            writer.WriteLine("}");
        }

        // Object.keys follows ECMAScript property order: array-index keys ascending, then the rest in
        // text order. The .NET decoder reproduces the same order.
        private void EmitMapReader(JavaScriptTextWriter writer, int index, string expected, MirMapType map)
        {
            writer.WriteLine($"function {ReaderName(index)}(value, depth, strict) {{");
            writer.Indent();
            writer.WriteLine($"__cope_json_object(value, {expected}, depth);");
            writer.WriteLine("const keys = __cope_json_keys(value);");
            writer.WriteLine($"if (keys.length > {MirJson.MaximumElements}) __cope_json_fail(\"LimitExceeded\", {expected});");
            writer.WriteLine("const entries = new Map();");
            writer.WriteLine("let key = \"\";");
            writer.WriteLine("try {");
            writer.Indent();
            writer.WriteLine("for (key of keys) {");
            writer.Indent();
            string mapKey = "key";
            if (map.KeyType.Identifier == "int")
            {
                writer.WriteLine("if (!/^(0|-?[1-9][0-9]*)$/.test(key) || +key < -2147483648 || +key > 2147483647) __cope_json_fail(\"WrongType\", \"int key\");");
                mapKey = "+key";
            }
            writer.WriteLine($"entries.set({mapKey}, {ReadValue(map.ValueType, "value[key]", "depth + 1")});");
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("} catch (error) {");
            writer.Indent();
            writer.WriteLine("throw __cope_json_at(error, __cope_json_key(key));");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("return entries;");
            writer.Unindent();
            writer.WriteLine("}");
        }

        // An absent key or null is None.
        private void EmitOptionReader(JavaScriptTextWriter writer, EnumInfo option, int index)
        {
            MirType payloadType = option.Definition.Cases.Single(candidate => candidate.PayloadFields.Count == 1).PayloadFields[0].Type;
            writer.WriteLine($"function {ReaderName(index)}(value, depth, strict) {{");
            writer.Indent();
            writer.WriteLine($"if (value === undefined || value === null) return {EnumConstructionText(option, "None", [], names)};");
            writer.WriteLine($"return {EnumConstructionText(option, "Some", [ReadValue(payloadType, "value", "depth")], names)};");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitStringEnumReader(JavaScriptTextWriter writer, EnumInfo info, int index, string expected)
        {
            writer.WriteLine($"function {ReaderName(index)}(value, depth, strict) {{");
            writer.Indent();
            writer.WriteLine("switch (value) {");
            writer.Indent();
            foreach (MirEnumCase enumCase in info.Definition.Cases)
            {
                writer.WriteLine($"case {JavaScriptLiteralWriter.WriteString(enumCase.Name)}: return {EnumConstructionText(info, enumCase.Name, [], names)};");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"__cope_json_fail(typeof value === \"string\" ? \"UnknownCase\" : __cope_json_mismatch(value), {expected});");
            writer.Unindent();
            writer.WriteLine("}");
        }

        private void EmitTaggedEnumReader(JavaScriptTextWriter writer, EnumInfo info, int index, string expected)
        {
            string tagSegment = JavaScriptLiteralWriter.WriteString(JsonPathSegment(MirJson.TagKey));
            var knownByCase = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (MirEnumCase enumCase in info.Definition.Cases)
            {
                knownByCase.Add(enumCase.Name, KnownKeys(writer, CaseFields(enumCase).Select(field => field.Name).Prepend(MirJson.TagKey)));
            }
            writer.WriteLine($"function {ReaderName(index)}(value, depth, strict) {{");
            writer.Indent();
            writer.WriteLine($"__cope_json_object(value, {expected}, depth);");
            writer.WriteLine($"const tag = {ReadKey("value", MirJson.TagKey)};");
            writer.WriteLine($"if (typeof tag !== \"string\") throw __cope_json_at(new {JsonFailure}(__cope_json_mismatch(tag), \"string\"), {tagSegment});");
            writer.WriteLine("switch (tag) {");
            writer.Indent();
            foreach (MirEnumCase enumCase in info.Definition.Cases)
            {
                writer.WriteLine($"case {JavaScriptLiteralWriter.WriteString(enumCase.Name)}: {{");
                writer.Indent();
                IReadOnlyList<(string Name, MirType Type)> fields = CaseFields(enumCase);
                MirRecordDefinition? flattened = MirJson.IsFlattenedCase(enumCase)
                    ? catalog.GetRecord(((MirRecordType)enumCase.PayloadFields[0].Type).RecordTypeId)
                    : null;
                EmitFieldReads(writer, fields, "value");
                writer.WriteLine($"if (strict) __cope_json_strict(value, {knownByCase[enumCase.Name]});");
                string[] payload = flattened is null
                    ? fields.Select((_, fieldIndex) => "field" + fieldIndex).ToArray()
                    : [ConstructRecord(flattened)];
                writer.WriteLine($"return {EnumConstructionText(info, enumCase.Name, payload, names)};");
                writer.Unindent();
                writer.WriteLine("}");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"throw __cope_json_at(new {JsonFailure}(\"UnknownCase\", {expected}), {tagSegment});");
            writer.Unindent();
            writer.WriteLine("}");
        }

        // The JSON object fields of one tagged case: its payload fields, or a union member's record fields.
        private IReadOnlyList<(string Name, MirType Type)> CaseFields(MirEnumCase enumCase)
        {
            if (MirJson.IsFlattenedCase(enumCase))
            {
                MirRecordDefinition record = catalog.GetRecord(((MirRecordType)enumCase.PayloadFields[0].Type).RecordTypeId);
                return record.Fields.Select(field => (field.Name, field.Type)).ToArray();
            }
            return enumCase.PayloadFields.Select(field => (field.Name, field.Type)).ToArray();
        }

        private void EmitDecodeRoot(JavaScriptTextWriter writer, MirType root, int index)
        {
            MirRecordDefinition errorRecord = catalog.Records.Single(record => record.Name == MirJson.DecodeErrorRecord);
            EnumInfo kind = FindEnum(MirJson.DecodeErrorKindEnum)
                ?? throw new InvalidOperationException("JSON decoding requires the compiler-owned JsonDecodeErrorKind enum.");
            var resultType = new MirResultType(root, new MirRecordType(errorRecord.Id, errorRecord.Name));
            var resultToken = names.TypeToken(results.Get(resultType));
            string expected = JavaScriptLiteralWriter.WriteString(root.Name);
            string Error(string kindName, string path, string expectedText)
                => $"{names.MakeValue}({resultToken}, \"err\", [{RecordConstructionName(errorRecord, names)}({EnumConstructionText(kind, kindName, [], names)}, {path}, {expectedText})])";

            writer.WriteLine();
            writer.WriteLine($"function {JsonDecodeRootName(index)}(text, strict) {{");
            writer.Indent();
            writer.WriteLine($"if (text.length > {MirJson.MaximumInputLength}) return {Error("LimitExceeded", "\"$\"", expected)};");
            // Text that is not well-formed UTF-16 is rejected as a whole, the same way on every backend.
            writer.WriteLine($"if (!text.isWellFormed()) return {Error("InvalidUnicode", "\"$\"", expected)};");
            writer.WriteLine("let parsed;");
            writer.WriteLine("try {");
            writer.Indent();
            writer.WriteLine("parsed = JSON.parse(text);");
            writer.Unindent();
            writer.WriteLine("} catch {");
            writer.Indent();
            writer.WriteLine($"return {Error("Syntax", "\"$\"", expected)};");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("try {");
            writer.Indent();
            writer.WriteLine($"return {names.MakeValue}({resultToken}, \"ok\", [{ReadValue(root, "parsed", "0")}]);");
            writer.Unindent();
            writer.WriteLine("} catch (failure) {");
            writer.Indent();
            writer.WriteLine($"if (!(failure instanceof {JsonFailure})) throw failure;");
            writer.WriteLine("let kind;");
            writer.WriteLine("switch (failure.kind) {");
            writer.Indent();
            foreach (string kindName in MirJson.DecodeErrorKinds)
            {
                writer.WriteLine($"case {JavaScriptLiteralWriter.WriteString(kindName)}: kind = {EnumConstructionText(kind, kindName, [], names)}; break;");
            }
            writer.WriteLine("default: throw failure;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"return {names.MakeValue}({resultToken}, \"err\", [{RecordConstructionName(errorRecord, names)}(kind, __cope_json_path(failure.segments), failure.expected)]);");
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
        }
    }
}
