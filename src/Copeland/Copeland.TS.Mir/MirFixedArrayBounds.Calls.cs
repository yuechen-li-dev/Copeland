namespace Copeland.TS.Mir;

public sealed partial class MirFixedArrayBounds
{
    private readonly record struct ParameterSlot(string Function, int Index);
    private readonly record struct ArrayArgument(int? Length, ParameterSlot? Forwarded, bool LocalList = false);

    private static bool IsSynchronous(MirFunction function)
        => !function.IsAsync && !function.IsGenerator && !function.IsRemote && function.ComponentState is null;

    private static bool IsClosedNativeCall(MirCallExpression call)
        => call.NativeOperation is (MirNativeOperation.StringSplit
            or MirNativeOperation.StringIndexOf or MirNativeOperation.StringIndexOfFrom
            or MirNativeOperation.StringCodeAt
            or MirNativeOperation.StringSlice or MirNativeOperation.StringJoin
            or MirNativeOperation.ArrayRangeLength or MirNativeOperation.ArrayRangeIndex or MirNativeOperation.ArrayRangeProvenIndex
            or MirNativeOperation.StringFromCode)
            && MirNativeOperations.IsValid(call);

    private sealed class ModuleCalls(
        IReadOnlyDictionary<string, MirFunction> functions,
        IReadOnlySet<string> exports)
    {
        private readonly Dictionary<ParameterSlot, List<ArrayArgument>> _arguments = [];
        private readonly Dictionary<ParameterSlot, bool> _localListArguments = [];
        private readonly HashSet<ParameterSlot> _appendedListParameters = [];
        private bool _complete = true;

        public static Dictionary<string, Dictionary<int, int>> InferParameterMinimums(MirProgram program, IReadOnlySet<string> exports)
        {
            // Analyze a closed synchronous module so no host callback or indirect call can
            // introduce a caller or resize an otherwise private JavaScript array.
            if (program.NpmImports.Count != 0 || program.JavaScriptHostImports.Count != 0 || program.PackageImports.Count != 0
                || program.Flows.Count != 0 || program.Tables.Count != 0 || program.ModuleValues.Count != 0
                || program.ExecutableArtifacts.Count != 0 || program.PresentationAdapter is not null
                || program.Functions.Any(function => !IsSynchronous(function) || function.SuspensionAutomaton is not null)
                || !program.Functions.Any(function => !exports.Contains(function.Name)
                    && function.Parameters.Any(parameter => parameter.Type is MirMutableArrayType { IsGrowable: false })))
            {
                return new(StringComparer.Ordinal);
            }

            var calls = new ModuleCalls(program.Functions.ToDictionary(function => function.Name, StringComparer.Ordinal), exports);
            foreach (MirFunction function in program.Functions)
            {
                if (new Analysis(calls).Analyze(function) is null || !calls._complete)
                {
                    return new(StringComparer.Ordinal);
                }
            }
            return calls._appendedListParameters.All(slot => calls._localListArguments.GetValueOrDefault(slot))
                ? calls.Resolve()
                : new(StringComparer.Ordinal);
        }

        public void RequireLocalList(ParameterSlot slot) => _appendedListParameters.Add(slot);

        public void Record(MirCallExpression call, ArrayArgument[] arguments)
        {
            if (!functions.TryGetValue(call.FunctionName, out MirFunction? function)
                || function.Parameters.Count != arguments.Length)
            {
                _complete = false;
                return;
            }
            if (exports.Contains(function.Name))
            {
                return;
            }
            for (int index = 0; index < arguments.Length; index++)
            {
                if (function.Parameters[index].Type is not MirMutableArrayType array)
                {
                    continue;
                }
                var slot = new ParameterSlot(function.Name, index);
                if (array.IsGrowable)
                {
                    // Every direct caller must supply its own fresh list. An
                    // exported list parameter or indirect alias proves nothing.
                    _localListArguments[slot] = arguments[index].LocalList
                        && _localListArguments.GetValueOrDefault(slot, true);
                    continue;
                }
                if (!_arguments.TryGetValue(slot, out List<ArrayArgument>? incoming))
                {
                    incoming = [];
                    _arguments.Add(slot, incoming);
                }
                incoming.Add(arguments[index]);
            }
        }

        private Dictionary<string, Dictionary<int, int>> Resolve()
        {
            var lengths = new Dictionary<string, Dictionary<int, int>>(StringComparer.Ordinal);
            var ready = new Queue<ParameterSlot>();
            var dependents = new Dictionary<ParameterSlot, List<ParameterSlot>>();
            var pending = new Dictionary<ParameterSlot, (int Minimum, int Remaining)>();
            foreach (var (slot, incoming) in _arguments)
            {
                if (incoming.Any(argument => argument is { Length: null, Forwarded: null }))
                {
                    continue;
                }
                int minimum = incoming.Min(argument => argument.Length ?? int.MaxValue);
                ParameterSlot[] forwarded = incoming.Where(argument => argument.Forwarded.HasValue)
                    .Select(argument => argument.Forwarded!.Value).Distinct().ToArray();
                if (forwarded.Length == 0)
                {
                    AddLength(slot, minimum);
                    continue;
                }
                pending.Add(slot, (minimum, forwarded.Length));
                foreach (ParameterSlot caller in forwarded)
                {
                    if (!dependents.TryGetValue(caller, out List<ParameterSlot>? targets))
                    {
                        targets = [];
                        dependents.Add(caller, targets);
                    }
                    targets.Add(slot);
                }
            }

            // Every possible caller must provide a length. Unknown inputs and cycles never become ready.
            while (ready.TryDequeue(out ParameterSlot caller))
            {
                if (!dependents.TryGetValue(caller, out List<ParameterSlot>? targets))
                {
                    continue;
                }
                foreach (ParameterSlot target in targets)
                {
                    var (minimum, remaining) = pending[target];
                    minimum = Math.Min(minimum, lengths[caller.Function][caller.Index]);
                    pending[target] = (minimum, remaining - 1);
                    if (remaining == 1)
                    {
                        AddLength(target, minimum);
                    }
                }
            }
            return lengths;

            void AddLength(ParameterSlot slot, int minimum)
            {
                if (!lengths.TryGetValue(slot.Function, out Dictionary<int, int>? parameters))
                {
                    parameters = [];
                    lengths.Add(slot.Function, parameters);
                }
                parameters.Add(slot.Index, minimum);
                ready.Enqueue(slot);
            }
        }
    }
}
