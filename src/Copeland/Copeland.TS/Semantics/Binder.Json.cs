using Copeland.TS.Mir;
using Copeland.TS.Semantics.Bound;
using Copeland.TS.Syntax;

namespace Copeland.TS.Semantics;

public static partial class Binder
{
    // JSON intrinsics (CTS-JSON-M0a): jsonEncode(value), jsonDecode<T>(text), jsonDecodeStrict<T>(text).
    // The nominal type is the schema. Calls lower to typed native operations; both backends generate
    // closed per-type code from the MIR types, following the shape rules in MirJson.
    private sealed partial class BinderImpl
    {
        private static readonly string[] JsonIntrinsicNames = ["jsonEncode", "jsonDecode", "jsonDecodeStrict", "jsonAsset"];
        private static readonly string[] JsonOwnedTypeNames = [MirJson.EncodeErrorEnum, MirJson.DecodeErrorRecord, MirJson.DecodeErrorKindEnum];

        private EnumTypeSymbol? _jsonEncodeErrorType;
        private EnumTypeSymbol? _jsonDecodeErrorKindType;
        private RecordTypeSymbol? _jsonDecodeErrorType;

        private static bool IsReservedJsonName(string name)
            => JsonIntrinsicNames.Contains(name) || JsonOwnedTypeNames.Contains(name);

        // Reports a user declaration that reuses a JSON intrinsic or compiler-owned JSON type name.
        private bool ReportReservedJsonName(SyntaxToken identifier)
        {
            if (!IsReservedJsonName(identifier.Text))
            {
                return false;
            }
            string message = JsonIntrinsicNames.Contains(identifier.Text)
                ? $"'{identifier.Text}' is a compiler intrinsic and cannot be declared or shadowed."
                : $"'{identifier.Text}' is a compiler-owned JSON type and cannot be declared or shadowed.";
            Report("COPE-JSON-0004", message, identifier);
            return true;
        }

        // The compiler-owned JSON types are shared by every module, like Length, so a project that uses
        // JSON in several modules has one JsonDecodeError. They are declared only for sources that
        // mention JSON, so other programs' MIR is unchanged.
        private void PredeclareJsonTypes()
        {
            string text = _tree.Text;
            bool mentionsEncode = text.Contains("jsonEncode", StringComparison.Ordinal)
                || text.Contains(MirJson.EncodeErrorEnum, StringComparison.Ordinal);
            bool mentionsDecode = text.Contains("jsonDecode", StringComparison.Ordinal)
                || text.Contains(MirJson.DecodeErrorRecord, StringComparison.Ordinal);

            if (mentionsEncode)
            {
                _jsonEncodeErrorType = JsonTypeSymbols.EncodeError;
                _enumTypes.Add(_jsonEncodeErrorType.Name, _jsonEncodeErrorType);
                _global.TryDeclare(new VariableSymbol(_jsonEncodeErrorType.Name, _jsonEncodeErrorType, true));
            }

            if (mentionsDecode)
            {
                _jsonDecodeErrorKindType = JsonTypeSymbols.DecodeErrorKind;
                _enumTypes.Add(_jsonDecodeErrorKindType.Name, _jsonDecodeErrorKindType);
                _global.TryDeclare(new VariableSymbol(_jsonDecodeErrorKindType.Name, _jsonDecodeErrorKindType, true));
                _jsonDecodeErrorType = JsonTypeSymbols.DecodeError;
                _recordTypes.Add(_jsonDecodeErrorType.Name, _jsonDecodeErrorType);
            }
        }

        // Declarations are added in front so user declarations can refer to them.
        private void DeclareUsedJsonTypes()
        {
            if (_jsonDecodeErrorType is not null)
            {
                _records.Insert(0, new BoundRecordDeclaration(_jsonDecodeErrorType));
                _enums.Insert(0, new BoundEnumDeclaration(_jsonDecodeErrorKindType!));
            }
            if (_jsonEncodeErrorType is not null)
            {
                _enums.Insert(0, new BoundEnumDeclaration(_jsonEncodeErrorType));
            }
        }

        private static bool IsJsonIntrinsicCall(ExpressionSyntax target, out string name)
        {
            name = target is NameExpressionSyntax named ? named.IdentifierToken.Text : string.Empty;
            return JsonIntrinsicNames.Contains(name);
        }

        private BoundExpression BindJsonEncode(CallExpressionSyntax call, NameExpressionSyntax intrinsicName)
        {
            if (call.Arguments.Count != 1)
            {
                BindAndDiscardArguments(call.Arguments);
                Report("COPE-JSON-0004", "'jsonEncode' requires exactly one argument.", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            BoundExpression operand = BindExpression(call.Arguments[0]);
            if (operand.Type == PrimitiveTypeSymbol.Error)
            {
                return new BoundErrorExpression();
            }
            if (!ValidateJsonType(operand.Type, intrinsicName.IdentifierToken))
            {
                return new BoundErrorExpression();
            }
            if (_jsonEncodeErrorType is null)
            {
                throw new InvalidOperationException("Compiler-owned JsonEncodeError was not predeclared.");
            }
            var resultType = new ResultTypeSymbol(PrimitiveTypeSymbol.String, _jsonEncodeErrorType);
            var native = new FunctionSymbol("jsonEncode", [new ParameterSymbol("value", operand.Type)], resultType)
            {
                NativeOperation = MirNativeOperation.JsonEncode,
            };
            return new BoundCallExpression(native, [operand]);
        }

        // jsonDecode(text) without a type argument: the type argument is the schema and must be explicit.
        private BoundExpression ReportJsonDecodeWithoutType(CallExpressionSyntax call, NameExpressionSyntax intrinsicName)
        {
            BindAndDiscardArguments(call.Arguments);
            Report(
                "COPE-JSON-0005",
                $"'{intrinsicName.IdentifierToken.Text}' requires the target type as a type argument, for example '{intrinsicName.IdentifierToken.Text}<Order[]>(text)'.",
                intrinsicName.IdentifierToken);
            return new BoundErrorExpression();
        }

        private BoundExpression? BindJsonDecode(GenericCallExpressionSyntax call)
        {
            if (call.Target is not NameExpressionSyntax { IdentifierToken.Text: "jsonDecode" or "jsonDecodeStrict" } intrinsicName)
            {
                return null;
            }
            string name = intrinsicName.IdentifierToken.Text;
            if (call.TypeArguments.Count != 1 || call.Arguments.Count != 1)
            {
                BindAndDiscardArguments(call.Arguments);
                Report("COPE-JSON-0004", $"'{name}<T>(text)' takes exactly one type argument and one text argument.", intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }
            TypeSymbol target = BindType(call.TypeArguments[0], call.LessToken, "COPE-JSON-0001", "JSON decode target");
            BoundExpression text = BindExpression(call.Arguments[0], PrimitiveTypeSymbol.String);
            if (target == PrimitiveTypeSymbol.Error || text.Type == PrimitiveTypeSymbol.Error)
            {
                return new BoundErrorExpression();
            }
            if (text.Type != PrimitiveTypeSymbol.String)
            {
                Report("COPE-JSON-0004", $"'{name}' decodes a string, not '{text.Type.Name}'.", intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (!ValidateJsonType(target, intrinsicName.IdentifierToken))
            {
                return new BoundErrorExpression();
            }
            if (_jsonDecodeErrorType is null)
            {
                throw new InvalidOperationException("Compiler-owned JsonDecodeError was not predeclared.");
            }
            var resultType = new ResultTypeSymbol(target, _jsonDecodeErrorType);
            var native = new FunctionSymbol(name, [new ParameterSymbol("text", PrimitiveTypeSymbol.String)], resultType)
            {
                NativeOperation = name == "jsonDecode" ? MirNativeOperation.JsonDecode : MirNativeOperation.JsonDecodeStrict,
            };
            return new BoundCallExpression(native, [text]);
        }

        private static bool IsJsonAssetCall(ExpressionSyntax expression)
            => expression is CallExpressionSyntax { Target: NameExpressionSyntax { IdentifierToken.Text: "jsonAsset" } };

        // jsonAsset("file.json") decodes owned data at compile time with the same rules as
        // jsonDecodeStrict, and expands it into ordinary record, enum, array and literal nodes.
        // Nothing JSON-related reaches runtime.
        private BoundExpression BindJsonAsset(CallExpressionSyntax call, TypeSymbol expectedType, bool isSupportedPosition)
        {
            var intrinsicName = (NameExpressionSyntax)call.Target;
            if (!isSupportedPosition)
            {
                Report("COPE-JSON-ASSET-0001", "'jsonAsset' requires an explicitly typed local const initializer.", intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (expectedType == PrimitiveTypeSymbol.Error || !ValidateJsonType(expectedType, intrinsicName.IdentifierToken))
            {
                return new BoundErrorExpression();
            }
            if (FindJsonAssetCollection(expectedType, new HashSet<TypeSymbol>()) is { } collection)
            {
                Report(
                    "COPE-JSON-ASSET-0001",
                    $"'jsonAsset' cannot build '{collection.Name}' yet; compile-time JSON assets support records, enums, Options, arrays and scalars.",
                    intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (call.Arguments.Count != 1
                || call.Arguments[0] is not LiteralExpressionSyntax pathLiteral
                || pathLiteral.LiteralToken.Kind != SyntaxKind.StringToken)
            {
                Report("COPE-JSON-ASSET-0001", "'jsonAsset' requires exactly one string-literal relative path.", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            string authoredPath = (string)pathLiteral.LiteralToken.Value!;
            if (!authoredPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                Report("COPE-JSON-ASSET-0002", $"JSON asset path '{authoredPath}' must end in '.json'.", pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }
            if (_assetResolver is null)
            {
                Report("COPE-JSON-ASSET-0002", "This compilation has no source path, compilation root, and asset source for resolving JSON assets.", pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }
            if (!_assetResolver.TryResolve(authoredPath, out var asset, out string? resolutionError))
            {
                Report("COPE-JSON-ASSET-0002", resolutionError ?? "The JSON asset could not be resolved.", pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }

            if (!IsWellFormedUtf16(asset!.SourceText))
            {
                Report("COPE-JSON-ASSET-0003", $"JSON asset '{asset.NormalizedPath}': InvalidUnicode at $, expected well-formed text.", pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }
            System.Text.Json.JsonDocument document;
            try
            {
                document = System.Text.Json.JsonDocument.Parse(asset.SourceText, new System.Text.Json.JsonDocumentOptions { MaxDepth = int.MaxValue });
            }
            catch (System.Text.Json.JsonException exception)
            {
                Report("COPE-JSON-ASSET-0003", $"JSON asset '{asset!.NormalizedPath}' is not valid JSON: {exception.Message}", pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }
            using (document)
            {
                try
                {
                    return new JsonAssetLowering().Lower(document.RootElement, expectedType, "$", 0);
                }
                catch (JsonAssetFailure failure)
                {
                    Report(
                        "COPE-JSON-ASSET-0003",
                        $"JSON asset '{asset.NormalizedPath}': {failure.Kind} at {failure.Path}, expected {failure.Expected}.",
                        pathLiteral.LiteralToken);
                    return new BoundErrorExpression();
                }
            }
        }

        private static bool IsWellFormedUtf16(string text)
        {
            for (int index = 0; index < text.Length; index++)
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
                if (char.IsLowSurrogate(character))
                {
                    return false;
                }
            }
            return true;
        }

        private static TypeSymbol? FindJsonAssetCollection(TypeSymbol type, HashSet<TypeSymbol> active)
        {
            if (type is MapTypeSymbol or SetTypeSymbol)
            {
                return type;
            }
            if (!active.Add(type))
            {
                return null;
            }
            IEnumerable<TypeSymbol> children = type switch
            {
                ArrayTypeSymbol array => [array.ElementType],
                RecordTypeSymbol record => record.Fields.Select(field => field.Type),
                EnumTypeSymbol enumType => enumType.Cases.SelectMany(enumCase => enumCase.PayloadFields).Select(field => field.Type),
                _ => [],
            };
            return children.Select(child => FindJsonAssetCollection(child, active)).FirstOrDefault(found => found is not null);
        }

        private void BindAndDiscardArguments(IEnumerable<ExpressionSyntax> arguments)
        {
            foreach (ExpressionSyntax argument in arguments)
            {
                _ = BindExpression(argument);
            }
        }

        // Reports the first part of a type that has no JSON mapping. Returns true when the whole type maps.
        private bool ValidateJsonType(TypeSymbol type, SyntaxToken anchor)
        {
            (string Code, string Message)? problem = FindJsonProblem(type, "$", new HashSet<TypeSymbol>());
            if (problem is null)
            {
                return true;
            }
            Report(problem.Value.Code, problem.Value.Message, anchor);
            return false;
        }

        private static (string Code, string Message)? FindJsonProblem(TypeSymbol type, string path, HashSet<TypeSymbol> active)
        {
            if (type == PrimitiveTypeSymbol.Int || type == PrimitiveTypeSymbol.Float || type == PrimitiveTypeSymbol.Number
                || type == PrimitiveTypeSymbol.String || type == PrimitiveTypeSymbol.Boolean)
            {
                return null;
            }
            if (type == PrimitiveTypeSymbol.Long)
            {
                return ("COPE-JSON-0001", $"JSON has no portable form for 'long' at {path}; JSON numbers lose precision past 2^53. Use int, float or string.");
            }
            if (!active.Add(type))
            {
                return null;
            }
            try
            {
                switch (type)
                {
                    case ArrayTypeSymbol array:
                        return FindJsonProblem(array.ElementType, path + "[]", active);
                    case SetTypeSymbol set:
                        if (set.IsMutable)
                        {
                            return ("COPE-JSON-0001", $"'{set.Name}' at {path} is mutable; encode or decode an immutable Set<T>.");
                        }
                        return FindJsonProblem(set.ElementType, path + "[]", active);
                    case MapTypeSymbol map:
                        if (map.IsMutable)
                        {
                            return ("COPE-JSON-0001", $"'{map.Name}' at {path} is mutable; encode or decode an immutable Map<K, V>.");
                        }
                        if (map.KeyType != PrimitiveTypeSymbol.String && map.KeyType != PrimitiveTypeSymbol.Int)
                        {
                            return ("COPE-JSON-0001", $"'{map.Name}' at {path} has no JSON mapping; JSON object keys need Map<string, V> or Map<int, V>.");
                        }
                        return FindJsonProblem(map.ValueType, path + "[key]", active);
                    case OptionTypeSymbol option:
                        if (option.ValueType is OptionTypeSymbol)
                        {
                            return ("COPE-JSON-0003", $"'{option.Name}' at {path} has no JSON mapping; JSON cannot tell Some(None) from None.");
                        }
                        return FindJsonProblem(option.ValueType, path, active);
                    case EnumTypeSymbol enumType:
                        return FindJsonEnumProblem(enumType, path, active);
                    case ClassTypeSymbol or ContributionStreamTypeSymbol:
                        return ("COPE-JSON-0001", $"'{type.Name}' at {path} is not a plain record and has no JSON mapping.");
                    case RecordTypeSymbol record:
                        foreach (RecordFieldSymbol field in record.Fields)
                        {
                            if (!field.IsPublic)
                            {
                                return ("COPE-JSON-0001", $"Private field '{field.Name}' of '{record.Name}' at {path} has no JSON mapping.");
                            }
                            (string Code, string Message)? fieldProblem = FindJsonProblem(field.Type, path + "." + field.Name, active);
                            if (fieldProblem is not null)
                            {
                                return fieldProblem;
                            }
                        }
                        return null;
                    case TypeParameterTypeSymbol:
                        return ("COPE-JSON-0001", $"Type parameter '{type.Name}' at {path} has no JSON mapping; call JSON intrinsics with a concrete type.");
                    default:
                        return ("COPE-JSON-0001", $"'{type.Name}' at {path} has no JSON mapping.");
                }
            }
            finally
            {
                active.Remove(type);
            }
        }

        private static (string Code, string Message)? FindJsonEnumProblem(EnumTypeSymbol enumType, string path, HashSet<TypeSymbol> active)
        {
            foreach (EnumCaseSymbol enumCase in enumType.Cases)
            {
                foreach (EnumPayloadFieldSymbol field in enumCase.PayloadFields)
                {
                    if (field.Name == MirJson.TagKey)
                    {
                        return ("COPE-JSON-0002", $"Payload field '{MirJson.TagKey}' of '{enumType.Name}.{enumCase.Name}' at {path} collides with the JSON tag key.");
                    }
                }
                bool flattened = enumCase.PayloadFields.Count == 1
                    && enumCase.PayloadFields[0].Name == "value"
                    && enumCase.PayloadFields[0].Type is RecordTypeSymbol flattenedRecord
                    && flattenedRecord.Name == enumCase.Name;
                if (flattened && ((RecordTypeSymbol)enumCase.PayloadFields[0].Type).Fields.Any(field => field.Name == MirJson.TagKey))
                {
                    return ("COPE-JSON-0002", $"Field '{MirJson.TagKey}' of union member '{enumCase.Name}' at {path} collides with the JSON tag key.");
                }
                foreach (EnumPayloadFieldSymbol field in enumCase.PayloadFields)
                {
                    (string Code, string Message)? problem = FindJsonProblem(field.Type, path + "." + enumCase.Name + "." + field.Name, active);
                    if (problem is not null)
                    {
                        return problem;
                    }
                }
            }
            return null;
        }
    }
}

/// <summary>The compiler-owned JSON error types: one instance each, shared by all modules and compilations.</summary>
internal static class JsonTypeSymbols
{
    /// <summary>
    /// A reserved record identity outside every module's numbered range (module ranges end below
    /// 1,000,000,000). Unlike Length's, it reaches runtime code, so it stays positive and therefore
    /// a valid part of generated identifiers.
    /// </summary>
    public static readonly RecordTypeId DecodeErrorId = new(1_000_000_001);

    public static EnumTypeSymbol EncodeError { get; } = CreateEncodeError();

    public static EnumTypeSymbol DecodeErrorKind { get; } = CreateDecodeErrorKind();

    public static RecordTypeSymbol DecodeError { get; } = CreateDecodeError();

    private static EnumTypeSymbol CreateEncodeError()
    {
        var encodeError = new EnumTypeSymbol(MirJson.EncodeErrorEnum, "intrinsic:" + MirJson.EncodeErrorEnum);
        encodeError.AddCase(new EnumCaseSymbol(
            MirJson.EncodeErrorCase,
            encodeError,
            [new EnumPayloadFieldSymbol("path", PrimitiveTypeSymbol.String)]));
        return encodeError;
    }

    private static EnumTypeSymbol CreateDecodeErrorKind()
    {
        var kind = new EnumTypeSymbol(MirJson.DecodeErrorKindEnum, "intrinsic:" + MirJson.DecodeErrorKindEnum);
        foreach (string caseName in MirJson.DecodeErrorKinds)
        {
            kind.AddCase(new EnumCaseSymbol(caseName, kind, []));
        }
        return kind;
    }

    private static RecordTypeSymbol CreateDecodeError()
    {
        var record = new RecordTypeSymbol(MirJson.DecodeErrorRecord, DecodeErrorId, "intrinsic:" + MirJson.DecodeErrorRecord);
        record.AddField(new RecordFieldSymbol("kind", new RecordFieldId(record.Id, 0), DecodeErrorKind));
        record.AddField(new RecordFieldSymbol("path", new RecordFieldId(record.Id, 1), PrimitiveTypeSymbol.String));
        record.AddField(new RecordFieldSymbol("expected", new RecordFieldId(record.Id, 2), PrimitiveTypeSymbol.String));
        return record;
    }
}

/// <summary>A compile-time JSON asset failure, in the same terms as a runtime JsonDecodeError.</summary>
internal sealed class JsonAssetFailure(string kind, string path, string expected) : Exception(kind)
{
    public string Kind { get; } = kind;
    public string Path { get; } = path;
    public string Expected { get; } = expected;
}

/// <summary>
/// Lowers one parsed JSON value into bound nodes, applying jsonDecodeStrict's rules. This is a second,
/// independent implementation of the runtime mapping, so the two check each other in tests.
/// </summary>
internal sealed class JsonAssetLowering
{
    public BoundExpression Lower(System.Text.Json.JsonElement value, TypeSymbol type, string path, int depth)
    {
        if (type == PrimitiveTypeSymbol.Int)
        {
            double number = Number(value, path, "int");
            if (number != Math.Floor(number) || number < int.MinValue || number > int.MaxValue)
            {
                throw new JsonAssetFailure("OutOfRange", path, "int");
            }
            return new BoundLiteralExpression((int)number, PrimitiveTypeSymbol.Int);
        }
        if (type == PrimitiveTypeSymbol.Float || type == PrimitiveTypeSymbol.Number)
        {
            return new BoundLiteralExpression(Number(value, path, "float"), type);
        }
        if (type == PrimitiveTypeSymbol.String)
        {
            return new BoundLiteralExpression(Text(value, path, "string"), PrimitiveTypeSymbol.String);
        }
        if (type == PrimitiveTypeSymbol.Boolean)
        {
            return value.ValueKind switch
            {
                System.Text.Json.JsonValueKind.True => new BoundLiteralExpression(true, PrimitiveTypeSymbol.Boolean),
                System.Text.Json.JsonValueKind.False => new BoundLiteralExpression(false, PrimitiveTypeSymbol.Boolean),
                _ => throw new JsonAssetFailure(Mismatch(value), path, "boolean"),
            };
        }
        switch (type)
        {
            case OptionTypeSymbol option:
                if (value.ValueKind is System.Text.Json.JsonValueKind.Undefined or System.Text.Json.JsonValueKind.Null)
                {
                    return new BoundEnumValueExpression(option.NoneCase, []);
                }
                return new BoundEnumValueExpression(option.SomeCase, [Lower(value, option.ValueType, path, depth)]);
            case ArrayTypeSymbol array:
                return LowerArray(value, array, path, depth);
            case RecordTypeSymbol record:
                RequireObject(value, path, record.Name, depth);
                BoundExpression lowered = LowerRecordFields(value, record, path, depth);
                RejectUnknownKeys(value, record.Fields.Select(field => field.Name), path);
                return lowered;
            case EnumTypeSymbol enumType when enumType.Cases.All(enumCase => !enumCase.HasPayload):
                return LowerStringEnum(value, enumType, path);
            case EnumTypeSymbol enumType:
                return LowerTaggedEnum(value, enumType, path, depth);
            default:
                throw new InvalidOperationException($"JSON asset lowering received unsupported type '{type.Name}'.");
        }
    }

    private static string Mismatch(System.Text.Json.JsonElement value) => value.ValueKind switch
    {
        System.Text.Json.JsonValueKind.Undefined => "MissingField",
        System.Text.Json.JsonValueKind.Null => "NullNotAllowed",
        _ => "WrongType",
    };

    private static double Number(System.Text.Json.JsonElement value, string path, string expected)
    {
        if (value.ValueKind != System.Text.Json.JsonValueKind.Number)
        {
            throw new JsonAssetFailure(Mismatch(value), path, expected);
        }
        if (!value.TryGetDouble(out double number) || !double.IsFinite(number))
        {
            throw new JsonAssetFailure("OutOfRange", path, expected);
        }
        return number == 0 ? 0 : number;
    }

    private static string Text(System.Text.Json.JsonElement value, string path, string expected)
    {
        if (value.ValueKind != System.Text.Json.JsonValueKind.String)
        {
            throw new JsonAssetFailure(Mismatch(value), path, expected);
        }
        try
        {
            return value.GetString()!;
        }
        catch (InvalidOperationException)
        {
            throw new JsonAssetFailure("InvalidUnicode", path, expected);
        }
    }

    private static void RequireObject(System.Text.Json.JsonElement value, string path, string expected, int depth)
    {
        if (value.ValueKind != System.Text.Json.JsonValueKind.Object)
        {
            throw new JsonAssetFailure(Mismatch(value), path, expected);
        }
        if (depth > MirJson.MaximumDepth)
        {
            throw new JsonAssetFailure("LimitExceeded", path, expected);
        }
    }

    private BoundExpression LowerArray(System.Text.Json.JsonElement value, ArrayTypeSymbol array, string path, int depth)
    {
        if (value.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            throw new JsonAssetFailure(Mismatch(value), path, array.Name);
        }
        if (depth > MirJson.MaximumDepth || value.GetArrayLength() > MirJson.MaximumElements)
        {
            throw new JsonAssetFailure("LimitExceeded", path, array.Name);
        }
        var elements = new List<BoundExpression>();
        int index = 0;
        foreach (System.Text.Json.JsonElement element in value.EnumerateArray())
        {
            elements.Add(Lower(element, array.ElementType, path + "[" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + "]", depth + 1));
            index++;
        }
        return new BoundArrayExpression(elements, array);
    }

    private BoundExpression LowerRecordFields(System.Text.Json.JsonElement value, RecordTypeSymbol record, string path, int depth)
    {
        var initializers = new List<BoundRecordFieldInitializer>();
        foreach (RecordFieldSymbol field in record.Fields)
        {
            System.Text.Json.JsonElement fieldValue = Get(value, field.Name);
            initializers.Add(new BoundRecordFieldInitializer(field, Lower(fieldValue, field.Type, path + Segment(field.Name), depth + 1)));
        }
        return new BoundRecordConstructionExpression(record, initializers);
    }

    private static BoundExpression LowerStringEnum(System.Text.Json.JsonElement value, EnumTypeSymbol enumType, string path)
    {
        if (value.ValueKind != System.Text.Json.JsonValueKind.String)
        {
            throw new JsonAssetFailure(Mismatch(value), path, enumType.Name);
        }
        string? name = null;
        try
        {
            name = value.GetString();
        }
        catch (InvalidOperationException)
        {
        }
        EnumCaseSymbol enumCase = enumType.Cases.FirstOrDefault(candidate => candidate.Name == name)
            ?? throw new JsonAssetFailure("UnknownCase", path, enumType.Name);
        return new BoundEnumValueExpression(enumCase, []);
    }

    private BoundExpression LowerTaggedEnum(System.Text.Json.JsonElement value, EnumTypeSymbol enumType, string path, int depth)
    {
        RequireObject(value, path, enumType.Name, depth);
        System.Text.Json.JsonElement tag = Get(value, MirJson.TagKey);
        string tagPath = path + Segment(MirJson.TagKey);
        if (tag.ValueKind != System.Text.Json.JsonValueKind.String)
        {
            throw new JsonAssetFailure(Mismatch(tag), tagPath, "string");
        }
        string? name = null;
        try
        {
            name = tag.GetString();
        }
        catch (InvalidOperationException)
        {
        }
        EnumCaseSymbol enumCase = enumType.Cases.FirstOrDefault(candidate => candidate.Name == name)
            ?? throw new JsonAssetFailure("UnknownCase", tagPath, enumType.Name);
        bool flattened = enumCase.PayloadFields.Count == 1
            && enumCase.PayloadFields[0].Name == "value"
            && enumCase.PayloadFields[0].Type is RecordTypeSymbol member
            && member.Name == enumCase.Name;
        if (flattened)
        {
            var record = (RecordTypeSymbol)enumCase.PayloadFields[0].Type;
            BoundExpression payload = LowerRecordFields(value, record, path, depth);
            RejectUnknownKeys(value, record.Fields.Select(field => field.Name).Prepend(MirJson.TagKey), path);
            return new BoundEnumValueExpression(enumCase, [payload]);
        }
        var arguments = new List<BoundExpression>();
        foreach (EnumPayloadFieldSymbol field in enumCase.PayloadFields)
        {
            arguments.Add(Lower(Get(value, field.Name), field.Type, path + Segment(field.Name), depth + 1));
        }
        RejectUnknownKeys(value, enumCase.PayloadFields.Select(field => field.Name).Prepend(MirJson.TagKey), path);
        return new BoundEnumValueExpression(enumCase, arguments);
    }

    // A repeated key takes its last value; a key that is not well-formed Unicode is skipped here and
    // rejected by the strict key check, as at runtime.
    private static System.Text.Json.JsonElement Get(System.Text.Json.JsonElement value, string key)
    {
        System.Text.Json.JsonElement found = default;
        foreach (System.Text.Json.JsonProperty property in value.EnumerateObject())
        {
            bool matches;
            try
            {
                matches = property.NameEquals(key);
            }
            catch (InvalidOperationException)
            {
                matches = false;
            }
            if (matches)
            {
                found = property.Value;
            }
        }
        return found;
    }

    // Keys are checked in ECMAScript property order, so the first unknown key reported is the one
    // jsonDecodeStrict reports.
    private static void RejectUnknownKeys(System.Text.Json.JsonElement value, IEnumerable<string> known, string path)
    {
        var allowed = new HashSet<string>(known, StringComparer.Ordinal);
        var order = new List<string>();
        try
        {
            foreach (System.Text.Json.JsonProperty property in value.EnumerateObject())
            {
                if (!order.Contains(property.Name))
                {
                    order.Add(property.Name);
                }
            }
        }
        catch (InvalidOperationException)
        {
            throw new JsonAssetFailure("InvalidUnicode", path, "string");
        }
        IEnumerable<string> ordered = order.Where(IsArrayIndex)
            .OrderBy(key => ulong.Parse(key, System.Globalization.CultureInfo.InvariantCulture))
            .Concat(order.Where(key => !IsArrayIndex(key)));
        foreach (string key in ordered)
        {
            if (!allowed.Contains(key))
            {
                throw new JsonAssetFailure("UnknownField", path + Segment(key), "no field");
            }
        }
    }

    private static bool IsArrayIndex(string key)
    {
        if (key.Length == 0 || key.Length > 10 || !key.All(char.IsAsciiDigit))
        {
            return false;
        }
        if (key[0] == '0')
        {
            return key.Length == 1;
        }
        return ulong.Parse(key, System.Globalization.CultureInfo.InvariantCulture) <= 4294967294UL;
    }

    private static string Segment(string key)
    {
        bool identifier = key.Length > 0
            && (char.IsAsciiLetter(key[0]) || key[0] is '_' or '$')
            && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '$');
        return identifier ? "." + key : "[" + System.Text.Json.JsonSerializer.Serialize(key) + "]";
    }
}
