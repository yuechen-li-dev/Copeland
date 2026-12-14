namespace Copeland.TS.Mir;

/// <summary>Typed native calls retain ordinary call argument traversal and ordering.</summary>
public enum MirNativeOperation
{
    StringSplit,
    StringIndexOf,
    StringCodeAt,
    StringSlice,
    StringJoin,
    MutableArrayFilled,
    StringFromCode,
    MutableListCreate,
    MutableListAppend,
    MatchCase,
    MatchPayload,
    WebLog,
    WebSleep,
    WebRandomUuid,
    TensorMatMul,
    StringIndexOfFrom,
    ArrayRangeLength,
    ArrayRangeIndex,
    ArrayRangeProvenIndex,
    TensorCsrMatVec,
    CsrCreate,
    CsrStartRow,
    CsrAppend,
    CsrAppendVector,
    CsrAppendScaledInts,
    CsrSeal,
    CsrValid,
    CsrRows,
    CsrVectorCount,
    CsrVectorBase,
    CsrRowStart,
    CsrRowEnd,
    CsrWeight,
    CsrValue,
    ScratchListBegin,
    ScratchListAppend,
    ScratchListRead,
    MapCreate,
    MapSet,
    MapGet,
    MapHas,
    MapSize,
    MapKeys,
    MapValues,
    MapFreeze,
    SetCreate,
    SetAdd,
    SetHas,
    SetSize,
    SetValues,
    SetFreeze,
    SortByKeys,
    GroupByKeys,
    StringAsciiLower,
    StringAsciiUpper,
    StringMatches,
    JsonEncode,
    JsonDecode,
    JsonDecodeStrict,
}

public static class MirNativeOperations
{
    // A lowered view index refers to the backing storage checked at declaration.
    public static bool IsArrayRangeIndex(MirExpression expression)
        => expression is MirCallExpression { NativeOperation: MirNativeOperation.ArrayRangeIndex or MirNativeOperation.ArrayRangeProvenIndex };

    public const string CsrBatchType = "__cope_CsrBatch";

    public static bool IsCsrBatchOperation(MirNativeOperation? operation)
        => operation is >= MirNativeOperation.CsrCreate and <= MirNativeOperation.CsrValue;

    public static bool IsPortableHostOperation(MirNativeOperation? operation)
        => operation is MirNativeOperation.WebLog or MirNativeOperation.WebSleep or MirNativeOperation.WebRandomUuid;

    public static (IReadOnlyList<MirType> Parameters, MirType Result) Signature(MirNativeOperation operation)
    {
        MirType batch = new MirNamedType(CsrBatchType);
        MirType boolean = new MirNamedType("boolean");
        MirType real = new MirNamedType("float");
        MirType text = new MirNamedType("string");
        MirType integer = new MirNamedType("int");
        MirType integerList = new MirMutableArrayType(integer, IsGrowable: true);
        MirType texts = new MirArrayType(text);
        MirType unit = new MirNamedType("void");
        return operation switch
        {
            MirNativeOperation.StringSplit => ([text, text], texts),
            MirNativeOperation.StringIndexOf => ([text, text], integer),
            MirNativeOperation.StringIndexOfFrom => ([text, text, integer], integer),
            MirNativeOperation.StringCodeAt => ([text, integer], integer),
            MirNativeOperation.StringFromCode => ([integer], text),
            MirNativeOperation.StringSlice => ([text, integer, integer], text),
            MirNativeOperation.StringJoin => ([texts, text], text),
            MirNativeOperation.StringAsciiLower or MirNativeOperation.StringAsciiUpper => ([text], text),
            MirNativeOperation.StringMatches => ([text, text], texts),
            MirNativeOperation.ArrayRangeLength or MirNativeOperation.ArrayRangeIndex => ([integer, integer, integer], integer),
            MirNativeOperation.ArrayRangeProvenIndex => ([integer, integer], integer),
            MirNativeOperation.CsrCreate => ([integer, integer, integer, integer], batch),
            MirNativeOperation.CsrStartRow => ([batch], unit),
            MirNativeOperation.CsrAppend => ([batch, integer, real], boolean),
            MirNativeOperation.CsrAppendVector => ([batch, real], unit),
            MirNativeOperation.CsrAppendScaledInts => ([batch, new MirArrayType(integer), integer, integer, integer, real], unit),
            MirNativeOperation.CsrSeal or MirNativeOperation.CsrValid => ([batch], boolean),
            MirNativeOperation.CsrRows or MirNativeOperation.CsrVectorCount => ([batch], integer),
            MirNativeOperation.CsrRowStart or MirNativeOperation.CsrRowEnd or MirNativeOperation.CsrVectorBase => ([batch, integer], integer),
            MirNativeOperation.CsrWeight => ([batch, integer], real),
            MirNativeOperation.CsrValue => ([batch, integer, integer], real),
            MirNativeOperation.ScratchListBegin => ([integerList], integer),
            MirNativeOperation.ScratchListAppend or MirNativeOperation.ScratchListRead => ([integerList, integer, integer], integer),
            MirNativeOperation.WebLog => ([text], unit),
            MirNativeOperation.WebSleep => ([integer], new MirAsyncType(unit)),
            MirNativeOperation.WebRandomUuid => ([], text),
            _ => throw new ArgumentOutOfRangeException(nameof(operation)),
        };
    }

    private static bool IsTensorStorage(MirType type, string element) => type switch
    {
        MirArrayType array => array.ElementType.Identifier == element,
        MirMutableArrayType { IsGrowable: false } array => array.ElementType.Identifier == element,
        _ => false,
    };

    public static bool IsCollectionKeyType(MirType type)
        => type is MirNamedType { Identifier: "int" or "string" or "boolean" };

    private static bool IsValidCollectionOperation(MirNativeOperation operation, MirCallExpression call)
    {
        IReadOnlyList<MirExpression> arguments = call.Arguments;
        MirType? receiver = arguments.Count > 0 ? arguments[0].Type : null;
        return operation switch
        {
            MirNativeOperation.MapCreate => arguments.Count == 0 && call.Type is MirMapType { IsMutable: true } created && IsCollectionKeyType(created.KeyType),
            MirNativeOperation.MapSet => arguments.Count == 3 && receiver is MirMapType { IsMutable: true } map
                && MirTypeFacts.AreEquivalent(arguments[1].Type, map.KeyType) && MirTypeFacts.AreEquivalent(arguments[2].Type, map.ValueType)
                && call.Type.Identifier == "void",
            // The result is the Option<V> enum the binder chose; backends read its representation from the catalog.
            MirNativeOperation.MapGet => arguments.Count == 2 && receiver is MirMapType getMap
                && MirTypeFacts.AreEquivalent(arguments[1].Type, getMap.KeyType) && call.Type is MirNamedType,
            MirNativeOperation.MapHas => arguments.Count == 2 && receiver is MirMapType hasMap
                && MirTypeFacts.AreEquivalent(arguments[1].Type, hasMap.KeyType) && call.Type.Identifier == "boolean",
            MirNativeOperation.MapSize => arguments.Count == 1 && receiver is MirMapType && call.Type.Identifier == "int",
            MirNativeOperation.MapKeys => arguments.Count == 1 && receiver is MirMapType keysMap
                && call.Type is MirArrayType keys && MirTypeFacts.AreEquivalent(keys.ElementType, keysMap.KeyType),
            MirNativeOperation.MapValues => arguments.Count == 1 && receiver is MirMapType valuesMap
                && call.Type is MirArrayType values && MirTypeFacts.AreEquivalent(values.ElementType, valuesMap.ValueType),
            MirNativeOperation.MapFreeze => arguments.Count == 1 && receiver is MirMapType { IsMutable: true } frozen
                && call.Type is MirMapType { IsMutable: false } result
                && MirTypeFacts.AreEquivalent(result.KeyType, frozen.KeyType) && MirTypeFacts.AreEquivalent(result.ValueType, frozen.ValueType),
            MirNativeOperation.SetCreate => arguments.Count == 0 && call.Type is MirSetType { IsMutable: true } createdSet && IsCollectionKeyType(createdSet.ElementType),
            MirNativeOperation.SetAdd => arguments.Count == 2 && receiver is MirSetType { IsMutable: true } set
                && MirTypeFacts.AreEquivalent(arguments[1].Type, set.ElementType) && call.Type.Identifier == "void",
            MirNativeOperation.SetHas => arguments.Count == 2 && receiver is MirSetType hasSet
                && MirTypeFacts.AreEquivalent(arguments[1].Type, hasSet.ElementType) && call.Type.Identifier == "boolean",
            MirNativeOperation.SetSize => arguments.Count == 1 && receiver is MirSetType && call.Type.Identifier == "int",
            MirNativeOperation.SetValues => arguments.Count == 1 && receiver is MirSetType valuesSet
                && call.Type is MirArrayType setValues && MirTypeFacts.AreEquivalent(setValues.ElementType, valuesSet.ElementType),
            MirNativeOperation.SetFreeze => arguments.Count == 1 && receiver is MirSetType { IsMutable: true } frozenSet
                && call.Type is MirSetType { IsMutable: false } frozenResult && MirTypeFacts.AreEquivalent(frozenResult.ElementType, frozenSet.ElementType),
            _ => false,
        };
    }

    public static bool IsValid(MirCallExpression call)
    {
        if (call.NativeOperation is not MirNativeOperation operation || !Enum.IsDefined(operation))
        {
            return false;
        }
        if (operation == MirNativeOperation.TensorMatMul)
        {
            return call.Type is MirArrayType { ElementType.Identifier: "int" }
                && call.Arguments.Count == 5
                && IsTensorStorage(call.Arguments[0].Type, "int")
                && IsTensorStorage(call.Arguments[1].Type, "int")
                && call.Arguments.Skip(2).All(argument => argument.Type.Identifier == "int");
        }
        if (operation == MirNativeOperation.TensorCsrMatVec)
        {
            return call.Type is MirArrayType { ElementType.Identifier: "float" }
                && call.Arguments.Count == 6
                && IsTensorStorage(call.Arguments[0].Type, "int")
                && IsTensorStorage(call.Arguments[1].Type, "int")
                && IsTensorStorage(call.Arguments[2].Type, "float")
                && IsTensorStorage(call.Arguments[3].Type, "float")
                && call.Arguments[4].Type.Identifier == "int"
                && call.Arguments[5].Type.Identifier == "int";
        }
        if (operation == MirNativeOperation.MutableArrayFilled)
        {
            return call.Type is MirMutableArrayType { IsGrowable: false } array && call.Arguments.Count == 2
                && call.Arguments[0].Type.Identifier == "int"
                && MirTypeFacts.AreEquivalent(array.ElementType, call.Arguments[1].Type);
        }
        if (operation == MirNativeOperation.MutableListCreate)
        {
            return call.Type is MirMutableArrayType { IsGrowable: true } && call.Arguments.Count == 0;
        }
        if (operation == MirNativeOperation.MutableListAppend)
        {
            return call.Type.Identifier == "void" && call.Arguments.Count == 2
                && call.Arguments[0].Type is MirMutableArrayType { IsGrowable: true } list
                && MirTypeFacts.AreEquivalent(list.ElementType, call.Arguments[1].Type);
        }
        if (operation is MirNativeOperation.MatchCase or MirNativeOperation.MatchPayload)
        {
            if (call.Arguments.Count != (operation == MirNativeOperation.MatchCase ? 2 : 4)
                || call.Arguments[0].Type is not (MirNamedType or MirResultType)
                || call.Arguments[1] is not MirLiteralExpression { Value: string caseName, Type.Identifier: "string" })
            {
                return false;
            }
            if (call.Arguments[0].Type is MirResultType && caseName is not ("ok" or "err"))
            {
                return false;
            }
            if (operation == MirNativeOperation.MatchCase)
            {
                return call.Type.Identifier == "boolean";
            }
            if (call.Arguments[2] is not MirLiteralExpression { Value: string, Type.Identifier: "string" }
                || call.Arguments[3] is not MirLiteralExpression { Value: int index, Type.Identifier: "int" } || index < 0)
            {
                return false;
            }
            return call.Arguments[0].Type is not MirResultType result
                || index == 0 && MirTypeFacts.AreEquivalent(call.Type, caseName == "ok" ? result.SuccessType : result.ErrorType);
        }
        if (operation is >= MirNativeOperation.MapCreate and <= MirNativeOperation.SetFreeze)
        {
            return IsValidCollectionOperation(operation, call);
        }
        if (operation is MirNativeOperation.JsonEncode or MirNativeOperation.JsonDecode or MirNativeOperation.JsonDecodeStrict)
        {
            return MirJson.IsValidCall(operation, call);
        }
        if (operation == MirNativeOperation.SortByKeys)
        {
            // items, keys (same length), descending, count (-1 for all).
            return call.Arguments.Count == 4
                && call.Arguments[0].Type is MirArrayType sortedItems
                && call.Arguments[1].Type is MirArrayType { ElementType: MirNamedType { Identifier: "int" or "float" or "number" or "string" } }
                && call.Arguments[2].Type.Identifier == "boolean"
                && call.Arguments[3].Type.Identifier == "int"
                && MirTypeFacts.AreEquivalent(call.Type, sortedItems);
        }
        if (operation == MirNativeOperation.GroupByKeys)
        {
            return call.Arguments.Count == 2
                && call.Arguments[0].Type is MirArrayType groupedItems
                && call.Arguments[1].Type is MirArrayType groupKeys && IsCollectionKeyType(groupKeys.ElementType)
                && call.Type is MirMapType { IsMutable: false } groups
                && MirTypeFacts.AreEquivalent(groups.KeyType, groupKeys.ElementType)
                && MirTypeFacts.AreEquivalent(groups.ValueType, groupedItems);
        }
        var signature = Signature(operation);
        return MirTypeFacts.AreEquivalent(call.Type, signature.Result)
            && call.Arguments.Count == signature.Parameters.Count
            && call.Arguments.Select((argument, index) =>
                MirTypeFacts.AreEquivalent(argument.Type, signature.Parameters[index])).All(matches => matches);
    }
}
