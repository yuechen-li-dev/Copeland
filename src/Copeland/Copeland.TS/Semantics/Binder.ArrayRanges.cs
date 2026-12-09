using Copeland.TS.Mir;
using Copeland.TS.Semantics.Bound;
using Copeland.TS.Syntax;

namespace Copeland.TS.Semantics;

public static partial class Binder
{
    private sealed partial class BinderImpl
    {
        private sealed record ArrayRangeBinding(
            FunctionSymbol Owner, VariableSymbol Storage, VariableSymbol Start, VariableSymbol Length, int? KnownLength);

        private sealed record IntegerLoopRange(int Start, BoundExpression End);

        private readonly Dictionary<VariableSymbol, ArrayRangeBinding> _arrayRanges = [];
        private readonly Dictionary<VariableSymbol, IntegerLoopRange> _integerLoopRanges = [];

        private VariableSymbol RangeTemporary(SyntaxToken anchor, string part, TypeSymbol type, bool readOnly = true)
            => new(TemporarySourceName("range_" + part, anchor.Position), type, readOnly);

        private BoundStatement BindIntegerRangeLoop(ForOfStatementSyntax loop, RangeExpressionSyntax range)
        {
            BoundExpression start = BindExpression(range.Start, PrimitiveTypeSymbol.Int);
            BoundExpression end = BindExpression(range.End, PrimitiveTypeSymbol.Int);
            if (!CheckIntegerRange(range, start, end))
            {
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            if (loop.DeclarationKeyword.Kind != SyntaxKind.ConstKeyword)
            {
                Report("COPE-RANGE-0002", "Integer range loops require a const iteration variable.", loop.DeclarationKeyword);
            }

            VariableSymbol lower = RangeTemporary(range.OperatorToken, "lower", PrimitiveTypeSymbol.Int);
            VariableSymbol upper = RangeTemporary(range.OperatorToken, "upper", PrimitiveTypeSymbol.Int);
            VariableSymbol counter = RangeTemporary(range.OperatorToken, "counter", PrimitiveTypeSymbol.Int, readOnly: false);
            var counterValue = new BoundVariableExpression(counter);
            var iteration = new VariableSymbol(loop.Identifier.Text, PrimitiveTypeSymbol.Int, isReadOnly: true);

            Scope previous = _scope;
            _scope = new Scope(previous);
            _scope.TryDeclare(iteration);
            _loopDepth++;
            if (start is BoundLiteralExpression { Value: int first })
            {
                _integerLoopRanges.Add(iteration, new IntegerLoopRange(first, end));
            }

            BoundStatement body;
            try
            {
                body = BindStatement(loop.Body);
            }
            finally
            {
                _integerLoopRanges.Remove(iteration);
                _loopDepth--;
                _scope = previous;
            }

            var condition = new BoundBinaryExpression(counterValue, SyntaxKind.LessToken,
                new BoundVariableExpression(upper), PrimitiveTypeSymbol.Boolean);
            var increment = new BoundAssignmentExpression(counter,
                new BoundBinaryExpression(counterValue, SyntaxKind.PlusToken,
                    new BoundLiteralExpression(1, PrimitiveTypeSymbol.Int), PrimitiveTypeSymbol.Int));
            var iterationBody = new BoundBlockStatement([new BoundVariableDeclaration(iteration, counterValue), body]);
            return new BoundBlockStatement([
                new BoundVariableDeclaration(lower, start),
                new BoundVariableDeclaration(upper, end),
                new BoundForStatement(new BoundVariableDeclaration(counter, new BoundVariableExpression(lower)),
                    condition, increment, iterationBody),
            ]);
        }

        private BoundStatement BindLocalArrayRange(
            VariableDeclarationStatementSyntax declaration, IndexExpressionSyntax slice, RangeExpressionSyntax range)
        {
            if (_currentFunction is not { IsAsync: false, IsGenerator: false } owner
                || _batchContexts.Count != 0
                || declaration.Keyword.Kind != SyntaxKind.ConstKeyword || declaration.Type is not null)
            {
                Report("COPE-RANGE-0003", "Declare an array range with a local inferred const in a synchronous function.", declaration.Identifier);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            BoundExpression array = BindExpression(slice.Target);
            BoundExpression start = BindExpression(range.Start, PrimitiveTypeSymbol.Int);
            BoundExpression end = BindExpression(range.End, PrimitiveTypeSymbol.Int);
            if (!CheckIntegerRange(range, start, end) || array.Type == PrimitiveTypeSymbol.Error)
            {
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            if (array.Type is not (ArrayTypeSymbol or MutableArrayTypeSymbol { IsGrowable: false }))
            {
                Report("COPE-RANGE-0004", "Array ranges require an immutable array or a fixed MutableArray.", slice.OpenBracketToken);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            var name = new VariableSymbol(declaration.Identifier.Text, array.Type, isReadOnly: true);
            if (!_scope.TryDeclare(name))
            {
                Report("COPE-BIND-0002", $"Duplicate declaration '{name.Name}'.", declaration.Identifier);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            VariableSymbol storage = RangeTemporary(range.OperatorToken, "array", array.Type);
            VariableSymbol lower = RangeTemporary(range.OperatorToken, "start", PrimitiveTypeSymbol.Int);
            VariableSymbol upper = RangeTemporary(range.OperatorToken, "end", PrimitiveTypeSymbol.Int);
            VariableSymbol length = RangeTemporary(range.OperatorToken, "length", PrimitiveTypeSymbol.Int);
            var storageValue = new BoundVariableExpression(storage);
            BoundExpression arrayLength = array.Type is MutableArrayTypeSymbol
                ? new BoundMutableArrayLengthExpression(storageValue)
                : new BoundArrayLengthExpression(storageValue);
            BoundExpression checkedLength = BindNativeIntrinsic(MirNativeOperation.ArrayRangeLength, PrimitiveTypeSymbol.Int,
                arrayLength, new BoundVariableExpression(lower), new BoundVariableExpression(upper));
            _arrayRanges.Add(name, new ArrayRangeBinding(owner, storage, lower, length, KnownRangeLength(start, end)));
            return new BoundBlockStatement([
                new BoundVariableDeclaration(storage, array),
                new BoundVariableDeclaration(lower, start),
                new BoundVariableDeclaration(upper, end),
                new BoundVariableDeclaration(length, checkedLength),
            ]);
        }

        private bool CheckIntegerRange(RangeExpressionSyntax range, BoundExpression start, BoundExpression end)
        {
            if (start.Type == PrimitiveTypeSymbol.Int && end.Type == PrimitiveTypeSymbol.Int)
            {
                return true;
            }
            if (start.Type != PrimitiveTypeSymbol.Error && end.Type != PrimitiveTypeSymbol.Error)
            {
                Report("COPE-RANGE-0001", "Range endpoints must have type int.", range.OperatorToken);
            }
            return false;
        }

        private bool TryGetArrayRange(ExpressionSyntax expression, out ArrayRangeBinding range)
        {
            if (expression is NameExpressionSyntax name && _scope.TryLookup(name.IdentifierToken.Text, out Symbol? symbol)
                && symbol is VariableSymbol variable && _arrayRanges.TryGetValue(variable, out ArrayRangeBinding? result)
                && ReferenceEquals(result.Owner, _currentFunction) && _batchContexts.Count == 0)
            {
                range = result;
                return true;
            }
            range = null!;
            return false;
        }

        private BoundExpression BindArrayRangeIndex(IndexExpressionSyntax syntax, ArrayRangeBinding range, AssignmentExpressionSyntax? assignment = null)
        {
            if (syntax.Index is RangeExpressionSyntax)
            {
                Report("COPE-RANGE-0005", "Index an array range with an int. Create new ranges from the backing array.", syntax.OpenBracketToken);
                return new BoundErrorExpression();
            }

            BoundExpression index = BindExpression(syntax.Index, PrimitiveTypeSymbol.Int);
            if (index.Type != PrimitiveTypeSymbol.Int)
            {
                if (index.Type != PrimitiveTypeSymbol.Error)
                {
                    Report("COPE-ARRAY-0002", "Array range indexes must have type int.", syntax.OpenBracketToken);
                }
                return new BoundErrorExpression();
            }

            var start = new BoundVariableExpression(range.Start);
            BoundExpression position = IsProvenRangeIndex(index, range)
                ? BindNativeIntrinsic(MirNativeOperation.ArrayRangeProvenIndex, PrimitiveTypeSymbol.Int, start, index)
                : BindNativeIntrinsic(MirNativeOperation.ArrayRangeIndex, PrimitiveTypeSymbol.Int, start,
                    new BoundVariableExpression(range.Length), index);
            var storage = new BoundVariableExpression(range.Storage);
            if (assignment is null)
            {
                return storage.Type is MutableArrayTypeSymbol mutable
                    ? new BoundMutableArrayElementAccessExpression(storage, position, mutable)
                    : new BoundArrayElementAccessExpression(storage, position, (ArrayTypeSymbol)storage.Type);
            }
            if (storage.Type is not MutableArrayTypeSymbol destination)
            {
                Report("COPE-ARRAY-0004", "An array range over an immutable array does not permit indexed assignment.", assignment.EqualsToken);
                return new BoundErrorExpression();
            }
            if (assignment.EqualsToken.Kind != SyntaxKind.EqualsToken)
            {
                Report("COPE-MUTATION-0001", "Range elements require explicit indexed assignment.", assignment.EqualsToken);
                return new BoundErrorExpression();
            }
            BoundExpression value = BindExpression(assignment.Right, destination.ElementType);
            if (!IsAssignable(destination.ElementType, value.Type))
            {
                ReportTypeMismatch("COPE-TYPE-0001", destination.ElementType, value.Type, assignment.EqualsToken);
                return new BoundErrorExpression();
            }
            return new BoundMutableArrayElementAssignmentExpression(storage, position, value, destination);
        }

        private static int? KnownRangeLength(BoundExpression start, BoundExpression end)
        {
            if (start is BoundLiteralExpression { Value: int first }
                && end is BoundLiteralExpression { Value: int last }
                && (long)last - first is >= 0 and <= int.MaxValue)
            {
                return last - first;
            }
            if (start is BoundVariableExpression { Variable.IsReadOnly: true } baseValue
                && end is BoundBinaryExpression { OperatorKind: SyntaxKind.PlusToken, Left: BoundVariableExpression other,
                    Right: BoundLiteralExpression { Value: int count and >= 0 } }
                && ReferenceEquals(baseValue.Variable, other.Variable))
            {
                // The range check rejects wrapped end points.
                return count;
            }
            return null;
        }

        private bool IsProvenRangeIndex(BoundExpression index, ArrayRangeBinding range)
        {
            if (index is BoundLiteralExpression { Value: int constant })
            {
                return constant >= 0 && constant < range.KnownLength;
            }

            int offset = 0;
            if (index is BoundBinaryExpression { OperatorKind: SyntaxKind.PlusToken, Right: BoundLiteralExpression { Value: int delta } } sum)
            {
                index = sum.Left;
                offset = delta;
            }
            if (index is not BoundVariableExpression variable
                || !_integerLoopRanges.TryGetValue(variable.Variable, out IntegerLoopRange? loop)
                || (long)loop.Start + offset < 0)
            {
                return false;
            }
            if (loop.End is BoundLiteralExpression { Value: int end } && range.KnownLength is int length)
            {
                return (long)end + offset <= length;
            }
            return offset == 0 && loop.End is BoundVariableExpression limit && ReferenceEquals(limit.Variable, range.Length);
        }
    }
}