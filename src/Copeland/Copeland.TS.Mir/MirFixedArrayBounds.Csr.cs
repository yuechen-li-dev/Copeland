namespace Copeland.TS.Mir;

public sealed partial class MirFixedArrayBounds
{
    internal IReadOnlySet<string> GetCsrBufferParameters(MirFunction function)
    {
        var eligible = function.Parameters
            .Where(parameter => parameter.Type.Identifier == MirNativeOperations.CsrBatchType
                && function.Locals.All(local => local.Name != parameter.Name))
            .Select(parameter => parameter.Name)
            .ToHashSet(StringComparer.Ordinal);
        if (eligible.Count == 0 || GetProof(function) is not { } proof)
        {
            eligible.Clear();
            return eligible;
        }

        eligible.IntersectWith(proof.ArrayBounds.Where(item => item.Value.Proven == Bounds.InBounds
            && item.Key is MirCallExpression call && MirNativeOperations.IsCsrBatchOperation(call.NativeOperation))
            .Select(item => ((MirCallExpression)item.Key).Arguments[0])
            .OfType<MirVariableExpression>()
            .Select(variable => variable.Name));
        return eligible;
    }

    private enum CsrDimension { Entries, Vectors, Rows }
    private readonly record struct CsrLimit(Binding Batch, CsrDimension Dimension);

    private sealed partial class Analysis
    {
        private CsrLimit? EstablishCsrLimit(MirExpression expression, State state)
        {
            if (expression is not MirCallExpression call || !MirNativeOperations.IsValid(call)
                || call.NativeOperation is not (MirNativeOperation.CsrRowEnd or MirNativeOperation.CsrVectorCount or MirNativeOperation.CsrRows)
                || GetStableCsrOwner(call.Arguments[0], state) is not { } owner)
            {
                return null;
            }

            // The extent can only be issued after sealing. A sealed batch never
            // changes its private offsets, column indices, or buffer lengths.
            return new CsrLimit(owner, call.NativeOperation switch
            {
                MirNativeOperation.CsrRowEnd => CsrDimension.Entries,
                MirNativeOperation.CsrVectorCount => CsrDimension.Vectors,
                _ => CsrDimension.Rows,
            });
        }

        private Binding? GetStableCsrOwner(MirExpression expression, State state)
            => expression is MirVariableExpression variable && !_assigned.Contains(variable.Name)
                ? FindBinding(variable.Name, state)
                : null;

        private Binding? GetCsrVectorBaseOwner(MirExpression expression, State state)
            => expression is MirCallExpression { NativeOperation: MirNativeOperation.CsrVectorBase } call
                && MirNativeOperations.IsValid(call) ? GetStableCsrOwner(call.Arguments[0], state) : null;

        private void VisitCsrRead(MirCallExpression call, State state)
        {
            bool value = call.NativeOperation == MirNativeOperation.CsrValue;
            bool offset = call.NativeOperation is MirNativeOperation.CsrRowStart or MirNativeOperation.CsrRowEnd;
            bool vectorBase = call.NativeOperation == MirNativeOperation.CsrVectorBase;
            if (!value && !offset && !vectorBase && call.NativeOperation != MirNativeOperation.CsrWeight)
            {
                return;
            }

            var owner = GetStableCsrOwner(call.Arguments[0], state);
            var dimension = offset ? CsrDimension.Rows : vectorBase ? CsrDimension.Vectors : CsrDimension.Entries;
            bool proven = owner is not null
                && IsCsrIndex(call.Arguments[^1], new CsrLimit(owner, dimension), state)
                && (!value || call.Arguments[1] is MirVariableExpression vector
                    && !_assigned.Contains(vector.Name) && FindBinding(vector.Name, state)?.CsrVectorBaseOwner == owner);
            RecordAccess(call, proven ? Bounds.InBounds : Bounds.None);
        }

        private static bool IsCsrIndex(MirExpression index, CsrLimit expected, State state)
        {
            Range range = GetRange(index, state);
            return range.IsIntegral && range.Minimum is >= 0
                && range.ExclusiveUpper is { Offset: <= 0, Variable.CsrUpperBound: { } bound }
                && bound == expected;
        }
    }
}
