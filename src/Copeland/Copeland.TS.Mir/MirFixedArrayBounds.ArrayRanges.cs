namespace Copeland.TS.Mir;

public sealed partial class MirFixedArrayBounds
{
    private sealed partial class Analysis
    {
        private Limit? StableScalarAlias(MirExpression expression, State state)
        {
            if (expression is MirCallExpression { NativeOperation: MirNativeOperation.ArrayRangeLength } view
                && MirNativeOperations.IsValid(view)
                && StableLimit(view.Arguments[1], state) is { } start
                && StableLimit(view.Arguments[2], state) is { } end)
            {
                // Each successful validation gives this interval the same length, even on different arrays.
                var endpoints = new ViewEndpoints(start, end);
                if (!_viewLengths.TryGetValue(endpoints, out Binding? length))
                {
                    length = new Binding();
                    _viewLengths.Add(endpoints, length);
                }
                return new Limit(length, 0);
            }
            return expression is MirVariableExpression or MirLiteralExpression ? StableLimit(expression, state) : null;
        }

        private void VisitRelativeIndex(MirCallExpression call, State state)
        {
            // Emission can omit the length operand only when reading it has no effects.
            MirExpression length = call.Arguments[1];
            Range range = GetRange(call.Arguments[2], state);
            bool proven = length is MirVariableExpression or MirLiteralExpression
                && StableLimit(length, state) is { } limit
                && range.IsIntegral
                && range.Minimum is >= 0
                && range.ExclusiveUpper is { } upper
                && Fits(upper, limit);
            RecordAccess(call, proven ? Bounds.InBounds : Bounds.None);
        }
    }
}
