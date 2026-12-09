namespace Copeland.TS.Mir;

public sealed partial class MirFixedArrayBounds
{
    private sealed partial class Analysis
    {
        private readonly Dictionary<Binding, int> _moduloInvariants = [];
        private readonly Dictionary<MirBinaryExpression, bool> _maskedRemainders = new(ReferenceEqualityComparer.Instance);
        public bool ModuloProofFailed { get; private set; }

        private static Range ModuloRange(int modulus) => new(0, new Limit(null, modulus));

        private static bool IsWithinModulus(Range range, int modulus)
            => range.Minimum is >= 0 && range.ExclusiveUpper is { Variable: null } upper && upper.Offset <= modulus;

        private List<(Binding Binding, int Modulus)> AssumeModuloInvariants(
            MirWhileStatement loop, List<string> writes, State outer, State body)
        {
            var candidates = new List<(Binding Binding, int Modulus)>();
            if (!_inferModuloLoops)
            {
                return candidates;
            }

            foreach (MirStatement statement in loop.BodyStatements)
            {
                if (statement is not MirExpressionStatement
                    {
                        Expression: MirAssignmentExpression
                        {
                            Name: var name, Expression: MirBinaryExpression
                            {
                                Operator: "%", Type.Identifier: "int",
                                Right: MirLiteralExpression { Value: int modulus },
                            },
                        },
                    }
                    || !int.IsPow2(modulus) || writes.Count(write => write == name) != 1
                    || !outer.Bindings.TryGetValue(name, out Binding? binding)
                    || !IsWithinModulus(outer.Ranges.GetValueOrDefault(binding), modulus)
                    || !_moduloInvariants.TryAdd(binding, modulus))
                {
                    continue;
                }

                // Propose the entry interval, then verify that the only update preserves it.
                // If the transfer fails, the caller discards this analysis and runs without the assumption.
                body.Ranges[binding] = ModuloRange(modulus);
                candidates.Add((binding, modulus));
            }
            return candidates;
        }

        private void RecordRemainder(MirBinaryExpression binary, State state)
        {
            if (binary is not { Operator: "%", Type.Identifier: "int", Right: MirLiteralExpression { Value: int modulus } }
                || !int.IsPow2(modulus))
            {
                return;
            }
            bool nonnegative = GetRange(binary.Left, state).Minimum is >= 0;
            // Lowering may reuse a MIR node on multiple paths. Every visit must prove the sign.
            _maskedRemainders[binary] = nonnegative && _maskedRemainders.GetValueOrDefault(binary, true);
        }

        private static Range NonnegativeArithmeticRange(MirBinaryExpression arithmetic, State state)
        {
            Range left = GetRange(arithmetic.Left, state);
            Range right = GetRange(arithmetic.Right, state);
            if (left.Minimum is not int minLeft || minLeft < 0 || left.ExclusiveUpper is not { Variable: null } maxLeft
                || right.Minimum is not int minRight || minRight < 0 || right.ExclusiveUpper is not { Variable: null } maxRight)
            {
                return default;
            }
            long maximum = arithmetic.Operator == "+"
                ? (long)maxLeft.Offset + maxRight.Offset - 2
                : (long)(maxLeft.Offset - 1) * (maxRight.Offset - 1);
            return maximum is >= 0 and < int.MaxValue ? new Range(0, new Limit(null, (int)maximum + 1)) : default;
        }
    }
}
