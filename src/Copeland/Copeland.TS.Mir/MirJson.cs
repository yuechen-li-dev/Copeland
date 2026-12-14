namespace Copeland.TS.Mir;

/// <summary>
/// JSON shape rules shared by MIR validation and both backends (CTS-JSON-M0a).
/// The JSON shape of a value is derived from its MIR type and the program's record and enum
/// declarations; backends must not invent shape facts of their own.
/// </summary>
public static class MirJson
{
    public const string EncodeErrorEnum = "JsonEncodeError";
    public const string EncodeErrorCase = "NonFiniteNumber";
    public const string DecodeErrorRecord = "JsonDecodeError";
    public const string DecodeErrorKindEnum = "JsonDecodeErrorKind";
    public const string TagKey = "kind";

    /// <summary>Maximum nesting of decoded values below the root.</summary>
    public const int MaximumDepth = 64;

    /// <summary>Maximum decode input length in UTF-16 code units.</summary>
    public const int MaximumInputLength = 64 * 1024 * 1024;

    /// <summary>Maximum elements in one decoded array, object map or set.</summary>
    public const int MaximumElements = 1_048_576;

    /// <summary>The JsonDecodeErrorKind cases, in declaration order.</summary>
    public static readonly IReadOnlyList<string> DecodeErrorKinds =
    [
        "Syntax",
        "WrongType",
        "MissingField",
        "NullNotAllowed",
        "OutOfRange",
        "UnknownCase",
        "UnknownField",
        "InvalidUnicode",
        "LimitExceeded",
    ];

    public static bool IsJsonOperation(MirNativeOperation? operation)
        => operation is MirNativeOperation.JsonEncode or MirNativeOperation.JsonDecode or MirNativeOperation.JsonDecodeStrict;

    public static bool IsValidCall(MirNativeOperation operation, MirCallExpression call)
    {
        if (call.Arguments.Count != 1 || call.Type is not MirResultType result)
        {
            return false;
        }
        if (operation == MirNativeOperation.JsonEncode)
        {
            return result.SuccessType.Identifier == "string"
                && result.ErrorType is MirNamedType { Identifier: EncodeErrorEnum };
        }
        return call.Arguments[0].Type.Identifier == "string"
            && result.ErrorType is MirRecordType { DisplayName: DecodeErrorRecord };
    }

    /// <summary>The type a JSON call encodes from or decodes into.</summary>
    public static MirType RootType(MirCallExpression call)
    {
        if (call.NativeOperation == MirNativeOperation.JsonEncode)
        {
            return call.Arguments[0].Type;
        }
        return ((MirResultType)call.Type).SuccessType;
    }

    public static bool IsFloat(MirType type) => type is MirNamedType { Identifier: "float" or "number" };

    public static bool IsScalar(MirType type)
        => type is MirNamedType { Identifier: "boolean" or "int" or "float" or "number" or "string" };

    /// <summary>An enum whose cases all lack payloads is written as its case name.</summary>
    public static bool IsStringEnum(MirEnum definition)
        => !definition.IsOption && definition.Cases.All(candidate => candidate.PayloadFields.Count == 0);

    /// <summary>
    /// A case written as <c>Name(value: Name)</c>, which is exactly what <c>type U = A | B</c> declares,
    /// places the record's fields beside the tag instead of under a "value" key.
    /// </summary>
    public static bool IsFlattenedCase(MirEnumCase enumCase)
        => enumCase.PayloadFields.Count == 1
            && enumCase.PayloadFields[0].Name == "value"
            && enumCase.PayloadFields[0].Type is MirRecordType record
            && record.DisplayName == enumCase.Name;

    /// <summary>
    /// Every non-scalar type reachable from the roots, roots first, then in first-discovery order.
    /// Backends generate one reader or writer per entry and name it by its index.
    /// </summary>
    public static IReadOnlyList<MirType> Reachable(
        IEnumerable<MirType> roots,
        Func<MirRecordTypeId, MirRecordDefinition> lookupRecord,
        Func<string, MirEnum?> lookupEnum)
    {
        var ordered = new List<MirType>();
        var seen = new HashSet<MirType>();
        var pending = new Queue<MirType>();
        foreach (MirType root in roots)
        {
            pending.Enqueue(root);
        }
        while (pending.Count > 0)
        {
            MirType type = pending.Dequeue();
            if (IsScalar(type) || !seen.Add(type))
            {
                continue;
            }
            ordered.Add(type);
            foreach (MirType child in Children(type, lookupRecord, lookupEnum))
            {
                pending.Enqueue(child);
            }
        }
        return ordered;
    }

    private static IEnumerable<MirType> Children(
        MirType type,
        Func<MirRecordTypeId, MirRecordDefinition> lookupRecord,
        Func<string, MirEnum?> lookupEnum)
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
                return lookupRecord(record.RecordTypeId).Fields.Select(field => field.Type);
            case MirNamedType named when lookupEnum(named.Identifier) is MirEnum definition:
                return definition.Cases.SelectMany(enumCase => enumCase.PayloadFields).Select(field => field.Type);
            default:
                return [];
        }
    }

    /// <summary>
    /// Returns a description of the first unsupported part of a type, or null when the whole
    /// reachable type has a JSON mapping. The binder reports user-facing diagnostics; this is the
    /// MIR safety net.
    /// </summary>
    public static string? FindUnsupported(
        MirType root,
        Func<MirRecordTypeId, MirRecordDefinition?> lookupRecord,
        Func<string, MirEnum?> lookupEnum)
    {
        return FindUnsupported(root, "$", lookupRecord, lookupEnum, new HashSet<MirType>());
    }

    private static string? FindUnsupported(
        MirType type,
        string path,
        Func<MirRecordTypeId, MirRecordDefinition?> lookupRecord,
        Func<string, MirEnum?> lookupEnum,
        HashSet<MirType> active)
    {
        if (IsScalar(type))
        {
            return null;
        }
        if (!active.Add(type))
        {
            // Recursion through a supported type is fine; its fields are checked on first visit.
            return null;
        }
        try
        {
            switch (type)
            {
                case MirArrayType array:
                    return FindUnsupported(array.ElementType, path + "[]", lookupRecord, lookupEnum, active);
                case MirSetType { IsMutable: false } set:
                    return FindUnsupported(set.ElementType, path + "[]", lookupRecord, lookupEnum, active);
                case MirMapType { IsMutable: false } map:
                    if (map.KeyType.Identifier is not ("string" or "int"))
                    {
                        return $"{path}: Map keys must be string or int";
                    }
                    return FindUnsupported(map.ValueType, path + "[key]", lookupRecord, lookupEnum, active);
                case MirRecordType recordType:
                {
                    MirRecordDefinition? record = lookupRecord(recordType.RecordTypeId);
                    if (record is null || record.IsClass)
                    {
                        return $"{path}: {recordType.Name} is not a plain record";
                    }
                    foreach (MirRecordFieldDefinition field in record.Fields)
                    {
                        if (!field.IsPublic)
                        {
                            return $"{path}.{field.Name}: private fields have no JSON mapping";
                        }
                        string? problem = FindUnsupported(field.Type, path + "." + field.Name, lookupRecord, lookupEnum, active);
                        if (problem is not null)
                        {
                            return problem;
                        }
                    }
                    return null;
                }
                case MirNamedType named when lookupEnum(named.Identifier) is MirEnum definition:
                    return FindUnsupportedInEnum(definition, path, lookupRecord, lookupEnum, active);
                default:
                    return $"{path}: {type.Name} has no JSON mapping";
            }
        }
        finally
        {
            active.Remove(type);
        }
    }

    private static string? FindUnsupportedInEnum(
        MirEnum definition,
        string path,
        Func<MirRecordTypeId, MirRecordDefinition?> lookupRecord,
        Func<string, MirEnum?> lookupEnum,
        HashSet<MirType> active)
    {
        if (definition.IsOption)
        {
            MirType payload = definition.Cases.Single(candidate => candidate.PayloadFields.Count == 1).PayloadFields[0].Type;
            if (lookupEnum(payload.Identifier) is { IsOption: true })
            {
                return $"{path}: nested Option has no JSON mapping";
            }
            return FindUnsupported(payload, path, lookupRecord, lookupEnum, active);
        }
        foreach (MirEnumCase enumCase in definition.Cases)
        {
            foreach (MirEnumPayloadField field in enumCase.PayloadFields)
            {
                if (field.Name == TagKey)
                {
                    return $"{path}.{enumCase.Name}: payload field '{TagKey}' collides with the JSON tag";
                }
            }
            if (IsFlattenedCase(enumCase) && lookupRecord(((MirRecordType)enumCase.PayloadFields[0].Type).RecordTypeId) is { } flattened
                && flattened.Fields.Any(field => field.Name == TagKey))
            {
                return $"{path}.{enumCase.Name}: record field '{TagKey}' collides with the JSON tag";
            }
            foreach (MirEnumPayloadField field in enumCase.PayloadFields)
            {
                string? problem = FindUnsupported(field.Type, path + "." + enumCase.Name + "." + field.Name, lookupRecord, lookupEnum, active);
                if (problem is not null)
                {
                    return problem;
                }
            }
        }
        return null;
    }
}
