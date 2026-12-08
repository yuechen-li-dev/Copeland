namespace Copeland.TS.Mir;

/// <summary>Proves indexed access to local fixed arrays in a closed, synchronous MIR function.</summary>
public sealed class MirFixedArrayBounds
{
    private readonly Dictionary<MirFunction, HashSet<MirExpression>?> _proofs = new(ReferenceEqualityComparer.Instance);

    public bool IsProven(MirFunction function, MirExpression access)
    {
        if (!_proofs.TryGetValue(function, out HashSet<MirExpression>? proven))
        {
            proven = !function.IsAsync && !function.IsGenerator && !function.IsRemote
                && function.ComponentState is null
                && function.Locals.Any(local => local.Type is MirMutableArrayType { IsGrowable: false })
                ? new Analysis().Analyze(function)
                : null;
            _proofs.Add(function, proven);
        }
        return proven?.Contains(access) == true;
    }

    // Binding identity distinguishes shadowed locals with the same emitted name.
    private sealed class Binding
    {
        public Limit? ArrayLength { get; init; }
    }

    private readonly record struct Limit(Binding? Variable, int Offset);
    private readonly record struct Range(int? Minimum, Limit? ExclusiveUpper);

    private sealed class State
    {
        public Dictionary<string, Binding> Bindings { get; } = new(StringComparer.Ordinal);
        public Dictionary<Binding, Range> Ranges { get; } = [];

        public State Fork()
        {
            var copy = new State();
            foreach (var (name, binding) in Bindings) copy.Bindings.Add(name, binding);
            foreach (var (binding, range) in Ranges) copy.Ranges.Add(binding, range);
            return copy;
        }

        public void Forget(IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                if (Bindings.TryGetValue(name, out Binding? binding))
                {
                    Ranges.Remove(binding);
                }
            }
        }
    }

    private sealed class Analysis
    {
        private readonly HashSet<MirExpression> _proven = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<MirExpression> _unproven = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<string> _assigned = new(StringComparer.Ordinal);
        private bool _unsupported;

        public HashSet<MirExpression>? Analyze(MirFunction function)
        {
            _assigned.UnionWith(Writes(function.Body));
            var state = new State();
            foreach (MirParameter parameter in function.Parameters)
            {
                state.Bindings[parameter.Name] = new Binding();
            }
            VisitBlock(function.Body, state);
            if (_unsupported)
            {
                return null;
            }
            _proven.ExceptWith(_unproven);
            return _proven;
        }

        private void VisitBlock(IReadOnlyList<MirStatement> statements, State state)
        {
            foreach (MirStatement statement in statements)
            {
                if (_unsupported)
                {
                    return;
                }
                VisitStatement(statement, state);
            }
        }

        private void VisitStatement(MirStatement statement, State state)
        {
            switch (statement)
            {
                case MirVariableDeclarationStatement declaration:
                    VisitExpression(declaration.Initializer, state);
                    var binding = new Binding
                    {
                        ArrayLength = declaration.Local.IsReadOnly && !_assigned.Contains(declaration.Local.Name)
                            && declaration.Initializer is MirMutableArrayConstructionExpression
                                { MutableArrayType.IsGrowable: false } allocation
                            ? StableLimit(allocation.Length, state)
                            : null,
                    };
                    Range initial = GetRange(declaration.Initializer, state);
                    state.Bindings[declaration.Local.Name] = binding;
                    state.Ranges[binding] = initial;
                    break;
                case MirExpressionStatement { Expression: MirAssignmentExpression assignment }:
                    VisitAssignment(assignment, state);
                    break;
                case MirExpressionStatement expression:
                    VisitExpression(expression.Expression, state);
                    break;
                case MirReturnStatement { Expression: { } returned }:
                    VisitExpression(returned, state);
                    break;
                case MirReturnStatement or MirBreakStatement or MirContinueStatement:
                    break;
                case MirIfStatement conditional:
                    VisitExpression(conditional.Condition, state);
                    State thenState = state.Fork();
                    AssumePositive(conditional.Condition, thenState);
                    VisitBlock(conditional.ThenStatements, thenState);
                    if (conditional.ElseStatements is not null)
                    {
                        VisitBlock(conditional.ElseStatements, state.Fork());
                        state.Forget(Writes(conditional.ElseStatements));
                    }
                    state.Forget(Writes(conditional.ThenStatements));
                    break;
                case MirForStatement loop:
                    VisitFor(loop, state);
                    break;
                case MirWhileStatement loop:
                    VisitWhile(loop, state);
                    break;
                default:
                    _unsupported = true;
                    break;
            }
        }

        private void VisitAssignment(MirAssignmentExpression assignment, State state)
        {
            VisitExpression(assignment.Expression, state);
            if (state.Bindings.TryGetValue(assignment.Name, out Binding? target))
            {
                state.Ranges[target] = GetRange(assignment.Expression, state);
            }
        }

        private void VisitFor(MirForStatement loop, State outer)
        {
            State body = outer.Fork();
            if (loop.Initializer is not null)
            {
                VisitStatement(loop.Initializer, body);
                outer.Forget(Writes([loop.Initializer]));
            }
            var bodyWrites = Writes(loop.BodyStatements).ToList();
            body.Forget(bodyWrites);

            Binding? induction = null;
            Range invariant = default;
            if (loop.Initializer is MirVariableDeclarationStatement declaration
                && loop.Condition is MirBinaryExpression { Left: MirVariableExpression index } comparison
                && index.Name == declaration.Local.Name && !bodyWrites.Contains(index.Name, StringComparer.Ordinal)
                && IsStep(loop.Increment, index.Name, "+")
                && body.Bindings.TryGetValue(index.Name, out induction)
                && body.Ranges.TryGetValue(induction, out Range start) && start.Minimum is >= 0
                && InductionLimit(comparison, body) is { } cap)
            {
                // The exclusive cap also prevents the +1 step from wrapping.
                invariant = new Range(start.Minimum, cap);
            }

            if (loop.Increment is MirAssignmentExpression increment)
            {
                body.Forget([increment.Name]);
                outer.Forget([increment.Name]);
            }
            else if (loop.Increment is not null)
            {
                VisitExpression(loop.Increment, body);
            }
            if (loop.Condition is not null)
            {
                VisitExpression(loop.Condition, body);
            }
            if (induction is not null && invariant.ExclusiveUpper is not null)
            {
                body.Ranges[induction] = invariant;
            }
            VisitBlock(loop.BodyStatements, body);
            if (loop.Increment is MirAssignmentExpression step)
            {
                // A continue can reach the increment with fewer facts than fallthrough.
                VisitAssignment(step, new State());
            }
            outer.Forget(bodyWrites);
        }

        private void VisitWhile(MirWhileStatement loop, State outer)
        {
            var bodyWrites = Writes(loop.BodyStatements).ToList();
            State body = outer.Fork();
            body.Forget(bodyWrites);
            Binding? descending = null;
            Range invariant = default;
            if (PositiveName(loop.Condition) is { } name
                && loop.BodyStatements.LastOrDefault() is MirExpressionStatement tail
                && IsStep(tail.Expression, name, "-")
                && bodyWrites.Count(write => write == name) == 1
                && outer.Bindings.TryGetValue(name, out descending)
                && outer.Ranges.TryGetValue(descending, out Range entry)
                && entry.Minimum is >= 0 && entry.ExclusiveUpper is not null)
            {
                // A completed decrement preserves [0, cap). Breaking or skipping it preserves the current value.
                invariant = new Range(0, entry.ExclusiveUpper);
                body.Ranges[descending] = invariant;
            }
            VisitExpression(loop.Condition, body);
            AssumePositive(loop.Condition, body);
            VisitBlock(loop.BodyStatements, body);
            outer.Forget(bodyWrites);
            if (descending is not null && invariant.ExclusiveUpper is not null)
            {
                outer.Ranges[descending] = invariant;
            }
        }

        private void VisitExpression(MirExpression expression, State state)
        {
            switch (expression)
            {
                case MirLiteralExpression or MirVariableExpression or MirUnitExpression:
                    break;
                case MirUnaryExpression unary:
                    VisitExpression(unary.Operand, state);
                    break;
                case MirNumericConversionExpression conversion:
                    VisitExpression(conversion.Operand, state);
                    break;
                case MirBinaryExpression binary:
                    VisitExpression(binary.Left, state);
                    if (binary.Operator == "&&")
                    {
                        State right = state.Fork();
                        AssumePositive(binary.Left, right);
                        VisitExpression(binary.Right, right);
                    }
                    else
                    {
                        VisitExpression(binary.Right, state);
                    }
                    break;
                case MirMutableArrayConstructionExpression allocation:
                    VisitExpression(allocation.Length, state);
                    break;
                case MirMutableArrayLengthExpression length:
                    VisitExpression(length.Receiver, state);
                    break;
                case MirMutableArrayElementAccessExpression access:
                    VisitAccess(access, access.Receiver, access.Index, state);
                    break;
                case MirMutableArrayElementAssignmentExpression assignment:
                    VisitAccess(assignment, assignment.Receiver, assignment.Index, state);
                    VisitExpression(assignment.Value, state);
                    break;
                default:
                    // Calls, host code and other unmodeled effects can invalidate a proof.
                    _unsupported = true;
                    break;
            }
        }

        private void VisitAccess(MirExpression operation, MirExpression receiver, MirExpression index, State state)
        {
            VisitExpression(receiver, state);
            VisitExpression(index, state);
            Range range = GetRange(index, state);
            if (receiver is MirVariableExpression variable && state.Bindings.TryGetValue(variable.Name, out Binding? array)
                && array.ArrayLength is { } length && range.Minimum is >= 0
                && range.ExclusiveUpper is { } upper && Fits(upper, length))
            {
                _proven.Add(operation);
            }
            else
            {
                _unproven.Add(operation);
            }
        }

        private static bool Fits(Limit upper, Limit length)
            => upper == length
                || upper.Variable is null && length.Variable is null && upper.Offset <= length.Offset;

        private Limit? InductionLimit(MirBinaryExpression comparison, State state)
        {
            Limit? limit = StableLimit(comparison.Right, state);
            if (comparison.Operator == "<")
            {
                return limit;
            }
            if (comparison.Operator != "<=" || limit is not { } inclusive)
            {
                return null;
            }
            if (inclusive.Variable is null)
            {
                return inclusive.Offset < int.MaxValue ? new Limit(null, inclusive.Offset + 1) : null;
            }
            if (inclusive.Offset == 0)
            {
                var successor = new Limit(inclusive.Variable, 1);
                // Allocation of limit + 1 already trapped if the signed addition wrapped.
                if (state.Bindings.Values.Any(binding => binding.ArrayLength == successor))
                {
                    return successor;
                }
            }
            return null;
        }

        private Limit? StableLimit(MirExpression expression, State state)
            => expression switch
            {
                MirLiteralExpression { Value: int constant } => new Limit(null, constant),
                MirVariableExpression variable when !_assigned.Contains(variable.Name)
                    && state.Bindings.TryGetValue(variable.Name, out Binding? binding) => new Limit(binding, 0),
                MirBinaryExpression { Operator: "+", Type.Identifier: "int", Left: MirVariableExpression variable,
                    Right: MirLiteralExpression { Value: 1 } }
                    when !_assigned.Contains(variable.Name)
                    && state.Bindings.TryGetValue(variable.Name, out Binding? binding) => new Limit(binding, 1),
                MirMutableArrayLengthExpression { Receiver: MirVariableExpression array }
                    when state.Bindings.TryGetValue(array.Name, out Binding? binding) => binding.ArrayLength,
                _ => null,
            };

        private static Range GetRange(MirExpression expression, State state)
        {
            if (expression is MirLiteralExpression { Value: int constant })
            {
                return new Range(constant, constant < int.MaxValue ? new Limit(null, constant + 1) : null);
            }
            if (expression is MirVariableExpression variable && state.Bindings.TryGetValue(variable.Name, out Binding? binding)
                && state.Ranges.TryGetValue(binding, out Range current))
            {
                return current;
            }
            if (expression is MirBinaryExpression { Operator: "-", Type.Identifier: "int", Right: MirLiteralExpression { Value: 1 } } decrement)
            {
                Range operand = GetRange(decrement.Left, state);
                if (operand.Minimum is >= 1)
                {
                    return new Range(operand.Minimum - 1, operand.ExclusiveUpper);
                }
            }
            return default;
        }

        private static void AssumePositive(MirExpression condition, State state)
        {
            if (PositiveName(condition) is { } name && state.Bindings.TryGetValue(name, out Binding? binding))
            {
                state.Ranges.TryGetValue(binding, out Range current);
                state.Ranges[binding] = new Range(Math.Max(1, current.Minimum ?? 1), current.ExclusiveUpper);
            }
        }

        private static string? PositiveName(MirExpression condition) => condition switch
        {
            MirBinaryExpression { Operator: "&&", Left: var left } => PositiveName(left),
            MirBinaryExpression { Operator: ">", Left: MirVariableExpression { Type.Identifier: "int" } variable,
                Right: MirLiteralExpression { Value: 0 } } => variable.Name,
            _ => null,
        };

        private static bool IsStep(MirExpression? expression, string name, string operation)
            => expression is MirAssignmentExpression
            {
                Name: var target,
                Expression: MirBinaryExpression { Type.Identifier: "int", Operator: var op, Left: MirVariableExpression read,
                    Right: MirLiteralExpression { Value: 1 } },
            } && target == name && read.Name == name && op == operation;

        // Nested assignments are rejected by VisitExpression. These are the scalar writes the analyzer permits.
        private static IEnumerable<string> Writes(IReadOnlyList<MirStatement> statements)
        {
            foreach (MirStatement statement in statements)
            {
                switch (statement)
                {
                    case MirExpressionStatement { Expression: MirAssignmentExpression assignment }:
                        yield return assignment.Name;
                        break;
                    case MirIfStatement conditional:
                        foreach (string name in Writes(conditional.ThenStatements)) yield return name;
                        foreach (string name in Writes(conditional.ElseStatements ?? [])) yield return name;
                        break;
                    case MirForStatement loop:
                        if (loop.Initializer is not null)
                        {
                            foreach (string name in Writes([loop.Initializer])) yield return name;
                        }
                        if (loop.Increment is MirAssignmentExpression step) yield return step.Name;
                        foreach (string name in Writes(loop.BodyStatements)) yield return name;
                        break;
                    case MirWhileStatement loop:
                        foreach (string name in Writes(loop.BodyStatements)) yield return name;
                        break;
                }
            }
        }
    }
}
