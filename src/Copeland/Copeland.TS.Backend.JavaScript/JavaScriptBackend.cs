using Copeland.TS.Mir;

namespace Copeland.TS.Backend.JavaScript;

public static partial class JavaScriptBackend
{
    private const string TableCountSlot = "Symbol.for(\"copeland.ts.table-runtime.v1:count\")";
    private static string SnapshotCount(string value) => $"{value}[{TableCountSlot}]";

    private enum AsyncStateKind
    {
        Statement,
        Return,
        Branch,
        Jump,
        Await,
        Evaluate,
        Propagate,
    }

    private sealed class AsyncState(
        int id,
        AsyncStateKind kind,
        MirStatement? statement,
        int nextState,
        int thenState = -1,
        int elseState = -1,
        MirFrameSlotId? awaitedComputationSlot = null,
        MirExpression? condition = null,
        MirFrameSlotId? valueSlot = null,
        MirExpression? expression = null,
        MirPropagationTarget? propagationTarget = null,
        int handlerState = -1,
        MirFrameSlotId? handlerErrorSlot = null)
    {
        public int Id { get; } = id;
        public AsyncStateKind Kind { get; } = kind;
        public MirStatement? Statement { get; } = statement;
        public int NextState { get; } = nextState;
        public int ThenState { get; } = thenState;
        public int ElseState { get; } = elseState;
        public MirFrameSlotId? AwaitedComputationSlot { get; } = awaitedComputationSlot;
        public MirExpression? Condition { get; } = condition;
        public MirFrameSlotId? ValueSlot { get; } = valueSlot;
        public MirExpression? Expression { get; } = expression;
        public MirPropagationTarget? PropagationTarget { get; } = propagationTarget;
        public int HandlerState { get; } = handlerState;
        public MirFrameSlotId? HandlerErrorSlot { get; } = handlerErrorSlot;
    }
    private const string UnsupportedDiagnosticId = "COPE-JS-0001";
    private const string InvalidDiagnosticId = "COPE-JS-0002";
    private static readonly AsyncLocal<Stack<EmittedExpression?>?> ContinueIncrements = new();
    private static readonly AsyncLocal<bool> ModuleFactoryEmission = new();
    private static readonly AsyncLocal<bool> UsesNativeStrings = new();
    private static readonly AsyncLocal<bool> UsesCollectionScratch = new();
    private static readonly AsyncLocal<bool> UsesArrayRanges = new();
    private static readonly AsyncLocal<bool> UsesTensorMatMul = new();
    private static readonly AsyncLocal<bool> UsesTensorCsrMatVec = new();
    private static readonly AsyncLocal<bool> UsesCsrDotTiling = new();
    private static readonly AsyncLocal<bool> UsesCsrBatch = new();
    private static readonly AsyncLocal<bool> UsesIntegerRuntime = new();

    public static string GetEnumFactoryName(string enumName, string caseName)
        => "__cope_enum_" + EncodeModuleIdentity(enumName) + "_" + EncodeModuleIdentity(caseName);

    public static string GetRecordFactoryName(MirRecordTypeId recordId)
        => "__cope_record_" + EncodeModuleIdentity(recordId.Value);

    internal static string GetNodeResultFactoryName(MirResultType result)
        => "__cope_node_result_" + EncodeModuleIdentity(NodeResultTypeIdentity(result));

    private static string NodeResultTypeIdentity(MirType type) => type switch
    {
        MirNamedType { Identifier: "float" or "number" } => "named:float",
        MirArrayType array => "array(" + NodeResultTypeIdentity(array.ElementType) + ")",
        MirResultType result => "result(" + NodeResultTypeIdentity(result.SuccessType) + ","
            + NodeResultTypeIdentity(result.ErrorType) + ")",
        _ => MirTypeIdentity(type),
    };

    private static string EncodeModuleIdentity(string value)
        => string.Concat(value.Select(character => ((int)character).ToString("x4", System.Globalization.CultureInfo.InvariantCulture)));

    private static string RecordConstructionName(MirRecordDefinition record, GeneratedNames names)
        => ModuleFactoryEmission.Value ? GetRecordFactoryName(record.Id) : names.RecordConstructor(record);

    private static bool IsProduction(GeneratedNames names)
        => names.Profile == JavaScriptEmissionProfile.Production;

    // Production records store each field under its declared name, so a record instance has the same
    // own properties, in the same order, as the object a TypeScript program would write. That makes
    // records directly usable as JSON.stringify input. "__proto__" cannot be an ordinary property name
    // in an object literal or an assignment, so it gets a slot name no other field uses.
    internal static string ProductionRecordFieldName(MirRecordDefinition record, MirRecordFieldDefinition field)
    {
        if (HasDeclaredPropertyName(field))
        {
            return field.Name;
        }
        int index = FindIndex(record.Fields, field);
        string slot = "$f" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        while (record.Fields.Any(candidate => candidate.Name == slot))
        {
            slot += "$";
        }
        return slot;
    }

    internal static bool HasDeclaredPropertyName(MirRecordFieldDefinition field) => field.Name != "__proto__";

    internal static string ProductionRecordLiteral(MirRecordDefinition record, IReadOnlyList<string> values)
    {
        IEnumerable<string> properties = record.Fields.Select((field, index) => $"{ProductionRecordFieldName(record, field)}: {values[index]}");
        return $"{{ {string.Join(", ", properties)} }}";
    }

    internal static string ProductionEnumPayloadName(int index)
        => "$p" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string ProductionEnumSingletonName(GeneratedNames names, EnumInfo enumInfo, MirEnumCase enumCase)
    {
        int index = FindIndex(enumInfo.Definition.Cases, enumCase);
        return names.TypeToken(enumInfo) + "_case_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static int FindIndex<T>(IReadOnlyList<T> values, T value)
        where T : class
    {
        for (int index = 0; index < values.Count; index += 1)
        {
            if (ReferenceEquals(values[index], value) || EqualityComparer<T>.Default.Equals(values[index], value))
            {
                return index;
            }
        }

        throw new InvalidOperationException("Generated JavaScript representation could not locate a declared member.");
    }

    public static JavaScriptCompilation Emit(MirProgram program)
    {
        return Emit(program, options: null);
    }

    public static JavaScriptCompilation Emit(MirProgram program, JavaScriptEmissionOptions? options)
    {
        ArgumentNullException.ThrowIfNull(program);
        program = RemoveRemoteImplementationBodies(program);
        JavaScriptEmissionOptions effectiveOptions = options ?? new JavaScriptEmissionOptions();
        if (!Enum.IsDefined(effectiveOptions.Profile))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Unsupported JavaScript emission profile.");
        }
        if (!Enum.IsDefined(effectiveOptions.RuntimeTarget))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Unsupported JavaScript runtime target.");
        }

        var diagnostics = MirValidator.Validate(program)
            .Select(diagnostic => new JavaScriptDiagnostic(InvalidDiagnosticId, $"Invalid MIR: {diagnostic.Message}"))
            .ToList();
        if (diagnostics.Count > 0)
        {
            return new JavaScriptCompilation(null, diagnostics);
        }
        if (program.PresentationAdapter is { CommitProtocol: MirPresentationCommitProtocol.None }
            && ComponentStateRuntime.IsRequired(program))
        {
            diagnostics.Add(new JavaScriptDiagnostic("COPE-VIEW-0004", "This View target requires a qualified lifecycle adapter for state, ownership, or viewport subscriptions."));
            return new JavaScriptCompilation(null, diagnostics);
        }
        if (program.Functions.Any(function => ContainsInlineCSharp(function.Body)))
        {
            diagnostics.Add(new JavaScriptDiagnostic("COPE-JS-CSHARP-0001", "Inline C# is available only on the CLR backend."));
            return new JavaScriptCompilation(null, diagnostics);
        }
        foreach (MirNpmImport import in program.NpmImports.Where(import => !import.IsAvailableToJavaScript))
        {
            diagnostics.Add(new JavaScriptDiagnostic(UnsupportedDiagnosticId, $"npm import '{import.LocalBinding}' is unavailable for the JavaScript backend."));
        }
        if (effectiveOptions.RuntimeTarget != JavaScriptRuntimeTarget.Browser && program.JavaScriptHostImports.Count > 0)
        {
            diagnostics.Add(new JavaScriptDiagnostic("COPE-JS-BROWSER-0001", "Browser host contracts require the Browser JavaScript runtime target."));
        }
        if (effectiveOptions.RuntimeTarget != JavaScriptRuntimeTarget.Browser && ComponentStateRuntime.IsRequired(program))
        {
            diagnostics.Add(new JavaScriptDiagnostic("COPE-JS-COMPONENT-ON-0001", "Component endpoints require the Browser JavaScript target and its canonical component-frame registry."));
        }
        if (diagnostics.Count > 0)
        {
            return new JavaScriptCompilation(null, diagnostics);
        }
        if (effectiveOptions.Profile == JavaScriptEmissionProfile.Production)
        {
            program = MirLocalFlowLowering.Apply(MirDirectCaptureLowering.Apply(program, effectiveOptions.BoundaryFunctionNames));
            program = MirScratchListLowering.Apply(program);
        }
        EnumCatalog catalog = ValidateProgram(program, diagnostics);
        if (diagnostics.Count > 0)
        {
            return new JavaScriptCompilation(null, diagnostics);
        }

        bool usesTsonTransport = effectiveOptions.UseNugetWorker || ProgramUsesTsonTransport(program);
        MirTsonEncodingPlan[] javascriptTsonPlans = program.TsonEncodingPlans
            .Where(plan => plan.RootType is not MirRecordType { DisplayName: var name }
                || !name.StartsWith("__NpmTransport_", StringComparison.Ordinal))
            .ToArray();
        ResultCatalog results = ResultCatalog.Create(program, usesTsonTransport);
        bool usesUnwrap = ProgramUsesUnwrap(program);
        bool usesTryExcept = ProgramUsesTryExcept(program);
        bool usesCallables = ProgramUsesCallables(program);
        bool usesCapturedCallables = ProgramUsesCapturedCallables(program);
        bool usesSharedBrowserInteropRuntime = program.JavaScriptHostImports.Count > 0
            || effectiveOptions.EmitModuleFactories;
        bool usesAsync = usesTsonTransport || program.Functions.Any(function => function.IsAsync || function.IsRemote)
            || program.NpmImports.Any(import => import.IsFallible);
        bool previousNativeStrings = UsesNativeStrings.Value;
        UsesNativeStrings.Value = false;
        bool previousCollectionScratch = UsesCollectionScratch.Value;
        UsesCollectionScratch.Value = false;
        bool previousArrayRanges = UsesArrayRanges.Value;
        UsesArrayRanges.Value = false;
        bool previousTensorMatMul = UsesTensorMatMul.Value;
        UsesTensorMatMul.Value = false;
        bool previousTensorCsrMatVec = UsesTensorCsrMatVec.Value;
        UsesTensorCsrMatVec.Value = false;
        bool previousCsrDotTiling = UsesCsrDotTiling.Value;
        UsesCsrDotTiling.Value = false;
        bool previousCsrBatch = UsesCsrBatch.Value;
        UsesCsrBatch.Value = false;
        bool previousIntegerRuntime = UsesIntegerRuntime.Value;
        UsesIntegerRuntime.Value = false;
        bool previousModuleFactoryEmission = ModuleFactoryEmission.Value;
        ModuleFactoryEmission.Value = effectiveOptions.EmitModuleFactories;
        try
        {
        GeneratedNames names = GeneratedNames.Create(program, catalog, results, usesUnwrap, usesTryExcept, effectiveOptions);
        names.Catalog = catalog;
        if (effectiveOptions.UseNugetWorker)
        {
            names.NugetCalls = [];
        }
        var writer = new JavaScriptTextWriter(
            names.Document,
            names.GeneratedDefinitions,
            effectiveOptions.EnableGeneratedDefinitionReachability,
            effectiveOptions.Profile);
        if (program.PresentationAdapter is not null)
        {
            ComponentStateRuntime.EmitViewChildShapes(writer);
        }
        if (ComponentStateRuntime.IsRequired(program))
        {
            writer.WriteLine(ComponentStateRuntime.RendererImport(program));
            writer.WriteLine(ComponentStateRuntime.FrameImport);
        }
        foreach (MirNpmImport npm in program.NpmImports.OrderBy(import => import.PackageName, StringComparer.Ordinal).ThenBy(import => import.ExportName, StringComparer.Ordinal).ThenBy(import => import.LocalBinding, StringComparer.Ordinal))
        {
            string localBinding = JavaScriptIdentifierEncoder.Encode(npm.LocalBinding);
            if (npm.IsFallible)
            {
                writer.WriteLine($"const {localBinding} = () => import({JavaScriptLiteralWriter.WriteString(npm.PackageName)});");
                continue;
            }
            string exportName = JavaScriptIdentifierEncoder.Encode(npm.ExportName);
            string specifier = string.Equals(exportName, localBinding, StringComparison.Ordinal)
                ? exportName
                : exportName + " as " + localBinding;
            writer.WriteLine($"import {{ {specifier} }} from {JavaScriptLiteralWriter.WriteString(npm.PackageName)};");
        }
        foreach (MirJavaScriptHostImport host in program.JavaScriptHostImports.OrderBy(import => import.ModuleSpecifier, StringComparer.Ordinal).ThenBy(import => import.ExportName, StringComparer.Ordinal).ThenBy(import => import.LocalBinding, StringComparer.Ordinal))
        {
            if (ComponentStateRuntime.IsProjectionImport(host)) continue;
            string exportName = JavaScriptIdentifierEncoder.Encode(host.ExportName);
            string localBinding = JavaScriptIdentifierEncoder.Encode(host.LocalBinding);
            string specifier = string.Equals(exportName, localBinding, StringComparison.Ordinal)
                ? exportName
                : exportName + " as " + localBinding;
            writer.WriteLine($"import {{ {specifier} }} from {JavaScriptLiteralWriter.WriteString(host.ModuleSpecifier)};");
        }
        writer.WriteLine("\"use strict\";");
        if (program.NpmImports.Any(import => import.IsFallible))
        {
            EmitFallibleNpmRuntime(writer);
        }
        foreach (MirNpmImport host in program.NpmImports.Where(import => import.PresentationHost))
        {
            string identity = host.PackageName + "/" + host.ExportName;
            writer.WriteLine($"__cope_view_hosts.set({JavaScriptIdentifierEncoder.Encode(host.LocalBinding)}, {JavaScriptLiteralWriter.WriteString(identity)});");
        }
        if (ComponentStateRuntime.IsRequired(program))
        {
            ComponentStateRuntime.Emit(writer, ComponentStateRuntime.IsVue(program), program.PresentationAdapter is not null);
        }

        if (usesAsync)
        {
            writer.WriteLine();
            EmitAsyncRuntime(writer);
        }

        if (usesTsonTransport)
        {
            writer.WriteLine();
            if (effectiveOptions.UseNugetWorker) EmitNugetTransportRuntime(writer);
            else EmitTsonTransportRuntime(writer);
        }

        if (usesCallables)
        {
            writer.WriteLine();
            EmitCallableRuntime(writer, usesCapturedCallables, usesSharedBrowserInteropRuntime, IsProduction(names));
        }

        bool usesValueRuntime = catalog.Enums.Count > 0 || catalog.Records.Count > 0
            || program.Tables.Count > 0 || results.Types.Count > 0 || usesTryExcept;
        if (usesValueRuntime)
        {
            writer.WriteLine();
            EmitValueRuntime(
                writer,
                javascriptTsonPlans,
                catalog,
                results,
                names,
                usesUnwrap,
                usesTryExcept,
                usesTsonTransport,
                usesSharedBrowserInteropRuntime,
                program.Functions.Any(function => function.Body.Any(StatementUsesTableWith)),
                effectiveOptions.EmitNodeInterop);
        }

        List<(string Name, int Start, int End)>? projectFunctions = effectiveOptions.CaptureProjectSections ? [] : null;
        int functionStart = projectFunctions is null ? 0 : writer.MarkSectionBoundary();
        int runtimeEnd = functionStart;
        foreach (MirFunction function in program.Functions)
        {
            writer.WriteLine();
            if (function.IsRemote)
            {
                EmitRemoteFunction(writer, function, catalog, results, names, effectiveOptions);
            }
            else
            {
                bool isTransition = program.Functions.Any(owner => owner.ComponentState?.Endpoints.Any(endpoint => endpoint.TransitionFunction == function.Name) == true);
                EmitFunction(writer, function, catalog, results, names,
                    effectiveOptions.BoundaryFunctionNames.Contains(function.Name) || isTransition, isTransition,
                    effectiveOptions.NodeArraySnapshotCandidates.Contains(function.Name));
            }
            if (projectFunctions is not null)
            {
                int functionEnd = writer.MarkSectionBoundary();
                projectFunctions.Add((function.Name, functionStart, functionEnd));
                functionStart = functionEnd;
            }
        }

        foreach (MirFlowDefinition flow in program.Flows)
        {
            writer.WriteLine();
            EmitFlow(writer, flow);
        }

        if (effectiveOptions.EmitModuleInitializers)
        {
            foreach (MirModuleValue value in program.ModuleValues)
            {
                writer.WriteLine($"const {JavaScriptIdentifierEncoder.Encode(value.Name)} = {JavaScriptIdentifierEncoder.Encode(value.InitializerFunction)}();");
            }
        }

        if (names.UsesWebSleep)
        {
            if (!usesAsync) EmitAsyncRuntime(writer);
            writer.WriteLine("""
                function __cope_web_sleep(milliseconds) {
                    const pending = __cope_async_pending();
                    globalThis.setTimeout(() => pending.resolve(undefined), milliseconds);
                    return pending;
                }
                """);
        }
        if (UsesNativeStrings.Value) NativeStringRuntime.Emit(writer, IsProduction(names));
        EmitJsonRuntime(writer, catalog, results, names);
        // Map.get into a tagged Option reads the value once into this slot; no user code runs between.
        if (UsesCollectionScratch.Value) writer.WriteLine("let __cope_collection_scratch;");
        if (UsesArrayRanges.Value) ArrayRangeRuntime.Emit(writer);
        if (UsesTensorMatMul.Value) TensorMatMulRuntime.Emit(writer);
        if (UsesTensorCsrMatVec.Value || UsesCsrDotTiling.Value)
        {
            TensorCsrMatVecRuntime.Emit(writer, UsesTensorCsrMatVec.Value, UsesCsrDotTiling.Value);
        }
        if (UsesCsrBatch.Value) CsrBatchRuntime.Emit(writer);
        if (UsesIntegerRuntime.Value) IntegerRuntime.Emit(writer);
        if (!usesValueRuntime && names.UsesBoundaryPanic)
        {
            EmitInvariantPanic(writer, names);
        }
        names.EmitArrayHelpers(writer);
        JavaScriptNodeProjectionBindings? sharedNodeProjections = null;
        if (effectiveOptions.EmitNodeInterop && effectiveOptions.CaptureProjectSections)
        {
            sharedNodeProjections = names.AllocateNodeProjections();
            writer.WriteLine(NodeInteropEmitter.ProjectionRuntime(sharedNodeProjections.Check, sharedNodeProjections.CopyArray));
        }
        string sourceText = writer.ToString();
        if (effectiveOptions.Profile == JavaScriptEmissionProfile.Symbolic)
        {
            SymbolicJavaScriptVocabulary.ValidateIdentifierFile(sourceText);
        }

        var compilation = new JavaScriptCompilation(sourceText, [], writer.ReachabilityReport)
        {
            NodeArraySnapshotHelper = names.NodeArraySnapshotHelper,
            NodeArraySnapshotFunctions = names.NodeArraySnapshotFunctions,
            SharedNodeProjections = sharedNodeProjections,
            NugetCalls = names.NugetCalls ?? [],
            ProjectSections = projectFunctions is null ? null : new JavaScriptProjectSections(
                sourceText[..writer.GetRenderedOffset(runtimeEnd)] + sourceText[writer.GetRenderedOffset(functionStart)..],
                projectFunctions.ToDictionary(
                    item => item.Name,
                    item => sourceText[writer.GetRenderedOffset(item.Start)..writer.GetRenderedOffset(item.End)],
                    StringComparer.Ordinal)),
        };
        return compilation;
        }
        finally
        {
            ModuleFactoryEmission.Value = previousModuleFactoryEmission;
            UsesNativeStrings.Value = previousNativeStrings;
            UsesCollectionScratch.Value = previousCollectionScratch;
            UsesArrayRanges.Value = previousArrayRanges;
            UsesTensorMatMul.Value = previousTensorMatMul;
            UsesTensorCsrMatVec.Value = previousTensorCsrMatVec;
            UsesCsrDotTiling.Value = previousCsrDotTiling;
            UsesCsrBatch.Value = previousCsrBatch;
            UsesIntegerRuntime.Value = previousIntegerRuntime;
        }
    }

    private static MirProgram RemoveRemoteImplementationBodies(MirProgram program)
    {
        if (!program.Functions.Any(function => function.IsRemote))
        {
            return program;
        }

        MirFunction[] functions = program.Functions
            .Select(function => function.IsRemote
                ? new MirFunction(
                    function.Name,
                    function.Parameters,
                    function.ReturnType,
                    [],
                    [],
                    isAsync: false,
                    isGenerator: false,
                    suspensionAutomaton: null,
                    isRemote: true)
                : function)
            .ToArray();
        return new MirProgram(
            program.Enums,
            program.Records,
            program.Tables,
            program.TsonEncodingPlans,
            program.NpmImports,
            functions,
            program.CSharpUsings,
            program.CSharpSourcePath,
            program.Flows,
            program.JavaScriptHostImports,
            program.PackageImports)
        {
            ModuleValues = program.ModuleValues,
        };
    }

    private static void EmitFlow(JavaScriptTextWriter writer, MirFlowDefinition flow)
    {
        if (flow.Execution is { } execution)
        {
            writer.WriteLine($"const {JavaScriptIdentifierEncoder.Encode(flow.Name)} = Object.freeze({{");
            writer.Indent();
            writer.WriteLine($"start: {JavaScriptIdentifierEncoder.Encode(execution.StartFunction)},");
            writer.WriteLine($"step: {JavaScriptIdentifierEncoder.Encode(execution.StepFunction)},");
            writer.Unindent();
            writer.WriteLine("});");
            return;
        }
        string flowName = JavaScriptIdentifierEncoder.Encode(flow.Name);
        var fieldsById = flow.BoardFields.ToDictionary(field => field.Id, field => field.Name);
        writer.WriteLine($"const {flowName} = Object.freeze({{");
        writer.Indent();
        writer.WriteLine("start() {");
        writer.Indent();
        string boardInitializers = string.Join(", ", flow.BoardFields.Select(field => JavaScriptIdentifierEncoder.Encode(field.Name) + ": " + EmitFlowExpression(field.Initializer, fieldsById)));
        writer.WriteLine("let board = { " + boardInitializers + " };");
        writer.WriteLine($"let state = {JavaScriptLiteralWriter.WriteString(flow.InitialState)};");
        writer.WriteLine("let terminal = false;");
        writer.WriteLine("let sending = false;");
        writer.WriteLine("let revision = 0;");
        writer.WriteLine("const result = (kind, fromState, toState, event, value = null, error = null) => Object.freeze({ kind, fromState, toState, event, revision, terminal, value, error });");
        writer.WriteLine("const session = {");
        writer.Indent();
        writer.WriteLine("get state() { return state; },");
        writer.WriteLine("get board() { return Object.freeze({ ...board }); },");
        writer.WriteLine("get terminal() { return terminal; },");
        writer.WriteLine("get revision() { return revision; },");
        foreach (MirFlowEvent @event in flow.Events)
        {
            EmitFlowSend(writer, flow, @event, fieldsById);
        }
        writer.Unindent();
        writer.WriteLine("};");
        writer.WriteLine("return Object.freeze(session);");
        writer.Unindent();
        writer.WriteLine("},");
        writer.Unindent();
        writer.WriteLine("});");
    }

    private static void EmitFlowSend(JavaScriptTextWriter writer, MirFlowDefinition flow, MirFlowEvent @event, IReadOnlyDictionary<MirRecordFieldId, string> fieldsById)
    {
        string method = "send" + JavaScriptIdentifierEncoder.Encode(@event.Name);
        string parameters = string.Join(", ", @event.Payloads.Select(payload => JavaScriptIdentifierEncoder.Encode(payload.Name)));
        writer.WriteLine($"{method}({parameters}) {{");
        writer.Indent();
        writer.WriteLine("if (sending) throw new Error(\"A Copeland flow session cannot receive a reentrant event.\");");
        writer.WriteLine($"if (terminal) return result(\"Terminal\", state, null, {JavaScriptLiteralWriter.WriteString(@event.Name)});");
        writer.WriteLine("sending = true;");
        writer.WriteLine("try {");
        writer.Indent();
        writer.WriteLine("switch (state) {");
        writer.Indent();
        foreach (MirFlowState state in flow.States)
        {
            MirFlowTransition? transition = state.Transitions.SingleOrDefault(candidate => candidate.EventName == @event.Name);
            if (transition is null) continue;
            writer.WriteLine($"case {JavaScriptLiteralWriter.WriteString(state.Name)}: {{");
            writer.Indent();
            if (transition.Guard is not null)
            {
                writer.WriteLine($"if (!({EmitFlowExpression(transition.Guard, fieldsById)})) return result(\"Unhandled\", state, null, {JavaScriptLiteralWriter.WriteString(@event.Name)});");
            }
            writer.WriteLine("let nextBoard = board;");
            foreach (MirFlowBoardUpdate update in transition.Updates)
            {
                string field = JavaScriptIdentifierEncoder.Encode(fieldsById[update.FieldId]);
                string value = EmitFlowExpression(update.Value, fieldsById);
                writer.WriteLine($"nextBoard = {{ ...nextBoard, {field}: {value} }};");
                writer.WriteLine("board = nextBoard;");
            }
            writer.WriteLine("const fromState = state;");
            writer.WriteLine("board = nextBoard;");
            writer.WriteLine($"state = {JavaScriptLiteralWriter.WriteString(transition.TargetState)};");
            writer.WriteLine("revision += 1;");
            MirFlowState target = flow.States.Single(item => item.Name == transition.TargetState);
            if (target.Terminal is not null)
            {
                MirFlowTerminal terminal = target.Terminal;
                writer.WriteLine("terminal = true;");
                string kind = terminal.IsFailure ? "Failed" : "Completed";
                string value = !terminal.IsFailure && terminal.Expression is not null
                    ? EmitFlowExpression(terminal.Expression, fieldsById)
                    : "null";
                string error = terminal.IsFailure && terminal.Expression is not null
                    ? EmitFlowExpression(terminal.Expression, fieldsById)
                    : terminal.IsFailure ? JavaScriptLiteralWriter.WriteString("Flow failed.") : "null";
                writer.WriteLine($"return result({JavaScriptLiteralWriter.WriteString(kind)}, fromState, state, {JavaScriptLiteralWriter.WriteString(@event.Name)}, {value}, {error});");
            }
            else
            {
                writer.WriteLine($"return result(\"Transitioned\", fromState, state, {JavaScriptLiteralWriter.WriteString(@event.Name)});");
            }
            writer.Unindent();
            writer.WriteLine("}");
        }
        writer.WriteLine("default: return result(\"Unhandled\", state, null, " + JavaScriptLiteralWriter.WriteString(@event.Name) + ");");
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("} finally {");
        writer.Indent();
        writer.WriteLine("sending = false;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("},");
    }

    private static string EmitFlowExpression(MirExpression expression, IReadOnlyDictionary<MirRecordFieldId, string> fieldsById)
        => expression switch
        {
            MirLiteralExpression { Value: bool boolean } => boolean ? "true" : "false",
            MirLiteralExpression { Value: string text } => JavaScriptLiteralWriter.WriteString(text),
            MirLiteralExpression { Value: not null } literal => JavaScriptLiteralWriter.WriteNumber(literal.Value),
            MirUnitExpression => "null",
            MirVariableExpression variable => JavaScriptIdentifierEncoder.Encode(variable.Name),
            MirUnaryExpression unary => UnaryText(unary, EmitFlowExpression(unary.Operand, fieldsById)),
            MirBinaryExpression binary => BinaryText(binary, EmitFlowExpression(binary.Left, fieldsById), EmitFlowExpression(binary.Right, fieldsById)),
            MirCallExpression call => (NativeCallName(call) ?? JavaScriptIdentifierEncoder.Encode(call.FunctionName))
                + "(" + string.Join(", ", call.Arguments.Select(argument => EmitFlowExpression(argument, fieldsById))) + ")",
            MirRecordFieldAccessExpression access when access.Receiver is MirVariableExpression { Name: "board" }
                => "board[" + JavaScriptLiteralWriter.WriteString(JavaScriptIdentifierEncoder.Encode(fieldsById[access.FieldId])) + "]",
            _ => throw new InvalidOperationException($"FLOW-M1 JavaScript emission received unsupported pure expression '{expression.GetType().Name}'.")
        };

    private static bool ContainsInlineCSharp(IEnumerable<MirStatement> statements)
    {
        foreach (MirStatement statement in statements)
        {
            switch (statement)
            {
                case MirCSharpBlockStatement:
                    return true;
                case MirIfStatement conditional when ContainsInlineCSharp(conditional.ThenStatements)
                    || conditional.ElseStatements is not null && ContainsInlineCSharp(conditional.ElseStatements):
                    return true;
                case MirWhileStatement loop when ContainsInlineCSharp(loop.BodyStatements):
                    return true;
                case MirForStatement loop when (loop.Initializer is not null && ContainsInlineCSharp([loop.Initializer]))
                    || ContainsInlineCSharp(loop.BodyStatements):
                    return true;
            }
        }

        return false;
    }

    private static void EmitAsyncRuntime(JavaScriptTextWriter writer)
    {
        writer.WriteLine("function __cope_async() {");
        writer.Indent();
        writer.WriteLine("let terminal = 0;");
        writer.WriteLine("let value;");
        writer.WriteLine("const continuations = [];");
        writer.WriteLine("return Object.freeze({");
        writer.Indent();
        writer.WriteLine("get completed() { return terminal !== 0; },");
        writer.WriteLine("get cancelled() { return terminal === 2; },");
        writer.WriteLine("get panicked() { return terminal === 3; },");
        writer.WriteLine("get transportFailed() { return terminal === 4; },");
        writer.WriteLine("get value() { return value; },");
        writer.WriteLine("subscribe(success, cancelled, failed, panicked) { if (terminal !== 0) return true; continuations.push({ success, cancelled, failed, panicked }); return false; },");
        writer.WriteLine("resolve(next) { if (terminal !== 0) return; terminal = 1; value = next; const pending = continuations.splice(0); for (const continuation of pending) continuation.success(); },");
        writer.WriteLine("cancel() { if (terminal !== 0) return; terminal = 2; const pending = continuations.splice(0); for (const continuation of pending) continuation.cancelled(); },");
        writer.WriteLine("fail() { if (terminal !== 0) return; terminal = 4; const pending = continuations.splice(0); for (const continuation of pending) continuation.failed(); },");
        writer.WriteLine("panic() { if (terminal !== 0) return; terminal = 3; const pending = continuations.splice(0); for (const continuation of pending) continuation.panicked(); },");
        writer.Unindent();
        writer.WriteLine("});");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("function __cope_async_pending() { return __cope_async(); }");
    }

    private static void EmitNugetTransportRuntime(JavaScriptTextWriter writer)
    {
        writer.WriteLine("""
            const __cope_tson_transport = Object.freeze({
                start(operation, request, decode) {
                    const computation = __cope_async_pending();
                    void __cope_call_nuget(operation, request).then(
                        ({ kind, payload }) => computation.resolve(decode(kind, payload))
                    ).catch(() => computation.fail());
                    return computation;
                },
            });
            """);
    }

    private static void EmitTsonTransportRuntime(JavaScriptTextWriter writer)
    {
        writer.WriteLine("const __cope_tson_transport = (() => {");
        writer.Indent();
        writer.WriteLine("const pending = new Map();");
        writer.WriteLine("let nextCorrelation = 0;");
        writer.WriteLine("let dispatch = null;");
        writer.WriteLine("""
            function escape(value) { return value.replaceAll("\\", "\\\\").replaceAll("\"", "\\\"").replaceAll("\n", "\\n").replaceAll("\r", "\\r").replaceAll("\t", "\\t"); }
            """);
        writer.WriteLine("function envelope(correlation, kind, operation, payload) { return \"const $schema: string = \\\"copeland://interop/transport/v1\\\";\\n\\nrecord Envelope {\\n    correlation: string;\\n    kind: string;\\n    operation: string;\\n    payload: string;\\n}\\n\\nconst $value = $record.Envelope({\\n    \\\"correlation\\\": \\\"\" + escape(correlation) + \"\\\",\\n    \\\"kind\\\": \\\"\" + escape(kind) + \"\\\",\\n    \\\"operation\\\": \\\"\" + escape(operation) + \"\\\",\\n    \\\"payload\\\": \\\"\" + escape(payload) + \"\\\",\\n});\\n\"; }");
        writer.WriteLine("""
            function read(value) {
              const prefix = "const $schema: string = \"copeland://interop/transport/v1\";\n\nrecord Envelope {\n    correlation: string;\n    kind: string;\n    operation: string;\n    payload: string;\n}\n\nconst $value = $record.Envelope({\n";
              if (!value.startsWith(prefix) || !value.endsWith("});\n")) return null;
              let position = prefix.length;
              function field(label) {
                if (!value.startsWith(label, position)) throw new Error("malformed");
                position += label.length;
                const start = position;
                if (value[position++] !== "\"") throw new Error("malformed");
                let escaped = false;
                while (position < value.length) {
                  const current = value[position++];
                  if (escaped) { escaped = false; continue; }
                  if (current === "\\") { escaped = true; continue; }
                  if (current === "\"") {
                    const encoded = value.slice(start, position);
                    if (value.slice(position, position + 2) !== ",\n") throw new Error("malformed");
                    position += 2;
                    return JSON.parse(encoded);
                  }
                }
                throw new Error("malformed");
              }
              try {
                const correlation = field("    \"correlation\": ");
                const kind = field("    \"kind\": ");
                const operation = field("    \"operation\": ");
                const payload = field("    \"payload\": ");
                return position + 4 === value.length ? { correlation, kind, operation, payload } : null;
              } catch { return null; }
            }
            """);
        writer.WriteLine("return Object.freeze({");
        writer.Indent();
        writer.WriteLine("setDispatch(value) { dispatch = value; },");
        writer.WriteLine("envelope,");
        writer.WriteLine("start(operation, request, decode) { const correlation = String(++nextCorrelation); const computation = __cope_async_pending(); pending.set(correlation, { computation, decode }); if (dispatch !== null) dispatch(envelope(correlation, \"request\", operation, request)); return computation; },");
        writer.WriteLine("receive(value) { const message = read(value); if (message === null) return false; const item = pending.get(message.correlation); if (item === undefined) return false; pending.delete(message.correlation); if (message.kind === \"cancel\") item.computation.cancel(); else if (message.kind === \"failure\") item.computation.fail(); else if (message.kind === \"ok\" || message.kind === \"remote-error\") { try { item.computation.resolve(item.decode(message.kind, message.payload)); } catch { item.computation.fail(); } } else item.computation.fail(); return true; },");
        writer.WriteLine("connectionLost() { for (const item of pending.values()) item.computation.fail(); pending.clear(); },");
        writer.Unindent();
        writer.WriteLine("});");
        writer.Unindent();
        writer.WriteLine("})();");
    }

    private static EnumCatalog ValidateProgram(MirProgram program, List<JavaScriptDiagnostic> diagnostics)
    {
        var catalog = new EnumCatalog(program.Enums, program.Records, program.Tables, diagnostics);
        catalog.ValidateDefinitions(diagnostics);

        var functions = new Dictionary<string, MirFunction>(StringComparer.Ordinal);
        foreach (MirFunction function in program.Functions)
        {
            if (!functions.TryAdd(function.Name, function))
            {
                AddInvalid(diagnostics, $"duplicate function '{function.Name}'");
            }
        }

        foreach (MirFunction function in program.Functions)
        {
            string context = $"function '{function.Name}'";
            if (function.IsAsync
                && function.SuspensionAutomaton?.ExecutionPlan is null)
            {
                AddUnsupported(diagnostics, $"async control flow in {context} requires structured suspension lowering");
            }
            ValidateValueType(function.ReturnType, context, catalog, diagnostics, allowVoid: true);
            foreach (MirParameter parameter in function.Parameters)
            {
                ValidateValueType(parameter.Type, $"parameter '{parameter.Name}' in {context}", catalog, diagnostics, allowVoid: false);
            }

            foreach (MirLocal local in function.Locals)
            {
                ValidateValueType(local.Type, $"local '{local.Name}' in {context}", catalog, diagnostics, allowVoid: false);
            }

            foreach (MirStatement statement in function.Body)
            {
                ValidateStatement(statement, function.ReturnType, context, functions, catalog, diagnostics);
            }
        }

        foreach (MirTableDefinition table in program.Tables.Where(table => table.DerivedPlan is not null))
        {
            MirDerivedTablePlan plan = table.DerivedPlan!;
            foreach (MirExpression expression in plan.Locals.Select(local => local.Expression).Concat(plan.Columns.Select(column => column.Expression)))
            {
                ValidateExpression(expression, new MirNamedType("void"), $"derived table '{table.Name}'", functions, catalog, diagnostics);
            }
        }
        return catalog;
    }

    private static void ValidateStatement(
        MirStatement statement,
        MirType functionReturnType,
        string context,
        IReadOnlyDictionary<string, MirFunction> functions,
        EnumCatalog catalog,
        List<JavaScriptDiagnostic> diagnostics)
    {
        switch (statement)
        {
            case MirVariableDeclarationStatement declaration:
                ValidateExpression(declaration.Initializer, functionReturnType, context, functions, catalog, diagnostics);
                RequireMatchingType(declaration.Initializer.Type, declaration.Local.Type, $"initializer for local '{declaration.Local.Name}' in {context}", diagnostics);
                break;
            case MirReturnStatement returnStatement when returnStatement.Expression is not null:
                ValidateExpression(returnStatement.Expression, functionReturnType, context, functions, catalog, diagnostics);
                RequireMatchingType(returnStatement.Expression.Type, functionReturnType, $"return expression in {context}", diagnostics);
                break;
            case MirReturnStatement when functionReturnType is MirResultType { SuccessType: MirType { Identifier: "void" } }:
                break;
            case MirReturnStatement when functionReturnType is MirIterableType:
                break;
            case MirReturnStatement:
                RequireType(functionReturnType, "void", $"empty return in {context}", diagnostics);
                break;
            case MirExpressionStatement expressionStatement:
                ValidateExpression(expressionStatement.Expression, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirIfStatement conditional:
                RequireType(conditional.Condition.Type, "boolean", $"if condition in {context}", diagnostics);
                ValidateExpression(conditional.Condition, functionReturnType, context, functions, catalog, diagnostics);
                foreach (MirStatement nested in conditional.ThenStatements)
                {
                    ValidateStatement(nested, functionReturnType, context, functions, catalog, diagnostics);
                }
                if (conditional.ElseStatements is not null)
                {
                    foreach (MirStatement nested in conditional.ElseStatements)
                    {
                        ValidateStatement(nested, functionReturnType, context, functions, catalog, diagnostics);
                    }
                }
                break;
            case MirWhileStatement loop:
                RequireType(loop.Condition.Type, "boolean", $"while condition in {context}", diagnostics);
                ValidateExpression(loop.Condition, functionReturnType, context, functions, catalog, diagnostics);
                foreach (MirStatement nested in loop.BodyStatements)
                {
                    ValidateStatement(nested, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirForStatement loop:
                if (loop.Initializer is not null)
                {
                    ValidateStatement(loop.Initializer, functionReturnType, context, functions, catalog, diagnostics);
                }
                if (loop.Condition is not null)
                {
                    RequireType(loop.Condition.Type, "boolean", $"for condition in {context}", diagnostics);
                    ValidateExpression(loop.Condition, functionReturnType, context, functions, catalog, diagnostics);
                }
                if (loop.Increment is not null)
                {
                    ValidateExpression(loop.Increment, functionReturnType, context, functions, catalog, diagnostics);
                }
                foreach (MirStatement nested in loop.BodyStatements)
                {
                    ValidateStatement(nested, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirForOfStatement loop:
                ValidateExpression(loop.Iterable, functionReturnType, context, functions, catalog, diagnostics);
                if (loop.Iterable.Type is not MirIterableType sequence)
                {
                    AddInvalid(diagnostics, $"for...of source in {context} must be Iterable<T>");
                }
                else
                {
                    RequireMatchingType(loop.Local.Type, sequence.ElementType, $"for...of local '{loop.Local.Name}' in {context}", diagnostics);
                }
                foreach (MirStatement nested in loop.BodyStatements)
                {
                    ValidateStatement(nested, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirYieldStatement { Expression: null }:
                break;
            case MirYieldStatement yield:
                ValidateExpression(yield.Expression!, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirBreakStatement:
            case MirContinueStatement:
                break;
            default:
                AddUnsupported(diagnostics, $"unknown MIR statement '{statement.GetType().Name}' in {context}");
                break;
        }
    }

    private static void ValidateExpression(
        MirExpression expression,
        MirType functionReturnType,
        string context,
        IReadOnlyDictionary<string, MirFunction> functions,
        EnumCatalog catalog,
        List<JavaScriptDiagnostic> diagnostics)
    {
        switch (expression)
        {
            case MirAwaitExpression awaitExpression:
                ValidateExpression(awaitExpression.Operand, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirLiteralExpression literal:
                ValidateLiteral(literal, context, diagnostics);
                break;
            case MirTextDocumentExpression document:
                foreach (MirTextValueSlot slot in document.Slots)
                {
                    ValidateExpression(slot.Expression, functionReturnType, context, functions, catalog, diagnostics);
                    RequireType(slot.Expression.Type, "string", $"text document slot in {context}", diagnostics);
                }
                break;
            case MirVariableExpression variable:
                ValidateValueType(variable.Type, $"variable '{variable.Name}' in {context}", catalog, diagnostics, allowVoid: false);
                break;
            case MirBinaryExpression binary:
                bool isStringConcatenation = binary.Operator == "+"
                    && binary.Type is MirType { Identifier: "string" }
                    && binary.Left.Type is MirType { Identifier: "string" }
                    && binary.Right.Type is MirType { Identifier: "string" };
                bool isSupportedArithmetic = (binary.Operator is "+" or "-" or "*" or "/" or "%" or "&" or "|" or "^" or "<<" or ">>") && !isStringConcatenation;
                bool isEquality = binary.Operator is "==" or "!=";
                bool isLogical = binary.Operator is "&&" or "||";
                bool isRelational = binary.Operator is "<" or "<=" or ">" or ">=";
                if (!isSupportedArithmetic && !isStringConcatenation && !isEquality && !isLogical && !isRelational)
                {
                    AddUnsupported(diagnostics, $"binary operator '{binary.Operator}' in {context}");
                }

                if (isSupportedArithmetic)
                {
                    RequireNumericType(binary.Type, $"binary expression in {context}", diagnostics);
                    RequireNumericType(binary.Left.Type, $"left operand of binary expression in {context}", diagnostics);
                    RequireNumericType(binary.Right.Type, $"right operand of binary expression in {context}", diagnostics);
                }

                if (isEquality)
                {
                    ValidatePrimitiveEquality(binary, context, diagnostics);
                }

                if (isLogical)
                {
                    RequireType(binary.Type, "boolean", $"logical expression in {context}", diagnostics);
                    RequireType(binary.Left.Type, "boolean", $"left operand of logical expression in {context}", diagnostics);
                    RequireType(binary.Right.Type, "boolean", $"right operand of logical expression in {context}", diagnostics);
                }

                if (isRelational)
                {
                    RequireType(binary.Type, "boolean", $"relational expression in {context}", diagnostics);
                    RequireNumericType(binary.Left.Type, $"left operand of relational expression in {context}", diagnostics);
                    RequireNumericType(binary.Right.Type, $"right operand of relational expression in {context}", diagnostics);
                }

                ValidateExpression(binary.Left, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(binary.Right, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirNumericConversionExpression conversion:
                ValidateNumericConversion(conversion, context, diagnostics);
                ValidateExpression(conversion.Operand, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirCallExpression call:
                ValidateCall(call, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirFunctionReferenceExpression reference:
                ValidateFunctionReference(reference, context, functions, catalog, diagnostics);
                break;
            case MirCallableConstructionExpression construction:
                ValidateCallableConstruction(construction, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirInvokeExpression invoke:
                ValidateInvoke(invoke, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirIfExpression conditional:
                RequireType(conditional.Condition.Type, "boolean", $"if-expression condition in {context}", diagnostics);
                ValidateValueType(conditional.Type, $"if expression in {context}", catalog, diagnostics, allowVoid: false);
                ValidateExpression(conditional.Condition, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(conditional.ThenExpression, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(conditional.ElseExpression, functionReturnType, context, functions, catalog, diagnostics);
                RequireMatchingType(conditional.ThenExpression.Type, conditional.Type, $"then branch of if expression in {context}", diagnostics);
                RequireMatchingType(conditional.ElseExpression.Type, conditional.Type, $"else branch of if expression in {context}", diagnostics);
                break;
            case MirAssignmentExpression assignment:
                ValidateExpression(assignment.Expression, functionReturnType, context, functions, catalog, diagnostics);
                RequireMatchingType(assignment.Expression.Type, assignment.Type, $"assignment to '{assignment.Name}' in {context}", diagnostics);
                break;
            case MirUnaryExpression unary when unary.Operator is "-" or "!":
                ValidateExpression(unary.Operand, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirUnaryExpression unary:
                AddUnsupported(diagnostics, $"unary operator '{unary.Operator}' in {context}");
                break;
            case MirArrayExpression array:
                if (array.Type is not MirArrayType arrayType)
                {
                    AddUnsupported(diagnostics, $"array expression without an array type in {context}");
                    break;
                }

                foreach (MirExpression element in array.Elements)
                {
                    ValidateExpression(element, functionReturnType, context, functions, catalog, diagnostics);
                    RequireMatchingType(element.Type, arrayType.ElementType, $"array element in {context}", diagnostics);
                }
                break;
            case MirArrayLengthExpression length:
                ValidateExpression(length.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                if (length.Receiver.Type is not MirArrayType
                    && length.Receiver.Type is not MirNamedType { Identifier: "string" })
                {
                    AddInvalid(diagnostics, $"length receiver in {context} must be an array or string");
                }
                break;
            case MirArrayElementAccessExpression access:
                ValidateExpression(access.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(access.Index, functionReturnType, context, functions, catalog, diagnostics);
                if (access.Receiver.Type is not MirArrayType indexedArrayType)
                {
                    AddInvalid(diagnostics, $"array index receiver in {context} must be an array");
                }
                else
                {
                    RequireMatchingType(access.Type, indexedArrayType.ElementType, $"array element access in {context}", diagnostics);
                }
                RequireType(access.Index.Type, "int", $"array index in {context}", diagnostics);
                break;
            case MirArrayIterableExpression iterable:
                ValidateExpression(iterable.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                if (iterable.Receiver.Type is not MirArrayType iterableArrayType
                    || !MirTypeFacts.AreEquivalent(iterableArrayType.ElementType, iterable.IterableType.ElementType))
                {
                    AddInvalid(diagnostics, $"array iterable adaptation in {context} must preserve its array element type");
                }
                break;
            case MirMutableArrayConstructionExpression construction:
                ValidateExpression(construction.Length, functionReturnType, context, functions, catalog, diagnostics);
                RequireType(construction.Length.Type, "int", $"mutable array length in {context}", diagnostics);
                if (construction.MutableArrayType.IsGrowable)
                {
                    AddInvalid(diagnostics, $"fixed-length construction in {context} cannot create a MutableList");
                }
                break;
            case MirMutableArrayLengthExpression length:
                ValidateExpression(length.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                if (length.Receiver.Type is not MirMutableArrayType) AddInvalid(diagnostics, $"mutable array length receiver in {context} must be a MutableArray");
                break;
            case MirMutableArrayElementAccessExpression access:
                ValidateExpression(access.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(access.Index, functionReturnType, context, functions, catalog, diagnostics);
                if (access.Receiver.Type is not MirMutableArrayType mutableAccessType) AddInvalid(diagnostics, $"mutable array access receiver in {context} must be a MutableArray");
                else RequireMatchingType(access.Type, mutableAccessType.ElementType, $"mutable array element in {context}", diagnostics);
                RequireType(access.Index.Type, "int", $"mutable array index in {context}", diagnostics);
                break;
            case MirMutableArrayElementAssignmentExpression assignment:
                ValidateExpression(assignment.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(assignment.Index, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(assignment.Value, functionReturnType, context, functions, catalog, diagnostics);
                if (assignment.Receiver.Type is not MirMutableArrayType assignmentArrayType) AddInvalid(diagnostics, $"mutable array assignment receiver in {context} must be a MutableArray");
                else RequireMatchingType(assignment.Value.Type, assignmentArrayType.ElementType, $"mutable array assignment value in {context}", diagnostics);
                RequireType(assignment.Index.Type, "int", $"mutable array assignment index in {context}", diagnostics);
                break;
            case MirMutableArrayIterableExpression iterable:
                ValidateExpression(iterable.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                if (iterable.Receiver.Type is not MirMutableArrayType mutableArrayType
                    || !MirTypeFacts.AreEquivalent(mutableArrayType.ElementType, iterable.IterableType.ElementType))
                {
                    AddInvalid(diagnostics, $"mutable array iterable adaptation in {context} must preserve its element type");
                }
                break;
            case MirMutableArrayFreezeExpression freeze:
                ValidateExpression(freeze.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                if (freeze.Receiver.Type is not MirMutableArrayType frozenType
                    || !MirTypeFacts.AreEquivalent(frozenType.ElementType, freeze.ArrayType.ElementType))
                {
                    AddInvalid(diagnostics, $"mutable array freeze in {context} must preserve its element type");
                }
                break;
            case MirBatchExpression batch:
                if (batch.Input.Type is not MirArrayType inputType
                    || !MirTypeFacts.AreEquivalent(inputType.ElementType, batch.Item.Type)
                    || !MirTypeFacts.AreEquivalent(batch.Body.ValueExpression.Type, batch.ArrayType.ElementType))
                {
                    AddInvalid(diagnostics, $"batch item and result types do not match the input array in {context}");
                }
                ValidateExpression(batch.Input, functionReturnType, context, functions, catalog, diagnostics);
                foreach (MirStatement statement in batch.Body.PrefixStatements)
                {
                    ValidateStatement(statement, functionReturnType, context + " batch body", functions, catalog, diagnostics);
                }
                ValidateExpression(batch.Body.ValueExpression, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirRecordConstructionExpression construction:
                ValidateRecordConstruction(construction, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirRecordFieldAccessExpression access:
                ValidateExpression(access.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                ValidateValueType(access.Type, $"record field access in {context}", catalog, diagnostics, allowVoid: false);
                break;
            case MirTsonEncodeExpression encode:
                ValidateExpression(encode.Operand, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirTsonTransportExpression transport:
                ValidateExpression(transport.Operation, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(transport.Request, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirNpmCallExpression npm:
                foreach (MirExpression argument in npm.Arguments)
                {
                    ValidateExpression(argument, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirNpmDirectCallExpression npm:
                foreach (MirExpression argument in npm.Arguments)
                {
                    ValidateExpression(argument, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirNpmComponentExpression:
                break;
            case MirReactElementExpression element:
                ValidateExpression(element.ElementType, functionReturnType, context, functions, catalog, diagnostics);
                foreach (MirReactProperty property in element.Properties)
                {
                    ValidateExpression(property.Value, functionReturnType, context, functions, catalog, diagnostics);
                }
                foreach (MirExpression child in element.Children)
                {
                    ValidateExpression(child, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirReactRootRenderExpression render:
                ValidateExpression(render.Root, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(render.Node, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirReactRootUnmountExpression unmount:
                ValidateExpression(unmount.Root, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirJavaScriptHostCallExpression host:
                foreach (MirExpression argument in host.Arguments)
                {
                    ValidateExpression(argument, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirTableReferenceExpression reference:
                ValidateValueType(reference.Type, $"table reference in {context}", catalog, diagnostics, allowVoid: false);
                break;
            case MirTableColumnAccessExpression access:
                ValidateExpression(access.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                ValidateValueType(access.Type, $"table column access in {context}", catalog, diagnostics, allowVoid: false);
                break;
            case MirTableRowAccessExpression access:
                ValidateExpression(access.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(access.Index, functionReturnType, context, functions, catalog, diagnostics);
                ValidateValueType(access.Type, $"table row access in {context}", catalog, diagnostics, allowVoid: false);
                break;
            case MirColumnElementAccessExpression access:
                ValidateExpression(access.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(access.Index, functionReturnType, context, functions, catalog, diagnostics);
                ValidateValueType(access.Type, $"column element access in {context}", catalog, diagnostics, allowVoid: false);
                break;
            case MirTableRowFieldAccessExpression access:
                ValidateExpression(access.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                ValidateValueType(access.Type, $"table row field access in {context}", catalog, diagnostics, allowVoid: false);
                break;
            case MirTableRowsExpression rows:
                ValidateExpression(rows.Table, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirTableWhereExpression where:
                ValidateExpression(where.Source, functionReturnType, context, functions, catalog, diagnostics);
                foreach (MirExpression predicate in where.Predicates)
                {
                    ValidateExpression(predicate, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirTableSummaryExpression summary:
                ValidateExpression(summary.Source, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirTableRecalculationExpression recalculation:
                foreach (MirTableRecalculationInput input in recalculation.Inputs)
                {
                    ValidateExpression(input.Value, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirTableSelectExpression select:
                ValidateExpression(select.Source, functionReturnType, context, functions, catalog, diagnostics);
                ValidateExpression(select.Projector, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirTableAggregateExpression aggregate:
                ValidateExpression(aggregate.Receiver, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirTableChangesExpression update:
                foreach (MirExpression child in update.Children)
                {
                    ValidateExpression(child, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirTableWithRowExpression update:
                foreach (MirExpression child in update.Children)
                {
                    ValidateExpression(child, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirTableWithExpression withExpression:
                ValidateExpression(withExpression.Source, functionReturnType, context, functions, catalog, diagnostics);
                foreach (MirTableColumnReplacement replacement in withExpression.Replacements)
                {
                    ValidateExpression(replacement.Value, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirRecordWithExpression withExpression:
                ValidateExpression(withExpression.Source, functionReturnType, context, functions, catalog, diagnostics);
                foreach (MirRecordFieldValue replacement in withExpression.Replacements)
                {
                    ValidateExpression(replacement.Value, functionReturnType, context, functions, catalog, diagnostics);
                }
                break;
            case MirEnumValueExpression enumValue:
                ValidateEnumValue(enumValue, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirMatchExpression match:
                ValidateMatch(match, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirOkExpression ok:
                ValidateValueType(ok.Type, $"Result success construction in {context}", catalog, diagnostics, allowVoid: false);
                ValidateExpression(ok.Payload, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirErrExpression err:
                ValidateValueType(err.Type, $"Result error construction in {context}", catalog, diagnostics, allowVoid: false);
                ValidateExpression(err.Payload, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirResultMatchExpression resultMatch:
                ValidateResultMatch(resultMatch, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirTryExpression tryExpression:
                ValidateTryExcept(tryExpression, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirPropagateExpression propagate:
                ValidatePropagation(propagate, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirUnwrapExpression unwrap:
                ValidateUnwrap(unwrap, functionReturnType, context, functions, catalog, diagnostics);
                break;
            case MirUnitExpression:
                break;
            default:
                AddUnsupported(diagnostics, $"unknown MIR expression '{expression.GetType().Name}' in {context}");
                break;
        }
    }

    private static void ValidateEnumValue(MirEnumValueExpression value, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        if (!catalog.TryGetEnum(value.EnumName, out EnumInfo enumInfo))
        {
            AddInvalid(diagnostics, $"unknown enum '{value.EnumName}' for enum value in {context}");
        }
        else
        {
            RequireType(value.Type, enumInfo.Definition.Name, $"enum value '{value.EnumName}.{value.CaseName}' in {context}", diagnostics);
            if (!enumInfo.TryGetCase(value.CaseName, out MirEnumCase enumCase))
            {
                AddInvalid(diagnostics, $"unknown case '{value.EnumName}.{value.CaseName}' in {context}");
            }
            else
            {
                ValidatePayloadArguments(value.Arguments, enumCase.PayloadFields, $"enum value '{value.EnumName}.{value.CaseName}' in {context}", diagnostics);
            }
        }

        foreach (MirExpression argument in value.Arguments)
        {
            ValidateExpression(argument, functionReturnType, context, functions, catalog, diagnostics);
        }
    }

    private static void ValidateRecordConstruction(
        MirRecordConstructionExpression construction,
        MirType functionReturnType,
        string context,
        IReadOnlyDictionary<string, MirFunction> functions,
        EnumCatalog catalog,
        List<JavaScriptDiagnostic> diagnostics)
    {
        if (!catalog.TryGetRecord(construction.RecordTypeId, out _))
        {
            AddInvalid(diagnostics, $"unknown record '{construction.RecordTypeId}' for construction in {context}");
        }

        foreach (MirRecordFieldValue initializer in construction.Initializers)
        {
            ValidateExpression(initializer.Value, functionReturnType, context, functions, catalog, diagnostics);
        }
    }

    private static void ValidateMatch(MirMatchExpression match, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        ValidateExpression(match.Scrutinee, functionReturnType, context, functions, catalog, diagnostics);
        ValidateValueType(match.Type, $"match result in {context}", catalog, diagnostics, allowVoid: false);

        if (match.Scrutinee.Type is not MirType scrutineeType || match.Scrutinee.Type is MirArrayType or MirResultType || !catalog.TryGetEnum(scrutineeType.Identifier, out EnumInfo enumInfo))
        {
            AddUnsupported(diagnostics, $"match expression with non-enum scrutinee type '{match.Scrutinee.Type.Name}' in {context}");
            return;
        }

        var seenCases = new HashSet<string>(StringComparer.Ordinal);
        foreach (MirMatchArm arm in match.Arms)
        {
            if (!seenCases.Add(arm.CaseName))
            {
                AddInvalid(diagnostics, $"duplicate match arm '{arm.CaseName}' in {context}");
            }

            if (!enumInfo.TryGetCase(arm.CaseName, out MirEnumCase enumCase))
            {
                AddInvalid(diagnostics, $"unknown match case '{arm.CaseName}' for enum '{enumInfo.Definition.Name}' in {context}");
            }
            else
            {
                ValidatePayloadBindings(arm.PayloadBindings, enumCase.PayloadFields, $"match arm '{arm.CaseName}' in {context}", diagnostics);
            }

            ValidateExpression(arm.Expression, functionReturnType, context, functions, catalog, diagnostics);
            RequireMatchingType(arm.Expression.Type, match.Type, $"result of match arm '{arm.CaseName}' in {context}", diagnostics);
        }

        foreach (MirEnumCase enumCase in enumInfo.Definition.Cases)
        {
            if (!seenCases.Contains(enumCase.Name))
            {
                AddInvalid(diagnostics, $"non-exhaustive match for enum '{enumInfo.Definition.Name}' in {context}; missing case '{enumCase.Name}'");
            }
        }
    }

    private static void ValidatePayloadArguments(IReadOnlyList<MirExpression> arguments, IReadOnlyList<MirEnumPayloadField> fields, string context, List<JavaScriptDiagnostic> diagnostics)
    {
        if (arguments.Count != fields.Count)
        {
            AddInvalid(diagnostics, $"{context} has {arguments.Count} payloads but case declares {fields.Count}");
        }

        int sharedCount = Math.Min(arguments.Count, fields.Count);
        for (int index = 0; index < sharedCount; index += 1)
        {
            RequireMatchingType(arguments[index].Type, fields[index].Type, $"payload {index + 1} of {context}", diagnostics);
        }
    }

    private static void ValidatePayloadBindings(IReadOnlyList<MirMatchPayloadBinding> bindings, IReadOnlyList<MirEnumPayloadField> fields, string context, List<JavaScriptDiagnostic> diagnostics)
    {
        if (bindings.Count != fields.Count)
        {
            AddInvalid(diagnostics, $"{context} has {bindings.Count} bindings but case declares {fields.Count} payloads");
        }

        int sharedCount = Math.Min(bindings.Count, fields.Count);
        for (int index = 0; index < sharedCount; index += 1)
        {
            RequireMatchingType(bindings[index].Type, fields[index].Type, $"binding {index + 1} of {context}", diagnostics);
        }
    }

    private static void ValidateLiteral(MirLiteralExpression literal, string context, List<JavaScriptDiagnostic> diagnostics)
    {
        if (literal.Type is MirType { Identifier: "boolean" } && literal.Value is bool)
        {
            return;
        }

        if (literal.Type is MirType { Identifier: "int" } && literal.Value is int)
        {
            return;
        }

        if (literal.Type is MirType { Identifier: "float" or "number" } && literal.Value is int or long or float or double)
        {
            return;
        }

        if (literal.Type is MirType { Identifier: "string" } && literal.Value is string)
        {
            return;
        }

        AddUnsupported(diagnostics, $"literal of type '{literal.Type.Name}' in {context}");
    }

    private static void ValidateNumericConversion(MirNumericConversionExpression conversion, string context, List<JavaScriptDiagnostic> diagnostics)
    {
        string operandType = conversion.Operand.Type.Name;
        bool supported = conversion.Kind switch
        {
            MirNumericConversionKind.StringFrom => conversion.Type is MirType { Identifier: "string" }
                && conversion.Operand.Type is MirType { Identifier: "string" or "boolean" or "int" or "float" or "number" },
            MirNumericConversionKind.IntToFloat => conversion.Type is MirType { Identifier: "float" }
                && conversion.Operand.Type is MirType { Identifier: "int" },
            MirNumericConversionKind.IntFloor or MirNumericConversionKind.IntCeil or MirNumericConversionKind.IntRound or MirNumericConversionKind.IntTruncate
                => conversion.Type is MirType { Identifier: "int" }
                && conversion.Operand.Type is MirType { Identifier: "float" or "number" },
            _ => false,
        };
        if (!supported)
        {
            AddInvalid(diagnostics, $"invalid numeric conversion '{conversion.Kind}' from '{operandType}' in {context}");
        }
    }

    private static void ValidateCall(MirCallExpression call, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        if (call.NativeOperation is not null)
        {
            if (!MirNativeOperations.IsValid(call)) AddInvalid(diagnostics, "invalid native call signature");
        }
        else if (!functions.TryGetValue(call.FunctionName, out MirFunction? target))
        {
            AddInvalid(diagnostics, $"unknown call target '{call.FunctionName}' in {context}");
        }
        else
        {
            if (target.Parameters.Count != call.Arguments.Count)
            {
                AddInvalid(diagnostics, $"call '{call.FunctionName}' has {call.Arguments.Count} arguments but target expects {target.Parameters.Count} in {context}");
            }

            MirType targetCallType = target.IsAsync || target.IsRemote
                ? new MirAsyncType(target.ReturnType)
                : target.ReturnType;
            RequireMatchingType(call.Type, targetCallType, $"call '{call.FunctionName}' in {context}", diagnostics);
            int sharedArgumentCount = Math.Min(target.Parameters.Count, call.Arguments.Count);
            for (int index = 0; index < sharedArgumentCount; index += 1)
            {
                RequireMatchingType(call.Arguments[index].Type, target.Parameters[index].Type, $"argument {index + 1} of call '{call.FunctionName}' in {context}", diagnostics);
            }
        }

        ValidateValueType(call.Type, $"call '{call.FunctionName}' in {context}", catalog, diagnostics, allowVoid: true);
        foreach (MirExpression argument in call.Arguments)
        {
            ValidateExpression(argument, functionReturnType, context, functions, catalog, diagnostics);
        }
    }

    private static void ValidateFunctionReference(MirFunctionReferenceExpression reference, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        if (!functions.TryGetValue(reference.FunctionName, out MirFunction? function))
        {
            AddInvalid(diagnostics, $"unknown callable reference target '{reference.FunctionName}' in {context}");
            return;
        }

        var expected = new MirCallableType(function.Parameters.Select(parameter => new MirCallableParameter(parameter.Name, parameter.Type)).ToArray(), function.ReturnType);
        RequireMatchingType(reference.CallableType, expected, $"callable reference '{reference.FunctionName}' in {context}", diagnostics);
        ValidateValueType(reference.CallableType, $"callable reference '{reference.FunctionName}' in {context}", catalog, diagnostics, allowVoid: false);
    }

    private static void ValidateCallableConstruction(
        MirCallableConstructionExpression construction,
        MirType functionReturnType,
        string context,
        IReadOnlyDictionary<string, MirFunction> functions,
        EnumCatalog catalog,
        List<JavaScriptDiagnostic> diagnostics)
    {
        if (!functions.TryGetValue(construction.CodeFunctionName, out MirFunction? code))
        {
            AddInvalid(diagnostics, $"unknown callable code target '{construction.CodeFunctionName}' in {context}");
            return;
        }

        if (construction.Captures.Count > code.Parameters.Count)
        {
            AddInvalid(diagnostics, $"callable construction '{construction.CodeFunctionName}' has too many environment values in {context}");
            return;
        }

        var expected = new MirCallableType(code.Parameters.Skip(construction.Captures.Count)
            .Select(parameter => new MirCallableParameter(parameter.Name, parameter.Type)).ToArray(), code.ReturnType);
        RequireMatchingType(construction.CallableType, expected, $"callable construction '{construction.CodeFunctionName}' in {context}", diagnostics);
        ValidateValueType(construction.CallableType, $"callable construction '{construction.CodeFunctionName}' in {context}", catalog, diagnostics, allowVoid: false);
        for (int index = 0; index < construction.Captures.Count; index++)
        {
            MirExpression capture = construction.Captures[index];
            RequireMatchingType(capture.Type, code.Parameters[index].Type, $"environment value {index + 1} of callable construction '{construction.CodeFunctionName}' in {context}", diagnostics);
            ValidateExpression(capture, functionReturnType, context, functions, catalog, diagnostics);
        }
    }

    private static void ValidateInvoke(MirInvokeExpression invoke, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        ValidateExpression(invoke.Callee, functionReturnType, context, functions, catalog, diagnostics);
        if (invoke.Callee.Type is not MirCallableType callable)
        {
            AddInvalid(diagnostics, $"invoke has non-callable callee type '{invoke.Callee.Type.Name}' in {context}");
        }
        else
        {
            if (invoke.Arguments.Count != callable.Parameters.Count)
            {
                AddInvalid(diagnostics, $"invoke has {invoke.Arguments.Count} arguments but callable expects {callable.Parameters.Count} in {context}");
            }
            RequireMatchingType(invoke.Type, callable.ReturnType, $"invoke result in {context}", diagnostics);
            for (int index = 0; index < Math.Min(invoke.Arguments.Count, callable.Parameters.Count); index++)
            {
                RequireMatchingType(invoke.Arguments[index].Type, callable.Parameters[index].Type, $"argument {index + 1} of invoke in {context}", diagnostics);
            }
        }
        foreach (MirExpression argument in invoke.Arguments)
        {
            ValidateExpression(argument, functionReturnType, context, functions, catalog, diagnostics);
        }
        ValidateValueType(invoke.Type, $"invoke result in {context}", catalog, diagnostics, allowVoid: true);
    }

    private static void ValidateValueType(MirType type, string context, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics, bool allowVoid)
    {
        switch (type)
        {
            case MirAsyncType async:
                ValidateValueType(async.EventualType, $"Async eventual value of '{type.Name}' in {context}", catalog, diagnostics, allowVoid: true);
                return;
            case MirResultType result:
                ValidateValueType(result.SuccessType, $"Result success component of '{type.Name}' in {context}", catalog, diagnostics, allowVoid: true);
                ValidateValueType(result.ErrorType, $"Result error component of '{type.Name}' in {context}", catalog, diagnostics, allowVoid: false);
                return;
            case MirArrayType array:
                ValidateValueType(array.ElementType, $"array element type in {context}", catalog, diagnostics, allowVoid: false);
                return;
            case MirMutableArrayType array:
                ValidateValueType(array.ElementType, $"mutable array element type in {context}", catalog, diagnostics, allowVoid: false);
                return;
            case MirMapType map:
                ValidateValueType(map.KeyType, $"map key type in {context}", catalog, diagnostics, allowVoid: false);
                ValidateValueType(map.ValueType, $"map value type in {context}", catalog, diagnostics, allowVoid: false);
                return;
            case MirSetType set:
                ValidateValueType(set.ElementType, $"set element type in {context}", catalog, diagnostics, allowVoid: false);
                return;
            case MirIterableType iterable:
                ValidateValueType(iterable.ElementType, $"iterable element type in {context}", catalog, diagnostics, allowVoid: false);
                return;
            case MirCallableType callable:
                if (callable.Parameters.Count > 32)
                {
                    AddInvalid(diagnostics, $"callable type exceeds the 32-parameter limit in {context}");
                }
                foreach (MirCallableParameter parameter in callable.Parameters)
                {
                    ValidateValueType(parameter.Type, $"callable parameter '{parameter.Name}' in {context}", catalog, diagnostics, allowVoid: false);
                }
                ValidateValueType(callable.ReturnType, $"callable return type in {context}", catalog, diagnostics, allowVoid: true);
                return;
            case MirType named when named is not MirArrayType and not MirResultType && named.Identifier is "int" or "float" or "number" or "boolean" or "string" or MirNativeOperations.CsrBatchType:
                return;
            case MirType { Identifier: "void" } when allowVoid:
                return;
            case MirType { Identifier: "View" or "ReactNode" or "VueNode" or "ReactRoot" or "ReactMountElement" or "Document" }:
                return;
            case MirType named when named is not MirArrayType and not MirResultType && catalog.ContainsEnum(named.Identifier):
                return;
            case MirRecordType record when catalog.ContainsRecord(record.RecordTypeId):
                return;
            case MirTableType table when catalog.ContainsTable(table.TableId):
                return;
            case MirTableRowType row when catalog.ContainsRow(row.RowTypeId):
                return;
            case MirColumnType column:
                ValidateValueType(column.ElementType, $"column element type in {context}", catalog, diagnostics, allowVoid: false);
                return;
            default:
                AddUnsupported(diagnostics, $"type '{type.Name}' in {context}");
                return;
        }
    }

    private static void RequireType(MirType type, string expected, string context, List<JavaScriptDiagnostic> diagnostics)
    {
        if (type is MirArrayType or MirResultType || !string.Equals(type.Identifier, expected, StringComparison.Ordinal))
        {
            AddInvalid(diagnostics, $"expected {expected} type for {context}, found '{type.Name}'");
        }
    }

    private static void RequireNumericType(MirType type, string context, List<JavaScriptDiagnostic> diagnostics)
    {
        if (type is not MirType { Identifier: "int" or "float" or "number" })
        {
            AddInvalid(diagnostics, $"expected numeric type for {context}, found '{type.Name}'");
        }
    }

    private static void RequireMatchingType(MirType actual, MirType expected, string context, List<JavaScriptDiagnostic> diagnostics)
    {
        if (!MirTypeFacts.AreEquivalent(actual, expected))
        {
            AddInvalid(diagnostics, $"expected type '{expected.Name}' for {context}, found '{actual.Name}'");
        }
    }

    private static void ValidatePrimitiveEquality(MirBinaryExpression binary, string context, List<JavaScriptDiagnostic> diagnostics)
    {
        RequireType(binary.Type, "boolean", $"equality expression in {context}", diagnostics);
        RequireMatchingType(binary.Left.Type, binary.Right.Type, $"operands of equality expression in {context}", diagnostics);

        if (binary.Left.Type is MirType { Identifier: "boolean" or "int" or "float" or "number" or "string" })
        {
            return;
        }

        AddUnsupported(diagnostics, $"equality for type '{binary.Left.Type.Name}' in {context}");
    }

    private static void ValidateResultMatch(MirResultMatchExpression match, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        ValidateExpression(match.Scrutinee, functionReturnType, context, functions, catalog, diagnostics);
        ValidateValueType(match.Type, $"Result match result in {context}", catalog, diagnostics, allowVoid: false);
        if (match.Scrutinee.Type is not MirResultType resultType)
        {
            AddInvalid(diagnostics, $"Result match has non-Result scrutinee '{match.Scrutinee.Type.Name}' in {context}");
            return;
        }

        RequireMatchingType(match.OkBinding.Type, resultType.SuccessType, $"ok binding in Result match in {context}", diagnostics);
        RequireMatchingType(match.ErrBinding.Type, resultType.ErrorType, $"err binding in Result match in {context}", diagnostics);
        RequireMatchingType(match.OkExpression.Type, match.Type, $"ok arm in Result match in {context}", diagnostics);
        RequireMatchingType(match.ErrExpression.Type, match.Type, $"err arm in Result match in {context}", diagnostics);
        ValidateExpression(match.OkExpression, functionReturnType, context, functions, catalog, diagnostics);
        ValidateExpression(match.ErrExpression, functionReturnType, context, functions, catalog, diagnostics);
    }

    private static void ValidatePropagation(MirPropagateExpression propagation, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        ValidateExpression(propagation.Operand, functionReturnType, context, functions, catalog, diagnostics);
        if (propagation.Operand.Type is not MirResultType operandResult)
        {
            AddInvalid(diagnostics, $"propagation requires a Result operand in {context}");
            return;
        }

        RequireMatchingType(propagation.Type, operandResult.SuccessType, $"propagation success value in {context}", diagnostics);
        if (propagation.Target is MirPropagationTarget.FunctionReturn)
        {
            if (functionReturnType is not MirResultType functionResult)
            {
                AddInvalid(diagnostics, $"function-return propagation requires a Result return type in {context}");
                return;
            }

            RequireMatchingType(functionResult.ErrorType, operandResult.ErrorType, $"propagation error type in {context}", diagnostics);
            return;
        }

        if (propagation.Target is not MirPropagationTarget.LexicalExcept)
        {
            AddUnsupported(diagnostics, $"propagation target '{propagation.Target}' in {context}");
        }
    }

    private static void ValidateTryExcept(MirTryExpression tryExpression, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        RequireMatchingType(tryExpression.Protected.Type, tryExpression.Type, $"protected value of try/except in {context}", diagnostics);
        RequireMatchingType(tryExpression.Handler.Type, tryExpression.Type, $"handler value of try/except in {context}", diagnostics);
        RequireMatchingType(tryExpression.HandlerBinding.Type, tryExpression.HandledErrorType, $"handler binding of try/except in {context}", diagnostics);
        ValidateValueType(tryExpression.Type, $"try/except result in {context}", catalog, diagnostics, allowVoid: true);
        ValidateValueType(tryExpression.HandledErrorType, $"try/except handled error in {context}", catalog, diagnostics, allowVoid: false);
        ValidateValueBlock(tryExpression.Protected, functionReturnType, context, functions, catalog, diagnostics);
        ValidateValueBlock(tryExpression.Handler, functionReturnType, context, functions, catalog, diagnostics);
    }

    private static void ValidateValueBlock(MirValueBlock block, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        foreach (MirStatement statement in block.PrefixStatements)
        {
            if (statement is not MirVariableDeclarationStatement and not MirExpressionStatement)
            {
                AddInvalid(diagnostics, $"try value block contains unsupported prefix statement '{statement.GetType().Name}' in {context}");
            }

            ValidateStatement(statement, functionReturnType, context, functions, catalog, diagnostics);
        }

        ValidateExpression(block.ValueExpression, functionReturnType, context, functions, catalog, diagnostics);
    }

    private static void ValidateUnwrap(MirUnwrapExpression unwrap, MirType functionReturnType, string context, IReadOnlyDictionary<string, MirFunction> functions, EnumCatalog catalog, List<JavaScriptDiagnostic> diagnostics)
    {
        ValidateExpression(unwrap.Operand, functionReturnType, context, functions, catalog, diagnostics);
        if (unwrap.Operand.Type is not MirResultType resultType)
        {
            AddInvalid(diagnostics, $"unwrap has non-Result operand '{unwrap.Operand.Type.Name}' in {context}");
            return;
        }

        RequireMatchingType(unwrap.Type, resultType.SuccessType, $"unwrap success value in {context}", diagnostics);
    }

    private static void AddUnsupported(List<JavaScriptDiagnostic> diagnostics, string feature)
    {
        diagnostics.Add(new JavaScriptDiagnostic(UnsupportedDiagnosticId, $"Unsupported MIR for JavaScript backend: {feature}."));
    }

    private static void AddInvalid(List<JavaScriptDiagnostic> diagnostics, string message)
    {
        diagnostics.Add(new JavaScriptDiagnostic(InvalidDiagnosticId, $"Invalid MIR for JavaScript backend: {message}."));
    }

    private static void EmitValueRuntime(
        JavaScriptTextWriter writer,
        IReadOnlyList<MirTsonEncodingPlan> tsonPlans,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool usesUnwrap,
        bool usesTryExcept,
        bool usesTsonTransport,
        bool usesSharedBrowserInteropRuntime,
        bool usesTableWith,
        bool emitNodeInterop)
    {
        EmitInvariantPanic(writer, names);
        writer.WriteLine();
        if (usesUnwrap)
        {
            writer.WriteLine($"function {names.UnwrapPanic}(error) {{");
            writer.Indent();
            writer.WriteLine("const panic = new Error(\"COPE-PANIC-UNWRAP: Result unwrap encountered err\");");
            writer.WriteLine("panic.error = error;");
            writer.WriteLine("throw panic;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine();
        }
        bool usesTaggedValues = catalog.Enums.Count > 0 || results.Types.Count > 0 || usesTryExcept;
        if (usesTaggedValues)
        {
            writer.WriteLine($"function {names.MakeValue}(type, tag, payload) {{");
            writer.Indent();
            writer.WriteLine("const value = Object.freeze(Object.assign(Object.create(null), { $type: type, $tag: tag, $payload: Object.freeze(payload) }));");
            if (!IsProduction(names))
            {
                foreach (EnumInfo enumInfo in catalog.Enums)
                {
                    writer.WriteLine($"if (type === {names.TypeToken(enumInfo)}) {names.EnumInstances(enumInfo)}.add(value);");
                }
            }
            writer.WriteLine("return value;");
            writer.Unindent();
            writer.WriteLine("}");
        }

        if (usesTryExcept)
        {
            writer.WriteLine();
            EmitFlowRuntime(writer, names);
        }

        if (usesSharedBrowserInteropRuntime && (catalog.Records.Count > 0 || catalog.Enums.Count > 0 || catalog.Tables.Count > 0 || results.Types.Count > 0))
        {
            writer.WriteLine();
            EmitRecordRegistryRuntime(writer);
        }

        foreach (MirRecordDefinition record in catalog.Records)
        {
            EmitRecordRuntime(writer, record, catalog, results, names, usesSharedBrowserInteropRuntime);
            if (ModuleFactoryEmission.Value)
            {
                writer.WriteLine();
                string parameters = string.Join(", ", record.Fields.Select((_, index) => "field" + index));
                writer.WriteLine($"function {GetRecordFactoryName(record.Id)}({parameters}) {{");
                writer.Indent();
                writer.WriteLine($"return {names.RecordConstructor(record)}({parameters});");
                writer.Unindent();
                writer.WriteLine("}");
            }
        }

        foreach (EnumInfo enumInfo in catalog.Enums)
        {
            writer.WriteLine();
            string? registration = null;
            if (usesSharedBrowserInteropRuntime)
            {
                registration = names.TypeToken(enumInfo) + "_registration";
                writer.WriteLine($"const {registration} = __cope_m3_record_registration({JavaScriptLiteralWriter.WriteString("enum:" + enumInfo.Definition.Name)});");
            }
            if (IsProduction(names))
            {
                string token = registration is null
                    ? $"Symbol({JavaScriptLiteralWriter.WriteString(names.SymbolDescription(names.TypeToken(enumInfo), enumInfo.Definition.Name))})"
                    : registration + ".type";
                writer.WriteLine($"const {names.TypeToken(enumInfo)} = {token};");
                foreach (MirEnumCase enumCase in enumInfo.Definition.Cases.Where(candidate => candidate.PayloadFields.Count == 0 && !enumInfo.IsNicheOption))
                {
                    writer.WriteLine($"const {ProductionEnumSingletonName(names, enumInfo, enumCase)} = Object.freeze({{ $type: {names.TypeToken(enumInfo)}, $tag: {JavaScriptLiteralWriter.WriteString(enumCase.Name)} }});");
                }
            }
            else
            {
                string token = "Object.freeze(Object.create(null))";
                string instances = "new WeakSet()";
                if (registration is not null)
                {
                    token = registration + ".type";
                    instances = registration + ".instances";
                }
                writer.WriteLine($"const {names.TypeToken(enumInfo)} = {token};");
                writer.WriteLine($"const {names.EnumInstances(enumInfo)} = {instances};");
            }
        }

        if (ModuleFactoryEmission.Value) foreach (EnumInfo enumInfo in catalog.Enums)
        {
            foreach (MirEnumCase enumCase in enumInfo.Definition.Cases)
            {
                writer.WriteLine();
                string parameters = string.Join(", ", enumCase.PayloadFields.Select((_, index) => "payload" + index));
                writer.WriteLine($"function {GetEnumFactoryName(enumInfo.Definition.Name, enumCase.Name)}({parameters}) {{");
                writer.Indent();
                writer.WriteLine(IsProduction(names)
                    ? $"return {EmitProductionEnumConstruction(enumInfo, enumCase, names, enumCase.PayloadFields.Select((_, index) => "payload" + index).ToArray())};"
                    : $"return {names.MakeValue}({names.TypeToken(enumInfo)}, {JavaScriptLiteralWriter.WriteString(enumCase.Name)}, [{parameters}]);");
                writer.Unindent();
                writer.WriteLine("}");
            }
        }

        foreach (EnumInfo enumInfo in catalog.Enums)
        {
            writer.WriteLine();
            EmitValidator(writer, enumInfo, catalog, results, names);
        }

        foreach (ResultInfo result in results.Types)
        {
            writer.WriteLine();
            string token = usesSharedBrowserInteropRuntime
                ? $"__cope_m3_record_registration({JavaScriptLiteralWriter.WriteString("result:" + MirTypeIdentity(result.Type))}).type"
                : "Object.freeze(Object.create(null))";
            writer.WriteLine($"const {names.TypeToken(result)} = {token};");
            if (emitNodeInterop)
            {
                writer.WriteLine($"function {GetNodeResultFactoryName(result.Type)}(tag, value) {{");
                writer.Indent();
                writer.WriteLine($"return {names.MakeValue}({names.TypeToken(result)}, tag, [value]);");
                writer.Unindent();
                writer.WriteLine("}");
            }
        }

        foreach (ResultInfo result in results.Types)
        {
            EmitResultValidator(writer, result, catalog, results, names);
        }

        if (catalog.Tables.Count > 0)
        {
            writer.WriteLine();
            EmitColumnRuntime(writer, names);
            if (IsProduction(names))
            {
                writer.WriteLine();
                EmitTrustedTableRuntime(writer, catalog, names);
            }
        }

        foreach (MirTableDefinition table in catalog.Tables)
        {
            writer.WriteLine();
            EmitTableRuntime(writer, table, catalog, results, names, usesTableWith);
        }

        if (tsonPlans.Count > 0)
        {
            writer.WriteLine();
            EmitTsonEncodingRuntime(writer, tsonPlans, catalog, results, names, usesTsonTransport);
        }
    }

    private static void EmitCallableRuntime(JavaScriptTextWriter writer, bool usesCapturedCallables, bool shareAcrossModules, bool production)
    {
        if (!shareAcrossModules)
        {
            EmitLocalCallableRuntime(writer, usesCapturedCallables, production);
            return;
        }

        writer.WriteLine("const __cope_callable_runtime_key = Symbol.for(\"copeland.ts.callable-runtime.v1\");");
        writer.WriteLine("let __cope_callable_runtime = globalThis[__cope_callable_runtime_key];");
        writer.WriteLine("if (__cope_callable_runtime === undefined) {");
        writer.Indent();
        writer.WriteLine("__cope_callable_runtime = { instances: new WeakSet(), signatures: new WeakMap(), codes: new WeakMap(), environments: new WeakMap(), environmentInstances: new WeakSet(), environmentValues: new WeakMap(), hostCarriers: new WeakMap() };");
        writer.WriteLine("Object.defineProperty(globalThis, __cope_callable_runtime_key, { value: __cope_callable_runtime, writable: false, enumerable: false, configurable: false });");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("else if (__cope_callable_runtime.hostCarriers === undefined) {");
        writer.Indent();
        writer.WriteLine("__cope_callable_runtime.hostCarriers = new WeakMap();");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("const __cope_callable_instances = __cope_callable_runtime.instances;");
        writer.WriteLine("const __cope_callable_signatures = __cope_callable_runtime.signatures;");
        writer.WriteLine("const __cope_callable_codes = __cope_callable_runtime.codes;");
        writer.WriteLine("const __cope_callable_environments = __cope_callable_runtime.environments;");
        writer.WriteLine("const __cope_callable_environment_instances = __cope_callable_runtime.environmentInstances;");
        writer.WriteLine("const __cope_callable_environment_values = __cope_callable_runtime.environmentValues;");
        writer.WriteLine("const __cope_callable_host_carriers = __cope_callable_runtime.hostCarriers;");
        if (production)
        {
            EmitProductionCallableReference(writer);
        }
        else
        {
            writer.WriteLine("function __cope_callable_ref(signature, code) {");
            writer.Indent();
            writer.WriteLine("const carrier = Object.create(null);");
            writer.WriteLine("__cope_callable_signatures.set(carrier, signature);");
            writer.WriteLine("__cope_callable_codes.set(carrier, code);");
            writer.WriteLine("__cope_callable_instances.add(carrier);");
            writer.WriteLine("return Object.freeze(carrier);");
            writer.Unindent();
            writer.WriteLine("}");
        }
        writer.WriteLine("function __cope_callable_host(signature, hostCallable) {");
        writer.Indent();
        writer.WriteLine("if (typeof hostCallable !== \"function\") throw new Error(\"COPE-PANIC-CALLABLE: host returned a non-callable value\");");
        writer.WriteLine("return __cope_callable_ref(signature, (...argumentsInOrder) => hostCallable(...argumentsInOrder));");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("function __cope_callable_host_retained(signature, hostCallable) {");
        writer.Indent();
        writer.WriteLine("if (typeof hostCallable !== \"function\") throw new Error(\"COPE-PANIC-CALLABLE: host supplied a non-callable callback argument\");");
        writer.WriteLine("let bySignature = __cope_callable_host_carriers.get(hostCallable);");
        writer.WriteLine("if (bySignature === undefined) {");
        writer.Indent();
        writer.WriteLine("bySignature = new Map();");
        writer.WriteLine("__cope_callable_host_carriers.set(hostCallable, bySignature);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("let carrier = bySignature.get(signature);");
        writer.WriteLine("if (carrier === undefined) {");
        writer.Indent();
        writer.WriteLine("carrier = __cope_callable_host(signature, hostCallable);");
        writer.WriteLine("bySignature.set(signature, carrier);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("return carrier;");
        writer.Unindent();
        writer.WriteLine("}");
        if (production)
        {
            EmitProductionCallableCapture(writer);
        }
        else
        {
            writer.WriteLine("function __cope_callable_capture(signature, code, values) {");
            writer.Indent();
            writer.WriteLine("const environment = Object.create(null);");
            writer.WriteLine("__cope_callable_environment_values.set(environment, Object.freeze(values.slice()));");
            writer.WriteLine("__cope_callable_environment_instances.add(environment);");
            writer.WriteLine("Object.freeze(environment);");
            writer.WriteLine("const carrier = Object.create(null);");
            writer.WriteLine("__cope_callable_signatures.set(carrier, signature);");
            writer.WriteLine("__cope_callable_codes.set(carrier, code);");
            writer.WriteLine("__cope_callable_environments.set(carrier, environment);");
            writer.WriteLine("__cope_callable_instances.add(carrier);");
            writer.WriteLine("return Object.freeze(carrier);");
            writer.Unindent();
            writer.WriteLine("}");
        }
        EmitCallableDispatch(writer, "__cope_callable_invoke", signature: null, arity: 0, usesEnvironments: true);
    }

    private static void EmitLocalCallableRuntime(JavaScriptTextWriter writer, bool usesCapturedCallables, bool production)
    {
        writer.WriteLine("const __cope_callable_instances = new WeakSet();");
        writer.WriteLine("const __cope_callable_signatures = new WeakMap();");
        writer.WriteLine("const __cope_callable_codes = new WeakMap();");
        writer.WriteLine("const __cope_callable_host_carriers = new WeakMap();");
        if (usesCapturedCallables)
        {
            writer.WriteLine("const __cope_callable_environments = new WeakMap();");
            writer.WriteLine("const __cope_callable_environment_instances = new WeakSet();");
            writer.WriteLine("const __cope_callable_environment_values = new WeakMap();");
        }

        if (production)
        {
            EmitProductionCallableReference(writer);
        }
        else
        {
            writer.WriteLine("function __cope_callable_ref(signature, code) {");
            writer.Indent();
            writer.WriteLine("const carrier = Object.create(null);");
            writer.WriteLine("__cope_callable_signatures.set(carrier, signature);");
            writer.WriteLine("__cope_callable_codes.set(carrier, code);");
            writer.WriteLine("__cope_callable_instances.add(carrier);");
            writer.WriteLine("return Object.freeze(carrier);");
            writer.Unindent();
            writer.WriteLine("}");
        }
        writer.WriteLine("function __cope_callable_host(signature, hostCallable) {");
        writer.Indent();
        writer.WriteLine("if (typeof hostCallable !== \"function\") throw new Error(\"COPE-PANIC-CALLABLE: host returned a non-callable value\");");
        writer.WriteLine("return __cope_callable_ref(signature, (...argumentsInOrder) => hostCallable(...argumentsInOrder));");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("function __cope_callable_host_retained(signature, hostCallable) {");
        writer.Indent();
        writer.WriteLine("if (typeof hostCallable !== \"function\") throw new Error(\"COPE-PANIC-CALLABLE: host supplied a non-callable callback argument\");");
        writer.WriteLine("let bySignature = __cope_callable_host_carriers.get(hostCallable);");
        writer.WriteLine("if (bySignature === undefined) {");
        writer.Indent();
        writer.WriteLine("bySignature = new Map();");
        writer.WriteLine("__cope_callable_host_carriers.set(hostCallable, bySignature);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("let carrier = bySignature.get(signature);");
        writer.WriteLine("if (carrier === undefined) {");
        writer.Indent();
        writer.WriteLine("carrier = __cope_callable_host(signature, hostCallable);");
        writer.WriteLine("bySignature.set(signature, carrier);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("return carrier;");
        writer.Unindent();
        writer.WriteLine("}");
        if (usesCapturedCallables)
        {
            if (production)
            {
                EmitProductionCallableCapture(writer);
            }
            else
            {
                writer.WriteLine("function __cope_callable_capture(signature, code, values) {");
                writer.Indent();
                writer.WriteLine("const environment = Object.create(null);");
                writer.WriteLine("__cope_callable_environment_values.set(environment, Object.freeze(values.slice()));");
                writer.WriteLine("__cope_callable_environment_instances.add(environment);");
                writer.WriteLine("Object.freeze(environment);");
                writer.WriteLine("const carrier = Object.create(null);");
                writer.WriteLine("__cope_callable_signatures.set(carrier, signature);");
                writer.WriteLine("__cope_callable_codes.set(carrier, code);");
                writer.WriteLine("__cope_callable_environments.set(carrier, environment);");
                writer.WriteLine("__cope_callable_instances.add(carrier);");
                writer.WriteLine("return Object.freeze(carrier);");
                writer.Unindent();
                writer.WriteLine("}");
            }
        }

        EmitCallableDispatch(writer, "__cope_callable_invoke", signature: null, arity: 0, usesCapturedCallables);
    }

    // Production callables are plain JavaScript functions: a reference is the function itself and a
    // capture is the code function bound to its snapshot values. Each one is registered when it is
    // created, so the checked boundary invoke and the validators keep working, while calls inside
    // generated code are direct calls with no registry lookups.
    private static void EmitProductionCallableReference(JavaScriptTextWriter writer)
    {
        writer.WriteLine("function __cope_callable_register(signature, carrier) {");
        writer.Indent();
        writer.WriteLine("__cope_callable_signatures.set(carrier, signature);");
        writer.WriteLine("__cope_callable_codes.set(carrier, carrier);");
        writer.WriteLine("__cope_callable_instances.add(carrier);");
        writer.WriteLine("return carrier;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("function __cope_callable_ref(signature, code) {");
        writer.Indent();
        writer.WriteLine("if (__cope_callable_signatures.get(code) === signature) return code;");
        writer.WriteLine("if (__cope_callable_instances.has(code)) return __cope_callable_register(signature, (...argumentsInOrder) => code(...argumentsInOrder));");
        writer.WriteLine("return __cope_callable_register(signature, code);");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitProductionCallableCapture(JavaScriptTextWriter writer)
    {
        writer.WriteLine("function __cope_callable_capture(signature, code, values) {");
        writer.Indent();
        writer.WriteLine("return __cope_callable_register(signature, code.bind(undefined, ...values));");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitCallableDispatch(JavaScriptTextWriter writer, string name, string? signature, int arity, bool usesEnvironments)
    {
        string parameters = signature is null
            ? ", signature, argumentsInOrder"
            : string.Concat(Enumerable.Range(0, arity).Select(index => $", arg{index}"));
        string arguments = signature is null ? "...argumentsInOrder" : parameters.TrimStart(',', ' ');
        string expectedSignature = signature is null ? "signature" : JavaScriptLiteralWriter.WriteString(signature);
        writer.WriteLine($"function {name}(carrier{parameters}) {{");
        writer.Indent();
        writer.WriteLine($"if (!__cope_callable_instances.has(carrier) || __cope_callable_signatures.get(carrier) !== {expectedSignature}) throw new Error(\"COPE-PANIC-CALLABLE: invalid callable\");");
        writer.WriteLine("const code = __cope_callable_codes.get(carrier);");
        if (usesEnvironments)
        {
            writer.WriteLine("const environment = __cope_callable_environments.get(carrier);");
            writer.WriteLine($"if (environment === undefined) return code({arguments});");
            writer.WriteLine("if (!__cope_callable_environment_instances.has(environment)) throw new Error(\"COPE-PANIC-CALLABLE: invalid environment\");");
            string capturedArguments = arguments.Length == 0 ? string.Empty : $", {arguments}";
            writer.WriteLine($"return code(...__cope_callable_environment_values.get(environment){capturedArguments});");
        }
        else
        {
            writer.WriteLine($"return code({arguments});");
        }
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static bool ProgramUsesCallables(MirProgram program)
        => program.Functions.Any(function => ContainsCallableType(function.ReturnType)
            || function.Parameters.Any(parameter => ContainsCallableType(parameter.Type))
            || function.Locals.Any(local => ContainsCallableType(local.Type))
            || function.Body.Any(StatementUsesCallables))
            || program.Functions.Any(function => function.Body.Any(StatementUsesJavaScriptHostCallables));

    private static bool StatementUsesJavaScriptHostCallables(MirStatement statement) => statement switch
    {
        MirVariableDeclarationStatement declaration => ExpressionUsesJavaScriptHostCallables(declaration.Initializer),
        MirExpressionStatement expression => ExpressionUsesJavaScriptHostCallables(expression.Expression),
        MirReturnStatement { Expression: not null } returned => ExpressionUsesJavaScriptHostCallables(returned.Expression),
        MirIfStatement conditional => ExpressionUsesJavaScriptHostCallables(conditional.Condition)
            || conditional.ThenStatements.Any(StatementUsesJavaScriptHostCallables)
            || (conditional.ElseStatements?.Any(StatementUsesJavaScriptHostCallables) ?? false),
        _ => false,
    };

    private static bool ExpressionUsesJavaScriptHostCallables(MirExpression expression) => expression switch
    {
        MirTextDocumentExpression document => document.Slots.Any(slot => ExpressionUsesJavaScriptHostCallables(slot.Expression)),
        MirJavaScriptHostCallExpression host => host.Type is MirCallableType
            || host.Arguments.Any(argument => argument.Type is MirCallableType)
            || host.Arguments.Any(ExpressionUsesJavaScriptHostCallables),
        _ => false,
    };

    private static bool ProgramUsesCapturedCallables(MirProgram program)
        => program.Functions.Any(function => function.Body.Any(StatementUsesCapturedCallables));

    private static bool StatementUsesCapturedCallables(MirStatement statement) => statement switch
    {
        MirVariableDeclarationStatement declaration => ExpressionUsesCapturedCallables(declaration.Initializer),
        MirExpressionStatement expression => ExpressionUsesCapturedCallables(expression.Expression),
        MirReturnStatement { Expression: not null } returned => ExpressionUsesCapturedCallables(returned.Expression),
        MirIfStatement conditional => ExpressionUsesCapturedCallables(conditional.Condition)
            || conditional.ThenStatements.Any(StatementUsesCapturedCallables)
            || (conditional.ElseStatements?.Any(StatementUsesCapturedCallables) ?? false),
        MirWhileStatement loop => ExpressionUsesCapturedCallables(loop.Condition) || loop.BodyStatements.Any(StatementUsesCapturedCallables),
        MirForStatement loop => (loop.Initializer is not null && StatementUsesCapturedCallables(loop.Initializer))
            || (loop.Condition is not null && ExpressionUsesCapturedCallables(loop.Condition))
            || (loop.Increment is not null && ExpressionUsesCapturedCallables(loop.Increment))
            || loop.BodyStatements.Any(StatementUsesCapturedCallables),
        _ => false,
    };

    private static bool StatementUsesTableWith(MirStatement statement) => statement switch
    {
        MirVariableDeclarationStatement declaration => ExpressionUsesTableWith(declaration.Initializer),
        MirResourceUsingDeclarationStatement declaration => ExpressionUsesTableWith(declaration.Initializer),
        MirExpressionStatement expression => ExpressionUsesTableWith(expression.Expression),
        MirReturnStatement { Expression: not null } returned => ExpressionUsesTableWith(returned.Expression),
        MirIfStatement conditional => ExpressionUsesTableWith(conditional.Condition)
            || conditional.ThenStatements.Any(StatementUsesTableWith)
            || (conditional.ElseStatements?.Any(StatementUsesTableWith) ?? false),
        MirWhileStatement loop => ExpressionUsesTableWith(loop.Condition)
            || loop.BodyStatements.Any(StatementUsesTableWith),
        MirForStatement loop => (loop.Initializer is not null && StatementUsesTableWith(loop.Initializer))
            || (loop.Condition is not null && ExpressionUsesTableWith(loop.Condition))
            || (loop.Increment is not null && ExpressionUsesTableWith(loop.Increment))
            || loop.BodyStatements.Any(StatementUsesTableWith),
        _ => false,
    };

    private static bool ExpressionUsesTableWith(MirExpression expression) => expression switch
    {
        MirTextDocumentExpression document => document.Slots.Any(slot => ExpressionUsesTableWith(slot.Expression)),
        MirArrayLengthExpression length => ExpressionUsesTableWith(length.Receiver),
        MirArrayElementAccessExpression access => ExpressionUsesTableWith(access.Receiver) || ExpressionUsesTableWith(access.Index),
        MirTableChangesExpression update => true,
        MirTableWithRowExpression update => true,
        MirTableRecalculationExpression recalculation => recalculation.Inputs.Any(input => ExpressionUsesTableWith(input.Value)),
        MirTableSummaryExpression summary => ExpressionUsesTableWith(summary.Source),
        MirTableAggregateExpression aggregate => ExpressionUsesTableWith(aggregate.Receiver),
        MirTableRowsExpression rows => ExpressionUsesTableWith(rows.Table),
        MirTableWhereExpression where => ExpressionUsesTableWith(where.Source) || where.Predicates.Any(ExpressionUsesTableWith),
        MirTableSelectExpression select => ExpressionUsesTableWith(select.Source) || ExpressionUsesTableWith(select.Projector),
        MirTableWithExpression => true,
        MirAssignmentExpression assignment => ExpressionUsesTableWith(assignment.Expression),
        MirUnaryExpression unary => ExpressionUsesTableWith(unary.Operand),
        MirBinaryExpression binary => ExpressionUsesTableWith(binary.Left) || ExpressionUsesTableWith(binary.Right),
        MirCallExpression call => call.Arguments.Any(ExpressionUsesTableWith),
        MirInvokeExpression invoke => ExpressionUsesTableWith(invoke.Callee) || invoke.Arguments.Any(ExpressionUsesTableWith),
        MirArrayExpression array => array.Elements.Any(ExpressionUsesTableWith),
        MirRecordConstructionExpression record => record.Initializers.Any(initializer => ExpressionUsesTableWith(initializer.Value)),
        MirRecordFieldAccessExpression access => ExpressionUsesTableWith(access.Receiver),
        MirRecordWithExpression update => ExpressionUsesTableWith(update.Source)
            || update.Replacements.Any(replacement => ExpressionUsesTableWith(replacement.Value)),
        MirEnumValueExpression value => value.Arguments.Any(ExpressionUsesTableWith),
        MirMatchExpression match => ExpressionUsesTableWith(match.Scrutinee)
            || match.Arms.Any(arm => ExpressionUsesTableWith(arm.Expression)),
        MirResultMatchExpression match => ExpressionUsesTableWith(match.Scrutinee)
            || ExpressionUsesTableWith(match.OkExpression)
            || ExpressionUsesTableWith(match.ErrExpression),
        MirIfExpression conditional => ExpressionUsesTableWith(conditional.Condition)
            || ExpressionUsesTableWith(conditional.ThenExpression)
            || ExpressionUsesTableWith(conditional.ElseExpression),
        MirOkExpression ok => ExpressionUsesTableWith(ok.Payload),
        MirErrExpression err => ExpressionUsesTableWith(err.Payload),
        MirPropagateExpression propagate => ExpressionUsesTableWith(propagate.Operand),
        MirUnwrapExpression unwrap => ExpressionUsesTableWith(unwrap.Operand),
        MirTryExpression attempt => attempt.Protected.PrefixStatements.Any(StatementUsesTableWith)
            || ExpressionUsesTableWith(attempt.Protected.ValueExpression)
            || attempt.Handler.PrefixStatements.Any(StatementUsesTableWith)
            || ExpressionUsesTableWith(attempt.Handler.ValueExpression),
        _ => false,
    };

    private static bool ExpressionUsesCapturedCallables(MirExpression expression) => expression switch
    {
        MirTextDocumentExpression document => document.Slots.Any(slot => ExpressionUsesCapturedCallables(slot.Expression)),
        MirArrayLengthExpression length => ExpressionUsesCapturedCallables(length.Receiver),
        MirArrayElementAccessExpression access => ExpressionUsesCapturedCallables(access.Receiver) || ExpressionUsesCapturedCallables(access.Index),
        MirTableChangesExpression update => update.Children.Any(ExpressionUsesCapturedCallables),
        MirTableWithRowExpression update => update.Children.Any(ExpressionUsesCapturedCallables),
        MirTableRecalculationExpression recalculation => recalculation.Inputs.Any(input => ExpressionUsesCapturedCallables(input.Value)),
        MirTableSummaryExpression summary => ExpressionUsesCapturedCallables(summary.Source),
        MirTableAggregateExpression aggregate => ExpressionUsesCapturedCallables(aggregate.Receiver),
        MirTableRowsExpression rows => ExpressionUsesCapturedCallables(rows.Table),
        MirTableWhereExpression where => ExpressionUsesCapturedCallables(where.Source) || where.Predicates.Any(ExpressionUsesCapturedCallables),
        MirTableSelectExpression select => ExpressionUsesCapturedCallables(select.Source) || ExpressionUsesCapturedCallables(select.Projector),
        MirCallableConstructionExpression => true,
        MirAssignmentExpression assignment => ExpressionUsesCapturedCallables(assignment.Expression),
        MirUnaryExpression unary => ExpressionUsesCapturedCallables(unary.Operand),
        MirBinaryExpression binary => ExpressionUsesCapturedCallables(binary.Left) || ExpressionUsesCapturedCallables(binary.Right),
        MirCallExpression call => call.Arguments.Any(ExpressionUsesCapturedCallables),
        MirInvokeExpression invoke => ExpressionUsesCapturedCallables(invoke.Callee) || invoke.Arguments.Any(ExpressionUsesCapturedCallables),
        MirArrayExpression array => array.Elements.Any(ExpressionUsesCapturedCallables),
        MirRecordConstructionExpression record => record.Initializers.Any(initializer => ExpressionUsesCapturedCallables(initializer.Value)),
        MirRecordFieldAccessExpression access => ExpressionUsesCapturedCallables(access.Receiver),
        MirTableWithExpression update => ExpressionUsesCapturedCallables(update.Source) || update.Replacements.Any(replacement => ExpressionUsesCapturedCallables(replacement.Value)),
        MirRecordWithExpression update => ExpressionUsesCapturedCallables(update.Source) || update.Replacements.Any(replacement => ExpressionUsesCapturedCallables(replacement.Value)),
        MirEnumValueExpression value => value.Arguments.Any(ExpressionUsesCapturedCallables),
        MirMatchExpression match => ExpressionUsesCapturedCallables(match.Scrutinee) || match.Arms.Any(arm => ExpressionUsesCapturedCallables(arm.Expression)),
        MirResultMatchExpression match => ExpressionUsesCapturedCallables(match.Scrutinee) || ExpressionUsesCapturedCallables(match.OkExpression) || ExpressionUsesCapturedCallables(match.ErrExpression),
        MirIfExpression conditional => ExpressionUsesCapturedCallables(conditional.Condition) || ExpressionUsesCapturedCallables(conditional.ThenExpression) || ExpressionUsesCapturedCallables(conditional.ElseExpression),
        MirOkExpression ok => ExpressionUsesCapturedCallables(ok.Payload),
        MirErrExpression err => ExpressionUsesCapturedCallables(err.Payload),
        MirPropagateExpression propagate => ExpressionUsesCapturedCallables(propagate.Operand),
        MirUnwrapExpression unwrap => ExpressionUsesCapturedCallables(unwrap.Operand),
        MirTryExpression attempt => attempt.Protected.PrefixStatements.Any(StatementUsesCapturedCallables)
            || ExpressionUsesCapturedCallables(attempt.Protected.ValueExpression)
            || attempt.Handler.PrefixStatements.Any(StatementUsesCapturedCallables)
            || ExpressionUsesCapturedCallables(attempt.Handler.ValueExpression),
        MirJavaScriptHostCallExpression host => host.Arguments.Any(ExpressionUsesCapturedCallables),
        _ => false,
    };

    private static bool StatementUsesCallables(MirStatement statement) => statement switch
    {
        MirVariableDeclarationStatement declaration => ExpressionUsesCallables(declaration.Initializer),
        MirExpressionStatement expression => ExpressionUsesCallables(expression.Expression),
        MirReturnStatement { Expression: not null } returned => ExpressionUsesCallables(returned.Expression),
        MirIfStatement conditional => ExpressionUsesCallables(conditional.Condition) || conditional.ThenStatements.Any(StatementUsesCallables) || (conditional.ElseStatements?.Any(StatementUsesCallables) ?? false),
        MirWhileStatement loop => ExpressionUsesCallables(loop.Condition) || loop.BodyStatements.Any(StatementUsesCallables),
        MirForStatement loop => (loop.Initializer is not null && StatementUsesCallables(loop.Initializer)) || (loop.Condition is not null && ExpressionUsesCallables(loop.Condition)) || (loop.Increment is not null && ExpressionUsesCallables(loop.Increment)) || loop.BodyStatements.Any(StatementUsesCallables),
        _ => false,
    };

    private static bool ExpressionUsesCallables(MirExpression expression) => expression switch
    {
        MirArrayLengthExpression length => ExpressionUsesCallables(length.Receiver),
        MirArrayElementAccessExpression access => ExpressionUsesCallables(access.Receiver) || ExpressionUsesCallables(access.Index),
        MirTableChangesExpression update => update.Children.Any(ExpressionUsesCallables),
        MirTableWithRowExpression update => update.Children.Any(ExpressionUsesCallables),
        MirTableRecalculationExpression recalculation => recalculation.Inputs.Any(input => ExpressionUsesCallables(input.Value)),
        MirTableSummaryExpression summary => ExpressionUsesCallables(summary.Source),
        MirFunctionReferenceExpression or MirInvokeExpression => true,
        MirCallableConstructionExpression => true,
        MirAssignmentExpression assignment => ExpressionUsesCallables(assignment.Expression),
        MirUnaryExpression unary => ExpressionUsesCallables(unary.Operand),
        MirBinaryExpression binary => ExpressionUsesCallables(binary.Left) || ExpressionUsesCallables(binary.Right),
        MirCallExpression call => call.Arguments.Any(ExpressionUsesCallables),
        MirTextDocumentExpression document => document.Slots.Any(slot => ExpressionUsesCallables(slot.Expression)),
        MirReactElementExpression element => ExpressionUsesCallables(element.ElementType)
            || element.Properties.Any(property => ExpressionUsesCallables(property.Value))
            || element.Children.Any(ExpressionUsesCallables),
        MirArrayExpression array => array.Elements.Any(ExpressionUsesCallables),
        MirRecordConstructionExpression construction => construction.Initializers.Any(initializer => ExpressionUsesCallables(initializer.Value)),
        MirRecordFieldAccessExpression access => ExpressionUsesCallables(access.Receiver),
        MirTableRowsExpression rows => ExpressionUsesCallables(rows.Table),
        MirTableWhereExpression where => ExpressionUsesCallables(where.Source) || where.Predicates.Any(ExpressionUsesCallables),
        MirTableSelectExpression select => ExpressionUsesCallables(select.Source) || ExpressionUsesCallables(select.Projector),
        MirTableAggregateExpression aggregate => ExpressionUsesCallables(aggregate.Receiver),
        MirTableWithExpression update => ExpressionUsesCallables(update.Source) || update.Replacements.Any(replacement => ExpressionUsesCallables(replacement.Value)),
        MirRecordWithExpression update => ExpressionUsesCallables(update.Source) || update.Replacements.Any(replacement => ExpressionUsesCallables(replacement.Value)),
        MirEnumValueExpression value => value.Arguments.Any(ExpressionUsesCallables),
        MirMatchExpression match => ExpressionUsesCallables(match.Scrutinee) || match.Arms.Any(arm => ExpressionUsesCallables(arm.Expression)),
        MirResultMatchExpression match => ExpressionUsesCallables(match.Scrutinee) || ExpressionUsesCallables(match.OkExpression) || ExpressionUsesCallables(match.ErrExpression),
        MirIfExpression conditional => ExpressionUsesCallables(conditional.Condition) || ExpressionUsesCallables(conditional.ThenExpression) || ExpressionUsesCallables(conditional.ElseExpression),
        MirOkExpression ok => ExpressionUsesCallables(ok.Payload),
        MirErrExpression err => ExpressionUsesCallables(err.Payload),
        MirPropagateExpression propagate => ExpressionUsesCallables(propagate.Operand),
        MirUnwrapExpression unwrap => ExpressionUsesCallables(unwrap.Operand),
        MirTryExpression attempt => attempt.Protected.PrefixStatements.Any(StatementUsesCallables) || ExpressionUsesCallables(attempt.Protected.ValueExpression) || attempt.Handler.PrefixStatements.Any(StatementUsesCallables) || ExpressionUsesCallables(attempt.Handler.ValueExpression),
        _ => false,
    };

    private static bool ContainsCallableType(MirType type) => type switch
    {
        MirCallableType => true,
        MirArrayType array => ContainsCallableType(array.ElementType),
        MirResultType result => ContainsCallableType(result.SuccessType) || ContainsCallableType(result.ErrorType),
        MirColumnType column => ContainsCallableType(column.ElementType),
        _ => false,
    };

    internal static string CallableTypeIdentity(MirCallableType callable)
        => "(" + string.Join(",", callable.Parameters.Select(parameter => MirTypeIdentity(parameter.Type))) + ")->" + MirTypeIdentity(callable.ReturnType);

    private static string MirTypeIdentity(MirType type) => type switch
    {
        MirArrayType array => "array(" + MirTypeIdentity(array.ElementType) + ")",
        MirMutableArrayType { IsGrowable: true } list => "mutable-list(" + MirTypeIdentity(list.ElementType) + ")",
        MirMapType map => (map.IsMutable ? "mutable-map(" : "map(") + MirTypeIdentity(map.KeyType) + "," + MirTypeIdentity(map.ValueType) + ")",
        MirSetType set => (set.IsMutable ? "mutable-set(" : "set(") + MirTypeIdentity(set.ElementType) + ")",
        MirResultType result => "result(" + MirTypeIdentity(result.SuccessType) + "," + MirTypeIdentity(result.ErrorType) + ")",
        MirCallableType callable => CallableTypeIdentity(callable),
        MirRecordType record => "record:" + record.RecordTypeId.Value,
        MirTableType table => "table:" + table.TableId.Value,
        MirTableRowType row => "row:" + row.RowTypeId,
        MirColumnType column => "column(" + MirTypeIdentity(column.ElementType) + ")",
        _ => "named:" + type.Identifier,
    };

    private static void EmitColumnRuntime(JavaScriptTextWriter writer, GeneratedNames names)
    {
        writer.WriteLine($"const {names.ColumnCarrierToken} = {TableRuntimeSymbol(names, names.ColumnCarrierToken, "cope.column")};");
        writer.WriteLine($"const {names.ColumnReadSlot} = {TableRuntimeSymbol(names, names.ColumnReadSlot, "cope.column.read")};");
        if (names.UsesTsonTableEncoding)
        {
            writer.WriteLine($"const {names.ColumnInstances} = {SharedTableInstances("table-columns")};");
            writer.WriteLine($"const {names.ColumnValuesSlot} = {TableRuntimeSymbol(names, names.ColumnValuesSlot, "cope.column.values")};");
        }
        writer.WriteLine($"const {names.TableRowTableSlot} = {TableRuntimeSymbol(names, names.TableRowTableSlot, "cope.table.row.table")};");
        writer.WriteLine($"const {names.TableRowIndexSlot} = {TableRuntimeSymbol(names, names.TableRowIndexSlot, "cope.table.row.index")};");
        writer.WriteLine();
        writer.WriteLine("class __CopeRelationError extends Error {");
        writer.WriteLine("    constructor(relation, duplicate, message) {");
        writer.WriteLine("        super(message);");
        writer.WriteLine("        this.relation = relation;");
        writer.WriteLine("        this.duplicate = duplicate;");
        writer.WriteLine("    }");
        writer.WriteLine("}");
        writer.WriteLine($"function {names.ColumnValidator}(value) {{");
        writer.Indent();
        string tsonValidation = names.UsesTsonTableEncoding
            ? $" || !{names.ColumnInstances}.has(value) || !Object.prototype.hasOwnProperty.call(value, {names.ColumnValuesSlot}) || !Array.isArray(value[{names.ColumnValuesSlot}]) || !Object.isFrozen(value[{names.ColumnValuesSlot}])"
            : " || Object.getOwnPropertySymbols(value).length !== 4";
        writer.WriteLine($"if (typeof value !== \"object\" || value === null || Object.getPrototypeOf(value) !== null || !Object.isFrozen(value) || !Object.prototype.hasOwnProperty.call(value, {names.ColumnCarrierToken}) || value[{names.ColumnCarrierToken}] !== {names.ColumnCarrierToken} || !Object.prototype.hasOwnProperty.call(value, {names.ColumnReadSlot}) || typeof value[{names.ColumnReadSlot}] !== \"function\"{tsonValidation}) {{");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitTrustedTableRuntime(
        JavaScriptTextWriter writer,
        EnumCatalog catalog,
        GeneratedNames names)
    {
        EnumInfo boundsError = catalog.GetEnum("TableBoundsError");
        string invalidIndex = EmitProductionEnumConstruction(
            boundsError,
            boundsError.Definition.Cases.Single(candidate => string.Equals(candidate.Name, "InvalidIndex", StringComparison.Ordinal)),
            names,
            ["index"]);
        string outOfBounds = EmitProductionEnumConstruction(
            boundsError,
            boundsError.Definition.Cases.Single(candidate => string.Equals(candidate.Name, "OutOfBounds", StringComparison.Ordinal)),
            names,
            ["index", "rowCount"]);

        writer.WriteLine("function __cope_table_row_view(rowToken, table, index) {");
        writer.Indent();
        writer.WriteLine("const row = Object.create(null);");
        writer.WriteLine("Object.defineProperties(row, {");
        writer.Indent();
        writer.WriteLine("[rowToken]: { value: rowToken, writable: false, enumerable: false, configurable: false },");
        writer.WriteLine($"[{names.TableRowTableSlot}]: {{ value: table, writable: false, enumerable: false, configurable: false }},");
        writer.WriteLine($"[{names.TableRowIndexSlot}]: {{ value: index, writable: false, enumerable: false, configurable: false }},");
        writer.Unindent();
        writer.WriteLine("});");
        writer.WriteLine("return Object.freeze(row);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("function __cope_table_trusted_read(index, rowCount, resultToken, storage, rowToken, table) {");
        writer.Indent();
        writer.WriteLine("if (!Number.isFinite(index) || !Number.isInteger(index)) {");
        writer.Indent();
        writer.WriteLine($"return {names.MakeValue}(resultToken, \"err\", [{invalidIndex}]);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("if (index < 0 || index >= rowCount) {");
        writer.Indent();
        writer.WriteLine($"return {names.MakeValue}(resultToken, \"err\", [{outOfBounds}]);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("const value = storage === null ? __cope_table_row_view(rowToken, table, index) : storage[index];");
        writer.WriteLine($"return {names.MakeValue}(resultToken, \"ok\", [value]);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("function __cope_table_trusted_column(columnToken, values, rowCount, resultToken) {");
        writer.Indent();
        writer.WriteLine("const storage = Object.freeze(values);");
        writer.WriteLine("const column = Object.create(null);");
        writer.WriteLine("Object.defineProperties(column, {");
        writer.Indent();
        writer.WriteLine($"[{names.ColumnCarrierToken}]: {{ value: {names.ColumnCarrierToken}, writable: false, enumerable: false, configurable: false }},");
        writer.WriteLine("[columnToken]: { value: columnToken, writable: false, enumerable: false, configurable: false },");
        writer.WriteLine($"[{TableCountSlot}]: {{ value: storage.length }},");
        if (names.UsesTsonTableEncoding)
        {
            writer.WriteLine($"[{names.ColumnValuesSlot}]: {{ value: storage, writable: false, enumerable: false, configurable: false }},");
        }
        writer.WriteLine($"[{names.ColumnReadSlot}]: {{ value: (index) => __cope_table_trusted_read(index, rowCount, resultToken, storage, null, null), writable: false, enumerable: false, configurable: false }},");
        writer.Unindent();
        writer.WriteLine("});");
        writer.WriteLine("Object.freeze(column);");
        if (names.UsesTsonTableEncoding)
        {
            writer.WriteLine($"{names.ColumnInstances}.add(column);");
        }
        writer.WriteLine("return column;");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitTableRuntime(
        JavaScriptTextWriter writer,
        MirTableDefinition table,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool usesTableWith)
    {
        EnumInfo boundsError = catalog.GetEnum("TableBoundsError");
        var boundsErrorToken = names.TypeToken(boundsError);
        writer.WriteLine($"const {names.TableTypeToken(table)} = {TableRuntimeSymbol(names, names.TableTypeToken(table), table.Id.Value)};");
        if (names.UsesTsonTableEncoding)
        {
            writer.WriteLine($"const {names.TableInstances(table)} = {SharedTableInstances("table:" + table.Id.Value)};");
        }
        writer.WriteLine($"const {names.TableRowTypeToken(table)} = {TableRuntimeSymbol(names, names.TableRowTypeToken(table), table.RowTypeId)};");
        writer.WriteLine($"const {names.TableRowReadSlot(table)} = {TableRuntimeSymbol(names, names.TableRowReadSlot(table), table.Id.Value + ".rows")};");
        foreach (MirTableColumnDefinition column in table.Columns)
        {
            writer.WriteLine($"const {names.TableColumnSlot(column)} = {TableRuntimeSymbol(names, names.TableColumnSlot(column), column.Id.Value)};");
            writer.WriteLine($"const {names.TableColumnToken(column)} = {TableRuntimeSymbol(names, names.TableColumnToken(column), column.Id.Value + ".column")};");
        }

        writer.WriteLine();
        EmitTableValidator(writer, table, names);
        writer.WriteLine();
        EmitTableRowValidator(writer, table, names);
        writer.WriteLine();
        if (IsProduction(names))
        {
            writer.WriteLine($"function {names.TableCreateRow(table)}(tableValue, index) {{ return __cope_table_row_view({names.TableRowTypeToken(table)}, tableValue, index); }}");
        }
        else
        {
            writer.WriteLine($"function {names.TableCreateRow(table)}(tableValue, index) {{");
            writer.Indent();
            writer.WriteLine("const row = Object.create(null);");
            writer.WriteLine("Object.defineProperties(row, {");
            writer.Indent();
            writer.WriteLine($"[{names.TableRowTypeToken(table)}]: {{ value: {names.TableRowTypeToken(table)}, writable: false, enumerable: false, configurable: false }},");
            writer.WriteLine($"[{names.TableRowTableSlot}]: {{ value: tableValue, writable: false, enumerable: false, configurable: false }},");
            writer.WriteLine($"[{names.TableRowIndexSlot}]: {{ value: index, writable: false, enumerable: false, configurable: false }},");
            writer.Unindent();
            writer.WriteLine("});");
            writer.WriteLine("return Object.freeze(row);");
            writer.Unindent();
            writer.WriteLine("}");
        }

        writer.WriteLine();
        string[] derivedInputs = table.DerivedPlan is { } plan
            ? Enumerable.Range(0, plan.Joins.Count + 1).Select(_ => names.NextTemporary("derived_input").ToString()).ToArray()
            : [];
        string parameters;
        string checkedRelations = table.DerivedPlan is null ? string.Empty : names.NextTemporary("checked_relations");
        if (table.DerivedPlan is not null)
        {
            parameters = string.Join(", ", derivedInputs) + ", " + checkedRelations + " = false";
        }
        else
        {
            parameters = usesTableWith ? "source = null, replacements = []" : string.Empty;
        }
        writer.WriteLine($"function {names.TableCreate(table)}({parameters}) {{");
        writer.Indent();
        IReadOnlyList<string> derivedColumns = table.DerivedPlan is not null
            ? EmitDerivedColumns(writer, table, derivedInputs, checkedRelations, catalog, results, names)
            : [];
        for (int columnIndex = 0; columnIndex < table.Columns.Count; columnIndex++)
        {
            MirTableColumnDefinition column = table.Columns[columnIndex];
            string values = table.DerivedPlan is null
                ? EmitTableInitializer(column.Constants, catalog, results, names)
                : derivedColumns[columnIndex];
            if (usesTableWith && table.DerivedPlan is null)
            {
                string sourceValues = $"Array.from({{ length: {SnapshotCount("source")} }}, (_, index) => source[{names.TableColumnSlot(column)}][{names.ColumnReadSlot}](index).$payload[0])";
                writer.WriteLine(IsProduction(names)
                    ? $"const {names.TableStorage(column)} = replacements[{columnIndex}] ?? (source === null ? {values} : {sourceValues});"
                    : $"const {names.TableStorage(column)} = Object.freeze(replacements[{columnIndex}] ?? (source === null ? {values} : {sourceValues}));");
            }
            else
            {
                writer.WriteLine(IsProduction(names)
                    ? $"const {names.TableStorage(column)} = {values};"
                    : $"const {names.TableStorage(column)} = Object.freeze({values});");
            }
            if (IsProduction(names))
            {
                MirResultType columnResult = new(column.ElementType, new MirNamedType("TableBoundsError"));
                writer.WriteLine($"const {names.TableColumnValue(column)} = __cope_table_trusted_column({names.TableColumnToken(column)}, {names.TableStorage(column)}, {names.TableStorage(column)}.length, {names.TypeToken(results.Get(columnResult))});");
                continue;
            }
            writer.WriteLine($"const {names.TableColumnValue(column)} = Object.create(null);");
            writer.WriteLine($"Object.defineProperties({names.TableColumnValue(column)}, {{");
            writer.Indent();
            writer.WriteLine($"[{names.ColumnCarrierToken}]: {{ value: {names.ColumnCarrierToken}, writable: false, enumerable: false, configurable: false }},");
            writer.WriteLine($"[{names.TableColumnToken(column)}]: {{ value: {names.TableColumnToken(column)}, writable: false, enumerable: false, configurable: false }},");
            writer.WriteLine($"[{TableCountSlot}]: {{ value: {names.TableStorage(column)}.length }},");
            if (names.UsesTsonTableEncoding)
            {
                writer.WriteLine($"[{names.ColumnValuesSlot}]: {{ value: {names.TableStorage(column)}, writable: false, enumerable: false, configurable: false }},");
            }
            writer.WriteLine($"[{names.ColumnReadSlot}]: {{ value: (index) => {{");
            writer.Indent();
            EmitBoundsCheckedResult(writer, "index", names.TableStorage(column) + ".length", column.ElementType, results, names, boundsError, boundsErrorToken, $"{names.TableStorage(column)}[index]");
            writer.Unindent();
            writer.WriteLine("}, writable: false, enumerable: false, configurable: false },");
            writer.Unindent();
            writer.WriteLine("});");
            writer.WriteLine($"Object.freeze({names.TableColumnValue(column)});");
            if (names.UsesTsonTableEncoding)
            {
                writer.WriteLine($"{names.ColumnInstances}.add({names.TableColumnValue(column)});");
            }
        }

        foreach (MirTableColumnDefinition column in table.Columns.Skip(1))
        {
            writer.WriteLine($"if ({names.TableStorage(column)}.length !== {names.TableStorage(table.Columns[0])}.length) throw new Error(\"Table snapshot has misaligned columns.\");");
        }
        if (usesTableWith && table.DerivedPlan is null)
        {
            writer.WriteLine($"if (source !== null && {names.TableStorage(table.Columns[0])}.length !== {SnapshotCount("source")}) throw new Error(\"Table replacement must preserve snapshot row count.\");");
        }
        writer.WriteLine("const value = Object.create(null);");
        writer.WriteLine("Object.defineProperties(value, {");
        writer.Indent();
        writer.WriteLine($"[{names.TableTypeToken(table)}]: {{ value: {names.TableTypeToken(table)}, writable: false, enumerable: false, configurable: false }},");
        writer.WriteLine($"[{TableCountSlot}]: {{ value: {names.TableStorage(table.Columns[0])}.length }},");
        writer.WriteLine($"[{names.TableRowReadSlot(table)}]: {{ value: (index) => {{");
        writer.Indent();
        MirResultType rowResult = new(new MirTableRowType(table.RowTypeId, table.Name + ".Row"), new MirNamedType("TableBoundsError"));
        if (IsProduction(names))
        {
            writer.WriteLine($"return __cope_table_trusted_read(index, {names.TableStorage(table.Columns[0])}.length, {names.TypeToken(results.Get(rowResult))}, null, {names.TableRowTypeToken(table)}, value);");
        }
        else
        {
            EmitBoundsCheckedResult(writer, "index", names.TableStorage(table.Columns[0]) + ".length", rowResult.SuccessType, results, names, boundsError, boundsErrorToken, $"{names.TableCreateRow(table)}(value, index)");
        }
        writer.Unindent();
        writer.WriteLine("}, writable: false, enumerable: false, configurable: false },");
        foreach (MirTableColumnDefinition column in table.Columns)
        {
            writer.WriteLine($"[{names.TableColumnSlot(column)}]: {{ value: {names.TableColumnValue(column)}, writable: false, enumerable: false, configurable: false }},");
        }
        writer.Unindent();
        writer.WriteLine("});");
        if (names.UsesTsonTableEncoding)
        {
            writer.WriteLine("Object.freeze(value);");
            writer.WriteLine($"{names.TableInstances(table)}.add(value);");
            writer.WriteLine("return value;");
        }
        else
        {
            writer.WriteLine("return Object.freeze(value);");
        }
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine();
        string dependencies = table.DerivedPlan is null
            ? string.Empty
            : string.Join(", ", new[] { names.TableSingleton(catalog.GetTable(table.DerivedPlan.SourceTableId)).ToString() }
                .Concat(table.DerivedPlan.Joins.Select(join => names.TableSingleton(catalog.GetTable(join.JoinedTableId)).ToString())));
        writer.WriteLine($"const {names.TableSingleton(table)} = {names.TableCreate(table)}({dependencies});");
    }

    private static void EmitTableValidator(JavaScriptTextWriter writer, MirTableDefinition table, GeneratedNames names)
    {
        writer.WriteLine($"function {names.TableValidator(table)}(value) {{");
        writer.Indent();
        string tableValidation = names.UsesTsonTableEncoding
            ? $"if (typeof value !== \"object\" || value === null || Object.getPrototypeOf(value) !== null || !Object.isFrozen(value) || !{names.TableInstances(table)}.has(value) || !Object.prototype.hasOwnProperty.call(value, {names.TableTypeToken(table)}) || value[{names.TableTypeToken(table)}] !== {names.TableTypeToken(table)} || !Object.prototype.hasOwnProperty.call(value, {names.TableRowReadSlot(table)}) || typeof value[{names.TableRowReadSlot(table)}] !== \"function\") {{"
            : $"if (typeof value !== \"object\" || value === null || Object.getPrototypeOf(value) !== null || !Object.isFrozen(value) || !Object.prototype.hasOwnProperty.call(value, {names.TableTypeToken(table)}) || value[{names.TableTypeToken(table)}] !== {names.TableTypeToken(table)} || !Object.prototype.hasOwnProperty.call(value, {names.TableRowReadSlot(table)}) || typeof value[{names.TableRowReadSlot(table)}] !== \"function\" || Object.getOwnPropertySymbols(value).length !== {table.Columns.Count + 3}) {{";
        writer.WriteLine(tableValidation);
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");
        foreach (MirTableColumnDefinition column in table.Columns)
        {
            writer.WriteLine($"if (!Object.prototype.hasOwnProperty.call(value, {names.TableColumnSlot(column)})) {{ {names.Panic}(); }}");
        }
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitTableRowValidator(JavaScriptTextWriter writer, MirTableDefinition table, GeneratedNames names)
    {
        writer.WriteLine($"function {names.TableRowValidator(table)}(value) {{");
        writer.Indent();
        string rowSymbolValidation = names.UsesTsonTableEncoding ? string.Empty : " || Object.getOwnPropertySymbols(value).length !== 3";
        writer.WriteLine($"if (typeof value !== \"object\" || value === null || Object.getPrototypeOf(value) !== null || !Object.isFrozen(value) || !Object.prototype.hasOwnProperty.call(value, {names.TableRowTypeToken(table)}) || value[{names.TableRowTypeToken(table)}] !== {names.TableRowTypeToken(table)} || !Object.prototype.hasOwnProperty.call(value, {names.TableRowTableSlot}) || !Object.prototype.hasOwnProperty.call(value, {names.TableRowIndexSlot}) || !Number.isInteger(value[{names.TableRowIndexSlot}]){rowSymbolValidation}) {{");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"{names.TableValidator(table)}(value[{names.TableRowTableSlot}]);");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitBoundsCheckedResult(
        JavaScriptTextWriter writer,
        string index,
        string rowCount,
        MirType successType,
        ResultCatalog results,
        GeneratedNames names,
        EnumInfo boundsError,
        string boundsErrorToken,
        string successValue)
    {
        MirResultType resultType = new(successType, new MirNamedType("TableBoundsError"));
        var resultToken = names.TypeToken(results.Get(resultType));
        string invalidIndex = IsProduction(names)
            ? EmitProductionEnumConstruction(
                boundsError,
                boundsError.Definition.Cases.Single(candidate => string.Equals(candidate.Name, "InvalidIndex", StringComparison.Ordinal)),
                names,
                [index])
            : $"{names.MakeValue}({boundsErrorToken}, \"InvalidIndex\", [{index}])";
        string outOfBounds = IsProduction(names)
            ? EmitProductionEnumConstruction(
                boundsError,
                boundsError.Definition.Cases.Single(candidate => string.Equals(candidate.Name, "OutOfBounds", StringComparison.Ordinal)),
                names,
                [index, rowCount])
            : $"{names.MakeValue}({boundsErrorToken}, \"OutOfBounds\", [{index}, {rowCount}])";
        writer.WriteLine($"if (!Number.isFinite({index}) || !Number.isInteger({index})) {{");
        writer.Indent();
        writer.WriteLine($"return {names.MakeValue}({resultToken}, \"err\", [{invalidIndex}]);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"if ({index} < 0 || {index} >= {rowCount}) {{");
        writer.Indent();
        writer.WriteLine($"return {names.MakeValue}({resultToken}, \"err\", [{outOfBounds}]);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"return {names.MakeValue}({resultToken}, \"ok\", [{successValue}]);");
    }

    private static string EmitTableInitializer(IReadOnlyList<MirTableConstant> constants, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        if (constants is not InitializerSequence<MirTableConstant> sequence)
        {
            return "[" + string.Join(", ", constants.Select(constant => EmitTableConstant(constant, catalog, results, names))) + "]";
        }
        var source = new System.Text.StringBuilder();
        source.AppendLine("(() => {");
        source.AppendLine("    const values = [];");
        for (int segment = 0; segment < sequence.Values.Count; segment++)
        {
            if (sequence.Counts[segment] == 0)
            {
                continue;
            }
            source.AppendLine($"    for (let turn = 0; turn < {sequence.Counts[segment]}; turn++) {{");
            source.AppendLine($"        values.push({EmitTableConstant(sequence.Values[segment], catalog, results, names)});");
            source.AppendLine("    }");
        }
        source.AppendLine("    return values;");
        source.Append("})()");
        return source.ToString();
    }

    private static string EmitTableConstant(MirTableConstant constant, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        return constant switch
        {
            MirTableLiteralConstant { Value: bool value } => value ? "true" : "false",
            MirTableLiteralConstant { Value: string value } => JavaScriptLiteralWriter.WriteString(value),
            MirTableLiteralConstant literal => JavaScriptLiteralWriter.WriteNumber(literal.Value),
            MirTableArrayConstant array => $"Object.freeze({EmitTableInitializer(array.Elements, catalog, results, names)})",
            MirTableRecordConstant record => EmitTableRecordConstant(record, catalog, results, names),
            MirTableEnumConstant value => EmitTableEnumConstant(value, catalog, results, names),
            MirTableResultConstant result => $"{names.MakeValue}({names.TypeToken(results.Get(result.Type))}, \"{(result.IsOk ? "ok" : "err")}\", [{EmitTableConstant(result.Payload, catalog, results, names)}])",
            _ => throw new InvalidOperationException($"Unsupported validated table constant {constant.GetType().Name}."),
        };
    }

    private static string EmitTableEnumConstant(
        MirTableEnumConstant value,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names)
    {
        EnumInfo enumInfo = catalog.GetEnum(value.EnumName);
        string[] payloads = value.Payloads
            .Select(payload => EmitTableConstant(payload, catalog, results, names))
            .ToArray();
        if (IsProduction(names))
        {
            MirEnumCase enumCase = enumInfo.Definition.Cases.Single(
                candidate => string.Equals(candidate.Name, value.CaseName, StringComparison.Ordinal));
            return EmitProductionEnumConstruction(enumInfo, enumCase, names, payloads);
        }

        return $"{names.MakeValue}({names.TypeToken(enumInfo)}, {JavaScriptLiteralWriter.WriteString(value.CaseName)}, [{string.Join(", ", payloads)}])";
    }

    private static string EmitTableRecordConstant(MirTableRecordConstant constant, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        MirRecordDefinition record = catalog.GetRecord(constant.RecordTypeId);
        var values = constant.Fields.ToDictionary(field => field.FieldId, field => field.Value);
        return $"{RecordConstructionName(record, names)}({string.Join(", ", record.Fields.Select(field => EmitTableConstant(values[field.Id], catalog, results, names)))})";
    }

    private static void EmitRecordRuntime(JavaScriptTextWriter writer, MirRecordDefinition record, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool shareAcrossModules)
    {
        string carrierDefinitionId = GeneratedNames.RecordCarrierDefinitionId(record);
        string validatorDefinitionId = GeneratedNames.RecordValidatorDefinitionId(record);
        writer.BeginGeneratedDefinition(carrierDefinitionId);
        writer.WriteLine();
        var typeToken = names.RecordTypeToken(record);
        string registration = "__cope_m3_record_registration_" + record.Id.Value;
        if (shareAcrossModules)
        {
            writer.WriteLine($"const {registration} = __cope_m3_record_registration({JavaScriptLiteralWriter.WriteString(record.Id.Value)});");
            writer.WriteLine($"const {typeToken} = {registration}.type;");
            writer.WriteLine($"const {names.RecordInstances(record)} = {registration}.instances;");
        }
        else
        {
            writer.WriteLine($"const {typeToken} = Symbol({JavaScriptLiteralWriter.WriteString(names.SymbolDescription(typeToken, record.Id.Value))});");
            if (!IsProduction(names))
            {
                writer.WriteLine($"const {names.RecordInstances(record)} = new WeakSet();");
            }
        }
        foreach (MirRecordFieldDefinition field in record.Fields)
        {
            if (IsProduction(names))
            {
                continue;
            }
            string fieldValue = shareAcrossModules
                ? $"__cope_m3_record_field({registration}, {JavaScriptLiteralWriter.WriteString(field.Id.Value)})"
                : $"Symbol({JavaScriptLiteralWriter.WriteString(names.SymbolDescription(names.RecordFieldSlot(field), field.Id.Value))})";
            writer.WriteLine($"const {names.RecordFieldSlot(field)} = {fieldValue};");
        }

        writer.WriteLine();
        string parameters = string.Join(", ", record.Fields.Select((_, index) => $"field{index}"));
        writer.WriteLine($"function {names.RecordConstructor(record)}({parameters}) {{");
        writer.Indent();
        if (IsProduction(names))
        {
            // A production record is a plain object with its declared fields in declaration order: the
            // object a TypeScript program would write. Every record of one type shares one hidden class,
            // and JSON.parse produces that same hidden class for the same keys, so decoded objects can
            // be records without copying.
            writer.WriteLine($"return {ProductionRecordLiteral(record, record.Fields.Select((_, index) => $"field{index}").ToArray())};");
        }
        else
        {
            writer.WriteLine("const value = Object.create(null);");
            writer.WriteLine("Object.defineProperties(value, {");
            writer.Indent();
            writer.WriteLine($"[{typeToken}]: {{ value: {typeToken}, writable: false, enumerable: false, configurable: false }},");
            for (int index = 0; index < record.Fields.Count; index += 1)
            {
                writer.WriteLine($"[{names.RecordFieldSlot(record.Fields[index])}]: {{ value: field{index}, writable: false, enumerable: false, configurable: false }},");
            }
            writer.Unindent();
            writer.WriteLine("});");
            writer.WriteLine("Object.freeze(value);");
            writer.WriteLine($"{names.RecordInstances(record)}.add(value);");
            writer.WriteLine("return value;");
        }
        writer.Unindent();
        writer.WriteLine("}");

        writer.EndGeneratedDefinition(carrierDefinitionId);
        writer.BeginGeneratedDefinition(validatorDefinitionId);
        typeToken = names.RecordTypeToken(record);
        writer.WriteLine();
        writer.WriteLine($"function {names.RecordValidator(record)}(value) {{");
        writer.Indent();
        if (IsProduction(names))
        {
            var productionConditions = new List<string>
            {
                "typeof value !== \"object\"",
                "value === null",
                $"Object.keys(value).length !== {record.Fields.Count}",
            };
            productionConditions.AddRange(record.Fields.Select(field => $"!Object.prototype.hasOwnProperty.call(value, {JavaScriptLiteralWriter.WriteString(ProductionRecordFieldName(record, field))})"));
            writer.WriteLine($"if ({string.Join(" || ", productionConditions)}) {{");
            writer.Indent();
            writer.WriteLine($"{names.Panic}();");
            writer.Unindent();
            writer.WriteLine("}");
            foreach (MirRecordFieldDefinition field in record.Fields)
            {
                string property = "value." + ProductionRecordFieldName(record, field);
                writer.WriteLine($"if (!({PayloadTypeCondition(property, field.Type, catalog, results, names)})) {{ {names.Panic}(); }}");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.EndGeneratedDefinition(validatorDefinitionId);
            return;
        }

        var conditions = new List<string>
        {
            "typeof value !== \"object\"",
            "value === null",
            "Object.getPrototypeOf(value) !== null",
            "!Object.isFrozen(value)",
            $"!{names.RecordInstances(record)}.has(value)",
            $"!Object.prototype.hasOwnProperty.call(value, {typeToken})",
            $"value[{typeToken}] !== {typeToken}",
        };
        conditions.AddRange(record.Fields.Select(field => $"!Object.prototype.hasOwnProperty.call(value, {names.RecordFieldSlot(field)})"));
        writer.WriteLine($"if ({string.Join(" || ", conditions)}) {{");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("}");
        writer.EndGeneratedDefinition(validatorDefinitionId);
    }

    /// <summary>
    /// Project ESM modules independently emit the runtime support needed by
    /// their local functions. Records may nevertheless cross a module boundary,
    /// so their nominal token, field slots, and provenance set must be shared by
    /// every generated module in one JavaScript realm. This tiny registry shares
    /// only compiler-private nominal metadata; application state remains owned by
    /// the calling host or ordinary Copeland code.
    /// </summary>
    private static void EmitRecordRegistryRuntime(JavaScriptTextWriter writer)
    {
        writer.WriteLine("const __cope_m3_record_registry_key = Symbol.for(\"copeland.ts.record-registry.v1\");");
        writer.WriteLine("let __cope_m3_record_registry = globalThis[__cope_m3_record_registry_key];");
        writer.WriteLine("if (__cope_m3_record_registry === undefined) {");
        writer.Indent();
        writer.WriteLine("__cope_m3_record_registry = new Map();");
        writer.WriteLine("Object.defineProperty(globalThis, __cope_m3_record_registry_key, { value: __cope_m3_record_registry, writable: false, enumerable: false, configurable: false });");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("function __cope_m3_record_registration(id) {");
        writer.Indent();
        writer.WriteLine("let registration = __cope_m3_record_registry.get(id);");
        writer.WriteLine("if (registration === undefined) {");
        writer.Indent();
        writer.WriteLine("registration = { type: Symbol.for(\"copeland.ts.record.\" + id), instances: new WeakSet(), fields: new Map() };");
        writer.WriteLine("__cope_m3_record_registry.set(id, registration);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("return registration;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("function __cope_m3_record_field(registration, id) {");
        writer.Indent();
        writer.WriteLine("let field = registration.fields.get(id);");
        writer.WriteLine("if (field === undefined) {");
        writer.Indent();
        writer.WriteLine("field = Symbol(id);");
        writer.WriteLine("registration.fields.set(id, field);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("return field;");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitValidator(JavaScriptTextWriter writer, EnumInfo enumInfo, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        writer.WriteLine($"function {names.Validator(enumInfo)}(value) {{");
        writer.Indent();
        if (IsProduction(names))
        {
            if (enumInfo.IsNicheOption)
            {
                MirType payloadType = enumInfo.Definition.Cases.Single(candidate => candidate.PayloadFields.Count == 1).PayloadFields[0].Type;
                writer.WriteLine("if (value === null) {");
                writer.Indent();
                writer.WriteLine("return;");
                writer.Unindent();
                writer.WriteLine("}");
                writer.WriteLine($"if (!({PayloadTypeCondition("value", payloadType, catalog, results, names)})) {{");
                writer.Indent();
                writer.WriteLine($"{names.Panic}();");
                writer.Unindent();
                writer.WriteLine("}");
                writer.Unindent();
                writer.WriteLine("}");
                return;
            }
            writer.WriteLine($"if (typeof value !== \"object\" || value === null || value.$type !== {names.TypeToken(enumInfo)} || typeof value.$tag !== \"string\") {{");
            writer.Indent();
            writer.WriteLine($"{names.Panic}();");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("switch (value.$tag) {");
            writer.Indent();
            foreach (MirEnumCase enumCase in enumInfo.Definition.Cases)
            {
                writer.WriteLine($"case {JavaScriptLiteralWriter.WriteString(enumCase.Name)}:");
                writer.Indent();
                EmitProductionPayloadValidation(writer, enumCase, catalog, results, names);
                writer.WriteLine("return;");
                writer.Unindent();
            }
            writer.WriteLine("default:");
            writer.Indent();
            writer.WriteLine($"{names.Panic}();");
            writer.Unindent();
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
            return;
        }

        writer.WriteLine($"if (typeof value !== \"object\" || value === null || Object.getPrototypeOf(value) !== null || !Object.isFrozen(value) || !{names.EnumInstances(enumInfo)}.has(value) || !Object.prototype.hasOwnProperty.call(value, \"$type\") || !Object.prototype.hasOwnProperty.call(value, \"$tag\") || !Object.prototype.hasOwnProperty.call(value, \"$payload\") || value.$type !== {names.TypeToken(enumInfo)} || typeof value.$tag !== \"string\" || !Array.isArray(value.$payload) || !Object.isFrozen(value.$payload)) {{");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("switch (value.$tag) {");
        writer.Indent();

        foreach (MirEnumCase enumCase in enumInfo.Definition.Cases)
        {
            writer.WriteLine($"case {JavaScriptLiteralWriter.WriteString(enumCase.Name)}:");
            writer.Indent();
            EmitPayloadValidation(writer, enumCase, catalog, results, names);
            writer.WriteLine("return;");
            writer.Unindent();
        }

        writer.WriteLine("default:");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitResultValidator(JavaScriptTextWriter writer, ResultInfo result, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        string definitionId = GeneratedNames.ResultValidatorDefinitionId(result);
        writer.BeginGeneratedDefinition(definitionId);
        writer.WriteLine();
        writer.WriteLine($"function {names.Validator(result)}(value) {{");
        writer.Indent();
        writer.WriteLine($"if (typeof value !== \"object\" || value === null || Object.getPrototypeOf(value) !== null || !Object.isFrozen(value) || !Object.prototype.hasOwnProperty.call(value, \"$type\") || !Object.prototype.hasOwnProperty.call(value, \"$tag\") || !Object.prototype.hasOwnProperty.call(value, \"$payload\") || value.$type !== {names.TypeToken(result)} || typeof value.$tag !== \"string\" || !Array.isArray(value.$payload) || !Object.isFrozen(value.$payload) || value.$payload.length !== 1 || !Object.prototype.hasOwnProperty.call(value.$payload, 0)) {{");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("switch (value.$tag) {");
        writer.Indent();
        writer.WriteLine("case \"ok\":");
        writer.Indent();
        writer.WriteLine($"if (!({PayloadTypeCondition("value.$payload[0]", result.Type.SuccessType, catalog, results, names)})) {{ {names.Panic}(); }}");
        writer.WriteLine("return;");
        writer.Unindent();
        writer.WriteLine("case \"err\":");
        writer.Indent();
        writer.WriteLine($"if (!({PayloadTypeCondition("value.$payload[0]", result.Type.ErrorType, catalog, results, names)})) {{ {names.Panic}(); }}");
        writer.WriteLine("return;");
        writer.Unindent();
        writer.WriteLine("default:");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("}");
        writer.EndGeneratedDefinition(definitionId);
    }

    private static void EmitPayloadValidation(JavaScriptTextWriter writer, MirEnumCase enumCase, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        writer.WriteLine($"if (value.$payload.length !== {enumCase.PayloadFields.Count}) {{");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");

        for (int index = 0; index < enumCase.PayloadFields.Count; index += 1)
        {
            MirType type = enumCase.PayloadFields[index].Type;
            writer.WriteLine($"if (!Object.prototype.hasOwnProperty.call(value.$payload, {index}) || !({PayloadTypeCondition($"value.$payload[{index}]", type, catalog, results, names)})) {{");
            writer.Indent();
            writer.WriteLine($"{names.Panic}();");
            writer.Unindent();
            writer.WriteLine("}");
        }
    }

    private static void EmitProductionPayloadValidation(JavaScriptTextWriter writer, MirEnumCase enumCase, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        int expectedOwnProperties = 2 + enumCase.PayloadFields.Count;
        writer.WriteLine($"if (Object.keys(value).length !== {expectedOwnProperties} || Object.getOwnPropertySymbols(value).length !== 0) {{");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");
        for (int index = 0; index < enumCase.PayloadFields.Count; index += 1)
        {
            string property = ProductionEnumPayloadName(index);
            MirType type = enumCase.PayloadFields[index].Type;
            writer.WriteLine($"if (!Object.prototype.hasOwnProperty.call(value, {JavaScriptLiteralWriter.WriteString(property)}) || !({PayloadTypeCondition("value." + property, type, catalog, results, names)})) {{");
            writer.Indent();
            writer.WriteLine($"{names.Panic}();");
            writer.Unindent();
            writer.WriteLine("}");
        }
    }

    private static string RecursiveRecordBrandCondition(string expression, MirRecordDefinition record, GeneratedNames names)
    {
        if (IsProduction(names))
        {
            // Production records carry no runtime brand; a recursive field is checked shallowly so
            // validation stays constant-time per node.
            return $"(typeof {expression} === \"object\" && {expression} !== null && !Array.isArray({expression}))";
        }
        return $"{names.RecordInstances(record)}.has({expression})";
    }

    private static string RecursiveEnumBrandCondition(string expression, EnumInfo enumInfo, GeneratedNames names)
    {
        if (UsesNicheOption(enumInfo, names))
        {
            // The validator of the Option itself checks Some's payload, which is brand-checked when recursive.
            return $"({names.Validator(enumInfo)}({expression}), true)";
        }
        if (IsProduction(names))
        {
            return $"(typeof {expression} === \"object\" && {expression} !== null && {expression}.$type === {names.TypeToken(enumInfo)})";
        }
        return $"{names.EnumInstances(enumInfo)}.has({expression})";
    }

    private static string PayloadTypeCondition(string expression, MirType type, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        return type switch
        {
            MirType { Identifier: "boolean" } => $"typeof {expression} === \"boolean\"",
            MirType { Identifier: "number" or "int" or "float" } => $"typeof {expression} === \"number\"",
            MirType { Identifier: "string" } => $"typeof {expression} === \"string\"",
            MirType { Identifier: "void" } => $"{expression} === null",
            MirCallableType callable => $"__cope_callable_instances.has({expression}) && __cope_callable_signatures.get({expression}) === {JavaScriptLiteralWriter.WriteString(CallableTypeIdentity(callable))}",
            MirResultType result => $"({names.Validator(results.Get(result))}({expression}), true)",
            MirRecordType recursiveRecord when catalog.TryGetRecord(recursiveRecord.RecordTypeId, out MirRecordDefinition recursiveDefinition) && catalog.IsRecursive(recursiveDefinition)
                => RecursiveRecordBrandCondition(expression, recursiveDefinition, names),
            MirRecordType record when catalog.TryGetRecord(record.RecordTypeId, out MirRecordDefinition definition) => $"({names.RecordValidator(definition)}({expression}), true)",
            MirTableType table when catalog.ContainsTable(table.TableId) => $"({names.TableValidator(catalog.GetTable(table.TableId))}({expression}), true)",
            MirTableRowType row when catalog.ContainsRow(row.RowTypeId) => $"({names.TableRowValidator(catalog.GetTableByRowType(row.RowTypeId))}({expression}), true)",
            MirColumnType => $"({names.ColumnValidator}({expression}), true)",
            MirArrayType => $"Array.isArray({expression})",
            MirMutableArrayType => $"Array.isArray({expression})",
            MirMapType => $"{expression} instanceof Map",
            MirSetType => $"{expression} instanceof Set",
            MirType named when named is not MirArrayType and not MirResultType && catalog.TryGetEnum(named.Identifier, out EnumInfo recursiveEnum) && catalog.IsRecursive(recursiveEnum)
                => RecursiveEnumBrandCondition(expression, recursiveEnum, names),
            MirType named when named is not MirArrayType and not MirResultType && catalog.TryGetEnum(named.Identifier, out EnumInfo enumInfo) => $"({names.Validator(enumInfo)}({expression}), true)",
            _ => "false",
        };
    }

    private static void EmitFlowRuntime(JavaScriptTextWriter writer, GeneratedNames names)
    {
        writer.WriteLine($"const {names.FlowToken} = Object.freeze(Object.create(null));");
        writer.WriteLine();
        writer.WriteLine($"function {names.FlowValue}(value) {{");
        writer.Indent();
        writer.WriteLine($"return Object.freeze(Object.assign(Object.create(null), {{ $flow: {names.FlowToken}, $kind: \"value\", $value: value }}));");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine();
        writer.WriteLine($"function {names.FlowToHandler}(handler, error) {{");
        writer.Indent();
        writer.WriteLine($"return Object.freeze(Object.assign(Object.create(null), {{ $flow: {names.FlowToken}, $kind: \"handler\", $handler: handler, $error: error }}));");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine();
        writer.WriteLine($"function {names.FlowToFunction}(error) {{");
        writer.Indent();
        writer.WriteLine($"return Object.freeze(Object.assign(Object.create(null), {{ $flow: {names.FlowToken}, $kind: \"function\", $error: error }}));");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine();
        writer.WriteLine($"function {names.ValidateFlow}(flow) {{");
        writer.Indent();
        writer.WriteLine($"if (typeof flow !== \"object\" || flow === null || Object.getPrototypeOf(flow) !== null || !Object.isFrozen(flow) || flow.$flow !== {names.FlowToken} || typeof flow.$kind !== \"string\") {{");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("switch (flow.$kind) {");
        writer.Indent();
        writer.WriteLine("case \"value\":");
        writer.Indent();
        writer.WriteLine("if (!Object.prototype.hasOwnProperty.call(flow, \"$value\")) { " + names.Panic + "(); }");
        writer.WriteLine("return;");
        writer.Unindent();
        writer.WriteLine("case \"handler\":");
        writer.Indent();
        writer.WriteLine("if (!Number.isInteger(flow.$handler) || !Object.prototype.hasOwnProperty.call(flow, \"$error\")) { " + names.Panic + "(); }");
        writer.WriteLine("return;");
        writer.Unindent();
        writer.WriteLine("case \"function\":");
        writer.Indent();
        writer.WriteLine("if (!Object.prototype.hasOwnProperty.call(flow, \"$error\")) { " + names.Panic + "(); }");
        writer.WriteLine("return;");
        writer.Unindent();
        writer.WriteLine("default:");
        writer.Indent();
        writer.WriteLine($"{names.Panic}();");
        writer.Unindent();
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitInvariantPanic(JavaScriptTextWriter writer, GeneratedNames names)
    {
        writer.WriteLine($"function {names.Panic}() {{");
        writer.Indent();
        writer.WriteLine("throw new Error(\"Copeland JavaScript backend invariant failure.\");");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitBoundaryParameterValidation(
        JavaScriptTextWriter writer,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool isBoundaryFunction,
        bool isComponentTransition = false)
    {
        if ((!IsProduction(names) && !isComponentTransition) || !isBoundaryFunction)
        {
            return;
        }

        foreach (MirParameter parameter in function.Parameters)
        {
            string parameterName = JavaScriptIdentifierEncoder.Encode(parameter.Name);
            string condition = isComponentTransition
                ? ComponentPayloadCondition(parameterName, parameter.Type, catalog, results, names)
                : PayloadTypeCondition(parameterName, parameter.Type, catalog, results, names);
            if (condition == "false")
            {
                continue;
            }

            if (isComponentTransition)
            {
                string message = JavaScriptLiteralWriter.WriteString("Component input '" + parameter.Name + "' must have type '" + parameter.Type.Name + "'.");
                writer.WriteLine($"if (!({condition})) {{ throw new TypeError({message}); }}");
            }
            else
            {
                names.UsesBoundaryPanic = true;
                writer.WriteLine($"if (!({condition})) {{ {names.Panic}(); }}");
            }
        }
    }

    private static string ComponentPayloadCondition(string value, MirType type, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        if (type.Identifier == "int")
        {
            return $"Number.isInteger({value}) && {value} >= -2147483648 && {value} <= 2147483647";
        }
        MirType? element = type switch
        {
            MirArrayType array => array.ElementType,
            MirMutableArrayType array => array.ElementType,
            _ => null,
        };
        if (element is not null)
        {
            string item = names.NextTemporary("component_item");
            string elementCondition = ComponentPayloadCondition(item, element, catalog, results, names);
            string immutableCondition = type is MirArrayType && !IsProduction(names) ? $" && Object.isFrozen({value})" : string.Empty;
            return $"Array.isArray({value}){immutableCondition} && Array.from({value}).every(({item}) => ({elementCondition}))";
        }
        return PayloadTypeCondition(value, type, catalog, results, names);
    }

    private static void EmitFunction(JavaScriptTextWriter writer, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool isBoundaryFunction, bool isComponentTransition, bool nodeArraySnapshot)
    {
        if (function.ComponentState is not null)
        {
            EmitStatefulComponent(writer, function, catalog, results, names, isBoundaryFunction);
            return;
        }
        if (function.IsAsync)
        {
            EmitAsyncFunction(writer, function, catalog, results, names, isBoundaryFunction);
            return;
        }
        JavaScriptScopeId functionScope = names.EnterFunction(function);
        writer.EnterScope(functionScope);
        string parameters = string.Join(", ", function.Parameters.Select(parameter => JavaScriptIdentifierEncoder.Encode(parameter.Name)));
        bool usesTryExcept = FunctionUsesTryExcept(function);
        string? nodeSnapshotMode = null;
        string? snapshotHelper = null;
        if (nodeArraySnapshot && !usesTryExcept)
        {
            nodeSnapshotMode = names.NextTemporary("node_snapshot");
            snapshotHelper = names.RegisterNodeArraySnapshot(function.Name);
            string separator = parameters.Length == 0 ? string.Empty : ", ";
            parameters += $"{separator}{nodeSnapshotMode} = undefined";
        }
        string generatorMarker = function.IsGenerator ? "*" : string.Empty;
        writer.WriteLine($"function{generatorMarker} {JavaScriptIdentifierEncoder.Encode(function.Name)}({parameters}) {{");
        writer.Indent();
        EmitBoundaryParameterValidation(writer, function, catalog, results, names, isBoundaryFunction, isComponentTransition);

        if (IsProduction(names))
        {
            var borrowed = names.FixedArrayBounds.GetCsrBufferParameters(function);
            foreach (MirParameter parameter in function.Parameters.Where(parameter => borrowed.Contains(parameter.Name)))
            {
                UsesCsrBatch.Value = true;
                var storage = new CsrBufferNames(
                    names.NextTemporary("csr_offsets"), names.NextTemporary("csr_indices"),
                    names.NextTemporary("csr_weights"), names.NextTemporary("csr_vectors"),
                    names.NextTemporary("csr_columns"));
                names.CsrBuffers.Add(parameter.Name, storage);
                writer.WriteLine($"const {{ offsets: {storage.Offsets}, indices: {storage.Indices}, weights: {storage.Weights}, vectors: {storage.Vectors}, columns: {storage.Columns} }} = __cope_native_CsrCreate.borrow({JavaScriptIdentifierEncoder.Encode(parameter.Name)});");
            }
        }

        if (usesTryExcept)
        {
            var flow = names.NextTemporary("function_flow");
            writer.WriteLine($"const {flow} = (() => {{");
            writer.Indent();
            foreach (MirStatement statement in function.Body)
            {
                EmitStatement(writer, statement, function, catalog, results, names, flowEnabled: true);
            }
            writer.WriteLine($"return {names.FlowValue}(undefined);");
            writer.Unindent();
            writer.WriteLine("})();");
            writer.WriteLine($"{names.ValidateFlow}({flow});");
            writer.WriteLine($"if ({flow}.$kind === \"value\") {{");
            writer.Indent();
            writer.WriteLine($"return {flow}.$value;");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"if ({flow}.$kind === \"function\") {{");
            writer.Indent();
            if (function.ReturnType is MirResultType functionResult)
            {
                writer.WriteLine($"return {names.MakeValue}({names.TypeToken(results.Get(functionResult))}, \"err\", [{flow}.$error]);");
            }
            else
            {
                writer.WriteLine($"{names.Panic}();");
            }
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"{names.Panic}();");
            writer.Unindent();
            writer.WriteLine("}");
            names.CsrBuffers.Clear();
            names.LeaveFunction();
            writer.EnterScope(names.Document.ProgramScope);
            return;
        }

        int normalStatementCount = function.Body.Count;
        if (snapshotHelper is not null)
        {
            normalStatementCount--;
        }
        for (int index = 0; index < normalStatementCount; index++)
        {
            if (!TryEmitCsrTiledLoop(writer, function, index, names))
            {
                EmitStatement(writer, function.Body[index], function, catalog, results, names, flowEnabled: false);
            }
        }
        if (snapshotHelper is not null)
        {
            var returned = (MirReturnStatement)function.Body[^1];
            var freeze = (MirMutableArrayFreezeExpression)returned.Expression!;
            EmittedExpression receiver = EmitExpression(freeze.Receiver, function, catalog, results, names, flowEnabled: false);
            WritePrelude(writer, receiver.Prelude);
            writer.WriteLine($"return {nodeSnapshotMode} === {snapshotHelper} ? {snapshotHelper}({receiver.Value}) : Object.freeze({receiver.Value}.slice());");
        }

        writer.Unindent();
        writer.WriteLine("}");
        names.CsrBuffers.Clear();
        names.LeaveFunction();
        writer.EnterScope(names.Document.ProgramScope);
    }

    private static void EmitStatefulComponent(JavaScriptTextWriter writer, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool isBoundaryFunction)
    {
        MirComponentStateModel model = function.ComponentState!;
        writer.EnterScope(names.EnterFunction(function));
        string parameters = string.Join(", ", function.Parameters.Select(parameter => JavaScriptIdentifierEncoder.Encode(parameter.Name)));
        writer.WriteLine($"function {JavaScriptIdentifierEncoder.Encode(function.Name)}({parameters}) {{");
        writer.Indent();
        EmitBoundaryParameterValidation(writer, function, catalog, results, names, isBoundaryFunction);
        string host = JavaScriptIdentifierEncoder.Encode(model.HostFunction);
        if (function.ReturnType.Identifier == "VueNode"
            || function.ReturnType.Identifier == "View" && names.PresentationAdapter?.CommitProtocol == MirPresentationCommitProtocol.VueComposition)
        {
            host = "__cope_component_vue_host(" + host + ")";
        }
        writer.WriteLine($"return __cope_component_element({host}, {{ inputs: [{parameters}], __cope_component_definition: {JavaScriptLiteralWriter.WriteString(model.StableIdentity)} }});");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"function {JavaScriptIdentifierEncoder.Encode(model.HostFunction)}(props) {{");
        writer.Indent();
        string inputs = string.Join(", ", function.Parameters.Select((_, index) => $"props.inputs[{index}]"));
        string presentationArguments = string.Join(", ", function.Parameters.Select((_, index) => $"props.inputs[{index}]")
            .Concat(["state"]).Concat(model.Endpoints.Select(endpoint => "endpoints[" + JavaScriptLiteralWriter.WriteString(endpoint.Name) + "]")));
        writer.WriteLine($"return __cope_component_project({JavaScriptLiteralWriter.WriteString(model.StableIdentity)},");
        writer.Indent();
        writer.WriteLine($"() => {JavaScriptIdentifierEncoder.Encode(model.InitializerFunction)}({inputs}),");
        writer.WriteLine($"(state, endpoints) => {JavaScriptIdentifierEncoder.Encode(model.PresentationFunction)}({presentationArguments}),");
        writer.WriteLine("frame => ({");
        writer.Indent();
        foreach (MirComponentEventEndpoint endpoint in model.Endpoints)
        {
            string arguments = string.Join(", ", endpoint.CallableType.Parameters.Select((_, index) => "event" + index));
            string eventName = JavaScriptLiteralWriter.WriteString(endpoint.Name);
            writer.WriteLine($"{eventName}: __cope_callable_host({JavaScriptLiteralWriter.WriteString(CallableTypeIdentity(endpoint.CallableType))}, ({arguments}) => {{");
            writer.Indent();
            writer.WriteLine($"frame.dispatch({eventName}, Object.freeze([{arguments}]));");
            writer.Unindent();
            writer.WriteLine("}),");
        }
        writer.Unindent();
        writer.WriteLine("}), {");
        writer.Indent();
        foreach (MirComponentEventEndpoint endpoint in model.Endpoints)
        {
            writer.WriteLine($"{JavaScriptLiteralWriter.WriteString(endpoint.Name)}: {{ transition: {JavaScriptIdentifierEncoder.Encode(endpoint.TransitionFunction)},");
            writer.Indent();
            writer.WriteLine("prepare: (state, ...payload) => [");
            writer.Indent();
            foreach (MirComponentEffect effect in endpoint.Effects)
            {
                string arguments = string.Join(", ", effect.Arguments.Select(argument =>
                    JavaScriptIdentifierEncoder.Encode(argument.CaptureFunction) + "(state, ...payload)"));
                writer.WriteLine("(() => {");
                writer.Indent();
                writer.WriteLine($"const effectArguments = [{arguments}];");
                writer.WriteLine("return {");
                writer.Indent();
                writer.WriteLine($"identity: {JavaScriptLiteralWriter.WriteString(effect.StableIdentity)},");
                writer.WriteLine($"phase: {JavaScriptLiteralWriter.WriteString(effect.Phase)},");
                writer.WriteLine($"start: () => {JavaScriptIdentifierEncoder.Encode(effect.ExecuteFunction)}(...effectArguments),");
                if (effect.CompletionEvent is not null)
                {
                    string completionInputs = effect.CompletionResultType is null ? "state, ...payload" : "state, ...payload, result";
                    string completionArguments = string.Join(", ", effect.CompletionArguments.Select(argument =>
                        JavaScriptIdentifierEncoder.Encode(argument.CaptureFunction) + "(" + completionInputs + ")"));
                    writer.WriteLine($"complete: result => ({{ event: {JavaScriptLiteralWriter.WriteString(effect.CompletionEvent)}, payload: Object.freeze([{completionArguments}]) }}),");
                }
                writer.Unindent();
                writer.WriteLine("};");
                writer.Unindent();
                writer.WriteLine("})(),");
            }
            writer.Unindent();
            writer.WriteLine("],");
            writer.Unindent();
            writer.WriteLine("},");
        }
        writer.Unindent();
        writer.WriteLine("}, props.ownership);");
        writer.Unindent();
        writer.Unindent();
        writer.WriteLine("}");
        names.LeaveFunction();
        writer.EnterScope(names.Document.ProgramScope);
    }

    private static void EmitRemoteFunction(
        JavaScriptTextWriter writer,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        JavaScriptEmissionOptions options)
    {
        if (!options.RemoteOperationRoutes.TryGetValue(function.Name, out string? route))
        {
            throw new InvalidOperationException($"Remote function '{function.Name}' has no generated bridge route.");
        }

        if (function.Parameters.Count != 1
            || function.Parameters[0].Type is not MirRecordType requestType
            || function.ReturnType is not MirResultType { SuccessType: MirType { Identifier: "string" }, ErrorType: MirRecordType errorType } resultType
            || !catalog.TryGetRecord(requestType.RecordTypeId, out MirRecordDefinition requestRecord)
            || !catalog.TryGetRecord(errorType.RecordTypeId, out MirRecordDefinition errorRecord))
        {
            throw new InvalidOperationException(
                $"Remote function '{function.Name}' does not use the bounded M0 bridge shape.");
        }

        string resultToken = names.TypeToken(results.Get(resultType));
        string requestValidator = names.RecordValidator(requestRecord);
        string errorConstructor = RecordConstructionName(errorRecord, names);
        string makeValue = names.MakeValue;
        string bridgeBaseUrl = options.BridgeBaseUrlBinding;
        string functionName = JavaScriptIdentifierEncoder.Encode(function.Name);
        string parameterName = JavaScriptIdentifierEncoder.Encode(function.Parameters[0].Name);
        string routeLiteral = JavaScriptLiteralWriter.WriteString(route);
        string requestPayload = "{ " + string.Join(
            ", ",
            requestRecord.Fields.Select((field, index) =>
                JavaScriptLiteralWriter.WriteString(field.Name) + ": " + parameterName + ".$f" + index)) + " }";

        writer.WriteLine($"function {functionName}({parameterName}) {{");
        writer.Indent();
        writer.WriteLine("const computation = __cope_async();");
        writer.WriteLine("const resolveError = (kind, message) => computation.resolve(" +
            $"{makeValue}({resultToken}, \"err\", [{errorConstructor}(kind, message)]));");
        writer.WriteLine("try {");
        writer.Indent();
        writer.WriteLine($"{requestValidator}({parameterName});");
        writer.Unindent();
        writer.WriteLine("} catch {");
        writer.Indent();
        writer.WriteLine("resolveError(\"malformed-request\", \"The request does not match the bridge contract.\");");
        writer.WriteLine("return computation;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("globalThis.fetch(" +
            $"{bridgeBaseUrl} + {routeLiteral}, {{ method: \"POST\", headers: {{ \"content-type\": \"application/json\" }}, body: JSON.stringify({requestPayload}) }})");
        writer.Indent();
        writer.WriteLine(".then(async response => {");
        writer.Indent();
        writer.WriteLine("let envelope;");
        writer.WriteLine("try { envelope = await response.json(); } catch { resolveError(\"malformed-response\", \"The bridge response was not valid JSON.\"); return; }");
        writer.WriteLine("if (!response.ok) { resolveError(typeof envelope?.error?.kind === \"string\" ? envelope.error.kind : \"http-failure\", \"The bridge host rejected the request.\"); return; }");
        writer.WriteLine("if (envelope?.schemaVersion !== 1) { resolveError(\"bridge-version-mismatch\", \"The bridge contract version is incompatible.\"); return; }");
        writer.WriteLine("if (envelope?.schemaVersion !== 1 || envelope?.ok !== true || typeof envelope.value !== \"string\") { resolveError(\"malformed-response\", \"The bridge response did not match the contract.\"); return; }");
        writer.WriteLine($"computation.resolve({makeValue}({resultToken}, \"ok\", [envelope.value]));");
        writer.Unindent();
        writer.WriteLine("})");
        writer.WriteLine(".catch(() => resolveError(\"host-unavailable\", \"The bridge host is unavailable.\"));");
        writer.WriteLine("return computation;");
        writer.Unindent();
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitAsyncFunction(JavaScriptTextWriter writer, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool isBoundaryFunction)
    {
        if (!TryGetAsyncStates(function.SuspensionAutomaton?.ExecutionPlan, out List<AsyncState> states, out int entryState))
        {
            throw new InvalidOperationException($"Async function '{function.Name}' requires structured suspension lowering before JavaScript control-flow emission.");
        }

        string parameters = string.Join(", ", function.Parameters.Select(parameter => JavaScriptIdentifierEncoder.Encode(parameter.Name)));
        names.AsyncFrameVariables = function.Parameters
            .Select(parameter => (parameter.Name, Slot: "parameter_" + parameter.Name))
            .Concat(function.Locals.Select(local => (local.Name, Slot: "local_" + local.Name)))
            .ToDictionary(item => item.Name, item => item.Slot, StringComparer.Ordinal);
        writer.WriteLine($"function {JavaScriptIdentifierEncoder.Encode(function.Name)}({parameters}) {{");
        writer.Indent();
        EmitBoundaryParameterValidation(writer, function, catalog, results, names, isBoundaryFunction);
        writer.WriteLine($"const frame = {{ __cope_state: {entryState} }};");
        foreach (MirParameter parameter in function.Parameters)
        {
            string name = JavaScriptIdentifierEncoder.Encode(parameter.Name);
            string parameterSlot = AsyncFrameSlotReference(new MirFrameSlotId("parameter_" + parameter.Name));
            writer.WriteLine($"{parameterSlot} = {name};");
        }
        writer.WriteLine("const computation = __cope_async();");
        writer.WriteLine("function step() {");
        writer.Indent();
        writer.WriteLine("if (computation.completed) return;");
        writer.WriteLine("while (true) {");
        writer.Indent();
        writer.WriteLine("switch (frame.__cope_state) {");
        writer.Indent();
        foreach (AsyncState state in states.OrderBy(state => state.Id))
        {
            writer.WriteLine($"case {state.Id}: {{");
            writer.Indent();
            if (state.Kind == AsyncStateKind.Branch)
            {
                writer.WriteLine($"frame.__cope_state = {EmitAsyncExpression(state.Condition!, catalog, results, names)} ? {state.ThenState} : {state.ElseState};");
                writer.WriteLine("continue;");
                writer.Unindent();
                writer.WriteLine("}");
                continue;
            }
            if (state.Kind == AsyncStateKind.Jump)
            {
                writer.WriteLine($"frame.__cope_state = {state.NextState};");
                writer.WriteLine("continue;");
                writer.Unindent();
                writer.WriteLine("}");
                continue;
            }
            if (state.Kind == AsyncStateKind.Await)
            {
                string pending = AsyncFrameSlotReference(state.AwaitedComputationSlot!.Value);
                string resumed = AsyncFrameSlotReference(state.ValueSlot!.Value);
                writer.WriteLine($"{pending} = {EmitAsyncExpression(state.Expression!, catalog, results, names)};");
                writer.WriteLine($"frame.__cope_state = {state.NextState};");
                writer.WriteLine($"if (!{pending}.subscribe(() => {{ {resumed} = {pending}.value; step(); }}, () => computation.cancel(), () => computation.fail(), () => computation.panic())) return;");
                writer.WriteLine($"if ({pending}.cancelled) {{ computation.cancel(); return; }}");
                writer.WriteLine($"if ({pending}.transportFailed) {{ computation.fail(); return; }}");
                writer.WriteLine($"if ({pending}.panicked) {{ computation.panic(); return; }}");
                writer.WriteLine($"{resumed} = {pending}.value;");
                writer.WriteLine("continue;");
                writer.Unindent();
                writer.WriteLine("}");
                continue;
            }
            if (state.Kind == AsyncStateKind.Evaluate)
            {
                writer.WriteLine($"{AsyncFrameSlotReference(state.ValueSlot!.Value)} = {EmitAsyncExpression(state.Expression!, catalog, results, names)};");
                writer.WriteLine($"frame.__cope_state = {state.NextState};");
                writer.WriteLine("continue;");
                writer.Unindent();
                writer.WriteLine("}");
                continue;
            }
            if (state.Kind == AsyncStateKind.Propagate)
            {
                string result = "__cope_propagate_" + state.Id;
                writer.WriteLine($"const {result} = {EmitAsyncExpression(state.Expression!, catalog, results, names)};");
                if (state.PropagationTarget is MirPropagationTarget.LexicalExcept)
                {
                    if (state.HandlerState < 0 || state.HandlerErrorSlot is null)
                    {
                        throw new InvalidOperationException($"Async function '{function.Name}' has a lexical Result propagation target without a validated handler state.");
                    }

                    writer.WriteLine($"if ({result}.$tag !== \"ok\") {{ {AsyncFrameSlotReference(state.HandlerErrorSlot.Value)} = {result}.$payload[0]; frame.__cope_state = {state.HandlerState}; continue; }}");
                    writer.WriteLine($"{AsyncFrameSlotReference(state.ValueSlot!.Value)} = {result}.$payload[0];");
                    writer.WriteLine($"frame.__cope_state = {state.NextState};");
                    writer.WriteLine("continue;");
                    writer.Unindent();
                    writer.WriteLine("}");
                    continue;
                }

                if (state.PropagationTarget is not MirPropagationTarget.FunctionReturn
                    || function.ReturnType is not MirResultType propagatedFunctionResult)
                {
                    throw new InvalidOperationException($"Async function '{function.Name}' has an unsupported Result propagation target.");
                }

                string errorResult = $"{names.MakeValue}({names.TypeToken(results.Get(propagatedFunctionResult))}, \"err\", [{result}.$payload[0]])";
                writer.WriteLine($"if ({result}.$tag !== \"ok\") {{ computation.resolve({errorResult}); return; }}");
                writer.WriteLine($"{AsyncFrameSlotReference(state.ValueSlot!.Value)} = {result}.$payload[0];");
                writer.WriteLine($"frame.__cope_state = {state.NextState};");
                writer.WriteLine("continue;");
                writer.Unindent();
                writer.WriteLine("}");
                continue;
            }
            MirStatement statement = state.Statement!;
            if (statement is MirVariableDeclarationStatement plainDeclaration)
            {
                string localSlot = AsyncFrameSlotReference(new MirFrameSlotId("local_" + plainDeclaration.Local.Name));
                writer.WriteLine($"{localSlot} = {EmitAsyncExpression(plainDeclaration.Initializer, catalog, results, names)};");
                writer.WriteLine($"frame.__cope_state = {state.NextState};");
                writer.WriteLine("continue;");
            }
            else if (statement is MirReturnStatement { Expression: not null } returned)
            {
                writer.WriteLine($"computation.resolve({EmitAsyncExpression(returned.Expression, catalog, results, names)});");
                writer.WriteLine("return;");
            }
            else if (statement is MirReturnStatement)
            {
                writer.WriteLine("computation.resolve(undefined);");
                writer.WriteLine("return;");
            }
            else if (statement is MirExpressionStatement expression)
            {
                writer.WriteLine($"{EmitAsyncExpression(expression.Expression, catalog, results, names)};");
                writer.WriteLine($"frame.__cope_state = {state.NextState};");
                writer.WriteLine("continue;");
            }
            writer.Unindent();
            writer.WriteLine("}");
        }
        writer.WriteLine("default: return;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("}");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("step();");
        writer.WriteLine("return computation;");
        writer.Unindent();
        writer.WriteLine("}");
        names.AsyncFrameVariables = null;
    }

    private static bool TryGetAsyncStates(MirAsyncExecutionPlan? plan, out List<AsyncState> states, out int entryState)
    {
        states = [];
        entryState = -1;
        if (plan is null)
        {
            return false;
        }

        var numbers = plan.States.Select((state, index) => (state.Id, index)).ToDictionary(pair => pair.Id, pair => pair.index);
        if (!numbers.TryGetValue(plan.EntryStateId, out entryState))
        {
            return false;
        }

        foreach (MirAsyncExecutionState state in plan.States)
        {
            int id = numbers[state.Id];
            switch (state)
            {
                case MirAsyncStatementExecutionState statement when numbers.TryGetValue(statement.NextStateId, out int next):
                    states.Add(new AsyncState(id, AsyncStateKind.Statement, statement.Statement, next));
                    break;
                case MirAsyncReturnExecutionState returned:
                    states.Add(new AsyncState(id, AsyncStateKind.Return, returned.Statement, -1));
                    break;
                case MirAsyncBranchExecutionState branch
                    when numbers.TryGetValue(branch.ThenStateId, out int thenState)
                    && numbers.TryGetValue(branch.ElseStateId, out int elseState):
                    states.Add(new AsyncState(id, AsyncStateKind.Branch, null, -1, thenState, elseState, condition: branch.Condition));
                    break;
                case MirAsyncJumpExecutionState jump when numbers.TryGetValue(jump.TargetStateId, out int target):
                    states.Add(new AsyncState(id, AsyncStateKind.Jump, null, target));
                    break;
                case MirAsyncAwaitExecutionState awaitState when numbers.TryGetValue(awaitState.NextStateId, out int awaitNext):
                    states.Add(new AsyncState(id, AsyncStateKind.Await, null, awaitNext, awaitedComputationSlot: awaitState.AwaitedComputationSlot, valueSlot: awaitState.ResumedValueSlot, expression: awaitState.AwaitedComputation));
                    break;
                case MirAsyncEvaluateExpressionState evaluation when numbers.TryGetValue(evaluation.NextStateId, out int evaluationNext):
                    states.Add(new AsyncState(id, AsyncStateKind.Evaluate, null, evaluationNext, valueSlot: evaluation.TargetSlot, expression: evaluation.Expression));
                    break;
                case MirAsyncPropagateExecutionState propagation
                    when numbers.TryGetValue(propagation.NextStateId, out int propagationNext)
                    && (propagation.HandlerStateId is null || numbers.TryGetValue(propagation.HandlerStateId.Value, out _)):
                    int handlerState = propagation.HandlerStateId is { } handlerStateId
                        ? numbers[handlerStateId]
                        : -1;
                    states.Add(new AsyncState(id, AsyncStateKind.Propagate, null, propagationNext, valueSlot: propagation.SuccessValueSlot, expression: propagation.ResultExpression, propagationTarget: propagation.Target, handlerState: handlerState, handlerErrorSlot: propagation.HandlerErrorSlot));
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    private static string AsyncFrameSlotReference(MirFrameSlotId slot)
        => "frame.__" + JavaScriptIdentifierEncoder.Encode(slot.Value);

    private static string AsyncFrameVariableReference(string name, GeneratedNames names)
        => names.AsyncMatchBindings.TryGetValue(name, out string? matchBinding)
            ? matchBinding
            : names.AsyncFrameVariables is { } variables && variables.TryGetValue(name, out string? slot)
            ? AsyncFrameSlotReference(new MirFrameSlotId(slot))
            : "frame." + JavaScriptIdentifierEncoder.Encode(name);

    private static string EmitAsyncMutableArrayFreeze(
        MirMutableArrayFreezeExpression freeze, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        string receiver = EmitAsyncExpression(freeze.Receiver, catalog, results, names);
        return freeze.Receiver.Type is MirMutableArrayType { IsGrowable: true }
            ? FrozenArray(names, $"({receiver}).slice()")
            : $"{receiver}.slice()";
    }

    private static string EmitAsyncMutableArrayOperation(MirExpression receiver, MirExpression index, MirExpression? value,
        EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        string arrayExpression = EmitAsyncExpression(receiver, catalog, results, names);
        string indexExpression = EmitAsyncExpression(index, catalog, results, names);
        string boundsCheck = "if (index < 0 || index >= array.length) throw new RangeError(\"Copeland array index is out of bounds.\");";
        if (value is null)
        {
            return $"((array, index) => {{ {boundsCheck} return array[index]; }})({arrayExpression}, {indexExpression})";
        }
        string valueExpression = EmitAsyncExpression(value, catalog, results, names);
        return $"((array, index, value) => {{ {boundsCheck} array[index] = value; return value; }})({arrayExpression}, {indexExpression}, {valueExpression})";
    }

    private static string EmitAsyncExpression(MirExpression expression, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        return expression switch
        {
            MirLiteralExpression { Value: bool boolean } => boolean ? "true" : "false",
            MirLiteralExpression { Value: string text } => JavaScriptLiteralWriter.WriteString(text),
            MirLiteralExpression { Value: not null } literal => JavaScriptLiteralWriter.WriteNumber(literal.Value),
            MirUnitExpression => "null",
            MirVariableExpression variable => AsyncFrameVariableReference(variable.Name, names),
            MirArrayExpression { Counts: null } array => "[" + string.Join(", ",
                array.Elements.Select(element => EmitAsyncExpression(element, catalog, results, names))) + "]",
            MirAsyncFrameSlotExpression slot => AsyncFrameSlotReference(slot.SlotId),
            MirArrayLengthExpression length => $"({EmitAsyncExpression(length.Receiver, catalog, results, names)}).length",
            MirMutableArrayConstructionExpression construction => $"Array({EmitAsyncExpression(construction.Length, catalog, results, names)}).fill({DefaultJavaScriptValue(construction.MutableArrayType.ElementType)})",
            MirMutableArrayLengthExpression length => $"({EmitAsyncExpression(length.Receiver, catalog, results, names)}).length",
            MirMutableArrayElementAccessExpression access => EmitAsyncMutableArrayOperation(access.Receiver, access.Index, null, catalog, results, names),
            MirMutableArrayElementAssignmentExpression assignment => EmitAsyncMutableArrayOperation(assignment.Receiver, assignment.Index, assignment.Value, catalog, results, names),
            MirMutableArrayIterableExpression iterable => MutableCollectionIteration(iterable, EmitAsyncExpression(iterable.Receiver, catalog, results, names)),
            MirMutableArrayFreezeExpression freeze => EmitAsyncMutableArrayFreeze(freeze, catalog, results, names),
            MirAssignmentExpression assignment => AsyncAssignmentText(assignment, AsyncFrameVariableReference(assignment.Name, names), EmitAsyncExpression(assignment.Expression, catalog, results, names)),
            MirBinaryExpression binary => BinaryText(binary, EmitAsyncExpression(binary.Left, catalog, results, names), EmitAsyncExpression(binary.Right, catalog, results, names)),
            MirUnaryExpression unary => UnaryText(unary, EmitAsyncExpression(unary.Operand, catalog, results, names)),
            MirCallExpression call => EmitNativeOrDirectCall(call, call.Arguments.Select(argument => EmitAsyncExpression(argument, catalog, results, names)).ToArray(), names),
            MirInvokeExpression invoke => EmitAsyncInvoke(invoke, catalog, results, names),
            MirRecordConstructionExpression construction => EmitAsyncRecordConstruction(construction, catalog, results, names),
            MirRecordFieldAccessExpression access => EmitAsyncRecordFieldAccess(access, catalog, results, names),
            MirEnumValueExpression value => EmitAsyncEnumValue(value, catalog, results, names),
            MirTsonTransportExpression transport => EmitAsyncTsonTransport(transport, catalog, results, names),
            MirNpmCallExpression npm => EmitNpmCall(npm, catalog, results, names),
            MirResultMatchExpression match => EmitAsyncResultMatch(match, catalog, results, names),
            MirNpmDirectCallExpression npm => EmitNpmDirectCallValue(npm, catalog, results, names),
            MirOkExpression ok => $"{names.MakeValue}({names.TypeToken(results.Get((MirResultType)ok.Type))}, \"ok\", [{EmitAsyncExpression(ok.Payload, catalog, results, names)}])",
            MirErrExpression err => $"{names.MakeValue}({names.TypeToken(results.Get((MirResultType)err.Type))}, \"err\", [{EmitAsyncExpression(err.Payload, catalog, results, names)}])",
            _ => throw new InvalidOperationException($"Async expression '{expression.GetType().Name}' has not been lowered into an explicit state expression."),
        };
    }

    private static string EmitAsyncResultMatch(MirResultMatchExpression match, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        string parameter = names.NextTemporary("async_result");
        string scrutinee = EmitAsyncExpression(match.Scrutinee, catalog, results, names);
        string success = EmitAsyncMatchArm(match.OkBinding.Name, parameter, match.OkExpression, catalog, results, names);
        string error = EmitAsyncMatchArm(match.ErrBinding.Name, parameter, match.ErrExpression, catalog, results, names);
        var type = (MirResultType)match.Scrutinee.Type;
        return $"({parameter} => ({names.Validator(results.Get(type))}({parameter}), "
            + $"""{parameter}.$tag === "ok" ? ({success}) : ({error})))({scrutinee})""";
    }

    private static string EmitAsyncMatchArm(
        string name, string parameter, MirExpression expression, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        string? previous = names.AsyncMatchBindings.GetValueOrDefault(name);
        names.AsyncMatchBindings[name] = parameter + ".$payload[0]";
        try
        {
            return EmitAsyncExpression(expression, catalog, results, names);
        }
        finally
        {
            if (previous is null) names.AsyncMatchBindings.Remove(name);
            else names.AsyncMatchBindings[name] = previous;
        }
    }

    private static string EmitAsyncInvoke(MirInvokeExpression invoke, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        string signature = invoke.Callee.Type is MirCallableType callable
            ? CallableTypeIdentity(callable)
            : "invalid";
        string callee = EmitAsyncExpression(invoke.Callee, catalog, results, names);
        string arguments = string.Join(", ", invoke.Arguments.Select(argument => EmitAsyncExpression(argument, catalog, results, names)));
        return $"__cope_callable_invoke({callee}, {JavaScriptLiteralWriter.WriteString(signature)}, [{arguments}])";
    }

    private static string EmitAsyncEnumValue(MirEnumValueExpression value, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        string arguments = string.Join(", ", value.Arguments.Select(argument => EmitAsyncExpression(argument, catalog, results, names)));
        return $"{GetEnumFactoryName(value.EnumName, value.CaseName)}({arguments})";
    }

    private static string EmitAsyncRecordConstruction(MirRecordConstructionExpression construction, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        MirRecordDefinition record = catalog.GetRecord(construction.RecordTypeId);
        IReadOnlyDictionary<MirRecordFieldId, MirExpression> valuesByField = construction.Initializers
            .ToDictionary(initializer => initializer.FieldId, initializer => initializer.Value);
        string arguments = string.Join(", ", record.Fields.Select(field => EmitAsyncExpression(valuesByField[field.Id], catalog, results, names)));
        return $"{RecordConstructionName(record, names)}({arguments})";
    }

    private static string EmitAsyncRecordFieldAccess(MirRecordFieldAccessExpression access, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        MirRecordDefinition record = catalog.GetRecord(access.RecordTypeId);
        MirRecordFieldDefinition field = record.Fields.Single(candidate => candidate.Id == access.FieldId);
        string receiver = EmitAsyncExpression(access.Receiver, catalog, results, names);
        return IsProduction(names)
            ? $"{receiver}.{ProductionRecordFieldName(record, field)}"
            : $"{receiver}[{names.RecordFieldSlot(field)}]";
    }

    private static string EmitAsyncTsonTransport(MirTsonTransportExpression transport, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        names.NugetCalls?.Add(transport);
        MirResultType result = (MirResultType)transport.AsyncType.EventualType;
        string resultToken = names.TypeToken(results.Get(result));
        string requestPlan = JavaScriptLiteralWriter.WriteString(transport.RequestPlanId.Value);
        string responsePlan = JavaScriptLiteralWriter.WriteString(transport.ResponsePlanId.Value);
        string errorPlan = JavaScriptLiteralWriter.WriteString(transport.RemoteErrorPlanId.Value);
        return $"__cope_tson_transport.start({EmitAsyncExpression(transport.Operation, catalog, results, names)}, {names.TsonRuntime}[{requestPlan}]({EmitAsyncExpression(transport.Request, catalog, results, names)}).$payload[0], (kind, payload) => kind === \"ok\" ? {names.MakeValue}({resultToken}, \"ok\", [{names.TsonRuntime}[{responsePlan}].decode(payload)]) : {names.MakeValue}({resultToken}, \"err\", [{names.TsonRuntime}[{errorPlan}].decode(payload)]))";
    }

    private static string EmitNpmCall(MirNpmCallExpression npm, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
        => EmitNpmCall(npm, npm.Arguments.Select(argument => EmitAsyncExpression(argument, catalog, results, names)).ToArray(),
            catalog, results, names);

    private static string EmitNpmCall(MirNpmCallExpression npm, IReadOnlyList<string> arguments, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        MirResultType result = (MirResultType)npm.AsyncType.EventualType;
        string token = names.TypeToken(results.Get(result));
        string load = JavaScriptIdentifierEncoder.Encode(npm.LocalBinding);
        string export = JavaScriptLiteralWriter.WriteString(npm.ExportName);
        string inputs = string.Join(", ", npm.Arguments.Select((argument, index) =>
            ProjectNpmValue(argument.Type, arguments[index], catalog, names, ingress: false, depth: 0)));
        string success = ProjectNpmValue(result.SuccessType, "value", catalog, names, ingress: true, depth: 0);
        string error = ProjectNpmValue(result.ErrorType, "value", catalog, names, ingress: true, depth: 0);
        return $"__cope_npm_call({load}, {export}, () => [{inputs}], "
            + $"value => {names.MakeValue}({token}, \"ok\", [{success}]), "
            + $"value => {names.MakeValue}({token}, \"err\", [{error}]))";
    }

    private static string ProjectNpmValue(MirType type, string value, EnumCatalog catalog, GeneratedNames names, bool ingress, int depth)
    {
        string parameter = "__npm_value" + depth;
        if (type is MirArrayType array)
        {
            string element = ProjectNpmValue(array.ElementType, parameter, catalog, names, ingress, depth + 1);
            return $"__cope_npm_array({value}, {parameter} => {element})";
        }
        if (type is MirRecordType recordType)
        {
            MirRecordDefinition record = catalog.GetRecord(recordType.RecordTypeId);
            var fields = new List<string>();
            var keys = new List<string>();
            foreach (MirRecordFieldDefinition field in record.Fields)
            {
                string key = JavaScriptLiteralWriter.WriteString(field.Name);
                keys.Add(key);
                string member = ingress
                    ? $"{parameter}[{key}]"
                    : IsProduction(names)
                        ? $"{parameter}.{ProductionRecordFieldName(record, field)}"
                        : $"{parameter}[{names.RecordFieldSlot(field)}]";
                string projected = ProjectNpmValue(field.Type, member, catalog, names, ingress, depth + 1);
                fields.Add(ingress ? projected : $"[{key}]: {projected}");
            }
            string values = string.Join(", ", fields);
            if (ingress)
            {
                return $"__cope_npm_record({value}, [{string.Join(", ", keys)}], {parameter} => {RecordConstructionName(record, names)}({values}))";
            }
            return $"(({parameter}) => ({{ {values} }}))({value})";
        }
        string kind = JavaScriptLiteralWriter.WriteString(type.Identifier);
        return $"__cope_npm_scalar({value}, {kind})";
    }

    private static void EmitFallibleNpmRuntime(JavaScriptTextWriter writer)
    {
        writer.WriteLine("""
            function __cope_npm_scalar(value, kind) {
              if (typeof value !== kind || (kind === "string" && /[\uD800-\uDFFF]/u.test(value))) {
                throw new TypeError("npm scalar does not match its Copeland contract.");
              }
              return value;
            }
            function __cope_npm_array(value, project) {
              if (!Array.isArray(value)) throw new TypeError("npm result must be an array.");
              return Array.from(value, project);
            }
            function __cope_npm_record(value, keys, project) {
              if (value === null || typeof value !== "object" || Array.isArray(value)
                    || keys.some(key => !Object.hasOwn(value, key))) {
                throw new TypeError("npm record does not match its Copeland contract.");
              }
              return project(value);
            }
            function __cope_npm_call(load, name, argumentsForCall, ok, err) {
              const pending = __cope_async_pending();
              async function run() {
                try {
                  const args = argumentsForCall();
                  const module = await load();
                  const invoke = module[name];
                  if (typeof invoke !== "function") throw new TypeError("Missing npm function " + name);
                  let value;
                  try {
                    value = await invoke(...args);
                  } catch (error) {
                    pending.resolve(err(error));
                    return;
                  }
                  pending.resolve(ok(value));
                } catch {
                  pending.fail();
                }
              }
              void run();
              return pending;
            }
            """);
    }

    private static string EmitNpmDirectCallValue(MirNpmDirectCallExpression npm, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
        => $"{JavaScriptIdentifierEncoder.Encode(npm.LocalBinding)}({string.Join(", ", npm.Arguments.Select(argument => EmitAsyncExpression(argument, catalog, results, names)))})";

    private static void EmitStatement(JavaScriptTextWriter writer, MirStatement statement, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        switch (statement)
        {
            case MirVariableDeclarationStatement declaration:
                EmittedExpression initializer = EmitExpression(declaration.Initializer, function, catalog, results, names, flowEnabled);
                WritePrelude(writer, initializer.Prelude);
                string declarationKeyword = declaration.Local.IsReadOnly ? "const" : "let";
                writer.WriteLine($"{declarationKeyword} {JavaScriptIdentifierEncoder.Encode(declaration.Local.Name)} = {initializer.Value};");
                break;
            case MirReturnStatement { Expression: null } when function.ReturnType is MirResultType result && result.SuccessType is MirType { Identifier: "void" }:
                writer.WriteLine(flowEnabled
                    ? $"return {names.FlowValue}({names.MakeValue}({names.TypeToken(results.Get(result))}, \"ok\", [null]));"
                    : $"return {names.MakeValue}({names.TypeToken(results.Get(result))}, \"ok\", [null]);");
                break;
            case MirReturnStatement returnStatement when returnStatement.Expression is null:
                writer.WriteLine(flowEnabled ? $"return {names.FlowValue}(undefined);" : "return;");
                break;
            case MirReturnStatement { Expression: MirMatchExpression returnedMatch } when !flowEnabled:
                EmitReturnedEnumMatch(writer, returnedMatch, function, catalog, results, names, flowEnabled);
                break;
            case MirReturnStatement returnStatement:
                EmittedExpression returned = EmitExpression(returnStatement.Expression!, function, catalog, results, names, flowEnabled);
                WritePrelude(writer, returned.Prelude);
                writer.WriteLine(flowEnabled ? $"return {names.FlowValue}({returned.Value});" : $"return {returned.Value};");
                break;
            case MirExpressionStatement expressionStatement:
                EmittedExpression expression = EmitDiscardedExpression(expressionStatement.Expression, function, catalog, results, names, flowEnabled);
                WritePrelude(writer, expression.Prelude);
                writer.WriteLine($"{expression.Value};");
                break;
            case MirIfStatement conditional:
                EmitIfStatement(writer, conditional, function, catalog, results, names, flowEnabled);
                break;
            case MirWhileStatement loop:
                EmitWhileStatement(writer, loop, function, catalog, results, names, flowEnabled);
                break;
            case MirForStatement loop:
                EmitForStatement(writer, loop, function, catalog, results, names, flowEnabled);
                break;
            case MirForOfStatement loop:
                if (loop.Iterable is MirTableRowsExpression or MirTableWhereExpression)
                {
                    EmitTableForOf(writer, loop, function, catalog, results, names, flowEnabled);
                }
                else
                {
                    EmittedExpression iterable = EmitExpression(loop.Iterable, function, catalog, results, names, flowEnabled);
                    WritePrelude(writer, iterable.Prelude);
                    string loopDeclarationKeyword = loop.Local.IsReadOnly ? "const" : "let";
                    writer.WriteLine($"for ({loopDeclarationKeyword} {JavaScriptIdentifierEncoder.Encode(loop.Local.Name)} of {iterable.Value}) {{");
                    writer.Indent();
                    EmitLoopBody(writer, loop.BodyStatements, null, function, catalog, results, names, flowEnabled);
                    writer.Unindent();
                    writer.WriteLine("}");
                }
                break;
            case MirBreakStatement:
                writer.WriteLine("break;");
                break;
            case MirContinueStatement:
                Stack<EmittedExpression?>? continueIncrements = ContinueIncrements.Value;
                if (continueIncrements is not null
                    && continueIncrements.TryPeek(out EmittedExpression? increment)
                    && increment is not null)
                {
                    // The loop tail also declares the increment's temporaries.
                    writer.WriteLine("{");
                    writer.Indent();
                    WritePrelude(writer, increment.Prelude);
                    writer.WriteLine($"{increment.Value};");
                    writer.Unindent();
                    writer.WriteLine("}");
                }
                writer.WriteLine("continue;");
                break;
            case MirYieldStatement { Expression: null }:
                writer.WriteLine("return;");
                break;
            case MirYieldStatement yield:
                EmittedExpression yielded = EmitExpression(yield.Expression!, function, catalog, results, names, flowEnabled);
                WritePrelude(writer, yielded.Prelude);
                writer.WriteLine(yield.IsDelegating ? $"yield* {yielded.Value};" : $"yield {yielded.Value};");
                break;
            default:
                throw new InvalidOperationException($"Validated JavaScript emission received unsupported statement {statement.GetType().Name}.");
        }
    }

    // 'return match value { ... }' returns from each arm, so no result temporary is needed.
    // A nested match in an arm's result position is returned the same way.
    private static void EmitReturnedEnumMatch(JavaScriptTextWriter writer, MirMatchExpression match, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EnumInfo enumInfo = catalog.GetEnum(match.Scrutinee.Type.Identifier);
        EmittedExpression scrutinee = EmitExpression(match.Scrutinee, function, catalog, results, names, flowEnabled);
        WritePrelude(writer, scrutinee.Prelude);
        string scrutineeTemporary = names.NextMatchScrutinee();
        writer.WriteLine($"const {scrutineeTemporary} = {scrutinee.Value};");
        if (!IsProduction(names))
        {
            writer.WriteLine($"{names.Validator(enumInfo)}({scrutineeTemporary});");
        }
        writer.WriteLine($"switch ({EnumDiscriminant(enumInfo, scrutineeTemporary, names)}) {{");
        writer.Indent();
        foreach (MirMatchArm arm in match.Arms)
        {
            writer.WriteLine($"case {EnumCaseLabel(enumInfo, arm.CaseName, names)}: {{");
            writer.Indent();
            for (int index = 0; index < arm.PayloadBindings.Count; index += 1)
            {
                string payload = EnumPayloadAccess(enumInfo, scrutineeTemporary, index, names);
                writer.WriteLine($"const {JavaScriptIdentifierEncoder.Encode(arm.PayloadBindings[index].Name)} = {payload};");
            }
            if (arm.Expression is MirMatchExpression nested)
            {
                EmitReturnedEnumMatch(writer, nested, function, catalog, results, names, flowEnabled);
            }
            else
            {
                EmittedExpression armValue = EmitExpression(arm.Expression, function, catalog, results, names, flowEnabled);
                WritePrelude(writer, armValue.Prelude);
                writer.WriteLine($"return {armValue.Value};");
            }
            writer.Unindent();
            writer.WriteLine("}");
        }
        writer.WriteLine("default:");
        writer.Indent();
        writer.WriteLine($"return {names.Panic}();");
        writer.Unindent();
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitIfStatement(JavaScriptTextWriter writer, MirIfStatement conditional, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        if (IsProduction(names) && conditional.Condition is MirLiteralExpression { Value: bool selected })
        {
            IReadOnlyList<MirStatement>? statements = selected ? conditional.ThenStatements : conditional.ElseStatements;
            if (statements is not { Count: > 0 })
            {
                return;
            }

            writer.WriteLine("{");
            writer.Indent();
            foreach (MirStatement nested in statements)
            {
                EmitStatement(writer, nested, function, catalog, results, names, flowEnabled);
            }
            writer.Unindent();
            writer.WriteLine("}");
            return;
        }

        EmittedExpression condition = EmitExpression(conditional.Condition, function, catalog, results, names, flowEnabled);
        WritePrelude(writer, condition.Prelude);
        writer.WriteLine($"if ({condition.Value}) {{");
        writer.Indent();
        foreach (MirStatement nested in conditional.ThenStatements)
        {
            EmitStatement(writer, nested, function, catalog, results, names, flowEnabled);
        }
        writer.Unindent();
        writer.WriteLine("}");
        if (conditional.ElseStatements is null)
        {
            return;
        }
        writer.WriteLine("else {");
        writer.Indent();
        foreach (MirStatement nested in conditional.ElseStatements)
        {
            EmitStatement(writer, nested, function, catalog, results, names, flowEnabled);
        }
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitWhileStatement(JavaScriptTextWriter writer, MirWhileStatement loop, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression condition = EmitExpression(loop.Condition, function, catalog, results, names, flowEnabled);
        if (condition.Prelude.Count == 0)
        {
            writer.WriteLine($"while ({condition.Value}) {{");
        }
        else
        {
            writer.WriteLine("while (true) {");
        }
        writer.Indent();
        if (condition.Prelude.Count > 0)
        {
            WritePrelude(writer, condition.Prelude);
            writer.WriteLine($"if (!({condition.Value})) {{");
            writer.Indent();
            writer.WriteLine("break;");
            writer.Unindent();
            writer.WriteLine("}");
        }
        EmitLoopBody(writer, loop.BodyStatements, null, function, catalog, results, names, flowEnabled);
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitForStatement(JavaScriptTextWriter writer, MirForStatement loop, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        writer.WriteLine("{");
        writer.Indent();
        if (loop.Initializer is not null)
        {
            EmitStatement(writer, loop.Initializer, function, catalog, results, names, flowEnabled);
        }
        if (IsProduction(names)
            && names.FixedArrayBounds.GetLoopVersion(function, loop) is { } version
            && EmitLoopGuards(version, function, catalog, results, names, flowEnabled) is { } guards)
        {
            // Two versions: when the guards hold at entry, the listed accesses cannot leave their arrays,
            // so the first copy omits their checks. Otherwise the original checked loop runs.
            writer.WriteLine($"if ({guards}) {{");
            writer.Indent();
            var added = version.Accesses.Where(access => names.GuardedAccesses.Add(access)).ToList();
            try
            {
                EmitForLoop(writer, loop, function, catalog, results, names, flowEnabled);
            }
            finally
            {
                names.GuardedAccesses.ExceptWith(added);
            }
            writer.Unindent();
            writer.WriteLine("} else {");
            writer.Indent();
            EmitForLoop(writer, loop, function, catalog, results, names, flowEnabled);
            writer.Unindent();
            writer.WriteLine("}");
        }
        else
        {
            EmitForLoop(writer, loop, function, catalog, results, names, flowEnabled);
        }
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static string? EmitLoopGuards(MirLoopVersion version, MirFunction function, EnumCatalog catalog, ResultCatalog results,
        GeneratedNames names, bool flowEnabled)
    {
        var conditions = new List<string>();
        foreach (MirLoopGuard guard in version.Guards)
        {
            string? Operand(MirExpression expression)
            {
                EmittedExpression emitted = EmitExpression(expression, function, catalog, results, names, flowEnabled);
                return emitted.Prelude.Count == 0 ? emitted.Value : null;
            }
            string? array = Operand(guard.Array);
            switch (guard)
            {
                // Numbers add in binary64, so start + offset and end + offset never wrap.
                case MirLoopRangeGuard { Offset: 0 } range when array is not null
                    && Operand(range.Start) is { } start && Operand(range.End) is { } end:
                    conditions.Add($"{start} >= 0 && {end} <= ({array}).length");
                    break;
                case MirLoopRangeGuard range when array is not null
                    && Operand(range.Start) is { } start && Operand(range.End) is { } end:
                    conditions.Add($"{start} + {range.Offset} >= 0 && {end} + {range.Offset} <= ({array}).length");
                    break;
                // Numbers multiply in binary64, so the product never wraps. Rounding cannot bring a product
                // of at least 2^31 below 2^31, so it still compares above any array length.
                case MirLoopProductGuard product when array is not null
                    && Operand(product.Rows) is { } rows && Operand(product.Columns) is { } columns:
                    conditions.Add($"{rows} * {columns} <= ({array}).length");
                    break;
                default:
                    return null;
            }
        }
        return conditions.Count == 0 ? null : string.Join(" && ", conditions.Select(condition => $"({condition})"));
    }

    private static void EmitForLoop(JavaScriptTextWriter writer, MirForStatement loop, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression? condition = loop.Condition is null ? null : EmitExpression(loop.Condition, function, catalog, results, names, flowEnabled);
        EmittedExpression? increment = loop.Increment is null ? null : EmitDiscardedExpression(loop.Increment, function, catalog, results, names, flowEnabled);
        bool requiresStaging = (condition?.Prelude.Count ?? 0) > 0 || (increment?.Prelude.Count ?? 0) > 0;
        if (!requiresStaging)
        {
            writer.WriteLine($"for (; {condition?.Value ?? string.Empty}; {increment?.Value ?? string.Empty}) {{");
            writer.Indent();
            EmitLoopBody(writer, loop.BodyStatements, null, function, catalog, results, names, flowEnabled);
            writer.Unindent();
            writer.WriteLine("}");
        }
        else
        {
            writer.WriteLine("while (true) {");
            writer.Indent();
            if (condition is not null)
            {
                WritePrelude(writer, condition.Prelude);
                writer.WriteLine($"if (!({condition.Value})) {{");
                writer.Indent();
                writer.WriteLine("break;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            EmitLoopBody(writer, loop.BodyStatements, increment, function, catalog, results, names, flowEnabled);
            if (increment is not null)
            {
                WritePrelude(writer, increment.Prelude);
                writer.WriteLine($"{increment.Value};");
            }
            writer.Unindent();
            writer.WriteLine("}");
        }
    }

    private static void EmitLoopBody(
        JavaScriptTextWriter writer,
        IReadOnlyList<MirStatement> statements,
        EmittedExpression? continueIncrement,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        Stack<EmittedExpression?> stack = ContinueIncrements.Value ??= new Stack<EmittedExpression?>();
        stack.Push(continueIncrement);
        try
        {
            foreach (MirStatement nested in statements)
            {
                EmitStatement(writer, nested, function, catalog, results, names, flowEnabled);
            }
        }
        finally
        {
            stack.Pop();
        }
    }

    private static EmittedExpression EmitDiscardedExpression(MirExpression expression, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        return expression is MirMutableArrayElementAssignmentExpression assignment
            ? EmitMutableArrayElementAssignment(assignment, function, catalog, results, names, flowEnabled, discardResult: true)
            : EmitExpression(expression, function, catalog, results, names, flowEnabled);
    }

    private static EmittedExpression EmitExpression(MirExpression expression, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        return expression switch
        {
            MirLiteralExpression { Value: bool boolean } => EmittedExpression.ValueOnly(boolean ? "true" : "false"),
            MirLiteralExpression { Value: string text } => EmittedExpression.ValueOnly(JavaScriptLiteralWriter.WriteString(text)),
            MirLiteralExpression { Value: not null } literal => EmittedExpression.ValueOnly(JavaScriptLiteralWriter.WriteNumber(literal.Value)),
            MirUnitExpression => EmittedExpression.ValueOnly("null"),
            MirTextDocumentExpression document => EmitTextDocument(document, function, catalog, results, names, flowEnabled),
            MirVariableExpression variable => EmittedExpression.ValueOnly(JavaScriptIdentifierEncoder.Encode(variable.Name)),
            MirAssignmentExpression assignment => EmitAssignment(assignment, function, catalog, results, names, flowEnabled),
            MirUnaryExpression unary => EmitUnary(unary, function, catalog, results, names, flowEnabled),
            MirBinaryExpression binary => EmitBinary(binary, function, catalog, results, names, flowEnabled),
            MirNumericConversionExpression conversion => EmitNumericConversion(conversion, function, catalog, results, names, flowEnabled),
            MirCallExpression call => EmitCall(call, function, catalog, results, names, flowEnabled),
            MirFunctionReferenceExpression reference => EmittedExpression.ValueOnly($"__cope_callable_ref({JavaScriptLiteralWriter.WriteString(CallableTypeIdentity(reference.CallableType))}, {JavaScriptIdentifierEncoder.Encode(reference.FunctionName)})"),
            MirCallableConstructionExpression construction => EmitCallableConstruction(construction, function, catalog, results, names, flowEnabled),
            MirInvokeExpression invoke => EmitInvoke(invoke, function, catalog, results, names, flowEnabled),
            MirArrayExpression array => EmitArrayExpression(array, function, catalog, results, names, flowEnabled),
            MirArrayLengthExpression length => EmitArrayLength(length, function, catalog, results, names, flowEnabled),
            MirArrayElementAccessExpression access => EmitArrayElementAccess(access, function, catalog, results, names, flowEnabled),
            MirArrayIterableExpression iterable => EmitExpression(iterable.Receiver, function, catalog, results, names, flowEnabled),
            MirMutableArrayConstructionExpression construction => EmitMutableArrayConstruction(construction, function, catalog, results, names, flowEnabled),
            MirMutableArrayLengthExpression length => EmitMutableArrayLength(length, function, catalog, results, names, flowEnabled),
            MirMutableArrayElementAccessExpression access => EmitMutableArrayElementAccess(access, function, catalog, results, names, flowEnabled),
            MirMutableArrayElementAssignmentExpression assignment => EmitMutableArrayElementAssignment(assignment, function, catalog, results, names, flowEnabled),
            MirMutableArrayIterableExpression iterable => EmitMutableArrayIterable(iterable, function, catalog, results, names, flowEnabled),
            MirMutableArrayFreezeExpression freeze => EmitMutableArrayFreeze(freeze, function, catalog, results, names, flowEnabled),
            MirBatchExpression batch => EmitBatchExpression(batch, function, catalog, results, names, flowEnabled),
            MirRecordConstructionExpression construction => EmitRecordConstruction(construction, function, catalog, results, names, flowEnabled),
            MirRecordFieldAccessExpression access => EmitRecordFieldAccess(access, function, catalog, results, names, flowEnabled),
            MirTableReferenceExpression reference => EmittedExpression.ValueOnly(names.TableSingleton(catalog.GetTable(reference.TableId))),
            MirTableChangesExpression changes => EmitTableChanges(changes, function, catalog, results, names, flowEnabled),
            MirTableWithRowExpression update => EmitTableWithRow(update, function, catalog, results, names, flowEnabled),
            MirTableRecalculationExpression recalculation => EmitTableRecalculation(recalculation, function, catalog, results, names, flowEnabled),
            MirTableSummaryExpression summary => EmitTableSummary(summary, function, catalog, results, names, flowEnabled),
            MirTableWithExpression withExpression => EmitTableWith(withExpression, function, catalog, results, names, flowEnabled),
            MirTableColumnAccessExpression access => EmitTableColumnAccess(access, function, catalog, results, names, flowEnabled),
            MirTableRowAccessExpression access => EmitTableRowAccess(access, function, catalog, results, names, flowEnabled),
            MirColumnElementAccessExpression access => EmitColumnElementAccess(access, function, catalog, results, names, flowEnabled),
            MirTableRowFieldAccessExpression access => EmitTableRowFieldAccess(access, function, catalog, results, names, flowEnabled),
            MirTableRowsExpression rows => EmitExpression(rows.Table, function, catalog, results, names, flowEnabled),
            MirTableWhereExpression where => EmitExpression(where.Source, function, catalog, results, names, flowEnabled),
            MirTableSelectExpression select => EmitTableSelect(select, function, catalog, results, names, flowEnabled),
            MirTableAggregateExpression aggregate => EmitTableAggregate(aggregate, function, catalog, results, names, flowEnabled),
            MirRecordWithExpression withExpression => EmitRecordWith(withExpression, function, catalog, results, names, flowEnabled),
            MirEnumValueExpression value => EmitEnumValueExpression(value, function, catalog, results, names, flowEnabled),
            MirMatchExpression match => EmitEnumMatchExpression(match, function, catalog, results, names, flowEnabled),
            MirResultMatchExpression match => EmitResultMatchExpression(match, function, catalog, results, names, flowEnabled),
            MirIfExpression conditional => EmitIfExpression(conditional, function, catalog, results, names, flowEnabled),
            MirOkExpression ok => EmitResultConstruction(ok.Payload, (MirResultType)ok.Type, "ok", function, catalog, results, names, flowEnabled),
            MirErrExpression err => EmitResultConstruction(err.Payload, (MirResultType)err.Type, "err", function, catalog, results, names, flowEnabled),
            MirPropagateExpression propagation => EmitPropagation(propagation, function, catalog, results, names, flowEnabled),
            MirUnwrapExpression unwrap => EmitUnwrap(unwrap, function, catalog, results, names, flowEnabled),
            MirTryExpression tryExpression => EmitTryExcept(tryExpression, function, catalog, results, names, flowEnabled),
            MirTsonEncodeExpression encode => EmitTsonEncode(encode, function, catalog, results, names, flowEnabled),
            MirTsonTransportExpression transport => EmitTsonTransport(transport, function, catalog, results, names, flowEnabled),
            MirNpmCallExpression npm => CombineOrdered(
                npm.Arguments.Select(argument => EmitExpression(argument, function, catalog, results, names, flowEnabled)).ToArray(),
                names,
                values => EmitNpmCall(npm, values, catalog, results, names)),
            MirNpmDirectCallExpression npm => EmitNpmDirectCall(npm, function, catalog, results, names, flowEnabled),
            MirNpmComponentExpression component => EmitNpmComponent(component, function, catalog, results, names, flowEnabled),
            MirReactElementExpression element => EmitReactElement(element, function, catalog, results, names, flowEnabled),
            MirReactRootRenderExpression render => EmitReactRootRender(render, function, catalog, results, names, flowEnabled),
            MirReactRootUnmountExpression unmount => EmitReactRootUnmount(unmount, function, catalog, results, names, flowEnabled),
            MirJavaScriptHostCallExpression host => EmitJavaScriptHostCall(host, function, catalog, results, names, flowEnabled),
            _ => throw new InvalidOperationException($"Validated JavaScript emission received unsupported expression {expression.GetType().Name}.")
        };
    }

    private static EmittedExpression EmitTableSelect(
        MirTableSelectExpression select,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        (MirExpression table, IReadOnlyList<MirExpression> predicates) = UnwrapTableSelection(select.Source);
        EmittedExpression input = EmitExpression(table, function, catalog, results, names, flowEnabled);
        MirTableDefinition tableDefinition = catalog.GetTable(select.TableId);
        string inputName = names.NextTemporary("table_input");
        string outputName = names.NextTemporary("table_output");
        string indexName = names.NextTemporary("table_index");
        string rowName = names.NextTemporary("table_row");
        var lines = new List<string>
        {
            $"const {inputName} = {input.Value};",
            $"const {outputName} = [];",
            $"for (let {indexName} = 0; {indexName} < {SnapshotCount(inputName)}; {indexName} += 1) {{",
            $"const {rowName} = {names.TableCreateRow(tableDefinition)}({inputName}, {indexName});",
        };
        foreach (MirExpression predicate in predicates)
        {
            EmittedExpression callable = EmitExpression(predicate, function, catalog, results, names, flowEnabled);
            lines.AddRange(callable.Prelude.Select(line => line.Text));
            string identity = CallableTypeIdentity((MirCallableType)predicate.Type);
            lines.Add($"if (!__cope_callable_invoke({callable.Value}, {JavaScriptLiteralWriter.WriteString(identity)}, [{rowName}])) continue;");
        }
        EmittedExpression projector = EmitExpression(select.Projector, function, catalog, results, names, flowEnabled);
        lines.AddRange(projector.Prelude.Select(line => line.Text));
        string projectorIdentity = CallableTypeIdentity((MirCallableType)select.Projector.Type);
        lines.Add($"{outputName}.push(__cope_callable_invoke({projector.Value}, {JavaScriptLiteralWriter.WriteString(projectorIdentity)}, [{rowName}]));");
        lines.Add("}");
        lines.Add($"return {outputName};");
        return new EmittedExpression(input.Prelude, "(() => { " + string.Join(" ", lines) + " })()");
    }

    private static void EmitTableForOf(
        JavaScriptTextWriter writer,
        MirForOfStatement loop,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        (MirExpression table, IReadOnlyList<MirExpression> predicates) = UnwrapTableSelection(loop.Iterable);
        EmittedExpression input = EmitExpression(table, function, catalog, results, names, flowEnabled);
        WritePrelude(writer, input.Prelude);
        MirTableId tableId = loop.Iterable switch
        {
            MirTableRowsExpression rows => rows.TableId,
            MirTableWhereExpression where => where.TableId,
            _ => throw new InvalidOperationException("Table row iteration requires a table row view."),
        };
        MirTableDefinition tableDefinition = catalog.GetTable(tableId);
        string inputName = names.NextTemporary("table_input");
        string indexName = names.NextTemporary("table_index");
        string rowName = JavaScriptIdentifierEncoder.Encode(loop.Local.Name);
        writer.WriteLine($"const {inputName} = {input.Value};");
        writer.WriteLine($"for (let {indexName} = 0; {indexName} < {SnapshotCount(inputName)}; {indexName} += 1) {{");
        writer.Indent();
        writer.WriteLine($"const {rowName} = {names.TableCreateRow(tableDefinition)}({inputName}, {indexName});");
        foreach (MirExpression predicate in predicates)
        {
            var invoke = new MirInvokeExpression(predicate, [new MirVariableExpression(rowName, loop.Local.Type)], new MirNamedType("boolean"));
            EmittedExpression condition = EmitExpression(invoke, function, catalog, results, names, flowEnabled);
            WritePrelude(writer, condition.Prelude);
            writer.WriteLine($"if (!{condition.Value}) continue;");
        }
        EmitLoopBody(writer, loop.BodyStatements, null, function, catalog, results, names, flowEnabled);
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static EmittedExpression EmitTableAggregate(
        MirTableAggregateExpression aggregate,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        EmittedExpression receiver = EmitExpression(aggregate.Receiver, function, catalog, results, names, flowEnabled);
        MirTableDefinition table = catalog.GetTable(aggregate.TableId);
        MirTableColumnDefinition column = catalog.GetTableColumn(aggregate.ColumnId);
        string inputName = names.NextTemporary("column_input");
        string resultName = names.NextTemporary("column_result");
        string indexName = names.NextTemporary("column_index");
        string read = $"{inputName}[{names.ColumnReadSlot}]({indexName}).$payload[0]";
        if (aggregate.Kind == MirTableAggregateKind.Count)
        {
            return new EmittedExpression(receiver.Prelude, SnapshotCount(receiver.Value));
        }

        string initial = aggregate.Kind switch
        {
            MirTableAggregateKind.Sum or MirTableAggregateKind.Average => "0",
            _ => $"{inputName}[{names.ColumnReadSlot}](0).$payload[0]",
        };
        int start = aggregate.Kind is MirTableAggregateKind.Min or MirTableAggregateKind.Max ? 1 : 0;
        var lines = new List<string>
        {
            $"const {inputName} = {receiver.Value};",
            $"let {resultName} = {initial};",
            $"for (let {indexName} = {start}; {indexName} < {SnapshotCount(inputName)}; {indexName} += 1) {{",
        };
        if (aggregate.Kind is MirTableAggregateKind.Min or MirTableAggregateKind.Max or MirTableAggregateKind.Average)
        {
            lines.Insert(1, $"if ({SnapshotCount(inputName)} === 0) throw new Error(\"Aggregate requires a nonempty column; guard with count().\");");
        }
        switch (aggregate.Kind)
        {
            case MirTableAggregateKind.Sum:
            case MirTableAggregateKind.Average:
                lines.Add($"{resultName} += {read};");
                break;
            case MirTableAggregateKind.Min:
                lines.Add($"if ({read} < {resultName}) {resultName} = {read};");
                break;
            case MirTableAggregateKind.Max:
                lines.Add($"if ({read} > {resultName}) {resultName} = {read};");
                break;
        }
        lines.Add("}");
        lines.Add(aggregate.Kind == MirTableAggregateKind.Average
            ? $"return {resultName} / {SnapshotCount(inputName)};"
            : $"return {resultName};");
        return new EmittedExpression(receiver.Prelude, "(() => { " + string.Join(" ", lines) + " })()");
    }

    private static (MirExpression Table, IReadOnlyList<MirExpression> Predicates) UnwrapTableSelection(MirExpression source)
    {
        return source switch
        {
            MirTableRowsExpression rows => (rows.Table, []),
            MirTableWhereExpression where => (where.Source, where.Predicates),
            _ => throw new InvalidOperationException($"Unsupported table selection source {source.GetType().Name}."),
        };
    }

    private static EmittedExpression EmitReactElement(
        MirReactElementExpression element,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        var prelude = new List<EmittedLine>();
        EmittedExpression elementType = EmitExpression(element.ElementType, function, catalog, results, names, flowEnabled);
        prelude.AddRange(elementType.Prelude);
        var properties = new List<string>();
        foreach (MirReactProperty property in element.Properties.OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            EmittedExpression value = EmitExpression(property.Value, function, catalog, results, names, flowEnabled);
            prelude.AddRange(value.Prelude);
            string emittedValue = property.Value.Type is MirCallableType callable
                ? EmitReactCallbackAdapter(value.Value, callable)
                : value.Value;
            string projectedName = property.Name;
            if (element.Type.Identifier == "View" && element.IsIntrinsic && names.PresentationAdapter is { } adapter)
            {
                if (property.Name == "class") projectedName = adapter.ClassProperty;
                if (property.Name == "for") projectedName = adapter.LabelForProperty;
            }
            string propertyName = JavaScriptIdentifierEncoder.IsValidGeneratedIdentifier(projectedName)
                ? projectedName
                : JavaScriptLiteralWriter.WriteString(projectedName);
            properties.Add(propertyName + ": " + emittedValue);
        }

        var children = new List<string>();
        foreach (MirExpression child in element.Children)
        {
            EmittedExpression value = EmitExpression(child, function, catalog, results, names, flowEnabled);
            prelude.AddRange(value.Prelude);
            children.Add(value.Value);
        }

        string props = properties.Count == 0 ? "null" : "{ " + string.Join(", ", properties) + " }";
        string componentValue = element.IsIntrinsic ? elementType.Value : EmitReactComponentValue(element.ElementType, elementType.Value);
        if (element.Type.Identifier == "VueNode"
            || element.Type.Identifier == "View" && names.PresentationAdapter?.Children != MirPresentationChildren.Variadic)
        {
            string childArray = "[" + string.Join(", ", children) + "].flat()";
            string childValue = childArray;
            if (!element.IsIntrinsic && children.Count == 0
                && (element.Type.Identifier == "VueNode" || names.PresentationAdapter?.Children == MirPresentationChildren.DefaultSlot))
            {
                childValue = "null";
            }
            else if (!element.IsIntrinsic && (element.Type.Identifier == "VueNode"
                || names.PresentationAdapter?.Children == MirPresentationChildren.DefaultSlot))
            {
                string slotChildren = names.NextTemporary("vueSlotChildren");
                prelude.Add(new EmittedLine("const " + slotChildren + " = " + childArray + ";", 0));
                childValue = "{ default: Object.assign(() => " + slotChildren
                    + ", { __cope_component_slot_children: " + slotChildren + " }) }";
            }
            string vueArguments = componentValue + ", " + props + ", " + childValue;
            return RenderElement(vueArguments);
        }
        string args = string.Join(", ", new[] { componentValue, props }.Concat(children));
        return RenderElement(args);

        EmittedExpression RenderElement(string arguments)
        {
            string node = JavaScriptIdentifierEncoder.Encode(element.CreateElementBinding) + "(" + arguments + ")";
            if (element.Type.Identifier == "View")
            {
                bool fixedArguments = element.Children.Count != 1 || element.Children[0].Type is not MirArrayType;
                node = "__cope_view_mark(" + node + ", " + (fixedArguments ? "true" : "false") + ")";
            }
            return new EmittedExpression(prelude, node);
        }
    }

    private static string EmitReactComponentValue(MirExpression elementType, string value)
        => elementType is MirNpmComponentExpression { MemberName: not null } component
            ? value + "." + JavaScriptIdentifierEncoder.Encode(component.MemberName!)
            : value;

    private static string EmitReactCallbackAdapter(string carrier, MirCallableType callable)
    {
        string signature = JavaScriptLiteralWriter.WriteString(CallableTypeIdentity(callable));
        if (callable.Parameters.Count == 0)
        {
            return "() => __cope_callable_invoke(" + carrier + ", " + signature + ", [])";
        }

        (string Value, string Validation)[] arguments = callable.Parameters.Select((parameter, index) =>
            EmitReactCallbackArgument(parameter.Type, index)).ToArray();
        return "(...args) => { " + string.Join(" ", arguments.Select(argument => argument.Validation))
            + " return __cope_callable_invoke(" + carrier + ", " + signature + ", ["
            + string.Join(", ", arguments.Select(argument => argument.Value)) + "]); }";
    }

    private static (string Value, string Validation) EmitReactCallbackArgument(MirType type, int index)
    {
        string value = "args[" + index + "]";
        string validation = type.Identifier switch
        {
            "boolean" => "if (typeof " + value + " !== \"boolean\") throw new TypeError(\"COPE-PANIC-CALLABLE: expected boolean callback argument\");",
            "string" => "if (typeof " + value + " !== \"string\") throw new TypeError(\"COPE-PANIC-CALLABLE: expected string callback argument\");",
            "int" => "if (!Number.isInteger(" + value + ") || " + value + " < -2147483648 || " + value + " > 2147483647) throw new TypeError(\"COPE-PANIC-CALLABLE: expected int callback argument\");",
            "number" or "float" => "if (typeof " + value + " !== \"number\") throw new TypeError(\"COPE-PANIC-CALLABLE: expected numeric callback argument\");",
            _ => string.Empty,
        };
        return (value, validation);
    }

    private static EmittedExpression EmitNpmComponent(
        MirNpmComponentExpression component,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        string local = JavaScriptIdentifierEncoder.Encode(component.LocalBinding);
        return new EmittedExpression([], component.MemberName is null ? local : local);
    }

    private static EmittedExpression EmitReactRootRender(
        MirReactRootRenderExpression render,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        EmittedExpression root = EmitExpression(render.Root, function, catalog, results, names, flowEnabled);
        EmittedExpression node = EmitExpression(render.Node, function, catalog, results, names, flowEnabled);
        return new EmittedExpression(root.Prelude.Concat(node.Prelude).ToArray(), root.Value + ".render(" + node.Value + ")");
    }

    private static EmittedExpression EmitReactRootUnmount(
        MirReactRootUnmountExpression unmount,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        EmittedExpression root = EmitExpression(unmount.Root, function, catalog, results, names, flowEnabled);
        return new EmittedExpression(root.Prelude, root.Value + ".unmount()");
    }

    private static EmittedExpression EmitNpmDirectCall(
        MirNpmDirectCallExpression npm,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        var prelude = new List<EmittedLine>();
        var arguments = new List<string>();
        foreach (MirExpression argument in npm.Arguments)
        {
            EmittedExpression emitted = EmitExpression(argument, function, catalog, results, names, flowEnabled);
            prelude.AddRange(emitted.Prelude);
            arguments.Add(emitted.Value);
        }

        string localBinding = JavaScriptIdentifierEncoder.Encode(npm.LocalBinding);
        return new EmittedExpression(prelude, $"{localBinding}({string.Join(", ", arguments)})");
    }

    private static EmittedExpression EmitJavaScriptHostCall(
        MirJavaScriptHostCallExpression host,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        EmittedExpression[] arguments = host.Arguments
            .Select(argument => EmitExpression(argument, function, catalog, results, names, flowEnabled))
            .ToArray();
        return CombineOrdered(arguments, names, values =>
        {
            string[] hostArguments = host.Arguments.Select((argument, index) => argument.Type is MirCallableType callable
                ? EmitJavaScriptHostCallbackAdapter(values[index], callable)
                : values[index]).ToArray();
            string invocation = $"{JavaScriptIdentifierEncoder.Encode(host.LocalBinding)}({string.Join(", ", hostArguments)})";
            if (host.ModuleSpecifier == "@copeland/browser-v1" && host.ExportName == "presentViewport")
            {
                invocation = $"__cope_component_viewport({string.Join(", ", hostArguments)})";
            }
            else if (host.ModuleSpecifier == "@copeland/browser-v1" && host.ExportName == "ownChild")
            {
                invocation = $"__cope_component_child({string.Join(", ", hostArguments)})";
            }
            return host.Type is MirCallableType callable
                ? $"__cope_callable_host({JavaScriptLiteralWriter.WriteString(CallableTypeIdentity(callable))}, {invocation})"
                : invocation;
        });
    }

    private static string EmitJavaScriptHostCallbackAdapter(string carrier, MirCallableType callback)
    {
        string signature = JavaScriptLiteralWriter.WriteString(CallableTypeIdentity(callback));
        string[] arguments = callback.Parameters.Select((parameter, index) => parameter.Type is MirCallableType callable
            ? $"__cope_callable_host_retained({JavaScriptLiteralWriter.WriteString(CallableTypeIdentity(callable))}, args[{index}])"
            : $"args[{index}]").ToArray();
        return $"(...args) => __cope_callable_invoke({carrier}, {signature}, [{string.Join(", ", arguments)}])";
    }

    private static EmittedExpression EmitArrayLength(
        MirArrayLengthExpression length,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        EmittedExpression receiver = EmitExpression(length.Receiver, function, catalog, results, names, flowEnabled);
        return new EmittedExpression(receiver.Prelude, $"{receiver.Value}.length");
    }

    private static EmittedExpression EmitArrayElementAccess(
        MirArrayElementAccessExpression access,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        if (MirNativeOperations.IsArrayRangeIndex(access.Index))
        {
            return EmitProvenArrayOperation(access.Receiver, access.Index, null, function, catalog, results, names, flowEnabled);
        }
        if (IsProduction(names)
            && access.Receiver is MirArrayExpression { Counts: null } array
            && access.Index is MirLiteralExpression { Value: int position }
            && (uint)position < (uint)array.Elements.Count)
        {
            if (array.Elements.All(element => element is MirLiteralExpression))
            {
                return EmitExpression(array.Elements[position], function, catalog, results, names, flowEnabled);
            }

            EmittedExpression literal = EmitExpression(array, function, catalog, results, names, flowEnabled);
            return new EmittedExpression(literal.Prelude, $"({literal.Value})[{position}]");
        }

        if (IsProvenInBounds(names, function, access))
        {
            return EmitProvenArrayOperation(access.Receiver, access.Index, null, function, catalog, results, names, flowEnabled);
        }
        EmittedExpression receiver = EmitExpression(access.Receiver, function, catalog, results, names, flowEnabled);
        EmittedExpression index = EmitExpression(access.Index, function, catalog, results, names, flowEnabled);
        if (IsProduction(names))
        {
            if (UsesPresenceCheckedRead(access.Type))
            {
                return EmitPresenceCheckedRead(receiver, index, names);
            }
            if (names.FixedArrayBounds.GetVerdict(function, access, ArrayBoundsRequirement.BelowLength).TryGetEvidence(out _))
            {
                string helper = names.CheckedLowerIndexHelper();
                return CombineOrdered([receiver, index], names, operands => $"({operands[0]})[{helper}({operands[1]})]");
            }
            if (InlineLoopArrayChecks(names))
            {
                return EmitStagedCheckedArrayOperation(receiver, index, names);
            }
            return EmitOutlinedArrayRead(receiver, index, names);
        }
        var prelude = new List<EmittedLine>(receiver.Prelude);
        prelude.AddRange(index.Prelude);
        string receiverTemporary = names.NextTemporary("array_receiver");
        string indexTemporary = names.NextTemporary("array_index");
        string value = $"(() => {{ const {receiverTemporary} = {receiver.Value}; const {indexTemporary} = {index.Value}; if ({indexTemporary} < 0 || {indexTemporary} >= {receiverTemporary}.length) throw new RangeError(\"Copeland array index is out of bounds.\"); return {receiverTemporary}[{indexTemporary}]; }})()";
        return new EmittedExpression(prelude, value);
    }

    private static EmittedExpression EmitNumericConversion(
        MirNumericConversionExpression conversion,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        if (IsProduction(names) && MirIntegerArithmetic.LowerExactTruncation(conversion) is { } integer)
        {
            return EmitExpression(integer, function, catalog, results, names, flowEnabled);
        }
        EmittedExpression operand = EmitExpression(conversion.Operand, function, catalog, results, names, flowEnabled);
        if (conversion.Kind == MirNumericConversionKind.StringFrom)
        {
            string value = conversion.Operand.Type.Identifier == "boolean"
                ? $"({operand.Value} ? \"true\" : \"false\")"
                : $"String({operand.Value})";
            return new EmittedExpression(operand.Prelude, value);
        }
        if (conversion.Kind == MirNumericConversionKind.IntToFloat)
        {
            return operand;
        }

        var prelude = new List<EmittedLine>(operand.Prelude);
        string input = operand.Value;
        if (conversion.Kind == MirNumericConversionKind.IntRound)
        {
            // The sign test and selected rounding operation must share one operand evaluation.
            input = names.NextTemporary("round_operand");
            prelude.Add(new EmittedLine($"const {input} = {operand.Value};", 0));
        }
        string rounded = conversion.Kind switch
        {
            MirNumericConversionKind.IntFloor => $"Math.floor({input})",
            MirNumericConversionKind.IntCeil => $"Math.ceil({input})",
            MirNumericConversionKind.IntTruncate => $"Math.trunc({input})",
            MirNumericConversionKind.IntRound => $"({input} < 0 ? Math.ceil({input} - 0.5) : Math.floor({input} + 0.5))",
            _ => throw new InvalidOperationException($"Unsupported numeric conversion {conversion.Kind}."),
        };

        // Math's rounding operations already return integers, NaN, or infinities.
        // Test the inclusive range so NaN and both infinities trap as well.
        string result = names.NextTemporary("converted_int");
        prelude.Add(new EmittedLine($"const {result} = {rounded};", 0));
        prelude.Add(new EmittedLine(
            $"if (!({result} >= -2147483648 && {result} <= 2147483647)) throw new RangeError(\"Copeland int conversion overflow\");", 0));
        return new EmittedExpression(prelude, result);
    }

    private static EmittedExpression EmitUnary(
        MirUnaryExpression unary,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        EmittedExpression operand = EmitExpression(unary.Operand, function, catalog, results, names, flowEnabled);
        string value = $"({unary.Operator}{operand.Value})";
        if (unary.Type.Identifier == "int" && unary.Operator == "-") value = $"({value} | 0)";
        return new EmittedExpression(operand.Prelude, value);
    }

    private static EmittedExpression EmitTsonEncode(
        MirTsonEncodeExpression encode,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        EmittedExpression operand = EmitExpression(encode.Operand, function, catalog, results, names, flowEnabled);
        string property = JavaScriptLiteralWriter.WriteString(encode.PlanId.Value);
        return new EmittedExpression(operand.Prelude, $"{names.TsonRuntime}[{property}]({operand.Value})");
    }

    private static EmittedExpression EmitTsonTransport(
        MirTsonTransportExpression transport,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        names.NugetCalls?.Add(transport);
        EmittedExpression operation = EmitExpression(transport.Operation, function, catalog, results, names, flowEnabled);
        EmittedExpression request = EmitExpression(transport.Request, function, catalog, results, names, flowEnabled);
        var prelude = new List<EmittedLine>(operation.Prelude.Count + request.Prelude.Count);
        prelude.AddRange(operation.Prelude);
        prelude.AddRange(request.Prelude);
        MirResultType result = (MirResultType)transport.AsyncType.EventualType;
        string resultToken = names.TypeToken(results.Get(result));
        string requestPlan = JavaScriptLiteralWriter.WriteString(transport.RequestPlanId.Value);
        string responsePlan = JavaScriptLiteralWriter.WriteString(transport.ResponsePlanId.Value);
        string errorPlan = JavaScriptLiteralWriter.WriteString(transport.RemoteErrorPlanId.Value);
        string value = $"__cope_tson_transport.start({operation.Value}, {names.TsonRuntime}[{requestPlan}]({request.Value}).$payload[0], (kind, payload) => kind === \"ok\" ? {names.MakeValue}({resultToken}, \"ok\", [{names.TsonRuntime}[{responsePlan}].decode(payload)]) : {names.MakeValue}({resultToken}, \"err\", [{names.TsonRuntime}[{errorPlan}].decode(payload)]))";
        return new EmittedExpression(prelude, value);
    }

    private static void EmitTsonEncodingRuntime(
        JavaScriptTextWriter writer,
        IReadOnlyList<MirTsonEncodingPlan> plans,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool emitTransportDecoders)
    {
        var tsonNames = TsonGeneratedNames.Create(plans, names);
        writer.WriteLine($"const {names.TsonRuntime} = (() => {{");
        writer.Indent();
        bool needsArrayWriter = plans.Any(plan => CollectTsonArrayPlans(plan).Count > 0);
        EmitJavaScriptTsonWriter(writer, needsArrayWriter, tsonNames);
        writer.WriteLine();
        writer.WriteLine($"function {tsonNames.BooleanWriter}(writer, value, indentation) {{ return writer.static(value ? \"true\" : \"false\"); }}");
        writer.WriteLine($"function {tsonNames.NumberWriter}(writer, value, indentation) {{ return writer.number(value); }}");
        writer.WriteLine($"function {tsonNames.StringWriter}(writer, value, indentation) {{ return writer.string(value); }}");

        for (int planIndex = 0; planIndex < plans.Count; planIndex++)
        {
            writer.WriteLine();
            EmitJavaScriptTsonPlan(writer, plans[planIndex], planIndex, catalog, results, names, tsonNames);
            if (emitTransportDecoders && plans[planIndex].RootValuePlan is MirTsonRecordValuePlan)
            {
                writer.WriteLine();
                EmitJavaScriptTsonRecordDecoder(writer, plans[planIndex], planIndex, catalog, names, tsonNames);
            }
        }

        writer.WriteLine();
        writer.WriteLine("const api = Object.create(null);");
        for (int planIndex = 0; planIndex < plans.Count; planIndex++)
        {
            writer.WriteLine($"Object.defineProperty(api, {JavaScriptLiteralWriter.WriteString(plans[planIndex].Id.Value)}, {{ value: {tsonNames.Encoder(planIndex)}, writable: false, enumerable: false, configurable: false }});");
            if (emitTransportDecoders && plans[planIndex].RootValuePlan is MirTsonRecordValuePlan)
            {
                writer.WriteLine($"Object.defineProperty({tsonNames.Encoder(planIndex)}, \"decode\", {{ value: {tsonNames.Encoder(planIndex)}Decode, writable: false, enumerable: false, configurable: false }});");
            }
        }
        writer.WriteLine("return Object.freeze(api);");
        writer.Unindent();
        writer.WriteLine("})();");
    }

    private static void EmitJavaScriptTsonWriter(JavaScriptTextWriter writer, bool needsArrayWriter, TsonGeneratedNames tsonNames)
    {
        writer.WriteLine($"function {tsonNames.MakeWriter}(maximumBytes, maximumStringCodeUnits) {{");
        writer.Indent();
        writer.WriteLine("const parts = [];");
        writer.WriteLine("const bitsBuffer = new ArrayBuffer(8);");
        writer.WriteLine("const bitsView = new DataView(bitsBuffer);");
        writer.WriteLine("let byteCount = 0;");
        writer.WriteLine("let error = null;");
        writer.WriteLine($"function {tsonNames.WriterFail}(kind) {{ if (error === null) error = kind; return false; }}");
        writer.WriteLine($"function {tsonNames.WriterAppend}(value) {{");
        writer.Indent();
        writer.WriteLine("let added = 0;");
        writer.WriteLine("for (let index = 0; index < value.length; index += 1) {");
        writer.Indent();
        writer.WriteLine("const code = value.charCodeAt(index);");
        writer.WriteLine("if (code <= 0x7F) added += 1;");
        writer.WriteLine("else if (code <= 0x7FF) added += 2;");
        writer.WriteLine("else if (code >= 0xD800 && code <= 0xDBFF) {");
        writer.Indent();
        writer.WriteLine($"if (index + 1 >= value.length) return {tsonNames.WriterFail}(\"invalid\");");
        writer.WriteLine("const low = value.charCodeAt(index + 1);");
        writer.WriteLine($"if (low < 0xDC00 || low > 0xDFFF) return {tsonNames.WriterFail}(\"invalid\");");
        writer.WriteLine("added += 4;");
        writer.WriteLine("index += 1;");
        writer.Unindent();
        writer.WriteLine($"}} else if (code >= 0xDC00 && code <= 0xDFFF) return {tsonNames.WriterFail}(\"invalid\");");
        writer.WriteLine("else added += 3;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"if (byteCount > maximumBytes - added) return {tsonNames.WriterFail}(\"limit\");");
        writer.WriteLine("byteCount += added;");
        writer.WriteLine("parts.push(value);");
        writer.WriteLine("return true;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"function {tsonNames.UnicodeEscape}(code) {{ return {tsonNames.WriterAppend}(\"\\\\u\" + code.toString(16).toUpperCase().padStart(4, \"0\")); }}");
        writer.WriteLine($"function {tsonNames.StringWriterValue}(value) {{");
        writer.Indent();
        writer.WriteLine($"if (value.length > maximumStringCodeUnits) return {tsonNames.WriterFail}(\"limit\");");
        writer.WriteLine("for (let index = 0; index < value.length; index += 1) {");
        writer.Indent();
        writer.WriteLine("const code = value.charCodeAt(index);");
        writer.WriteLine("if (code >= 0xD800 && code <= 0xDBFF) {");
        writer.Indent();
        writer.WriteLine($"if (index + 1 >= value.length) return {tsonNames.WriterFail}(\"invalid\");");
        writer.WriteLine("const low = value.charCodeAt(index + 1);");
        writer.WriteLine($"if (low < 0xDC00 || low > 0xDFFF) return {tsonNames.WriterFail}(\"invalid\");");
        writer.WriteLine("index += 1;");
        writer.Unindent();
        writer.WriteLine($"}} else if (code >= 0xDC00 && code <= 0xDFFF) return {tsonNames.WriterFail}(\"invalid\");");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"if (!{tsonNames.WriterAppend}(\"\\\"\")) return false;");
        writer.WriteLine("for (let index = 0; index < value.length; index += 1) {");
        writer.Indent();
        writer.WriteLine("const code = value.charCodeAt(index);");
        writer.WriteLine($"if (code === 0x22) {{ if (!{tsonNames.WriterAppend}(\"\\\\\\\"\")) return false; }}");
        writer.WriteLine($"else if (code === 0x5C) {{ if (!{tsonNames.WriterAppend}(\"\\\\\\\\\")) return false; }}");
        writer.WriteLine($"else if (code === 0x08) {{ if (!{tsonNames.WriterAppend}(\"\\\\b\")) return false; }}");
        writer.WriteLine($"else if (code === 0x0C) {{ if (!{tsonNames.WriterAppend}(\"\\\\f\")) return false; }}");
        writer.WriteLine($"else if (code === 0x0A) {{ if (!{tsonNames.WriterAppend}(\"\\\\n\")) return false; }}");
        writer.WriteLine($"else if (code === 0x0D) {{ if (!{tsonNames.WriterAppend}(\"\\\\r\")) return false; }}");
        writer.WriteLine($"else if (code === 0x09) {{ if (!{tsonNames.WriterAppend}(\"\\\\t\")) return false; }}");
        writer.WriteLine($"else if (code < 0x20 || code === 0x2028 || code === 0x2029) {{ if (!{tsonNames.UnicodeEscape}(code)) return false; }}");
        writer.WriteLine("else if (code >= 0xD800 && code <= 0xDBFF) {");
        writer.Indent();
        writer.WriteLine($"if (!{tsonNames.WriterAppend}(value.slice(index, index + 2))) return false;");
        writer.WriteLine("index += 1;");
        writer.Unindent();
        writer.WriteLine($"}} else if (!{tsonNames.WriterAppend}(value[index])) return false;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"return {tsonNames.WriterAppend}(\"\\\"\");");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"function {tsonNames.NumberWriterValue}(value) {{");
        writer.Indent();
        writer.WriteLine("bitsView.setFloat64(0, value, false);");
        writer.WriteLine("let high = bitsView.getUint32(0, false);");
        writer.WriteLine("let low = bitsView.getUint32(4, false);");
        writer.WriteLine("if ((high & 0x7FF00000) === 0x7FF00000 && ((high & 0x000FFFFF) !== 0 || low !== 0)) { high = 0x7FF80000; low = 0; }");
        writer.WriteLine("const hexadecimal = high.toString(16).toUpperCase().padStart(8, \"0\") + low.toString(16).toUpperCase().padStart(8, \"0\");");
        writer.WriteLine($"return {tsonNames.WriterAppend}(\"$number(\\\"\" + hexadecimal + \"\\\")\");");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("return Object.freeze({");
        writer.Indent();
        writer.WriteLine($"static: {tsonNames.WriterAppend},");
        writer.WriteLine($"indent: level => {tsonNames.WriterAppend}(\" \".repeat(level * 4)),");
        writer.WriteLine($"string: {tsonNames.StringWriterValue},");
        writer.WriteLine($"number: {tsonNames.NumberWriterValue},");
        if (needsArrayWriter)
        {
            writer.WriteLine($"outputLimit: () => {tsonNames.WriterFail}(\"limit\"),");
        }
        writer.WriteLine("error: () => error,");
        writer.WriteLine("finish: () => parts.join(\"\"),");
        writer.Unindent();
        writer.WriteLine("});");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitJavaScriptTsonPlan(
        JavaScriptTextWriter writer,
        MirTsonEncodingPlan plan,
        int planIndex,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        TsonGeneratedNames tsonNames)
    {
        IReadOnlyList<MirTsonArrayPlan> arrayPlans = CollectTsonArrayPlans(plan);
        var recordIndexes = plan.Definitions.OfType<MirTsonRecordPlan>().Select((item, index) => (item, index)).ToDictionary(pair => pair.item.RecordTypeId, pair => pair.index);
        var enumIndexes = plan.Definitions.OfType<MirTsonEnumPlan>().Select((item, index) => (item, index)).ToDictionary(pair => pair.item.Name, pair => pair.index);
        foreach (MirTsonRecordPlan record in plan.Definitions.OfType<MirTsonRecordPlan>())
        {
            MirRecordDefinition carrier = catalog.GetRecord(record.RecordTypeId);
            writer.WriteLine($"function {tsonNames.RecordWriter(planIndex, recordIndexes[record.RecordTypeId])}(writer, value, indentation) {{");
            writer.Indent();
            writer.WriteLine($"{names.RecordValidator(carrier)}(value);");
            if (record.Fields.Count == 0)
            {
                writer.WriteLine($"return writer.static({JavaScriptLiteralWriter.WriteString($"$record.{record.Name}({{}})")});");
            }
            else
            {
                writer.WriteLine($"if (!writer.static({JavaScriptLiteralWriter.WriteString($"$record.{record.Name}({{\n")})) return false;");
                for (int index = 0; index < record.Fields.Count; index++)
                {
                    MirTsonRecordFieldPlan field = record.Fields[index];
                    MirRecordFieldDefinition carrierField = carrier.Fields[index];
                    string member = IsProduction(names)
                        ? $"value.{ProductionRecordFieldName(carrier, carrierField)}"
                        : $"value[{names.RecordFieldSlot(carrierField)}]";
                    writer.WriteLine("if (!writer.indent(indentation + 1)) return false;");
                    writer.WriteLine($"if (!writer.static({JavaScriptLiteralWriter.WriteString($"\"{field.Name}\": ")})) return false;");
                    writer.WriteLine($"if (!{JavaScriptTsonValueWriter(planIndex, field.ValuePlan, recordIndexes, enumIndexes, arrayPlans, tsonNames)}(writer, {member}, indentation + 1)) return false;");
                    writer.WriteLine("if (!writer.static(\",\\n\")) return false;");
                }
                writer.WriteLine("if (!writer.indent(indentation)) return false;");
                writer.WriteLine("return writer.static(\"})\");");
            }
            writer.Unindent();
            writer.WriteLine("}");
        }
        foreach (MirTsonEnumPlan @enum in plan.Definitions.OfType<MirTsonEnumPlan>())
        {
            EnumInfo carrier = catalog.GetEnum(@enum.Name);
            writer.WriteLine($"function {tsonNames.EnumWriter(planIndex, enumIndexes[@enum.Name])}(writer, value, indentation) {{");
            writer.Indent();
            writer.WriteLine($"{names.Validator(carrier)}(value);");
            writer.WriteLine($"switch ({EnumDiscriminant(carrier, "value", names)}) {{");
            writer.Indent();
            foreach (MirTsonEnumCasePlan @case in @enum.Cases)
            {
                writer.WriteLine($"case {EnumCaseLabel(carrier, @case.Name, names)}:");
                writer.Indent();
                if (@case.Payloads.Count == 0)
                {
                    writer.WriteLine($"return writer.static({JavaScriptLiteralWriter.WriteString($"{@enum.Name}.{@case.Name}")});");
                }
                else
                {
                    writer.WriteLine($"if (!writer.static({JavaScriptLiteralWriter.WriteString($"{@enum.Name}.{@case.Name}(\n")})) return false;");
                    for (int index = 0; index < @case.Payloads.Count; index++)
                    {
                        MirTsonEnumPayloadPlan payload = @case.Payloads[index];
                        writer.WriteLine("if (!writer.indent(indentation + 1)) return false;");
                        string value = EnumPayloadAccess(carrier, "value", index, names);
                        writer.WriteLine($"if (!{JavaScriptTsonValueWriter(planIndex, payload.ValuePlan, recordIndexes, enumIndexes, arrayPlans, tsonNames)}(writer, {value}, indentation + 1)) return false;");
                        writer.WriteLine(index + 1 < @case.Payloads.Count
                            ? "if (!writer.static(\",\\n\")) return false;"
                            : "if (!writer.static(\"\\n\")) return false;");
                    }
                    writer.WriteLine("if (!writer.indent(indentation)) return false;");
                    writer.WriteLine("return writer.static(\")\");");
                }
                writer.Unindent();
            }
            writer.WriteLine("default:");
            writer.Indent();
            writer.WriteLine($"{names.Panic}();");
            writer.Unindent();
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
        }

        foreach (MirTsonArrayPlan arrayPlan in arrayPlans)
        {
            EmitJavaScriptTsonArrayWriter(writer, plan, planIndex, arrayPlan, recordIndexes, enumIndexes, arrayPlans, names, tsonNames);
        }

        if (plan.TablePlan is not null)
        {
            EmitJavaScriptTsonTablePlan(writer, plan, planIndex, catalog, results, names, recordIndexes, enumIndexes, arrayPlans, tsonNames);
            return;
        }

        MirResultType resultType = new(new MirNamedType("string"), new MirNamedType("TsonEncodeError"));
        var resultToken = names.TypeToken(results.Get(resultType));
        var errorToken = names.TypeToken(catalog.GetEnum("TsonEncodeError"));
        writer.WriteLine($"function {tsonNames.Encoder(planIndex)}(value) {{");
        writer.Indent();
        writer.WriteLine($"const writer = {tsonNames.MakeWriter}({plan.Limits.MaximumUtf8Bytes}, {plan.Limits.MaximumStringCodeUnits});");
        writer.WriteLine($"if (!writer.static({JavaScriptLiteralWriter.WriteString(MirTsonCanonicalText.BuildDocumentPrefix(plan))})");
        writer.Indent();
        writer.WriteLine($"|| !{JavaScriptTsonValueWriter(planIndex, plan.RootValuePlan, recordIndexes, enumIndexes, arrayPlans, tsonNames)}(writer, value, 0)");
        writer.WriteLine("|| !writer.static(\";\\n\")) {");
        writer.Unindent();
        writer.Indent();
        writer.WriteLine("const tag = writer.error() === \"invalid\" ? \"InvalidUnicode\" : \"OutputLimitExceeded\";");
        writer.WriteLine($"const error = {names.MakeValue}({errorToken}, tag, []);");
        writer.WriteLine($"return {names.MakeValue}({resultToken}, \"err\", [error]);");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"return {names.MakeValue}({resultToken}, \"ok\", [writer.finish()]);");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitJavaScriptTsonTablePlan(
        JavaScriptTextWriter writer,
        MirTsonEncodingPlan plan,
        int planIndex,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        IReadOnlyDictionary<MirRecordTypeId, int> recordIndexes,
        IReadOnlyDictionary<string, int> enumIndexes,
        IReadOnlyList<MirTsonArrayPlan> arrayPlans,
        TsonGeneratedNames tsonNames)
    {
        MirTsonTablePlan tablePlan = plan.TablePlan!;
        MirTableDefinition table = catalog.GetTable(tablePlan.TableId);
        MirResultType resultType = new(new MirNamedType("string"), new MirNamedType("TsonEncodeError"));
        var resultToken = names.TypeToken(results.Get(resultType));
        var errorToken = names.TypeToken(catalog.GetEnum("TsonEncodeError"));
        writer.WriteLine($"function {tsonNames.Encoder(planIndex)}(value) {{");
        writer.Indent();
        writer.WriteLine($"{names.TableValidator(table)}(value);");
        for (int index = 0; index < tablePlan.Columns.Count; index++)
        {
            MirTsonTableColumnPlan column = tablePlan.Columns[index];
            MirTableColumnDefinition carrierColumn = table.Columns[index];
            writer.WriteLine($"const column{index} = value[{names.TableColumnSlot(carrierColumn)}];");
            writer.WriteLine($"{names.ColumnValidator}(column{index});");
            writer.WriteLine($"if (column{index}[{names.TableColumnToken(carrierColumn)}] !== {names.TableColumnToken(carrierColumn)}) {{ {names.Panic}(); }}");
            writer.WriteLine($"const cells{index} = column{index}[{names.ColumnValuesSlot}];");
            writer.WriteLine($"const length{index} = cells{index}.length;");
            writer.WriteLine($"if (length{index} !== {column.ExpectedElementCount}) {{ {names.Panic}(); }}");
        }
        writer.WriteLine($"const writer = {tsonNames.MakeWriter}({plan.Limits.MaximumUtf8Bytes}, {plan.Limits.MaximumStringCodeUnits});");
        writer.WriteLine($"if (!writer.static({JavaScriptLiteralWriter.WriteString(MirTsonCanonicalText.BuildDocumentPrefix(plan))})) {{");
        writer.Indent();
        EmitJavaScriptTsonFailure(writer, resultToken, errorToken, names);
        writer.Unindent();
        writer.WriteLine("}");
        for (int columnIndex = 0; columnIndex < tablePlan.Columns.Count; columnIndex++)
        {
            MirTsonTableColumnPlan column = tablePlan.Columns[columnIndex];
            writer.WriteLine($"if (length{columnIndex} === 0) {{");
            writer.Indent();
            writer.WriteLine($"if (!writer.static({JavaScriptLiteralWriter.WriteString(MirTsonCanonicalText.BuildTableColumnPrefix(plan, column))}) || !writer.static(\"[];\\n\")) {{");
            writer.Indent();
            EmitJavaScriptTsonFailure(writer, resultToken, errorToken, names);
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("} else {");
            writer.Indent();
            writer.WriteLine($"if (!writer.static({JavaScriptLiteralWriter.WriteString(MirTsonCanonicalText.BuildTableColumnPrefix(plan, column))}) || !writer.static(\"[\\n\")) {{");
            writer.Indent();
            EmitJavaScriptTsonFailure(writer, resultToken, errorToken, names);
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine($"for (let index = 0; index < length{columnIndex}; index += 1) {{");
            writer.Indent();
            writer.WriteLine($"if (!Object.prototype.hasOwnProperty.call(cells{columnIndex}, index)) {{ {names.Panic}(); }}");
            writer.WriteLine($"const cell = cells{columnIndex}[index];");
            writer.WriteLine($"if (!writer.indent(2) || !{JavaScriptTsonValueWriter(planIndex, column.ElementPlan, recordIndexes, enumIndexes, arrayPlans, tsonNames)}(writer, cell, 2) || !writer.static(\",\\n\")) {{");
            writer.Indent();
            EmitJavaScriptTsonFailure(writer, resultToken, errorToken, names);
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
            writer.WriteLine("if (!writer.indent(1) || !writer.static(\"];\\n\")) {");
            writer.Indent();
            EmitJavaScriptTsonFailure(writer, resultToken, errorToken, names);
            writer.Unindent();
            writer.WriteLine("}");
            writer.Unindent();
            writer.WriteLine("}");
        }
        writer.WriteLine($"if (!writer.static({JavaScriptLiteralWriter.WriteString(MirTsonCanonicalText.BuildTableDocumentSuffix(plan))})) {{");
        writer.Indent();
        EmitJavaScriptTsonFailure(writer, resultToken, errorToken, names);
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine($"return {names.MakeValue}({resultToken}, \"ok\", [writer.finish()]);");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitJavaScriptTsonFailure(
        JavaScriptTextWriter writer,
        string resultToken,
        string errorToken,
        GeneratedNames names)
    {
        writer.WriteLine("const tag = writer.error() === \"invalid\" ? \"InvalidUnicode\" : \"OutputLimitExceeded\";");
        writer.WriteLine($"const error = {names.MakeValue}({errorToken}, tag, []);");
        writer.WriteLine($"return {names.MakeValue}({resultToken}, \"err\", [error]);");
    }

    private static string JavaScriptTsonValueWriter(
        int planIndex,
        MirTsonValuePlan valuePlan,
        IReadOnlyDictionary<MirRecordTypeId, int> recordIndexes,
        IReadOnlyDictionary<string, int> enumIndexes,
        IReadOnlyList<MirTsonArrayPlan>? arrayPlans = null,
        TsonGeneratedNames? tsonNames = null)
        => valuePlan switch
        {
            MirTsonBooleanPlan => tsonNames?.BooleanWriter ?? "writeBoolean",
            MirTsonNumberPlan => tsonNames?.NumberWriter ?? "writeNumber",
            MirTsonStringPlan => tsonNames?.StringWriter ?? "writeString",
            MirTsonRecordValuePlan record => tsonNames?.RecordWriter(planIndex, recordIndexes[record.RecordTypeId]) ?? $"writeP{planIndex}R{recordIndexes[record.RecordTypeId]}",
            MirTsonEnumValuePlan @enum => tsonNames?.EnumWriter(planIndex, enumIndexes[@enum.EnumName]) ?? $"writeP{planIndex}E{enumIndexes[@enum.EnumName]}",
            MirTsonArrayPlan array when arrayPlans is not null => tsonNames?.ArrayWriter(planIndex, JavaScriptTsonArrayPlanIndex(array, arrayPlans)) ?? JavaScriptTsonArrayWriterName(planIndex, array, arrayPlans),
            _ => throw new InvalidOperationException("Unsupported validated TSON value plan."),
        };

    private static void EmitJavaScriptTsonArrayWriter(
        JavaScriptTextWriter writer,
        MirTsonEncodingPlan plan,
        int planIndex,
        MirTsonArrayPlan arrayPlan,
        IReadOnlyDictionary<MirRecordTypeId, int> recordIndexes,
        IReadOnlyDictionary<string, int> enumIndexes,
        IReadOnlyList<MirTsonArrayPlan> arrayPlans,
        GeneratedNames names,
        TsonGeneratedNames tsonNames)
    {
        writer.WriteLine($"function {tsonNames.ArrayWriter(planIndex, JavaScriptTsonArrayPlanIndex(arrayPlan, arrayPlans))}(writer, value, indentation) {{");
        writer.Indent();
        writer.WriteLine("const array = value;");
        writer.WriteLine($"if (!Array.isArray(array)) {{ {names.Panic}(); }}");
        writer.WriteLine("const length = array.length;");
        writer.WriteLine($"if (length > {plan.Limits.MaximumArrayLength}) return writer.outputLimit();");
        writer.WriteLine("if (length === 0) return writer.static(\"[]\");");
        writer.WriteLine("if (!writer.static(\"[\\n\")) return false;");
        writer.WriteLine("for (let index = 0; index < length; index += 1) {");
        writer.Indent();
        writer.WriteLine("if (!Object.prototype.hasOwnProperty.call(array, index)) { " + names.Panic + "(); }");
        writer.WriteLine("const element = array[index];");
        EmitJavaScriptTsonArrayElementValidation(writer, arrayPlan.ElementPlan, "element", names);
        writer.WriteLine("if (!writer.indent(indentation + 1)) return false;");
        writer.WriteLine($"if (!{JavaScriptTsonValueWriter(planIndex, arrayPlan.ElementPlan, recordIndexes, enumIndexes, arrayPlans, tsonNames)}(writer, element, indentation + 1)) return false;");
        writer.WriteLine("if (!writer.static(\",\\n\")) return false;");
        writer.Unindent();
        writer.WriteLine("}");
        writer.WriteLine("if (!writer.indent(indentation)) return false;");
        writer.WriteLine("return writer.static(\"]\");");
        writer.Unindent();
        writer.WriteLine("}");
    }

    private static void EmitJavaScriptTsonArrayElementValidation(
        JavaScriptTextWriter writer,
        MirTsonValuePlan valuePlan,
        string value,
        GeneratedNames names)
    {
        string? condition = valuePlan switch
        {
            MirTsonBooleanPlan => $"typeof {value} !== \"boolean\"",
            MirTsonNumberPlan => $"typeof {value} !== \"number\"",
            MirTsonStringPlan => $"typeof {value} !== \"string\"",
            MirTsonArrayPlan => $"!Array.isArray({value})",
            _ => null,
        };
        if (condition is not null)
        {
            writer.WriteLine($"if ({condition}) {{ {names.Panic}(); }}");
        }
    }

    private static string JavaScriptTsonArrayWriterName(int planIndex, MirTsonArrayPlan arrayPlan, IReadOnlyList<MirTsonArrayPlan> arrayPlans)
        => $"writeP{planIndex}A{JavaScriptTsonArrayPlanIndex(arrayPlan, arrayPlans)}";

    private static int JavaScriptTsonArrayPlanIndex(MirTsonArrayPlan arrayPlan, IReadOnlyList<MirTsonArrayPlan> arrayPlans)
    {
        for (int index = 0; index < arrayPlans.Count; index++)
        {
            if (arrayPlans[index].Equals(arrayPlan))
            {
                return index;
            }
        }

        throw new InvalidOperationException("Validated TSON array plan was not collected.");
    }

    private static IReadOnlyList<MirTsonArrayPlan> CollectTsonArrayPlans(MirTsonEncodingPlan plan)
    {
        var arrays = new List<MirTsonArrayPlan>();

        void Visit(MirTsonValuePlan valuePlan)
        {
            if (valuePlan is not MirTsonArrayPlan array || arrays.Contains(array))
            {
                return;
            }

            arrays.Add(array);
            Visit(array.ElementPlan);
        }

        Visit(plan.RootValuePlan);
        if (plan.TablePlan is not null)
        {
            foreach (MirTsonTableColumnPlan column in plan.TablePlan.Columns)
            {
                Visit(column.ElementPlan);
            }
        }
        foreach (MirTsonNominalPlan definition in plan.Definitions)
        {
            IEnumerable<MirTsonValuePlan> values = definition switch
            {
                MirTsonRecordPlan record => record.Fields.Select(field => field.ValuePlan),
                MirTsonEnumPlan @enum => @enum.Cases.SelectMany(@case => @case.Payloads.Select(payload => payload.ValuePlan)),
                _ => [],
            };
            foreach (MirTsonValuePlan value in values)
            {
                Visit(value);
            }
        }

        return arrays;
    }

    private static EmittedExpression EmitBinary(
        MirBinaryExpression binary, MirFunction function, EnumCatalog catalog, ResultCatalog results,
        GeneratedNames names, bool flowEnabled, bool normalizeRemainderZero = false)
    {
        EmittedExpression left = EmitExpression(binary.Left, function, catalog, results, names, flowEnabled);
        EmittedExpression right = EmitExpression(binary.Right, function, catalog, results, names, flowEnabled);
        if (binary.Operator is "&&" or "||")
        {
            return EmitLogicalBinary(binary.Operator, left, right, names);
        }
        if (IsProduction(names) && binary is { Operator: "%", Right: MirLiteralExpression { Value: int modulus } }
            && int.IsPow2(modulus) && names.FixedArrayBounds.CanMaskRemainder(function, binary))
        {
            return new EmittedExpression(left.Prelude, $"({left.Value} & {modulus - 1})");
        }

        return CombineOrdered(
            [left, right],
            names,
            values => normalizeRemainderZero
                ? $"(({values[0]} % {values[1]}) || 0)"
                : BinaryText(binary, values[0], values[1], IsProduction(names)));
    }

    private static EmittedExpression EmitLogicalBinary(
        string binaryOperator,
        EmittedExpression left,
        EmittedExpression right,
        GeneratedNames names)
    {
        if (right.Prelude.Count == 0)
        {
            return new EmittedExpression(
                left.Prelude,
                $"({left.Value} {binaryOperator} {right.Value})");
        }

        var resultTemporary = names.NextTemporary("logical_result");
        string branchCondition = binaryOperator == "&&" ? left.Value : $"!({left.Value})";
        string shortCircuitValue = binaryOperator == "&&" ? "false" : "true";
        var prelude = new List<EmittedLine>(left.Prelude)
        {
            new($"let {resultTemporary};", 0),
            new($"if ({branchCondition}) {{", 0),
        };
        prelude.AddRange(right.Prelude.Select(line => line.OffsetBy(1)));
        prelude.Add(new EmittedLine($"{resultTemporary} = {right.Value};", 1));
        prelude.Add(new EmittedLine("} else {", 0));
        prelude.Add(new EmittedLine($"{resultTemporary} = {shortCircuitValue};", 1));
        prelude.Add(new EmittedLine("}", 0));
        return new EmittedExpression(prelude, resultTemporary);
    }

    private static EmittedExpression EmitAssignment(MirAssignmentExpression assignment, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression value = IsProduction(names) && MultiplyAddRemainderUpdate(assignment) is { } remainder
            ? EmitBinary(remainder, function, catalog, results, names, flowEnabled, normalizeRemainderZero: true)
            : EmitExpression(assignment.Expression, function, catalog, results, names, flowEnabled);
        string target = JavaScriptIdentifierEncoder.Encode(assignment.Name);
        if (!assignment.ReturnsPreviousValue) return new EmittedExpression(value.Prelude, $"({target} = {value.Value})");
        string previous = names.NextTemporary("previous_value");
        var prelude = new List<EmittedLine> { new($"const {previous} = {target};", 0) };
        prelude.AddRange(value.Prelude);
        prelude.Add(new EmittedLine($"{target} = {value.Value};", 0));
        return new EmittedExpression(prelude, previous);
    }

    private static MirBinaryExpression? MultiplyAddRemainderUpdate(MirAssignmentExpression assignment)
    {
        // In an integer multiply-add recurrence, the remainder already fits int32. Normalize its negative zero.
        if (assignment.Expression is MirBinaryExpression
            {
                Operator: "%",
                Type.Identifier: "int",
                Left: MirBinaryExpression { Operator: "+", Type.Identifier: "int" } sum,
            } remainder
            && MirIntegerArithmetic.HasSafeConstantDivisor(remainder)
            && (IsLiteralProductOf(sum.Left, assignment.Name) || IsLiteralProductOf(sum.Right, assignment.Name)))
        {
            return remainder;
        }

        return null;
    }

    private static bool IsLiteralProductOf(MirExpression expression, string name)
        => expression is MirBinaryExpression { Operator: "*", Type.Identifier: "int" } product
            && (product.Left is MirVariableExpression left && left.Name == name && IsExactIntegerFactor(product.Right)
                || product.Right is MirVariableExpression right && right.Name == name && IsExactIntegerFactor(product.Left));

    private static string AsyncAssignmentText(MirAssignmentExpression assignment, string target, string value)
    {
        if (!assignment.ReturnsPreviousValue) return $"({target} = {value})";
        return $"(() => {{ const previous = {target}; {target} = {value}; return previous; }})()";
    }

    private static string UnaryText(MirUnaryExpression unary, string operand)
    {
        string expression = $"({unary.Operator}{operand})";
        return unary.Type.Identifier == "int" && unary.Operator == "-"
            ? $"({expression} | 0)"
            : expression;
    }

    private static string BinaryText(MirBinaryExpression binary, string left, string right, bool production = false)
    {
        string expression = $"({left} {MapBinaryOperator(binary.Operator)} {right})";
        if (binary.Type.Identifier != "int") return expression;
        if (binary.Operator == "*")
        {
            // A signed int times a literal of magnitude at most 2^22 is exact in binary64 before wrapping.
            if (production && (IsExactIntegerFactor(binary.Left) || IsExactIntegerFactor(binary.Right)))
            {
                return $"({expression} | 0)";
            }
            return $"Math.imul({left}, {right})";
        }
        if (binary.Operator is "/" or "%")
        {
            if (production && MirIntegerArithmetic.HasSafeConstantDivisor(binary))
            {
                return $"({expression} | 0)";
            }
            UsesIntegerRuntime.Value = true;
            string operation = binary.Operator == "/" ? "Divide" : "Remainder";
            return $"__cope_int_{operation}({left}, {right})";
        }
        return binary.Operator is "+" or "-" ? $"({expression} | 0)" : expression;
    }

    private static bool IsExactIntegerFactor(MirExpression expression)
        => expression is MirLiteralExpression { Value: int and >= -4194304 and <= 4194304 };

    // Maps and sets are JavaScript Map and Set: keys are int, string or boolean, which JavaScript
    // compares by value, and iteration is in insertion order. freeze() copies, so a frozen collection
    // never aliases the mutable storage it came from. Arrays read out of a collection are frozen.
    private static string EmitCollectionOperation(MirCallExpression call, IReadOnlyList<string> arguments, GeneratedNames names)
    {
        switch (call.NativeOperation)
        {
            case MirNativeOperation.MapCreate:
                return "new Map()";
            case MirNativeOperation.SetCreate:
                return "new Set()";
            case MirNativeOperation.MapSet:
                return $"void ({arguments[0]}).set({arguments[1]}, {arguments[2]})";
            case MirNativeOperation.SetAdd:
                return $"void ({arguments[0]}).add({arguments[1]})";
            case MirNativeOperation.MapHas:
            case MirNativeOperation.SetHas:
                return $"({arguments[0]}).has({arguments[1]})";
            case MirNativeOperation.MapSize:
            case MirNativeOperation.SetSize:
                return $"({arguments[0]}).size";
            case MirNativeOperation.MapKeys:
                return FrozenArray(names, $"Array.from(({arguments[0]}).keys())");
            case MirNativeOperation.MapValues:
            case MirNativeOperation.SetValues:
                return FrozenArray(names, $"Array.from(({arguments[0]}).values())");
            case MirNativeOperation.MapFreeze:
                return $"new Map({arguments[0]})";
            case MirNativeOperation.SetFreeze:
                return $"new Set({arguments[0]})";
            case MirNativeOperation.MapGet:
                return EmitMapGet(call, arguments, names);
            default:
                throw new InvalidOperationException($"Unknown collection operation {call.NativeOperation}.");
        }
    }

    private static string EmitMapGet(MirCallExpression call, IReadOnlyList<string> arguments, GeneratedNames names)
    {
        if (names.NicheOptionFor(call.Type) is not null)
        {
            // A stored value is never undefined or null, so a missing key maps straight to None (null).
            return $"(({arguments[0]}).get({arguments[1]}) ?? null)";
        }
        EnumInfo option = names.Catalog!.GetEnum(call.Type.Identifier);
        UsesCollectionScratch.Value = true;
        string some = EnumConstructionText(option, "Some", ["__cope_collection_scratch"], names);
        string none = EnumConstructionText(option, "None", [], names);
        return $"((__cope_collection_scratch = ({arguments[0]}).get({arguments[1]})) === undefined ? {none} : {some})";
    }

    // The construction text for one enum case from already-evaluated payload values.
    private static string EnumConstructionText(EnumInfo enumInfo, string caseName, IReadOnlyList<string> values, GeneratedNames names)
    {
        MirEnumCase enumCase = enumInfo.Definition.Cases.Single(candidate => candidate.Name == caseName);
        if (ModuleFactoryEmission.Value)
        {
            return $"{GetEnumFactoryName(enumInfo.Definition.Name, caseName)}({string.Join(", ", values)})";
        }
        if (IsProduction(names))
        {
            return EmitProductionEnumConstruction(enumInfo, enumCase, names, values);
        }
        return $"{names.MakeValue}({names.TypeToken(enumInfo)}, {JavaScriptLiteralWriter.WriteString(caseName)}, [{string.Join(", ", values)}])";
    }

    private static string? NativeCallName(MirCallExpression call)
    {
        if (call.NativeOperation is null) return null;
        if (MirJson.IsJsonOperation(call.NativeOperation))
        {
            throw new InvalidOperationException("JSON calls are emitted through EmitJsonCall, not as plain native calls.");
        }
        if (call.NativeOperation == MirNativeOperation.TensorMatMul)
        {
            UsesTensorMatMul.Value = true;
        }
        else if (call.NativeOperation == MirNativeOperation.TensorCsrMatVec)
        {
            UsesTensorCsrMatVec.Value = true;
        }
        else if (MirNativeOperations.IsCsrBatchOperation(call.NativeOperation))
        {
            UsesCsrBatch.Value = true;
        }
        else if (call.NativeOperation is MirNativeOperation.ArrayRangeLength or MirNativeOperation.ArrayRangeIndex)
        {
            UsesArrayRanges.Value = true;
        }
        else
        {
            UsesNativeStrings.Value = true;
        }
        return "__cope_native_" + call.NativeOperation.Value;
    }

    private static string EmitNativeOrDirectCall(MirCallExpression call, IReadOnlyList<string> arguments, GeneratedNames names)
    {
        if (MirJson.IsJsonOperation(call.NativeOperation))
        {
            return EmitJsonCall(call, arguments, names);
        }
        if (call.NativeOperation is >= MirNativeOperation.MapCreate and <= MirNativeOperation.SetFreeze)
        {
            return EmitCollectionOperation(call, arguments, names);
        }
        if (IsProduction(names) && call.NativeOperation == MirNativeOperation.MutableListCreate)
        {
            return "[]";
        }
        if (IsProduction(names) && call.NativeOperation == MirNativeOperation.MutableListAppend)
        {
            return $"void ({arguments[0]}).push({arguments[1]})";
        }
        if (call.NativeOperation == MirNativeOperation.ArrayRangeProvenIndex)
        {
            return $"({arguments[0]} + {arguments[1]})";
        }
        if (call.NativeOperation == MirNativeOperation.WebLog)
        {
            return $"globalThis.console.log({arguments[0]})";
        }
        if (call.NativeOperation == MirNativeOperation.WebRandomUuid)
        {
            return "globalThis.crypto.randomUUID()";
        }
        if (call.NativeOperation == MirNativeOperation.WebSleep)
        {
            names.UsesWebSleep = true;
            return $"__cope_web_sleep({arguments[0]})";
        }
        if (call.NativeOperation == MirNativeOperation.MatchCase)
        {
            if (names.NicheOptionFor(call.Arguments[0].Type) is EnumInfo nicheCase
                && call.Arguments[1] is MirLiteralExpression { Value: string caseName })
            {
                return $"({EnumDiscriminant(nicheCase, arguments[0], names)} === {EnumCaseLabel(nicheCase, caseName, names)})";
            }
            return $"({arguments[0]}.$tag === {arguments[1]})";
        }
        if (call.NativeOperation == MirNativeOperation.MatchPayload)
        {
            if (call.Arguments[0].Type is MirResultType || !IsProduction(names))
            {
                return $"{arguments[0]}.$payload[{arguments[3]}]";
            }
            if (names.NicheOptionFor(call.Arguments[0].Type) is not null)
            {
                return arguments[0];
            }
            int index = (int)((MirLiteralExpression)call.Arguments[3]).Value!;
            return $"{arguments[0]}.{ProductionEnumPayloadName(index)}";
        }
        return $"{NativeCallName(call) ?? JavaScriptIdentifierEncoder.Encode(call.FunctionName)}({string.Join(", ", arguments)})";
    }

    private static EmittedExpression EmitCall(MirCallExpression call, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        var emittedArguments = call.Arguments.Select(argument => EmitExpression(argument, function, catalog, results, names, flowEnabled)).ToList();
        if (call.NativeOperation == MirNativeOperation.ScratchListBegin)
        {
            return EmittedExpression.ValueOnly("0");
        }
        if (call.NativeOperation == MirNativeOperation.ScratchListAppend)
        {
            // Preserve Array.push's upper limit. A backing slot stays allocated until
            // the caller returns, but only indices below the logical length are readable.
            return CombineOrdered(emittedArguments, names, values =>
                $"({values[1]} === 4294967295 ? {values[0]}.push({values[2]}) : (({values[0]}[{values[1]}] = {values[2]}), ({values[1]} + 1)))");
        }
        if (call.NativeOperation == MirNativeOperation.ScratchListRead)
        {
            return EmitStagedCheckedArrayOperation(emittedArguments[0], emittedArguments[1], names,
                logicalLength: emittedArguments[2].Value);
        }
        if (IsProduction(names) && call.NativeOperation == MirNativeOperation.ArrayRangeIndex
            && names.FixedArrayBounds.GetVerdict(function, call).TryGetEvidence(out _))
        {
            // Range validation already made start + relativeIndex safe in signed arithmetic.
            return CombineOrdered([emittedArguments[0], emittedArguments[2]], names, values => $"({values[0]} + {values[1]})");
        }
        if (IsProduction(names)
            && call.NativeOperation is MirNativeOperation.CsrWeight or MirNativeOperation.CsrValue
                or MirNativeOperation.CsrRowStart or MirNativeOperation.CsrRowEnd or MirNativeOperation.CsrVectorBase
            && names.FixedArrayBounds.GetVerdict(function, call).TryGetEvidence(out _))
        {
            UsesCsrBatch.Value = true;
            if (call.Arguments[0] is MirVariableExpression owner && names.CsrBuffers.TryGetValue(owner.Name, out CsrBufferNames? storage))
            {
                return CombineOrdered(emittedArguments, names, values => call.NativeOperation switch
                {
                    MirNativeOperation.CsrWeight => $"{storage.Weights}[{values[1]}]",
                    MirNativeOperation.CsrValue => $"{storage.Vectors}[{values[1]} + {storage.Indices}[{values[2]}]]",
                    MirNativeOperation.CsrRowStart => $"{storage.Offsets}[{values[1]}]",
                    MirNativeOperation.CsrVectorBase => $"({values[1]} * {storage.Columns})",
                    _ => $"{storage.Offsets}[{values[1]} + 1]",
                });
            }

            if (call.NativeOperation is MirNativeOperation.CsrRowStart or MirNativeOperation.CsrRowEnd or MirNativeOperation.CsrVectorBase)
            {
                return CombineOrdered(emittedArguments, names, values => EmitNativeOrDirectCall(call, values, names));
            }

            string method = call.NativeOperation == MirNativeOperation.CsrWeight ? "weightProven" : "valueProven";
            return CombineOrdered(emittedArguments, names,
                values => $"{values[0]}.{method}({string.Join(", ", values.Skip(1))})");
        }
        return CombineOrdered(
            emittedArguments,
            names,
            values => EmitNativeOrDirectCall(call, values, names));
    }

    private static EmittedExpression EmitInvoke(MirInvokeExpression invoke, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        var expressions = new List<EmittedExpression> { EmitExpression(invoke.Callee, function, catalog, results, names, flowEnabled) };
        expressions.AddRange(invoke.Arguments.Select(argument => EmitExpression(argument, function, catalog, results, names, flowEnabled)));
        string signature = invoke.Callee.Type is MirCallableType callable ? CallableTypeIdentity(callable) : "invalid";
        if (IsProduction(names) && invoke.Callee.Type is MirCallableType)
        {
            // Production callables are registered JavaScript functions, trusted inside generated code.
            return CombineOrdered(expressions, names, values => $"({values[0]})({string.Join(", ", values.Skip(1))})");
        }
        return CombineOrdered(expressions, names, values => $"__cope_callable_invoke({values[0]}, {JavaScriptLiteralWriter.WriteString(signature)}, [{string.Join(", ", values.Skip(1))}])");
    }

    private static EmittedExpression EmitCallableConstruction(
        MirCallableConstructionExpression construction,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        var captures = construction.Captures
            .Select(capture => EmitExpression(capture, function, catalog, results, names, flowEnabled))
            .ToList();
        string signature = CallableTypeIdentity(construction.CallableType);
        return CombineOrdered(
            captures,
            names,
            values => $"__cope_callable_capture({JavaScriptLiteralWriter.WriteString(signature)}, {JavaScriptIdentifierEncoder.Encode(construction.CodeFunctionName)}, [{string.Join(", ", values)}])");
    }

    private static EmittedExpression EmitArrayExpression(
        MirArrayExpression array,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        if (array.Counts is not null)
        {
            string output = names.NextTemporary("initializer");
            var prelude = new List<EmittedLine> { new($"const {output} = [];", 0) };
            for (int segment = 0; segment < array.Elements.Count; segment++)
            {
                int count = array.Counts[segment];
                if (count == 0)
                {
                    continue;
                }
                string turn = names.NextTemporary("initializer_turn");
                prelude.Add(new EmittedLine($"for (let {turn} = 0; {turn} < {count}; {turn}++) {{", 0));
                EmittedExpression value = EmitExpression(array.Elements[segment], function, catalog, results, names, flowEnabled);
                prelude.AddRange(value.Prelude.Select(line => new EmittedLine(line.Text, line.Indent + 1)));
                prelude.Add(new EmittedLine($"{output}.push({value.Value});", 1));
                prelude.Add(new EmittedLine("}", 0));
            }
            return new EmittedExpression(prelude, output);
        }
        var elements = new List<EmittedExpression>(array.Elements.Count);
        for (int index = 0; index < array.Elements.Count; index++)
        {
            elements.Add(EmitExpression(array.Elements[index], function, catalog, results, names, flowEnabled));
        }

        return CombineOrdered(
            elements,
            names,
            values => "[" + string.Join(", ", values) + "]");
    }

    private static EmittedExpression EmitMutableArrayConstruction(MirMutableArrayConstructionExpression construction, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression length = EmitExpression(construction.Length, function, catalog, results, names, flowEnabled);
        if (IsProduction(names))
        {
            if (names.FixedArrayBounds.UsesPrivateBooleanStorage(function, construction))
            {
                return new EmittedExpression(length.Prelude, $"{names.BooleanArrayAllocationHelper()}({length.Value})");
            }
            // Node 26 is the JavaScript target. Its V8 fills a fresh array into packed
            // elements, so every element type shares one bulk allocation path.
            return new EmittedExpression(length.Prelude,
                $"{names.ArrayAllocationHelper()}({length.Value}, {DefaultJavaScriptValue(construction.MutableArrayType.ElementType)})");
        }

        string lengthTemporary = names.NextTemporary("array_length");
        string expression = $"(() => {{ const {lengthTemporary} = {length.Value}; if ({lengthTemporary} < 0) throw new RangeError(\"Copeland mutable array length cannot be negative.\"); return Array({lengthTemporary}).fill({DefaultJavaScriptValue(construction.MutableArrayType.ElementType)}); }})()";
        return new EmittedExpression(length.Prelude, expression);
    }

    private static EmittedExpression EmitMutableArrayLength(MirMutableArrayLengthExpression length, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression receiver = EmitExpression(length.Receiver, function, catalog, results, names, flowEnabled);
        return new EmittedExpression(receiver.Prelude, $"{receiver.Value}.length");
    }

    private static EmittedExpression EmitMutableArrayElementAccess(MirMutableArrayElementAccessExpression access, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        bool production = IsProduction(names);
        EmittedExpression read = MirNativeOperations.IsArrayRangeIndex(access.Index) || IsProvenInBounds(names, function, access)
            ? EmitProvenArrayOperation(access.Receiver, access.Index, null, function, catalog, results, names, flowEnabled)
            : EmitCheckedMutableArrayOperation(access.Receiver, access.Index, null, function, catalog, results, names, flowEnabled,
                upperBoundProven: production && names.FixedArrayBounds.GetVerdict(function, access, ArrayBoundsRequirement.BelowLength).TryGetEvidence(out _));
        if (production && names.FixedArrayBounds.UsesPrivateBooleanStorage(function, access))
        {
            return new EmittedExpression(read.Prelude, $"({read.Value} !== 0)");
        }
        return read;
    }

    private static EmittedExpression EmitMutableArrayElementAssignment(MirMutableArrayElementAssignmentExpression assignment, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled, bool discardResult = false)
        => MirNativeOperations.IsArrayRangeIndex(assignment.Index) || IsProvenInBounds(names, function, assignment)
            ? EmitProvenArrayOperation(assignment.Receiver, assignment.Index, assignment.Value, function, catalog, results, names, flowEnabled)
            : EmitCheckedMutableArrayOperation(assignment.Receiver, assignment.Index, assignment.Value, function, catalog, results, names, flowEnabled,
                discardResult, upperBoundProven: IsProduction(names) && names.FixedArrayBounds.GetVerdict(function, assignment, ArrayBoundsRequirement.BelowLength).TryGetEvidence(out _));

    // Proven by the analysis outright, or by the guard of an enclosing versioned loop's fast copy.
    private static bool IsProvenInBounds(GeneratedNames names, MirFunction function, MirExpression access)
        => IsProduction(names)
            && (names.FixedArrayBounds.GetVerdict(function, access).TryGetEvidence(out _)
                || names.GuardedAccesses.Contains(access));

    private static EmittedExpression EmitProvenArrayOperation(
        MirExpression receiver, MirExpression index, MirExpression? value,
        MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression array = EmitExpression(receiver, function, catalog, results, names, flowEnabled);
        EmittedExpression position = EmitExpression(index, function, catalog, results, names, flowEnabled);
        if (value is null)
        {
            return CombineOrdered([array, position], names, values => $"({values[0]})[{values[1]}]");
        }
        EmittedExpression stored = EmitExpression(value, function, catalog, results, names, flowEnabled);
        return CombineOrdered([array, position, stored], names, values => $"(({values[0]})[{values[1]}] = {values[2]})");
    }

    private static EmittedExpression EmitCheckedMutableArrayOperation(MirExpression receiverExpression, MirExpression indexExpression, MirExpression? valueExpression, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled, bool discardResult = false, bool upperBoundProven = false)
    {
        EmittedExpression receiver = EmitExpression(receiverExpression, function, catalog, results, names, flowEnabled);
        EmittedExpression index = EmitExpression(indexExpression, function, catalog, results, names, flowEnabled);
        EmittedExpression? value = valueExpression is null ? null : EmitExpression(valueExpression, function, catalog, results, names, flowEnabled);
        if (value is null && IsProduction(names)
            && receiverExpression.Type is MirMutableArrayType { IsGrowable: false } fixedArray
            && UsesPresenceCheckedRead(fixedArray.ElementType))
        {
            return EmitPresenceCheckedRead(receiver, index, names);
        }
        if (IsProduction(names) && (upperBoundProven || !InlineLoopArrayChecks(names)))
        {
            if (value is null)
            {
                if (upperBoundProven)
                {
                    string helper = names.CheckedLowerIndexHelper();
                    return CombineOrdered([receiver, index], names, operands => $"({operands[0]})[{helper}({operands[1]})]");
                }
                return EmitOutlinedArrayRead(receiver, index, names);
            }

            // JavaScript resolves the member reference before evaluating the
            // assignment value. Re-reading a local has no intervening effects.
            if (receiverExpression is MirVariableExpression
                && index.Prelude.Count == 0 && value.Prelude.Count == 0)
            {
                string checkedIndex = upperBoundProven
                    ? $"{names.CheckedLowerIndexHelper()}({index.Value})"
                    : $"{names.CheckedIndexHelper()}({receiver.Value}, {index.Value})";
                return EmittedExpression.ValueOnly(
                    $"({receiver.Value}[{checkedIndex}] = {value.Value})");
            }
        }

        return EmitStagedCheckedArrayOperation(receiver, index, names, value, discardResult, upperBoundProven);
    }

    // Keep the checks beside the indexed operation in hot loops so the JS engine
    // can optimize them using the array and index information at the access site.
    private static bool InlineLoopArrayChecks(GeneratedNames names)
        => IsProduction(names) && ContinueIncrements.Value is { Count: > 0 };

    private static EmittedExpression EmitStagedCheckedArrayOperation(
        EmittedExpression receiver, EmittedExpression index, GeneratedNames names,
        EmittedExpression? value = null, bool discardResult = false, bool upperBoundProven = false,
        string? logicalLength = null)
    {
        string arrayTemporary = names.NextTemporary("array_receiver");
        string indexTemporary = names.NextTemporary("array_index");
        string outOfBounds = upperBoundProven
            ? $"{indexTemporary} < 0"
            : $"{indexTemporary} < 0 || {indexTemporary} >= {logicalLength ?? arrayTemporary + ".length"}";
        // Capture the receiver before evaluating the index. A failing check
        // must also precede the assignment value and any statements it needs.
        var statements = new List<EmittedLine>(receiver.Prelude)
        {
            new($"const {arrayTemporary} = {receiver.Value};", 0),
        };
        statements.AddRange(index.Prelude);
        statements.Add(new EmittedLine($"const {indexTemporary} = {index.Value};", 0));
        statements.Add(new EmittedLine($"if ({outOfBounds}) throw new RangeError(\"Copeland array index is out of bounds.\");", 0));
        string operation = $"{arrayTemporary}[{indexTemporary}]";
        if (value is not null)
        {
            statements.AddRange(value.Prelude);
            operation += $" = {value.Value}";
            if (!discardResult)
            {
                operation = $"({operation})";
            }
        }
        return new EmittedExpression(statements, operation);
    }

    // An unproven read of an int element lets the engine's own bounds check decide: Copeland never stores
    // undefined, so a missed read, including a negative index, yields undefined and the helper throws. On
    // SMI arrays the engine types the element as a small integer and removes the comparison entirely.
    // Double arrays stay on explicit index checks: comparing an unboxed double element with undefined
    // makes V8 box it first, an allocation on every read (fft measured 18 ms against 5.5 ms with an index
    // check). Booleans and strings also stay on explicit checks: their arrays use generic elements, where
    // the comparison survives and costs more than the integer bounds check (sieve measured about 11% slower).
    // Views are excluded: their logical length is shorter than the backing array.
    private static bool UsesPresenceCheckedRead(MirType elementType)
        => elementType is MirNamedType { Identifier: "int" };

    private static EmittedExpression EmitPresenceCheckedRead(EmittedExpression receiver, EmittedExpression index, GeneratedNames names)
    {
        string helper = names.PresentElementHelper();
        return CombineOrdered([receiver, index], names, operands => $"{helper}(({operands[0]})[{operands[1]}])");
    }

    private static EmittedExpression EmitOutlinedArrayRead(
        EmittedExpression receiver, EmittedExpression index, GeneratedNames names)
    {
        string helper = names.ArrayReadHelper();
        return CombineOrdered([receiver, index], names, values => $"{helper}({values[0]}, {values[1]})");
    }

    private static EmittedExpression EmitMutableArrayIterable(
        MirMutableArrayIterableExpression iterable, MirFunction function, EnumCatalog catalog,
        ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression receiver = EmitExpression(iterable.Receiver, function, catalog, results, names, flowEnabled);
        return new EmittedExpression(receiver.Prelude, MutableCollectionIteration(iterable, receiver.Value));
    }

    private static string MutableCollectionIteration(MirMutableArrayIterableExpression iterable, string receiver)
        => iterable.Receiver.Type is MirMutableArrayType { IsGrowable: true } ? $"({receiver}).slice()" : receiver;

    private static EmittedExpression EmitMutableArrayFreeze(MirMutableArrayFreezeExpression freeze, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression receiver = EmitExpression(freeze.Receiver, function, catalog, results, names, flowEnabled);
        if (freeze.ReleasesStorage)
        {
            return new EmittedExpression(receiver.Prelude, FrozenArray(names, receiver.Value));
        }
        return new EmittedExpression(receiver.Prelude, FrozenArray(names, $"{receiver.Value}.slice()"));
    }

    // Immutable arrays are frozen only in the checked profiles. Production relies on the type system for
    // immutability, as it does for records: V8's fast paths for join, spread and copying skip frozen
    // arrays (joining a frozen array of 262,144 strings measured 15 ms against 8 ms).
    private static string FrozenArray(GeneratedNames names, string expression)
        => IsProduction(names) ? expression : $"Object.freeze({expression})";

    private static string DefaultJavaScriptValue(MirType type) => type.Identifier switch
    {
        "int" or "float" or "number" => "0",
        "boolean" => "false",
        _ => throw new InvalidOperationException($"MutableArray element type '{type.Name}' has no null-less default value."),
    };

    private static EmittedExpression EmitBatchExpression(
        MirBatchExpression batch,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        EmittedExpression input = EmitExpression(batch.Input, function, catalog, results, names, flowEnabled);
        var bodyLines = new List<string>();
        string item = JavaScriptIdentifierEncoder.Encode(batch.Item.Name);
        var bodyWriter = new JavaScriptTextWriter(new JavaScriptEmissionDocument(), names.Profile);
        foreach (MirStatement statement in batch.Body.PrefixStatements)
        {
            EmitStatement(bodyWriter, statement, function, catalog, results, names, flowEnabled);
        }
        bodyLines.AddRange(bodyWriter.ToString().Split('\n').Where(line => line.Length > 0));

        EmittedExpression value = EmitExpression(batch.Body.ValueExpression, function, catalog, results, names, flowEnabled);
        bodyLines.AddRange(value.Prelude.Select(line => line.Text));
        string inputName = names.NextTemporary("batch_input");
        string outputName = names.NextTemporary("batch_output");
        string indexName = names.NextTemporary("batch_index");
        var lines = new List<string>
        {
            $"const {inputName} = {input.Value};",
            $"const {outputName} = new Array({inputName}.length);",
            $"for (let {indexName} = 0; {indexName} < {inputName}.length; {indexName} += 1) {{",
            $"const {item} = {inputName}[{indexName}];",
        };
        lines.AddRange(bodyLines);
        lines.Add($"{outputName}[{indexName}] = {value.Value};");
        lines.Add("}");
        lines.Add($"return {outputName};");
        string valueExpression = "(() => { " + string.Join(" ", lines) + " })()";
        return new EmittedExpression(input.Prelude, valueExpression);
    }

    private static EmittedExpression EmitRecordConstruction(
        MirRecordConstructionExpression construction,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        MirRecordDefinition record = catalog.GetRecord(construction.RecordTypeId);
        if (IsProduction(names) && construction.Initializers.Select(initializer => initializer.FieldId)
            .SequenceEqual(record.Fields.Select(field => field.Id)))
        {
            EmittedExpression[] ordered = construction.Initializers
                .Select(initializer => EmitExpression(initializer.Value, function, catalog, results, names, flowEnabled))
                .ToArray();
            // The factory builds the same literal, so inlining it keeps every record of this type on
            // one hidden class whether or not it escapes.
            return CombineOrdered(ordered, names, values => $"({ProductionRecordLiteral(record, values)})");
        }
        var prelude = new List<EmittedLine>();
        var valuesByField = new Dictionary<MirRecordFieldId, string>();
        foreach (MirRecordFieldValue initializer in construction.Initializers)
        {
            EmittedExpression value = EmitExpression(initializer.Value, function, catalog, results, names, flowEnabled);
            prelude.AddRange(value.Prelude);
            var temporary = names.NextTemporary("record_init");
            prelude.Add(new EmittedLine($"const {temporary} = {value.Value};", 0));
            valuesByField.Add(initializer.FieldId, temporary);
        }

        string arguments = string.Join(", ", record.Fields.Select(field => valuesByField[field.Id]));
        return new EmittedExpression(prelude, $"{RecordConstructionName(record, names)}({arguments})");
    }

    private static EmittedExpression EmitRecordFieldAccess(
        MirRecordFieldAccessExpression access,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        MirRecordDefinition record = catalog.GetRecord(access.RecordTypeId);
        MirRecordFieldDefinition field = record.Fields.Single(candidate => candidate.Id == access.FieldId);
        EmittedExpression receiver = EmitExpression(access.Receiver, function, catalog, results, names, flowEnabled);
        if (IsProduction(names))
        {
            return new EmittedExpression(receiver.Prelude, $"({receiver.Value}).{ProductionRecordFieldName(record, field)}");
        }
        var temporary = names.NextTemporary("record_receiver");
        var prelude = new List<EmittedLine>(receiver.Prelude)
        {
            new($"const {temporary} = {receiver.Value};", 0),
        };
        prelude.Add(new EmittedLine($"{names.RecordValidator(record)}({temporary});", 0));
        return new EmittedExpression(prelude, $"{temporary}[{names.RecordFieldSlot(field)}]");
    }

    private static EmittedExpression EmitTableColumnAccess(
        MirTableColumnAccessExpression access,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        MirTableDefinition table = catalog.GetTable(access.TableId);
        MirTableColumnDefinition column = catalog.GetTableColumn(access.ColumnId);
        EmittedExpression receiver = EmitExpression(access.Receiver, function, catalog, results, names, flowEnabled);
        var temporary = names.NextTemporary("table_receiver");
        var prelude = new List<EmittedLine>(receiver.Prelude)
        {
            new($"const {temporary} = {receiver.Value};", 0),
        };
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.TableValidator(table)}({temporary});", 0));
        }
        return new EmittedExpression(prelude, $"{temporary}[{names.TableColumnSlot(column)}]");
    }

    private static EmittedExpression EmitTableWith(
        MirTableWithExpression withExpression,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        MirTableDefinition table = catalog.GetTable(withExpression.TableId);
        EmittedExpression source = EmitExpression(
            withExpression.Source,
            function,
            catalog,
            results,
            names,
            flowEnabled);
        var prelude = new List<EmittedLine>(source.Prelude);
        var replacements = new Dictionary<MirTableColumnId, string>();
        foreach (MirTableColumnReplacement replacement in withExpression.Replacements)
        {
            EmittedExpression emitted = EmitExpression(
                replacement.Value,
                function,
                catalog,
                results,
                names,
                flowEnabled);
            prelude.AddRange(emitted.Prelude);
            replacements.Add(replacement.ColumnId, emitted.Value);
        }
        string values = string.Join(
            ", ",
            table.Columns.Select(column =>
                replacements.TryGetValue(column.Id, out string? replacement)
                    ? replacement
                    : "undefined"));
        return new EmittedExpression(
            prelude,
            $"{names.TableCreate(table)}({source.Value}, [{values}])");
    }

    private static EmittedExpression EmitTableRowAccess(
        MirTableRowAccessExpression access,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        MirTableDefinition table = catalog.GetTable(access.TableId);
        MirResultType resultType = (MirResultType)access.Type;
        EmittedExpression receiver = EmitExpression(access.Receiver, function, catalog, results, names, flowEnabled);
        EmittedExpression index = EmitExpression(access.Index, function, catalog, results, names, flowEnabled);
        var receiverTemporary = names.NextTemporary("table_receiver");
        var indexTemporary = names.NextTemporary("table_index");
        var resultTemporary = names.NextTemporary("table_row");
        var prelude = new List<EmittedLine>(receiver.Prelude)
        {
            new($"const {receiverTemporary} = {receiver.Value};", 0),
        };
        prelude.AddRange(index.Prelude);
        prelude.Add(new EmittedLine($"const {indexTemporary} = {index.Value};", 0));
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.TableValidator(table)}({receiverTemporary});", 0));
        }
        prelude.Add(new EmittedLine($"const {resultTemporary} = {receiverTemporary}[{names.TableRowReadSlot(table)}]({indexTemporary});", 0));
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.Validator(results.Get(resultType))}({resultTemporary});", 0));
        }
        return new EmittedExpression(prelude, resultTemporary);
    }

    private static EmittedExpression EmitColumnElementAccess(
        MirColumnElementAccessExpression access,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        MirResultType resultType = (MirResultType)access.Type;
        EmittedExpression receiver = EmitExpression(access.Receiver, function, catalog, results, names, flowEnabled);
        EmittedExpression index = EmitExpression(access.Index, function, catalog, results, names, flowEnabled);
        var receiverTemporary = names.NextTemporary("column_receiver");
        var indexTemporary = names.NextTemporary("column_index");
        var resultTemporary = names.NextTemporary("column_element");
        var prelude = new List<EmittedLine>(receiver.Prelude)
        {
            new($"const {receiverTemporary} = {receiver.Value};", 0),
        };
        prelude.AddRange(index.Prelude);
        prelude.Add(new EmittedLine($"const {indexTemporary} = {index.Value};", 0));
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.ColumnValidator}({receiverTemporary});", 0));
        }
        prelude.Add(new EmittedLine($"const {resultTemporary} = {receiverTemporary}[{names.ColumnReadSlot}]({indexTemporary});", 0));
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.Validator(results.Get(resultType))}({resultTemporary});", 0));
        }
        return new EmittedExpression(prelude, resultTemporary);
    }

    private static EmittedExpression EmitTableRowFieldAccess(
        MirTableRowFieldAccessExpression access,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        MirTableDefinition table = catalog.GetTableByRowType(access.RowTypeId);
        MirTableColumnDefinition column = table.Columns.Single(candidate => candidate.Id.Value + ".f" == access.FieldId);
        MirResultType resultType = new(access.Type, new MirNamedType("TableBoundsError"));
        EmittedExpression receiver = EmitExpression(access.Receiver, function, catalog, results, names, flowEnabled);
        var rowTemporary = names.NextTemporary("table_row");
        var tableTemporary = names.NextTemporary("row_table");
        var resultTemporary = names.NextTemporary("row_field");
        var prelude = new List<EmittedLine>(receiver.Prelude)
        {
            new($"const {rowTemporary} = {receiver.Value};", 0),
        };
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.TableRowValidator(table)}({rowTemporary});", 0));
        }
        prelude.Add(new EmittedLine($"const {tableTemporary} = {rowTemporary}[{names.TableRowTableSlot}];", 0));
        prelude.Add(new EmittedLine($"const {resultTemporary} = {tableTemporary}[{names.TableColumnSlot(column)}][{names.ColumnReadSlot}]({rowTemporary}[{names.TableRowIndexSlot}]);", 0));
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.Validator(results.Get(resultType))}({resultTemporary});", 0));
        }
        prelude.Add(new EmittedLine($"if ({resultTemporary}.$tag !== \"ok\") {{ {names.Panic}(); }}", 0));
        return new EmittedExpression(prelude, $"{resultTemporary}.$payload[0]");
    }

    private static EmittedExpression EmitRecordWith(
        MirRecordWithExpression withExpression,
        MirFunction function,
        EnumCatalog catalog,
        ResultCatalog results,
        GeneratedNames names,
        bool flowEnabled)
    {
        MirRecordDefinition record = catalog.GetRecord(withExpression.RecordTypeId);
        EmittedExpression source = EmitExpression(withExpression.Source, function, catalog, results, names, flowEnabled);
        var sourceTemporary = names.NextTemporary("record_source");
        var prelude = new List<EmittedLine>(source.Prelude)
        {
            new($"const {sourceTemporary} = {source.Value};", 0),
        };
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.RecordValidator(record)}({sourceTemporary});", 0));
        }
        var replacementsByField = new Dictionary<MirRecordFieldId, string>();
        foreach (MirRecordFieldValue replacement in withExpression.Replacements)
        {
            EmittedExpression value = EmitExpression(replacement.Value, function, catalog, results, names, flowEnabled);
            prelude.AddRange(value.Prelude);
            var temporary = names.NextTemporary("record_replacement");
            prelude.Add(new EmittedLine($"const {temporary} = {value.Value};", 0));
            replacementsByField.Add(replacement.FieldId, temporary);
        }

        string arguments = string.Join(", ", record.Fields.Select(field =>
            replacementsByField.TryGetValue(field.Id, out string? replacement)
                ? replacement
                : IsProduction(names)
                    ? $"{sourceTemporary}.{ProductionRecordFieldName(record, field)}"
                    : $"{sourceTemporary}[{names.RecordFieldSlot(field)}]"));
        return new EmittedExpression(prelude, $"{RecordConstructionName(record, names)}({arguments})");
    }

    private static EmittedExpression CombineOrdered(
        IReadOnlyList<EmittedExpression> expressions,
        GeneratedNames names,
        Func<IReadOnlyList<string>, string> buildValue)
    {
        int lastPreludeIndex = -1;
        for (int index = 0; index < expressions.Count; index += 1)
        {
            if (expressions[index].Prelude.Count > 0)
            {
                lastPreludeIndex = index;
            }
        }
        if (lastPreludeIndex < 0)
        {
            return EmittedExpression.ValueOnly(buildValue(expressions.Select(expression => expression.Value).ToArray()));
        }

        var prelude = new List<EmittedLine>();
        var values = new List<string>(expressions.Count);
        for (int index = 0; index < expressions.Count; index += 1)
        {
            EmittedExpression expression = expressions[index];
            prelude.AddRange(expression.Prelude);
            if (index < lastPreludeIndex)
            {
                var temporary = names.NextTemporary("ordered");
                prelude.Add(new EmittedLine($"const {temporary} = {expression.Value};", 0));
                values.Add(temporary);
            }
            else
            {
                values.Add(expression.Value);
            }
        }

        return new EmittedExpression(prelude, buildValue(values));
    }

    // Production represents Option<T> as null for None and the bare value for Some(value), but only when
    // no T value can be null itself. This is an allow-list: a payload type qualifies only when its
    // production representation is known never to be null. Anything else (nested Options, void,
    // external or host types, tables) keeps the tagged representation, so a type added later is safe
    // by default and can be opted in once its representation is known.
    internal static bool IsNicheOptionDefinition(MirEnum definition, Func<string, MirEnum?> lookupEnum)
    {
        if (!definition.IsOption || definition.Cases.Count != 2)
        {
            return false;
        }
        MirEnumCase? empty = definition.Cases.SingleOrDefault(candidate => candidate.PayloadFields.Count == 0);
        MirEnumCase? present = definition.Cases.SingleOrDefault(candidate => candidate.PayloadFields.Count == 1);
        if (empty is null || present is null)
        {
            return false;
        }
        return IsNeverNullInProduction(present.PayloadFields[0].Type, lookupEnum);
    }

    private static bool IsNeverNullInProduction(MirType type, Func<string, MirEnum?> lookupEnum)
    {
        switch (type)
        {
            case MirRecordType:
            case MirArrayType:
            case MirMutableArrayType:
            case MirMapType:
            case MirSetType:
            case MirResultType:
            case MirCallableType:
                // Class instances, arrays, Map/Set objects, tagged Result objects and plain functions.
                return true;
            case MirNamedType named:
                if (IsNeverNullScalar(named.Identifier))
                {
                    return true;
                }
                // A user enum is a tagged object, unless it is itself an Option (which may be null).
                MirEnum? enumDefinition = lookupEnum(named.Identifier);
                return enumDefinition is not null && !enumDefinition.IsOption;
            default:
                return false;
        }
    }

    private static bool IsNeverNullScalar(string identifier)
    {
        switch (identifier)
        {
            case "boolean":
            case "int":
            case "long":
            case "float":
            case "number":
            case "string":
                return true;
            default:
                return false;
        }
    }

    private static bool UsesNicheOption(EnumInfo enumInfo, GeneratedNames names)
        => IsProduction(names) && enumInfo.IsNicheOption;

    // The value a switch dispatches on for a value of this enum.
    private static string EnumDiscriminant(EnumInfo enumInfo, string value, GeneratedNames names)
        => UsesNicheOption(enumInfo, names) ? $"({value} === null)" : $"{value}.$tag";

    // The case label that matches EnumDiscriminant for one case.
    private static string EnumCaseLabel(EnumInfo enumInfo, string caseName, GeneratedNames names)
    {
        if (!UsesNicheOption(enumInfo, names))
        {
            return JavaScriptLiteralWriter.WriteString(caseName);
        }
        MirEnumCase enumCase = enumInfo.Definition.Cases.Single(candidate => candidate.Name == caseName);
        return enumCase.PayloadFields.Count == 0 ? "true" : "false";
    }

    private static string EnumPayloadAccess(EnumInfo enumInfo, string value, int index, GeneratedNames names)
    {
        if (UsesNicheOption(enumInfo, names))
        {
            return value;
        }
        return IsProduction(names) ? $"{value}.{ProductionEnumPayloadName(index)}" : $"{value}.$payload[{index}]";
    }

    // The case name as a string, for code that records which case a value is.
    private static string EnumTagName(EnumInfo enumInfo, string value, GeneratedNames names)
    {
        if (!UsesNicheOption(enumInfo, names))
        {
            return $"{value}.$tag";
        }
        string empty = enumInfo.Definition.Cases.Single(candidate => candidate.PayloadFields.Count == 0).Name;
        string present = enumInfo.Definition.Cases.Single(candidate => candidate.PayloadFields.Count == 1).Name;
        return $"({value} === null ? {JavaScriptLiteralWriter.WriteString(empty)} : {JavaScriptLiteralWriter.WriteString(present)})";
    }

    private static string EmitProductionEnumConstruction(
        EnumInfo enumInfo,
        MirEnumCase enumCase,
        GeneratedNames names,
        IReadOnlyList<string> payloads)
    {
        if (enumInfo.IsNicheOption)
        {
            return enumCase.PayloadFields.Count == 0 ? "null" : payloads[0];
        }
        if (enumCase.PayloadFields.Count == 0)
        {
            return ProductionEnumSingletonName(names, enumInfo, enumCase);
        }

        string properties = string.Join(", ", payloads.Select((value, index) => $"{ProductionEnumPayloadName(index)}: {value}"));
        return $"{{ $type: {names.TypeToken(enumInfo)}, $tag: {JavaScriptLiteralWriter.WriteString(enumCase.Name)}, {properties} }}";
    }

    private static EmittedExpression EmitEnumValueExpression(MirEnumValueExpression value, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EnumInfo enumInfo = catalog.GetEnum(value.EnumName);
        MirEnumCase enumCase = enumInfo.Definition.Cases.Single(candidate => candidate.Name == value.CaseName);
        var payloads = value.Arguments.Select(argument => EmitExpression(argument, function, catalog, results, names, flowEnabled)).ToList();
        return CombineOrdered(
            payloads,
            names,
            values => ModuleFactoryEmission.Value
                ? $"{GetEnumFactoryName(enumInfo.Definition.Name, value.CaseName)}({string.Join(", ", values)})"
                : IsProduction(names)
                    ? EmitProductionEnumConstruction(enumInfo, enumCase, names, values)
                : $"{names.MakeValue}({names.TypeToken(enumInfo)}, {JavaScriptLiteralWriter.WriteString(value.CaseName)}, [{string.Join(", ", values)}])");
    }

    // A match in expression position becomes a switch that assigns a temporary in the enclosing
    // statement's prelude. It never allocates a closure: an immediately invoked arrow per evaluation
    // cost about half the run time of recursive matches on Node.
    private static EmittedExpression EmitEnumMatchExpression(MirMatchExpression match, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        return EmitStructuredEnumMatch(match, function, catalog, results, names, flowEnabled);
    }

    private static EmittedExpression EmitResultConstruction(MirExpression payload, MirResultType type, string tag, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EmittedExpression emittedPayload = EmitExpression(payload, function, catalog, results, names, flowEnabled);
        return new EmittedExpression(emittedPayload.Prelude, $"{names.MakeValue}({names.TypeToken(results.Get(type))}, \"{tag}\", [{emittedPayload.Value}])");
    }

    private static EmittedExpression EmitPropagation(MirPropagateExpression propagation, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        if (propagation.Operand.Type is not MirResultType operandResult)
        {
            throw new InvalidOperationException("Validated JavaScript emission received an unsupported Result propagation target.");
        }

        EmittedExpression operand = EmitExpression(propagation.Operand, function, catalog, results, names, flowEnabled);
        var temporary = names.NextTemporary("propagate");
        var prelude = new List<EmittedLine>(operand.Prelude)
        {
            new($"const {temporary} = {operand.Value};", 0),
            new($"{names.Validator(results.Get(operandResult))}({temporary});", 0),
            new($"if ({temporary}.$tag === \"err\") {{", 0),
            new(EmitPropagationReturn(propagation.Target, function, results, names, temporary, flowEnabled), 1),
            new("}", 0),
        };
        return new EmittedExpression(prelude, $"{temporary}.$payload[0]");
    }

    private static string EmitPropagationReturn(MirPropagationTarget target, MirFunction function, ResultCatalog results, GeneratedNames names, string temporary, bool flowEnabled)
    {
        if (flowEnabled)
        {
            return target switch
            {
                MirPropagationTarget.FunctionReturn => $"return {names.FlowToFunction}({temporary}.$payload[0]);",
                MirPropagationTarget.LexicalExcept lexical => $"return {names.FlowToHandler}({lexical.HandlerId.Value}, {temporary}.$payload[0]);",
                _ => throw new InvalidOperationException("Validated JavaScript emission received an unknown propagation target."),
            };
        }

        if (target is not MirPropagationTarget.FunctionReturn || function.ReturnType is not MirResultType functionResult)
        {
            throw new InvalidOperationException("Validated JavaScript emission received a lexical propagation outside a flow function.");
        }

        return $"return {names.MakeValue}({names.TypeToken(results.Get(functionResult))}, \"err\", [{temporary}.$payload[0]]);";
    }

    private static EmittedExpression EmitTryExcept(MirTryExpression tryExpression, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        if (!flowEnabled)
        {
            throw new InvalidOperationException("Validated JavaScript emission received a try/except expression outside a flow function.");
        }

        var protectedFlow = names.NextTemporary("try_protected");
        var handlerFlow = names.NextTemporary("try_handler");
        var value = names.NextTemporary("try_value");
        string error = JavaScriptIdentifierEncoder.Encode(tryExpression.HandlerBinding.Name);
        var prelude = new List<EmittedLine>
        {
            new($"const {protectedFlow} = (() => {{", 0),
        };
        prelude.AddRange(EmitValueBlock(tryExpression.Protected, function, catalog, results, names).Select(line => line.OffsetBy(1)));
        prelude.Add(new EmittedLine("})();", 0));
        prelude.Add(new EmittedLine($"{names.ValidateFlow}({protectedFlow});", 0));
        prelude.Add(new EmittedLine($"let {value};", 0));
        prelude.Add(new EmittedLine($"if ({protectedFlow}.$kind === \"handler\" && {protectedFlow}.$handler === {tryExpression.HandlerId.Value}) {{", 0));
        prelude.Add(new EmittedLine($"const {error} = {protectedFlow}.$error;", 1));
        prelude.Add(new EmittedLine($"const {handlerFlow} = (() => {{", 1));
        prelude.AddRange(EmitValueBlock(tryExpression.Handler, function, catalog, results, names).Select(line => line.OffsetBy(2)));
        prelude.Add(new EmittedLine("})();", 1));
        prelude.Add(new EmittedLine($"{names.ValidateFlow}({handlerFlow});", 1));
        prelude.Add(new EmittedLine($"if ({handlerFlow}.$kind !== \"value\") {{", 1));
        prelude.Add(new EmittedLine($"return {handlerFlow};", 2));
        prelude.Add(new EmittedLine("}", 1));
        prelude.Add(new EmittedLine($"{value} = {handlerFlow}.$value;", 1));
        prelude.Add(new EmittedLine($"}} else if ({protectedFlow}.$kind === \"value\") {{", 0));
        prelude.Add(new EmittedLine($"{value} = {protectedFlow}.$value;", 1));
        prelude.Add(new EmittedLine("} else {", 0));
        prelude.Add(new EmittedLine($"return {protectedFlow};", 1));
        prelude.Add(new EmittedLine("}", 0));
        return new EmittedExpression(prelude, value);
    }

    private static IReadOnlyList<EmittedLine> EmitValueBlock(MirValueBlock block, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names)
    {
        var lines = new List<EmittedLine>();
        foreach (MirStatement statement in block.PrefixStatements)
        {
            switch (statement)
            {
                case MirVariableDeclarationStatement declaration:
                    EmittedExpression initializer = EmitExpression(declaration.Initializer, function, catalog, results, names, flowEnabled: true);
                    lines.AddRange(initializer.Prelude);
                    string declarationKeyword = declaration.Local.IsReadOnly ? "const" : "let";
                    lines.Add(new EmittedLine($"{declarationKeyword} {JavaScriptIdentifierEncoder.Encode(declaration.Local.Name)} = {initializer.Value};", 0));
                    break;
                case MirExpressionStatement expression:
                    EmittedExpression emitted = EmitDiscardedExpression(expression.Expression, function, catalog, results, names, flowEnabled: true);
                    lines.AddRange(emitted.Prelude);
                    lines.Add(new EmittedLine($"{emitted.Value};", 0));
                    break;
                default:
                    throw new InvalidOperationException("Validated JavaScript emission received an unsupported try value block statement.");
            }
        }

        EmittedExpression value = EmitExpression(block.ValueExpression, function, catalog, results, names, flowEnabled: true);
        lines.AddRange(value.Prelude);
        lines.Add(new EmittedLine($"return {names.FlowValue}({value.Value});", 0));
        return lines;
    }

    private static EmittedExpression EmitUnwrap(MirUnwrapExpression unwrap, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        MirResultType resultType = unwrap.ResultType;
        EmittedExpression operand = EmitExpression(unwrap.Operand, function, catalog, results, names, flowEnabled);
        var temporary = names.NextTemporary("unwrap");
        var prelude = new List<EmittedLine>(operand.Prelude)
        {
            new($"const {temporary} = {operand.Value};", 0),
            new($"{names.Validator(results.Get(resultType))}({temporary});", 0),
            new($"if ({temporary}.$tag === \"err\") {{", 0),
            new($"{names.UnwrapPanic}({temporary}.$payload[0]);", 1),
            new("}", 0),
        };
        return new EmittedExpression(prelude, $"{temporary}.$payload[0]");
    }

    private static EmittedExpression EmitResultMatchExpression(MirResultMatchExpression match, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        MirResultType resultType = (MirResultType)match.Scrutinee.Type;
        EmittedExpression scrutinee = EmitExpression(match.Scrutinee, function, catalog, results, names, flowEnabled);
        EmittedExpression ok = EmitExpression(match.OkExpression, function, catalog, results, names, flowEnabled);
        EmittedExpression err = EmitExpression(match.ErrExpression, function, catalog, results, names, flowEnabled);
        var scrutineeTemporary = names.NextTemporary("result_match");
        var valueTemporary = names.NextTemporary("result_value");
        string okBinding = JavaScriptIdentifierEncoder.Encode(match.OkBinding.Name);
        string errBinding = JavaScriptIdentifierEncoder.Encode(match.ErrBinding.Name);
        var prelude = new List<EmittedLine>(scrutinee.Prelude)
        {
            new($"const {scrutineeTemporary} = {scrutinee.Value};", 0),
            new($"{names.Validator(results.Get(resultType))}({scrutineeTemporary});", 0),
            new($"let {valueTemporary};", 0),
            new($"switch ({scrutineeTemporary}.$tag) {{", 0),
            new("case \"ok\": {", 1),
            new($"const {okBinding} = {scrutineeTemporary}.$payload[0];", 2),
        };
        prelude.AddRange(ok.Prelude.Select(line => line.OffsetBy(2)));
        prelude.Add(new EmittedLine($"{valueTemporary} = {ok.Value};", 2));
        prelude.Add(new EmittedLine("break;", 2));
        prelude.Add(new EmittedLine("}", 1));
        prelude.Add(new EmittedLine("case \"err\": {", 1));
        prelude.Add(new EmittedLine($"const {errBinding} = {scrutineeTemporary}.$payload[0];", 2));
        prelude.AddRange(err.Prelude.Select(line => line.OffsetBy(2)));
        prelude.Add(new EmittedLine($"{valueTemporary} = {err.Value};", 2));
        prelude.Add(new EmittedLine("break;", 2));
        prelude.Add(new EmittedLine("}", 1));
        prelude.Add(new EmittedLine("default:", 1));
        prelude.Add(new EmittedLine($"{names.Panic}();", 2));
        prelude.Add(new EmittedLine("}", 0));
        return new EmittedExpression(prelude, valueTemporary);
    }

    private static EmittedExpression EmitIfExpression(MirIfExpression conditional, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        if (IsProduction(names) && conditional.Condition is MirLiteralExpression { Value: bool selected })
        {
            MirExpression branch = selected ? conditional.ThenExpression : conditional.ElseExpression;
            return EmitExpression(branch, function, catalog, results, names, flowEnabled);
        }

        EmittedExpression condition = EmitExpression(conditional.Condition, function, catalog, results, names, flowEnabled);
        EmittedExpression thenExpression = EmitExpression(conditional.ThenExpression, function, catalog, results, names, flowEnabled);
        EmittedExpression elseExpression = EmitExpression(conditional.ElseExpression, function, catalog, results, names, flowEnabled);
        if (thenExpression.Prelude.Count == 0 && elseExpression.Prelude.Count == 0)
        {
            return new EmittedExpression(condition.Prelude, $"({condition.Value} ? {thenExpression.Value} : {elseExpression.Value})");
        }

        var valueTemporary = names.NextTemporary("if_value");
        var prelude = new List<EmittedLine>(condition.Prelude)
        {
            new($"let {valueTemporary};", 0),
            new($"if ({condition.Value}) {{", 0),
        };
        prelude.AddRange(thenExpression.Prelude.Select(line => line.OffsetBy(1)));
        prelude.Add(new EmittedLine($"{valueTemporary} = {thenExpression.Value};", 1));
        prelude.Add(new EmittedLine("} else {", 0));
        prelude.AddRange(elseExpression.Prelude.Select(line => line.OffsetBy(1)));
        prelude.Add(new EmittedLine($"{valueTemporary} = {elseExpression.Value};", 1));
        prelude.Add(new EmittedLine("}", 0));
        return new EmittedExpression(prelude, valueTemporary);
    }

    private static EmittedExpression EmitStructuredEnumMatch(MirMatchExpression match, MirFunction function, EnumCatalog catalog, ResultCatalog results, GeneratedNames names, bool flowEnabled)
    {
        EnumInfo enumInfo = catalog.GetEnum(match.Scrutinee.Type.Identifier);
        EmittedExpression scrutinee = EmitExpression(match.Scrutinee, function, catalog, results, names, flowEnabled);
        var scrutineeTemporary = names.NextTemporary("match");
        var valueTemporary = names.NextTemporary("match_value");
        var prelude = new List<EmittedLine>(scrutinee.Prelude)
        {
            new($"const {scrutineeTemporary} = {scrutinee.Value};", 0),
        };
        if (!IsProduction(names))
        {
            prelude.Add(new EmittedLine($"{names.Validator(enumInfo)}({scrutineeTemporary});", 0));
        }
        prelude.Add(new EmittedLine($"let {valueTemporary};", 0));
        prelude.Add(new EmittedLine($"switch ({EnumDiscriminant(enumInfo, scrutineeTemporary, names)}) {{", 0));
        foreach (MirMatchArm arm in match.Arms)
        {
            EmittedExpression armExpression = EmitExpression(arm.Expression, function, catalog, results, names, flowEnabled);
            prelude.Add(new EmittedLine($"case {EnumCaseLabel(enumInfo, arm.CaseName, names)}:", 1));
            prelude.Add(new EmittedLine("{", 1));
            for (int index = 0; index < arm.PayloadBindings.Count; index += 1)
            {
                string payload = EnumPayloadAccess(enumInfo, scrutineeTemporary, index, names);
                prelude.Add(new EmittedLine($"const {JavaScriptIdentifierEncoder.Encode(arm.PayloadBindings[index].Name)} = {payload};", 2));
            }
            prelude.AddRange(armExpression.Prelude.Select(line => line.OffsetBy(2)));
            prelude.Add(new EmittedLine($"{valueTemporary} = {armExpression.Value};", 2));
            prelude.Add(new EmittedLine("break;", 2));
            prelude.Add(new EmittedLine("}", 1));
        }
        prelude.Add(new EmittedLine("default:", 1));
        prelude.Add(new EmittedLine($"{names.Panic}();", 2));
        prelude.Add(new EmittedLine("}", 0));
        return new EmittedExpression(prelude, valueTemporary);
    }

    private static bool ContainsControlFlow(MirExpression expression)
    {
        return expression switch
        {
            MirPropagateExpression or MirUnwrapExpression or MirResultMatchExpression or MirTryExpression
                or MirTableWithRowExpression or MirTableChangesExpression or MirTableRecalculationExpression or MirTableSummaryExpression => true,
            MirUnaryExpression unary => ContainsControlFlow(unary.Operand),
            MirRecordConstructionExpression or MirRecordFieldAccessExpression or MirRecordWithExpression or MirTableWithExpression => true,
            MirTextDocumentExpression document => document.Slots.Any(slot => ContainsControlFlow(slot.Expression)),
            MirReactElementExpression element => ContainsControlFlow(element.ElementType)
                || element.Properties.Any(property => ContainsControlFlow(property.Value))
                || element.Children.Any(ContainsControlFlow),
            MirTableColumnAccessExpression or MirTableRowAccessExpression or MirColumnElementAccessExpression or MirTableRowFieldAccessExpression => true,
            MirBinaryExpression binary => ContainsControlFlow(binary.Left) || ContainsControlFlow(binary.Right),
            MirCallExpression call => call.Arguments.Any(ContainsControlFlow),
            MirAssignmentExpression assignment => ContainsControlFlow(assignment.Expression),
            MirEnumValueExpression value => value.Arguments.Any(ContainsControlFlow),
            MirMatchExpression match => ContainsControlFlow(match.Scrutinee) || match.Arms.Any(arm => ContainsControlFlow(arm.Expression)),
            MirIfExpression conditional => ContainsControlFlow(conditional.Condition) || ContainsControlFlow(conditional.ThenExpression) || ContainsControlFlow(conditional.ElseExpression),
            MirOkExpression ok => ContainsControlFlow(ok.Payload),
            MirErrExpression err => ContainsControlFlow(err.Payload),
            MirTsonEncodeExpression encode => ContainsControlFlow(encode.Operand),
            _ => false,
        };
    }

    private static bool ProgramUsesTryExcept(MirProgram program)
        => program.Functions.Any(FunctionUsesTryExcept);

    private static bool FunctionUsesTryExcept(MirFunction function)
        => function.Body.Any(StatementUsesTryExcept);

    private static bool StatementUsesTryExcept(MirStatement statement)
        => statement switch
        {
            MirVariableDeclarationStatement declaration => ExpressionUsesTryExcept(declaration.Initializer),
            MirExpressionStatement expression => ExpressionUsesTryExcept(expression.Expression),
            MirReturnStatement { Expression: not null } returned => ExpressionUsesTryExcept(returned.Expression),
            MirIfStatement conditional => ExpressionUsesTryExcept(conditional.Condition) || conditional.ThenStatements.Any(StatementUsesTryExcept) || (conditional.ElseStatements?.Any(StatementUsesTryExcept) ?? false),
            MirWhileStatement loop => ExpressionUsesTryExcept(loop.Condition) || loop.BodyStatements.Any(StatementUsesTryExcept),
            MirForStatement loop => (loop.Initializer is not null && StatementUsesTryExcept(loop.Initializer)) || (loop.Condition is not null && ExpressionUsesTryExcept(loop.Condition)) || (loop.Increment is not null && ExpressionUsesTryExcept(loop.Increment)) || loop.BodyStatements.Any(StatementUsesTryExcept),
            _ => false,
        };

    private static bool ExpressionUsesTryExcept(MirExpression expression)
        => expression switch
        {
            MirTextDocumentExpression document => document.Slots.Any(slot => ExpressionUsesTryExcept(slot.Expression)),
        MirArrayLengthExpression length => ExpressionUsesTryExcept(length.Receiver),
        MirArrayElementAccessExpression access => ExpressionUsesTryExcept(access.Receiver) || ExpressionUsesTryExcept(access.Index),
        MirTableChangesExpression update => update.Children.Any(ExpressionUsesTryExcept),
        MirTableWithRowExpression update => update.Children.Any(ExpressionUsesTryExcept),
        MirTableRecalculationExpression recalculation => recalculation.Inputs.Any(input => ExpressionUsesTryExcept(input.Value)),
        MirTableSummaryExpression summary => ExpressionUsesTryExcept(summary.Source),
        MirTableAggregateExpression aggregate => ExpressionUsesTryExcept(aggregate.Receiver),
        MirTableRowsExpression rows => ExpressionUsesTryExcept(rows.Table),
        MirTableWhereExpression where => ExpressionUsesTryExcept(where.Source) || where.Predicates.Any(ExpressionUsesTryExcept),
        MirTableSelectExpression select => ExpressionUsesTryExcept(select.Source) || ExpressionUsesTryExcept(select.Projector),
            MirTryExpression => true,
            MirBinaryExpression binary => ExpressionUsesTryExcept(binary.Left) || ExpressionUsesTryExcept(binary.Right),
            MirCallExpression call => call.Arguments.Any(ExpressionUsesTryExcept),
            MirAssignmentExpression assignment => ExpressionUsesTryExcept(assignment.Expression),
            MirArrayExpression array => array.Elements.Any(ExpressionUsesTryExcept),
            MirRecordConstructionExpression construction => construction.Initializers.Any(initializer => ExpressionUsesTryExcept(initializer.Value)),
            MirRecordFieldAccessExpression access => ExpressionUsesTryExcept(access.Receiver),
            MirTableColumnAccessExpression access => ExpressionUsesTryExcept(access.Receiver),
            MirTableRowAccessExpression access => ExpressionUsesTryExcept(access.Receiver) || ExpressionUsesTryExcept(access.Index),
            MirColumnElementAccessExpression access => ExpressionUsesTryExcept(access.Receiver) || ExpressionUsesTryExcept(access.Index),
            MirTableRowFieldAccessExpression access => ExpressionUsesTryExcept(access.Receiver),
            MirTableWithExpression withExpression => ExpressionUsesTryExcept(withExpression.Source) || withExpression.Replacements.Any(replacement => ExpressionUsesTryExcept(replacement.Value)),
            MirRecordWithExpression withExpression => ExpressionUsesTryExcept(withExpression.Source) || withExpression.Replacements.Any(replacement => ExpressionUsesTryExcept(replacement.Value)),
            MirEnumValueExpression value => value.Arguments.Any(ExpressionUsesTryExcept),
            MirMatchExpression match => ExpressionUsesTryExcept(match.Scrutinee) || match.Arms.Any(arm => ExpressionUsesTryExcept(arm.Expression)),
            MirResultMatchExpression match => ExpressionUsesTryExcept(match.Scrutinee) || ExpressionUsesTryExcept(match.OkExpression) || ExpressionUsesTryExcept(match.ErrExpression),
            MirIfExpression conditional => ExpressionUsesTryExcept(conditional.Condition) || ExpressionUsesTryExcept(conditional.ThenExpression) || ExpressionUsesTryExcept(conditional.ElseExpression),
            MirOkExpression ok => ExpressionUsesTryExcept(ok.Payload),
            MirErrExpression err => ExpressionUsesTryExcept(err.Payload),
            MirPropagateExpression propagation => ExpressionUsesTryExcept(propagation.Operand),
            MirUnaryExpression unary => ExpressionUsesTryExcept(unary.Operand),
            MirUnwrapExpression unwrap => ExpressionUsesTryExcept(unwrap.Operand),
            MirTsonEncodeExpression encode => ExpressionUsesTryExcept(encode.Operand),
            _ => false,
        };

    private static bool ProgramUsesUnwrap(MirProgram program)
        => program.Functions.Any(function => function.Body.Any(StatementUsesUnwrap));

    private static bool ProgramUsesTsonTransport(MirProgram program)
        => program.Functions.Any(function => function.Body.Any(StatementUsesTsonTransport));

    private static bool StatementUsesTsonTransport(MirStatement statement)
        => statement switch
        {
            MirVariableDeclarationStatement declaration => ExpressionUsesTsonTransport(declaration.Initializer),
            MirExpressionStatement expression => ExpressionUsesTsonTransport(expression.Expression),
            MirReturnStatement { Expression: not null } returned => ExpressionUsesTsonTransport(returned.Expression),
            MirIfStatement conditional => ExpressionUsesTsonTransport(conditional.Condition)
                || conditional.ThenStatements.Any(StatementUsesTsonTransport)
                || (conditional.ElseStatements?.Any(StatementUsesTsonTransport) ?? false),
            _ => false,
        };

    private static bool ExpressionUsesTsonTransport(MirExpression expression)
        => expression switch
        {
            MirTextDocumentExpression document => document.Slots.Any(slot => ExpressionUsesTsonTransport(slot.Expression)),
            MirTsonTransportExpression => true,
            MirNpmCallExpression => false,
            MirAwaitExpression awaited => ExpressionUsesTsonTransport(awaited.Operand),
            MirAssignmentExpression assignment => ExpressionUsesTsonTransport(assignment.Expression),
            MirUnaryExpression unary => ExpressionUsesTsonTransport(unary.Operand),
            MirBinaryExpression binary => ExpressionUsesTsonTransport(binary.Left) || ExpressionUsesTsonTransport(binary.Right),
            MirCallExpression call => call.Arguments.Any(ExpressionUsesTsonTransport),
            MirRecordConstructionExpression record => record.Initializers.Any(value => ExpressionUsesTsonTransport(value.Value)),
            MirRecordFieldAccessExpression access => ExpressionUsesTsonTransport(access.Receiver),
            MirTsonEncodeExpression encode => ExpressionUsesTsonTransport(encode.Operand),
            _ => false,
        };

    private static bool StatementUsesUnwrap(MirStatement statement)
        => statement switch
        {
            MirVariableDeclarationStatement declaration => ExpressionUsesUnwrap(declaration.Initializer),
            MirExpressionStatement expression => ExpressionUsesUnwrap(expression.Expression),
            MirReturnStatement { Expression: not null } returnStatement => ExpressionUsesUnwrap(returnStatement.Expression),
            MirIfStatement conditional => ExpressionUsesUnwrap(conditional.Condition) || conditional.ThenStatements.Any(StatementUsesUnwrap) || (conditional.ElseStatements?.Any(StatementUsesUnwrap) ?? false),
            MirWhileStatement loop => ExpressionUsesUnwrap(loop.Condition) || loop.BodyStatements.Any(StatementUsesUnwrap),
            MirForStatement loop => (loop.Initializer is not null && StatementUsesUnwrap(loop.Initializer)) || (loop.Condition is not null && ExpressionUsesUnwrap(loop.Condition)) || (loop.Increment is not null && ExpressionUsesUnwrap(loop.Increment)) || loop.BodyStatements.Any(StatementUsesUnwrap),
            _ => false,
        };

    private static bool ExpressionUsesUnwrap(MirExpression expression)
        => expression switch
        {
            MirTextDocumentExpression document => document.Slots.Any(slot => ExpressionUsesUnwrap(slot.Expression)),
        MirArrayLengthExpression length => ExpressionUsesUnwrap(length.Receiver),
        MirArrayElementAccessExpression access => ExpressionUsesUnwrap(access.Receiver) || ExpressionUsesUnwrap(access.Index),
        MirTableChangesExpression update => update.Children.Any(ExpressionUsesUnwrap),
        MirTableWithRowExpression update => update.Children.Any(ExpressionUsesUnwrap),
        MirTableRecalculationExpression recalculation => recalculation.Inputs.Any(input => ExpressionUsesUnwrap(input.Value)),
        MirTableSummaryExpression summary => ExpressionUsesUnwrap(summary.Source),
        MirTableAggregateExpression aggregate => ExpressionUsesUnwrap(aggregate.Receiver),
        MirTableRowsExpression rows => ExpressionUsesUnwrap(rows.Table),
        MirTableWhereExpression where => ExpressionUsesUnwrap(where.Source) || where.Predicates.Any(ExpressionUsesUnwrap),
        MirTableSelectExpression select => ExpressionUsesUnwrap(select.Source) || ExpressionUsesUnwrap(select.Projector),
            MirUnwrapExpression => true,
            MirBinaryExpression binary => ExpressionUsesUnwrap(binary.Left) || ExpressionUsesUnwrap(binary.Right),
            MirCallExpression call => call.Arguments.Any(ExpressionUsesUnwrap),
            MirAssignmentExpression assignment => ExpressionUsesUnwrap(assignment.Expression),
            MirArrayExpression array => array.Elements.Any(ExpressionUsesUnwrap),
            MirRecordConstructionExpression construction => construction.Initializers.Any(initializer => ExpressionUsesUnwrap(initializer.Value)),
            MirRecordFieldAccessExpression access => ExpressionUsesUnwrap(access.Receiver),
            MirTableColumnAccessExpression access => ExpressionUsesUnwrap(access.Receiver),
            MirTableRowAccessExpression access => ExpressionUsesUnwrap(access.Receiver) || ExpressionUsesUnwrap(access.Index),
            MirColumnElementAccessExpression access => ExpressionUsesUnwrap(access.Receiver) || ExpressionUsesUnwrap(access.Index),
            MirTableRowFieldAccessExpression access => ExpressionUsesUnwrap(access.Receiver),
            MirTableWithExpression withExpression => ExpressionUsesUnwrap(withExpression.Source) || withExpression.Replacements.Any(replacement => ExpressionUsesUnwrap(replacement.Value)),
            MirRecordWithExpression withExpression => ExpressionUsesUnwrap(withExpression.Source) || withExpression.Replacements.Any(replacement => ExpressionUsesUnwrap(replacement.Value)),
            MirEnumValueExpression value => value.Arguments.Any(ExpressionUsesUnwrap),
            MirMatchExpression match => ExpressionUsesUnwrap(match.Scrutinee) || match.Arms.Any(arm => ExpressionUsesUnwrap(arm.Expression)),
            MirResultMatchExpression match => ExpressionUsesUnwrap(match.Scrutinee) || ExpressionUsesUnwrap(match.OkExpression) || ExpressionUsesUnwrap(match.ErrExpression),
            MirIfExpression conditional => ExpressionUsesUnwrap(conditional.Condition) || ExpressionUsesUnwrap(conditional.ThenExpression) || ExpressionUsesUnwrap(conditional.ElseExpression),
            MirOkExpression ok => ExpressionUsesUnwrap(ok.Payload),
            MirErrExpression err => ExpressionUsesUnwrap(err.Payload),
            MirPropagateExpression propagation => ExpressionUsesUnwrap(propagation.Operand),
            MirUnaryExpression unary => ExpressionUsesUnwrap(unary.Operand),
            MirTryExpression tryExpression => ValueBlockUsesUnwrap(tryExpression.Protected) || ValueBlockUsesUnwrap(tryExpression.Handler),
            MirTsonEncodeExpression encode => ExpressionUsesUnwrap(encode.Operand),
            _ => false,
        };

    private static bool ValueBlockUsesUnwrap(MirValueBlock block)
        => block.PrefixStatements.Any(StatementUsesUnwrap) || ExpressionUsesUnwrap(block.ValueExpression);

    private static void WritePrelude(JavaScriptTextWriter writer, IReadOnlyList<EmittedLine> prelude)
    {
        foreach (EmittedLine line in prelude)
        {
            for (int index = 0; index < line.Indent; index += 1)
            {
                writer.Indent();
            }
            writer.WriteLine(line.Text);
            for (int index = 0; index < line.Indent; index += 1)
            {
                writer.Unindent();
            }
        }
    }

    private static string MapBinaryOperator(string @operator)
    {
        return @operator switch
        {
            "==" => "===",
            "!=" => "!==",
            _ => @operator,
        };
    }

    private sealed record EmittedLine(string Text, int Indent)
    {
        public EmittedLine OffsetBy(int amount) => new(Text, Indent + amount);
    }

    private sealed class EmittedExpression(IReadOnlyList<EmittedLine> prelude, string value)
    {
        public IReadOnlyList<EmittedLine> Prelude { get; } = prelude;

        public string Value { get; } = value;

        public static EmittedExpression ValueOnly(string value) => new([], value);
    }

    private sealed class EnumCatalog
    {
        private readonly Dictionary<string, bool> recursive = new(StringComparer.Ordinal);

        private readonly Dictionary<string, EnumInfo> byName = new(StringComparer.Ordinal);
        private readonly Dictionary<MirRecordTypeId, MirRecordDefinition> recordsById = [];
        private readonly Dictionary<MirTableId, MirTableDefinition> tablesById = [];
        private readonly Dictionary<MirTableColumnId, MirTableColumnDefinition> columnsById = [];
        private readonly Dictionary<string, MirTableDefinition> tablesByRowType = new(StringComparer.Ordinal);

        public EnumCatalog(IReadOnlyList<MirEnum> enums, IReadOnlyList<MirRecordDefinition> records, IReadOnlyList<MirTableDefinition> tables, List<JavaScriptDiagnostic> diagnostics)
        {
            var values = new List<EnumInfo>(enums.Count);
            for (int index = 0; index < enums.Count; index += 1)
            {
                var info = new EnumInfo(enums[index], index);
                values.Add(info);
                if (!byName.TryAdd(enums[index].Name, info))
                {
                    AddInvalid(diagnostics, $"duplicate enum '{enums[index].Name}'");
                }
            }

            Enums = values;
            foreach (EnumInfo info in values)
            {
                info.IsNicheOption = IsNicheOptionDefinition(info.Definition, name => byName.TryGetValue(name, out EnumInfo? found) ? found.Definition : null);
            }
            Records = records;
            foreach (MirRecordDefinition record in records)
            {
                recordsById.TryAdd(record.Id, record);
            }

            Tables = tables;
            foreach (MirTableDefinition table in tables)
            {
                tablesById.TryAdd(table.Id, table);
                tablesByRowType.TryAdd(table.RowTypeId, table);
                foreach (MirTableColumnDefinition column in table.Columns)
                {
                    columnsById.TryAdd(column.Id, column);
                }
            }
        }

        public IReadOnlyList<EnumInfo> Enums { get; }

        public IReadOnlyList<MirRecordDefinition> Records { get; }

        public IReadOnlyList<MirTableDefinition> Tables { get; }

        public bool ContainsEnum(string name) => byName.ContainsKey(name);

        public bool TryGetEnum(string name, out EnumInfo enumInfo) => byName.TryGetValue(name, out enumInfo!);

        public EnumInfo GetEnum(string name) => byName[name];

        public bool ContainsRecord(MirRecordTypeId id) => recordsById.ContainsKey(id);

        public bool TryGetRecord(MirRecordTypeId id, out MirRecordDefinition definition) => recordsById.TryGetValue(id, out definition!);

        public MirRecordDefinition GetRecord(MirRecordTypeId id) => recordsById[id];

        public bool ContainsTable(MirTableId id) => tablesById.ContainsKey(id);

        public bool ContainsRow(string rowTypeId) => tablesByRowType.ContainsKey(rowTypeId);

        public MirTableDefinition GetTable(MirTableId id) => tablesById[id];

        public MirTableDefinition GetTableByRowType(string rowTypeId) => tablesByRowType[rowTypeId];

        public MirTableColumnDefinition GetTableColumn(MirTableColumnId id) => columnsById[id];

        public void ValidateDefinitions(List<JavaScriptDiagnostic> diagnostics)
        {
            foreach (MirRecordDefinition record in Records)
            {
                foreach (MirRecordFieldDefinition field in record.Fields)
                {
                    ValidateValueType(field.Type, $"field '{record.Name}.{field.Name}'", this, diagnostics, allowVoid: false);
                }
            }

            foreach (MirTableDefinition table in Tables)
            {
                foreach (MirTableColumnDefinition column in table.Columns)
                {
                    ValidateValueType(column.ElementType, $"column '{table.Name}.{column.Name}'", this, diagnostics, allowVoid: false);
                }
            }

            foreach (EnumInfo enumInfo in Enums)
            {
                if (enumInfo.Definition.Cases.Count == 0)
                {
                    AddInvalid(diagnostics, $"enum '{enumInfo.Definition.Name}' has no cases");
                }

                foreach (MirEnumCase enumCase in enumInfo.Definition.Cases)
                {
                    if (!enumInfo.TryGetCase(enumCase.Name, out MirEnumCase resolvedCase) || !ReferenceEquals(resolvedCase, enumCase))
                    {
                        AddInvalid(diagnostics, $"duplicate case '{enumInfo.Definition.Name}.{enumCase.Name}'");
                    }

                    foreach (MirEnumPayloadField field in enumCase.PayloadFields)
                    {
                        ValidateValueType(field.Type, $"payload '{field.Name}' of enum case '{enumInfo.Definition.Name}.{enumCase.Name}'", this, diagnostics, allowVoid: false);
                    }
                }
            }

        }

        // A recursive type reaches itself through enum payloads, record fields or Result payloads
        // (Tree -> Node(Tree, Tree), or TreeNode -> Option<TreeNode> -> TreeNode). Validators check a
        // recursive value by brand only; each value is checked in full when it is itself matched,
        // read or encoded, so validation stays O(1) per node instead of O(subtree) per use.
        public bool IsRecursive(EnumInfo enumInfo) => IsRecursiveNode("enum:" + enumInfo.Definition.Name);

        public bool IsRecursive(MirRecordDefinition record) => IsRecursiveNode(RecordNode(record.Id));

        private static string RecordNode(MirRecordTypeId id) => "record:" + id;

        private bool IsRecursiveNode(string node)
        {
            if (!recursive.TryGetValue(node, out bool isRecursive))
            {
                isRecursive = Reaches(node, node, new HashSet<string>(StringComparer.Ordinal));
                recursive[node] = isRecursive;
            }
            return isRecursive;
        }

        private bool Reaches(string current, string target, HashSet<string> visited)
        {
            foreach (string next in Successors(current))
            {
                if (next == target)
                {
                    return true;
                }
                if (visited.Add(next) && Reaches(next, target, visited))
                {
                    return true;
                }
            }
            return false;
        }

        private IEnumerable<string> Successors(string node)
        {
            IEnumerable<MirType> types = [];
            if (node.StartsWith("enum:", StringComparison.Ordinal) && TryGetEnum(node["enum:".Length..], out EnumInfo enumInfo))
            {
                types = enumInfo.Definition.Cases.SelectMany(enumCase => enumCase.PayloadFields).Select(field => field.Type);
            }
            else if (node.StartsWith("record:", StringComparison.Ordinal))
            {
                MirRecordDefinition? record = Records.FirstOrDefault(candidate => RecordNode(candidate.Id) == node);
                if (record is not null)
                {
                    types = record.Fields.Select(field => field.Type);
                }
            }
            foreach (MirType type in types)
            {
                foreach (string next in TypeNodes(type))
                {
                    yield return next;
                }
            }
        }

        // The validated nominal types a value of this type is checked through.
        private IEnumerable<string> TypeNodes(MirType type)
        {
            switch (type)
            {
                case MirResultType result:
                    foreach (string node in TypeNodes(result.SuccessType)) yield return node;
                    foreach (string node in TypeNodes(result.ErrorType)) yield return node;
                    yield break;
                case MirRecordType record:
                    yield return RecordNode(record.RecordTypeId);
                    yield break;
            }
            if (type is not MirArrayType && TryGetEnum(type.Identifier, out EnumInfo enumInfo))
            {
                yield return "enum:" + enumInfo.Definition.Name;
            }
        }
    }

    private sealed class EnumInfo
    {
        private readonly Dictionary<string, MirEnumCase> cases = new(StringComparer.Ordinal);

        public EnumInfo(MirEnum definition, int index)
        {
            Definition = definition;
            Index = index;
            foreach (MirEnumCase enumCase in definition.Cases)
            {
                cases.TryAdd(enumCase.Name, enumCase);
            }
        }

        public MirEnum Definition { get; }

        public int Index { get; }

        // Set by the catalog: production represents this Option without a wrapper.
        public bool IsNicheOption { get; set; }

        public bool TryGetCase(string name, out MirEnumCase enumCase) => cases.TryGetValue(name, out enumCase!);
    }

    private sealed class ResultInfo(MirResultType type, int index)
    {
        public MirResultType Type { get; } = type;

        public int Index { get; } = index;
    }

    private sealed class ResultCatalog
    {
        private readonly List<ResultInfo> types = [];

        public static ResultCatalog Empty { get; } = new();

        public IReadOnlyList<ResultInfo> Types => types;

        public ResultInfo Get(MirResultType type)
        {
            foreach (ResultInfo result in types)
            {
                if (MirTypeFacts.AreEquivalent(result.Type, type))
                {
                    return result;
                }
            }

            throw new InvalidOperationException($"No JavaScript Result token exists for '{type.Name}'.");
        }

        public static ResultCatalog Create(MirProgram program, bool includeTsonEncodingResult = false)
        {
            var catalog = new ResultCatalog();
            if (includeTsonEncodingResult && program.TsonEncodingPlans.Count > 0)
            {
                catalog.Add(new MirResultType(new MirNamedType("string"), new MirNamedType("TsonEncodeError")));
            }
            foreach (MirRecordDefinition record in program.Records)
            {
                foreach (MirRecordFieldDefinition field in record.Fields)
                {
                    catalog.Add(field.Type);
                }
            }

            foreach (MirEnum @enum in program.Enums)
            {
                foreach (MirEnumCase @case in @enum.Cases)
                {
                    foreach (MirEnumPayloadField field in @case.PayloadFields)
                    {
                        catalog.Add(field.Type);
                    }
                }
            }

            foreach (MirTableDefinition table in program.Tables)
            {
                foreach (MirTableColumnDefinition column in table.Columns)
                {
                    catalog.Add(column.ElementType);
                    catalog.Add(new MirResultType(column.ElementType, new MirNamedType("TableBoundsError")));
                    foreach (MirTableConstant constant in column.Constants)
                    {
                        catalog.Add(constant);
                    }
                }

                catalog.Add(new MirResultType(new MirTableRowType(table.RowTypeId, table.Name + ".Row"), new MirNamedType("TableBoundsError")));
                if (table.DerivedPlan is { } plan)
                {
                    foreach (MirExpression expression in plan.Locals.Select(local => local.Expression).Concat(plan.Columns.Select(column => column.Expression)))
                    {
                        catalog.Add(expression);
                    }
                }
            }

            foreach (MirFunction function in program.Functions)
            {
                catalog.Add(function.ReturnType);
                foreach (MirParameter parameter in function.Parameters)
                {
                    catalog.Add(parameter.Type);
                }

                foreach (MirLocal local in function.Locals)
                {
                    catalog.Add(local.Type);
                }

                foreach (MirStatement statement in function.Body)
                {
                    catalog.Add(statement);
                }
            }
            return catalog;
        }

        private void Add(MirStatement statement)
        {
            switch (statement)
            {
                case MirVariableDeclarationStatement declaration:
                    Add(declaration.Initializer);
                    break;
                case MirExpressionStatement expression:
                    Add(expression.Expression);
                    break;
                case MirReturnStatement { Expression: not null } returned:
                    Add(returned.Expression);
                    break;
                case MirIfStatement conditional:
                    Add(conditional.Condition);
                    foreach (MirStatement nested in conditional.ThenStatements)
                    {
                        Add(nested);
                    }
                    if (conditional.ElseStatements is not null)
                    {
                        foreach (MirStatement nested in conditional.ElseStatements)
                        {
                            Add(nested);
                        }
                    }
                    break;
                case MirWhileStatement loop:
                    Add(loop.Condition);
                    foreach (MirStatement nested in loop.BodyStatements)
                    {
                        Add(nested);
                    }
                    break;
                case MirForStatement loop:
                    if (loop.Initializer is not null)
                    {
                        Add(loop.Initializer);
                    }
                    if (loop.Condition is not null)
                    {
                        Add(loop.Condition);
                    }
                    if (loop.Increment is not null)
                    {
                        Add(loop.Increment);
                    }
                    foreach (MirStatement nested in loop.BodyStatements)
                    {
                        Add(nested);
                    }
                    break;
            }
        }

        private void Add(MirExpression expression)
        {
            Add(expression.Type);
            switch (expression)
            {
                case MirAssignmentExpression assignment:
                    Add(assignment.Expression);
                    break;
                case MirUnaryExpression unary:
                    Add(unary.Operand);
                    break;
                case MirBinaryExpression binary:
                    Add(binary.Left);
                    Add(binary.Right);
                    break;
                case MirCallExpression call:
                    foreach (MirExpression argument in call.Arguments)
                    {
                        Add(argument);
                    }
                    break;
                case MirRecordConstructionExpression construction:
                    foreach (MirRecordFieldValue initializer in construction.Initializers)
                    {
                        Add(initializer.Value);
                    }
                    break;
                case MirRecordFieldAccessExpression access:
                    Add(access.Receiver);
                    break;
                case MirTableColumnAccessExpression access:
                    Add(access.Receiver);
                    break;
                case MirTableRowAccessExpression access:
                    Add(access.Receiver);
                    Add(access.Index);
                    break;
                case MirColumnElementAccessExpression access:
                    Add(access.Receiver);
                    Add(access.Index);
                    break;
                case MirTableRowFieldAccessExpression access:
                    Add(access.Receiver);
                    break;
                case MirTableRowsExpression rows:
                    Add(rows.Table);
                    break;
                case MirTableWhereExpression where:
                    Add(where.Source);
                    foreach (MirExpression predicate in where.Predicates)
                    {
                        Add(predicate);
                    }
                    break;
                case MirTableSelectExpression select:
                    Add(select.Source);
                    Add(select.Projector);
                    break;
                case MirTableAggregateExpression aggregate:
                    Add(aggregate.Receiver);
                    break;
                case MirTableChangesExpression update:
                    foreach (MirExpression child in update.Children) Add(child);
                    break;
                case MirTableWithRowExpression update:
                    foreach (MirExpression child in update.Children) Add(child);
                    break;
                case MirTableRecalculationExpression recalculation:
                    foreach (MirTableRecalculationInput input in recalculation.Inputs) Add(input.Value);
                    break;
                case MirTableSummaryExpression summary:
                    Add(summary.Source);
                    break;
                case MirTableWithExpression withExpression:
                    Add(withExpression.Source);
                    foreach (MirTableColumnReplacement replacement in withExpression.Replacements)
                    {
                        Add(replacement.Value);
                    }
                    break;
                case MirRecordWithExpression withExpression:
                    Add(withExpression.Source);
                    foreach (MirRecordFieldValue replacement in withExpression.Replacements)
                    {
                        Add(replacement.Value);
                    }
                    break;
                case MirEnumValueExpression value:
                    foreach (MirExpression argument in value.Arguments)
                    {
                        Add(argument);
                    }
                    break;
                case MirMatchExpression match:
                    Add(match.Scrutinee);
                    foreach (MirMatchArm arm in match.Arms)
                    {
                        Add(arm.Expression);
                    }
                    break;
                case MirResultMatchExpression match:
                    Add(match.Scrutinee);
                    Add(match.OkExpression);
                    Add(match.ErrExpression);
                    break;
                case MirIfExpression conditional:
                    Add(conditional.Condition);
                    Add(conditional.ThenExpression);
                    Add(conditional.ElseExpression);
                    break;
                case MirOkExpression ok:
                    Add(ok.Payload);
                    break;
                case MirErrExpression err:
                    Add(err.Payload);
                    break;
                case MirPropagateExpression propagation:
                    Add(propagation.Operand);
                    break;
                case MirUnwrapExpression unwrap:
                    Add(unwrap.Operand);
                    break;
                case MirTryExpression tryExpression:
                    Add(tryExpression.Protected);
                    Add(tryExpression.Handler);
                    break;
                case MirTsonEncodeExpression encode:
                    Add(encode.Operand);
                    break;
                case MirTsonTransportExpression transport:
                    Add(transport.Operation);
                    Add(transport.Request);
                    break;
            }
        }

        private void Add(MirTableConstant constant)
        {
            Add(constant.Type);
            switch (constant)
            {
                case MirTableArrayConstant array:
                    foreach (MirTableConstant element in array.Elements)
                    {
                        Add(element);
                    }
                    break;
                case MirTableRecordConstant record:
                    foreach (MirTableRecordFieldConstant field in record.Fields)
                    {
                        Add(field.Value);
                    }
                    break;
                case MirTableEnumConstant value:
                    foreach (MirTableConstant payload in value.Payloads)
                    {
                        Add(payload);
                    }
                    break;
                case MirTableResultConstant result:
                    Add(result.Payload);
                    break;
            }
        }

        private void Add(MirValueBlock block)
        {
            foreach (MirStatement statement in block.PrefixStatements)
            {
                Add(statement);
            }
            Add(block.ValueExpression);
        }

        private void Add(MirType type)
        {
            switch (type)
            {
                case MirResultType result:
                    if (!types.Any(existing => MirTypeFacts.AreEquivalent(existing.Type, result)))
                    {
                        types.Add(new ResultInfo(result, types.Count));
                    }
                    Add(result.SuccessType);
                    Add(result.ErrorType);
                    break;
                case MirArrayType array:
                    Add(array.ElementType);
                    break;
            }
        }
    }

    private sealed class TsonGeneratedNames
    {
        private readonly JavaScriptEmissionProfile profile;
        private readonly ScopedSymbolicNameAllocator? symbolic;
        private readonly Dictionary<(int PlanIndex, int RecordIndex), string> recordWriters = [];
        private readonly Dictionary<(int PlanIndex, int EnumIndex), string> enumWriters = [];
        private readonly Dictionary<(int PlanIndex, int ArrayIndex), string> arrayWriters = [];
        private readonly Dictionary<int, string> encoders = [];

        private TsonGeneratedNames(JavaScriptEmissionProfile profile, ScopedSymbolicNameAllocator? symbolic)
        {
            this.profile = profile;
            this.symbolic = symbolic;

            if (profile == JavaScriptEmissionProfile.Symbolic)
            {
                BooleanWriter = symbolic!.Allocate(symbolic.RuntimeScope, JavaScriptSymbolicBindingRole.TsonBooleanWriter, "writeBoolean");
                NumberWriter = symbolic.Allocate(symbolic.RuntimeScope, JavaScriptSymbolicBindingRole.TsonNumberWriter, "writeNumber");
                StringWriter = symbolic.Allocate(symbolic.RuntimeScope, JavaScriptSymbolicBindingRole.TsonStringWriter, "writeString");
                MakeWriter = symbolic.Allocate(symbolic.RuntimeScope, JavaScriptSymbolicBindingRole.TsonWriterFactory, "makeWriter");
                WriterFail = symbolic.Allocate(symbolic.WriterScope, JavaScriptSymbolicBindingRole.TsonWriterFail, "fail");
                WriterAppend = symbolic.Allocate(symbolic.WriterScope, JavaScriptSymbolicBindingRole.TsonWriterAppend, "appendRaw");
                UnicodeEscape = symbolic.Allocate(symbolic.WriterScope, JavaScriptSymbolicBindingRole.TsonUnicodeEscape, "unicodeEscape");
                StringWriterValue = symbolic.Allocate(symbolic.WriterScope, JavaScriptSymbolicBindingRole.TsonStringWriter, "writeString");
                NumberWriterValue = symbolic.Allocate(symbolic.WriterScope, JavaScriptSymbolicBindingRole.TsonNumberWriter, "writeNumber");
            }
            else
            {
                BooleanWriter = "writeBoolean";
                NumberWriter = "writeNumber";
                StringWriter = "writeString";
                MakeWriter = "makeWriter";
                WriterFail = "fail";
                WriterAppend = "appendRaw";
                UnicodeEscape = "unicodeEscape";
                StringWriterValue = "writeString";
                NumberWriterValue = "writeNumber";
            }
        }

        public string BooleanWriter { get; }

        public string NumberWriter { get; }

        public string StringWriter { get; }

        public string MakeWriter { get; }

        public string WriterFail { get; }

        public string WriterAppend { get; }

        public string UnicodeEscape { get; }

        public string StringWriterValue { get; }

        public string NumberWriterValue { get; }

        public string RecordWriter(int planIndex, int recordIndex)
        {
            return GetOrAdd(recordWriters, (planIndex, recordIndex), JavaScriptSymbolicBindingRole.TsonRecordWriter, $"writeP{planIndex}R{recordIndex}");
        }

        public string EnumWriter(int planIndex, int enumIndex)
        {
            return GetOrAdd(enumWriters, (planIndex, enumIndex), JavaScriptSymbolicBindingRole.TsonEnumWriter, $"writeP{planIndex}E{enumIndex}");
        }

        public string ArrayWriter(int planIndex, int arrayIndex)
        {
            return GetOrAdd(arrayWriters, (planIndex, arrayIndex), JavaScriptSymbolicBindingRole.TsonArrayWriter, $"writeP{planIndex}A{arrayIndex}");
        }

        public string Encoder(int planIndex)
        {
            if (encoders.TryGetValue(planIndex, out string? existing))
            {
                return existing;
            }

            string name = profile == JavaScriptEmissionProfile.Symbolic
                ? symbolic!.Allocate(symbolic.RuntimeScope, JavaScriptSymbolicBindingRole.TsonEncoder, $"encode{planIndex}")
                : $"encode{planIndex}";
            encoders.Add(planIndex, name);
            return name;
        }

        public static TsonGeneratedNames Create(IReadOnlyList<MirTsonEncodingPlan> plans, GeneratedNames names)
        {
            if (names.Profile != JavaScriptEmissionProfile.Symbolic)
            {
                return new TsonGeneratedNames(names.Profile, symbolic: null);
            }

            var reserved = names.Document.Bindings
                .Select(binding => binding.AssignedName)
                .Where(static name => !string.IsNullOrEmpty(name))
                .Cast<string>();
            var symbolic = new ScopedSymbolicNameAllocator(reserved);
            var tsonNames = new TsonGeneratedNames(names.Profile, symbolic);
            for (int planIndex = 0; planIndex < plans.Count; planIndex += 1)
            {
                MirTsonEncodingPlan plan = plans[planIndex];
                foreach ((MirTsonRecordPlan record, int recordIndex) in plan.Definitions.OfType<MirTsonRecordPlan>().Select((item, index) => (item, index)))
                {
                    _ = tsonNames.RecordWriter(planIndex, recordIndex);
                }

                foreach ((MirTsonEnumPlan @enum, int enumIndex) in plan.Definitions.OfType<MirTsonEnumPlan>().Select((item, index) => (item, index)))
                {
                    _ = tsonNames.EnumWriter(planIndex, enumIndex);
                }

                IReadOnlyList<MirTsonArrayPlan> arrays = CollectTsonArrayPlans(plan);
                for (int arrayIndex = 0; arrayIndex < arrays.Count; arrayIndex += 1)
                {
                    _ = tsonNames.ArrayWriter(planIndex, arrayIndex);
                }

                _ = tsonNames.Encoder(planIndex);
            }

            symbolic.Validate();
            return tsonNames;
        }

        private string GetOrAdd<TKey>(Dictionary<TKey, string> namesByKey, TKey key, JavaScriptSymbolicBindingRole role, string diagnosticName)
            where TKey : notnull
        {
            if (namesByKey.TryGetValue(key, out string? existing))
            {
                return existing;
            }

            string name = profile == JavaScriptEmissionProfile.Symbolic
                ? symbolic!.Allocate(symbolic.RuntimeScope, role, diagnosticName)
                : diagnosticName;
            namesByKey.Add(key, name);
            return name;
        }
    }

    private sealed class ScopedSymbolicNameAllocator
    {
        private readonly JavaScriptEmissionDocument document = new();
        private readonly JavaScriptNameAllocator allocator;

        public ScopedSymbolicNameAllocator(IEnumerable<string> reservedNames)
        {
            allocator = new JavaScriptNameAllocator(document, document.ProgramScope, reservedNames, JavaScriptEmissionProfile.Symbolic);
            RuntimeScope = document.CreateScope(JavaScriptScopeKind.Block, document.ProgramScope);
            WriterScope = document.CreateScope(JavaScriptScopeKind.Block, RuntimeScope);
        }

        public JavaScriptScopeId RuntimeScope { get; }

        public JavaScriptScopeId WriterScope { get; }

        public string Allocate(JavaScriptScopeId scope, JavaScriptSymbolicBindingRole role, string diagnosticPurpose)
        {
            return allocator.Allocate(scope, JavaScriptBindingRole.RuntimeHelper, diagnosticPurpose, JavaScriptDeclarationKind.Function, symbolicRole: role).Name;
        }

        public void Validate()
        {
            document.Validate();
        }
    }

    private sealed record CsrBufferNames(string Offsets, string Indices, string Weights, string Vectors, string Columns);

    private sealed class GeneratedNames
    {
        public Dictionary<string, string>? AsyncFrameVariables { get; set; }
        public List<MirTsonTransportExpression>? NugetCalls { get; set; }
        public Dictionary<string, string> AsyncMatchBindings { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, CsrBufferNames> CsrBuffers { get; } = new(StringComparer.Ordinal);
        public MirPresentationAdapter? PresentationAdapter { get; private set; }
        public bool UsesBoundaryPanic { get; set; }
        public bool UsesWebSleep { get; set; }

        private readonly Dictionary<MirType, int> jsonEncodeRootIndexes = [];
        private readonly Dictionary<MirType, int> jsonDecodeRootIndexes = [];

        /// <summary>Types passed to jsonEncode, in first-use order.</summary>
        public List<MirType> JsonEncodeRoots { get; } = [];

        /// <summary>Types requested from jsonDecode or jsonDecodeStrict, in first-use order.</summary>
        public List<MirType> JsonDecodeRoots { get; } = [];

        public int UseJsonEncodeRoot(MirType type) => UseJsonRoot(type, JsonEncodeRoots, jsonEncodeRootIndexes);

        public int UseJsonDecodeRoot(MirType type) => UseJsonRoot(type, JsonDecodeRoots, jsonDecodeRootIndexes);

        private static int UseJsonRoot(MirType type, List<MirType> roots, Dictionary<MirType, int> indexes)
        {
            if (!indexes.TryGetValue(type, out int index))
            {
                index = roots.Count;
                roots.Add(type);
                indexes.Add(type, index);
            }
            return index;
        }

        private readonly Dictionary<EnumInfo, JavaScriptBindingReference> typeTokens;
        private readonly Dictionary<EnumInfo, JavaScriptBindingReference> enumInstances;
        private readonly Dictionary<EnumInfo, JavaScriptBindingReference> validators;
        private readonly Dictionary<ResultInfo, JavaScriptBindingReference> resultTypeTokens;
        private readonly Dictionary<ResultInfo, JavaScriptBindingReference> resultValidators;
        private readonly Dictionary<MirRecordDefinition, JavaScriptBindingReference> recordTypeTokens;
        private readonly Dictionary<MirRecordDefinition, JavaScriptBindingReference> recordInstances;
        private readonly Dictionary<MirRecordDefinition, JavaScriptBindingReference> recordConstructors;
        private readonly Dictionary<MirRecordDefinition, JavaScriptBindingReference> recordValidators;
        private readonly Dictionary<MirRecordFieldDefinition, JavaScriptBindingReference> recordFieldSlots;
        private readonly Dictionary<MirRecordFieldDefinition, MirRecordDefinition> recordFieldOwners;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableTypeTokens;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableInstances;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableRowTypeTokens;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableValidators;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableRowValidators;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableCreates;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableCreateRows;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableSingletons;
        private readonly Dictionary<MirTableDefinition, JavaScriptBindingReference> tableRowReadSlots;
        private readonly Dictionary<MirTableColumnDefinition, JavaScriptBindingReference> tableColumnSlots;
        private readonly Dictionary<MirTableColumnDefinition, JavaScriptBindingReference> tableColumnTokens;
        private readonly Dictionary<MirTableColumnDefinition, JavaScriptBindingReference> tableStorages;
        private readonly Dictionary<MirTableColumnDefinition, JavaScriptBindingReference> tableColumnValues;
        private readonly Dictionary<MirFunction, JavaScriptScopeId> functionScopes;
        private readonly NameAllocator allocator;
        private readonly JavaScriptGeneratedDefinitionGraph generatedDefinitions;
        private string? arrayReadHelper;
        private string? checkedIndexHelper;
        private string? checkedLowerIndexHelper;
        private string? presentElementHelper;
        private string? arrayAllocationHelper;
        private string? booleanArrayAllocationHelper;
        public string? NodeArraySnapshotHelper { get; private set; }
        public HashSet<string> NodeArraySnapshotFunctions { get; } = new(StringComparer.Ordinal);

        public EnumCatalog? Catalog { get; set; }

        // The production niche-represented Option enum for a type, if the type is one.
        public EnumInfo? NicheOptionFor(MirType type)
            => Profile == JavaScriptEmissionProfile.Production
                && Catalog is not null
                && Catalog.TryGetEnum(type.Identifier, out EnumInfo enumInfo)
                && enumInfo.IsNicheOption
                ? enumInfo
                : null;

        private GeneratedNames(
            NameAllocator allocator,
            JavaScriptBindingReference panic,
            JavaScriptBindingReference unwrapPanic,
            JavaScriptBindingReference makeValue,
            JavaScriptBindingReference flowToken,
            JavaScriptBindingReference flowValue,
            JavaScriptBindingReference flowToHandler,
            JavaScriptBindingReference flowToFunction,
            JavaScriptBindingReference validateFlow,
            JavaScriptBindingReference tsonRuntime,
            bool usesTsonTableEncoding,
            Dictionary<EnumInfo, JavaScriptBindingReference> typeTokens,
            Dictionary<EnumInfo, JavaScriptBindingReference> enumInstances,
            Dictionary<EnumInfo, JavaScriptBindingReference> validators,
            Dictionary<ResultInfo, JavaScriptBindingReference> resultTypeTokens,
            Dictionary<ResultInfo, JavaScriptBindingReference> resultValidators,
            Dictionary<MirRecordDefinition, JavaScriptBindingReference> recordTypeTokens,
            Dictionary<MirRecordDefinition, JavaScriptBindingReference> recordInstances,
            Dictionary<MirRecordDefinition, JavaScriptBindingReference> recordConstructors,
            Dictionary<MirRecordDefinition, JavaScriptBindingReference> recordValidators,
            Dictionary<MirRecordFieldDefinition, JavaScriptBindingReference> recordFieldSlots,
            Dictionary<MirRecordFieldDefinition, MirRecordDefinition> recordFieldOwners,
            JavaScriptBindingReference columnCarrierToken,
            JavaScriptBindingReference columnInstances,
            JavaScriptBindingReference columnReadSlot,
            JavaScriptBindingReference columnValuesSlot,
            JavaScriptBindingReference columnValidator,
            JavaScriptBindingReference tableRowTableSlot,
            JavaScriptBindingReference tableRowIndexSlot,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableTypeTokens,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableInstances,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableRowTypeTokens,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableValidators,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableRowValidators,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableCreates,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableCreateRows,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableSingletons,
            Dictionary<MirTableDefinition, JavaScriptBindingReference> tableRowReadSlots,
            Dictionary<MirTableColumnDefinition, JavaScriptBindingReference> tableColumnSlots,
            Dictionary<MirTableColumnDefinition, JavaScriptBindingReference> tableColumnTokens,
            Dictionary<MirTableColumnDefinition, JavaScriptBindingReference> tableStorages,
            Dictionary<MirTableColumnDefinition, JavaScriptBindingReference> tableColumnValues,
            Dictionary<MirFunction, JavaScriptScopeId> functionScopes,
            JavaScriptGeneratedDefinitionGraph generatedDefinitions,
            JavaScriptEmissionProfile profile)
        {
            this.allocator = allocator;
            Panic = panic;
            UnwrapPanic = unwrapPanic;
            MakeValue = makeValue;
            FlowToken = flowToken;
            FlowValue = flowValue;
            FlowToHandler = flowToHandler;
            FlowToFunction = flowToFunction;
            ValidateFlow = validateFlow;
            TsonRuntime = tsonRuntime;
            UsesTsonTableEncoding = usesTsonTableEncoding;
            this.typeTokens = typeTokens;
            this.enumInstances = enumInstances;
            this.validators = validators;
            this.resultTypeTokens = resultTypeTokens;
            this.resultValidators = resultValidators;
            this.recordTypeTokens = recordTypeTokens;
            this.recordInstances = recordInstances;
            this.recordConstructors = recordConstructors;
            this.recordValidators = recordValidators;
            this.recordFieldSlots = recordFieldSlots;
            this.recordFieldOwners = recordFieldOwners;
            ColumnCarrierToken = columnCarrierToken;
            ColumnInstances = columnInstances;
            ColumnReadSlot = columnReadSlot;
            ColumnValuesSlot = columnValuesSlot;
            ColumnValidator = columnValidator;
            TableRowTableSlot = tableRowTableSlot;
            TableRowIndexSlot = tableRowIndexSlot;
            this.tableTypeTokens = tableTypeTokens;
            this.tableInstances = tableInstances;
            this.tableRowTypeTokens = tableRowTypeTokens;
            this.tableValidators = tableValidators;
            this.tableRowValidators = tableRowValidators;
            this.tableCreates = tableCreates;
            this.tableCreateRows = tableCreateRows;
            this.tableSingletons = tableSingletons;
            this.tableRowReadSlots = tableRowReadSlots;
            this.tableColumnSlots = tableColumnSlots;
            this.tableColumnTokens = tableColumnTokens;
            this.tableStorages = tableStorages;
            this.tableColumnValues = tableColumnValues;
            this.functionScopes = functionScopes;
            this.generatedDefinitions = generatedDefinitions;
            Profile = profile;
        }

        public JavaScriptBindingReference Panic { get; }

        public JavaScriptBindingReference UnwrapPanic { get; }

        public JavaScriptBindingReference MakeValue { get; }

        public JavaScriptBindingReference FlowToken { get; }

        public JavaScriptBindingReference FlowValue { get; }

        public JavaScriptBindingReference FlowToHandler { get; }

        public JavaScriptBindingReference FlowToFunction { get; }

        public JavaScriptBindingReference ValidateFlow { get; }

        public JavaScriptBindingReference TsonRuntime { get; }

        public bool UsesTsonTableEncoding { get; }

        public JavaScriptEmissionProfile Profile { get; }
        public MirFixedArrayBounds FixedArrayBounds { get; private set; } = new();

        // Accesses proven by the guards of the versioned loops whose fast copy is being emitted.
        public HashSet<MirExpression> GuardedAccesses { get; } = new(ReferenceEqualityComparer.Instance);

        public JavaScriptEmissionDocument Document => allocator.Document;

        public JavaScriptGeneratedDefinitionGraph GeneratedDefinitions => generatedDefinitions;

        public string ArrayReadHelper() => arrayReadHelper ??= allocator.AllocateRuntimeHelper("get");

        public string CheckedIndexHelper() => checkedIndexHelper ??= allocator.AllocateRuntimeHelper("idx");

        public string CheckedLowerIndexHelper() => checkedLowerIndexHelper ??= allocator.AllocateRuntimeHelper("nonnegative_idx");

        public string PresentElementHelper() => presentElementHelper ??= allocator.AllocateRuntimeHelper("present");

        public string ArrayAllocationHelper() => arrayAllocationHelper ??= allocator.AllocateRuntimeHelper("array");

        public string BooleanArrayAllocationHelper()
            => booleanArrayAllocationHelper ??= allocator.AllocateRuntimeHelper("boolean_array");


        public string RegisterNodeArraySnapshot(string functionName)
        {
            NodeArraySnapshotFunctions.Add(functionName);
            return NodeArraySnapshotHelper ??= allocator.AllocateRuntimeHelper("node_snapshot");
        }

        public JavaScriptNodeProjectionBindings AllocateNodeProjections()
            => new(allocator.AllocateRuntimeHelper("node_check"), allocator.AllocateRuntimeHelper("node_array"));

        public void EmitArrayHelpers(JavaScriptTextWriter writer)
        {
            const string check = "if (index < 0 || index >= array.length) throw new RangeError(\"Copeland array index is out of bounds.\");";
            const string checkLength = "if (length < 0) throw new RangeError(\"Copeland mutable array length cannot be negative.\");";
            if (arrayReadHelper is not null)
            {
                writer.WriteLine();
                writer.WriteLine($"function {arrayReadHelper}(array, index) {{");
                writer.Indent();
                writer.WriteLine(check);
                writer.WriteLine("return array[index];");
                writer.Unindent();
                writer.WriteLine("}");
            }
            if (checkedIndexHelper is not null)
            {
                writer.WriteLine();
                writer.WriteLine($"function {checkedIndexHelper}(array, index) {{");
                writer.Indent();
                writer.WriteLine(check);
                writer.WriteLine("return index;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            if (presentElementHelper is not null)
            {
                // Copeland never stores undefined in these arrays, so undefined means the read missed the array.
                writer.WriteLine();
                writer.WriteLine($"function {presentElementHelper}(value) {{");
                writer.Indent();
                writer.WriteLine("if (value === undefined) throw new RangeError(\"Copeland array index is out of bounds.\");");
                writer.WriteLine("return value;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            if (checkedLowerIndexHelper is not null)
            {
                writer.WriteLine();
                writer.WriteLine($"function {checkedLowerIndexHelper}(index) {{");
                writer.Indent();
                writer.WriteLine("if (index < 0) throw new RangeError(\"Copeland array index is out of bounds.\");");
                writer.WriteLine("return index;");
                writer.Unindent();
                writer.WriteLine("}");
            }
            if (arrayAllocationHelper is not null)
            {
                writer.WriteLine();
                writer.WriteLine($"function {arrayAllocationHelper}(length, initial) {{");
                writer.Indent();
                writer.WriteLine(checkLength);
                writer.WriteLine("return Array(length).fill(initial);");
                writer.Unindent();
                writer.WriteLine("}");
            }
            if (booleanArrayAllocationHelper is not null)
            {
                writer.WriteLine();
                writer.WriteLine($"function {booleanArrayAllocationHelper}(length) {{");
                writer.Indent();
                writer.WriteLine(checkLength);
                writer.WriteLine("return new globalThis.Uint8Array(length);");
                writer.Unindent();
                writer.WriteLine("}");
            }
        }

        public JavaScriptBindingReference ColumnCarrierToken { get; }

        public JavaScriptBindingReference ColumnInstances { get; }

        public JavaScriptBindingReference ColumnReadSlot { get; }

        public JavaScriptBindingReference ColumnValuesSlot { get; }

        public JavaScriptBindingReference ColumnValidator { get; }

        public JavaScriptBindingReference TableRowTableSlot { get; }

        public JavaScriptBindingReference TableRowIndexSlot { get; }

        public JavaScriptBindingReference TypeToken(EnumInfo enumInfo) => typeTokens[enumInfo];

        public JavaScriptBindingReference EnumInstances(EnumInfo enumInfo) => enumInstances[enumInfo];

        public JavaScriptBindingReference Validator(EnumInfo enumInfo) => validators[enumInfo];

        public JavaScriptBindingReference TypeToken(ResultInfo result) => resultTypeTokens[result];

        public JavaScriptBindingReference Validator(ResultInfo result)
        {
            generatedDefinitions.Reference(ResultValidatorDefinitionId(result));
            return resultValidators[result];
        }

        public JavaScriptBindingReference RecordTypeToken(MirRecordDefinition record)
        {
            generatedDefinitions.Reference(RecordCarrierDefinitionId(record));
            return recordTypeTokens[record];
        }

        public JavaScriptBindingReference RecordInstances(MirRecordDefinition record)
        {
            generatedDefinitions.Reference(RecordCarrierDefinitionId(record));
            return recordInstances[record];
        }

        public JavaScriptBindingReference RecordConstructor(MirRecordDefinition record)
        {
            generatedDefinitions.Reference(RecordCarrierDefinitionId(record));
            return recordConstructors[record];
        }

        public JavaScriptBindingReference RecordValidator(MirRecordDefinition record)
        {
            generatedDefinitions.Reference(RecordValidatorDefinitionId(record));
            return recordValidators[record];
        }

        public JavaScriptBindingReference RecordFieldSlot(MirRecordFieldDefinition field)
        {
            generatedDefinitions.Reference(RecordCarrierDefinitionId(recordFieldOwners[field]));
            return recordFieldSlots[field];
        }

        public static string RecordCarrierDefinitionId(MirRecordDefinition record)
            => "record:" + record.Id.Value + ":carrier";

        public static string RecordValidatorDefinitionId(MirRecordDefinition record)
            => "record:" + record.Id.Value + ":validator";

        public static string ResultValidatorDefinitionId(ResultInfo result)
            => "result:" + StableTypeIdentity(result.Type.SuccessType) + "!" + StableTypeIdentity(result.Type.ErrorType) + ":validator";

        private static string StableTypeIdentity(MirType type)
            => type switch
            {
                MirRecordType record => "record(" + record.RecordTypeId.Value + ")",
                MirTableType table => "table(" + table.TableId.Value + ")",
                MirTableRowType row => "row(" + row.RowTypeId + ")",
                MirColumnType column => "column(" + StableTypeIdentity(column.ElementType) + ")",
                MirArrayType array => "array(" + StableTypeIdentity(array.ElementType) + ")",
                MirMutableArrayType array => (array.IsGrowable ? "mutable-list(" : "mutable-array(") + StableTypeIdentity(array.ElementType) + ")",
                MirMapType map => (map.IsMutable ? "mutable-map(" : "map(") + StableTypeIdentity(map.KeyType) + "," + StableTypeIdentity(map.ValueType) + ")",
                MirSetType set => (set.IsMutable ? "mutable-set(" : "set(") + StableTypeIdentity(set.ElementType) + ")",
                MirResultType nested => "result(" + StableTypeIdentity(nested.SuccessType) + "!" + StableTypeIdentity(nested.ErrorType) + ")",
                _ => type.Identifier,
            };

        public JavaScriptBindingReference TableTypeToken(MirTableDefinition table) => tableTypeTokens[table];

        public JavaScriptBindingReference TableInstances(MirTableDefinition table) => tableInstances[table];

        public JavaScriptBindingReference TableRowTypeToken(MirTableDefinition table) => tableRowTypeTokens[table];

        public JavaScriptBindingReference TableValidator(MirTableDefinition table) => tableValidators[table];

        public JavaScriptBindingReference TableRowValidator(MirTableDefinition table) => tableRowValidators[table];

        public JavaScriptBindingReference TableCreate(MirTableDefinition table) => tableCreates[table];

        public JavaScriptBindingReference TableCreateRow(MirTableDefinition table) => tableCreateRows[table];

        public JavaScriptBindingReference TableSingleton(MirTableDefinition table) => tableSingletons[table];

        public JavaScriptBindingReference TableRowReadSlot(MirTableDefinition table) => tableRowReadSlots[table];

        public JavaScriptBindingReference TableColumnSlot(MirTableColumnDefinition column) => tableColumnSlots[column];

        public JavaScriptBindingReference TableColumnToken(MirTableColumnDefinition column) => tableColumnTokens[column];

        public JavaScriptBindingReference TableStorage(MirTableColumnDefinition column) => tableStorages[column];

        public JavaScriptBindingReference TableColumnValue(MirTableColumnDefinition column) => tableColumnValues[column];

        public string SymbolDescription(JavaScriptBindingReference binding, string diagnosticDescription)
        {
            return Profile == JavaScriptEmissionProfile.Symbolic
                ? binding.Name
                : diagnosticDescription;
        }

        public JavaScriptBindingReference NextMatchScrutinee() => allocator.Allocate(
            JavaScriptBindingRole.Temporary,
            JavaScriptSymbolicBindingRole.MatchTemporary,
            "match");

        public JavaScriptBindingReference NextTemporary(string purpose) => allocator.Allocate(
            JavaScriptBindingRole.Temporary,
            JavaScriptSymbolicBindingRole.Temporary,
            purpose);

        public JavaScriptScopeId EnterFunction(MirFunction function)
        {
            JavaScriptScopeId scope = functionScopes[function];
            allocator.EnterScope(scope);
            return scope;
        }

        public void LeaveFunction()
        {
            allocator.EnterScope(Document.ProgramScope);
        }

        public static GeneratedNames Create(MirProgram program, EnumCatalog catalog, ResultCatalog results, bool usesUnwrap, bool usesTryExcept, JavaScriptEmissionOptions options)
        {
            JavaScriptEmissionProfile profile = options.Profile;
            var occupied = new HashSet<string>(StringComparer.Ordinal);
            foreach (MirFunction function in program.Functions)
            {
                occupied.Add(JavaScriptIdentifierEncoder.Encode(function.Name));
                foreach (MirParameter parameter in function.Parameters)
                {
                    occupied.Add(JavaScriptIdentifierEncoder.Encode(parameter.Name));
                }

                foreach (MirLocal local in function.Locals)
                {
                    occupied.Add(JavaScriptIdentifierEncoder.Encode(local.Name));
                }
            }
            foreach (MirNpmImport import in program.NpmImports)
            {
                occupied.Add(JavaScriptIdentifierEncoder.Encode(import.LocalBinding));
            }
            foreach (MirJavaScriptHostImport import in program.JavaScriptHostImports)
            {
                occupied.Add(JavaScriptIdentifierEncoder.Encode(import.LocalBinding));
            }
            foreach (MirModuleValue value in program.ModuleValues)
            {
                occupied.Add(JavaScriptIdentifierEncoder.Encode(value.Name));
            }

            var allocator = new NameAllocator(occupied, profile);
            var functionScopes = new Dictionary<MirFunction, JavaScriptScopeId>();
            foreach (MirFunction function in program.Functions)
            {
                functionScopes.Add(function, allocator.CreateFunctionScope());
            }
            var panic = allocator.Allocate(JavaScriptBindingRole.RuntimeHelper, JavaScriptSymbolicBindingRole.Panic, "panic");
            var unwrapPanic = usesUnwrap ? allocator.Allocate(JavaScriptBindingRole.RuntimeHelper, JavaScriptSymbolicBindingRole.UnwrapPanic, "panic_unwrap") : JavaScriptBindingReference.Empty;
            bool usesTaggedValues = catalog.Enums.Count > 0 || results.Types.Count > 0 || usesTryExcept;
            var makeValue = usesTaggedValues ? allocator.Allocate(JavaScriptBindingRole.Constructor, JavaScriptSymbolicBindingRole.ValueConstructor, "make") : JavaScriptBindingReference.Empty;
            var flowToken = usesTryExcept ? allocator.Allocate(JavaScriptBindingRole.Flow, JavaScriptSymbolicBindingRole.FlowToken, "flow_token") : JavaScriptBindingReference.Empty;
            var flowValue = usesTryExcept ? allocator.Allocate(JavaScriptBindingRole.Flow, JavaScriptSymbolicBindingRole.FlowValue, "flow_value") : JavaScriptBindingReference.Empty;
            var flowToHandler = usesTryExcept ? allocator.Allocate(JavaScriptBindingRole.Flow, JavaScriptSymbolicBindingRole.FlowHandler, "flow_handler") : JavaScriptBindingReference.Empty;
            var flowToFunction = usesTryExcept ? allocator.Allocate(JavaScriptBindingRole.Flow, JavaScriptSymbolicBindingRole.FlowFunction, "flow_function") : JavaScriptBindingReference.Empty;
            var validateFlow = usesTryExcept ? allocator.Allocate(JavaScriptBindingRole.Flow, JavaScriptSymbolicBindingRole.FlowValidator, "flow_validate") : JavaScriptBindingReference.Empty;
            var tsonRuntime = program.TsonEncodingPlans.Count > 0
                ? allocator.Allocate(JavaScriptBindingRole.RuntimeHelper, JavaScriptSymbolicBindingRole.TsonRuntime, "tson")
                : JavaScriptBindingReference.Empty;
            bool usesTsonTableEncoding = program.TsonEncodingPlans.Any(plan => plan.TablePlan is not null);
            var recordTypeTokens = new Dictionary<MirRecordDefinition, JavaScriptBindingReference>();
            var recordInstances = new Dictionary<MirRecordDefinition, JavaScriptBindingReference>();
            var recordConstructors = new Dictionary<MirRecordDefinition, JavaScriptBindingReference>();
            var recordValidators = new Dictionary<MirRecordDefinition, JavaScriptBindingReference>();
            var recordFieldSlots = new Dictionary<MirRecordFieldDefinition, JavaScriptBindingReference>();
            var recordFieldOwners = new Dictionary<MirRecordFieldDefinition, MirRecordDefinition>();
            foreach (MirRecordDefinition record in catalog.Records)
            {
                string recordIdentity = JavaScriptIdentifierEncoder.Encode(record.Id.Value);
                recordTypeTokens.Add(record, allocator.Allocate(JavaScriptBindingRole.TypeToken, JavaScriptSymbolicBindingRole.RecordType, $"record_type_{recordIdentity}"));
                recordInstances.Add(record, allocator.Allocate(JavaScriptBindingRole.ProvenanceSet, JavaScriptSymbolicBindingRole.RecordInstances, $"record_instances_{recordIdentity}"));
                recordConstructors.Add(record, allocator.Allocate(JavaScriptBindingRole.Constructor, JavaScriptSymbolicBindingRole.RecordConstructor, $"record_make_{recordIdentity}"));
                recordValidators.Add(record, allocator.Allocate(JavaScriptBindingRole.Validator, JavaScriptSymbolicBindingRole.RecordValidator, $"record_require_{recordIdentity}"));
                foreach (MirRecordFieldDefinition field in record.Fields)
                {
                    recordFieldOwners.Add(field, record);
                    string fieldIdentity = JavaScriptIdentifierEncoder.Encode(field.Id.Value);
                    recordFieldSlots.Add(field, allocator.Allocate(JavaScriptBindingRole.SymbolSlot, JavaScriptSymbolicBindingRole.RecordField, $"record_field_{fieldIdentity}"));
                }
            }

            var typeTokens = new Dictionary<EnumInfo, JavaScriptBindingReference>();
            var enumInstances = new Dictionary<EnumInfo, JavaScriptBindingReference>();
            var validators = new Dictionary<EnumInfo, JavaScriptBindingReference>();
            foreach (EnumInfo enumInfo in catalog.Enums)
            {
                typeTokens.Add(enumInfo, allocator.Allocate(JavaScriptBindingRole.TypeToken, JavaScriptSymbolicBindingRole.EnumType, "type"));
                enumInstances.Add(enumInfo, allocator.Allocate(JavaScriptBindingRole.ProvenanceSet, JavaScriptSymbolicBindingRole.EnumInstances, "instances"));
                validators.Add(enumInfo, allocator.Allocate(JavaScriptBindingRole.Validator, JavaScriptSymbolicBindingRole.EnumValidator, "validate"));
            }

            var resultTypeTokens = new Dictionary<ResultInfo, JavaScriptBindingReference>();
            var resultValidators = new Dictionary<ResultInfo, JavaScriptBindingReference>();
            foreach (ResultInfo result in results.Types)
            {
                resultTypeTokens.Add(result, allocator.Allocate(JavaScriptBindingRole.TypeToken, JavaScriptSymbolicBindingRole.ResultType, "result_type"));
                resultValidators.Add(result, allocator.Allocate(JavaScriptBindingRole.Validator, JavaScriptSymbolicBindingRole.ResultValidator, "result_validate"));
            }

            bool usesTables = catalog.Tables.Count > 0;
            var columnCarrierToken = usesTables ? allocator.Allocate(JavaScriptBindingRole.TypeToken, JavaScriptSymbolicBindingRole.ColumnType, "column_type") : JavaScriptBindingReference.Empty;
            var columnReadSlot = usesTables ? allocator.Allocate(JavaScriptBindingRole.SymbolSlot, JavaScriptSymbolicBindingRole.ColumnRead, "column_read") : JavaScriptBindingReference.Empty;
            var columnInstances = usesTsonTableEncoding ? allocator.Allocate(JavaScriptBindingRole.ProvenanceSet, JavaScriptSymbolicBindingRole.ColumnInstances, "column_instances") : JavaScriptBindingReference.Empty;
            var columnValuesSlot = usesTsonTableEncoding ? allocator.Allocate(JavaScriptBindingRole.SymbolSlot, JavaScriptSymbolicBindingRole.ColumnValues, "column_values") : JavaScriptBindingReference.Empty;
            var columnValidator = usesTables ? allocator.Allocate(JavaScriptBindingRole.Validator, JavaScriptSymbolicBindingRole.ColumnValidator, "column_require") : JavaScriptBindingReference.Empty;
            var tableRowTableSlot = usesTables ? allocator.Allocate(JavaScriptBindingRole.SymbolSlot, JavaScriptSymbolicBindingRole.TableRowTable, "table_row_table") : JavaScriptBindingReference.Empty;
            var tableRowIndexSlot = usesTables ? allocator.Allocate(JavaScriptBindingRole.SymbolSlot, JavaScriptSymbolicBindingRole.TableRowIndex, "table_row_index") : JavaScriptBindingReference.Empty;
            var tableTypeTokens = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableInstances = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableRowTypeTokens = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableValidators = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableRowValidators = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableCreates = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableCreateRows = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableSingletons = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableRowReadSlots = new Dictionary<MirTableDefinition, JavaScriptBindingReference>();
            var tableColumnSlots = new Dictionary<MirTableColumnDefinition, JavaScriptBindingReference>();
            var tableColumnTokens = new Dictionary<MirTableColumnDefinition, JavaScriptBindingReference>();
            var tableStorages = new Dictionary<MirTableColumnDefinition, JavaScriptBindingReference>();
            var tableColumnValues = new Dictionary<MirTableColumnDefinition, JavaScriptBindingReference>();
            foreach (MirTableDefinition table in catalog.Tables)
            {
                string identity = JavaScriptIdentifierEncoder.Encode(table.Id.Value);
                tableTypeTokens.Add(table, allocator.Allocate(JavaScriptBindingRole.TypeToken, JavaScriptSymbolicBindingRole.TableType, $"table_type_{identity}"));
                tableInstances.Add(table, usesTsonTableEncoding ? allocator.Allocate(JavaScriptBindingRole.ProvenanceSet, JavaScriptSymbolicBindingRole.TableInstances, $"table_instances_{identity}") : JavaScriptBindingReference.Empty);
                tableRowTypeTokens.Add(table, allocator.Allocate(JavaScriptBindingRole.TypeToken, JavaScriptSymbolicBindingRole.TableRowType, $"table_row_type_{identity}"));
                tableValidators.Add(table, allocator.Allocate(JavaScriptBindingRole.Validator, JavaScriptSymbolicBindingRole.TableValidator, $"table_require_{identity}"));
                tableRowValidators.Add(table, allocator.Allocate(JavaScriptBindingRole.Validator, JavaScriptSymbolicBindingRole.TableRowValidator, $"table_row_require_{identity}"));
                tableCreates.Add(table, allocator.Allocate(JavaScriptBindingRole.Constructor, JavaScriptSymbolicBindingRole.TableConstructor, $"table_create_{identity}"));
                tableCreateRows.Add(table, allocator.Allocate(JavaScriptBindingRole.Constructor, JavaScriptSymbolicBindingRole.TableRowConstructor, $"table_row_create_{identity}"));
                tableSingletons.Add(table, allocator.Allocate(JavaScriptBindingRole.Singleton, JavaScriptSymbolicBindingRole.TableValue, $"table_value_{identity}"));
                tableRowReadSlots.Add(table, allocator.Allocate(JavaScriptBindingRole.SymbolSlot, JavaScriptSymbolicBindingRole.TableRowSlot, $"table_rows_{identity}"));
                foreach (MirTableColumnDefinition column in table.Columns)
                {
                    string columnIdentity = JavaScriptIdentifierEncoder.Encode(column.Id.Value);
                    tableColumnSlots.Add(column, allocator.Allocate(JavaScriptBindingRole.SymbolSlot, JavaScriptSymbolicBindingRole.TableColumnSlot, $"table_column_{columnIdentity}"));
                    tableColumnTokens.Add(column, allocator.Allocate(JavaScriptBindingRole.TypeToken, JavaScriptSymbolicBindingRole.TableColumnToken, $"column_type_{columnIdentity}"));
                    tableStorages.Add(column, allocator.Allocate(JavaScriptBindingRole.Storage, JavaScriptSymbolicBindingRole.TableStorage, $"table_storage_{columnIdentity}"));
                    tableColumnValues.Add(column, allocator.Allocate(JavaScriptBindingRole.Storage, JavaScriptSymbolicBindingRole.TableColumnValue, $"table_column_value_{columnIdentity}"));
                }
            }

            var generatedDefinitions = new JavaScriptGeneratedDefinitionGraph();
            foreach (MirRecordDefinition record in catalog.Records)
            {
                generatedDefinitions.Register(RecordCarrierDefinitionId(record), "record-carrier");
                generatedDefinitions.Register(RecordValidatorDefinitionId(record), "record-validator");
            }
            foreach (ResultInfo result in results.Types)
            {
                generatedDefinitions.Register(ResultValidatorDefinitionId(result), "result-validator");
            }

            var names = new GeneratedNames(
                allocator,
                panic,
                unwrapPanic,
                makeValue,
                flowToken,
                flowValue,
                flowToHandler,
                flowToFunction,
                validateFlow,
                tsonRuntime,
                usesTsonTableEncoding,
                typeTokens,
                enumInstances,
                validators,
                resultTypeTokens,
                resultValidators,
                recordTypeTokens,
                recordInstances,
                recordConstructors,
                recordValidators,
                recordFieldSlots,
                recordFieldOwners,
                columnCarrierToken,
                columnInstances,
                columnReadSlot,
                columnValuesSlot,
                columnValidator,
                tableRowTableSlot,
                tableRowIndexSlot,
                tableTypeTokens,
                tableInstances,
                tableRowTypeTokens,
                tableValidators,
                tableRowValidators,
                tableCreates,
                tableCreateRows,
                tableSingletons,
                tableRowReadSlots,
                tableColumnSlots,
                tableColumnTokens,
                tableStorages,
                tableColumnValues,
                functionScopes,
                generatedDefinitions,
                profile);
            names.PresentationAdapter = program.PresentationAdapter;
            if (profile == JavaScriptEmissionProfile.Production && options.KnownModuleExports is { } exports)
            {
                names.FixedArrayBounds = new MirFixedArrayBounds(program, exports);
            }
            allocator.Validate();
            return names;
        }
    }

    private sealed class NameAllocator
    {
        private readonly JavaScriptEmissionDocument document = new();
        private readonly JavaScriptNameAllocator allocator;
        private JavaScriptScopeId currentScope;

        public NameAllocator(HashSet<string> occupied, JavaScriptEmissionProfile profile)
        {
            allocator = new JavaScriptNameAllocator(document, document.ProgramScope, occupied, profile);
            currentScope = document.ProgramScope;
        }

        public JavaScriptEmissionDocument Document => document;

        public JavaScriptScopeId CreateFunctionScope()
        {
            return document.CreateScope(JavaScriptScopeKind.Function, document.ProgramScope);
        }

        public void EnterScope(JavaScriptScopeId scope)
        {
            currentScope = scope;
        }

        public JavaScriptBindingReference Allocate(
            JavaScriptBindingRole role,
            JavaScriptSymbolicBindingRole symbolicRole,
            string diagnosticPurpose)
        {
            return allocator.Allocate(currentScope, role, diagnosticPurpose, symbolicRole: symbolicRole).Reference;
        }

        public string AllocateRuntimeHelper(string purpose)
            => allocator.Allocate(document.ProgramScope, JavaScriptBindingRole.RuntimeHelper, purpose,
                JavaScriptDeclarationKind.Function).Name;

        public void Validate()
        {
            document.Validate();
        }
    }
}
