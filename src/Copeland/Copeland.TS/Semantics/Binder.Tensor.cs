using Copeland.TS.Mir;
using Copeland.TS.Semantics.Bound;
using Copeland.TS.Syntax;

namespace Copeland.TS.Semantics;

public static partial class Binder
{
    private sealed partial class BinderImpl
    {
        private BoundExpression BindTensorMatMul(CallExpressionSyntax call, MemberAccessExpressionSyntax member)
        {
            if (call.Arguments.Count != 5)
            {
                return Fail("COPE-TENSOR-0001", "Tensor.MatMul expects left, right, rows, inner, and columns.", member.NameToken);
            }

            var resultType = new ArrayTypeSymbol(PrimitiveTypeSymbol.Int);
            BoundExpression[] arguments = call.Arguments.Select((argument, index) =>
                BindExpression(argument, index < 2 ? resultType : PrimitiveTypeSymbol.Int)).ToArray();
            if (arguments.Any(argument => argument.Type == PrimitiveTypeSymbol.Error))
            {
                return new BoundErrorExpression();
            }

            for (int index = 0; index < 2; index++)
            {
                TypeSymbol? element = arguments[index].Type switch
                {
                    ArrayTypeSymbol array => array.ElementType,
                    MutableArrayTypeSymbol { IsGrowable: false } array => array.ElementType,
                    _ => null,
                };
                if (element != PrimitiveTypeSymbol.Int)
                {
                    return Fail("COPE-TENSOR-0002", "Tensor.MatMul operands must be int[] or MutableArray<int>.",
                        InferenceAnchor(call.Arguments[index]));
                }
            }

            for (int index = 2; index < arguments.Length; index++)
            {
                if (arguments[index].Type != PrimitiveTypeSymbol.Int)
                {
                    ReportTypeMismatch("COPE-TYPE-0005", PrimitiveTypeSymbol.Int, arguments[index].Type,
                        InferenceAnchor(call.Arguments[index]));
                    return new BoundErrorExpression();
                }
                if (TensorIntLiteral(arguments[index]) is < 0)
                {
                    return Fail("COPE-TENSOR-0003", "Tensor.MatMul dimensions must be nonnegative.",
                        InferenceAnchor(call.Arguments[index]));
                }
            }

            int? rows = TensorIntLiteral(arguments[2]);
            int? inner = TensorIntLiteral(arguments[3]);
            int? columns = TensorIntLiteral(arguments[4]);
            long? leftLength = (long?)rows * inner;
            long? rightLength = (long?)inner * columns;
            if (leftLength > int.MaxValue || rightLength > int.MaxValue || (long?)rows * columns > int.MaxValue)
            {
                return Fail("COPE-TENSOR-0003", "Tensor.MatMul shape exceeds the int array length limit.", member.NameToken);
            }

            if (!CheckTensorStorage(arguments[0], leftLength, call.Arguments[0])
                || !CheckTensorStorage(arguments[1], rightLength, call.Arguments[1]))
            {
                return new BoundErrorExpression();
            }

            var function = new FunctionSymbol("Tensor.MatMul",
                [
                    new ParameterSymbol("left", arguments[0].Type),
                    new ParameterSymbol("right", arguments[1].Type),
                    new ParameterSymbol("rows", PrimitiveTypeSymbol.Int),
                    new ParameterSymbol("inner", PrimitiveTypeSymbol.Int),
                    new ParameterSymbol("columns", PrimitiveTypeSymbol.Int),
                ], resultType)
            {
                NativeOperation = MirNativeOperation.TensorMatMul,
            };
            return new BoundCallExpression(function, arguments);
        }

        private BoundExpression BindTensorCsrMatVec(CallExpressionSyntax call, MemberAccessExpressionSyntax member)
        {
            if (call.Arguments.Count != 6)
            {
                return Fail("COPE-TENSOR-0001",
                    "Tensor.CsrMatVec expects rowOffsets, columnIndices, values, vectors, columns, and vectorCount.", member.NameToken);
            }

            var indexArray = new ArrayTypeSymbol(PrimitiveTypeSymbol.Int);
            var floatArray = new ArrayTypeSymbol(PrimitiveTypeSymbol.Float);
            (string Name, TypeSymbol Type)[] parameters =
            [
                ("rowOffsets", indexArray), ("columnIndices", indexArray),
                ("values", floatArray), ("vectors", floatArray),
                ("columns", PrimitiveTypeSymbol.Int), ("vectorCount", PrimitiveTypeSymbol.Int),
            ];
            var arguments = new BoundExpression[parameters.Length];
            for (int index = 0; index < arguments.Length; index++)
            {
                ExpressionSyntax syntax = call.Arguments[index];
                TypeSymbol expected = parameters[index].Type;
                BoundExpression argument = BindExpression(syntax, expected);
                if (argument.Type == PrimitiveTypeSymbol.Error)
                {
                    return new BoundErrorExpression();
                }

                if (expected is ArrayTypeSymbol array)
                {
                    TypeSymbol? element = argument.Type switch
                    {
                        ArrayTypeSymbol readOnly => readOnly.ElementType,
                        MutableArrayTypeSymbol { IsGrowable: false } mutable => mutable.ElementType,
                        _ => null,
                    };
                    if (element != array.ElementType)
                    {
                        string message = index < 2
                            ? "Tensor.CsrMatVec row offsets and column indices must be int[] or MutableArray<int>."
                            : "Tensor.CsrMatVec values and vectors must be float[] or MutableArray<float>.";
                        return Fail("COPE-TENSOR-0002", message, InferenceAnchor(syntax));
                    }
                }
                else if (argument.Type != PrimitiveTypeSymbol.Int)
                {
                    ReportTypeMismatch("COPE-TYPE-0005", PrimitiveTypeSymbol.Int, argument.Type, InferenceAnchor(syntax));
                    return new BoundErrorExpression();
                }
                else if (TensorIntLiteral(argument) is < 0)
                {
                    return Fail("COPE-TENSOR-0003", "Tensor.CsrMatVec dimensions must be nonnegative.", InferenceAnchor(syntax));
                }

                arguments[index] = argument;
            }

            var function = new FunctionSymbol("Tensor.CsrMatVec",
                parameters.Select((parameter, index) => new ParameterSymbol(parameter.Name, arguments[index].Type)).ToArray(),
                floatArray)
            {
                NativeOperation = MirNativeOperation.TensorCsrMatVec,
            };
            return new BoundCallExpression(function, arguments);
        }

        private bool CheckTensorStorage(BoundExpression storage, long? expectedLength, ExpressionSyntax syntax)
        {
            int? length = storage switch
            {
                BoundArrayExpression { DeferredCounts: null or { Count: 0 } } array => array.Length,
                BoundMutableArrayConstructionExpression array => TensorIntLiteral(array.Length),
                _ => null,
            };
            if (length is int actual && expectedLength is long expected && actual != expected)
            {
                Report("COPE-TENSOR-0004", $"Tensor.MatMul shape requires {expected} elements, but the array has {actual}.",
                    InferenceAnchor(syntax));
                return false;
            }
            return true;
        }

        private static int? TensorIntLiteral(BoundExpression expression) => expression switch
        {
            BoundLiteralExpression { Value: int value } => value,
            BoundUnaryExpression { OperatorKind: SyntaxKind.MinusToken, Operand: BoundLiteralExpression { Value: int magnitude } }
                => unchecked(-magnitude),
            _ => null,
        };
    }
}
