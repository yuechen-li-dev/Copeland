using Copeland.TS.Mir;

namespace Copeland.TS.Backend.JavaScript;

public static partial class JavaScriptBackend
{
    // Match a private output and a pure CSR dot product. Loops with side
    // effects, other reductions, or reads without the decoder proof retain
    // their ordinary emission.
    private static bool TryEmitCsrTiledLoop(JavaScriptTextWriter writer, MirFunction function, int index, GeneratedNames names)
    {
        if (!IsProduction(names) || index < 4 || function.Body[index] is not MirForStatement loop
            || MatchCsrOutput(function.Body, index) is not { } output
            || !names.CsrBuffers.TryGetValue(output.Batch, out CsrBufferNames? storage)
            || !MatchesCsrDotProduct(function, loop, output, names.FixedArrayBounds))
        {
            return false;
        }

        UsesCsrDotTiling.Value = true;
        string rows = JavaScriptIdentifierEncoder.Encode(output.Rows);
        string count = JavaScriptIdentifierEncoder.Encode(output.Count);
        string result = JavaScriptIdentifierEncoder.Encode(output.Result);
        writer.WriteLine($"__cope_native_csrProvenMultiply({storage.Offsets}, {storage.Indices}, {storage.Weights}, {storage.Vectors}, {storage.Columns}, {rows}, {count}, {result});");
        return true;
    }

    private sealed record CsrOutput(string Batch, string Rows, string Count, string Result);

    private static CsrOutput? MatchCsrOutput(IReadOnlyList<MirStatement> statements, int loop)
    {
        if (statements[loop - 4] is not MirVariableDeclarationStatement
                { Local.IsReadOnly: true, Initializer: MirCallExpression { NativeOperation: MirNativeOperation.CsrRows,
                    Arguments: [MirVariableExpression batch] } } rows
            || statements[loop - 3] is not MirVariableDeclarationStatement { Local.IsReadOnly: true } count
            || !IsCsrCall(count.Initializer, MirNativeOperation.CsrVectorCount, batch.Name)
            || statements[loop - 2] is not MirVariableDeclarationStatement { Local.IsReadOnly: true,
                Initializer: MirMutableArrayConstructionExpression { MutableArrayType.ElementType.Identifier: "float",
                    Length: MirBinaryExpression { Operator: "+", Left: MirLiteralExpression { Value: 1 }, Right: var product } } } result
            || !IsBinaryVariables(product, "*", rows.Local.Name, count.Local.Name)
            || statements[loop - 1] is not MirExpressionStatement { Expression: MirMutableArrayElementAssignmentExpression
                { Receiver: MirVariableExpression resultReceiver, Index: MirLiteralExpression { Value: 0 }, Value: var seed } }
            || resultReceiver.Name != result.Local.Name || !IsCsrSeed(seed))
        {
            return null;
        }

        return new CsrOutput(batch.Name, rows.Local.Name, count.Local.Name, result.Local.Name);
    }

    private static bool IsCsrSeed(MirExpression expression)
        => expression is MirLiteralExpression or MirVariableExpression
            or MirNumericConversionExpression { Kind: MirNumericConversionKind.IntToFloat, Operand: MirVariableExpression };

    private static bool MatchesCsrDotProduct(MirFunction function, MirForStatement vectors, CsrOutput output, MirFixedArrayBounds bounds)
    {
        if (MatchCsrCountedLoop(vectors, output.Count) is not { Initializer: MirLiteralExpression { Value: 0 } } vector
            || vectors.BodyStatements is not [
                MirVariableDeclarationStatement { Local.IsReadOnly: true } resultBase,
                MirVariableDeclarationStatement { Local.IsReadOnly: true, Initializer: MirCallExpression vectorBaseCall } vectorBase,
                MirForStatement rows,
            ]
            || !IsBinaryVariables(resultBase.Initializer, "*", vector.Local.Name, output.Rows)
            || !IsCsrCall(vectorBaseCall, MirNativeOperation.CsrVectorBase, output.Batch, vector.Local.Name)
            || MatchCsrCountedLoop(rows, output.Rows) is not { Initializer: MirLiteralExpression { Value: 0 } } row
            || rows.BodyStatements is not [
                MirVariableDeclarationStatement { Local.IsReadOnly: false, Local.Type.Identifier: "float",
                    Initializer: MirLiteralExpression { Value: double zero } } sum,
                MirVariableDeclarationStatement { Local.IsReadOnly: true, Initializer: MirCallExpression rowEnd } end,
                MirForStatement entries,
                MirExpressionStatement { Expression: MirMutableArrayElementAssignmentExpression store },
            ]
            || BitConverter.DoubleToInt64Bits(zero) != 0
            || !IsCsrCall(rowEnd, MirNativeOperation.CsrRowEnd, output.Batch, row.Local.Name)
            || !MatchesCsrStore(store, output.Result, resultBase.Local.Name, row.Local.Name, sum.Local.Name)
            || MatchCsrCountedLoop(entries, end.Local.Name) is not { Initializer: MirCallExpression rowStart } entry
            || !IsCsrCall(rowStart, MirNativeOperation.CsrRowStart, output.Batch, row.Local.Name))
        {
            return false;
        }

        string[] locals = [output.Batch, output.Rows, output.Count, output.Result, vector.Local.Name, resultBase.Local.Name,
            vectorBase.Local.Name, row.Local.Name, sum.Local.Name, end.Local.Name, entry.Local.Name];
        return locals.Distinct(StringComparer.Ordinal).Count() == locals.Length
            && MatchesCsrSum(entries, output.Batch, entry.Local.Name, vectorBase.Local.Name, sum.Local.Name, function, bounds);
    }

    private static bool MatchesCsrStore(MirMutableArrayElementAssignmentExpression store, string result, string start, string row, string sum)
        => IsVariable(store.Receiver, result) && IsVariable(store.Value, sum)
            && store.Index is MirBinaryExpression { Operator: "+", Left: var index, Right: MirLiteralExpression { Value: 1 } }
            && IsBinaryVariables(index, "+", start, row);

    private static bool MatchesCsrSum(MirForStatement entries, string batch, string entry, string vectorBase,
        string sum, MirFunction function, MirFixedArrayBounds bounds)
    {
        return entries.BodyStatements is [MirExpressionStatement { Expression: MirAssignmentExpression
            { Name: var target, Expression: MirBinaryExpression { Operator: "+", Left: var accumulator,
                Right: MirBinaryExpression { Operator: "*", Left: MirCallExpression weight, Right: MirCallExpression value } } } }]
            && target == sum && IsVariable(accumulator, sum)
            && IsCsrCall(weight, MirNativeOperation.CsrWeight, batch, entry)
            && IsCsrCall(value, MirNativeOperation.CsrValue, batch, vectorBase, entry)
            && bounds.IsProven(function, weight) && bounds.IsProven(function, value);
    }

    private static MirVariableDeclarationStatement? MatchCsrCountedLoop(MirForStatement loop, string end)
    {
        if (loop.Initializer is not MirVariableDeclarationStatement { Local.IsReadOnly: false, Local.Type.Identifier: "int" } start
            || loop.Condition is not MirBinaryExpression { Operator: "<", Left: var counter, Right: var limit }
            || !IsVariable(counter, start.Local.Name) || !IsVariable(limit, end)
            || loop.Increment is not MirAssignmentExpression { Name: var target,
                Expression: MirBinaryExpression { Operator: "+", Left: var previous, Right: MirLiteralExpression { Value: 1 } } }
            || target != start.Local.Name || !IsVariable(previous, start.Local.Name))
        {
            return null;
        }

        return start;
    }

    private static bool IsVariable(MirExpression expression, string name)
        => expression is MirVariableExpression variable && variable.Name == name;

    private static bool IsBinaryVariables(MirExpression expression, string op, string left, string right)
        => expression is MirBinaryExpression binary && binary.Operator == op
            && IsVariable(binary.Left, left) && IsVariable(binary.Right, right);

    private static bool IsCsrCall(MirExpression expression, MirNativeOperation operation, params string[] arguments)
        => expression is MirCallExpression call && call.NativeOperation == operation
            && call.Arguments.Count == arguments.Length && MirNativeOperations.IsValid(call)
            && arguments.Select((name, index) => IsVariable(call.Arguments[index], name)).All(value => value);
}
