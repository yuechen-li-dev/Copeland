namespace Copeland.TS.Mir;

/// <summary>
/// A loop that can run in two versions. When every guard holds at loop entry, the listed accesses
/// cannot leave their arrays anywhere in the loop, so the fast version omits their bounds checks.
/// Otherwise the original, fully checked loop runs, so behaviour never changes.
/// </summary>
public sealed record MirLoopVersion(
    MirForStatement Loop,
    IReadOnlyList<MirLoopGuard> Guards,
    IReadOnlySet<MirExpression> Accesses);

/// <summary>A condition evaluated once at loop entry. Operands are side-effect-free reads.</summary>
public abstract record MirLoopGuard(MirExpression Array);

/// <summary>
/// <c>Start + Offset &gt;= 0 &amp;&amp; End + Offset &lt;= Array.length</c>, computed without integer wrapping,
/// after the loop initializer has run. It covers <c>Array[v + Offset]</c> for the loop's induction v.
/// </summary>
public sealed record MirLoopRangeGuard(MirExpression Array, MirExpression Start, MirExpression End, int Offset)
    : MirLoopGuard(Array);

/// <summary><c>Rows * Columns &lt;= Array.length</c>, computed without integer wrapping.</summary>
public sealed record MirLoopProductGuard(MirExpression Array, MirExpression Rows, MirExpression Columns)
    : MirLoopGuard(Array);

public sealed partial class MirFixedArrayBounds
{
    // Versioning duplicates the loop, so very large loops are left alone.
    private const int MaximumVersionedStatements = 200;

    public MirLoopVersion? GetLoopVersion(MirFunction function, MirForStatement loop)
        => GetProof(function)?.LoopVersions.GetValueOrDefault(loop);

    // A for loop the analysis understands: `for (let v = start; v < bound; v = v + 1)` where the body
    // never writes v and the bound is a stable read. Inside the body, start <= v < bound always holds.
    // A range guard checks start >= 0 at run time; the product rule needs it proven statically.
    private sealed record LoopFrame(
        MirForStatement Loop,
        string? Induction,
        Binding? InductionBinding,
        MirExpression? Bound,
        bool NonnegativeStart,
        State Entry);

    private sealed partial class Analysis
    {
        private readonly List<LoopFrame> _loops = [];
        private readonly Dictionary<MirForStatement, List<MirLoopGuard>> _guards = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<MirForStatement, HashSet<MirExpression>> _guardedAccesses = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<MirExpression, MirForStatement?> _guardedLoopByAccess = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<MirExpression, MirLoopGuard> _accessGuards = new(ReferenceEqualityComparer.Instance);

        private LoopFrame EnterLoop(MirForStatement loop, State body)
        {
            string? induction = null;
            Binding? inductionBinding = null;
            MirExpression? bound = null;
            bool nonnegativeStart = false;
            if (loop.Initializer is MirVariableDeclarationStatement declaration
                && loop.Condition is MirBinaryExpression { Operator: "<", Left: MirVariableExpression index, Right: var right }
                && index.Name == declaration.Local.Name
                && !Writes(loop.BodyStatements).Contains(index.Name, StringComparer.Ordinal)
                && IsStep(loop.Increment, index.Name, "+")
                && body.Bindings.TryGetValue(index.Name, out Binding? binding)
                && IsStableOperand(right, body))
            {
                induction = index.Name;
                inductionBinding = binding;
                bound = right;
                nonnegativeStart = GetRange(declaration.Initializer, body).Minimum is >= 0;
            }
            var frame = new LoopFrame(loop, induction, inductionBinding, bound, nonnegativeStart, body.Fork(includeFacts: false));
            _loops.Add(frame);
            return frame;
        }

        private void ExitLoop(LoopFrame frame)
        {
            // Frames are records, so remove by position rather than by value.
            if (_loops.Count == 0 || !ReferenceEquals(_loops[^1], frame))
            {
                throw new InvalidOperationException("Loop frames must be exited in order.");
            }
            _loops.RemoveAt(_loops.Count - 1);
        }

        // Called for an access the ordinary analysis could not prove.
        private void TryGuardAccess(MirExpression operation, MirExpression receiver, MirExpression index, State state)
        {
            if (_loops.Count == 0 || !IsStableArray(receiver, state))
            {
                return;
            }
            (MirForStatement Loop, MirLoopGuard Guard)? guarded = RangeGuard(receiver, index, state)
                ?? ProductGuard(receiver, index, state);
            if (guarded is not { } found)
            {
                ForgetGuardedAccess(operation);
                return;
            }
            // A shared MIR node must ask for the same guard on the same loop on every path that reaches it.
            if (_guardedLoopByAccess.TryGetValue(operation, out MirForStatement? previous)
                && (previous is null || !ReferenceEquals(previous, found.Loop)
                    || GuardKey(_accessGuards[operation]) != GuardKey(found.Guard)))
            {
                ForgetGuardedAccess(operation);
                return;
            }
            _guardedLoopByAccess[operation] = found.Loop;
            _accessGuards[operation] = found.Guard;
            AddGuard(found.Loop, found.Guard);
            if (!_guardedAccesses.TryGetValue(found.Loop, out HashSet<MirExpression>? accesses))
            {
                accesses = new HashSet<MirExpression>(ReferenceEqualityComparer.Instance);
                _guardedAccesses[found.Loop] = accesses;
            }
            accesses.Add(operation);
        }

        // An access proven without a guard on one path cannot rely on a guard from another path.
        private void NoteUnguardedVisit(MirExpression operation)
        {
            if (_guardedLoopByAccess.ContainsKey(operation))
            {
                ForgetGuardedAccess(operation);
            }
        }

        private void ForgetGuardedAccess(MirExpression operation)
        {
            if (_guardedLoopByAccess.TryGetValue(operation, out MirForStatement? loop) && loop is not null)
            {
                _guardedAccesses[loop].Remove(operation);
            }
            _guardedLoopByAccess[operation] = null;
        }

        // arr[v + c] where v is the induction variable of an enclosing loop and c is a literal: guard that
        // loop with v + c >= 0 && bound + c <= arr.length, checked right after its initializer. In the loop,
        // start <= v < bound, so start + c <= v + c < bound + c and the index cannot wrap.
        private (MirForStatement, MirLoopGuard)? RangeGuard(MirExpression receiver, MirExpression index, State state)
        {
            (MirExpression Variable, int Offset)? parts = index switch
            {
                MirVariableExpression => (index, 0),
                MirBinaryExpression { Operator: "+", Type.Identifier: "int", Left: MirVariableExpression, Right: MirLiteralExpression { Value: int added } } sum
                    => (sum.Left, added),
                MirBinaryExpression { Operator: "-", Type.Identifier: "int", Left: MirVariableExpression, Right: MirLiteralExpression { Value: int removed } } difference
                    when removed != int.MinValue => (difference.Left, -removed),
                _ => null,
            };
            if (parts is not { Variable: MirVariableExpression variable, Offset: var offset }
                || FindInductionFrame(variable.Name, state) is not { Bound: { } bound } frame
                || !IsInvariantIn(frame, receiver, state)
                || !IsInvariantIn(frame, bound, state))
            {
                return null;
            }
            return (frame.Loop, new MirLoopRangeGuard(receiver, variable, bound, offset));
        }

        // arr[i * m + j] where i < n and j < m come from enclosing loops: guard the outermost loop
        // over which n, m and arr are invariant with n * m <= arr.length. Then i * m + j <= n * m - 1.
        private (MirForStatement, MirLoopGuard)? ProductGuard(MirExpression receiver, MirExpression index, State state)
        {
            if (index is not MirBinaryExpression { Operator: "+", Type.Identifier: "int" } sum)
            {
                return null;
            }
            (MirExpression Product, MirExpression Column)? parts = sum switch
            {
                { Left: MirBinaryExpression { Operator: "*" } leftProduct, Right: MirVariableExpression } => (leftProduct, sum.Right),
                { Right: MirBinaryExpression { Operator: "*" } rightProduct, Left: MirVariableExpression } => (rightProduct, sum.Left),
                _ => null,
            };
            if (parts is not { Product: MirBinaryExpression product, Column: MirVariableExpression column }
                || FindInductionFrame(column.Name, state) is not { Bound: { } columns, NonnegativeStart: true })
            {
                return null;
            }
            MirExpression? rowIndex = null;
            if (SameOperand(product.Right, columns, state))
            {
                rowIndex = product.Left;
            }
            else if (SameOperand(product.Left, columns, state))
            {
                rowIndex = product.Right;
            }
            if (rowIndex is not MirVariableExpression row
                || FindInductionFrame(row.Name, state) is not { Bound: { } rows, NonnegativeStart: true })
            {
                return null;
            }
            foreach (LoopFrame frame in _loops)
            {
                if (IsInvariantIn(frame, receiver, state) && IsInvariantIn(frame, rows, state)
                    && IsInvariantIn(frame, columns, state))
                {
                    return (frame.Loop, new MirLoopProductGuard(receiver, rows, columns));
                }
            }
            return null;
        }

        private LoopFrame? FindInductionFrame(string name, State state)
        {
            for (int index = _loops.Count - 1; index >= 0; index--)
            {
                LoopFrame frame = _loops[index];
                if (frame.Induction == name
                    && state.Bindings.TryGetValue(name, out Binding? binding)
                    && ReferenceEquals(binding, frame.InductionBinding))
                {
                    return frame;
                }
            }
            return null;
        }

        // Operands are int literals, stable variables, or fields of stable record variables.
        private bool IsStableOperand(MirExpression expression, State state) => expression switch
        {
            MirLiteralExpression { Value: int } => true,
            MirVariableExpression variable => IsStableVariable(variable.Name, state),
            MirRecordFieldAccessExpression { Receiver: MirVariableExpression record } => IsStableVariable(record.Name, state),
            _ => false,
        };

        private bool IsStableVariable(string name, State state)
            => !_assigned.Contains(name) && state.Bindings.ContainsKey(name);

        // A stable array never changes length: a fixed or readonly array that is never reassigned, or a
        // field of a record that is never reassigned (record fields are immutable).
        private bool IsStableArray(MirExpression receiver, State state)
            => IsStableArrayType(receiver.Type)
            && receiver is MirVariableExpression or MirRecordFieldAccessExpression { Receiver: MirVariableExpression }
            && IsStableOperand(receiver, state);

        // The operand refers to the same binding at the loop's entry as here, so it was bound before the
        // loop started and, being stable, keeps its value for the whole loop.
        private static bool IsInvariantIn(LoopFrame frame, MirExpression operand, State state)
        {
            string? root = operand switch
            {
                MirVariableExpression variable => variable.Name,
                MirRecordFieldAccessExpression { Receiver: MirVariableExpression record } => record.Name,
                MirLiteralExpression => null,
                _ => "",
            };
            if (root is null)
            {
                return true;
            }
            return frame.Entry.Bindings.TryGetValue(root, out Binding? atEntry)
                && state.Bindings.TryGetValue(root, out Binding? current)
                && ReferenceEquals(atEntry, current)
                && root != frame.Induction;
        }

        private static bool SameOperand(MirExpression left, MirExpression right, State state) => (left, right) switch
        {
            (MirVariableExpression a, MirVariableExpression b) => a.Name == b.Name
                && state.Bindings.ContainsKey(a.Name),
            (MirRecordFieldAccessExpression { Receiver: MirVariableExpression a } fa,
                MirRecordFieldAccessExpression { Receiver: MirVariableExpression b } fb) => a.Name == b.Name && fa.FieldId == fb.FieldId,
            (MirLiteralExpression { Value: int a }, MirLiteralExpression { Value: int b }) => a == b,
            _ => false,
        };

        private void AddGuard(MirForStatement loop, MirLoopGuard guard)
        {
            if (!_guards.TryGetValue(loop, out List<MirLoopGuard>? guards))
            {
                guards = [];
                _guards[loop] = guards;
            }
            if (!guards.Any(existing => GuardKey(existing) == GuardKey(guard)))
            {
                guards.Add(guard);
            }
        }

        private static string GuardKey(MirLoopGuard guard) => guard switch
        {
            MirLoopRangeGuard range => $"range {OperandKey(range.Array)} {OperandKey(range.Start)} {OperandKey(range.End)} {range.Offset}",
            MirLoopProductGuard product => $"product {OperandKey(product.Array)} {OperandKey(product.Rows)} {OperandKey(product.Columns)}",
            _ => throw new InvalidOperationException("Unknown loop guard."),
        };

        private static string OperandKey(MirExpression operand) => operand switch
        {
            MirVariableExpression variable => variable.Name,
            MirRecordFieldAccessExpression { Receiver: MirVariableExpression record } field => $"{record.Name}.{field.FieldId}",
            MirLiteralExpression literal => $"#{literal.Value}",
            _ => throw new InvalidOperationException("Loop guard operands are stable reads."),
        };

        private Dictionary<MirForStatement, MirLoopVersion> LoopVersions()
        {
            var versions = new Dictionary<MirForStatement, MirLoopVersion>(ReferenceEqualityComparer.Instance);
            foreach (var (loop, accesses) in _guardedAccesses)
            {
                if (accesses.Count == 0 || CountStatements(loop.BodyStatements) > MaximumVersionedStatements)
                {
                    continue;
                }
                // Only the guards that some remaining access needs.
                var needed = new HashSet<string>(StringComparer.Ordinal);
                foreach (MirExpression access in accesses)
                {
                    needed.Add(GuardKey(_accessGuards[access]));
                }
                List<MirLoopGuard> guards = _guards[loop].Where(guard => needed.Contains(GuardKey(guard))).ToList();
                versions[loop] = new MirLoopVersion(loop, guards,
                    new HashSet<MirExpression>(accesses, ReferenceEqualityComparer.Instance));
            }
            return versions;
        }

        private static int CountStatements(IReadOnlyList<MirStatement> statements)
        {
            int count = 0;
            foreach (MirStatement statement in statements)
            {
                count++;
                count += statement switch
                {
                    MirIfStatement conditional => CountStatements(conditional.ThenStatements)
                        + CountStatements(conditional.ElseStatements ?? []),
                    MirForStatement loop => CountStatements(loop.BodyStatements),
                    MirWhileStatement loop => CountStatements(loop.BodyStatements),
                    _ => 0,
                };
            }
            return count;
        }
    }
}
