using Copeland.TS.Mir;
using Copeland.TS.Semantics.Bound;
using Copeland.TS.Syntax;

namespace Copeland.TS.Semantics;

public static partial class Binder
{
    private sealed partial class BinderImpl
    {
        private static MirNativeOperation? CsrOperation(string name)
            => Enum.TryParse(name, out MirNativeOperation operation)
                && operation.ToString() == name && MirNativeOperations.IsCsrBatchOperation(operation)
                ? operation
                : null;

        private BoundExpression BindCsrBatch(CallExpressionSyntax call, MemberAccessExpressionSyntax member, MirNativeOperation operation)
        {
            var (parameters, result) = MirNativeOperations.Signature(operation);
            if (call.Arguments.Count != parameters.Count)
            {
                return Fail("COPE-TENSOR-0001", $"Tensor.{operation} expects {parameters.Count} arguments.", member.NameToken);
            }

            var arguments = new BoundExpression[parameters.Count];
            var symbols = new ParameterSymbol[parameters.Count];
            for (int index = 0; index < parameters.Count; index++)
            {
                TypeSymbol expected = CsrOperandType(parameters[index]);
                ExpressionSyntax syntax = call.Arguments[index];
                BoundExpression argument = BindExpression(syntax, expected);
                if (argument.Type == PrimitiveTypeSymbol.Error)
                {
                    return new BoundErrorExpression();
                }
                if (!TypeFacts.AreEquivalent(expected, argument.Type))
                {
                    ReportTypeMismatch("COPE-TYPE-0005", expected, argument.Type, InferenceAnchor(syntax));
                    return new BoundErrorExpression();
                }
                arguments[index] = argument;
                symbols[index] = new ParameterSymbol($"arg{index}", expected);
            }

            var function = new FunctionSymbol($"Tensor.{operation}", symbols, CsrOperandType(result))
            {
                NativeOperation = operation,
            };
            return new BoundCallExpression(function, arguments);
        }

        private static TypeSymbol CsrOperandType(MirType type) => type switch
        {
            MirArrayType { ElementType.Identifier: "int" } => new ArrayTypeSymbol(PrimitiveTypeSymbol.Int),
            MirType { Identifier: MirNativeOperations.CsrBatchType } => PrimitiveTypeSymbol.CsrBatch,
            MirType { Identifier: "int" } => PrimitiveTypeSymbol.Int,
            MirType { Identifier: "float" } => PrimitiveTypeSymbol.Float,
            MirType { Identifier: "boolean" } => PrimitiveTypeSymbol.Boolean,
            MirType { Identifier: "void" } => PrimitiveTypeSymbol.Void,
            _ => throw new InvalidOperationException("Unexpected CSR operand."),
        };
    }
}
