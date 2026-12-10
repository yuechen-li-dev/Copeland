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
        var signature = Signature(operation);
        return MirTypeFacts.AreEquivalent(call.Type, signature.Result)
            && call.Arguments.Count == signature.Parameters.Count
            && call.Arguments.Select((argument, index) =>
                MirTypeFacts.AreEquivalent(argument.Type, signature.Parameters[index])).All(matches => matches);
    }
}
