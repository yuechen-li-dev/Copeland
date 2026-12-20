namespace Copeland.TS.Mir;

/// <summary>Proves bounds and storage locality for synchronous MIR functions with fixed arrays.</summary>
public sealed partial class MirFixedArrayBounds
{
    [Flags]
    private enum Bounds
    {
        None = 0,
        BelowLength = 1,
        Nonnegative = 2,
        InBounds = BelowLength | Nonnegative,
    }

    private readonly record struct AccessFacts(Bounds Proven, ArrayBoundsRefutation? Refutation);

    private sealed record Proof(
        Dictionary<MirExpression, AccessFacts> ArrayBounds,
        Dictionary<MirBinaryExpression, bool> MaskedRemainders,
        HashSet<MirExpression> PrivateBooleanStorage,
        bool RecordsRemainLocal,
        HashSet<MirVariableDeclarationStatement> ScalarRecordLocals,
        Dictionary<MirRecordFieldAccessExpression, MirVariableDeclarationStatement> ScalarRecordReads);

    private readonly Dictionary<MirFunction, Proof?> _proofs = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, Dictionary<int, int>> _parameterMinimums = new(StringComparer.Ordinal);
    private readonly HashSet<string> _closedCallees = new(StringComparer.Ordinal);

    public MirFixedArrayBounds()
    {
    }

    /// <summary>Includes call-site proofs when the complete module exports are known.</summary>
    public MirFixedArrayBounds(MirProgram program, IReadOnlySet<string> exports)
    {
        _parameterMinimums = ModuleCalls.InferParameterMinimums(program, exports);
        if (IsClosedModule(program))
        {
            _closedCallees.UnionWith(program.Functions.Select(function => function.Name));
        }
    }

    // No host, npm or package code can run during a call, so a synchronous Copeland callee
    // cannot resize any array: fixed arrays have no resizing operations and lists only grow.
    private static bool IsClosedModule(MirProgram program)
    {
        bool hasForeignCode = program.NpmImports.Count != 0
            || program.JavaScriptHostImports.Count != 0
            || program.PackageImports.Count != 0
            || program.ExecutableArtifacts.Count != 0
            || program.PresentationAdapter is not null;
        if (hasForeignCode)
        {
            return false;
        }

        foreach (MirFunction function in program.Functions)
        {
            if (!IsSynchronous(function) || function.SuspensionAutomaton is not null)
            {
                return false;
            }
        }

        return true;
    }

    public bool IsProven(MirFunction function, MirExpression access)
        => GetVerdict(function, access).Kind == VerdictKind.Proven;

    public bool IsUpperBoundProven(MirFunction function, MirExpression access)
        => GetVerdict(function, access, ArrayBoundsRequirement.BelowLength).Kind == VerdictKind.Proven;

    internal Verdict<ArrayBoundsEvidence, ArrayBoundsRefutation> GetVerdict(
        MirFunction function, MirExpression access, ArrayBoundsRequirement requirement = ArrayBoundsRequirement.InBounds)
    {
        AccessFacts facts = GetProof(function)?.ArrayBounds.GetValueOrDefault(access) ?? default;
        if (facts.Refutation is { } refutation
            && (requirement == ArrayBoundsRequirement.InBounds || refutation.Violation == ArrayBoundsViolation.IndexAtOrAboveLength))
        {
            return Verdict<ArrayBoundsEvidence, ArrayBoundsRefutation>.Disproven(refutation);
        }

        Bounds required = requirement == ArrayBoundsRequirement.InBounds ? Bounds.InBounds : Bounds.BelowLength;
        return (facts.Proven & required) == required
            ? Verdict<ArrayBoundsEvidence, ArrayBoundsRefutation>.Proven(new ArrayBoundsEvidence(function, access, requirement))
            : Verdict<ArrayBoundsEvidence, ArrayBoundsRefutation>.Unknown;
    }

    public bool CanMaskRemainder(MirFunction function, MirBinaryExpression expression)
        => GetProof(function)?.MaskedRemainders.GetValueOrDefault(expression) == true;

    public bool UsesPrivateBooleanStorage(MirFunction function, MirExpression expression)
        => GetProof(function)?.PrivateBooleanStorage.Contains(expression) == true;

    public bool RecordsRemainLocal(MirFunction function)
        => GetProof(function)?.RecordsRemainLocal == true;

    public bool IsScalarRecordLocal(MirFunction function, MirVariableDeclarationStatement declaration)
        => GetProof(function)?.ScalarRecordLocals.Contains(declaration) == true;

    public MirVariableDeclarationStatement? ScalarRecordOwner(MirFunction function, MirRecordFieldAccessExpression read)
        => GetProof(function)?.ScalarRecordReads.GetValueOrDefault(read);

    private Proof? GetProof(MirFunction function)
    {
        if (!_proofs.TryGetValue(function, out Proof? proof))
        {
            if (_parameterMinimums.TryGetValue(function.Name, out Dictionary<int, int>? lengths))
            {
                proof = Analyze(function, lengths, _closedCallees);
            }
            else if (IsSynchronous(function)
                && (function.Locals.Any(local => IsStableArrayType(local.Type)
                    || local.Type.Identifier == MirNativeOperations.CsrBatchType)
                    || function.Parameters.Any(parameter => parameter.Type.Identifier == MirNativeOperations.CsrBatchType
                        || IsStableArrayType(parameter.Type))))
            {
                proof = Analyze(function, closedCallees: _closedCallees);
            }
            _proofs.Add(function, proof);
        }
        return proof;
    }

    private static Proof? Analyze(MirFunction function, IReadOnlyDictionary<int, int>? parameterMinimums = null,
        IReadOnlySet<string>? closedCallees = null)
    {
        var analysis = new Analysis(parameterMinimums: parameterMinimums, inferModuloLoops: true, closedCallees: closedCallees);
        Proof? proof = analysis.Analyze(function);
        return analysis.ModuloProofFailed
            ? new Analysis(parameterMinimums: parameterMinimums, closedCallees: closedCallees).Analyze(function)
            : proof;
    }

    // Neither a fixed array nor a readonly array has an operation that changes its length.
    private static bool IsStableArrayType(MirType type)
        => type is MirMutableArrayType { IsGrowable: false } or MirArrayType;

    // Binding identity distinguishes shadowed locals with the same emitted name.
    private sealed class Binding
    {
        public Limit? ArrayLength { get; init; }
        public bool StableFixedArray { get; init; }
        public Limit? ScalarAlias { get; init; }
        public CsrLimit? CsrUpperBound { get; init; }
        public Binding? CsrVectorBaseOwner { get; init; }
        public int? MinimumArrayLength { get; init; }
        public ParameterSlot? ArrayParameter { get; init; }
        public bool LocalList { get; init; }
        public ParameterSlot? ListParameter { get; init; }

        public Limit? ExactArrayLength => ArrayLength ?? (StableFixedArray ? new Limit(this, 0) : null);
        public MirMutableArrayConstructionExpression? BooleanAllocation { get; init; }
        public IReadOnlyDictionary<MirRecordFieldId, Range>? RecordFields { get; init; }
        public MirVariableDeclarationStatement? ScalarRecordDeclaration { get; init; }
    }

    private readonly record struct Limit(Binding? Variable, int Offset);
    private readonly record struct Range(int? Minimum, Limit? ExclusiveUpper, bool IsIntegral = false);
    private readonly record struct StableIndex(Binding Binding, MirRecordFieldId? Field, int Offset);
    private readonly record struct ViewEndpoints(Limit Start, Limit End);

    private sealed class State
    {
        public Dictionary<string, Binding> Bindings { get; } = new(StringComparer.Ordinal);
        public Dictionary<Binding, Range> Ranges { get; } = [];
        public Dictionary<StableIndex, Limit> CheckedIndices { get; } = [];

        public State Fork(bool includeFacts = true)
        {
            var copy = new State();
            foreach (var (name, binding) in Bindings) copy.Bindings.Add(name, binding);
            if (includeFacts)
            {
                foreach (var (binding, range) in Ranges) copy.Ranges.Add(binding, range);
                foreach (var (index, length) in CheckedIndices) copy.CheckedIndices.Add(index, length);
            }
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

    private sealed partial class Analysis(
        ModuleCalls? calls = null, IReadOnlyDictionary<int, int>? parameterMinimums = null, bool inferModuloLoops = false,
        IReadOnlySet<string>? closedCallees = null)
    {
        private readonly bool _inferModuloLoops = inferModuloLoops;
        private readonly Dictionary<MirExpression, AccessFacts> _bounds = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<MirExpression> _booleanAllocations = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<MirExpression> _seenAllocations = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<MirExpression> _exposedAllocations = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<MirMutableArrayElementAccessExpression, MirMutableArrayConstructionExpression?> _booleanReads =
            new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<MirVariableDeclarationStatement> _scalarRecords = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<MirVariableDeclarationStatement> _exposedRecords = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<MirRecordFieldAccessExpression, MirVariableDeclarationStatement?> _recordReads =
            new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<string> _assigned = new(StringComparer.Ordinal);
        private readonly Dictionary<ViewEndpoints, Binding> _viewLengths = [];
        private bool _unsupported;
        private bool _recordsRemainLocal;
        private bool AllowsModuleCalls => calls is not null || parameterMinimums is not null;

        public Proof? Analyze(MirFunction function)
        {
            _recordsRemainLocal = IsScalar(function.ReturnType) && function.Parameters.All(parameter => IsScalar(parameter.Type));
            _assigned.UnionWith(Writes(function.Body));
            var state = new State();
            for (int index = 0; index < function.Parameters.Count; index++)
            {
                MirParameter parameter = function.Parameters[index];
                var binding = new Binding();
                if (parameter.Type is MirArrayType && !_assigned.Contains(parameter.Name))
                {
                    binding = new Binding { StableFixedArray = true };
                }
                else if (parameter.Type is MirMutableArrayType { IsGrowable: false }
                    && !_assigned.Contains(parameter.Name))
                {
                    binding = new Binding
                    {
                        StableFixedArray = true,
                        ArrayParameter = AllowsModuleCalls ? new ParameterSlot(function.Name, index) : null,
                        MinimumArrayLength = parameterMinimums?.TryGetValue(index, out int minimum) == true ? minimum : null,
                    };
                }
                else if (AllowsModuleCalls && parameter.Type is MirMutableArrayType { IsGrowable: true }
                    && !_assigned.Contains(parameter.Name))
                {
                    binding = new Binding { ListParameter = new ParameterSlot(function.Name, index) };
                }
                state.Bindings[parameter.Name] = binding;
            }
            VisitBlock(function.Body, state);
            if (_unsupported || ModuloProofFailed)
            {
                return null;
            }
            _booleanAllocations.ExceptWith(_exposedAllocations);
            var privateStorage = new HashSet<MirExpression>(_booleanAllocations, ReferenceEqualityComparer.Instance);
            foreach (var (read, allocation) in _booleanReads)
            {
                if (allocation is not null && _booleanAllocations.Contains(allocation))
                {
                    privateStorage.Add(read);
                }
            }
            _scalarRecords.ExceptWith(_exposedRecords);
            var scalarReads = new Dictionary<MirRecordFieldAccessExpression, MirVariableDeclarationStatement>(ReferenceEqualityComparer.Instance);
            foreach (var (read, owner) in _recordReads)
            {
                if (owner is not null && _scalarRecords.Contains(owner))
                {
                    scalarReads.Add(read, owner);
                }
            }
            return new Proof(_bounds, _maskedRemainders, privateStorage, _recordsRemainLocal, _scalarRecords, scalarReads);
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
                    bool stable = declaration.Local.IsReadOnly && !_assigned.Contains(declaration.Local.Name);
                    var binding = new Binding
                    {
                        StableFixedArray = stable && IsStableArrayType(declaration.Local.Type),
                        ArrayLength = stable ? KnownArrayLength(declaration.Initializer, state) : null,
                        ScalarAlias = stable && declaration.Local.Type.Identifier == "int"
                            ? StableScalarAlias(declaration.Initializer, state)
                            : null,
                        CsrUpperBound = stable ? EstablishCsrLimit(declaration.Initializer, state) : null,
                        CsrVectorBaseOwner = stable ? GetCsrVectorBaseOwner(declaration.Initializer, state) : null,
                        LocalList = stable && IsLocalListAllocation(declaration.Initializer),
                        BooleanAllocation = stable && declaration.Initializer is MirMutableArrayConstructionExpression
                            { MutableArrayType: { IsGrowable: false, ElementType.Identifier: "boolean" } } booleanAllocation
                            ? booleanAllocation
                            : null,
                        RecordFields = stable && declaration.Initializer is MirRecordConstructionExpression record
                            ? record.Initializers.ToDictionary(field => field.FieldId, field => GetRange(field.Value, state))
                            : null,
                        ScalarRecordDeclaration = stable && declaration.Initializer is MirRecordConstructionExpression scalar
                            && scalar.Initializers.All(field => IsScalar(field.Value.Type))
                            ? declaration
                            : null,
                    };
                    if (binding.BooleanAllocation is { } localArray)
                    {
                        _booleanAllocations.Add(localArray);
                    }
                    if (binding.ScalarRecordDeclaration is { } localRecord && !_scalarRecords.Add(localRecord))
                    {
                        _exposedRecords.Add(localRecord);
                    }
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
                    AssumeCondition(conditional.Condition, thenState);
                    VisitBlock(conditional.ThenStatements, thenState);
                    if (conditional.ElseStatements is not null)
                    {
                        State elseState = state.Fork();
                        AssumeCondition(conditional.Condition, elseState, holds: false);
                        VisitBlock(conditional.ElseStatements, elseState);
                        state.Forget(Writes(conditional.ElseStatements));
                    }
                    state.Forget(Writes(conditional.ThenStatements));
                    if (conditional.ElseStatements is null && conditional.ThenStatements is [MirReturnStatement])
                    {
                        AssumeCondition(conditional.Condition, state, holds: false);
                    }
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
                Range range = GetRange(assignment.Expression, state);
                if (_moduloInvariants.TryGetValue(target, out int modulus) && !IsWithinModulus(range, modulus))
                {
                    ModuloProofFailed = true;
                }
                state.Ranges[target] = range;
            }
            else
            {
                _recordsRemainLocal = false;
                _unsupported |= AllowsModuleCalls;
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
                && ComparisonUpperBound(comparison, body) is { } cap)
            {
                // The exclusive cap also prevents the +1 step from wrapping. An array length cap qualifies because
                // Copeland types every array length as int: a host value violating that contract is no more
                // admissible here than a host int parameter outside the int range.
                invariant = start with { ExclusiveUpper = cap };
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
            if (loop.Condition is not null)
            {
                AssumeCondition(loop.Condition, body);
            }
            State? incrementBindings = loop.Increment is MirAssignmentExpression ? body.Fork(includeFacts: false) : null;
            VisitBlock(loop.BodyStatements, body);
            if (loop.Increment is MirAssignmentExpression step)
            {
                // A continue can reach the increment with fewer facts than fallthrough, but in the same loop scope.
                VisitAssignment(step, incrementBindings!);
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
                invariant = entry with { Minimum = 0 };
                body.Ranges[descending] = invariant;
            }
            List<(Binding Binding, int Modulus)> modular = AssumeModuloInvariants(loop, bodyWrites, outer, body);
            VisitExpression(loop.Condition, body);
            AssumeCondition(loop.Condition, body);
            VisitBlock(loop.BodyStatements, body);
            outer.Forget(bodyWrites);
            foreach (var (binding, modulus) in modular)
            {
                _moduloInvariants.Remove(binding);
                outer.Ranges[binding] = ModuloRange(modulus);
            }
            if (descending is not null && invariant.ExclusiveUpper is not null)
            {
                outer.Ranges[descending] = invariant;
            }
        }

        private void VisitExpression(MirExpression expression, State state)
        {
            switch (expression)
            {
                case MirLiteralExpression or MirUnitExpression:
                    break;
                case MirVariableExpression variable:
                    Binding? binding = FindBinding(variable.Name, state);
                    if (binding?.BooleanAllocation is { } exposed)
                    {
                        _exposedAllocations.Add(exposed);
                    }
                    if (binding?.ScalarRecordDeclaration is { } record)
                    {
                        _exposedRecords.Add(record);
                    }
                    break;
                case MirUnaryExpression unary:
                    VisitExpression(unary.Operand, state);
                    break;
                case MirNumericConversionExpression conversion:
                    _recordsRemainLocal &= IsScalar(conversion.Operand.Type);
                    VisitExpression(conversion.Operand, state);
                    break;
                case MirBinaryExpression binary:
                    VisitExpression(binary.Left, state);
                    if (binary.Operator is "&&" or "||")
                    {
                        State right = state.Fork();
                        AssumeCondition(binary.Left, right, holds: binary.Operator == "&&");
                        VisitExpression(binary.Right, right);
                    }
                    else
                    {
                        VisitExpression(binary.Right, state);
                    }
                    RecordRemainder(binary, state);
                    break;
                case MirMutableArrayConstructionExpression allocation:
                    if (allocation.MutableArrayType.ElementType.Identifier == "boolean" && !_seenAllocations.Add(allocation))
                    {
                        _exposedAllocations.Add(allocation);
                    }
                    VisitExpression(allocation.Length, state);
                    break;
                case MirCallExpression { NativeOperation: MirNativeOperation.MutableArrayFilled } filled
                    when MirNativeOperations.IsValid(filled):
                    foreach (MirExpression argument in filled.Arguments) VisitExpression(argument, state);
                    break;
                case MirCallExpression { NativeOperation: MirNativeOperation.MutableListCreate } create
                    when IsLocalListAllocation(create):
                    break;
                case MirCallExpression { NativeOperation: MirNativeOperation.MutableListAppend } append
                    when !AllowsModuleCalls && MirNativeOperations.IsValid(append):
                    // Appending to a list this function allocated cannot resize any fixed or readonly array.
                    VisitListMutation(append, state);
                    break;
                case MirCallExpression { NativeOperation: MirNativeOperation.MutableListAppend
                    or MirNativeOperation.ScratchListBegin or MirNativeOperation.ScratchListAppend } append
                    when AllowsModuleCalls && MirNativeOperations.IsValid(append):
                    VisitListMutation(append, state);
                    break;
                case MirCallExpression { NativeOperation: MirNativeOperation.ArrayRangeLength
                    or MirNativeOperation.ArrayRangeProvenIndex or MirNativeOperation.ScratchListRead } view
                    when MirNativeOperations.IsValid(view):
                    foreach (MirExpression argument in view.Arguments) VisitExpression(argument, state);
                    break;
                case MirCallExpression { NativeOperation: MirNativeOperation.ArrayRangeIndex } rangeIndex
                    when MirNativeOperations.IsValid(rangeIndex):
                    foreach (MirExpression argument in rangeIndex.Arguments) VisitExpression(argument, state);
                    VisitRelativeIndex(rangeIndex, state);
                    break;
                case MirCallExpression csr when MirNativeOperations.IsCsrBatchOperation(csr.NativeOperation)
                    && MirNativeOperations.IsValid(csr):
                    foreach (MirExpression argument in csr.Arguments) VisitExpression(argument, state);
                    VisitCsrRead(csr, state);
                    break;
                case MirCallExpression { NativeOperation: MirNativeOperation.StringCodeAt or MirNativeOperation.StringSlice } text
                    when MirNativeOperations.IsValid(text):
                    foreach (MirExpression argument in text.Arguments) VisitExpression(argument, state);
                    break;
                case MirCallExpression closedCall when !AllowsModuleCalls && IsClosedCall(closedCall, state):
                    // A synchronous Copeland callee in a closed module cannot resize arrays or write this function's locals.
                    foreach (MirExpression argument in closedCall.Arguments) VisitExpression(argument, state);
                    break;
                case MirCallExpression call when AllowsModuleCalls:
                    if (call.NativeOperation is null && !state.Bindings.ContainsKey(call.FunctionName))
                    {
                        calls?.Record(call, call.Arguments.Select(argument => GetArrayArgument(argument, state)).ToArray());
                    }
                    else if (!IsClosedNativeCall(call))
                    {
                        _unsupported = true;
                    }
                    foreach (MirExpression argument in call.Arguments) VisitExpression(argument, state);
                    break;
                case MirRecordConstructionExpression construction:
                    foreach (MirRecordFieldValue initializer in construction.Initializers)
                    {
                        VisitExpression(initializer.Value, state);
                    }
                    break;
                case MirRecordFieldAccessExpression field:
                    VisitRecordField(field, state);
                    break;
                case MirMutableArrayLengthExpression length:
                    VisitArrayReceiver(length.Receiver, state);
                    break;
                case MirArrayLengthExpression length:
                    // Reading a readonly array's length or elements exposes nothing and resizes nothing.
                    VisitArrayReceiver(length.Receiver, state);
                    break;
                case MirArrayElementAccessExpression access when !MirNativeOperations.IsArrayRangeIndex(access.Index):
                    VisitAccess(access, access.Receiver, access.Index, state);
                    RememberCheckedIndex(access.Receiver, access.Index, state);
                    break;
                case MirArrayElementAccessExpression rangeAccess:
                    VisitExpression(rangeAccess.Receiver, state);
                    VisitExpression(rangeAccess.Index, state);
                    break;
                case MirMutableArrayElementAccessExpression access:
                    Binding? array = VisitAccess(access, access.Receiver, access.Index, state);
                    if (access.Type.Identifier == "boolean")
                    {
                        MirMutableArrayConstructionExpression? storage = array?.BooleanAllocation;
                        if (_booleanReads.TryGetValue(access, out MirMutableArrayConstructionExpression? previous)
                            && !ReferenceEquals(previous, storage))
                        {
                            storage = null;
                        }
                        _booleanReads[access] = storage;
                    }
                    RememberCheckedIndex(access.Receiver, access.Index, state);
                    break;
                case MirMutableArrayElementAssignmentExpression assignment:
                    VisitAccess(assignment, assignment.Receiver, assignment.Index, state,
                        coveredByValueRead: IsCoveredByValueRead(assignment, state));
                    VisitExpression(assignment.Value, state);
                    // The store is guaranteed checked by this point on both backends.
                    RememberCheckedIndex(assignment.Receiver, assignment.Index, state);
                    break;
                default:
                    // Calls, host code and other unmodeled effects can invalidate a proof.
                    _unsupported = true;
                    break;
            }
        }

        private bool IsClosedCall(MirCallExpression call, State state)
        {
            if (call.NativeOperation is not null)
            {
                return IsClosedNativeCall(call);
            }

            // A local binding is a callable value, not a module function with a known body.
            if (state.Bindings.ContainsKey(call.FunctionName))
            {
                return false;
            }

            return closedCallees is not null && closedCallees.Contains(call.FunctionName);
        }

        // A store a[i] = value is in bounds when value always reads a[i] first: the read either is proven,
        // or is checked and throws the same out-of-bounds RangeError before the store executes. The value
        // and the index may only contain effect-free operations, so neither the array binding nor the
        // index changes between the read and the store, and nothing else can throw a different error first.
        private bool IsCoveredByValueRead(MirMutableArrayElementAssignmentExpression assignment, State state)
        {
            if (assignment.Receiver is not MirVariableExpression receiver
                || _assigned.Contains(receiver.Name)
                || !state.Bindings.ContainsKey(receiver.Name))
            {
                return false;
            }

            if (!IsEffectFree(assignment.Index) || !IsEffectFree(assignment.Value))
            {
                return false;
            }

            return ReadsElement(assignment.Value, receiver.Name, assignment.Index);
        }

        private static bool ReadsElement(MirExpression expression, string receiverName, MirExpression index)
        {
            switch (expression)
            {
                case MirMutableArrayElementAccessExpression access:
                    if (access.Receiver is MirVariableExpression variable
                        && variable.Name == receiverName
                        && access.Index.Equals(index))
                    {
                        return true;
                    }
                    return ReadsElement(access.Receiver, receiverName, index)
                        || ReadsElement(access.Index, receiverName, index);
                case MirArrayElementAccessExpression access:
                    return ReadsElement(access.Receiver, receiverName, index)
                        || ReadsElement(access.Index, receiverName, index);
                case MirBinaryExpression binary:
                    return ReadsElement(binary.Left, receiverName, index)
                        || ReadsElement(binary.Right, receiverName, index);
                case MirUnaryExpression unary:
                    return ReadsElement(unary.Operand, receiverName, index);
                case MirNumericConversionExpression conversion:
                    return ReadsElement(conversion.Operand, receiverName, index);
                case MirRecordFieldAccessExpression field:
                    return ReadsElement(field.Receiver, receiverName, index);
                default:
                    return false;
            }
        }

        // Every operand is evaluated, nothing is written, and the only possible failure is an array bounds check.
        private static bool IsEffectFree(MirExpression expression)
        {
            switch (expression)
            {
                case MirLiteralExpression:
                case MirVariableExpression:
                    return true;
                case MirUnaryExpression unary:
                    return unary.Operator is "-" or "~" or "!" && IsEffectFree(unary.Operand);
                case MirBinaryExpression binary:
                    if (binary.Operator is "&&" or "||" or "/" or "%" or "??")
                    {
                        return false;
                    }
                    return IsEffectFree(binary.Left) && IsEffectFree(binary.Right);
                case MirNumericConversionExpression conversion:
                    // Float-to-int conversions trap on overflow with a different error.
                    if (conversion.Kind is not (MirNumericConversionKind.IntToFloat or MirNumericConversionKind.StringFrom))
                    {
                        return false;
                    }
                    return IsEffectFree(conversion.Operand);
                case MirRecordFieldAccessExpression field:
                    return IsEffectFree(field.Receiver);
                case MirMutableArrayElementAccessExpression access:
                    return IsEffectFree(access.Receiver) && IsEffectFree(access.Index);
                case MirArrayElementAccessExpression access:
                    return !MirNativeOperations.IsArrayRangeIndex(access.Index)
                        && IsEffectFree(access.Receiver)
                        && IsEffectFree(access.Index);
                default:
                    return false;
            }
        }

        private void VisitListMutation(MirCallExpression call, State state)
        {
            MirExpression receiver = call.Arguments[0];
            if (!GetArrayArgument(receiver, state).LocalList && parameterMinimums is null)
            {
                if (calls is not null && receiver is MirVariableExpression list
                    && state.Bindings.GetValueOrDefault(list.Name)?.ListParameter is { } slot)
                {
                    calls.RequireLocalList(slot);
                }
                else
                {
                    _unsupported = true;
                }
            }
            // Mutating a proven growable list cannot resize a fixed array.
            foreach (MirExpression argument in call.Arguments) VisitExpression(argument, state);
        }

        private void VisitRecordField(MirRecordFieldAccessExpression field, State state)
        {
            // A field read observes the initialized value without exposing its record.
            MirVariableDeclarationStatement? owner = field.Receiver is MirVariableExpression local
                ? FindBinding(local.Name, state)?.ScalarRecordDeclaration
                : null;
            if (owner is null)
            {
                VisitExpression(field.Receiver, state);
            }
            if (_recordReads.TryGetValue(field, out MirVariableDeclarationStatement? previous) && !ReferenceEquals(previous, owner))
            {
                if (previous is not null) _exposedRecords.Add(previous);
                if (owner is not null) _exposedRecords.Add(owner);
                owner = null;
            }
            _recordReads[field] = owner;
        }

        private Binding? VisitAccess(MirExpression operation, MirExpression receiver, MirExpression index, State state,
            bool coveredByValueRead = false)
        {
            Binding? array = VisitArrayReceiver(receiver, state);
            VisitExpression(index, state);
            Range range = GetRange(index, state);
            Bounds bounds = range.Minimum is >= 0 ? Bounds.Nonnegative : Bounds.None;
            if (coveredByValueRead)
            {
                bounds = Bounds.InBounds;
            }
            else if (array is not null)
            {
                if (IndexIdentity(index, state) is { } identity
                    && state.CheckedIndices.TryGetValue(identity, out Limit checkedLength) && FitsArray(checkedLength, array))
                {
                    bounds = Bounds.InBounds;
                }
                else if (range.ExclusiveUpper is { } upper && FitsArray(upper, array))
                {
                    bounds |= Bounds.BelowLength;
                }
            }
            ArrayBoundsRefutation? refutation = receiver.Type is MirMutableArrayType { IsGrowable: false } && operation is not MirArrayElementAccessExpression
                ? RefuteLiteralIndex(index, array)
                : null;
            RecordAccess(operation, bounds, refutation);
            return array;
        }

        private void RecordAccess(MirExpression operation, Bounds bounds, ArrayBoundsRefutation? refutation = null)
        {
            // A shared expression must have the same evidence on every path that reaches it.
            if (_bounds.TryGetValue(operation, out AccessFacts previous))
            {
                bounds &= previous.Proven;
                if (previous.Refutation != refutation)
                {
                    refutation = null;
                }
            }
            _bounds[operation] = new AccessFacts(bounds, refutation);
        }

        private static ArrayBoundsRefutation? RefuteLiteralIndex(MirExpression index, Binding? array)
        {
            int? literal = index switch
            {
                MirLiteralExpression { Value: int value } => value,
                MirUnaryExpression { Operator: "-", Type.Identifier: "int", Operand: MirLiteralExpression { Value: int magnitude } }
                    => unchecked(-magnitude),
                _ => null,
            };
            if (literal is not int valueAtAccess)
            {
                return null;
            }
            if (valueAtAccess < 0)
            {
                return new ArrayBoundsRefutation(ArrayBoundsViolation.NegativeIndex, valueAtAccess);
            }
            // A minimum length can prove an access safe but cannot establish that it is out of bounds.
            if (array?.ArrayLength is { Variable: null, Offset: >= 0 } exactLength && valueAtAccess >= exactLength.Offset)
            {
                return new ArrayBoundsRefutation(ArrayBoundsViolation.IndexAtOrAboveLength, valueAtAccess, exactLength.Offset);
            }
            return null;
        }

        // Reading length or elements does not expose the backing storage.
        private Binding? VisitArrayReceiver(MirExpression receiver, State state)
        {
            if (receiver is MirVariableExpression variable)
            {
                return FindBinding(variable.Name, state);
            }
            VisitExpression(receiver, state);
            return null;
        }

        private Binding? FindBinding(string name, State state)
        {
            if (state.Bindings.TryGetValue(name, out Binding? binding))
            {
                return binding;
            }

            // Module values and other bindings outside the analyzed function are observable.
            _recordsRemainLocal = false;
            _unsupported |= AllowsModuleCalls;
            return null;
        }

        private static bool IsScalar(MirType type)
            => type is MirNamedType { Identifier: "int" or "number" or "float" or "boolean" or "string" or "void" };

        private void RememberCheckedIndex(MirExpression receiver, MirExpression index, State state)
        {
            // A check against a parameter's actual length does not prove the index is below its minimum length.
            if (receiver is MirVariableExpression variable
                && state.Bindings.GetValueOrDefault(variable.Name)?.ExactArrayLength is { } length
                && IndexIdentity(index, state) is { } identity
                && (!state.CheckedIndices.TryGetValue(identity, out Limit previous) || !Fits(previous, length)))
            {
                // A successful check proves the index usable in any local array of the same length or longer.
                state.CheckedIndices[identity] = length;
            }
        }

        private StableIndex? IndexIdentity(MirExpression expression, State state)
        {
            int offset = 0;
            if (expression is MirBinaryExpression { Type.Identifier: "int", Operator: "+",
                Right: MirLiteralExpression { Value: int constant } } add)
            {
                offset = constant;
                expression = add.Left;
            }
            MirRecordFieldId? field = null;
            if (expression is MirRecordFieldAccessExpression member)
            {
                field = member.FieldId;
                expression = member.Receiver;
            }

            return expression is MirVariableExpression variable
                && !_assigned.Contains(variable.Name)
                && state.Bindings.TryGetValue(variable.Name, out Binding? binding)
                ? new StableIndex(binding, field, offset)
                : null;
        }

        private static ArrayArgument GetArrayArgument(MirExpression expression, State state)
        {
            if (expression.Type is MirMutableArrayType { IsGrowable: true })
            {
                bool local = IsLocalListAllocation(expression) || expression is MirVariableExpression list
                    && state.Bindings.GetValueOrDefault(list.Name)?.LocalList == true;
                return new ArrayArgument(null, null, LocalList: local);
            }
            if (expression.Type is not MirMutableArrayType { IsGrowable: false })
            {
                return default;
            }
            if (FixedAllocationLength(expression) is MirLiteralExpression { Value: int allocated and > 0 })
            {
                return new ArrayArgument(allocated, null);
            }
            if (expression is not MirVariableExpression variable
                || !state.Bindings.TryGetValue(variable.Name, out Binding? binding))
            {
                return default;
            }
            int? length = binding.ArrayLength is { Variable: null, Offset: > 0 } constant ? constant.Offset : null;
            return new ArrayArgument(length, binding.ArrayParameter);
        }

        private static bool IsLocalListAllocation(MirExpression value)
            => value is MirCallExpression { NativeOperation: MirNativeOperation.MutableListCreate } call
                && MirNativeOperations.IsValid(call);

        private static MirExpression? FixedAllocationLength(MirExpression expression) => expression switch
        {
            MirMutableArrayConstructionExpression { MutableArrayType.IsGrowable: false } allocation => allocation.Length,
            MirCallExpression { NativeOperation: MirNativeOperation.MutableArrayFilled } filled
                when MirNativeOperations.IsValid(filled) => filled.Arguments[0],
            _ => null,
        };

        private static bool FitsArray(Limit upper, Binding array)
            => array.ExactArrayLength is { } exact && Fits(upper, exact)
                || array.MinimumArrayLength is int minimum && Fits(upper, new Limit(null, minimum));

        private Limit? KnownArrayLength(MirExpression expression, State state)
            => FixedAllocationLength(expression) is { } length ? StableLimit(length, state)
                : expression is MirVariableExpression variable
                    ? state.Bindings.GetValueOrDefault(variable.Name)?.ExactArrayLength
                    : null;

        private static bool Fits(Limit upper, Limit length)
            => upper == length
                || upper.Variable is null && length.Variable is null && upper.Offset <= length.Offset;

        private Limit? ComparisonUpperBound(MirBinaryExpression comparison, State state, string? operation = null)
        {
            if (comparison.Right.Type.Identifier != "int")
            {
                return null;
            }
            Limit? limit = StableLimit(comparison.Right, state);
            string relation = operation ?? comparison.Operator;
            if (relation == "<")
            {
                return limit;
            }
            if (relation != "<=" || limit is not { } inclusive)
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

        private void AssumeCondition(MirExpression condition, State state, bool holds = true)
        {
            if (condition is not MirBinaryExpression test)
            {
                return;
            }
            if ((test.Operator == "&&" && holds) || (test.Operator == "||" && !holds))
            {
                AssumeCondition(test.Left, state, holds);
                AssumeCondition(test.Right, state, holds);
                return;
            }
            if (test.Left is not MirVariableExpression { Type.Identifier: "int" } index
                || !state.Bindings.TryGetValue(index.Name, out Binding? binding))
            {
                return;
            }

            string relation = holds ? test.Operator : test.Operator switch
            {
                "<" => ">=",
                "<=" => ">",
                ">" => "<=",
                ">=" => "<",
                _ => string.Empty,
            };
            state.Ranges.TryGetValue(binding, out Range current);
            if (test.Right is MirLiteralExpression { Value: 0 } && relation is ">" or ">=")
            {
                int minimum = relation == ">" ? 1 : 0;
                state.Ranges[binding] = current with { Minimum = Math.Max(minimum, current.Minimum ?? minimum) };
            }
            else if (relation is "<" or "<=" && ComparisonUpperBound(test, state, relation) is { } bound)
            {
                state.Ranges[binding] = current with { ExclusiveUpper = bound };
            }
        }

        private Limit? StableLimit(MirExpression expression, State state)
            => expression switch
            {
                MirLiteralExpression { Value: int constant } => new Limit(null, constant),
                MirVariableExpression variable when !_assigned.Contains(variable.Name)
                    && state.Bindings.TryGetValue(variable.Name, out Binding? binding) => binding.ScalarAlias ?? new Limit(binding, 0),
                MirBinaryExpression { Operator: "+", Type.Identifier: "int", Left: MirVariableExpression variable,
                    Right: MirLiteralExpression { Value: 1 } }
                    when !_assigned.Contains(variable.Name)
                    && state.Bindings.TryGetValue(variable.Name, out Binding? binding) => new Limit(binding, 1),
                MirMutableArrayLengthExpression { Receiver: MirVariableExpression array }
                    when state.Bindings.TryGetValue(array.Name, out Binding? binding) => binding.ExactArrayLength,
                MirArrayLengthExpression { Receiver: MirVariableExpression readonlyArray }
                    when state.Bindings.TryGetValue(readonlyArray.Name, out Binding? binding) => binding.ExactArrayLength,
                _ => null,
            };

        private static Range GetRange(MirExpression expression, State state)
        {
            if (expression is MirLiteralExpression { Value: int constant })
            {
                return new Range(constant, constant < int.MaxValue ? new Limit(null, constant + 1) : null, IsIntegral: true);
            }
            if (expression is MirVariableExpression variable && state.Bindings.TryGetValue(variable.Name, out Binding? binding)
                && state.Ranges.TryGetValue(binding, out Range current))
            {
                return current;
            }
            if (expression is MirRecordFieldAccessExpression { Receiver: MirVariableExpression record } field
                && state.Bindings.TryGetValue(record.Name, out Binding? recordBinding)
                && recordBinding.RecordFields is { } fields && fields.TryGetValue(field.FieldId, out Range fieldRange))
            {
                return fieldRange;
            }
            if (expression is MirBinaryExpression
                { Operator: "%", Type.Identifier: "int", Right: MirLiteralExpression { Value: int modulus } } remainder
                && modulus > 0)
            {
                int minimum = GetRange(remainder.Left, state).Minimum is >= 0 ? 0 : 1 - modulus;
                return new Range(minimum, new Limit(null, modulus));
            }
            if (expression is MirCallExpression { NativeOperation: MirNativeOperation.CsrRowStart } csr
                && MirNativeOperations.IsValid(csr))
            {
                return new Range(0, null, IsIntegral: true);
            }
            if (expression is MirCallExpression { NativeOperation: MirNativeOperation.StringCodeAt })
            {
                return new Range(0, new Limit(null, 65536));
            }
            if (expression is MirBinaryExpression { Type.Identifier: "int", Operator: "+" or "*" } arithmetic)
            {
                return NonnegativeArithmeticRange(arithmetic, state);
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
