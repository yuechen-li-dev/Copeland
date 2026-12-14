using Copeland.TS.Diagnostics;
using Copeland.Markdown;
using Copeland.TS.MachinaSource;
using Copeland.TS.Mir.Machina;
using Copeland.TS.Compiler;
using Copeland.TS.Semantics.Bound;
using Copeland.TS.Syntax;
using Copeland.TS.Tson;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Copeland.TS.Semantics;

public static partial class Binder
{
    public static BoundCompilation Bind(SyntaxTree tree)
    {
        var impl = new BinderImpl(tree, null, new CopelandNpmContractResolver(new CopelandNpmDependencyGraph([])), new CopelandJavaScriptHostContractResolver([]), new CopelandClrMetadataResolver([]), new CopelandPackageContractMap([]), CopelandPackageBackend.Clr, CopelandProjectTypeSet.None, null, null, null);
        return impl.Bind();
    }

    internal static BoundCompilation Bind(SyntaxTree tree, CopelandAssetResolver? assetResolver, CopelandNpmContractResolver npmResolver, CopelandJavaScriptHostContractResolver hostResolver, CopelandClrMetadataResolver clrResolver, CopelandPackageContractMap packageContracts, CopelandPackageBackend packageBackend, CopelandProjectTypeSet projectTypes = CopelandProjectTypeSet.None, string? sourcePath = null, string? moduleIdentity = null, BoundModuleImports? imports = null, Copeland.TS.Mir.MirPresentationAdapter? presentationAdapter = null)
    {
        var impl = new BinderImpl(tree, assetResolver, npmResolver, hostResolver, clrResolver, packageContracts, packageBackend, projectTypes, sourcePath, moduleIdentity, imports, presentationAdapter);
        return impl.Bind();
    }

    internal static IReadOnlyDictionary<FunctionSymbol, BoundFunctionDeclaration> BindOpenGenericBodiesForTesting(SyntaxTree tree)
    {
        var impl = new BinderImpl(tree, null, new CopelandNpmContractResolver(new CopelandNpmDependencyGraph([])), new CopelandJavaScriptHostContractResolver([]), new CopelandClrMetadataResolver([]), new CopelandPackageContractMap([]), CopelandPackageBackend.Clr, CopelandProjectTypeSet.None, null, null, null);
        _ = impl.Bind();
        return impl.GetOpenGenericBodiesForTesting();
    }

    internal static IReadOnlyDictionary<string, string> AllocateSpecializationNamesForTesting(
        string genericName,
        string displaySuffix,
        IEnumerable<string> semanticIdentities,
        Func<string, string>? hashProvider = null)
        => BinderImpl.AllocateSpecializationNamesForTesting(
            genericName,
            displaySuffix,
            semanticIdentities,
            hashProvider);

    private sealed class Scope(Scope? parent)
    {
        private readonly Dictionary<string, Symbol> _symbols = new(StringComparer.Ordinal);
        public Scope? Parent { get; } = parent;
        public bool TryDeclare(Symbol s) => _symbols.TryAdd(s.Name, s);
        public bool TryDeclare(string localName, Symbol symbol) => _symbols.TryAdd(localName, symbol);
        public bool TryLookup(string n, out Symbol? symbol)
        {
            for (var c = this; c is not null; c = c.Parent)
                if (c._symbols.TryGetValue(n, out symbol)) return true;
            symbol = null; return false;
        }

        public IReadOnlyDictionary<string, Symbol> VisibleSymbols()
        {
            var visible = new Dictionary<string, Symbol>(StringComparer.Ordinal);
            for (var current = this; current is not null; current = current.Parent)
            {
                foreach (var pair in current._symbols)
                {
                    visible.TryAdd(pair.Key, pair.Value);
                }
            }

            return visible;
        }
    }

    private sealed partial class BinderImpl(SyntaxTree tree, CopelandAssetResolver? assetResolver, CopelandNpmContractResolver npmResolver, CopelandJavaScriptHostContractResolver hostResolver, CopelandClrMetadataResolver clrResolver, CopelandPackageContractMap packageContracts, CopelandPackageBackend packageBackend, CopelandProjectTypeSet projectTypes, string? sourcePath, string? moduleIdentity, BoundModuleImports? imports, Copeland.TS.Mir.MirPresentationAdapter? presentationAdapter = null)
    {
        private sealed class BatchBindingContext
        {
            public required SyntaxToken Anchor { get; init; }
            public HashSet<Symbol> LocalBindings { get; } = [];
            public HashSet<Symbol> Captures { get; } = [];
        }

        private sealed class ComponentCaptureContext
        {
            public Dictionary<Symbol, BoundComponentCapture> Captures { get; } = [];
        }

        private const int MaxTypeParametersPerFunction = 8;
        private const int MaxRequirementInterfacesPerTypeParameter = 8;
        private const int MaxNormalizedRequirementFields = 32;
        private const int MaxInterfaceFieldsPerCompilation = 128;
        private const int MaxClosedTypeDepth = 16;
        private const int MaxClosedInstantiationsPerGenericDefinition = 16;
        private const int MaxClosedInstantiationsPerCompilation = 128;
        private const int MaxDiagnosticRequirementFields = 4;
        private const int MaxInferenceMatchDepth = 16;
        private const int MaxInferenceMatchSteps = 128;
        private const int MaxInferenceEvidencePerTypeParameter = 16;
        private const int MaxCallableParameters = 32;
        private const int MaxCallableTypeDepth = 16;
        private const int MaxCallableExpressionNesting = 16;
        private const int MaxLiftedCallableDefinitions = 512;
        private const int MaxCaptureCount = 16;
        private const int MaxClassFields = 64;
        private const int MaxClassAssociatedFunctions = 64;
        private const int MaxPrivateClassAssociatedFunctions = 32;
        private const int MaxClassesPerCompilation = 256;

        private int _loopDepth;
        private readonly Stack<BatchBindingContext> _batchContexts = [];
        private readonly Stack<ComponentCaptureContext> _componentCaptureContexts = [];
        private readonly Dictionary<FunctionSymbol, IReadOnlyList<BoundExpression>> _localPresentationCaptureArguments = [];
        private readonly SyntaxTree _tree = tree.ExpandExecutionFlows();
        private readonly CopelandAssetResolver? _assetResolver = assetResolver;
        private readonly CopelandNpmContractResolver _npmResolver = npmResolver;
        private readonly CopelandJavaScriptHostContractResolver _hostResolver = hostResolver;
        private readonly CopelandClrMetadataResolver _clrResolver = clrResolver;
        private readonly CopelandPackageContractMap _packageContracts = packageContracts;
        private readonly CopelandPackageBackend _packageBackend = packageBackend;
        private readonly CopelandProjectTypeSet _projectTypes = projectTypes;
        private readonly string? _sourcePath = sourcePath;
        private readonly string? _moduleIdentity = moduleIdentity;
        private readonly BoundModuleImports? _imports = imports;
        private readonly DiagnosticBag _diagnostics = new();
        private TextDocumentCompilation _textDocumentCompilation = new([], []);
        private readonly Dictionary<int, BoundTextDocument> _textDocumentsByRootStart = [];
        private readonly Scope _global = new(null);
        private bool _missingNativeMapReported;
        private Scope _scope = null!;
        private FunctionSymbol? _currentFunction;
        private ClassTypeSymbol? _currentClass;
        private readonly List<BoundFunctionDeclaration> _functions = [];
        private readonly List<BoundEnumDeclaration> _enums = [];
        private readonly List<BoundRecordDeclaration> _records = [];
        private readonly List<BoundTableDefinition> _tables = [];
        private readonly List<BoundFlowDefinition> _flows = [];
        private readonly List<PendingFlowUpdateValidation> _pendingFlowUpdateValidations = [];
        private readonly List<BoundTemplateDeclaration> _templates = [];
        private readonly List<BoundLayoutDeclaration> _layouts = [];
        private readonly List<BoundLayoutBinding> _layoutBindings = [];
        private readonly List<BoundComponentDefinition> _componentDefinitions = [];
        private readonly List<BoundComponentInstance> _componentInstances = [];
        private readonly List<HostAttachmentMir> _hostAttachments = [];
        private readonly List<BoundSemanticCallSite> _semanticCallSites = [];
        private readonly Dictionary<string, LayoutSymbol> _layoutSymbols = new(StringComparer.Ordinal);
        private readonly Dictionary<string, LayoutTypeSymbol> _layoutTypeSymbols = new(StringComparer.Ordinal);
        private readonly Dictionary<string, LayerSetSymbol> _layerSetSymbols = new(StringComparer.Ordinal);
        private readonly Dictionary<string, LayoutTypeSymbol> _inferredStreamTypeSymbols = new(StringComparer.Ordinal);
        private readonly List<BoundStatement> _globals = [];
        private readonly List<BoundNpmImport> _npmImports = [];
        private readonly List<BoundNpmComponentImport> _npmComponentImports = [];
        private readonly List<BoundPackageImport> _packageImports = [];
        private readonly List<BoundJavaScriptHostImport> _javaScriptHostImports = [];
        private readonly HashSet<string> _clrNamespaces = new(StringComparer.Ordinal);
        private readonly Dictionary<string, List<Type>> _clrImportedTypes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, EnumTypeSymbol> _enumTypes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, OptionTypeSymbol> _optionTypes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, RecordTypeSymbol> _recordTypes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, ClassTypeSymbol> _classTypes = new(StringComparer.Ordinal);
        private readonly Dictionary<FunctionSymbol, ClassAssociatedFunctionDeclarationSyntax> _classFunctionDeclarations = [];
        private readonly Dictionary<FunctionSymbol, ClassConstructorDeclarationSyntax> _classConstructorDeclarations = [];
        private readonly Dictionary<string, TableTypeSymbol> _tableTypes = new(StringComparer.Ordinal);
        private readonly Dictionary<string, TypeAliasSymbol> _aliases = new(StringComparer.Ordinal);
        private readonly Dictionary<string, InterfaceSymbol> _interfaces = new(StringComparer.Ordinal);
        private readonly Dictionary<string, NominalUnionDeclarationSyntax> _unionDeclarations = new(StringComparer.Ordinal);
        private readonly Dictionary<FunctionSymbol, BoundFunctionDeclaration> _genericBodies = [];
        private readonly Dictionary<string, BoundFunctionDeclaration> _closedInstantiations = new(StringComparer.Ordinal);
        private readonly Dictionary<string, RecordTypeSymbol> _npmTransportRecords = new(StringComparer.Ordinal);
        private readonly Dictionary<string, RecordTypeSymbol> _inferredRecordShapes = new(StringComparer.Ordinal);
        private readonly Dictionary<FunctionSymbol, int> _closedInstantiationCounts = [];
        private readonly Dictionary<string, string> _closedInstantiationNames = new(StringComparer.Ordinal);
        private Dictionary<string, TypeParameterSymbol>? _activeTypeParameters;
        private TypeSymbol? _activeTemplateResultType;
        private int _nextInterfaceId = 1;
        private int _totalInterfaceFieldCount;
        private readonly Dictionary<TypeAliasSymbol, TypeAliasDeclarationSyntax> _aliasDeclarations = [];
        private readonly List<TypeAliasSymbol> _aliasesInDeclarationOrder = [];
        private readonly HashSet<MemberSyntax> _rejectedTypeDeclarations = [];
        private readonly HashSet<VariableSymbol> _tableSingletonVariables = [];
        private EnumTypeSymbol? _tableBoundsErrorType;
        private EnumTypeSymbol? _tableKeyErrorType;
        private bool _usesTableKeyError;
        private EnumTypeSymbol? _tsonEncodeErrorType;
        private readonly Dictionary<TypeSymbol, BoundTsonEncodingPlan> _tsonEncodingPlans = [];
        private bool _usesTsonEncode;
        private readonly List<PropagationTargetContext> _propagationTargets = [];
        private int _nextHandlerId = 1;
        private int _nextRecordTypeId = 1;
        private int _nextTableTypeId = 1;
        private string? _schemaIdentity;
        private TypeAliasDeclarationSyntax? _currentAliasDeclaration;
        private int _nextLiftedCallableId;
        private int _callableExpressionDepth;
        private int _arrowBodyDepth;
        private int _nextOptionBindingId;
        private VariableSymbol? _activeComponentState;
        private HashSet<string>? _activeComponentEventNames;
        private Dictionary<string, VariableSymbol>? _activeComponentEndpoints;
        private FunctionSymbol? _componentEndpointOwner;

        private sealed record PendingFlowUpdateValidation(BoundExpression Expression, SyntaxToken Anchor);

        private sealed class PropagationTargetContext(BoundHandlerId handlerId)
        {
            public BoundHandlerId HandlerId { get; } = handlerId;
            public TypeSymbol? ErrorType { get; set; }
            public bool WasTargeted { get; set; }
        }

        public BoundCompilation Bind()
        {
            ValidatePresentationAdapter();
            if (_projectTypes.HasFlag(CopelandProjectTypeSet.ReactComponents)
                && _projectTypes.HasFlag(CopelandProjectTypeSet.VueComponents))
            {
                _diagnostics.Report("COPE-COMPONENT-RENDERER-0002",
                    "Select one component renderer per project target. Mixed React/Vue ownership requires an explicit host boundary.", 0, 1, _sourcePath);
            }
            _textDocumentCompilation = TextDocumentCompiler.Compile(_tree, _sourcePath ?? "<memory>");
            foreach (BoundTextDocument document in _textDocumentCompilation.Documents)
            {
                _textDocumentsByRootStart[document.Source.Start] = document;
            }
            _scope = _global;
            InitializeModuleOwnedTypeIdentityRange();
            ImportModuleSymbols();
            BindSchemaMetadata(_tree.Root);
            PredeclareTableBoundsError();
            PredeclareTableKeyError();
            PredeclareTableChangeErrors();
            PredeclareTsonEncodeError();
            PredeclareJsonTypes();
            AnalyzeAliasTypeNameCollisions(_tree.Root);
            PredeclareInterfaces(_tree.Root);
            PredeclareAliases(_tree.Root);
            PredeclareRecords(_tree.Root);
            PredeclareClasses(_tree.Root);
            PredeclareTables(_tree.Root);
            PredeclareEnums(_tree.Root);
            PredeclareNominalUnions(_tree.Root);
            PredeclareLayerSets(_tree.Root);
            PredeclareLayoutTypes(_tree.Root);
            PredeclareLayouts(_tree.Root);
            BindClrUsingDirectives(_tree.Root);
            InitializeGenericDeclarations();
            ResolveAliases();
            BindInterfaceBodies(_tree.Root);
            RefreshHostDeclarationRequirements();
            PredeclareFunctions(_tree.Root);
            BindPortableHostImports(_tree.Root);
            BindCopelandPackageImports(_tree.Root);
            BindNpmImports(_tree.Root);
            BindJavaScriptHostImports(_tree.Root);
            BindRecordBodies(_tree.Root);
            RefreshHostRecords();
            PredeclareTemplates(_tree.Root);
            BindClassFields(_tree.Root);
            PredeclareClassMembers(_tree.Root);
            PredeclareContributionStreams(_tree.Root);
            BindEnumBodies(_tree.Root);
            BindNominalUnionBodies(_tree.Root);
            BindTableBodies(_tree.Root);
            BindTemplatePlans();
            BindLayouts();
            BindLayoutBindings(_tree.Root);
            BindStreamBindings(_tree.Root);
            BindModuleContributionStreams();
            ValidateRecordCycles();
            foreach (var generic in _tree.Root.Members.OfType<FunctionDeclarationSyntax>().Where(function => function.TypeParameters.Count > 0 || function.GenericParameters?.Values.Count > 0))
            {
                FunctionSymbol symbol = (FunctionSymbol)_globalLookup(generic.Identifier.Text)!;
                BoundFunctionDeclaration body = BindFunction(generic);
                symbol.GenericBody = body;
                _genericBodies[symbol] = body;
            }
            foreach (var pair in _classFunctionDeclarations.Where(pair => pair.Key.IsGeneric))
            {
                BoundFunctionDeclaration body = BindClassFunction(pair.Key, pair.Value);
                pair.Key.GenericBody = body;
                _genericBodies[pair.Key] = body;
            }
            foreach (var pair in _classConstructorDeclarations)
            {
                _functions.Add(BindClassConstructor(pair.Key, pair.Value));
            }
            foreach (var pair in _classFunctionDeclarations.Where(pair => !pair.Key.IsGeneric))
            {
                _functions.Add(BindClassFunction(pair.Key, pair.Value));
            }
            foreach (var m in _tree.Root.Members)
            {
                if (m is FunctionDeclarationSyntax f && f.TypeParameters.Count == 0 && (f.GenericParameters?.Values.Count ?? 0) == 0
                    && !_functions.Any(function => ReferenceEquals(function.Symbol, _globalLookup(f.Identifier.Text)))) _functions.Add(BindFunction(f));
                else if (m is EnumDeclarationSyntax e && e.Identifier.Text is not ("TableBoundsError" or "TableKeyError" or "TableEditError" or "TableRelationError") && _enumTypes.TryGetValue(e.Identifier.Text, out var enumType)) _enums.Add(new BoundEnumDeclaration(enumType));
                else if (m is NominalUnionDeclarationSyntax union && _enumTypes.TryGetValue(union.Identifier.Text, out var unionType)) _enums.Add(new BoundEnumDeclaration(unionType));
                else if (m is RecordDeclarationSyntax r && r.GenericParameters is null && _recordTypes.TryGetValue(r.Identifier.Text, out var recordType)) _records.Add(new BoundRecordDeclaration(recordType));
                else if (m is ClassDeclarationSyntax c && _classTypes.TryGetValue(c.Identifier.Text, out var classType)) _records.Add(new BoundRecordDeclaration(classType));
            }
            if (_records.Any(record => record.RecordType.Fields.Any(field => field.Type is LengthTypeSymbol)))
            {
                EnsureLengthRecord();
            }
            BindFlows(_tree.Root);
            foreach (GlobalStatementMemberSyntax global in _tree.Root.Members
                .OfType<GlobalStatementMemberSyntax>()
                .Where(global => !IsSchemaDeclaration(global.Statement)))
            {
                _globals.Add(BindStatement(global.Statement));
            }
            if (_tables.Count > 0 && _tableBoundsErrorType is not null)
            {
                _enums.Insert(0, new BoundEnumDeclaration(_tableBoundsErrorType));

            }
            if (_usesTableEditError) _enums.Insert(0, new BoundEnumDeclaration(_tableEditErrorType!));
            if (_usesTableRelationError) _enums.Insert(0, new BoundEnumDeclaration(_tableRelationErrorType!));
            if (_usesTableKeyError)
            {
                _enums.Insert(0, new BoundEnumDeclaration(_tableKeyErrorType!));
            }
            if (_usesTsonEncode && _tsonEncodeErrorType is not null)
            {
                _enums.Insert(0, new BoundEnumDeclaration(_tsonEncodeErrorType));
            }
            DeclareUsedJsonTypes();
            BindComponentCapsules();
            foreach (FunctionSymbol generic in _genericBodies.Keys.Where(function => function.GenericNpmImports is null))
            {
                generic.GenericNpmImports = _npmImports.ToArray();
                generic.GenericNpmComponentImports = _npmComponentImports.ToArray();
                generic.GenericHostImports = _javaScriptHostImports.ToArray();
            }
            foreach (OptionTypeSymbol optionType in _optionTypes.Values.Where(option => !IsOpenOrIllegalTypeArgument(option.ValueType)).OrderBy(type => type.EmissionName, StringComparer.Ordinal))
            {
                _enums.Insert(0, new BoundEnumDeclaration(optionType));
            }
            var program = new BoundProgram(
                    _functions,
                    _enums,
                    _records,
                    _globals,
                    _tables,
                    _tsonEncodingPlans.Values.OrderBy(plan => plan.Id, StringComparer.Ordinal).ToArray(),
                    _npmImports.OrderBy(import => import.Function.PackageName, StringComparer.Ordinal).ThenBy(import => import.Function.ExportName, StringComparer.Ordinal).ThenBy(import => import.Function.Name, StringComparer.Ordinal).ToArray(),
                    _npmComponentImports.OrderBy(import => import.Component.PackageName, StringComparer.Ordinal).ThenBy(import => import.Component.ExportName, StringComparer.Ordinal).ThenBy(import => import.Component.Name, StringComparer.Ordinal).ToArray(),
                    _packageImports.OrderBy(import => import.Function.PackageId, StringComparer.Ordinal).ThenBy(import => import.Function.ModuleSpecifier, StringComparer.Ordinal).ThenBy(import => import.Function.ExportName, StringComparer.Ordinal).ToArray(),
                    _javaScriptHostImports.OrderBy(import => import.Function.ModuleSpecifier, StringComparer.Ordinal).ThenBy(import => import.Function.ExportName, StringComparer.Ordinal).ThenBy(import => import.Function.Name, StringComparer.Ordinal).ToArray(),
                    _clrNamespaces.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                    _sourcePath,
                    _flows,
                    _templates,
                    _layouts,
                    _layoutBindings,
                    _componentDefinitions,
                    _componentInstances,
                    _hostAttachments,
                    _semanticCallSites);
            program.ModuleStreams = _moduleStreams.OrderBy(item => item.Syntax.Identifier.Position).Select(item => item.Symbol).ToArray();
            program.PresentationAdapter = IsCopelandPresentation ? presentationAdapter : null;
            foreach (BoundTemplateDeclaration template in _templates)
            {
                template.Symbol.StaticFunctions = program.Functions;
            }
            ValidateFlowUpdateEffects(program.FunctionEffects);
            program.BatchHelperCalls = _batchHelperCalls ?? [];
            if (_moduleIdentity is null)
            {
                foreach (Diagnostic diagnostic in FunctionEffectClassifier.ValidatePortableHostBatchCalls(program, program.FunctionEffects))
                {
                    _diagnostics.Report(diagnostic.Id, diagnostic.Message, diagnostic.Position, diagnostic.Length, _sourcePath);
                }
            }
            return new BoundCompilation(
                _tree,
                program,
                _tree.Diagnostics.Concat(_diagnostics.Diagnostics).Concat(_textDocumentCompilation.Diagnostics).ToArray(),
                CreateModuleScope(),
                _textDocumentCompilation.Documents);
        }

        /// <summary>
        /// Component capsules deliberately reuse normal functions and the
        /// existing stream binder. A parent sees the call and its assigned host;
        /// only compiler inspection follows a component's private stream.
        /// </summary>
        private void BindComponentCapsules()
        {
            var definitionByFunction = new Dictionary<FunctionSymbol, BoundComponentDefinition>();
            var functionBySymbol = new Dictionary<FunctionSymbol, BoundFunctionDeclaration>();
            foreach (BoundFunctionDeclaration function in _functions
                .Where(function => function.Symbol.ReturnType == PresentationNodeType)
                .OrderBy(function => function.Symbol.StableIdentity, StringComparer.Ordinal))
            {
                BoundLayoutBinding? localStream = FindReturnedStream(function.Body);
                ComponentImplementationKind implementation = ComponentImplementationKind.NativeMachina;
                if (localStream is null)
                {
                    if (IsCopelandPresentation) implementation = ComponentImplementationKind.Copeland;
                    else if (IsVuePresentation) implementation = ComponentImplementationKind.Vue;
                    else implementation = ComponentImplementationKind.React;
                }
                BoundComponentPresentation? presentation = TryGetExplicitForeignPresentation(function.Body);
                if (presentation is null)
                {
                    if (localStream is null && ReturnsCustomElement(function.Body))
                    {
                        presentation = BoundComponentPresentation.CustomElementBridge();
                    }
                    else
                    {
                        if (IsCopelandPresentation) presentation = BoundComponentPresentation.CopelandView(localStream is not null);
                        else if (IsVuePresentation) presentation = BoundComponentPresentation.VueBridge(localStream is not null);
                        else presentation = BoundComponentPresentation.ReactBridge(localStream is not null);
                    }
                }
                AttachmentPlanPayload? payload = TryGetAttachmentPayload(function.Body, presentation);
                BoundComponentStateModel? state = FindComponentState(function);
                var definition = new BoundComponentDefinition(
                    function.Symbol,
                    implementation,
                    localStream,
                    presentation,
                    payload,
                    state);
                _componentDefinitions.Add(definition);
                definitionByFunction.Add(function.Symbol, definition);
                functionBySymbol.Add(function.Symbol, function);
            }

            // A state branch is bound once, while both the function body and
            // the complete component-definition map are available. The
            // browser backend receives this compiler-owned projection and
            // never reinterprets match/switch source at runtime.
            foreach (BoundComponentDefinition definition in _componentDefinitions)
            {
                if (definition.State is null
                    || !functionBySymbol.TryGetValue(definition.Function, out BoundFunctionDeclaration? function))
                {
                    continue;
                }

                definition.State.PresentationBranches = BindPresentationBranches(
                    definition,
                    function,
                    definitionByFunction);
            }

            foreach (BoundLayoutBinding pageBinding in _layoutBindings
                .Where(binding => !binding.IsPrivate)
                .OrderBy(binding => binding.Layout.StableIdentity, StringComparer.Ordinal))
            {
                AddInstancesForBinding(pageBinding, parentComponentInstance: null, new HashSet<FunctionSymbol>());
            }

            void AddInstancesForBinding(
                BoundLayoutBinding binding,
                BoundComponentInstance? parentComponentInstance,
                HashSet<FunctionSymbol> ancestorDefinitions)
            {
                foreach (BoundLayoutBindingEntry entry in binding.Entries)
                {
                    BoundLayoutNode hostNode = FindLayoutNode(binding.Layout.BoundLayout!.Root, entry.Slot.Name)
                        ?? throw new InvalidOperationException($"Binding host '{entry.Slot.Name}' is absent from layout '{binding.Layout.Name}'.");
                    AddInstance(entry.AuthoredComponent, entry.Slot.SemanticPath, hostNode, entry.Syntax.SlotIdentifier.Position);
                }

                foreach (BoundStreamCollection collection in binding.Collections)
                {
                    string host = binding.Layout.Name + "." + collection.Region.Name;
                    for (int index = 0; index < collection.Items.Count; index += 1)
                    {
                        AddInstance(
                            collection.Items[index],
                            host,
                            collection.Region,
                            collection.Syntax.Identifier.Position + index);
                    }
                }

                void AddInstance(BoundExpression expression, string host, BoundLayoutNode hostNode, int authoredPosition)
                {
                    if (expression is not BoundCallExpression call
                        || !definitionByFunction.TryGetValue(call.Function, out BoundComponentDefinition? definition))
                    {
                        return;
                    }

                    if (ancestorDefinitions.Contains(definition.Function))
                    {
                        Report(
                            "COPE-COMPONENT-CAPSULE-0004",
                            $"Component '{definition.Function.Name}' recursively realizes itself through private presentation '{binding.Layout.Name}'. Component-definition recursion is not supported in M1.",
                            binding.Syntax.LayoutIdentifier);
                        return;
                    }

                    ComponentHostCapabilities supplied = GetHostCapabilities(hostNode);
                    ValidateComponentHost(definition, binding, host, supplied, hostNode.Source);
                    int ordinal = _componentInstances.Count(instance => instance.ParentBinding == binding
                        && instance.ParentComponentInstance == parentComponentInstance
                        && instance.ParentHostBox == host);
                    string authoredCallIdentity = binding.Layout.StableIdentity
                        + "::call@"
                        + authoredPosition.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "::ordinal="
                        + ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    string identityPrefix = parentComponentInstance is null
                        ? binding.Layout.StableIdentity
                        : parentComponentInstance.StableIdentity;
                    string identity = identityPrefix + "::component-host::" + host + "::" + authoredCallIdentity;
                    var instance = new BoundComponentInstance(
                        identity,
                        definition,
                        binding,
                        host,
                        call.Arguments,
                        ordinal,
                        authoredCallIdentity,
                        parentComponentInstance,
                        supplied);
                    _componentInstances.Add(instance);
                    _hostAttachments.Add(HostAttachmentMir.Create(instance));

                    // A renderer-host marker is ordinary component source, not
                    // application attachment glue. M0 gives the first item in
                    // each semantic collection its own stable adapter child.
                    if (!binding.IsPrivate
                        && ordinal == 0
                        && definition.RendererAdapter != RendererAdapterIdentity.CustomElement
                        && FindRendererHostDefinition(definition, definitionByFunction, functionBySymbol) is BoundComponentDefinition rendererHost)
                    {
                        string childIdentity = instance.StableIdentity + "::renderer-host::" + rendererHost.Function.StableIdentity;
                        var child = new BoundComponentInstance(
                            childIdentity,
                            rendererHost,
                            binding,
                            host,
                            [],
                            0,
                            instance.AuthoredCallIdentity + "::renderer-host",
                            instance,
                            supplied);
                        _componentInstances.Add(child);
                        _hostAttachments.Add(HostAttachmentMir.Create(child));
                    }

                    if (definition.LocalStream is not { IsPrivate: true } localPresentation)
                    {
                        return;
                    }

                    var descendants = new HashSet<FunctionSymbol>(ancestorDefinitions)
                    {
                        definition.Function,
                    };
                    AddInstancesForBinding(localPresentation, instance, descendants);
                }
            }

            static BoundComponentDefinition? FindRendererHostDefinition(
                BoundComponentDefinition root,
                IReadOnlyDictionary<FunctionSymbol, BoundComponentDefinition> definitions,
                IReadOnlyDictionary<FunctionSymbol, BoundFunctionDeclaration> functions)
            {
                var visited = new HashSet<FunctionSymbol>();
                return VisitDefinition(root);

                BoundComponentDefinition? VisitDefinition(BoundComponentDefinition definition)
                {
                    if (!visited.Add(definition.Function)) return null;
                    if (definition.RendererAdapter == RendererAdapterIdentity.CustomElement && definition.AttachmentPayload is not null)
                    {
                        return definition;
                    }
                    if (definition.LocalStream is BoundLayoutBinding stream)
                    {
                        foreach (BoundLayoutBindingEntry entry in stream.Entries)
                        {
                            BoundComponentDefinition? nested = VisitExpression(entry.Component);
                            if (nested is not null) return nested;
                        }
                    }
                    return functions.TryGetValue(definition.Function, out BoundFunctionDeclaration? function)
                        ? VisitStatement(function.Body)
                        : null;
                }

                BoundComponentDefinition? VisitStatement(BoundStatement statement)
                    => statement switch
                    {
                        BoundBlockStatement block => block.Statements.Select(VisitStatement).FirstOrDefault(result => result is not null),
                        BoundReturnStatement { Expression: not null } @return => VisitExpression(@return.Expression),
                        _ => null,
                    };

                BoundComponentDefinition? VisitExpression(BoundExpression expression)
                    => expression switch
                    {
                        BoundCallExpression call when definitions.TryGetValue(call.Function, out BoundComponentDefinition? nested) => VisitDefinition(nested),
                        BoundReactElementExpression element => element.Children.Select(VisitExpression).Concat(element.Properties.Select(property => VisitExpression(property.Value))).FirstOrDefault(result => result is not null),
                        BoundForeignComponentExpression foreign => VisitExpression(foreign.Payload),
                        _ => null,
                    };
            }
        }

        private BoundComponentStateModel? FindComponentState(BoundFunctionDeclaration function)
        {
            BoundComponentStateDeclaration[] declarations = function.Body.Statements
                .OfType<BoundComponentStateDeclaration>()
                .ToArray();
            if (declarations.Length != 1)
            {
                return null;
            }

            BoundComponentStateDeclaration declaration = declarations[0];
            BoundComponentEventTransition[] transitions = function.Body.Statements
                .OfType<BoundComponentEventHandler>()
                .Select(handler => new BoundComponentEventTransition(
                    handler.Name,
                    function.Symbol.StableIdentity + "::event::" + handler.Name,
                    handler.Parameters,
                    handler.NextState,
                    handler.Effects))
                .ToArray();
            ValidateComponentEffectCompletions(transitions);
            foreach (BoundComponentEffect effect in transitions.SelectMany(transition => transition.Effects))
            {
                if (function.Symbol.UsesComponentEndpoints)
                {
                    if (effect.IsDefaultPhase) effect.Phase = ComponentCompletionPhase.StateCommitted;
                }
                else if (effect.Invocation.Type != PrimitiveTypeSymbol.Void)
                {
                    Report("COPE-COMPONENT-EFFECT-0102", "Effect '" + effect.Invocation.Function.Name
                        + "' must return void in the legacy component profile; use a React endpoint owner for typed results.", effect.Anchor);
                }
            }
            return new BoundComponentStateModel(declaration.State, declaration.Initializer, transitions);
        }

        private void ValidateComponentEffectCompletions(IReadOnlyList<BoundComponentEventTransition> transitions)
        {
            var events = transitions.ToDictionary(transition => transition.Name, StringComparer.Ordinal);
            foreach (BoundComponentEventTransition transition in transitions)
            {
                foreach (BoundComponentEffect effect in transition.Effects)
                {
                    BoundComponentEffectCompletion? completion = effect.Completion;
                    if (completion is null)
                    {
                        continue;
                    }

                    if (!events.TryGetValue(completion.EventName, out BoundComponentEventTransition? target))
                    {
                        Report("COPE-COMPONENT-EFFECT-0103", "Effect completion event '" + completion.EventName + "' is not declared by this component.", completion.Anchor);
                        continue;
                    }

                    if (completion.Arguments.Count != target.Parameters.Count)
                    {
                        Report("COPE-COMPONENT-EFFECT-0104", "Effect completion event '" + completion.EventName + "' expects " + target.Parameters.Count + " argument(s), got " + completion.Arguments.Count + ".", completion.Anchor);
                        continue;
                    }

                    for (int index = 0; index < completion.Arguments.Count; index += 1)
                    {
                        if (!IsAssignable(target.Parameters[index].Type, completion.Arguments[index].Type))
                        {
                            Report("COPE-COMPONENT-EFFECT-0105", "Effect completion argument " + (index + 1) + " for event '" + completion.EventName + "' must have type '" + target.Parameters[index].Type.Name + "', got '" + completion.Arguments[index].Type.Name + "'.", completion.Anchor);
                        }
                    }
                }
            }
        }

        private static IReadOnlyList<BoundPresentationBranch> BindPresentationBranches(
            BoundComponentDefinition owner,
            BoundFunctionDeclaration function,
            IReadOnlyDictionary<FunctionSymbol, BoundComponentDefinition> definitions)
        {
            if (owner.State is null || FindReturnedExpression(function.Body) is not BoundMatchExpression match
                || match.Scrutinee is not BoundVariableExpression { Variable: var state }
                || !ReferenceEquals(state, owner.State.State))
            {
                return [];
            }

            var branches = new List<BoundPresentationBranch>();
            for (int armIndex = 0; armIndex < match.Arms.Count; armIndex += 1)
            {
                BoundMatchArm arm = match.Arms[armIndex];
                string branchIdentity = owner.StableIdentity
                    + "::presentation-branch::"
                    + arm.Case.Name
                    + "::"
                    + armIndex.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var calls = new List<BoundPresentationChildCall>();
                int callOrdinal = 0;
                CollectChildCalls(arm.Expression, calls, branchIdentity, ref callOrdinal, definitions);
                branches.Add(new BoundPresentationBranch(branchIdentity, arm.Case.Name, arm.Expression, calls));
            }

            return branches;
        }

        private static void CollectChildCalls(
            BoundExpression expression,
            List<BoundPresentationChildCall> calls,
            string branchIdentity,
            ref int callOrdinal,
            IReadOnlyDictionary<FunctionSymbol, BoundComponentDefinition> definitions)
        {
            if (expression is BoundCallExpression call
                && definitions.TryGetValue(call.Function, out BoundComponentDefinition? definition))
            {
                string identity = branchIdentity
                    + "::call::"
                    + callOrdinal.ToString(System.Globalization.CultureInfo.InvariantCulture);
                callOrdinal += 1;
                calls.Add(new BoundPresentationChildCall(identity, definition, call));
                return;
            }

            switch (expression)
            {
                case BoundReactElementExpression element:
                    foreach (BoundReactProperty property in element.Properties)
                    {
                        CollectChildCalls(property.Value, calls, branchIdentity, ref callOrdinal, definitions);
                    }
                    foreach (BoundExpression child in element.Children)
                    {
                        CollectChildCalls(child, calls, branchIdentity, ref callOrdinal, definitions);
                    }
                    break;
                case BoundForeignComponentExpression foreign:
                    CollectChildCalls(foreign.Payload, calls, branchIdentity, ref callOrdinal, definitions);
                    break;
            }
        }

        private static ComponentHostCapabilities GetHostCapabilities(BoundLayoutNode host)
        {
            ComponentHostCapabilities capabilities =
                ComponentHostCapabilities.FillAssignedBox |
                ComponentHostCapabilities.RendererAttachment |
                ComponentHostCapabilities.StableMountPoint |
                ComponentHostCapabilities.ResolvedWidth |
                ComponentHostCapabilities.ResolvedHeight;
            if (host.ResolvedOverflow.Policy == LayoutOverflowPolicy.Clip)
            {
                capabilities |= ComponentHostCapabilities.Clip;
            }
            if (host.ResolvedOverflow.Policy is LayoutOverflowPolicy.Auto or LayoutOverflowPolicy.Scroll)
            {
                capabilities |= ComponentHostCapabilities.Scroll |
                    ComponentHostCapabilities.ScrollX |
                    ComponentHostCapabilities.ScrollY;
            }
            else if (host.ResolvedOverflow.Policy == LayoutOverflowPolicy.ScrollX)
            {
                capabilities |= ComponentHostCapabilities.Scroll | ComponentHostCapabilities.ScrollX;
            }
            else if (host.ResolvedOverflow.Policy == LayoutOverflowPolicy.ScrollY)
            {
                capabilities |= ComponentHostCapabilities.Scroll | ComponentHostCapabilities.ScrollY;
            }

            return capabilities;
        }

        private void ValidateComponentHost(
            BoundComponentDefinition definition,
            BoundLayoutBinding binding,
            string host,
            ComponentHostCapabilities supplied,
            MachinaSourceSpan source)
        {
            IReadOnlyList<RendererAdapterValidation> validations = RendererAdapterContracts.Validate(
                definition.RendererAdapter,
                definition.RequiredContentCapabilities,
                supplied,
                definition.Presentation.PayloadContract);
            if (validations.Count == 0)
            {
                return;
            }

            var anchor = new SyntaxToken(SyntaxKind.IdentifierToken, source.Start, host, null);
            foreach (RendererAdapterValidation validation in validations)
            {
                Report(
                    validation.Id,
                    $"Component '{definition.Function.Name}' cannot attach to host '{binding.Layout.Name}.{host}'. {validation.Message} Supplied: '{supplied}'.",
                    anchor);
            }
        }

        private BoundLayoutBinding? FindReturnedStream(BoundStatement statement)
        {
            return statement switch
            {
                BoundBlockStatement block => block.Statements.Select(FindReturnedStream).FirstOrDefault(binding => binding is not null),
                BoundIfStatement conditional => FindReturnedStream(conditional.ThenStatement) ?? (conditional.ElseStatement is null ? null : FindReturnedStream(conditional.ElseStatement)),
                BoundReturnStatement { Expression: BoundCallExpression call } => _layoutBindings.FirstOrDefault(binding => binding.RuntimeFunction == call.Function),
                _ => null,
            };
        }

        private static bool ReturnsCustomElement(BoundStatement statement)
        {
            return statement switch
            {
                BoundBlockStatement block => block.Statements.Any(ReturnsCustomElement),
                BoundIfStatement conditional => ReturnsCustomElement(conditional.ThenStatement)
                    || conditional.ElseStatement is not null && ReturnsCustomElement(conditional.ElseStatement),
                BoundReturnStatement { Expression: not null } @return => IsCustomElementPresentation(@return.Expression),
                _ => false,
            };
        }

        private static bool IsCustomElementPresentation(BoundExpression expression)
            => expression switch
            {
                BoundReactElementExpression { ElementType: BoundLiteralExpression { Value: string name } } element
                    => name.Contains('-', StringComparison.Ordinal)
                        || element.Properties.Any(property => property.Name == "data-copeland-renderer-tag"),
                BoundMatchExpression match => match.Arms.Any(arm => IsCustomElementPresentation(arm.Expression)),
                _ => false,
            };

        private static AttachmentPlanPayload? TryGetAttachmentPayload(
            BoundStatement statement,
            BoundComponentPresentation presentation)
        {
            if (presentation.RendererAdapter != RendererAdapterIdentity.CustomElement)
            {
                return null;
            }

            BoundExpression? expression = FindReturnedExpression(statement);
            if (expression is BoundMatchExpression match)
            {
                expression = match.Arms.FirstOrDefault()?.Expression;
            }
            if (expression is BoundForeignComponentExpression foreign)
            {
                expression = foreign.Payload;
            }
            if (expression is not BoundReactElementExpression
                {
                    IsIntrinsic: true,
                    ElementType: BoundLiteralExpression { Value: string tagName },
                } element)
            {
                return null;
            }

            BoundReactProperty? label = element.Properties.SingleOrDefault(property => property.Name == "label" || property.Name == "data-copeland-renderer-label");
            if (label is not null && label.Value is not BoundLiteralExpression { Value: string })
            {
                return null;
            }
            string? labelValue = label?.Value is BoundLiteralExpression { Value: string value }
                ? value
                : null;
            BoundReactProperty? tag = element.Properties.SingleOrDefault(property => property.Name == "data-copeland-renderer-tag");
            if (tag?.Value is BoundLiteralExpression { Value: string markerTag })
            {
                return new AttachmentPlanPayload(markerTag, labelValue, " [data-copeland-renderer-host='CustomElement']");
            }
            return new AttachmentPlanPayload(tagName, labelValue);
        }

        private static BoundExpression? FindReturnedExpression(BoundStatement statement)
            => statement switch
            {
                BoundReturnStatement { Expression: not null } @return => @return.Expression,
                BoundBlockStatement block => block.Statements.Select(FindReturnedExpression).FirstOrDefault(expression => expression is not null),
                BoundIfStatement conditional => FindReturnedExpression(conditional.ThenStatement)
                    ?? (conditional.ElseStatement is null ? null : FindReturnedExpression(conditional.ElseStatement)),
                _ => null,
            };

        private static BoundComponentPresentation? TryGetExplicitForeignPresentation(BoundStatement statement)
        {
            return statement switch
            {
                BoundBlockStatement block => block.Statements
                    .Select(TryGetExplicitForeignPresentation)
                    .FirstOrDefault(presentation => presentation is not null),
                BoundIfStatement conditional => TryGetExplicitForeignPresentation(conditional.ThenStatement)
                    ?? (conditional.ElseStatement is null ? null : TryGetExplicitForeignPresentation(conditional.ElseStatement)),
                BoundReturnStatement { Expression: BoundForeignComponentExpression foreign }
                    => BoundComponentPresentation.ForeignBridge(foreign.Adapter),
                _ => null,
            };
        }

        private IEnumerable<BoundTableDefinition> AvailableTableDefinitions => _tables.Concat(_imports?.Tables ?? []);

        private void ImportModuleSymbols()
        {
            if (_imports is null) return;
            foreach (var pair in _imports.Declarations)
            {
                if (!_global.TryDeclare(pair.Key, pair.Value)) continue;
                if (pair.Value is VariableSymbol variable)
                {
                    switch (variable.Type)
                    {
                        case RecordTypeSymbol record: _recordTypes[pair.Key] = record; break;
                        case EnumTypeSymbol @enum: _enumTypes[pair.Key] = @enum; break;
                        case TableTypeSymbol table:
                            _tableTypes[pair.Key] = table;
                            _tableSingletonVariables.Add(variable);
                            break;
                    }
                }
            }
            foreach (var pair in _imports.Aliases) _aliases[pair.Key] = pair.Value;
            foreach (var pair in _imports.Interfaces) _interfaces[pair.Key] = pair.Value;
            foreach (var pair in _imports.GenericBodies) _genericBodies[pair.Key] = pair.Value;
        }

        private void InitializeModuleOwnedTypeIdentityRange()
        {
            if (_moduleIdentity is null) return;
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(_moduleIdentity));
            int bucket = ((hash[0] << 16) | (hash[1] << 8) | hash[2]) % 1_000_000;
            // The range is a deterministic encoding of the logical module path,
            // not source ordering or a generated class name. A module's local
            // declaration counter occupies only its own range.
            _nextRecordTypeId = checked(bucket * 1_000 + 1);
            _nextTableTypeId = checked(bucket * 1_000 + 1);
        }

        private BoundModuleScope CreateModuleScope()
        {
            var imported = _imports?.Declarations.Keys.ToHashSet(StringComparer.Ordinal) ?? [];
            var declarations = _global.VisibleSymbols()
                .Where(pair => !imported.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            var aliases = _aliases.Where(pair => _imports is null || !_imports.Aliases.ContainsKey(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            var interfaces = _interfaces.Where(pair => _imports is null || !_imports.Interfaces.ContainsKey(pair.Key))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            return new BoundModuleScope(_moduleIdentity ?? _sourcePath ?? "<standalone>", declarations, aliases, interfaces, new Dictionary<FunctionSymbol, BoundFunctionDeclaration>(_genericBodies),
                _tables.Concat(_imports?.Tables ?? []).DistinctBy(table => table.TableType.Id).ToArray());
        }

        public IReadOnlyDictionary<FunctionSymbol, BoundFunctionDeclaration> GetOpenGenericBodiesForTesting()
            => new Dictionary<FunctionSymbol, BoundFunctionDeclaration>(_genericBodies);

        private Symbol? _globalLookup(string name)
        {
            _global.TryLookup(name, out var symbol);
            return symbol;
        }

        private void AnalyzeAliasTypeNameCollisions(CompilationUnitSyntax root)
        {
            var owners = new Dictionary<string, MemberSyntax>(StringComparer.Ordinal);
            foreach (var member in root.Members)
            {
                string? name = member switch
                {
                    TypeAliasDeclarationSyntax alias => alias.Identifier.Text,
                    NominalUnionDeclarationSyntax union => union.Identifier.Text,
                    RecordDeclarationSyntax record => record.Identifier.Text,
                    EnumDeclarationSyntax @enum => @enum.Identifier.Text,
                    TableDeclarationSyntax table => table.Identifier.Text,
                    InterfaceDeclarationSyntax @interface => @interface.Identifier.Text,
                    _ => null
                };

                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                if (!owners.TryGetValue(name, out var owner))
                {
                    owners.Add(name, member);
                    continue;
                }

                if (member is NominalUnionDeclarationSyntax || owner is NominalUnionDeclarationSyntax)
                {
                    SyntaxToken anchor = GetTypeDeclarationName(member);
                    Report(
                        "COPE-UNION-0005",
                        $"Type name '{name}' is already declared in this compilation unit.",
                        anchor);
                    _rejectedTypeDeclarations.Add(member);
                }
                else if (member is TypeAliasDeclarationSyntax || owner is TypeAliasDeclarationSyntax || member is InterfaceDeclarationSyntax || owner is InterfaceDeclarationSyntax)
                {
                    SyntaxToken anchor = GetTypeDeclarationName(member);
                    Report(
                        "COPE-ALIAS-0003",
                        $"Type name '{name}' is already declared in this compilation unit.",
                        anchor);
                    _rejectedTypeDeclarations.Add(member);
                }
            }
        }

        private static SyntaxToken GetTypeDeclarationName(MemberSyntax declaration)
        {
            return declaration switch
            {
                TypeAliasDeclarationSyntax alias => alias.Identifier,
                NominalUnionDeclarationSyntax union => union.Identifier,
                RecordDeclarationSyntax record => record.Identifier,
                EnumDeclarationSyntax @enum => @enum.Identifier,
                TableDeclarationSyntax table => table.Identifier,
                InterfaceDeclarationSyntax @interface => @interface.Identifier,
                _ => throw new InvalidOperationException("Expected a type declaration.")
            };
        }

        private void PredeclareInterfaces(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<InterfaceDeclarationSyntax>())
            {
                if (_rejectedTypeDeclarations.Contains(declaration) || string.IsNullOrEmpty(declaration.Identifier.Text)) continue;
                if (_interfaces.ContainsKey(declaration.Identifier.Text)) continue;
                _interfaces.Add(declaration.Identifier.Text, new InterfaceSymbol(declaration.Identifier.Text, _nextInterfaceId++));
            }
        }

        private void BindInterfaceBodies(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<InterfaceDeclarationSyntax>())
            {
                if (!_interfaces.TryGetValue(declaration.Identifier.Text, out var @interface)) continue;
                if (declaration.Fields.Count == 0)
                {
                    Report("COPE-INTERFACE-0001", "Interfaces must declare at least one field.", declaration.Identifier);
                }
                using var genericContext = EnterHostParameters(@interface.TypeParameters);
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var field in declaration.Fields)
                {
                    if (!field.HasExplicitType || !field.HasTerminator || field.UnsupportedTokens.Count > 0)
                    {
                        Report("COPE-INTERFACE-0002", $"Interface field '{field.Identifier.Text}' must be a readable field with an explicit type and semicolon.", field.Identifier);
                    }
                    if (!names.Add(field.Identifier.Text))
                    {
                        Report("COPE-INTERFACE-0003", $"Duplicate field '{field.Identifier.Text}' in interface '{@interface.Name}'.", field.Identifier);
                        continue;
                    }
                    var type = field.HasExplicitType
                        ? BindType(field.Type, field.Identifier, "COPE-INTERFACE-0004", "interface field")
                        : PrimitiveTypeSymbol.Error;
                    if (type == PrimitiveTypeSymbol.Void)
                    {
                        Report("COPE-INTERFACE-0004", $"Interface field '{field.Identifier.Text}' has an illegal type '{type.Name}'.", field.Identifier);
                    }
                    @interface.AddField(new RequirementFieldSymbol(field.Identifier.Text, type, @interface.Fields.Count));
                    _totalInterfaceFieldCount++;
                    if (_totalInterfaceFieldCount > MaxInterfaceFieldsPerCompilation)
                    {
                        Report("COPE-INTERFACE-0006", $"The compilation exceeded the {MaxInterfaceFieldsPerCompilation} interface-field limit.", field.Identifier);
                    }
                }
            }
        }

        private void PredeclareAliases(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<TypeAliasDeclarationSyntax>())
            {
                if (_rejectedTypeDeclarations.Contains(declaration)
                    || string.IsNullOrEmpty(declaration.Identifier.Text))
                {
                    continue;
                }

                if (_enumTypes.ContainsKey(declaration.Identifier.Text))
                {
                    Report(
                        "COPE-ALIAS-0003",
                        $"Type name '{declaration.Identifier.Text}' is compiler-owned or already declared.",
                        declaration.Identifier);
                    continue;
                }

                var alias = new TypeAliasSymbol(declaration.Identifier.Text);
                _aliases.Add(alias.Name, alias);
                _aliasDeclarations.Add(alias, declaration);
                _aliasesInDeclarationOrder.Add(alias);
            }
        }

        private void ResolveAliases()
        {
            var declarationIndices = _aliasesInDeclarationOrder
                .Select((alias, index) => (alias, index))
                .ToDictionary(item => item.alias, item => item.index);
            var dependencies = new Dictionary<TypeAliasSymbol, IReadOnlyList<TypeAliasSymbol>>();
            var dependents = new Dictionary<TypeAliasSymbol, List<TypeAliasSymbol>>();

            foreach (var alias in _aliasesInDeclarationOrder)
            {
                var aliasDependencies = CollectAliasDependencies(_aliasDeclarations[alias].TargetType)
                    .Distinct()
                    .OrderBy(dependency => declarationIndices[dependency])
                    .ToArray();
                dependencies.Add(alias, aliasDependencies);
                dependents.Add(alias, []);
            }

            foreach (var alias in _aliasesInDeclarationOrder)
            {
                foreach (var dependency in dependencies[alias])
                {
                    dependents[dependency].Add(alias);
                }
            }

            DetectAliasCycles(dependencies, declarationIndices);

            var remainingDependencies = dependencies.ToDictionary(
                item => item.Key,
                item => item.Value.Count);
            var ready = new SortedSet<int>();
            for (var index = 0; index < _aliasesInDeclarationOrder.Count; index++)
            {
                if (remainingDependencies[_aliasesInDeclarationOrder[index]] == 0)
                {
                    ready.Add(index);
                }
            }

            while (ready.Count > 0)
            {
                int index = ready.Min;
                ready.Remove(index);
                TypeAliasSymbol alias = _aliasesInDeclarationOrder[index];
                ResolveAliasTarget(alias);

                foreach (var dependent in dependents[alias])
                {
                    remainingDependencies[dependent]--;
                    if (remainingDependencies[dependent] == 0)
                    {
                        ready.Add(declarationIndices[dependent]);
                    }
                }
            }

            foreach (var alias in _aliasesInDeclarationOrder)
            {
                if (!alias.IsResolved)
                {
                    alias.CanonicalType = PrimitiveTypeSymbol.Error;
                    alias.IsResolved = true;
                }
            }
        }

        private IReadOnlyList<TypeAliasSymbol> CollectAliasDependencies(TypeSyntax root)
        {
            var dependencies = new List<TypeAliasSymbol>();
            var pending = new Stack<TypeSyntax>();
            var visited = new HashSet<TypeSyntax>(ReferenceEqualityComparer.Instance);
            pending.Push(root);

            while (pending.Count > 0)
            {
                TypeSyntax type = pending.Pop();
                if (!visited.Add(type))
                {
                    continue;
                }
                switch (type)
                {
                    case IdentifierTypeSyntax identifier
                        when _aliases.TryGetValue(identifier.Identifier.Text, out var alias):
                        dependencies.Add(alias);
                        foreach (var parameter in alias.TypeParameters)
                        {
                            if (parameter.DefaultTypeSyntax is { } defaultType)
                            {
                                pending.Push(defaultType);
                            }
                        }
                        break;
                    case IdentifierTypeSyntax identifier when _recordTypes.TryGetValue(identifier.Identifier.Text, out var record):
                        foreach (var parameter in record.TypeParameters)
                        {
                            if (parameter.DefaultTypeSyntax is { } defaultType)
                            {
                                pending.Push(defaultType);
                            }
                        }
                        break;
                    case QualifiedRowTypeSyntax qualified
                        when _aliases.TryGetValue(qualified.TableIdentifier.Text, out var alias):
                        dependencies.Add(alias);
                        break;
                    case ArrayTypeSyntax array:
                        pending.Push(array.ElementType);
                        break;
                    case GenericTypeSyntax generic:
                        if (_aliases.TryGetValue(generic.Identifier.Text, out var genericAlias))
                        {
                            dependencies.Add(genericAlias);
                        }
                        foreach (var argument in generic.TypeArguments)
                        {
                            pending.Push(argument);
                        }
                        IReadOnlyList<TypeParameterSymbol> parameters = _recordTypes.TryGetValue(generic.Identifier.Text, out var genericRecord)
                            ? genericRecord.TypeParameters : genericAlias?.TypeParameters ?? [];
                        foreach (var parameter in parameters.Skip(generic.TypeArguments.Count))
                        {
                            if (parameter.DefaultTypeSyntax is { } defaultType)
                            {
                                pending.Push(defaultType);
                            }
                        }
                        break;
                    case ColumnTypeSyntax column:
                        pending.Push(column.ElementType);
                        break;
                    case ParenthesizedTypeSyntax parenthesized:
                        pending.Push(parenthesized.Type);
                        break;
                    case ResultTypeSyntax result:
                        pending.Push(result.ErrorType);
                        pending.Push(result.SuccessType);
                        break;
                    case CallableTypeSyntax callable:
                        pending.Push(callable.ReturnType);
                        foreach (var parameter in callable.Parameters) pending.Push(parameter.Type);
                        break;
                }
            }

            return dependencies;
        }

        private void DetectAliasCycles(
            IReadOnlyDictionary<TypeAliasSymbol, IReadOnlyList<TypeAliasSymbol>> dependencies,
            IReadOnlyDictionary<TypeAliasSymbol, int> declarationIndices)
        {
            var states = _aliasesInDeclarationOrder.ToDictionary(alias => alias, _ => 0);
            var reportedCycleAliases = new HashSet<TypeAliasSymbol>();

            foreach (var start in _aliasesInDeclarationOrder)
            {
                if (states[start] != 0)
                {
                    continue;
                }

                var stack = new List<AliasVisitFrame>();
                states[start] = 1;
                stack.Add(new AliasVisitFrame(start));

                while (stack.Count > 0)
                {
                    AliasVisitFrame frame = stack[^1];
                    IReadOnlyList<TypeAliasSymbol> aliasDependencies = dependencies[frame.Alias];
                    if (frame.NextDependencyIndex >= aliasDependencies.Count)
                    {
                        states[frame.Alias] = 2;
                        stack.RemoveAt(stack.Count - 1);
                        continue;
                    }

                    TypeAliasSymbol dependency = aliasDependencies[frame.NextDependencyIndex];
                    frame.NextDependencyIndex++;
                    if (states[dependency] == 0)
                    {
                        states[dependency] = 1;
                        stack.Add(new AliasVisitFrame(dependency));
                        continue;
                    }

                    if (states[dependency] != 1)
                    {
                        continue;
                    }

                    int cycleStart = stack.FindIndex(item => ReferenceEquals(item.Alias, dependency));
                    if (cycleStart < 0)
                    {
                        continue;
                    }

                    var cycle = stack
                        .Skip(cycleStart)
                        .Select(item => item.Alias)
                        .ToList();
                    if (cycle.Any(reportedCycleAliases.Contains))
                    {
                        continue;
                    }

                    foreach (var cycleAlias in cycle)
                    {
                        reportedCycleAliases.Add(cycleAlias);
                    }

                    int primaryIndex = cycle
                        .Select((alias, index) => (alias, index))
                        .MinBy(item => declarationIndices[item.alias])
                        .index;
                    var orderedCycle = cycle
                        .Skip(primaryIndex)
                        .Concat(cycle.Take(primaryIndex))
                        .ToArray();
                    TypeAliasSymbol primary = orderedCycle[0];
                    string path = FormatAliasCyclePath(orderedCycle);
                    Report(
                        "COPE-ALIAS-0005",
                        $"Type alias cycle for '{primary.Name}': {path}.",
                        _aliasDeclarations[primary].Identifier);
                }
            }
        }

        private static string FormatAliasCyclePath(IReadOnlyList<TypeAliasSymbol> cycle)
        {
            const int maximumDisplayedAliases = 16;
            if (cycle.Count <= maximumDisplayedAliases)
            {
                return string.Join(" -> ", cycle.Select(alias => alias.Name).Append(cycle[0].Name));
            }

            return string.Join(" -> ", cycle.Take(maximumDisplayedAliases).Select(alias => alias.Name))
                + " -> ... -> "
                + cycle[0].Name;
        }

        private void ResolveAliasTarget(TypeAliasSymbol alias)
        {
            TypeAliasDeclarationSyntax declaration = _aliasDeclarations[alias];
            using var genericContext = EnterHostParameters(alias.TypeParameters);
            _currentAliasDeclaration = declaration;
            try
            {
                alias.CanonicalType = BindType(
                    declaration.TargetType,
                    declaration.Identifier,
                    "COPE-ALIAS-0004",
                    "type alias");
                alias.IsResolved = true;
            }
            finally
            {
                _currentAliasDeclaration = null;
            }
        }

        private sealed class AliasVisitFrame(TypeAliasSymbol alias)
        {
            public TypeAliasSymbol Alias { get; } = alias;
            public int NextDependencyIndex { get; set; }
        }

        private void PredeclareTsonEncodeError()
        {
            var errorType = new EnumTypeSymbol("TsonEncodeError");
            errorType.AddCase(new EnumCaseSymbol("InvalidUnicode", errorType, []));
            errorType.AddCase(new EnumCaseSymbol("OutputLimitExceeded", errorType, []));
            _tsonEncodeErrorType = errorType;
            _enumTypes.Add(errorType.Name, errorType);
            _global.TryDeclare(new VariableSymbol(errorType.Name, errorType, true));
        }

        private EnumTypeSymbol UseEnumType(EnumTypeSymbol enumType)
        {
            if (enumType == _tableEditErrorType) _usesTableEditError = true;
            if (enumType == _tableRelationErrorType) _usesTableRelationError = true;
            if (enumType == _tableKeyErrorType)
            {
                _usesTableKeyError = true;
            }
            return enumType;
        }

        private void PredeclareTableKeyError()
        {
            var errorType = new EnumTypeSymbol("TableKeyError", "intrinsic:TableKeyError");
            errorType.AddCase(new EnumCaseSymbol("NotFound", errorType, []));
            _tableKeyErrorType = errorType;
            _enumTypes.Add(errorType.Name, errorType);
            _global.TryDeclare(new VariableSymbol(errorType.Name, errorType, true));
        }

        private void PredeclareTableBoundsError()
        {
            var tableBoundsError = new EnumTypeSymbol("TableBoundsError");
            tableBoundsError.AddCase(new EnumCaseSymbol(
                "InvalidIndex",
                tableBoundsError,
                [new EnumPayloadFieldSymbol("index", PrimitiveTypeSymbol.Number)]));
            tableBoundsError.AddCase(new EnumCaseSymbol(
                "OutOfBounds",
                tableBoundsError,
                [
                    new EnumPayloadFieldSymbol("index", PrimitiveTypeSymbol.Number),
                    new EnumPayloadFieldSymbol("rowCount", PrimitiveTypeSymbol.Number),
                ]));
            _tableBoundsErrorType = tableBoundsError;
            _enumTypes.Add(tableBoundsError.Name, tableBoundsError);
            _global.TryDeclare(new VariableSymbol(tableBoundsError.Name, tableBoundsError, true));
        }

        private void PredeclareTables(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<TableDeclarationSyntax>())
            {
                if (_rejectedTypeDeclarations.Contains(declaration))
                {
                    continue;
                }

                if (ReportReservedJsonName(declaration.Identifier))
                {
                    continue;
                }
                if (declaration.Identifier.Text == "TsonEncodeError")
                {
                    Report(
                        "COPE-TSON-ENCODE-0001",
                        "'TsonEncodeError' is a compiler-owned TSON encoding error enum.",
                        declaration.Identifier);
                    continue;
                }
                string? identity = CreateDeclarationStableIdentity(declaration.Identifier.Text);
                var table = new TableTypeSymbol(declaration.Identifier.Text, new TableTypeId(_nextTableTypeId++), identity);
                var tableSingleton = new VariableSymbol(table.Name, table, true);
                if (!_global.TryDeclare(tableSingleton) || _tableTypes.ContainsKey(table.Name))
                {
                    Report("COPE-TABLE-0002", $"Duplicate table declaration '{table.Name}'.", declaration.Identifier);
                    continue;
                }
                _tableTypes.Add(table.Name, table);
                _tableSingletonVariables.Add(tableSingleton);
            }
        }

        private void BindTableBodies(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<TableDeclarationSyntax>())
            {
                if (!_tableTypes.TryGetValue(declaration.Identifier.Text, out var table)) continue;
                if (declaration.DerivedClause is not null)
                {
                    continue;
                }
                if (declaration.Columns.Count == 0) Report("COPE-TABLE-0003", "A table requires at least one column.", declaration.Identifier);
                if (declaration.AssetClause is not null)
                {
                    if (declaration.RowsInitializer is not null)
                    {
                        Report("COPE-ROWS-0002", "Row initializers cannot be combined with asset data.", declaration.Identifier);
                        continue;
                    }
                    BindAssetTableBody(declaration, table);
                    continue;
                }
                if (!ValidateRowInitializers(declaration))
                {
                    continue;
                }
                var names = new HashSet<string>(StringComparer.Ordinal);
                var columns = new List<BoundTableColumnDefinition>();
                int? rowCount = null;
                foreach (TableColumnSyntax columnSyntax in declaration.Columns)
                {
                    int? statedLength = StatedInitializerLength(TableRowInitializers.Column(declaration, columnSyntax));
                    if (statedLength is not null)
                    {
                        if (rowCount is not null && rowCount != statedLength)
                        {
                            Report("COPE-TABLE-0008", "Table columns must have equal lengths.", columnSyntax.Identifier);
                        }
                        rowCount ??= statedLength;
                    }
                }
                foreach (var columnSyntax in declaration.Columns)
                {
                    if (!names.Add(columnSyntax.Identifier.Text)) { Report("COPE-TABLE-0004", $"Duplicate column '{columnSyntax.Identifier.Text}'.", columnSyntax.Identifier); continue; }
                    TypeSymbol? explicitType = columnSyntax.ExplicitType is null ? null : BindType(columnSyntax.ExplicitType, columnSyntax.Identifier, "COPE-TABLE-0019", "table column");
                    ArrayLiteralExpressionSyntax cellSyntax = TableRowInitializers.Column(declaration, columnSyntax);
                    if (columnSyntax.ExplicitType is null && cellSyntax.Elements.Count == 0)
                    {
                        Report("COPE-TABLE-0005", "An empty table column requires an explicit element type.", columnSyntax.Identifier);
                    }
                    var initializer = (BoundArrayExpression)BindArrayInitializer(
                        cellSyntax,
                        explicitType is null ? null : new ArrayTypeSymbol(explicitType),
                        rowCount);
                    var boundCells = initializer.Elements;
                    var elementType = explicitType ?? boundCells.FirstOrDefault()?.Type ?? PrimitiveTypeSymbol.Error;
                    if (ContainsCallable(elementType))
                    {
                        Report("COPE-CALL-0009", "Callable types are not supported in record tables.", columnSyntax.Identifier);
                    }
                    if (!IsEligibleTableCellType(elementType, [], out bool isCyclic))
                    {
                        string diagnosticId = isCyclic ? "COPE-TABLE-0010" : "COPE-TABLE-0009";
                        string message = isCyclic
                            ? "Table column element types cannot be recursive or cyclic."
                            : "Table column element types must be deeply immutable.";
                        Report(diagnosticId, message, columnSyntax.Identifier);
                    }
                    var cells = new List<BoundTableConstant>();
                    foreach (var cell in boundCells)
                    {
                        var constant = BindTableConstant(cell);
                        if (constant is null) Report("COPE-TABLE-0009", "Table cells must be static deeply immutable constants.", columnSyntax.Identifier);
                        else cells.Add(constant);
                        if (!TypeFacts.AreEquivalent(elementType, cell.Type)) Report(explicitType is null ? "COPE-TABLE-0006" : "COPE-TABLE-0007", $"Table column '{columnSyntax.Identifier.Text}' has an incompatible cell type.", columnSyntax.Identifier);
                    }
                    if (rowCount is not null && rowCount != initializer.Length) Report("COPE-TABLE-0008", "Table columns must have equal lengths.", columnSyntax.Identifier);
                    var column = new TableColumnSymbol(columnSyntax.Identifier.Text, new TableColumnId(table.Id, table.Columns.Count), elementType);
                    table.AddColumn(column);
                    DeclareTableColumnIdentity(table, column, columnSyntax);
                    IReadOnlyList<BoundTableConstant> logicalCells = initializer.Counts is null || cells.Count != boundCells.Count
                        ? cells
                        : new Copeland.TS.Mir.InitializerSequence<BoundTableConstant>(cells, initializer.Counts);
                    columns.Add(new BoundTableColumnDefinition(column, logicalCells));
                }
                table.RowCount = rowCount ?? 0;
                _tables.Add(new BoundTableDefinition(table, columns, table.RowCount, declaration.IsExported));
            }

            // Relationship declarations on authored relations are bound before
            // derived plans so joins consume compiler-known facts, never syntax.
            ValidateTableRelationships(root);

            var pendingDerived = root.Members
                .OfType<TableDeclarationSyntax>()
                .Where(declaration => declaration.DerivedClause is not null)
                .ToList();
            bool madeProgress;
            do
            {
                madeProgress = false;
                foreach (TableDeclarationSyntax declaration in pendingDerived.ToArray())
                {
                    DerivedTableClauseSyntax clause = declaration.DerivedClause!;
                    if (!_tableTypes.TryGetValue(clause.SourceIdentifier.Text, out TableTypeSymbol? source))
                    {
                        Report("COPE-DERIVE-0001", $"Derived table source '{clause.SourceIdentifier.Text}' is not a table relation.", clause.SourceIdentifier);
                        pendingDerived.Remove(declaration);
                        continue;
                    }
                    DerivedTableJoinSyntax? missingJoin = clause.Joins.FirstOrDefault(join => !_tableTypes.ContainsKey(join.RelationIdentifier.Text));
                    if (missingJoin is not null)
                    {
                        Report("COPE-JOIN-0001", $"Joined relation '{missingJoin.RelationIdentifier.Text}' does not exist.", missingJoin.RelationIdentifier);
                        pendingDerived.Remove(declaration);
                        continue;
                    }
                    if (source.Columns.Count == 0
                        || clause.Joins.Any(join => !_tableTypes.TryGetValue(join.RelationIdentifier.Text, out TableTypeSymbol? relation) || relation.Columns.Count == 0))
                    {
                        continue;
                    }
                    if (_tableTypes.TryGetValue(declaration.Identifier.Text, out var table))
                    {
                        BindDerivedTableBody(declaration, table);
                    }
                    pendingDerived.Remove(declaration);
                    madeProgress = true;
                }
            }
            while (madeProgress && pendingDerived.Count > 0);

            foreach (TableDeclarationSyntax declaration in pendingDerived)
            {
                Report("COPE-DERIVE-0008", $"Derived table '{declaration.Identifier.Text}' participates in a recursive derivation cycle.", declaration.DerivedClause!.SourceIdentifier);
            }

        }

        private void BindDerivedTableBody(TableDeclarationSyntax declaration, TableTypeSymbol table)
        {
            DerivedTableClauseSyntax clause = declaration.DerivedClause!;
            if (!_tableTypes.TryGetValue(clause.SourceIdentifier.Text, out TableTypeSymbol? source)
                || source.Columns.Count == 0)
            {
                Report("COPE-DERIVE-0001", $"Derived table source '{clause.SourceIdentifier.Text}' is not an available table relation.", clause.SourceIdentifier);
                return;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var projections = new List<BoundDerivedTableColumnDefinition>();
            IReadOnlyList<BoundDerivedTableLocal> locals = [];
            var joins = BindDerivedTableJoins(clause, source);
            var relationAliases = joins.ToDictionary(join => join.Alias, join => join.JoinedTable, StringComparer.Ordinal);
            relationAliases.Add(clause.AliasIdentifier.Text, source);
            Scope previousScope = _scope;
            _scope = new Scope(_global);
            try
            {
                _scope.TryDeclare(new VariableSymbol(clause.AliasIdentifier.Text, source.RowType, true));
                foreach (BoundDerivedTableJoin join in joins)
                {
                    _scope.TryDeclare(new VariableSymbol(join.Alias, join.JoinedTable.RowType, true));
                }
                locals = BindDerivedLocals(clause, relationAliases);
                var localValues = locals.ToDictionary(local => local.Variable, local => local.Expression);
                foreach (DerivedTableColumnSyntax projection in clause.Columns)
                {
                    if (!names.Add(projection.Identifier.Text))
                    {
                        Report("COPE-DERIVE-0003", $"Duplicate derived output column '{projection.Identifier.Text}'.", projection.Identifier);
                        continue;
                    }

                    TypeSymbol? explicitType = projection.ExplicitType is null
                        ? null
                        : BindType(projection.ExplicitType, projection.Identifier, "COPE-DERIVE-0005", "derived table column");
                    BoundExpression expression = BindExpression(projection.Expression, explicitType);
                    TypeSymbol resultType = explicitType ?? expression.Type;
                    if (!TypeFacts.AreEquivalent(resultType, expression.Type))
                    {
                        Report("COPE-DERIVE-0005", $"Derived column '{projection.Identifier.Text}' does not match its declared type.", projection.Identifier);
                    }
                    if (!IsEligibleTableCellType(resultType, [], out _))
                    {
                        Report("COPE-DERIVE-0006", $"Derived column '{projection.Identifier.Text}' has unsupported table element type '{resultType.Name}'.", projection.Identifier);
                    }
                    if (!IsDerivedExpressionPure(expression))
                    {
                        Report("COPE-DERIVE-0007", "Derived table expressions must be pure scalar expressions.", projection.Identifier);
                    }

                    var column = new TableColumnSymbol(projection.Identifier.Text, new TableColumnId(table.Id, table.Columns.Count), resultType);
                    table.AddColumn(column);
                    (string? copiedSourceColumn, TableColumnSymbol? copiedColumn, string? copiedAlias) = GetCopiedDerivedColumn(expression, relationAliases, clause.AliasIdentifier.Text, localValues);
                    if (copiedColumn is not null)
                    {
                        if (copiedAlias == clause.AliasIdentifier.Text && copiedColumn == source.KeyColumn)
                        {
                            table.TryDeclareKey(column);
                        }
                        if (copiedColumn.Reference is TableReferenceSymbol copiedReference)
                        {
                            column.Reference = new TableReferenceSymbol(table, column, copiedReference.TargetTable, copiedReference.TargetKey);
                        }
                    }
                    projections.Add(new BoundDerivedTableColumnDefinition(
                        column,
                        expression,
                        copiedSourceColumn,
                        CollectDerivedSourceColumns(expression, clause.AliasIdentifier.Text, localValues),
                        CollectDerivedRelationships(expression, joins, localValues),
                        projection.Identifier.Position));
                }
            }
            finally
            {
                _scope = previousScope;
            }

            if (projections.Count == 0)
            {
                Report("COPE-DERIVE-0002", "A derived table requires at least one output column.", declaration.Identifier);
            }
            table.RowCount = source.RowCount;
            _tables.Add(new BoundDerivedTableDefinition(table, source, clause.AliasIdentifier.Text, joins, projections, table.RowCount, declaration.IsExported, locals));
        }

        private IReadOnlyList<BoundDerivedTableJoin> BindDerivedTableJoins(DerivedTableClauseSyntax clause, TableTypeSymbol source)
        {
            var available = new Dictionary<string, TableTypeSymbol>(StringComparer.Ordinal)
            {
                [clause.AliasIdentifier.Text] = source,
            };
            var joins = new List<BoundDerivedTableJoin>();
            foreach (DerivedTableJoinSyntax syntax in clause.Joins)
            {
                if (!available.TryAdd(syntax.AliasIdentifier.Text, null!))
                {
                    Report("COPE-JOIN-0002", $"Derived join alias '{syntax.AliasIdentifier.Text}' duplicates an existing relation alias.", syntax.AliasIdentifier);
                    continue;
                }
                if (!_tableTypes.TryGetValue(syntax.RelationIdentifier.Text, out TableTypeSymbol? joined))
                {
                    Report("COPE-JOIN-0001", $"Joined relation '{syntax.RelationIdentifier.Text}' does not exist.", syntax.RelationIdentifier);
                    continue;
                }
                if (!available.TryGetValue(syntax.ReferenceAliasIdentifier.Text, out TableTypeSymbol? referenceOwner)
                    && !string.Equals(syntax.ReferenceAliasIdentifier.Text, syntax.AliasIdentifier.Text, StringComparison.Ordinal))
                {
                    Report("COPE-JOIN-0006", $"Join reference alias '{syntax.ReferenceAliasIdentifier.Text}' is not available before this join.", syntax.ReferenceAliasIdentifier);
                    continue;
                }

                TableTypeSymbol fieldOwner = string.Equals(syntax.ReferenceAliasIdentifier.Text, syntax.AliasIdentifier.Text, StringComparison.Ordinal)
                    ? joined
                    : referenceOwner!;
                TableColumnSymbol? referenceColumn = fieldOwner.Columns.SingleOrDefault(column => column.Name == syntax.ReferenceColumnIdentifier.Text);
                if (referenceColumn?.Reference is not TableReferenceSymbol relationship)
                {
                    Report("COPE-JOIN-0003", $"'{fieldOwner.Name}.{syntax.ReferenceColumnIdentifier.Text}' is not a declared table reference.", syntax.ReferenceColumnIdentifier);
                    continue;
                }

                bool sourceReferencesJoined = !string.Equals(syntax.ReferenceAliasIdentifier.Text, syntax.AliasIdentifier.Text, StringComparison.Ordinal)
                    && relationship.SourceTable == fieldOwner
                    && relationship.TargetTable == joined;
                KeyValuePair<string, TableTypeSymbol>[] targetAliases = string.Equals(syntax.ReferenceAliasIdentifier.Text, syntax.AliasIdentifier.Text, StringComparison.Ordinal)
                    ? available.Where(pair => pair.Value == relationship.TargetTable).ToArray()
                    : [];
                bool joinedReferencesSource = relationship.SourceTable == joined && targetAliases.Length == 1;
                if (relationship.SourceTable == joined && targetAliases.Length > 1)
                {
                    Report("COPE-JOIN-0005", $"Declared reference '{relationship.SourceTable.Name}.{relationship.SourceColumn.Name}' has multiple available target aliases; select the existing alias explicitly.", syntax.ReferenceAliasIdentifier);
                    continue;
                }
                if (!sourceReferencesJoined && !joinedReferencesSource)
                {
                    Report("COPE-JOIN-0004", $"Declared reference '{relationship.SourceTable.Name}.{relationship.SourceColumn.Name}' does not connect alias '{syntax.ReferenceAliasIdentifier.Text}' and joined relation '{joined.Name}'.", syntax.ReferenceColumnIdentifier);
                    continue;
                }

                TableColumnSymbol lookupColumn = sourceReferencesJoined ? relationship.SourceColumn : relationship.TargetKey;
                TableColumnSymbol joinedLookupColumn = sourceReferencesJoined ? relationship.TargetKey : relationship.SourceColumn;
                bool isOneToOne = relationship.SourceTable.KeyColumn?.Id == relationship.SourceColumn.Id;
                joins.Add(new BoundDerivedTableJoin(
                    joined,
                    syntax.AliasIdentifier.Text,
                    relationship,
                    sourceReferencesJoined ? syntax.ReferenceAliasIdentifier.Text : targetAliases[0].Key,
                    lookupColumn,
                    joinedLookupColumn,
                    isOneToOne,
                    syntax.JoinKeyword.Position));
                available[syntax.AliasIdentifier.Text] = joined;
            }
            return joins;
        }

        private static bool IsDerivedExpressionPure(BoundExpression expression)
            => expression switch
            {
                BoundLiteralExpression or BoundVariableExpression or BoundErrorExpression or BoundStaticExpression => true,
                BoundUnaryExpression unary => IsDerivedExpressionPure(unary.Operand),
                BoundBinaryExpression binary => IsDerivedExpressionPure(binary.Left) && IsDerivedExpressionPure(binary.Right),
                BoundNumericConversionExpression conversion => IsDerivedExpressionPure(conversion.Operand),
                BoundIfExpression conditional => IsDerivedExpressionPure(conditional.Condition)
                    && IsDerivedExpressionPure(conditional.ThenExpression) && IsDerivedExpressionPure(conditional.ElseExpression),
                BoundMatchExpression match => IsDerivedExpressionPure(match.Scrutinee)
                    && match.Arms.All(arm => IsDerivedExpressionPure(arm.Expression)),
                BoundResultMatchExpression match => IsDerivedExpressionPure(match.Scrutinee)
                    && IsDerivedExpressionPure(match.OkExpression) && IsDerivedExpressionPure(match.ErrExpression),
                BoundTableRowFieldAccessExpression access => IsDerivedExpressionPure(access.Receiver),
                BoundRecordFieldAccessExpression access => IsDerivedExpressionPure(access.Receiver),
                BoundRecordConstructionExpression record => record.Initializers.All(field => IsDerivedExpressionPure(field.Value)),
                BoundRecordWithExpression record => IsDerivedExpressionPure(record.Source)
                    && record.Replacements.All(field => IsDerivedExpressionPure(field.Value)),
                BoundEnumValueExpression value => value.Arguments.All(IsDerivedExpressionPure),
                BoundArrayExpression array => array.Elements.All(IsDerivedExpressionPure),
                BoundOkExpression ok => IsDerivedExpressionPure(ok.Payload),
                BoundErrExpression err => IsDerivedExpressionPure(err.Payload),
                BoundUnitExpression => true,
                _ => false,
            };

        private static (string? Name, TableColumnSymbol? Column, string? Alias) GetCopiedDerivedColumn(
            BoundExpression expression,
            IReadOnlyDictionary<string, TableTypeSymbol> aliases,
            string sourceAlias,
            IReadOnlyDictionary<VariableSymbol, BoundExpression> locals)
        {
            while (expression is BoundVariableExpression local && locals.TryGetValue(local.Variable, out BoundExpression? value))
            {
                expression = value;
            }
            if (expression is BoundTableRowFieldAccessExpression access
                && access.Receiver is BoundVariableExpression variable)
            {
                if (aliases.TryGetValue(variable.Variable.Name, out TableTypeSymbol? table))
                {
                    TableColumnSymbol? column = table.Columns.SingleOrDefault(candidate => candidate.Id == access.Field.Id.ColumnId);
                    return (variable.Variable.Name == sourceAlias ? access.Field.Name : variable.Variable.Name + "." + access.Field.Name, column, variable.Variable.Name);
                }
            }
            return (null, null, null);
        }

        private static IReadOnlyList<string> CollectDerivedSourceColumns(BoundExpression expression, string sourceAlias, IReadOnlyDictionary<VariableSymbol, BoundExpression> locals)
        {
            var columns = new HashSet<string>(StringComparer.Ordinal);
            VisitDerivedInputs(expression, locals, access =>
            {
                if (access.Receiver is BoundVariableExpression variable)
                {
                    columns.Add(variable.Variable.Name == sourceAlias ? access.Field.Name : variable.Variable.Name + "." + access.Field.Name);
                }
            });
            return columns.OrderBy(name => name, StringComparer.Ordinal).ToArray();
        }

        private static IReadOnlyList<BoundDerivedTableJoin> CollectDerivedRelationships(BoundExpression expression, IReadOnlyList<BoundDerivedTableJoin> joins, IReadOnlyDictionary<VariableSymbol, BoundExpression> locals)
        {
            var aliases = new HashSet<string>(StringComparer.Ordinal);
            VisitDerivedInputs(expression, locals, access =>
            {
                if (access.Receiver is BoundVariableExpression variable)
                {
                    aliases.Add(variable.Variable.Name);
                }
            });
            return joins.Where(join => aliases.Contains(join.Alias)).ToArray();
        }

        private static void VisitDerivedInputs(
            BoundExpression expression,
            IReadOnlyDictionary<VariableSymbol, BoundExpression> locals,
            Action<BoundTableRowFieldAccessExpression> visitField)
        {
            var visited = new HashSet<VariableSymbol>();
            Visit(expression);

            void Visit(BoundExpression candidate)
            {
                switch (candidate)
                {
                    case BoundVariableExpression variable when locals.TryGetValue(variable.Variable, out BoundExpression? value):
                        if (visited.Add(variable.Variable)) Visit(value);
                        break;
                    case BoundTableRowFieldAccessExpression access:
                        visitField(access);
                        Visit(access.Receiver);
                        break;
                    case BoundBinaryExpression binary:
                        Visit(binary.Left);
                        Visit(binary.Right);
                        break;
                    case BoundUnaryExpression unary:
                        Visit(unary.Operand);
                        break;
                    case BoundNumericConversionExpression conversion:
                        Visit(conversion.Operand);
                        break;
                    case BoundIfExpression conditional:
                        Visit(conditional.Condition);
                        Visit(conditional.ThenExpression);
                        Visit(conditional.ElseExpression);
                        break;
                    case BoundMatchExpression match:
                        Visit(match.Scrutinee);
                        foreach (BoundMatchArm arm in match.Arms) Visit(arm.Expression);
                        break;
                    case BoundResultMatchExpression match:
                        Visit(match.Scrutinee);
                        Visit(match.OkExpression);
                        Visit(match.ErrExpression);
                        break;
                    case BoundRecordFieldAccessExpression access:
                        Visit(access.Receiver);
                        break;
                    case BoundRecordConstructionExpression record:
                        foreach (BoundRecordFieldInitializer field in record.Initializers) Visit(field.Value);
                        break;
                    case BoundRecordWithExpression record:
                        Visit(record.Source);
                        foreach (BoundRecordFieldInitializer field in record.Replacements) Visit(field.Value);
                        break;
                    case BoundEnumValueExpression value:
                        foreach (BoundExpression argument in value.Arguments) Visit(argument);
                        break;
                    case BoundArrayExpression array:
                        foreach (BoundExpression element in array.Elements) Visit(element);
                        break;
                    case BoundOkExpression ok:
                        Visit(ok.Payload);
                        break;
                    case BoundErrExpression err:
                        Visit(err.Payload);
                        break;
                }
            }
        }

        private void DeclareTableColumnIdentity(
            TableTypeSymbol table,
            TableColumnSymbol column,
            TableColumnSyntax syntax)
        {
            if (syntax.KeyKeyword is null)
            {
                return;
            }

            if (!IsSupportedTableIdentityScalar(column.Type))
            {
                Report(
                    "COPE-TABLE-0031",
                    $"Table key '{table.Name}.{column.Name}' must use an exact supported scalar type (int, string, or boolean).",
                    syntax.Identifier);
            }

            if (!table.TryDeclareKey(column))
            {
                Report(
                    "COPE-TABLE-0032",
                    $"Table '{table.Name}' already declares key '{table.KeyColumn!.Name}'; M0 supports one key column per table.",
                    syntax.KeyKeyword);
            }
        }

        private void ValidateTableRelationships(CompilationUnitSyntax root)
        {
            var declarations = new Dictionary<string, TableDeclarationSyntax>(StringComparer.Ordinal);
            foreach (TableDeclarationSyntax declaration in root.Members.OfType<TableDeclarationSyntax>())
            {
                declarations.TryAdd(declaration.Identifier.Text, declaration);
            }
            BoundTableDefinition[] tableDefinitions = _tables
                .DistinctBy(definition => definition.TableType.Id)
                .ToArray();
            var definitions = tableDefinitions.ToDictionary(definition => definition.TableType.Id);

            foreach (BoundTableDefinition definition in tableDefinitions)
            {
                TableTypeSymbol table = definition.TableType;
                if (!declarations.TryGetValue(table.Name, out TableDeclarationSyntax? declaration))
                {
                    continue;
                }

                if (table.KeyColumn is not null
                    && TryGetBoundColumn(definition, table.KeyColumn, out BoundTableColumnDefinition? keyColumn))
                {
                    TableColumnSyntax? keySyntax = declaration.Columns.SingleOrDefault(column => column.Identifier.Text == keyColumn!.Column.Name);
                    if (keySyntax is not null)
                    {
                        ValidateUniqueKeyValues(table, keyColumn!.Cells, keySyntax.Identifier);
                    }
                }

                foreach (TableColumnSyntax columnSyntax in declaration.Columns)
                {
                    if (columnSyntax.ReferenceKeyword is null
                        || !TryGetTableColumn(table, columnSyntax.Identifier.Text, out TableColumnSymbol? sourceColumn))
                    {
                        continue;
                    }

                    BindTableReference(
                        definition,
                        sourceColumn!,
                        columnSyntax,
                        definitions);
                }
            }
        }

        private void BindTableReference(
            BoundTableDefinition sourceDefinition,
            TableColumnSymbol sourceColumn,
            TableColumnSyntax syntax,
            IReadOnlyDictionary<TableTypeId, BoundTableDefinition> definitions)
        {
            string targetTableName = syntax.ReferencedTableIdentifier?.Text ?? string.Empty;
            string targetColumnName = syntax.ReferencedColumnIdentifier?.Text ?? string.Empty;
            if (!_tableTypes.TryGetValue(targetTableName, out TableTypeSymbol? targetTable))
            {
                Report("COPE-TABLE-0033", $"Referenced table '{targetTableName}' does not exist.", syntax.ReferencedTableIdentifier ?? syntax.Identifier);
                return;
            }

            TableColumnSymbol? targetColumn = targetTable.Columns.SingleOrDefault(column => column.Name == targetColumnName);
            if (targetColumn is null)
            {
                Report("COPE-TABLE-0034", $"Referenced column '{targetTable.Name}.{targetColumnName}' does not exist.", syntax.ReferencedColumnIdentifier ?? syntax.Identifier);
                return;
            }

            if (targetTable.KeyColumn?.Id != targetColumn.Id)
            {
                Report("COPE-TABLE-0035", $"Reference target '{targetTable.Name}.{targetColumn.Name}' must be the declared table key.", syntax.ReferencedColumnIdentifier ?? syntax.Identifier);
                return;
            }

            if (!TypeFacts.AreEquivalent(sourceColumn.Type, targetColumn.Type))
            {
                Report("COPE-TABLE-0036", $"Reference '{sourceDefinition.TableType.Name}.{sourceColumn.Name}' has type '{sourceColumn.Type.Name}', which is incompatible with key '{targetTable.Name}.{targetColumn.Name}' of type '{targetColumn.Type.Name}'.", syntax.Identifier);
                return;
            }

            var reference = new TableReferenceSymbol(sourceDefinition.TableType, sourceColumn, targetTable, targetColumn);
            sourceColumn.Reference = reference;
            if (TryGetBoundColumn(sourceDefinition, sourceColumn, out BoundTableColumnDefinition? sourceValues)
                && definitions.TryGetValue(targetTable.Id, out BoundTableDefinition? targetDefinition)
                && TryGetBoundColumn(targetDefinition, targetColumn, out BoundTableColumnDefinition? targetValues))
            {
                ValidateReferenceValues(reference, sourceValues!.Cells, targetValues!.Cells, syntax.Identifier);
            }
        }

        private void ValidateUniqueKeyValues(
            TableTypeSymbol table,
            IReadOnlyList<BoundTableConstant> values,
            SyntaxToken anchor)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (BoundTableConstant value in values)
            {
                if (!TryGetTableIdentityValue(value, out string? identity))
                {
                    continue;
                }

                if (!seen.Add(identity!))
                {
                    Report("COPE-TABLE-0037", $"Table key '{table.Name}.{table.KeyColumn!.Name}' contains duplicate authored value {FormatTableIdentityValue(identity!)}.", anchor);
                }
            }
        }

        private void ValidateReferenceValues(
            TableReferenceSymbol reference,
            IReadOnlyList<BoundTableConstant> sourceValues,
            IReadOnlyList<BoundTableConstant> targetValues,
            SyntaxToken anchor)
        {
            var targetIdentities = targetValues
                .Select(value => TryGetTableIdentityValue(value, out string? identity) ? identity : null)
                .Where(identity => identity is not null)
                .Cast<string>()
                .ToHashSet(StringComparer.Ordinal);
            foreach (BoundTableConstant value in sourceValues)
            {
                if (TryGetTableIdentityValue(value, out string? identity) && !targetIdentities.Contains(identity!))
                {
                    Report("COPE-TABLE-0038", $"Reference '{reference.SourceTable.Name}.{reference.SourceColumn.Name}' contains unresolved authored value {FormatTableIdentityValue(identity!)}; no '{reference.TargetTable.Name}.{reference.TargetKey.Name}' key matches it.", anchor);
                }
            }
        }

        private static bool TryGetBoundColumn(BoundTableDefinition definition, TableColumnSymbol column, out BoundTableColumnDefinition? boundColumn)
        {
            boundColumn = definition.Columns.SingleOrDefault(candidate => candidate.Column.Id == column.Id);
            return boundColumn is not null;
        }

        private static bool TryGetTableColumn(TableTypeSymbol table, string name, out TableColumnSymbol? column)
        {
            column = table.Columns.SingleOrDefault(candidate => candidate.Name == name);
            return column is not null;
        }

        private static bool IsSupportedTableIdentityScalar(TypeSymbol type)
            => TypeFacts.AreEquivalent(type, PrimitiveTypeSymbol.Int)
                || TypeFacts.AreEquivalent(type, PrimitiveTypeSymbol.String)
                || TypeFacts.AreEquivalent(type, PrimitiveTypeSymbol.Boolean);

        private static bool TryGetTableIdentityValue(BoundTableConstant constant, out string? value)
        {
            value = constant is BoundTableLiteralConstant literal
                ? literal.Value switch
                {
                    int number => "int:" + number.ToString(CultureInfo.InvariantCulture),
                    string text => "string:" + text,
                    bool boolean => "boolean:" + (boolean ? "true" : "false"),
                    _ => null,
                }
                : null;
            return value is not null;
        }

        private static string FormatTableIdentityValue(string value)
            => value[(value.IndexOf(':') + 1)..];

        private void BindAssetTableBody(
            TableDeclarationSyntax declaration,
            TableTypeSymbol table)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var sourceColumns = new List<(TableColumnSyntax Syntax, TableColumnSymbol Symbol)>();
            foreach (var columnSyntax in declaration.Columns)
            {
                if (!names.Add(columnSyntax.Identifier.Text))
                {
                    Report(
                        "COPE-TABLE-0004",
                        $"Duplicate column '{columnSyntax.Identifier.Text}'.",
                        columnSyntax.Identifier);
                    continue;
                }

                if (columnSyntax.ExplicitType is null)
                {
                    Report(
                        "COPE-TSON-TABLE-0002",
                        "An asset-backed table column requires an explicit element type.",
                        columnSyntax.Identifier);
                }

                if (columnSyntax.HasInlineData || columnSyntax.EqualsToken is not null)
                {
                    Report(
                        "COPE-TSON-ASSET-0001",
                        "An asset-backed table declaration cannot also contain inline column data.",
                        columnSyntax.EqualsToken ?? columnSyntax.Identifier);
                }

                TypeSymbol elementType = columnSyntax.ExplicitType is null
                    ? PrimitiveTypeSymbol.Error
                    : BindType(
                        columnSyntax.ExplicitType,
                        columnSyntax.Identifier,
                        "COPE-TABLE-0019",
                        "table column");
                if (!IsEligibleTsonTableCellType(elementType))
                {
                    Report(
                        "COPE-TSON-TABLE-0004",
                        $"Asset-backed table column type '{elementType.Name}' is not in the supported TSON table cell family.",
                        columnSyntax.Identifier);
                }

                var column = new TableColumnSymbol(
                    columnSyntax.Identifier.Text,
                    new TableColumnId(table.Id, table.Columns.Count),
                    elementType);
                table.AddColumn(column);
                DeclareTableColumnIdentity(table, column, columnSyntax);
                sourceColumns.Add((columnSyntax, column));
            }

            if (_diagnostics.Diagnostics.Any(diagnostic =>
                    diagnostic.Position >= declaration.RecordKeyword.Position
                    && diagnostic.Position <= declaration.CloseBraceToken.Position))
            {
                _tables.Add(new BoundTableDefinition(
                    table,
                    sourceColumns.Select(column => new BoundTableColumnDefinition(column.Symbol, [])).ToArray(),
                    0,
                    declaration.IsExported));
                return;
            }

            if (!TryReadTableAsset(declaration, out TsonDocument? document, out SyntaxToken? assetAnchor))
            {
                _tables.Add(new BoundTableDefinition(
                    table,
                    sourceColumns.Select(column => new BoundTableColumnDefinition(column.Symbol, [])).ToArray(),
                    0,
                    declaration.IsExported));
                return;
            }

            var tsonTable = (TsonTable)document!.Root;
            if (!ValidateTsonTableSchema(
                    document.Catalog,
                    tsonTable,
                    table,
                    sourceColumns,
                    assetAnchor!))
            {
                _tables.Add(new BoundTableDefinition(
                    table,
                    sourceColumns.Select(column => new BoundTableColumnDefinition(column.Symbol, [])).ToArray(),
                    0,
                    declaration.IsExported));
                return;
            }

            var columns = new List<BoundTableColumnDefinition>(sourceColumns.Count);
            for (var columnIndex = 0; columnIndex < sourceColumns.Count; columnIndex++)
            {
                var sourceColumn = sourceColumns[columnIndex].Symbol;
                var assetColumn = tsonTable.Columns[columnIndex];
                var cells = new List<BoundTableConstant>(assetColumn.Cells.Count);
                foreach (var value in assetColumn.Cells)
                {
                    if (!TryLowerTsonValue(
                            value,
                            sourceColumn.Type,
                            "table asset",
                            assetAnchor!,
                            out BoundExpression? expression))
                    {
                        continue;
                    }

                    BoundTableConstant? constant = BindTableConstant(expression!);
                    if (constant is null)
                    {
                        Report(
                            "COPE-TSON-TABLE-0004",
                            $"Asset cell in column '{sourceColumn.Name}' could not be projected to a closed table constant.",
                            assetAnchor!);
                        continue;
                    }

                    cells.Add(constant);
                }
                columns.Add(new BoundTableColumnDefinition(sourceColumn, cells));
            }

            table.RowCount = tsonTable.RowCount;
            _tables.Add(new BoundTableDefinition(table, columns, table.RowCount, declaration.IsExported));
        }

        private bool TryReadTableAsset(
            TableDeclarationSyntax declaration,
            out TsonDocument? document,
            out SyntaxToken? assetAnchor)
        {
            document = null;
            assetAnchor = declaration.AssetClause?.FromToken;
            CallExpressionSyntax call = declaration.AssetClause!.AssetCall;
            if (call.Target is not NameExpressionSyntax intrinsic
                || intrinsic.IdentifierToken.Text != "tsonAsset")
            {
                Report(
                    "COPE-TSON-ASSET-0001",
                    "An asset-backed table declaration requires the reserved 'tsonAsset' intrinsic.",
                    declaration.AssetClause.FromToken);
                return false;
            }

            if (call.Arguments.Count != 1
                || call.Arguments[0] is not LiteralExpressionSyntax pathLiteral
                || pathLiteral.LiteralToken.Kind != SyntaxKind.StringToken)
            {
                Report(
                    "COPE-TSON-ASSET-0001",
                    "A table 'tsonAsset' clause requires exactly one string-literal relative path.",
                    call.OpenParenToken);
                return false;
            }

            assetAnchor = pathLiteral.LiteralToken;
            if (_schemaIdentity is null)
            {
                Report(
                    "COPE-TSON-ASSET-0004",
                    "An asset-backed table requires one valid top-level '$schema' declaration.",
                    declaration.AssetClause.FromToken);
                return false;
            }

            if (_assetResolver is null)
            {
                Report(
                    "COPE-TSON-ASSET-0002",
                    "This compilation has no source path, compilation root, and asset source for resolving TSON assets.",
                    pathLiteral.LiteralToken);
                return false;
            }

            string authoredPath = (string)pathLiteral.LiteralToken.Value!;
            if (!_assetResolver.TryResolve(authoredPath, out var asset, out string? resolutionError))
            {
                Report(
                    "COPE-TSON-ASSET-0002",
                    resolutionError ?? "The TSON table asset could not be resolved.",
                    pathLiteral.LiteralToken);
                return false;
            }

            TsonDocumentProfile profile = asset!.NormalizedPath.EndsWith(
                ".obj.ts",
                StringComparison.OrdinalIgnoreCase)
                ? TsonDocumentProfile.ObjectTypeScript
                : TsonDocumentProfile.CanonicalTson;
            TsonReadResult read = TsonDocumentReader.ReadSelfDescribed(asset.SourceText, profile);
            if (!read.Success)
            {
                foreach (var diagnostic in read.SyntaxDiagnostics)
                {
                    _diagnostics.Report(
                        diagnostic.Id,
                        $"TSON asset '{asset.NormalizedPath}': {diagnostic.Message}",
                        diagnostic.Position,
                        Math.Max(1, diagnostic.Length),
                        asset.NormalizedPath);
                }
                foreach (var diagnostic in read.Diagnostics)
                {
                    _diagnostics.Report(
                        diagnostic.Code,
                        $"TSON asset '{asset.NormalizedPath}': {diagnostic.Message}",
                        diagnostic.Position,
                        Math.Max(1, diagnostic.Length),
                        asset.NormalizedPath);
                }
                return false;
            }

            if (read.Document!.Root is not TsonTable)
            {
                Report(
                    "COPE-TSON-TABLE-0001",
                    "An asset-backed record table requires one table-root TSON document.",
                    pathLiteral.LiteralToken);
                return false;
            }

            document = read.Document;
            return true;
        }

        private static BoundTableConstant? BindTableConstant(BoundExpression expression)
            => expression switch
            {
                BoundLiteralExpression literal when literal.Value is not null => new BoundTableLiteralConstant(literal.Value, literal.Type),
                BoundUnaryExpression { OperatorKind: SyntaxKind.MinusToken, Operand: BoundLiteralExpression literal }
                    when literal.Type == PrimitiveTypeSymbol.Int && literal.Value is int integer => new BoundTableLiteralConstant(-integer, expression.Type),
                BoundUnaryExpression { OperatorKind: SyntaxKind.MinusToken, Operand: BoundLiteralExpression literal }
                    when TypeFacts.IsFloat(literal.Type) && literal.Value is IConvertible number => new BoundTableLiteralConstant(-number.ToDouble(System.Globalization.CultureInfo.InvariantCulture), expression.Type),
                BoundEnumValueExpression value => BindTableEnumConstant(value),
                BoundArrayExpression array => BindTableArrayConstant(array),
                BoundOkExpression ok => BindTableResultConstant(true, ok.Payload, (ResultTypeSymbol)ok.Type),
                BoundErrExpression err => BindTableResultConstant(false, err.Payload, (ResultTypeSymbol)err.Type),
                BoundRecordConstructionExpression record => BindTableRecordConstant(record),
                _ => null,
            };

        private static BoundTableConstant? BindTableArrayConstant(BoundArrayExpression array)
        {
            if (array.Type is not ArrayTypeSymbol arrayType)
            {
                return null;
            }

            var elements = array.MapLogicalElements(BindTableConstant);
            return elements.Any(element => element is null)
                ? null
                : new BoundTableArrayConstant(
                    arrayType,
                    elements is Copeland.TS.Mir.InitializerSequence<BoundTableConstant?> sequence
                        ? sequence.Map(element => element!)
                        : elements.Select(element => element!).ToArray());
        }

        private static BoundTableConstant? BindTableEnumConstant(BoundEnumValueExpression value)
        {
            var payloads = value.Arguments.Select(BindTableConstant).ToArray();
            return payloads.Any(payload => payload is null)
                ? null
                : new BoundTableEnumConstant(value.Case, payloads.Select(payload => payload!).ToArray());
        }

        private static BoundTableConstant? BindTableResultConstant(bool isOk, BoundExpression payload, ResultTypeSymbol type)
        {
            var constant = BindTableConstant(payload);
            return constant is null ? null : new BoundTableResultConstant(isOk, constant, type);
        }

        private static BoundTableConstant? BindTableRecordConstant(BoundRecordConstructionExpression record)
        {
            var fields = new List<BoundTableRecordFieldConstant>();
            foreach (var initializer in record.Initializers)
            {
                var constant = BindTableConstant(initializer.Value);
                if (constant is null) return null;
                fields.Add(new BoundTableRecordFieldConstant(initializer.Field, constant));
            }
            return new BoundTableRecordConstant(record.RecordType, fields);
        }

        private bool IsEligibleTableCellType(TypeSymbol type, HashSet<TypeSymbol> visiting, out bool isCyclic)
        {
            if (!visiting.Add(type))
            {
                isCyclic = true;
                return false;
            }
            bool eligible = type switch
            {
                PrimitiveTypeSymbol primitive when TypeFacts.IsNumeric(primitive)
                    || primitive == PrimitiveTypeSymbol.String
                    || primitive == PrimitiveTypeSymbol.Boolean => true,
                ArrayTypeSymbol array when _schemaIdentity is not null => IsEligibleTableCellType(array.ElementType, visiting, out _),
                EnumTypeSymbol @enum => @enum.Cases.All(@case => @case.PayloadFields.All(field => IsEligibleTableCellType(field.Type, visiting, out _))),
                ClassTypeSymbol => false,
                RecordTypeSymbol record => record.Fields.All(field => IsEligibleTableCellType(field.Type, visiting, out _)),
                ResultTypeSymbol result => IsEligibleTableCellType(result.SuccessType, visiting, out _)
                    && IsEligibleTableCellType(result.ErrorType, visiting, out _),
                _ => false,
            };
            isCyclic = !eligible && ContainsCyclicTableCellType(type, []);
            visiting.Remove(type);
            return eligible;
        }

        private static bool IsEligibleTsonTableCellType(TypeSymbol type)
        {
            var visiting = new HashSet<TypeSymbol>();
            return IsEligibleTsonTableCellType(type, visiting);
        }

        private static bool IsEligibleTsonTableCellType(
            TypeSymbol type,
            HashSet<TypeSymbol> visiting)
        {
            if (!visiting.Add(type))
            {
                return false;
            }

            bool eligible = type switch
            {
                PrimitiveTypeSymbol primitive => TypeFacts.IsNumeric(primitive)
                    || primitive == PrimitiveTypeSymbol.String
                    || primitive == PrimitiveTypeSymbol.Boolean,
                ArrayTypeSymbol array => IsEligibleTsonTableCellType(array.ElementType, visiting),
                EnumTypeSymbol @enum => @enum.Cases.All(@case =>
                    @case.PayloadFields.All(field =>
                        IsEligibleTsonTableCellType(field.Type, visiting))),
                ClassTypeSymbol => false,
                RecordTypeSymbol record => record.Fields.All(field =>
                    IsEligibleTsonTableCellType(field.Type, visiting)),
                _ => false,
            };
            visiting.Remove(type);
            return eligible;
        }

        private bool ValidateTsonTableSchema(
            TsonCatalog catalog,
            TsonTable assetTable,
            TableTypeSymbol sourceTable,
            IReadOnlyList<(TableColumnSyntax Syntax, TableColumnSymbol Symbol)> sourceColumns,
            SyntaxToken anchor)
        {
            string expectedTableIdentity = $"{_schemaIdentity}#{sourceTable.Name}";
            if (!string.Equals(catalog.SchemaIdentity, _schemaIdentity, StringComparison.Ordinal)
                || !string.Equals(
                    assetTable.Schema.IdentityValue.Value,
                    expectedTableIdentity,
                    StringComparison.Ordinal))
            {
                Report(
                    "COPE-TSON-ASSET-0003",
                    $"Table asset identity must be exactly '{expectedTableIdentity}'.",
                    anchor);
                return false;
            }

            if (assetTable.Columns.Count != sourceColumns.Count)
            {
                Report(
                    "COPE-TSON-ASSET-0003",
                    $"Table asset '{expectedTableIdentity}' does not have the exact source-declared column count.",
                    anchor);
                return false;
            }

            var visited = new HashSet<TypeSymbol>();
            for (var index = 0; index < sourceColumns.Count; index++)
            {
                TableColumnSymbol sourceColumn = sourceColumns[index].Symbol;
                TsonTableColumn assetColumn = assetTable.Columns[index];
                string expectedColumnIdentity = $"{expectedTableIdentity}.{sourceColumn.Name}";
                if (assetColumn.Schema.Name != sourceColumn.Name
                    || assetColumn.Schema.Identity.Value != expectedColumnIdentity
                    || !TsonTypeMatches(assetColumn.Schema.ElementType, sourceColumn.Type))
                {
                    Report(
                        "COPE-TSON-ASSET-0003",
                        $"Table asset column {index} must be exactly '{expectedColumnIdentity}: {sourceColumn.Type.Name}'.",
                        sourceColumns[index].Syntax.Identifier);
                    return false;
                }

                if (!ValidateTsonSchemaType(
                        catalog,
                        sourceColumn.Type,
                        visited,
                        out string? mismatch))
                {
                    Report(
                        "COPE-TSON-ASSET-0003",
                        mismatch ?? $"Reachable schema mismatch for '{expectedColumnIdentity}'.",
                        sourceColumns[index].Syntax.Identifier);
                    return false;
                }
            }

            return true;
        }

        private static bool ContainsCyclicTableCellType(TypeSymbol type, HashSet<TypeSymbol> visiting)
        {
            if (!visiting.Add(type)) return true;
            bool cyclic = type switch
            {
                EnumTypeSymbol @enum => @enum.Cases.Any(@case => @case.PayloadFields.Any(field => ContainsCyclicTableCellType(field.Type, visiting))),
                RecordTypeSymbol record => record.Fields.Any(field => ContainsCyclicTableCellType(field.Type, visiting)),
                ResultTypeSymbol result => ContainsCyclicTableCellType(result.SuccessType, visiting)
                    || ContainsCyclicTableCellType(result.ErrorType, visiting),
                _ => false,
            };
            visiting.Remove(type);
            return cyclic;
        }

        private void BindSchemaMetadata(CompilationUnitSyntax root)
        {
            var declarations = root.Members
                .OfType<GlobalStatementMemberSyntax>()
                .Select(member => member.Statement)
                .OfType<VariableDeclarationStatementSyntax>()
                .Where(declaration => declaration.Identifier.Text == "$schema")
                .ToArray();

            if (declarations.Length > 1)
            {
                foreach (var duplicate in declarations.Skip(1))
                {
                    Report("COPE-TSON-ASSET-0004", "A compilation unit can declare '$schema' only once.", duplicate.Identifier);
                }
            }

            if (declarations.Length == 0)
            {
                return;
            }

            var declaration = declarations[0];
            bool exactForm = declaration.Keyword.Kind == SyntaxKind.ConstKeyword
                && declaration.Type is PredefinedTypeSyntax predefined
                && predefined.Keyword.Kind == SyntaxKind.StringKeyword
                && declaration.Initializer is LiteralExpressionSyntax literal
                && literal.LiteralToken.Kind == SyntaxKind.StringToken;
            if (!exactForm)
            {
                Report(
                    "COPE-TSON-ASSET-0004",
                    "Schema metadata must use exactly 'const $schema: string = \"copeland://...\";'.",
                    declaration.Identifier);
                return;
            }

            var schemaLiteral = (LiteralExpressionSyntax)declaration.Initializer;
            string identity = (string)schemaLiteral.LiteralToken.Value!;
            if (!IsValidSchemaIdentity(identity))
            {
                Report(
                    "COPE-TSON-ASSET-0004",
                    "Schema identity must be a nonblank whitespace-free 'copeland://...' value without '#'.",
                    schemaLiteral.LiteralToken);
                return;
            }

            _schemaIdentity = identity;
        }

        private static bool IsSchemaDeclaration(StatementSyntax statement)
        {
            return statement is VariableDeclarationStatementSyntax declaration
                && declaration.Identifier.Text == "$schema";
        }

        private static bool IsValidSchemaIdentity(string identity)
        {
            return identity.StartsWith("copeland://", StringComparison.Ordinal)
                && identity.Length > "copeland://".Length
                && !identity.Any(char.IsWhiteSpace)
                && !identity.Contains('#', StringComparison.Ordinal);
        }

        private void PredeclareRecords(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<RecordDeclarationSyntax>())
            {
                if (_rejectedTypeDeclarations.Contains(declaration))
                {
                    continue;
                }

                if (ReportReservedJsonName(declaration.Identifier))
                {
                    continue;
                }
                if (declaration.Identifier.Text is "tsonAsset" or "tsonEncode")
                {
                    string name = declaration.Identifier.Text;
                    Report(name == "tsonEncode" ? "COPE-TSON-ENCODE-0001" : "COPE-TSON-ASSET-0001", $"'{name}' is a compiler intrinsic and cannot be redefined.", declaration.Identifier);
                    continue;
                }
                if (declaration.Identifier.Text == "TsonEncodeError")
                {
                    Report(
                        "COPE-TSON-ENCODE-0001",
                        "'TsonEncodeError' is a compiler-owned TSON encoding error enum.",
                        declaration.Identifier);
                    continue;
                }
                if (declaration.ConstKeyword is not null)
                {
                    Report("COPE-REC-0001", "Record declarations use 'record', not 'const record'.", declaration.ConstKeyword);
                }

                string? identity = CreateDeclarationStableIdentity(declaration.Identifier.Text);
                var recordType = new RecordTypeSymbol(
                    declaration.Identifier.Text,
                    new RecordTypeId(_nextRecordTypeId++),
                    identity);
                if (!_global.TryDeclare(new VariableSymbol(recordType.Name, recordType, true)) || _recordTypes.ContainsKey(recordType.Name))
                {
                    Report("COPE-REC-0002", $"Duplicate record declaration '{recordType.Name}'.", declaration.Identifier);
                    continue;
                }
                _recordTypes.Add(recordType.Name, recordType);
            }
        }

        private void PredeclareClasses(CompilationUnitSyntax root)
        {
            var declarations = root.Members.OfType<ClassDeclarationSyntax>().ToArray();
            if (declarations.Length > MaxClassesPerCompilation)
            {
                Report("COPE-CLASS-0018", $"A compilation supports at most {MaxClassesPerCompilation} class declarations.", declarations[MaxClassesPerCompilation].Identifier);
            }

            foreach (var declaration in declarations)
            {
                if (ReportReservedJsonName(declaration.Identifier))
                {
                    continue;
                }
                if (declaration.Identifier.Text is "tsonAsset" or "tsonEncode" or "TsonEncodeError")
                {
                    Report("COPE-CLASS-0002", $"'{declaration.Identifier.Text}' is compiler-owned and cannot be a class name.", declaration.Identifier);
                    continue;
                }

                if (_aliases.ContainsKey(declaration.Identifier.Text)
                    || _interfaces.ContainsKey(declaration.Identifier.Text)
                    || _enumTypes.ContainsKey(declaration.Identifier.Text)
                    || _tableTypes.ContainsKey(declaration.Identifier.Text)
                    || _recordTypes.ContainsKey(declaration.Identifier.Text)
                    || _classTypes.ContainsKey(declaration.Identifier.Text))
                {
                    Report("COPE-CLASS-0002", $"Class name '{declaration.Identifier.Text}' collides with an existing type declaration.", declaration.Identifier);
                    continue;
                }

                string? identity = _schemaIdentity is null ? null : $"{_schemaIdentity}#{declaration.Identifier.Text}";
                var classType = new ClassTypeSymbol(
                    declaration.Identifier.Text,
                    new RecordTypeId(_nextRecordTypeId++),
                    identity);
                if (!_global.TryDeclare(new ClassValueSymbol(classType.Name, classType)))
                {
                    Report("COPE-CLASS-0002", $"Duplicate declaration '{classType.Name}'.", declaration.Identifier);
                    continue;
                }
                _recordTypes.Add(classType.Name, classType);
                _classTypes.Add(classType.Name, classType);
            }
        }

        private void BindClassFields(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<ClassDeclarationSyntax>())
            {
                if (!_classTypes.TryGetValue(declaration.Identifier.Text, out var classType))
                {
                    continue;
                }

                if (declaration.ExtendsKeyword is not null)
                {
                    Report("COPE-CLASS-0014", "Class inheritance is not supported; a Copeland class is a closed immutable nominal value.", declaration.ExtendsKeyword);
                }

                var names = new HashSet<string>(StringComparer.Ordinal);
                var fields = declaration.Members.OfType<ClassFieldSyntax>().ToArray();
                if (fields.Length > MaxClassFields)
                {
                    Report("COPE-CLASS-0018", $"Class '{classType.Name}' supports at most {MaxClassFields} fields.", fields[MaxClassFields].Identifier);
                }
                foreach (var fieldSyntax in fields)
                {
                    ValidateClassVisibility(fieldSyntax.VisibilityKeyword, fieldSyntax.Identifier);
                    if (!fieldSyntax.HasExplicitType || !fieldSyntax.HasTerminator)
                    {
                        Report("COPE-CLASS-0001", $"Class field '{fieldSyntax.Identifier.Text}' requires an explicit type and terminating semicolon.", fieldSyntax.Identifier);
                    }
                    if (fieldSyntax.EqualsToken is not null || fieldSyntax.Initializer is not null)
                    {
                        Report("COPE-CLASS-0015", $"Class field '{fieldSyntax.Identifier.Text}' cannot have an initializer; construction must return one complete value.", fieldSyntax.EqualsToken ?? fieldSyntax.Identifier);
                    }
                    if (fieldSyntax.Modifiers.Count > 0)
                    {
                        Report("COPE-CLASS-0015", "Class fields are immutable and do not support readonly, static, accessors, or other modifiers.", fieldSyntax.Modifiers[0]);
                    }
                    if (!names.Add(fieldSyntax.Identifier.Text))
                    {
                        Report("COPE-CLASS-0003", $"Duplicate class member '{fieldSyntax.Identifier.Text}' in '{classType.Name}'.", fieldSyntax.Identifier);
                        continue;
                    }

                    TypeSymbol fieldType = fieldSyntax.HasExplicitType
                        ? BindType(fieldSyntax.Type, fieldSyntax.Identifier, "COPE-CLASS-0001", "class field")
                        : PrimitiveTypeSymbol.Error;
                    ValidateRuntimeValueType(fieldType, fieldSyntax.Identifier, "class field");
                    bool isPublic = !string.Equals(fieldSyntax.VisibilityKeyword?.Text, "private", StringComparison.Ordinal);
                    classType.AddField(new RecordFieldSymbol(
                        fieldSyntax.Identifier.Text,
                        new RecordFieldId(classType.Id, classType.Fields.Count),
                        fieldType,
                        isPublic));
                }
            }
        }

        private void PredeclareClassMembers(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<ClassDeclarationSyntax>())
            {
                if (!_classTypes.TryGetValue(declaration.Identifier.Text, out var classType))
                {
                    continue;
                }

                var memberNames = classType.Fields.Select(field => field.Name).ToHashSet(StringComparer.Ordinal);
                var constructors = declaration.Members.OfType<ClassConstructorDeclarationSyntax>().ToArray();
                if (constructors.Length == 0)
                {
                    Report("COPE-CLASS-0004", $"Class '{classType.Name}' requires exactly one primary constructor.", declaration.Identifier);
                }
                if (constructors.Length > 1)
                {
                    foreach (var constructor in constructors.Skip(1))
                    {
                        Report("COPE-CLASS-0004", $"Class '{classType.Name}' has more than one constructor.", constructor.ConstructorKeyword);
                    }
                }
                if (constructors.Length > 0)
                {
                    ClassConstructorDeclarationSyntax constructor = constructors[0];
                    ValidateClassVisibility(constructor.VisibilityKeyword, constructor.ConstructorKeyword);
                    if (string.Equals(constructor.VisibilityKeyword?.Text, "private", StringComparison.Ordinal))
                    {
                        Report("COPE-CLASS-0005", "The primary constructor is the public pure class call and cannot be private.", constructor.VisibilityKeyword!);
                    }
                    if (constructor.Modifiers.Count > 0)
                    {
                        Report("COPE-CLASS-0005", "Constructors cannot be static, readonly, accessors, or use other modifiers.", constructor.Modifiers[0]);
                    }
                    var parameters = BindClassParameters(constructor.Parameters, constructor.ConstructorKeyword, []);
                    TypeSymbol returnType = constructor.ReturnType is null
                        ? classType
                        : BindType(constructor.ReturnType, constructor.ConstructorKeyword, "COPE-CLASS-0005", "constructor return");
                    bool validReturn = ReferenceEquals(returnType, classType)
                        || returnType is ResultTypeSymbol { SuccessType: var success } && ReferenceEquals(success, classType);
                    if (!validReturn)
                    {
                        Report("COPE-CLASS-0005", $"Constructor '{classType.Name}' must return '{classType.Name}' or '{classType.Name} ! E'.", constructor.ReturnTypeColonToken ?? constructor.ConstructorKeyword);
                    }
                    var symbol = new FunctionSymbol(
                        classType.Name + "__constructor",
                        parameters,
                        validReturn ? returnType : classType,
                        stableIdentity: "class:" + classType.Name + ".constructor")
                    {
                        ClassOwner = classType,
                        MemberName = "constructor",
                        IsClassConstructor = true,
                        IsPublic = true,
                    };
                    classType.SetConstructor(symbol);
                    _classConstructorDeclarations.Add(symbol, constructor);
                }

                var functions = declaration.Members.OfType<ClassAssociatedFunctionDeclarationSyntax>().ToArray();
                if (functions.Length > MaxClassAssociatedFunctions)
                {
                    Report("COPE-CLASS-0018", $"Class '{classType.Name}' supports at most {MaxClassAssociatedFunctions} associated functions.", functions[MaxClassAssociatedFunctions].Identifier);
                }
                int privateCount = 0;
                foreach (var method in functions)
                {
                    ValidateClassVisibility(method.VisibilityKeyword, method.Identifier);
                    if (method.Modifiers.Count > 0)
                    {
                        Report("COPE-CLASS-0015", "Associated functions do not use static, accessors, or other TypeScript method modifiers.", method.Modifiers[0]);
                    }
                    if (!memberNames.Add(method.Identifier.Text))
                    {
                        Report("COPE-CLASS-0003", $"Duplicate class member '{method.Identifier.Text}' in '{classType.Name}'.", method.Identifier);
                        continue;
                    }

                    bool isPublic = !string.Equals(method.VisibilityKeyword?.Text, "private", StringComparison.Ordinal);
                    if (!isPublic && ++privateCount > MaxPrivateClassAssociatedFunctions)
                    {
                        Report("COPE-CLASS-0018", $"Class '{classType.Name}' supports at most {MaxPrivateClassAssociatedFunctions} private associated functions.", method.Identifier);
                    }
                    var typeParameters = BindClassTypeParameters(method);
                    _activeTypeParameters = CreateTypeParameterScope(typeParameters);
                    var parameters = BindClassParameters(method.Parameters, method.Identifier, typeParameters);
                    TypeSymbol returnType = BindType(method.ReturnType, method.Identifier, "COPE-TYPE-0002", "associated function return");
                    ValidateFunctionReturnType(returnType, method.Identifier);
                    _activeTypeParameters = null;
                    var symbol = new FunctionSymbol(
                        classType.Name + "__" + method.Identifier.Text,
                        parameters,
                        returnType,
                        GetAuthoredAliasName(method.ReturnType),
                        "class:" + classType.Name + "." + method.Identifier.Text)
                    {
                        TypeParameters = typeParameters,
                        ClassOwner = classType,
                        MemberName = method.Identifier.Text,
                        IsPublic = isPublic,
                    };
                    classType.AddAssociatedFunction(symbol);
                    _classFunctionDeclarations.Add(symbol, method);
                }
            }
        }

        private IReadOnlyList<TypeParameterSymbol> BindClassTypeParameters(ClassAssociatedFunctionDeclarationSyntax method)
        {
            var result = new List<TypeParameterSymbol>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (method.TypeParameters.Count > MaxTypeParametersPerFunction)
            {
                Report("COPE-GENERIC-0011", $"Generic associated function '{method.Identifier.Text}' exceeds the {MaxTypeParametersPerFunction} type-parameter limit.", method.Identifier);
            }
            for (int index = 0; index < method.TypeParameters.Count; index++)
            {
                TypeParameterSyntax syntax = method.TypeParameters[index];
                if (!names.Add(syntax.Identifier.Text))
                {
                    Report("COPE-GENERIC-0001", $"Duplicate type parameter '{syntax.Identifier.Text}'.", syntax.Identifier);
                }
                if (_aliases.ContainsKey(syntax.Identifier.Text)
                    || _recordTypes.ContainsKey(syntax.Identifier.Text)
                    || _enumTypes.ContainsKey(syntax.Identifier.Text)
                    || _tableTypes.ContainsKey(syntax.Identifier.Text)
                    || _interfaces.ContainsKey(syntax.Identifier.Text))
                {
                    Report("COPE-GENERIC-0002", $"Type parameter '{syntax.Identifier.Text}' cannot shadow a compilation-unit type declaration.", syntax.Identifier);
                }
                result.Add(new TypeParameterSymbol(syntax.Identifier.Text, new TypeParameterTypeSymbol(syntax.Identifier.Text, index), BindRequirements(syntax)));
            }
            return result;
        }

        private IReadOnlyList<ParameterSymbol> BindClassParameters(
            IReadOnlyList<ParameterSyntax> syntax,
            SyntaxToken anchor,
            IReadOnlyList<TypeParameterSymbol> typeParameters)
        {
            var result = new List<ParameterSymbol>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (ParameterSyntax parameter in syntax)
            {
                TypeSymbol type = BindType(parameter.Type, parameter.Identifier, "COPE-TYPE-0002", "parameter");
                ValidateRuntimeValueType(type, parameter.Identifier, "parameter");
                if (!names.Add(parameter.Identifier.Text))
                {
                    Report("COPE-BIND-0005", $"Duplicate parameter '{parameter.Identifier.Text}'.", parameter.Identifier);
                }
                result.Add(new ParameterSymbol(parameter.Identifier.Text, type, GetAuthoredAliasName(parameter.Type)));
            }
            return result;
        }

        private void ValidateClassVisibility(SyntaxToken? visibility, SyntaxToken anchor)
        {
            if (string.Equals(visibility?.Text, "protected", StringComparison.Ordinal))
            {
                Report("COPE-CLASS-0014", "'protected' is not supported because Copeland classes have no inheritance.", visibility!);
            }
        }

        private void BindRecordBodies(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<RecordDeclarationSyntax>())
            {
                if (!_recordTypes.TryGetValue(declaration.Identifier.Text, out var recordType) || recordType.Fields.Count > 0)
                {
                    continue;
                }

                using var genericContext = EnterHostParameters(recordType.TypeParameters);
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var fieldSyntax in declaration.Fields)
                {
                    if (!fieldSyntax.HasExplicitType
                        || !fieldSyntax.HasTerminator
                        || fieldSyntax.UnsupportedTokens.Count > 0)
                    {
                        Report("COPE-REC-0001", $"Record field '{fieldSyntax.Identifier.Text}' must have exactly one explicit type and no initializer or method body.", fieldSyntax.Identifier);
                    }
                    if (!names.Add(fieldSyntax.Identifier.Text))
                    {
                        Report("COPE-REC-0003", $"Duplicate field '{fieldSyntax.Identifier.Text}' in record '{recordType.Name}'.", fieldSyntax.Identifier);
                        continue;
                    }

                    var fieldType = !fieldSyntax.HasExplicitType
                        ? PrimitiveTypeSymbol.Error
                        : BindType(fieldSyntax.Type, fieldSyntax.Identifier, "COPE-REC-0001", "record field");
                    if (fieldSyntax.QuestionToken is not null && fieldType != PrimitiveTypeSymbol.Error)
                    {
                        fieldType = GetOrCreateOptionType(fieldType);
                    }
                    ValidateRuntimeValueType(fieldType, fieldSyntax.Identifier, "record field");
                    var fieldId = new RecordFieldId(recordType.Id, recordType.Fields.Count);
                    recordType.AddField(new RecordFieldSymbol(
                        fieldSyntax.Identifier.Text,
                        fieldId,
                        fieldType,
                        isOptional: fieldSyntax.QuestionToken is not null));
                }
            }
        }

        // A record may reach itself through an Option, an array, or an enum, as long as some finite
        // value of it exists (record TreeNode { left: Option<TreeNode>; }). A record with no finite
        // value (record Point { x: Point; }, or recursion through enum cases that never end) is
        // rejected. Inhabited types are computed as a least fixed point.
        private void ValidateRecordCycles()
        {
            var local = new HashSet<TypeSymbol>(_recordTypes.Values);
            var inhabited = new HashSet<TypeSymbol>();
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (var recordType in _recordTypes.Values)
                {
                    if (!inhabited.Contains(recordType)
                        && recordType.Fields.All(field => IsInhabited(field.Type, local, inhabited, [])))
                    {
                        inhabited.Add(recordType);
                        changed = true;
                    }
                }
            }

            foreach (var recordType in _recordTypes.Values)
            {
                if (inhabited.Contains(recordType))
                {
                    continue;
                }
                SyntaxToken anchor = recordType is ClassTypeSymbol
                    ? _tree.Root.Members.OfType<ClassDeclarationSyntax>().First(item => item.Identifier.Text == recordType.Name).Identifier
                    : _tree.Root.Members.OfType<RecordDeclarationSyntax>().First(item => item.Identifier.Text == recordType.Name).Identifier;
                string diagnosticId = recordType is ClassTypeSymbol ? "COPE-CLASS-0013" : "COPE-REC-0004";
                Report(diagnosticId, $"Recursive nominal storage involving '{recordType.Name}' is not supported: no finite value exists. Reach the record through Option, an array, or an enum case that ends the recursion.", anchor);
            }
        }

        // Records declared elsewhere (imported, generated or profile-owned) were checked where they
        // were declared, so only this unit's records take part in the fixed point.
        private static bool IsInhabited(TypeSymbol type, HashSet<TypeSymbol> localRecords, HashSet<TypeSymbol> inhabitedRecords, HashSet<TypeSymbol> visitingEnums)
        {
            switch (type)
            {
                case RecordTypeSymbol recordType:
                    return !localRecords.Contains(recordType) || inhabitedRecords.Contains(recordType);
                case ArrayTypeSymbol:
                    return true;
                case SpanTypeSymbol spanType:
                    return IsInhabited(spanType.ElementType, localRecords, inhabitedRecords, visitingEnums);
                case ResultTypeSymbol resultType:
                    return IsInhabited(resultType.SuccessType, localRecords, inhabitedRecords, visitingEnums)
                        || IsInhabited(resultType.ErrorType, localRecords, inhabitedRecords, visitingEnums);
                case EnumTypeSymbol enumType:
                    if (!visitingEnums.Add(enumType))
                    {
                        return false;
                    }
                    bool any = enumType.Cases.Any(@case => @case.PayloadFields.All(field => IsInhabited(field.Type, localRecords, inhabitedRecords, visitingEnums)));
                    visitingEnums.Remove(enumType);
                    return any;
                default:
                    return true;
            }
        }

        private void PredeclareLayouts(CompilationUnitSyntax root)
        {
            foreach (LayoutDeclarationSyntax declaration in root.Members.OfType<LayoutDeclarationSyntax>())
            {
                string identity = (_moduleIdentity ?? _sourcePath ?? "<standalone>") + "::layout::" + declaration.Identifier.Text;
                var symbol = new LayoutSymbol(declaration.Identifier.Text, identity, declaration.Profile?.Text, declaration);
                if (!_global.TryDeclare(symbol))
                {
                    Report("COPE-LAYOUT-DECLARATION-0001", $"Duplicate declaration '{symbol.Name}'.", declaration.Identifier);
                    continue;
                }
                _layoutSymbols.Add(symbol.Name, symbol);
            }
            foreach (StreamDeclarationSyntax declaration in root.Members.OfType<StreamDeclarationSyntax>())
            {
                string identity = (_moduleIdentity ?? _sourcePath ?? "<standalone>") + "::stream::" + declaration.Identifier.Text;
                var symbol = new LayoutSymbol(declaration.Identifier.Text, identity, declaration);
                if (!_global.TryDeclare(symbol))
                {
                    Report("COPE-STREAM-0003", $"Duplicate declaration '{symbol.Name}'.", declaration.Identifier);
                    continue;
                }
                _layoutSymbols.Add(symbol.Name, symbol);
            }
        }

        private void PredeclareLayerSets(CompilationUnitSyntax root)
        {
            foreach (LayerSetDeclarationSyntax declaration in root.Members.OfType<LayerSetDeclarationSyntax>())
            {
                string identity = (_moduleIdentity ?? _sourcePath ?? "<standalone>") + "::layers::" + declaration.Identifier.Text;
                var symbol = new LayerSetSymbol(declaration.Identifier.Text, identity, declaration);
                if (!_global.TryDeclare(symbol))
                {
                    Report("COPE-LAYOUT-LAYER-0003", $"Duplicate declaration '{symbol.Name}'.", declaration.Identifier);
                    continue;
                }
                _layerSetSymbols.Add(symbol.Name, symbol);
            }
        }

        private void PredeclareLayoutTypes(CompilationUnitSyntax root)
        {
            foreach (LayoutTypeDeclarationSyntax declaration in root.Members.OfType<LayoutTypeDeclarationSyntax>())
            {
                string identity = (_moduleIdentity ?? _sourcePath ?? "<standalone>") + "::layout-type::" + declaration.Identifier.Text;
                var symbol = new LayoutTypeSymbol(declaration.Identifier.Text, identity, declaration);
                if (!_global.TryDeclare(symbol))
                {
                    Report("COPE-LAYOUT-TYPE-0015", $"Duplicate declaration '{symbol.Name}'.", declaration.Identifier);
                    continue;
                }
                _layoutTypeSymbols.Add(symbol.Name, symbol);
            }
        }

        private void BindLayouts()
        {
            if (_layoutSymbols.Count == 0 && _layoutTypeSymbols.Count == 0 && _layerSetSymbols.Count == 0) return;
            var imported = new Dictionary<string, BoundLayoutDeclaration>(StringComparer.Ordinal);
            var importedTypes = new Dictionary<string, BoundLayoutTypeDeclaration>(StringComparer.Ordinal);
            var importedLayerSets = new Dictionary<string, BoundLayerSet>(StringComparer.Ordinal);
            if (_imports is not null)
            {
                foreach ((string localName, Symbol symbol) in _imports.Declarations)
                {
                    if (symbol is LayoutSymbol { BoundLayout: not null } layout)
                    {
                        imported.Add(localName, layout.BoundLayout);
                    }
                    if (symbol is LayoutTypeSymbol { BoundLayoutType: not null } layoutType)
                    {
                        importedTypes.Add(localName, layoutType.BoundLayoutType);
                    }
                    if (symbol is LayerSetSymbol { BoundLayerSet: not null } layerSet)
                    {
                        importedLayerSets.Add(localName, layerSet.BoundLayerSet);
                    }
                }
            }

            LayoutDataCompilation compilation = LayoutDataCompiler.Bind(_tree, _sourcePath ?? "<memory>", imported, importedTypes, importedLayerSets, EvaluateLayoutInitializer);
            foreach (Diagnostic diagnostic in compilation.Diagnostics.Where(diagnostic => ! _tree.Diagnostics.Contains(diagnostic)))
            {
                if (diagnostic.Id == "COPE-LAYOUT-TYPE-0009"
                    && TryReportNonLayoutContractUse(diagnostic.Position))
                {
                    continue;
                }
                _diagnostics.Report(diagnostic.Id, diagnostic.Message, diagnostic.Position, diagnostic.Length);
            }
            foreach ((string name, LayerSetSymbol symbol) in _layerSetSymbols)
            {
                if (compilation.LayerSets.TryGetValue(name, out BoundLayerSet? bound))
                {
                    symbol.BoundLayerSet = bound with { StableIdentity = symbol.StableIdentity };
                }
            }
            foreach ((string name, LayoutSymbol symbol) in _layoutSymbols)
            {
                if (!compilation.Layouts.TryGetValue(name, out BoundLayoutDeclaration? bound)) continue;
                if (_layerSetSymbols.TryGetValue(bound.ResolvedLayerSet.Name, out LayerSetSymbol? layerSet)
                    && layerSet.BoundLayerSet is not null)
                {
                    bound = bound with { LayerSet = layerSet.BoundLayerSet };
                }
                symbol.BoundLayout = bound;
                symbol.Slots = bound.Slots
                    .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .ToDictionary(
                        pair => pair.Key,
                        pair => new LayoutSlotSymbol(
                            pair.Key,
                            symbol,
                            GetLayoutSemanticPath(bound.Root, pair.Value),
                            pair.Value.Kind,
                            pair.Value.Source),
                        StringComparer.Ordinal);
                _layouts.Add(bound);
            }
            foreach ((string name, LayoutTypeSymbol symbol) in _layoutTypeSymbols)
            {
                if (compilation.LayoutTypes.TryGetValue(name, out BoundLayoutTypeDeclaration? bound))
                {
                    symbol.BoundLayoutType = bound;
                }
            }
            foreach (StreamDeclarationSyntax stream in _tree.Root.Members.OfType<StreamDeclarationSyntax>())
            {
                if (stream.ContractIdentifier is not null || !compilation.LayoutTypes.TryGetValue(stream.Identifier.Text + "Shape", out BoundLayoutTypeDeclaration? inferred)) continue;
                string identity = (_moduleIdentity ?? _sourcePath ?? "<standalone>") + "::stream-shape::" + stream.Identifier.Text;
                _inferredStreamTypeSymbols.Add(stream.Identifier.Text, new LayoutTypeSymbol(inferred.Name, identity, inferred));
            }
        }

        private void BindStreamBindings(CompilationUnitSyntax root)
        {
            foreach (StreamDeclarationSyntax syntax in root.Members.OfType<StreamDeclarationSyntax>())
            {
                if (!_layoutSymbols.TryGetValue(syntax.Identifier.Text, out LayoutSymbol? layout) || layout.BoundLayout is null) continue;
                StreamContentNode[] contentNodes = EnumerateStreamContent(syntax.Nodes, syntax.Tables).ToArray();
                if (contentNodes.GroupBy(node => node.Identifier.Text, StringComparer.Ordinal).Any(group => group.Count() > 1)
                    || EnumerateStreamNodes(syntax.Nodes).Any(node => node.KindToken is not null && node.Content is not null && node.Content is not ArrayLiteralExpressionSyntax))
                {
                    // Layout binding only realizes exact graphs. The stream data
                    // binder has already reported the authored structural error.
                    continue;
                }
                LayoutTypeSymbol? contract = null;
                if (syntax.ContractIdentifier is not null)
                {
                    if (!_scope.TryLookup(syntax.ContractIdentifier.Text, out Symbol? visible) || visible is not LayoutTypeSymbol declared)
                    {
                        continue;
                    }
                    contract = declared;
                }
                else
                {
                    _inferredStreamTypeSymbols.TryGetValue(syntax.Identifier.Text, out contract);
                }
                if (contract is null || layout.BoundLayout.Satisfaction is not { IsSatisfied: true }) continue;

                if (!TryGetPresentationFactory(out NpmFunctionSymbol createElement))
                {
                    Report("COPE-STREAM-0009", $"Stream '{layout.Name}' requires the bounded '{PresentationFactoryName}' import because declared layout boxes lower to renderer hosts.", syntax.Identifier);
                    continue;
                }

                string runtimeName = layout.Name + "Stream";
                var runtimeFunction = new FunctionSymbol(runtimeName, [], PresentationNodeType, stableIdentity: layout.StableIdentity + "::stream");
                if (!_global.TryDeclare(runtimeFunction))
                {
                    Report("COPE-STREAM-0010", $"Generated stream render value '{runtimeName}' conflicts with an existing declaration.", syntax.Identifier);
                    continue;
                }

                IReadOnlyDictionary<string, string> classesByNode;
                try
                {
                    classesByNode = LayoutDataCompiler.ProjectReact(layout.BoundLayout).ClassesBySlot;
                }
                catch (InvalidOperationException exception)
                {
                    Report("COPE-STREAM-0011", $"Stream '{layout.Name}' cannot realize layout hosts: {exception.Message}", syntax.Identifier);
                    continue;
                }

                var entries = new List<BoundLayoutBindingEntry>();
                var collections = new List<BoundStreamCollection>();
                foreach (StreamContentNode node in contentNodes)
                {
                    if (!layout.Slots.TryGetValue(node.Identifier.Text, out LayoutSlotSymbol? slot)) continue;
                    BoundExpression content = BindExpression(node.Content, PresentationNodeType);
                    if (content.Type != PresentationNodeType)
                    {
                        string diagnosticId = node.Table is null ? "COPE-STREAM-0012" : "COPE-LAYOUT-TABLE-0014";
                        string location = node.Table is null
                            ? $"stream region '{slot.SemanticPath}'"
                            : $"row '{node.Identifier.Text}', column 'content' in CSV layout table '{node.Table.Identifier.Text}'";
                        Report(diagnosticId, $"Content for {location} must be a renderable '{PresentationNodeType.Name}' expression; got '{content.Type.Name}'.", node.Identifier);
                        continue;
                    }
                    var entrySyntax = new LayoutBindingEntrySyntax(node.Identifier, node.ColonToken ?? node.Identifier, node.Content, null);
                    entries.Add(new BoundLayoutBindingEntry(slot, entrySyntax, content));
                }

                foreach (StreamNodeSyntax node in EnumerateStreamNodes(syntax.Nodes).Where(node => node.Content is ArrayLiteralExpressionSyntax))
                {
                    if (node.KindToken?.Text != "grid" || node.Content is not ArrayLiteralExpressionSyntax literal) continue;
                    BoundLayoutNode? region = FindLayoutNode(layout.BoundLayout.Root, node.Identifier.Text);
                    if (region is null) continue;
                    var items = new List<BoundExpression>();
                    for (int index = 0; index < literal.Elements.Count; index++)
                    {
                        BoundExpression item = BindExpression(literal.Elements[index], PresentationNodeType);
                        if (item.Type != PresentationNodeType)
                        {
                            Report("COPE-STREAM-COLLECTION-0003", $"Item {index + 1} in stream region '{layout.Name}.{region.Name}' is not renderable. Expected '{PresentationNodeType.Name}'; received '{item.Type.Name}'.", node.Identifier);
                            continue;
                        }
                        items.Add(item);
                    }
                    collections.Add(new BoundStreamCollection(region, node, items));
                }

                LayoutSlotSymbol[] missing = layout.Slots.Values.Where(slot => slot.IsBindable && entries.All(entry => entry.Slot.Name != slot.Name)).OrderBy(slot => slot.SemanticPath, StringComparer.Ordinal).ToArray();
                if (missing.Length > 0)
                {
                    Report("COPE-STREAM-0013", $"Stream '{layout.Name}' is incomplete. Missing renderable content for: {string.Join(", ", missing.Select(slot => slot.SemanticPath))}.", syntax.Identifier);
                    continue;
                }

                BoundLayoutNode realizationRoot = layout.BoundLayout.Root.Children.Count == 1 ? layout.BoundLayout.Root.Children[0] : layout.BoundLayout.Root;
                _layoutBindings.Add(new BoundLayoutBinding(layout, contract, new LayoutBindingDeclarationSyntax(syntax.StreamKeyword, syntax.Identifier, syntax.OpenBraceToken, [], syntax.CloseBraceToken), runtimeFunction, createElement.Name, new BoundLayoutReactRealization(realizationRoot, classesByNode), entries, collections));
            }
        }

        private static IEnumerable<StreamContentNode> EnumerateStreamContent(
            IEnumerable<StreamNodeSyntax> nodes,
            IEnumerable<StreamTableSyntax> tables)
        {
            foreach (StreamNodeSyntax node in nodes)
            {
                if (node.KindToken is null && node.Content is not null)
                {
                    yield return new StreamContentNode(node.Identifier, node.ColonToken, node.Content, null);
                }
                foreach (StreamContentNode child in EnumerateStreamContent(node.Children, node.Tables)) yield return child;
            }
            foreach (StreamTableSyntax table in tables)
            {
                int nameIndex = IndexOfTableColumn(table, "name");
                int contentIndex = IndexOfTableColumn(table, "content");
                if (nameIndex < 0 || contentIndex < 0) continue;
                foreach (StreamTableRowSyntax row in table.Rows)
                {
                    if (row.Cells.Count != table.Headers.Count
                        || row.Cells[nameIndex] is not NameExpressionSyntax name)
                    {
                        continue;
                    }
                    yield return new StreamContentNode(name.IdentifierToken, null, row.Cells[contentIndex], table);
                }
            }
        }

        private static int IndexOfTableColumn(StreamTableSyntax table, string name)
        {
            for (int index = 0; index < table.Headers.Count; index++)
            {
                if (string.Equals(table.Headers[index].Text, name, StringComparison.Ordinal)) return index;
            }
            return -1;
        }

        private sealed record StreamContentNode(
            SyntaxToken Identifier,
            SyntaxToken? ColonToken,
            ExpressionSyntax Content,
            StreamTableSyntax? Table);

        private static IEnumerable<StreamNodeSyntax> EnumerateStreamNodes(IEnumerable<StreamNodeSyntax> nodes)
        {
            foreach (StreamNodeSyntax node in nodes)
            {
                yield return node;
                foreach (StreamNodeSyntax child in EnumerateStreamNodes(node.Children)) yield return child;
            }
        }

        private static BoundLayoutNode? FindLayoutNode(BoundLayoutNode node, string name)
        {
            if (node.Name == name) return node;
            foreach (BoundLayoutNode child in node.Children)
            {
                BoundLayoutNode? found = FindLayoutNode(child, name);
                if (found is not null) return found;
            }
            return null;
        }

        private static string GetLayoutSemanticPath(BoundLayoutNode root, BoundLayoutNode target)
        {
            var path = new List<string>();
            return Find(root) ? string.Join('.', path) : target.Name;

            bool Find(BoundLayoutNode node)
            {
                path.Add(node.Name);
                if (ReferenceEquals(node, target)) return true;
                foreach (BoundLayoutNode child in node.Children)
                {
                    if (Find(child)) return true;
                }
                path.RemoveAt(path.Count - 1);
                return false;
            }
        }

        private void BindLayoutBindings(CompilationUnitSyntax root)
        {
            foreach (LayoutBindingDeclarationSyntax syntax in root.Members.OfType<LayoutBindingDeclarationSyntax>())
            {
                if (!_scope.TryLookup(syntax.LayoutIdentifier.Text, out Symbol? target))
                {
                    Report("COPE-LAYOUT-BIND-0002", $"Layout binding target '{syntax.LayoutIdentifier.Text}' could not be resolved.", syntax.LayoutIdentifier);
                    continue;
                }

                if (target is LayoutTypeSymbol)
                {
                    Report("COPE-LAYOUT-BIND-0003", $"'{syntax.LayoutIdentifier.Text}' is a layout type, not a concrete layout realization. Bind a concrete layout that satisfies the contract.", syntax.LayoutIdentifier);
                    continue;
                }

                if (target is not LayoutSymbol layout || layout.BoundLayout is null)
                {
                    Report("COPE-LAYOUT-BIND-0002", $"'{syntax.LayoutIdentifier.Text}' is not a concrete compiler-known layout.", syntax.LayoutIdentifier);
                    continue;
                }

                BoundLayoutSatisfaction? satisfaction = layout.BoundLayout.Satisfaction;
                if (satisfaction is not { IsSatisfied: true }
                    || !_scope.TryLookup(satisfaction.ContractName, out Symbol? contractSymbol)
                    || contractSymbol is not LayoutTypeSymbol contract)
                {
                    Report("COPE-LAYOUT-BIND-0004", $"Layout '{layout.Name}' must satisfy a known layout type before it can be bound.", syntax.LayoutIdentifier);
                    continue;
                }

                if (!TryGetPresentationFactory(out NpmFunctionSymbol createElement))
                {
                    Report("COPE-LAYOUT-BIND-0010", $"Binding '{layout.Name}' requires the bounded '{PresentationFactoryName}' import because declared layout boxes lower to renderer hosts.", syntax.LayoutIdentifier);
                    continue;
                }

                string runtimeName = layout.Name + "Binding";
                var runtimeFunction = new FunctionSymbol(
                    runtimeName,
                    [],
                    PresentationNodeType,
                    stableIdentity: layout.StableIdentity + "::binding");
                if (!_global.TryDeclare(runtimeFunction))
                {
                    Report("COPE-LAYOUT-BIND-0011", $"Generated binding value '{runtimeName}' conflicts with an existing declaration.", syntax.LayoutIdentifier);
                    continue;
                }

                IReadOnlyDictionary<string, string> classesByNode;
                try
                {
                    classesByNode = LayoutDataCompiler.ProjectReact(layout.BoundLayout).ClassesBySlot;
                }
                catch (InvalidOperationException exception)
                {
                    Report("COPE-LAYOUT-BIND-0012", $"Binding '{layout.Name}' cannot realize its layout hosts: {exception.Message}", syntax.LayoutIdentifier);
                    continue;
                }


                var entries = new List<BoundLayoutBindingEntry>();
                var boundNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (LayoutBindingEntrySyntax entry in syntax.Entries)
                {
                    string slotName = entry.SlotIdentifier.Text;
                    if (!boundNames.Add(slotName))
                    {
                        Report("COPE-LAYOUT-BIND-0005", $"Slot '{layout.Name}.{slotName}' is bound more than once. Singular slots require exactly one component.", entry.SlotIdentifier);
                        continue;
                    }

                    if (!layout.Slots.TryGetValue(slotName, out LayoutSlotSymbol? slot))
                    {
                        Report("COPE-LAYOUT-BIND-0006", $"'{slotName}' is not a named region of layout '{layout.Name}'.", entry.SlotIdentifier);
                        continue;
                    }

                    if (!slot.IsBindable)
                    {
                        Report("COPE-LAYOUT-BIND-0007", $"'{slot.SemanticPath}' is a structural {slot.Kind.ToString().ToLowerInvariant()} region, not a bindable slot.", entry.SlotIdentifier);
                        continue;
                    }

                    BoundExpression component = BindExpression(entry.Value, PresentationNodeType);
                    if (component.Type != PresentationNodeType)
                    {
                        Report("COPE-LAYOUT-BIND-0008", $"Binding for '{slot.SemanticPath}' must be a renderable '{PresentationNodeType.Name}' component/view expression; got '{component.Type.Name}'.", entry.Value is NameExpressionSyntax name ? name.IdentifierToken : entry.SlotIdentifier);
                        continue;
                    }

                    entries.Add(new BoundLayoutBindingEntry(slot, entry, component));
                }

                LayoutSlotSymbol[] missing = layout.Slots.Values
                    .Where(slot => slot.IsBindable && !boundNames.Contains(slot.Name))
                    .OrderBy(slot => slot.SemanticPath, StringComparer.Ordinal)
                    .ToArray();
                if (missing.Length > 0)
                {
                    Report("COPE-LAYOUT-BIND-0009", $"Binding for '{layout.Name}' is incomplete. Missing required slots: {string.Join(", ", missing.Select(slot => slot.SemanticPath))}.", syntax.LayoutIdentifier);
                }

                BoundLayoutNode realizationRoot = layout.BoundLayout.Root.Children.Count == 1
                    ? layout.BoundLayout.Root.Children[0]
                    : layout.BoundLayout.Root;
                _layoutBindings.Add(new BoundLayoutBinding(
                    layout,
                    contract,
                    syntax,
                    runtimeFunction,
                    createElement.Name,
                    new BoundLayoutReactRealization(realizationRoot, classesByNode),
                    entries));
            }
        }

        private bool TryReportNonLayoutContractUse(int position)
        {
            LayoutDeclarationSyntax? layout = _tree.Root.Members
                .OfType<LayoutDeclarationSyntax>()
                .FirstOrDefault(candidate => candidate.ContractIdentifier?.Position == position);
            if (layout?.ContractIdentifier is null) return false;
            string name = layout.ContractIdentifier.Text;
            if (_aliases.ContainsKey(name))
            {
                Report("COPE-LAYOUT-TYPE-0016", $"'{name}' is an ordinary type and cannot be used as a layout contract. Declare 'layout type {name} {{ ... }}' instead.", layout.ContractIdentifier);
                return true;
            }
            if (_interfaces.ContainsKey(name))
            {
                Report("COPE-LAYOUT-TYPE-0017", $"'{name}' is a runtime interface and cannot be used as a layout contract. Layout conformance requires a 'layout type'.", layout.ContractIdentifier);
                return true;
            }
            return false;
        }

        private void PredeclareFunctions(CompilationUnitSyntax root)
        {
            foreach (var m in root.Members.OfType<FunctionDeclarationSyntax>())
            {
                if (ReportReservedJsonName(m.Identifier))
                {
                    continue;
                }
                if (m.Identifier.Text is "tsonAsset" or "tsonEncode")
                {
                    string name = m.Identifier.Text;
                    Report(name == "tsonEncode" ? "COPE-TSON-ENCODE-0001" : "COPE-TSON-ASSET-0001", $"'{name}' is a compiler intrinsic and cannot be redefined.", m.Identifier);
                    continue;
                }
                if (m.Identifier.Text == "TsonEncodeError")
                {
                    Report(
                        "COPE-TSON-ENCODE-0001",
                        "'TsonEncodeError' is a compiler-owned TSON encoding error enum.",
                        m.Identifier);
                    continue;
                }
                var typeParameters = BindHostParameters(m.GenericParameters, m.TypeParameters, CreateFunctionStableIdentity(m.Identifier.Text));
                _activeTypeParameters = CreateTypeParameterScope(typeParameters);
                var ps = new List<ParameterSymbol>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in m.Parameters)
                {
                    ReportReservedJsonName(p.Identifier);
                    if (p.Identifier.Text is "tsonEncode" or "TsonEncodeError")
                    {
                        Report(
                            "COPE-TSON-ENCODE-0001",
                            $"'{p.Identifier.Text}' is compiler-owned and cannot be declared or shadowed.",
                            p.Identifier);
                    }
                    var pt = BindType(p.Type, p.Identifier, missingId: "COPE-TYPE-0002", missingPrefix: "parameter");
                    ValidateRuntimeValueType(pt, p.Identifier, "parameter");
                    if (!seen.Add(p.Identifier.Text)) Report("COPE-BIND-0005", $"Duplicate parameter '{p.Identifier.Text}'.", p.Identifier);
                    ps.Add(new ParameterSymbol(p.Identifier.Text, pt, GetAuthoredAliasName(p.Type)));
                }
                var rt = BindType(m.ReturnType, m.Identifier, missingId: "COPE-TYPE-0002", missingPrefix: "function return");
                ValidateFunctionReturnType(rt, m.Identifier);
                if (m.GeneratorStarToken is not null && rt is not IterableTypeSymbol)
                {
                    Report("COPE-GEN-0001", "Generator functions must declare a return type of Iterable<T>.", m.Identifier);
                }
                if (m.GeneratorStarToken is not null && m.AsyncKeyword is not null)
                {
                    Report("COPE-GEN-0002", "Async generators are not supported.", m.AsyncKeyword);
                }
                _activeTypeParameters = null;
                var fn = new FunctionSymbol(
                    m.Identifier.Text,
                    ps,
                    rt,
                    GetAuthoredAliasName(m.ReturnType),
                    CreateFunctionStableIdentity(m.Identifier.Text),
                    m.AsyncKeyword is not null,
                    m.GeneratorStarToken is not null,
                    m.RemoteKeyword is not null)
                {
                    TypeParameters = typeParameters
                };
                if (m.RemoteKeyword is not null)
                {
                    ValidateRemoteFunction(m, fn);
                }
                if (_enumTypes.ContainsKey(fn.Name) || _recordTypes.ContainsKey(fn.Name))
                {
                    Report("COPE-BIND-0002", $"Name '{fn.Name}' is already used by a named type.", m.Identifier);
                    continue;
                }
                if (!_global.TryDeclare(fn)) Report("COPE-BIND-0002", $"Duplicate declaration '{fn.Name}'.", m.Identifier);
            }
        }
        private void PredeclareEnums(CompilationUnitSyntax root)
        {
            foreach (var m in root.Members.OfType<EnumDeclarationSyntax>())
            {
                if (_rejectedTypeDeclarations.Contains(m))
                {
                    continue;
                }

                if (ReportReservedJsonName(m.Identifier))
                {
                    continue;
                }
                if (m.Identifier.Text is "tsonAsset" or "tsonEncode")
                {
                    string name = m.Identifier.Text;
                    Report(name == "tsonEncode" ? "COPE-TSON-ENCODE-0001" : "COPE-TSON-ASSET-0001", $"'{name}' is a compiler intrinsic and cannot be redefined.", m.Identifier);
                    continue;
                }
                if (m.Identifier.Text is "TableBoundsError" or "TableKeyError" or "TableEditError" or "TableRelationError")
                {
                    Report("COPE-TABLE-0002", $"'{m.Identifier.Text}' is a compiler-owned table error enum.", m.Identifier);
                    continue;
                }
                if (m.Identifier.Text == "TsonEncodeError")
                {
                    Report("COPE-TSON-ENCODE-0001", "'TsonEncodeError' is a compiler-owned TSON encoding error enum.", m.Identifier);
                    continue;
                }
                string? identity = CreateDeclarationStableIdentity(m.Identifier.Text);
                var enumType = new EnumTypeSymbol(m.Identifier.Text, identity);
                if (_tableTypes.ContainsKey(m.Identifier.Text))
                {
                    Report("COPE-TABLE-0002", $"Name '{m.Identifier.Text}' is already used by a record table.", m.Identifier);
                    continue;
                }
                if (!_global.TryDeclare(new VariableSymbol(m.Identifier.Text, enumType, true)) || _enumTypes.ContainsKey(m.Identifier.Text))
                {
                    Report("COPE-ENUM-0001", $"Duplicate enum declaration '{m.Identifier.Text}'.", m.Identifier);
                    continue;
                }
                _enumTypes[m.Identifier.Text] = enumType;
            }
        }

        private void BindEnumBodies(CompilationUnitSyntax root)
        {
            foreach (var decl in root.Members.OfType<EnumDeclarationSyntax>())
            {
                if (decl.Identifier.Text is "TableBoundsError" or "TableKeyError" or "TableEditError" or "TableRelationError")
                {
                    continue;
                }
                if (!_enumTypes.TryGetValue(decl.Identifier.Text, out var enumType))
                    continue;
                var seenCases = new HashSet<string>(StringComparer.Ordinal);
                foreach (var @case in decl.Cases)
                {
                    if (!seenCases.Add(@case.Identifier.Text))
                    {
                        Report("COPE-ENUM-0002", $"Duplicate enum case '{@case.Identifier.Text}' in enum '{enumType.Name}'.", @case.Identifier);
                        continue;
                    }
                    var seenPayload = new HashSet<string>(StringComparer.Ordinal);
                    var payloadFields = new List<EnumPayloadFieldSymbol>();
                    foreach (var field in @case.PayloadFields)
                    {
                        if (!seenPayload.Add(field.Identifier.Text))
                        {
                            Report("COPE-ENUM-0003", $"Duplicate payload field '{field.Identifier.Text}' in enum case '{@case.Identifier.Text}'.", field.Identifier);
                            continue;
                        }
                        TypeSymbol payloadType = BindType(field.Type, field.Identifier, "COPE-TYPE-0002", "enum payload");
                        ValidateRuntimeValueType(payloadType, field.Identifier, "enum payload");
                        payloadFields.Add(new EnumPayloadFieldSymbol(field.Identifier.Text, payloadType));
                    }
                    enumType.AddCase(new EnumCaseSymbol(@case.Identifier.Text, enumType, payloadFields));
                }
            }
        }

        private void PredeclareTemplates(CompilationUnitSyntax root)
        {
            foreach (TemplateDeclarationSyntax syntax in root.Members.OfType<TemplateDeclarationSyntax>())
            {
                var typeParameters = new List<TypeParameterSymbol>();
                var names = new HashSet<string>(StringComparer.Ordinal);
                for (int index = 0; index < syntax.TypeParameters.Count; index++)
                {
                    TypeParameterSyntax typeParameter = syntax.TypeParameters[index];
                    if (!names.Add(typeParameter.Identifier.Text))
                    {
                        Report("COPE-TEMPLATE-0002", $"Duplicate template type parameter '{typeParameter.Identifier.Text}'.", typeParameter.Identifier);
                    }
                    typeParameters.Add(new TypeParameterSymbol(
                        typeParameter.Identifier.Text,
                        new TypeParameterTypeSymbol(typeParameter.Identifier.Text, index),
                        BindTemplateRequirements(typeParameter)));
                }

                _activeTypeParameters = CreateTypeParameterScope(typeParameters);
                var typeParameterDefaults = new List<TypeSymbol?>();
                for (int index = 0; index < syntax.TypeParameters.Count; index++)
                {
                    TypeParameterSyntax parameterSyntax = syntax.TypeParameters[index];
                    TypeSymbol? defaultType = parameterSyntax.DefaultType is null
                        ? null
                        : BindType(parameterSyntax.DefaultType, parameterSyntax.Identifier, "COPE-TEMPLATE-0008", "template type parameter default");
                    typeParameterDefaults.Add(defaultType);
                }
                var parameters = new List<ParameterSymbol>();
                var parameterNames = new HashSet<string>(names, StringComparer.Ordinal);
                foreach (TemplateParameterSyntax parameter in syntax.Parameters)
                {
                    if (!parameterNames.Add(parameter.Identifier.Text))
                    {
                        Report("COPE-TEMPLATE-0002", $"Duplicate template parameter '{parameter.Identifier.Text}'.", parameter.Identifier);
                    }
                    TypeSymbol type = BindType(parameter.Type, parameter.Identifier, "COPE-TEMPLATE-0002", "template parameter");
                    parameters.Add(new ParameterSymbol(parameter.Identifier.Text, type, GetAuthoredAliasName(parameter.Type), isStatic: true));
                }
                TypeSymbol returnType = BindType(syntax.ReturnType, syntax.Identifier, "COPE-TEMPLATE-0005", "template result");
                _activeTypeParameters = null;
                if (returnType == PrimitiveTypeSymbol.Error || returnType == PrimitiveTypeSymbol.Void)
                {
                    Report("COPE-TEMPLATE-0005", $"Template '{syntax.Identifier.Text}' must declare a constructible typed result, not '{returnType.Name}'.", syntax.Identifier);
                }

                var symbol = new TemplateSymbol(
                    syntax.Identifier.Text,
                    parameters,
                    returnType,
                    CreateDeclarationStableIdentity(syntax.Identifier.Text) ?? "template:" + syntax.Identifier.Text,
                    GetAuthoredAliasName(syntax.ReturnType))
                {
                    TypeParameters = typeParameters,
                    TypeParameterDefaults = typeParameterDefaults,
                };
                if (!_global.TryDeclare(symbol))
                {
                    Report("COPE-BIND-0002", $"Duplicate declaration '{symbol.Name}'.", syntax.Identifier);
                    continue;
                }
                var declaration = new BoundTemplateDeclaration(symbol, syntax);
                symbol.Declaration = declaration;
                _templates.Add(declaration);
            }
        }

        /// <summary>
        /// Binds the deliberately small static language into a plan that contains
        /// no expression syntax. This is intentionally separate from runtime
        /// statement binding: a template body is structural input, not code which
        /// may reach a runtime backend.
        /// </summary>
        private void BindTemplatePlans()
        {
            // Defaults are bound for every declaration before any body. This
            // makes a forward template instantiation observe the same defaults
            // as a backward reference.
            foreach (BoundTemplateDeclaration declaration in _templates)
            {
                Scope previousScope = _scope;
                Dictionary<string, TypeParameterSymbol>? previousParameters = _activeTypeParameters;
                _scope = new Scope(_global);
                _activeTypeParameters = CreateTypeParameterScope(declaration.Symbol.TypeParameters);
                var parameters = new List<VariableSymbol>();
                for (int index = 0; index < declaration.Syntax.TypeParameters.Count; index++)
                {
                    TypeParameterSyntax parameterSyntax = declaration.Syntax.TypeParameters[index];
                    TypeSymbol? defaultType = declaration.Symbol.TypeParameterDefaults[index];
                    if (defaultType is not null
                        && defaultType != PrimitiveTypeSymbol.Error
                        && !Satisfies(declaration.Symbol.TypeParameters[index].Requirements, defaultType, parameterSyntax.Identifier))
                    {
                        Report(
                            "COPE-TEMPLATE-0008",
                            $"Default type '{defaultType.Name}' does not satisfy constraints for template type parameter '{parameterSyntax.Identifier.Text}'.",
                            parameterSyntax.Identifier);
                    }
                }
                foreach (ParameterSymbol parameter in declaration.Symbol.Parameters)
                {
                    var boundParameter = new VariableSymbol(parameter.Name, parameter.Type, true, parameter.AuthoredAliasName);
                    _scope.TryDeclare(boundParameter);
                    parameters.Add(boundParameter);
                }

                bool previousLayoutMode = _bindingLayoutValues;
                _bindingLayoutValues = declaration.Syntax.LayoutBody is not null;
                var defaults = new List<BoundTemplateValue?>();
                for (int index = 0; index < declaration.Syntax.Parameters.Count; index++)
                {
                    TemplateParameterSyntax syntaxParameter = declaration.Syntax.Parameters[index];
                    BoundTemplateValue? defaultValue = syntaxParameter.DefaultValue is null
                        ? null
                        : BindTemplateValue(syntaxParameter.DefaultValue, declaration.Symbol.Parameters[index].Type);
                    if (defaultValue is not null && !IsAssignable(declaration.Symbol.Parameters[index].Type, defaultValue.Type))
                    {
                        Report(
                            "COPE-TEMPLATE-0008",
                            $"Default for static parameter '{syntaxParameter.Identifier.Text}' must have type '{declaration.Symbol.Parameters[index].Type.Name}', got '{defaultValue.Type.Name}'.",
                            syntaxParameter.Identifier);
                    }
                    defaults.Add(defaultValue);
                }

                declaration.Parameters = parameters;
                declaration.ParameterDefaults = defaults;
                _bindingLayoutValues = previousLayoutMode;
                _activeTypeParameters = previousParameters;
                _scope = previousScope;
            }

            foreach (BoundTemplateDeclaration declaration in _templates)
            {
                Scope previousScope = _scope;
                Dictionary<string, TypeParameterSymbol>? previousParameters = _activeTypeParameters;
                TypeSymbol? previousTemplateResultType = _activeTemplateResultType;
                _scope = new Scope(_global);
                _activeTypeParameters = CreateTypeParameterScope(declaration.Symbol.TypeParameters);
                _activeTemplateResultType = declaration.Symbol.ReturnType;
                foreach (VariableSymbol parameter in declaration.Parameters)
                {
                    _scope.TryDeclare(parameter);
                }
                bool previousLayoutMode = _bindingLayoutValues;
                _bindingLayoutValues = declaration.Syntax.LayoutBody is not null;
                declaration.Plan = declaration.Syntax.LayoutBody is { } layoutBody
                    ? new BoundTemplateBlock(layoutBody.LayoutKeyword,
                        [new BoundTemplateReturn(layoutBody.LayoutKeyword, BindLayoutConstruction(layoutBody))])
                    : BindTemplateBlock(declaration.Syntax.Body);
                _bindingLayoutValues = previousLayoutMode;
                _activeTemplateResultType = previousTemplateResultType;
                _activeTypeParameters = previousParameters;
                _scope = previousScope;
            }
        }

        private BoundTemplateBlock BindTemplateBlock(BlockStatementSyntax syntax)
            => new(syntax.OpenBraceToken, syntax.Statements.Select(BindTemplateStatement).ToArray());

        private BoundTemplateStatement BindTemplateStatement(StatementSyntax syntax)
        {
            switch (syntax)
            {
                case BlockStatementSyntax block:
                    Scope previous = _scope;
                    _scope = new Scope(previous);
                    BoundTemplateBlock result = BindTemplateBlock(block);
                    _scope = previous;
                    return result;
                case VariableDeclarationStatementSyntax variable:
                    if (variable.Keyword.Kind != SyntaxKind.ConstKeyword)
                    {
                        Report("COPE-STATIC-0001", "Template-local values must be immutable 'const' declarations.", variable.Keyword);
                    }
                    TypeSymbol? declaredLocalType = variable.Type is null
                        ? null
                        : BindType(variable.Type, variable.Identifier, "COPE-TEMPLATE-0002", "template local");
                    BoundTemplateValue initializer = BindTemplateValue(variable.Initializer, declaredLocalType);
                    TypeSymbol localType = declaredLocalType ?? initializer.Type;
                    if (!IsAssignable(localType, initializer.Type))
                    {
                        Report("COPE-TEMPLATE-0002", $"Template local '{variable.Identifier.Text}' expected '{localType.Name}', got '{initializer.Type.Name}'.", variable.Identifier);
                    }
                    var local = new VariableSymbol(variable.Identifier.Text, localType, true);
                    if (!_scope.TryDeclare(local))
                    {
                        Report("COPE-BIND-0002", $"Duplicate declaration '{local.Name}'.", variable.Identifier);
                    }
                    return new BoundTemplateLocal(variable.Identifier, local, initializer);
                case ExpressionStatementSyntax { Expression: CallExpressionSyntax call } expression
                    when call.Target is NameExpressionSyntax { IdentifierToken.Text: "emit" } && call.Arguments.Count == 1:
                    return new BoundTemplateEmit(call.OpenParenToken, BindTemplateValue(call.Arguments[0]));
                case ExpressionStatementSyntax expression:
                    Report("COPE-STATIC-0003", "Only emit(artifact) is allowed as a template expression statement.", FirstToken(expression.Expression));
                    return new BoundTemplateBlock(FirstToken(expression.Expression), []);
                case ReturnStatementSyntax returned:
                    BoundTemplateValue? returnedValue = returned.Expression is null
                        ? null
                        : BindTemplateValue(returned.Expression, _activeTemplateResultType);
                    if (_activeTemplateResultType is not null
                        && (returnedValue is null || !IsAssignable(_activeTemplateResultType, returnedValue.Type)))
                    {
                        Report(
                            "COPE-TEMPLATE-0005",
                            $"Template result must satisfy declared type '{_activeTemplateResultType.Name}', got '{returnedValue?.Type.Name ?? "void"}'.",
                            returned.ReturnKeyword);
                    }
                    return new BoundTemplateReturn(returned.ReturnKeyword, returnedValue);
                case StaticIfStatementSyntax staticIf:
                    BoundTemplateValue condition = BindTemplateValue(staticIf.Condition);
                    if (condition.Type != PrimitiveTypeSymbol.Boolean)
                    {
                        Report("COPE-STATIC-0001", "Static if condition must be a statically evaluable boolean.", staticIf.StaticKeyword);
                    }
                    return new BoundStaticIf(staticIf.StaticKeyword, condition, BindTemplateStatement(staticIf.ThenStatement), staticIf.ElseStatement is null ? null : BindTemplateStatement(staticIf.ElseStatement));
                case StaticForStatementSyntax staticFor:
                    BoundTemplateValue iterable = BindTemplateValue(staticFor.Iterable);
                    if (iterable.Type is not ArrayTypeSymbol arrayType)
                    {
                        Report("COPE-STATIC-0006", "Static for requires a tuple or array with statically known contents.", staticFor.StaticKeyword);
                        iterable = new BoundTemplateArray(staticFor.OpenParenToken, []);
                        arrayType = (ArrayTypeSymbol)iterable.Type;
                    }
                    var item = new VariableSymbol(staticFor.Identifier.Text, arrayType.ElementType, true);
                    Scope loopPrevious = _scope;
                    _scope = new Scope(loopPrevious);
                    _scope.TryDeclare(item);
                    BoundTemplateStatement body = BindTemplateStatement(staticFor.Body);
                    _scope = loopPrevious;
                    return new BoundStaticFor(staticFor.StaticKeyword, item, iterable, body);
                case StaticMatchStatementSyntax match:
                    return BindStaticMatch(match);
                case WhileStatementSyntax or ForStatementSyntax or ForOfStatementSyntax:
                    Report("COPE-STATIC-0002", "Unbounded static operation. Templates do not permit while or ordinary for loops.", FirstToken(syntax));
                    return new BoundTemplateBlock(FirstToken(syntax), []);
                default:
                    Report("COPE-STATIC-0003", "Unsupported static construct. Templates permit only const, emit, return, static if, static match, and finite static for.", FirstToken(syntax));
                    return new BoundTemplateBlock(FirstToken(syntax), []);
            }
        }

        private BoundStaticMatch BindStaticMatch(StaticMatchStatementSyntax syntax)
        {
            BoundTemplateValue input = BindTemplateValue(syntax.Expression);
            var arms = new List<BoundStaticMatchArm>();
            var patterns = new HashSet<object?>();
            foreach (StaticMatchArmSyntax arm in syntax.Arms)
            {
                BoundTemplateLiteral pattern = BindStaticMatchPattern(arm.Pattern);
                if (!patterns.Add(pattern.Value))
                {
                    Report("COPE-STATIC-0004", $"Duplicate static match case '{pattern.Value}'.", arm.ArrowToken);
                }
                arms.Add(new BoundStaticMatchArm(pattern, BindTemplateStatement(arm.Statement)));
            }
            if (input.Type == PrimitiveTypeSymbol.Boolean
                && (!patterns.Contains(true) || !patterns.Contains(false)))
            {
                Report("COPE-STATIC-0004", "Static match over boolean values must include both true and false arms.", syntax.MatchKeyword);
            }
            return new BoundStaticMatch(syntax.StaticKeyword, input, arms);
        }

        private BoundTemplateLiteral BindStaticMatchPattern(MatchPatternSyntax pattern)
        {
            SyntaxToken token = pattern.CaseIdentifier;
            return token.Kind switch
            {
                SyntaxKind.TrueKeyword => new BoundTemplateLiteral(token, true, PrimitiveTypeSymbol.Boolean),
                SyntaxKind.FalseKeyword => new BoundTemplateLiteral(token, false, PrimitiveTypeSymbol.Boolean),
                SyntaxKind.StringToken => new BoundTemplateLiteral(token, token.Value as string ?? token.Text.Trim('"'), PrimitiveTypeSymbol.String),
                SyntaxKind.NumberToken when token.Value is int integer => new BoundTemplateLiteral(token, integer, PrimitiveTypeSymbol.Int),
                SyntaxKind.IdentifierToken => new BoundTemplateLiteral(token, token.Text, PrimitiveTypeSymbol.String),
                _ => ReportUnsupportedStaticPattern(token),
            };
        }

        private BoundTemplateLiteral ReportUnsupportedStaticPattern(SyntaxToken token)
        {
            Report("COPE-STATIC-0003", "Static match patterns must be literal values in M0.", token);
            return new BoundTemplateLiteral(token, null, PrimitiveTypeSymbol.Error);
        }

        private BoundTemplateValue BindTemplateValue(ExpressionSyntax syntax, TypeSymbol? contextualType = null)
        {
            if (_bindingLayoutValues)
            {
                return BindLayoutStaticValue(syntax, contextualType);
            }
            switch (syntax)
            {
                case LiteralExpressionSyntax literal:
                    return BindTemplateLiteral(literal.LiteralToken);
                case TemplateExpressionSyntax template:
                    return new BoundTemplateString(template.TemplateToken, template.Parts.Select(part => part switch
                    {
                        TemplateTextPartSyntax text => new BoundTemplateLiteral(template.TemplateToken, text.Text, PrimitiveTypeSymbol.String),
                        TemplateInterpolationPartSyntax interpolation => BindTemplateValue(interpolation.Expression),
                        _ => new BoundTemplateLiteral(template.TemplateToken, null, PrimitiveTypeSymbol.Error),
                    }).ToArray());
                case NameExpressionSyntax name:
                    if (_scope.TryLookup(name.IdentifierToken.Text, out Symbol? symbol) && symbol is VariableSymbol local)
                    {
                        return new BoundTemplateLocalReference(name.IdentifierToken, local);
                    }
                    Report("COPE-TEMPLATE-0002", $"Unknown static value '{name.IdentifierToken.Text}'.", name.IdentifierToken);
                    return new BoundTemplateLiteral(name.IdentifierToken, null, PrimitiveTypeSymbol.Error);
                case ParenthesizedExpressionSyntax parenthesized:
                    return BindTemplateValue(parenthesized.Expression, contextualType);
                case ReflectExpressionSyntax reflection:
                    return BindReflectionQuery(reflection);
                case ArrayLiteralExpressionSyntax array:
                    TypeSymbol? contextualElementType = (contextualType as ArrayTypeSymbol)?.ElementType;
                    BoundTemplateValue[] elements = array.Elements
                        .Select(element => BindTemplateValue(element, contextualElementType))
                        .ToArray();
                    TypeSymbol? elementType = contextualElementType ?? elements.FirstOrDefault()?.Type;
                    if (contextualElementType is null && IsFileArtifact(elementType)
                        && elements.Any(element => element.Type != elementType)
                        && elements.All(element => IsFileArtifact(element.Type)))
                    {
                        elementType = ArtifactTypeSymbol.FileArtifact;
                    }
                    foreach (BoundTemplateValue element in elements)
                    {
                        if (elementType is not null && !IsAssignable(elementType, element.Type))
                        {
                            Report(
                                "COPE-TEMPLATE-0017",
                                $"Template array element expected '{elementType.Name}', got '{element.Type.Name}'.",
                                element.Anchor);
                        }
                    }
                    return new BoundTemplateArray(array.OpenBracketToken, elements, elementType);
                case BinaryExpressionSyntax binary when binary.OperatorToken.Kind == SyntaxKind.PlusToken:
                    BoundTemplateValue left = BindTemplateValue(binary.Left);
                    BoundTemplateValue right = BindTemplateValue(binary.Right);
                    if (left.Type != PrimitiveTypeSymbol.String || right.Type != PrimitiveTypeSymbol.String)
                    {
                        Report("COPE-STATIC-0003", "Static '+' currently requires two static strings.", binary.OperatorToken);
                    }
                    return new BoundTemplateBinary(binary.OperatorToken, binary.OperatorToken.Kind, left, right, PrimitiveTypeSymbol.String);
                case ObjectLiteralExpressionSyntax record when contextualType is RecordTypeSymbol:
                    return new BoundTemplateOrdinaryExpression(
                        record.OpenBraceToken,
                        BindExpression(record, contextualType));
                case ObjectLiteralExpressionSyntax record:
                    return BindTemplateRecord(record);
                case MemberAccessExpressionSyntax access:
                    return BindTemplateMemberAccess(access);
                case CallExpressionSyntax call:
                    return BindTemplateCall(call, []);
                case GenericCallExpressionSyntax generic:
                    return BindTemplateCall(generic, generic.TypeArguments);
                case TemplateInstantiationExpressionSyntax instantiation:
                    return BindTemplateInstantiation(instantiation);
                case TsXmlElementExpressionSyntax element:
                    return BindTemplateXmlElement(element);
                default:
                    Report("COPE-STATIC-0003", "Unsupported static expression. Use literals, immutable records, finite arrays, locals, template invocations, or artifact constructors.", FirstToken(syntax));
                    return new BoundTemplateLiteral(FirstToken(syntax), null, PrimitiveTypeSymbol.Error);
            }
        }

        private BoundTemplateValue BindReflectionQuery(ReflectExpressionSyntax reflection)
        {
            if (reflection.Expression is not GenericCallExpressionSyntax generic
                || generic.Target is not NameExpressionSyntax name)
            {
                Report(
                    "COPE-REFLECT-0002",
                    "Unsupported semantic reflection query. Supported queries are reflect nameOf<T>(), reflect fieldsOf<T>(), reflect enumCasesOf<T>(), and reflect callsOf<F>().",
                    reflection.ReflectKeyword);
                return new BoundTemplateLiteral(reflection.ReflectKeyword, null, PrimitiveTypeSymbol.Error);
            }

            BoundTemplateValue value;
            BoundSemanticReflectionQuery query;
            BoundTemplateValue[] arguments = generic.Arguments.Select(argument => BindTemplateValue(argument)).ToArray();
            switch (name.IdentifierToken.Text)
            {
                case "nameOf":
                    query = BoundSemanticReflectionQuery.NameOf;
                    value = BindNameOf(name.IdentifierToken, generic.TypeArguments, arguments);
                    break;
                case "fieldsOf":
                    query = BoundSemanticReflectionQuery.FieldsOf;
                    value = BindFieldsOf(name.IdentifierToken, generic.TypeArguments, arguments);
                    break;
                case "enumCasesOf":
                    query = BoundSemanticReflectionQuery.EnumCasesOf;
                    value = BindEnumCasesOf(name.IdentifierToken, generic.TypeArguments, arguments);
                    break;
                case "callsOf":
                    query = BoundSemanticReflectionQuery.CallsOf;
                    value = BindCallsOf(name.IdentifierToken, generic.TypeArguments, arguments);
                    break;
                default:
                    Report(
                        "COPE-REFLECT-0002",
                        $"Unsupported semantic reflection query '{name.IdentifierToken.Text}'. Supported queries are nameOf, fieldsOf, enumCasesOf, and callsOf.",
                        name.IdentifierToken);
                    return new BoundTemplateLiteral(reflection.ReflectKeyword, null, PrimitiveTypeSymbol.Error);
            }

            return new BoundTemplateReflection(reflection.ReflectKeyword, query, value);
        }

        private BoundTemplateValue BindTemplateRecord(ObjectLiteralExpressionSyntax syntax)
        {
            var fields = new List<BoundTemplateStructuralField>();
            var fieldTypes = new List<StructuralFieldSymbol>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectPropertySyntax property in syntax.Properties)
            {
                if (!names.Add(property.NameToken.Text))
                {
                    Report("COPE-STATIC-0003", $"Duplicate static object field '{property.NameToken.Text}'.", property.NameToken);
                    continue;
                }
                BoundTemplateValue value = BindTemplateValue(property.ValueExpression);
                fields.Add(new BoundTemplateStructuralField(property.NameToken.Text, value));
                fieldTypes.Add(new StructuralFieldSymbol(property.NameToken.Text, value.Type, fieldTypes.Count, false, true));
            }
            return new BoundTemplateStructuralObject(syntax.OpenBraceToken, new StructuralObjectTypeSymbol(fieldTypes), fields);
        }

        private BoundTemplateValue BindTemplateMemberAccess(MemberAccessExpressionSyntax syntax)
        {
            BoundTemplateValue receiver = BindTemplateValue(syntax.Target);
            TypeSymbol memberType = TryGetStructuralField(receiver.Type, syntax.NameToken.Text, out StructuralFieldSymbol? field)
                ? field!.Type
                : PrimitiveTypeSymbol.Error;
            if (memberType == PrimitiveTypeSymbol.Error)
            {
                Report("COPE-STATIC-0003", $"Static value of type '{receiver.Type.Name}' has no field '{syntax.NameToken.Text}'.", syntax.NameToken);
            }
            return new BoundTemplateMemberAccess(syntax.NameToken, receiver, syntax.NameToken.Text, memberType);
        }

        private BoundTemplateValue BindTemplateCall(ExpressionSyntax call, IReadOnlyList<TypeSyntax> typeArgumentSyntax)
        {
            ExpressionSyntax target = call switch
            {
                CallExpressionSyntax ordinary => ordinary.Target,
                GenericCallExpressionSyntax generic => generic.Target,
                _ => throw new InvalidOperationException(),
            };
            IReadOnlyList<ExpressionSyntax> arguments = call switch
            {
                CallExpressionSyntax ordinary => ordinary.Arguments,
                GenericCallExpressionSyntax generic => generic.Arguments,
                _ => [],
            };
            SyntaxToken anchor = call switch
            {
                CallExpressionSyntax ordinary => ordinary.OpenParenToken,
                GenericCallExpressionSyntax generic => generic.OpenParenToken,
                _ => FirstToken(call),
            };
            if (target is not NameExpressionSyntax name)
            {
                Report("COPE-STATIC-0003", "Static calls require a resolved template or artifact intrinsic name.", anchor);
                return new BoundTemplateLiteral(anchor, null, PrimitiveTypeSymbol.Error);
            }
            if (name.IdentifierToken.Text is "sourceFile" or "testFile"
                && typeArgumentSyntax.Count == 1)
            {
                return BindTypedSourceArtifact(name.IdentifierToken, name.IdentifierToken.Text, typeArgumentSyntax[0], arguments);
            }
            if (_scope.TryLookup(name.IdentifierToken.Text, out Symbol? ordinaryResolved)
                && ordinaryResolved is FunctionSymbol)
            {
                BoundExpression ordinary = call switch
                {
                    CallExpressionSyntax ordinaryCall => BindCall(ordinaryCall, null),
                    GenericCallExpressionSyntax genericCall => BindGenericCall(genericCall, null),
                    _ => new BoundErrorExpression(),
                };
                return new BoundTemplateOrdinaryExpression(anchor, ordinary);
            }

            var values = arguments.Select(argument => BindTemplateValue(argument)).ToArray();
            if (name.IdentifierToken.Text == "fieldsOf")
            {
                ReportReflectionMigration(name.IdentifierToken);
                return BindFieldsOf(name.IdentifierToken, typeArgumentSyntax, values);
            }
            if (name.IdentifierToken.Text == "nameOf")
            {
                ReportReflectionMigration(name.IdentifierToken);
                return BindNameOf(name.IdentifierToken, typeArgumentSyntax, values);
            }
            if (name.IdentifierToken.Text == "enumCasesOf")
            {
                ReportReflectionMigration(name.IdentifierToken);
                return BindEnumCasesOf(name.IdentifierToken, typeArgumentSyntax, values);
            }
            if (name.IdentifierToken.Text == "callsOf")
            {
                ReportReflectionMigration(name.IdentifierToken);
                return BindCallsOf(name.IdentifierToken, typeArgumentSyntax, values);
            }
            if (TryBindArtifactIntrinsic(name.IdentifierToken, values, out BoundTemplateValue? artifact))
            {
                return artifact!;
            }
            if (!_scope.TryLookup(name.IdentifierToken.Text, out Symbol? resolved) || resolved is not TemplateSymbol template)
            {
                Report("COPE-STATIC-0005", $"Forbidden static side effect or runtime call '{name.IdentifierToken.Text}'. Templates may call only artifact constructors and other templates.", name.IdentifierToken);
                return new BoundTemplateLiteral(anchor, null, PrimitiveTypeSymbol.Error);
            }
            Report("COPE-TEMPLATE-0015", $"Template '{template.Name}' must be specialized with 'instantiate {template.Name}<...>', not called as a runtime function.", name.IdentifierToken);
            var typeArguments = typeArgumentSyntax.Select(type => BindType(type, anchor, "COPE-TEMPLATE-0002", "template type argument")).ToArray();
            if (typeArguments.Length != template.TypeParameters.Count)
            {
                Report("COPE-TEMPLATE-0002", $"Template '{template.Name}' expects {template.TypeParameters.Count} type argument(s), but received {typeArguments.Length}.", anchor);
            }
            if (values.Length != template.Parameters.Count)
            {
                Report("COPE-TEMPLATE-0002", $"Template '{template.Name}' expects {template.Parameters.Count} static argument(s), but received {values.Length}.", anchor);
            }
            for (int index = 0; index < Math.Min(values.Length, template.Parameters.Count); index++)
            {
                if (!IsAssignable(template.Parameters[index].Type, values[index].Type))
                {
                    ReportStaticArgumentMismatch(template.Parameters[index], values[index], anchor);
                }
            }
            return new BoundTemplateInvocation(anchor, template, typeArguments, values);
        }

        private void ReportReflectionMigration(SyntaxToken intrinsic)
        {
            Report(
                "COPE-REFLECT-0004",
                $"Semantic reflection query '{intrinsic.Text}' requires the explicit 'reflect' marker. Write 'reflect {intrinsic.Text}<T>()'.",
                intrinsic);
        }

        private BoundTemplateValue BindTypedSourceArtifact(
            SyntaxToken anchor,
            string artifactKind,
            TypeSyntax languageSyntax,
            IReadOnlyList<ExpressionSyntax> argumentSyntax)
        {
            string languageName = languageSyntax is IdentifierTypeSyntax identifier
                ? identifier.Identifier.Text
                : string.Empty;
            bool knownLanguage = languageName is "CopelandTS" or "CopelandTest" or "CSharp";
            if (!knownLanguage)
            {
                Report("COPE-ARTIFACT-0003", $"Unknown artifact language type '{languageName}'. Supported language types are CopelandTS, CopelandTest, and CSharp.", anchor);
            }

            bool testArtifact = artifactKind == "testFile";
            if ((testArtifact && languageName != "CopelandTest") || (!testArtifact && languageName == "CopelandTest"))
            {
                Report("COPE-ARTIFACT-0004", $"Artifact kind '{artifactKind}' is incompatible with language type '{languageName}'.", anchor);
            }

            if (argumentSyntax.Count is < 2 or > 3)
            {
                Report("COPE-TEMPLATE-0005", $"Typed '{artifactKind}<Language>' requires path, optional parameters object, and a code body.", anchor);
                return new BoundTemplateLiteral(anchor, null, PrimitiveTypeSymbol.Error);
            }

            int bodyIndex = argumentSyntax.Count - 1;
            if (argumentSyntax[bodyIndex] is not SourceCodeBlockExpressionSyntax body)
            {
                Report("COPE-ARTIFACT-0005", "Typed source artifacts require a 'code { ... }' body.", anchor);
                return new BoundTemplateLiteral(anchor, null, PrimitiveTypeSymbol.Error);
            }

            BoundTemplateValue path = BindTemplateValue(argumentSyntax[0]);
            if (path.Type != PrimitiveTypeSymbol.String)
            {
                Report("COPE-TEMPLATE-0005", "Typed source artifact paths must be static strings.", anchor);
            }
            BoundTemplateValue? suppliedParameters = argumentSyntax.Count == 3
                ? BindTemplateValue(argumentSyntax[1])
                : null;
            BoundTemplateStructuralObject parameters = suppliedParameters is BoundTemplateStructuralObject supplied
                ? supplied
                : new BoundTemplateStructuralObject(anchor, new StructuralObjectTypeSymbol([]), []);
            if (argumentSyntax.Count == 3 && suppliedParameters is not BoundTemplateStructuralObject)
            {
                Report("COPE-ARTIFACT-0007", "Typed source parameters must be an explicit object literal.", anchor);
            }
            foreach (BoundTemplateStructuralField parameter in parameters.Fields)
            {
                if (parameter.Value.Type != PrimitiveTypeSymbol.String)
                {
                    Report("COPE-ARTIFACT-0008", $"Imported source parameter '{parameter.Name}' must have exact string-compatible type in M0.", anchor);
                }
            }

            TypeSymbol result = testArtifact ? ArtifactTypeSymbol.TestFile : ArtifactTypeSymbol.SourceFileArtifact;
            return new BoundTypedSourceArtifact(anchor, artifactKind, languageName, path, parameters, body, result);
        }

        private BoundTemplateValue BindTemplateInstantiation(TemplateInstantiationExpressionSyntax syntax)
        {
            if (!_scope.TryLookup(syntax.TemplateIdentifier.Text, out Symbol? resolved) || resolved is not TemplateSymbol template)
            {
                Report("COPE-TEMPLATE-0001", $"Unknown template '{syntax.TemplateIdentifier.Text}'.", syntax.TemplateIdentifier);
                return new BoundTemplateLiteral(syntax.InstantiateKeyword, null, PrimitiveTypeSymbol.Error);
            }

            TypeSymbol[] explicitTypes = syntax.TypeArguments
                .Select(type => BindType(type, syntax.LessToken, "COPE-TEMPLATE-0002", "template type argument"))
                .ToArray();
            if (explicitTypes.Length > template.TypeParameters.Count)
            {
                Report("COPE-TEMPLATE-0002", $"Template '{template.Name}' expects at most {template.TypeParameters.Count} type argument(s), but received {explicitTypes.Length}.", syntax.LessToken);
            }
            var typeArguments = new List<TypeSymbol>();
            for (int index = 0; index < template.TypeParameters.Count; index++)
            {
                TypeSymbol? argument = index < explicitTypes.Length
                    ? explicitTypes[index]
                    : template.TypeParameterDefaults.ElementAtOrDefault(index);
                if (argument is null)
                {
                    Report("COPE-TEMPLATE-0002", $"Missing required template type parameter '{template.TypeParameters[index].Name}' for '{template.Name}'.", syntax.LessToken);
                    argument = PrimitiveTypeSymbol.Error;
                }
                else if (argument != PrimitiveTypeSymbol.Error)
                {
                    _ = Satisfies(
                        template.TypeParameters[index].Requirements,
                        argument,
                        syntax.LessToken,
                        template.Name);
                }
                typeArguments.Add(argument);
            }

            var supplied = new Dictionary<string, BoundTemplateValue>(StringComparer.Ordinal);
            foreach (TemplateInstantiationArgumentSyntax argument in syntax.StaticArguments)
            {
                if (!supplied.TryAdd(argument.Identifier.Text, BindTemplateValue(argument.Value, template.Parameters.FirstOrDefault(parameter => parameter.Name == argument.Identifier.Text)?.Type)))
                {
                    Report("COPE-TEMPLATE-0002", $"Duplicate static argument '{argument.Identifier.Text}'.", argument.Identifier);
                }
            }
            foreach (string unknown in supplied.Keys.Except(template.Parameters.Select(parameter => parameter.Name), StringComparer.Ordinal))
            {
                TemplateInstantiationArgumentSyntax argument = syntax.StaticArguments.First(item => item.Identifier.Text == unknown);
                Report("COPE-TEMPLATE-0002", $"Template '{template.Name}' has no static parameter named '{unknown}'.", argument.Identifier);
            }

            BoundTemplateDeclaration? declaration = template.Declaration;
            var values = new List<BoundTemplateValue>();
            for (int index = 0; index < template.Parameters.Count; index++)
            {
                ParameterSymbol parameter = template.Parameters[index];
                BoundTemplateValue? value = supplied.GetValueOrDefault(parameter.Name);
                if (value is null && declaration?.ParameterDefaults.ElementAtOrDefault(index) is { } defaultValue)
                {
                    value = new BoundTemplateDefaultArgument(defaultValue);
                }
                if (value is null)
                {
                    Report("COPE-TEMPLATE-0002", $"Missing required static parameter '{parameter.Name}' for template '{template.Name}'.", syntax.LessToken);
                    value = new BoundTemplateLiteral(syntax.LessToken, null, PrimitiveTypeSymbol.Error);
                }
                else if (!IsAssignable(parameter.Type, value.Type))
                {
                    ReportStaticArgumentMismatch(parameter, value, syntax.LessToken);
                }
                values.Add(value);
            }
            return new BoundTemplateInvocation(syntax.InstantiateKeyword, template, typeArguments, values);
        }

        private BoundTemplateValue BindFieldsOf(
            SyntaxToken anchor,
            IReadOnlyList<TypeSyntax> typeArguments,
            IReadOnlyList<BoundTemplateValue> values)
        {
            if (values.Count != 0 || typeArguments.Count != 1)
            {
                Report("COPE-REFLECT-0003", "reflect fieldsOf<T>() requires exactly one type argument and no value arguments.", anchor);
                return new BoundTemplateArray(anchor, []);
            }
            TypeSymbol target = BindType(typeArguments[0], anchor, "COPE-REFLECT-0003", "metadata target");
            if (target is TypeParameterTypeSymbol parameter)
            {
                return new BoundTemplateTypeMetadataArray(
                    anchor,
                    parameter.Ordinal,
                    BoundTemplateTypeMetadataKind.Fields,
                    new ArrayTypeSymbol(CreateFieldMetadataType()));
            }
            var fields = EnumerateStructuralFields(target).ToArray();
            if (fields.Length == 0 && target is not StructuralObjectTypeSymbol and not RecordTypeSymbol)
            {
                Report("COPE-REFLECT-0005", $"reflect fieldsOf<T>() requires a structural type or record, not '{target.Name}'.", anchor);
            }
            return new BoundTemplateArray(anchor, fields.Select(field => CreateFieldMetadata(anchor, field)).ToArray());
        }

        private BoundTemplateValue BindNameOf(
            SyntaxToken anchor,
            IReadOnlyList<TypeSyntax> typeArguments,
            IReadOnlyList<BoundTemplateValue> values)
        {
            if (values.Count != 0 || typeArguments.Count != 1)
            {
                Report("COPE-REFLECT-0003", "reflect nameOf<T>() requires exactly one type argument and no value arguments.", anchor);
                return new BoundTemplateLiteral(anchor, null, PrimitiveTypeSymbol.Error);
            }
            TypeSymbol target = BindType(typeArguments[0], anchor, "COPE-REFLECT-0003", "metadata target");
            if (target is TypeParameterTypeSymbol parameter)
            {
                return new BoundTemplateTypeName(anchor, parameter.Ordinal);
            }
            return new BoundTemplateLiteral(anchor, target.Name, PrimitiveTypeSymbol.String);
        }

        private BoundTemplateValue BindEnumCasesOf(
            SyntaxToken anchor,
            IReadOnlyList<TypeSyntax> typeArguments,
            IReadOnlyList<BoundTemplateValue> values)
        {
            if (values.Count != 0 || typeArguments.Count != 1)
            {
                Report("COPE-REFLECT-0003", "reflect enumCasesOf<T>() requires exactly one type argument and no value arguments.", anchor);
                return new BoundTemplateArray(anchor, []);
            }

            TypeSymbol target = BindType(typeArguments[0], anchor, "COPE-REFLECT-0003", "enum metadata target");
            if (target is TypeParameterTypeSymbol parameter)
            {
                return new BoundTemplateTypeMetadataArray(
                    anchor,
                    parameter.Ordinal,
                    BoundTemplateTypeMetadataKind.EnumCases,
                    new ArrayTypeSymbol(CreateEnumCaseMetadataType()));
            }
            if (target is not EnumTypeSymbol enumType)
            {
                Report("COPE-REFLECT-0006", $"reflect enumCasesOf<T>() requires a payload enum, not '{target.Name}'.", anchor);
                return new BoundTemplateArray(anchor, []);
            }

            return new BoundTemplateArray(
                anchor,
                enumType.Cases.Select(@case => CreateEnumCaseMetadata(anchor, @case)).ToArray());
        }

        private static IEnumerable<StructuralFieldSymbol> EnumerateStructuralFields(TypeSymbol type)
        {
            return type switch
            {
                StructuralObjectTypeSymbol structural => structural.Fields.OrderBy(field => field.Ordinal),
                RecordTypeSymbol record => record.Fields
                    .OrderBy(field => field.Id.Ordinal)
                    .Select(field => new StructuralFieldSymbol(field.Name, field.Type, field.Id.Ordinal, field.IsOptional, true)),
                _ => [],
            };
        }

        private static BoundTemplateStructuralObject CreateFieldMetadata(SyntaxToken anchor, StructuralFieldSymbol field)
        {
            BoundTemplateStructuralField[] fields =
            [
                new("name", new BoundTemplateLiteral(anchor, field.Name, PrimitiveTypeSymbol.String)),
                new("typeName", new BoundTemplateLiteral(anchor, field.Type.Name, PrimitiveTypeSymbol.String)),
                new("optional", new BoundTemplateLiteral(anchor, field.IsOptional, PrimitiveTypeSymbol.Boolean)),
                new("readonly", new BoundTemplateLiteral(anchor, field.IsReadOnly, PrimitiveTypeSymbol.Boolean)),
            ];
            return new BoundTemplateStructuralObject(
                anchor,
                CreateFieldMetadataType(),
                fields);
        }

        private static StructuralObjectTypeSymbol CreateFieldMetadataType()
            => new(
            [
                new StructuralFieldSymbol("name", PrimitiveTypeSymbol.String, 0, false, true),
                new StructuralFieldSymbol("typeName", PrimitiveTypeSymbol.String, 1, false, true),
                new StructuralFieldSymbol("optional", PrimitiveTypeSymbol.Boolean, 2, false, true),
                new StructuralFieldSymbol("readonly", PrimitiveTypeSymbol.Boolean, 3, false, true),
            ]);

        private static BoundTemplateStructuralObject CreateEnumCaseMetadata(SyntaxToken anchor, EnumCaseSymbol @case)
        {
            var payloadTypes = new BoundTemplateArray(
                anchor,
                @case.PayloadFields
                    .Select(field => (BoundTemplateValue)new BoundTemplateLiteral(anchor, field.Type.Name, PrimitiveTypeSymbol.String))
                    .ToArray(),
                PrimitiveTypeSymbol.String);
            BoundTemplateStructuralField[] fields =
            [
                new("name", new BoundTemplateLiteral(anchor, @case.Name, PrimitiveTypeSymbol.String)),
                new("payloadCount", new BoundTemplateLiteral(anchor, @case.PayloadFields.Count, PrimitiveTypeSymbol.Int)),
                new("payloadTypes", payloadTypes),
            ];
            return new BoundTemplateStructuralObject(
                anchor,
                CreateEnumCaseMetadataType(),
                fields);
        }

        private static StructuralObjectTypeSymbol CreateEnumCaseMetadataType()
            => new(
            [
                new StructuralFieldSymbol("name", PrimitiveTypeSymbol.String, 0, false, true),
                new StructuralFieldSymbol("payloadCount", PrimitiveTypeSymbol.Int, 1, false, true),
                new StructuralFieldSymbol("payloadTypes", new ArrayTypeSymbol(PrimitiveTypeSymbol.String), 2, false, true),
            ]);

        private BoundTemplateValue BindCallsOf(
            SyntaxToken anchor,
            IReadOnlyList<TypeSyntax> typeArguments,
            IReadOnlyList<BoundTemplateValue> arguments)
        {
            if (typeArguments.Count != 1 || arguments.Count != 0)
            {
                Report("COPE-REFLECT-0003", "reflect callsOf<F>() requires exactly one callable argument and no value arguments.", anchor);
                return new BoundTemplateArray(anchor, [], CreateCallMetadataType());
            }
            if (typeArguments[0] is not IdentifierTypeSyntax identifier)
            {
                Report("COPE-REFLECT-0007", "reflect callsOf<F>() requires a directly named callable in VIZ-M1.", anchor);
                return new BoundTemplateArray(anchor, [], CreateCallMetadataType());
            }
            if (!_scope.TryLookup(identifier.Identifier.Text, out Symbol? symbol))
            {
                Report("COPE-REFLECT-0007", $"Callable '{identifier.Identifier.Text}' cannot be resolved for reflect callsOf<F>().", identifier.Identifier);
                return new BoundTemplateArray(anchor, [], CreateCallMetadataType());
            }
            if (symbol is not FunctionSymbol function)
            {
                Report("COPE-REFLECT-0007", $"Reflection target '{identifier.Identifier.Text}' is not callable.", identifier.Identifier);
                return new BoundTemplateArray(anchor, [], CreateCallMetadataType());
            }
            if (string.IsNullOrWhiteSpace(function.StableIdentity))
            {
                Report("COPE-REFLECT-0010", $"Callable '{function.Name}' has no valid stable semantic identity.", identifier.Identifier);
            }
            return new BoundTemplateCallMetadataArray(
                anchor,
                function,
                new ArrayTypeSymbol(CreateCallMetadataType()));
        }

        private static StructuralObjectTypeSymbol CreateCallableMetadataType()
            => new(
            [
                new StructuralFieldSymbol("id", PrimitiveTypeSymbol.String, 0, false, true),
                new StructuralFieldSymbol("name", PrimitiveTypeSymbol.String, 1, false, true),
                new StructuralFieldSymbol("displayName", PrimitiveTypeSymbol.String, 2, false, true),
                new StructuralFieldSymbol("module", PrimitiveTypeSymbol.String, 3, true, true),
                new StructuralFieldSymbol("containingType", PrimitiveTypeSymbol.String, 4, true, true),
                new StructuralFieldSymbol("parameterTypes", new ArrayTypeSymbol(PrimitiveTypeSymbol.String), 5, false, true),
                new StructuralFieldSymbol("genericArity", PrimitiveTypeSymbol.Int, 6, false, true),
            ]);

        private static StructuralObjectTypeSymbol CreateSourceCorrelationType()
            => new(
            [
                new StructuralFieldSymbol("path", PrimitiveTypeSymbol.String, 0, true, true),
                new StructuralFieldSymbol("startLine", PrimitiveTypeSymbol.Int, 1, false, true),
                new StructuralFieldSymbol("startColumn", PrimitiveTypeSymbol.Int, 2, false, true),
                new StructuralFieldSymbol("endLine", PrimitiveTypeSymbol.Int, 3, false, true),
                new StructuralFieldSymbol("endColumn", PrimitiveTypeSymbol.Int, 4, false, true),
            ]);

        private static StructuralObjectTypeSymbol CreateCallMetadataType()
            => new(
            [
                new StructuralFieldSymbol("caller", CreateCallableMetadataType(), 0, false, true),
                new StructuralFieldSymbol("callee", CreateCallableMetadataType(), 1, true, true),
                new StructuralFieldSymbol("kind", PrimitiveTypeSymbol.String, 2, false, true),
                new StructuralFieldSymbol("source", CreateSourceCorrelationType(), 3, false, true),
                new StructuralFieldSymbol("unresolvedDisplayName", PrimitiveTypeSymbol.String, 4, true, true),
            ]);

        private bool TryBindArtifactIntrinsic(SyntaxToken name, IReadOnlyList<BoundTemplateValue> arguments, out BoundTemplateValue? result)
        {
            BoundArtifactIntrinsic? intrinsic = name.Text switch
            {
                "project" => BoundArtifactIntrinsic.Project,
                "directory" => BoundArtifactIntrinsic.Directory,
                "textFile" => BoundArtifactIntrinsic.TextFile,
                "sourceFile" => BoundArtifactIntrinsic.SourceFile,
                "testFile" => BoundArtifactIntrinsic.TestFile,
                "csProjectFile" => BoundArtifactIntrinsic.CsProjectFile,
                "slnxFile" => BoundArtifactIntrinsic.SlnxFile,
                "npmPackageManifest" => BoundArtifactIntrinsic.NpmPackageManifest,
                "npmDependency" => BoundArtifactIntrinsic.NpmDependency,
                "jsonFile" => BoundArtifactIntrinsic.JsonFile,
                "typeScriptWorkspace" => BoundArtifactIntrinsic.TypeScriptWorkspace,
                "sourceSet" => BoundArtifactIntrinsic.CopelandSourceSet,
                "projectTypeSet" => BoundArtifactIntrinsic.CopelandProjectTypeSet,
                "workspaceFile" => BoundArtifactIntrinsic.WorkspaceFile,
                "dotNetProject" => BoundArtifactIntrinsic.DotNetProject,
                "dotNetSolution" => BoundArtifactIntrinsic.DotNetSolution,
                "diagram" => BoundArtifactIntrinsic.Diagram,
                "diagramNode" => BoundArtifactIntrinsic.DiagramNode,
                "diagramEdge" => BoundArtifactIntrinsic.DiagramEdge,
                "recordDiagram" => BoundArtifactIntrinsic.RecordDiagram,
                "enumDiagram" => BoundArtifactIntrinsic.EnumDiagram,
                "callGraphDiagram" => BoundArtifactIntrinsic.CallGraphDiagram,
                _ => null,
            };
            if (intrinsic is null)
            {
                result = null;
                return false;
            }
            TypeSymbol type = intrinsic.Value switch
            {
                BoundArtifactIntrinsic.Project => ArtifactTypeSymbol.ProjectTree,
                BoundArtifactIntrinsic.Directory => ArtifactTypeSymbol.DirectoryArtifact,
                BoundArtifactIntrinsic.TextFile => ArtifactTypeSymbol.TextFileArtifact,
                BoundArtifactIntrinsic.SourceFile => ArtifactTypeSymbol.SourceFileArtifact,
                BoundArtifactIntrinsic.TestFile => ArtifactTypeSymbol.TestFile,
                BoundArtifactIntrinsic.CsProjectFile or BoundArtifactIntrinsic.SlnxFile or BoundArtifactIntrinsic.JsonFile or BoundArtifactIntrinsic.WorkspaceFile => ArtifactTypeSymbol.ProjectFile,
                BoundArtifactIntrinsic.NpmPackageManifest => ArtifactTypeSymbol.NpmPackageManifest,
                BoundArtifactIntrinsic.NpmDependency => ArtifactTypeSymbol.NpmDependency,
                BoundArtifactIntrinsic.TypeScriptWorkspace => ArtifactTypeSymbol.TypeScriptWorkspace,
                BoundArtifactIntrinsic.CopelandSourceSet => ArtifactTypeSymbol.CopelandSourceSet,
                BoundArtifactIntrinsic.CopelandProjectTypeSet => ArtifactTypeSymbol.CopelandProjectTypeSet,
                BoundArtifactIntrinsic.DotNetProject => ArtifactTypeSymbol.DotNetProject,
                BoundArtifactIntrinsic.DotNetSolution => ArtifactTypeSymbol.DotNetSolution,
                BoundArtifactIntrinsic.Diagram or BoundArtifactIntrinsic.RecordDiagram or BoundArtifactIntrinsic.EnumDiagram or BoundArtifactIntrinsic.CallGraphDiagram => ArtifactTypeSymbol.Diagram,
                BoundArtifactIntrinsic.DiagramNode => ArtifactTypeSymbol.DiagramNode,
                BoundArtifactIntrinsic.DiagramEdge => ArtifactTypeSymbol.DiagramEdge,
                _ => PrimitiveTypeSymbol.Error,
            };
            bool valid = intrinsic.Value switch
            {
                BoundArtifactIntrinsic.Project => arguments.Count == 1 && arguments[0].Type is ArrayTypeSymbol,
                BoundArtifactIntrinsic.Directory => arguments.Count == 2 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1] is BoundTemplateArray,
                BoundArtifactIntrinsic.TextFile or BoundArtifactIntrinsic.SourceFile or BoundArtifactIntrinsic.TestFile => arguments.Count == 2 && arguments.All(argument => argument.Type == PrimitiveTypeSymbol.String),
                BoundArtifactIntrinsic.CsProjectFile => arguments.Count == 2 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1].Type == ArtifactTypeSymbol.XmlElement,
                BoundArtifactIntrinsic.SlnxFile => arguments.Count == 2 && arguments.All(argument => argument.Type == PrimitiveTypeSymbol.String),
                BoundArtifactIntrinsic.NpmDependency => arguments.Count == 2 && arguments.All(argument => argument.Type == PrimitiveTypeSymbol.String),
                BoundArtifactIntrinsic.NpmPackageManifest => arguments.Count == 3 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1].Type == PrimitiveTypeSymbol.String && arguments[2] is BoundTemplateArray,
                BoundArtifactIntrinsic.JsonFile => arguments.Count == 2 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1].Type == ArtifactTypeSymbol.NpmPackageManifest,
                BoundArtifactIntrinsic.CopelandSourceSet or BoundArtifactIntrinsic.CopelandProjectTypeSet => arguments.Count == 1 && arguments[0] is BoundTemplateArray,
                BoundArtifactIntrinsic.TypeScriptWorkspace => arguments.Count == 3 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1].Type == ArtifactTypeSymbol.CopelandSourceSet && arguments[2].Type == ArtifactTypeSymbol.CopelandProjectTypeSet,
                BoundArtifactIntrinsic.WorkspaceFile => arguments.Count == 2 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1].Type == ArtifactTypeSymbol.TypeScriptWorkspace,
                BoundArtifactIntrinsic.DotNetProject => arguments.Count == 2 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1] is BoundTemplateArray,
                BoundArtifactIntrinsic.DotNetSolution => arguments.Count == 3 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1].Type == ArtifactTypeSymbol.DotNetProject && arguments[2] is BoundTemplateArray,
                BoundArtifactIntrinsic.Diagram => arguments.Count == 3 && arguments[0].Type is ArrayTypeSymbol { ElementType: var nodeType } && nodeType == ArtifactTypeSymbol.DiagramNode && arguments[1].Type is ArrayTypeSymbol { ElementType: var edgeType } && edgeType == ArtifactTypeSymbol.DiagramEdge && arguments[2].Type == PrimitiveTypeSymbol.String,
                BoundArtifactIntrinsic.DiagramNode => arguments.Count == 2 && arguments.All(argument => argument.Type == PrimitiveTypeSymbol.String),
                BoundArtifactIntrinsic.DiagramEdge => arguments.Count == 3 && arguments.All(argument => argument.Type == PrimitiveTypeSymbol.String),
                BoundArtifactIntrinsic.RecordDiagram => arguments.Count == 3 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1].Type is ArrayTypeSymbol && arguments[2].Type == PrimitiveTypeSymbol.String,
                BoundArtifactIntrinsic.EnumDiagram => arguments.Count == 3 && arguments[0].Type == PrimitiveTypeSymbol.String && arguments[1].Type is ArrayTypeSymbol && arguments[2].Type == PrimitiveTypeSymbol.String,
                BoundArtifactIntrinsic.CallGraphDiagram => arguments.Count == 1 && arguments[0].Type is ArrayTypeSymbol,
                _ => false,
            };
            if (!valid)
            {
                Report("COPE-TEMPLATE-0005", $"Artifact intrinsic '{name.Text}' has invalid static arguments.", name);
            }
            result = new BoundArtifactConstructor(name, intrinsic.Value, arguments, type);
            return true;
        }

        private BoundTemplateXmlElement BindTemplateXmlElement(TsXmlElementExpressionSyntax syntax)
        {
            var attributes = new List<BoundTemplateXmlAttribute>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (TsXmlAttributeSyntax attribute in syntax.Attributes)
            {
                if (!names.Add(attribute.NameToken.Text))
                {
                    Report("COPE-PROJECT-XML-0002", $"XML attribute '{attribute.NameToken.Text}' is specified more than once on '<{syntax.NameToken.Text}>'.", attribute.NameToken);
                    continue;
                }
                BoundTemplateValue value = attribute.ExpressionValue is not null
                    ? BindTemplateValue(attribute.ExpressionValue)
                    : new BoundTemplateLiteral(attribute.StringValueToken ?? attribute.NameToken, attribute.StringValueToken?.Value ?? string.Empty, PrimitiveTypeSymbol.String);
                if (value.Type != PrimitiveTypeSymbol.String)
                {
                    Report("COPE-PROJECT-XML-0003", $"Project XML attribute '{attribute.NameToken.Text}' requires a string value.", attribute.NameToken);
                }
                attributes.Add(new BoundTemplateXmlAttribute(attribute.NameToken.Text, value));
            }

            var children = new List<BoundTemplateXmlChild>();
            foreach (TsXmlChildSyntax child in syntax.Children)
            {
                switch (child)
                {
                    case TsXmlTextSyntax text when !string.IsNullOrWhiteSpace(text.TextToken.Text):
                        children.Add(new BoundTemplateXmlText(text.TextToken.Text.Trim()));
                        break;
                    case TsXmlExpressionChildSyntax expression:
                        BoundTemplateValue value = BindTemplateValue(expression.Expression);
                        if (value.Type != PrimitiveTypeSymbol.String)
                        {
                            Report("COPE-PROJECT-XML-0003", "Project XML children require string static values or nested typed elements.", expression.OpenBraceToken);
                        }
                        children.Add(new BoundTemplateXmlValue(value));
                        break;
                    case TsXmlElementChildSyntax { Element: TsXmlElementExpressionSyntax nested }:
                        children.Add(new BoundTemplateXmlNested(BindTemplateXmlElement(nested)));
                        break;
                    case TsXmlElementChildSyntax:
                        Report("COPE-PROJECT-XML-0001", "Project XML fragments are not supported.", syntax.NameToken);
                        break;
                }
            }

            ValidateProjectXmlShape(syntax, attributes, children);
            return new BoundTemplateXmlElement(syntax.LessToken, syntax.NameToken.Text, attributes, children);
        }

        private void ValidateProjectXmlShape(
            TsXmlElementExpressionSyntax syntax,
            IReadOnlyList<BoundTemplateXmlAttribute> attributes,
            IReadOnlyList<BoundTemplateXmlChild> children)
        {
            string name = syntax.NameToken.Text;
            string[] allowedAttributes = name switch
            {
                "Project" => ["Sdk"],
                "PackageReference" => ["Include", "Version", "PrivateAssets"],
                "CopelandNpmContract" => ["Include"],
                _ => [],
            };
            string[] allowedChildren = name switch
            {
                "Project" => ["PropertyGroup", "ItemGroup"],
                "PropertyGroup" => ["OutputType", "TargetFramework", "RootNamespace", "ImplicitUsings", "Nullable", "ManagePackageVersionsCentrally", "CopelandRequiredVersion"],
                "ItemGroup" => ["PackageReference", "CopelandNpmContract"],
                _ => [],
            };
            string[] leafElements = ["OutputType", "TargetFramework", "RootNamespace", "ImplicitUsings", "Nullable", "ManagePackageVersionsCentrally", "CopelandRequiredVersion", "PackageReference", "CopelandNpmContract"];
            if (name is not ("Project" or "PropertyGroup" or "ItemGroup" or "OutputType" or "TargetFramework" or "RootNamespace" or "ImplicitUsings" or "Nullable" or "ManagePackageVersionsCentrally" or "CopelandRequiredVersion" or "PackageReference" or "CopelandNpmContract"))
            {
                Report("COPE-PROJECT-XML-0001", $"Element '<{name}>' is not valid in the bounded .csproj model.", syntax.NameToken);
            }
            foreach (BoundTemplateXmlAttribute attribute in attributes.Where(attribute => !allowedAttributes.Contains(attribute.Name, StringComparer.Ordinal)))
            {
                Report("COPE-PROJECT-XML-0002", $"Attribute '{attribute.Name}' is not valid on '<{name}>'.", syntax.NameToken);
            }
            foreach (BoundTemplateXmlNested nested in children.OfType<BoundTemplateXmlNested>().Where(child => !allowedChildren.Contains(child.Element.Name, StringComparer.Ordinal)))
            {
                Report("COPE-PROJECT-XML-0001", $"Element '<{nested.Element.Name}>' is not valid inside '<{name}>'.", syntax.NameToken);
            }
            if (leafElements.Contains(name, StringComparer.Ordinal) && children.OfType<BoundTemplateXmlNested>().Any())
            {
                Report("COPE-PROJECT-XML-0001", $"Element '<{name}>' cannot contain nested elements.", syntax.NameToken);
            }
            if (name == "Project" && attributes.All(attribute => attribute.Name != "Sdk"))
            {
                Report("COPE-PROJECT-XML-0002", "'<Project>' requires the typed 'Sdk' attribute.", syntax.NameToken);
            }
            if (name == "PackageReference"
                && (attributes.All(attribute => attribute.Name != "Include")
                    || attributes.All(attribute => attribute.Name != "Version")))
            {
                Report("COPE-PROJECT-XML-0002", "'<PackageReference>' requires 'Include' and 'Version'.", syntax.NameToken);
            }
        }

        private static SyntaxToken FirstToken(SyntaxNode node)
            => node.GetChildren().OfType<SyntaxToken>().FirstOrDefault()
                ?? new SyntaxToken(SyntaxKind.BadToken, 0, string.Empty, null);

        private static BoundTemplateLiteral BindTemplateLiteral(SyntaxToken token)
        {
            TypeSymbol type = token.Kind switch
            {
                SyntaxKind.StringToken => PrimitiveTypeSymbol.String,
                SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword => PrimitiveTypeSymbol.Boolean,
                SyntaxKind.NumberToken when token.Value is int => PrimitiveTypeSymbol.Int,
                SyntaxKind.NumberToken => PrimitiveTypeSymbol.Number,
                _ => PrimitiveTypeSymbol.Error,
            };
            object? value = token.Kind switch
            {
                SyntaxKind.TrueKeyword => true,
                SyntaxKind.FalseKeyword => false,
                _ => token.Value,
            };
            return new BoundTemplateLiteral(token, value, type);
        }

        private void PredeclareNominalUnions(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<NominalUnionDeclarationSyntax>())
            {
                if (_rejectedTypeDeclarations.Contains(declaration)
                    || string.IsNullOrEmpty(declaration.Identifier.Text))
                {
                    continue;
                }

                string? identity = _schemaIdentity is null ? null : $"{_schemaIdentity}#{declaration.Identifier.Text}";
                var unionType = new EnumTypeSymbol(declaration.Identifier.Text, identity);
                if (!_global.TryDeclare(new VariableSymbol(unionType.Name, unionType, true))
                    || _enumTypes.ContainsKey(unionType.Name))
                {
                    Report(
                        "COPE-UNION-0005",
                        $"Type name '{unionType.Name}' is already declared in this compilation unit.",
                        declaration.Identifier);
                    continue;
                }

                _enumTypes.Add(unionType.Name, unionType);
                _unionDeclarations.Add(unionType.Name, declaration);
            }
        }

        private void BindNominalUnionBodies(CompilationUnitSyntax root)
        {
            foreach (var declaration in root.Members.OfType<NominalUnionDeclarationSyntax>())
            {
                if (!_unionDeclarations.TryGetValue(declaration.Identifier.Text, out var authored)
                    || !ReferenceEquals(authored, declaration)
                    || !_enumTypes.TryGetValue(declaration.Identifier.Text, out var unionType))
                {
                    continue;
                }

                bool isValid = true;
                if (declaration.Alternatives.Count < 2)
                {
                    Report("COPE-UNION-0002", "A nominal union declaration requires at least two alternatives.", declaration.Identifier);
                    isValid = false;
                }
                if (declaration.Alternatives.Count > 8)
                {
                    Report("COPE-UNION-0003", "A nominal union declaration supports at most 8 alternatives.", declaration.Alternatives[8]);
                    isValid = false;
                }

                var names = new HashSet<string>(StringComparer.Ordinal);
                var cases = new List<EnumCaseSymbol>();
                foreach (var alternative in declaration.Alternatives)
                {
                    if (!names.Add(alternative.Text))
                    {
                        Report("COPE-UNION-0004", $"Duplicate union alternative '{alternative.Text}'.", alternative);
                        isValid = false;
                        continue;
                    }

                    if (_recordTypes.TryGetValue(alternative.Text, out var recordType)
                        && recordType is not ClassTypeSymbol)
                    {
                        cases.Add(new EnumCaseSymbol(
                            alternative.Text,
                            unionType,
                            [new EnumPayloadFieldSymbol("value", recordType)]));
                        continue;
                    }

                    isValid = false;
                    if (_aliases.TryGetValue(alternative.Text, out var alias)
                        && alias.CanonicalType is RecordTypeSymbol canonicalRecord)
                    {
                        Report(
                            "COPE-UNION-0006",
                            $"Union alternatives must name nominal record declarations directly. '{alternative.Text}' is an alias of '{canonicalRecord.Name}'; use '{canonicalRecord.Name}'.",
                            alternative);
                    }
                    else if (_enumTypes.ContainsKey(alternative.Text))
                    {
                        Report("COPE-UNION-0007", $"Union alternative '{alternative.Text}' must name a nominal record declaration directly; enums and nominal unions are not allowed.", alternative);
                    }
                    else if (_classTypes.ContainsKey(alternative.Text))
                    {
                        Report("COPE-UNION-0007", $"Class '{alternative.Text}' is not an approved nominal-union alternative.", alternative);
                    }
                    else if (_interfaces.ContainsKey(alternative.Text)
                        || _tableTypes.ContainsKey(alternative.Text))
                    {
                        Report("COPE-UNION-0007", $"Union alternative '{alternative.Text}' must name a nominal record declaration directly.", alternative);
                    }
                    else
                    {
                        Report("COPE-UNION-0008", $"Unknown or unsupported union alternative '{alternative.Text}'. Union alternatives must name nominal record declarations directly.", alternative);
                    }
                }

                if (!isValid)
                {
                    continue;
                }

                unionType.UnionProvenance = new NominalUnionProvenance(
                    unionType.Name,
                    declaration.Alternatives.Select(alternative => alternative.Text).ToArray());
                foreach (var @case in cases)
                {
                    unionType.AddCase(@case);
                }
            }
        }

        private BoundFunctionDeclaration BindFunction(FunctionDeclarationSyntax s)
        {
            _global.TryLookup(s.Identifier.Text, out var sym);
            var fn = sym as FunctionSymbol ?? new FunctionSymbol(s.Identifier.Text, [], PrimitiveTypeSymbol.Error, stableIdentity: CreateFunctionStableIdentity(s.Identifier.Text));
            var prevFn = _currentFunction; _currentFunction = fn;
            VariableSymbol? previousComponentState = _activeComponentState;
            HashSet<string>? previousComponentEventNames = _activeComponentEventNames;
            Dictionary<string, VariableSymbol>? previousEndpoints = _activeComponentEndpoints;
            FunctionSymbol? previousEndpointOwner = _componentEndpointOwner;
            _activeComponentState = null;
            _activeComponentEventNames = new HashSet<string>(StringComparer.Ordinal);
            _activeComponentEndpoints = new Dictionary<string, VariableSymbol>(StringComparer.Ordinal);
            _componentEndpointOwner = fn;
            var previousTypeParameters = _activeTypeParameters;
            _activeTypeParameters = CreateTypeParameterScope(fn.TypeParameters);
            var prev = _scope; _scope = new Scope(_global);
            foreach (var p in fn.Parameters)
            {
                if (!_scope.TryDeclare(p)) Report("COPE-BIND-0005", $"Duplicate parameter '{p.Name}'.", s.Identifier);
            }
            var body = (BoundBlockStatement)BindStatement(s.Body);
            _scope = prev; _currentFunction = prevFn; _activeTypeParameters = previousTypeParameters; _activeComponentState = previousComponentState; _activeComponentEventNames = previousComponentEventNames;
            _activeComponentEndpoints = previousEndpoints;
            _componentEndpointOwner = previousEndpointOwner;
            return new BoundFunctionDeclaration(fn, body);
        }

        private void BindFlows(CompilationUnitSyntax root)
        {
            foreach (FlowDeclarationSyntax declaration in root.Members.OfType<FlowDeclarationSyntax>())
            {
                BindFlow(declaration);
            }

            foreach (ExportDefaultDeclarationSyntax export in root.Members.OfType<ExportDefaultDeclarationSyntax>())
            {
                TsXmlElementExpressionSyntax? element = UnwrapTsXmlElement(export.Expression);
                if (element?.NameToken.Text != "Flow")
                {
                    continue;
                }

                if (!_projectTypes.HasFlag(CopelandProjectTypeSet.FlowAuthoring))
                {
                    Report(
                        "COPE-FLOW-TSX-0001",
                        "The TSX Flow semantic form requires the FlowAuthoring project type.",
                        element.NameToken);
                    continue;
                }

                FlowDeclarationSyntax? declaration = LowerTsxFlow(root, element);
                if (declaration is not null)
                {
                    BindFlow(declaration);
                }
            }
        }

        private FlowDeclarationSyntax? LowerTsxFlow(
            CompilationUnitSyntax root,
            TsXmlElementExpressionSyntax flowElement)
        {
            ValidateTsxAttributes(flowElement, ["name", "events", "result", "failure", "board"]);
            string? flowName = RequireStaticStringAttribute(flowElement, "name");
            string? eventEnumName = RequireStaticNameAttribute(flowElement, "events");
            if (flowName is null || eventEnumName is null)
            {
                return null;
            }

            EnumDeclarationSyntax? eventEnum = root.Members
                .OfType<EnumDeclarationSyntax>()
                .FirstOrDefault(candidate => candidate.Identifier.Text == eventEnumName);
            if (eventEnum is null)
            {
                TsXmlAttributeSyntax? eventsAttribute = FindTsxAttribute(flowElement, "events");
                Report(
                    "COPE-FLOW-TSX-0005",
                    $"Flow event source '{eventEnumName}' must name a payload enum in this module.",
                    eventsAttribute?.NameToken ?? flowElement.NameToken);
                return null;
            }

            TypeSyntax? resultType = ParseTsxTypeAttribute(flowElement, "result");
            TypeSyntax? failureType = ParseTsxTypeAttribute(flowElement, "failure");
            if (failureType is not null)
            {
                resultType ??= ParseTsxType("void", flowElement.NameToken);
                if (resultType is null)
                {
                    return null;
                }
                resultType = new ResultTypeSyntax(
                    resultType,
                    SyntheticToken(SyntaxKind.BangToken, "!", flowElement.NameToken),
                    failureType);
            }

            var events = eventEnum.Cases.Select(@case => new FlowEventSyntax(
                SyntheticToken(SyntaxKind.IdentifierToken, "event", @case.Identifier),
                @case.Identifier,
                @case.OpenParenToken ?? SyntheticToken(SyntaxKind.OpenParenToken, "(", @case.Identifier),
                @case.PayloadFields.Select(field => new ParameterSyntax(field.Identifier, field.ColonToken, field.Type)).ToArray(),
                @case.PayloadFields.Where(field => field.CommaToken is not null).Select(field => field.CommaToken!).ToArray(),
                @case.CloseParenToken ?? SyntheticToken(SyntaxKind.CloseParenToken, ")", @case.Identifier),
                SyntheticToken(SyntaxKind.SemicolonToken, ";", @case.Identifier))).ToArray();

            FlowBoardSyntax? board = LowerTsxBoardAttribute(flowElement);
            var states = new List<FlowStateSyntax>();
            foreach (TsXmlChildSyntax child in flowElement.Children)
            {
                if (IsWhitespaceTsxText(child))
                {
                    continue;
                }
                if (child is not TsXmlElementChildSyntax { Element: TsXmlElementExpressionSyntax element })
                {
                    ReportInvalidTsxChild(flowElement, child, "Flow children must be State semantic elements.");
                    continue;
                }

                if (element.NameToken.Text == "State")
                {
                    FlowStateSyntax? state = LowerTsxState(element);
                    if (state is not null)
                    {
                        states.Add(state);
                    }
                }
                else
                {
                    Report("COPE-FLOW-TSX-0006", $"Unsupported Flow child element '{element.NameToken.Text}'.", element.NameToken);
                }
            }

            TsXmlAttributeSyntax flowNameAttribute = FindTsxAttribute(flowElement, "name")!;
            SyntaxToken nameToken = SyntheticToken(
                SyntaxKind.IdentifierToken,
                flowName,
                flowNameAttribute.StringValueToken ?? flowNameAttribute.NameToken);
            return new FlowDeclarationSyntax(
                flowElement.NameToken,
                nameToken,
                resultType is null ? null : SyntheticToken(SyntaxKind.ArrowToken, "->", flowElement.NameToken),
                resultType,
                flowElement.OpenCloseToken,
                board,
                events,
                states,
                flowElement.CloseGreaterToken ?? flowElement.OpenCloseToken);
        }

        private FlowBoardSyntax? LowerTsxBoardAttribute(TsXmlElementExpressionSyntax flowElement)
        {
            TsXmlAttributeSyntax? boardAttribute = FindTsxAttribute(flowElement, "board");
            if (boardAttribute is null)
            {
                Report("COPE-FLOW-TSX-0002", "Element 'Flow' requires 'board'.", flowElement.NameToken);
                return null;
            }
            if (boardAttribute.ExpressionValue is not ObjectLiteralExpressionSyntax boardObject)
            {
                Report(
                    "COPE-FLOW-TSX-0004",
                    "Flow 'board' must be an ordinary object literal whose initializer values determine the fixed field types.",
                    boardAttribute.NameToken);
                return null;
            }

            var fields = new List<FlowBoardFieldSyntax>();
            foreach (ObjectPropertySyntax property in boardObject.Properties)
            {
                if (property.NameToken.Kind != SyntaxKind.IdentifierToken)
                {
                    Report(
                        "COPE-FLOW-TSX-0004",
                        "Flow board field names must be static TypeScript identifiers.",
                        property.NameToken);
                    continue;
                }
                fields.Add(new FlowBoardFieldSyntax(
                    property.NameToken,
                    property.ColonToken,
                    null,
                    SyntheticToken(SyntaxKind.EqualsToken, "=", property.ColonToken),
                    property.ValueExpression,
                    SyntheticToken(SyntaxKind.SemicolonToken, ";", property.NameToken)));
            }

            return new FlowBoardSyntax(
                boardAttribute.NameToken,
                boardObject.OpenBraceToken,
                fields,
                boardObject.CloseBraceToken);
        }

        private FlowStateSyntax? LowerTsxState(TsXmlElementExpressionSyntax stateElement)
        {
            ValidateTsxAttributes(stateElement, ["name", "initial"]);
            string? stateName = RequireStaticStringAttribute(stateElement, "name");
            if (stateName is null)
            {
                return null;
            }

            TsXmlAttributeSyntax? initialAttribute = FindTsxAttribute(stateElement, "initial");
            if (initialAttribute is not null && initialAttribute.EqualsToken is not null)
            {
                Report("COPE-FLOW-TSX-0004", "State 'initial' is a presence-only marker.", initialAttribute.NameToken);
            }

            var transitions = new List<FlowTransitionSyntax>();
            FlowTerminalSyntax? terminal = null;
            foreach (TsXmlChildSyntax child in stateElement.Children)
            {
                if (IsWhitespaceTsxText(child))
                {
                    continue;
                }
                if (child is TsXmlExpressionChildSyntax expressionChild)
                {
                    FlowTransitionSyntax? transition = LowerTsxTransitionArm(expressionChild.Expression);
                    if (transition is null)
                    {
                        Report(
                            "COPE-FLOW-TSX-0010",
                            "State expression children must be payload-enum transition arms such as {Start(amount) when amount > 0 => Staging { ... }}.",
                            expressionChild.OpenBraceToken);
                    }
                    else
                    {
                        transitions.Add(transition);
                    }
                    continue;
                }
                if (child is not TsXmlElementChildSyntax { Element: TsXmlElementExpressionSyntax element })
                {
                    ReportInvalidTsxChild(stateElement, child, "State children must be transition arms, Finish, or Fail semantic elements.");
                    continue;
                }

                if (element.NameToken.Text is "Finish" or "Fail")
                {
                    if (terminal is not null)
                    {
                        Report("COPE-FLOW-TSX-0009", "A State may declare only one terminal outcome.", element.NameToken);
                        continue;
                    }
                    terminal = LowerTsxTerminal(element);
                    continue;
                }

                Report("COPE-FLOW-TSX-0006", $"Unsupported State child element '{element.NameToken.Text}'.", element.NameToken);
            }

            TsXmlAttributeSyntax stateNameAttribute = FindTsxAttribute(stateElement, "name")!;
            SyntaxToken stateNameToken = SyntheticToken(
                SyntaxKind.IdentifierToken,
                stateName,
                stateNameAttribute.StringValueToken ?? stateNameAttribute.NameToken);
            return new FlowStateSyntax(
                stateElement.NameToken,
                stateNameToken,
                initialAttribute?.NameToken,
                stateElement.OpenCloseToken,
                transitions,
                terminal,
                stateElement.CloseGreaterToken ?? stateElement.OpenCloseToken);
        }

        private FlowTransitionSyntax? LowerTsxTransitionArm(ExpressionSyntax expression)
        {
            if (expression is TsXmlFlowTransitionArmExpressionSyntax arm)
            {
                return CreateTsxTransition(
                    arm.Pattern,
                    arm.WhenToken,
                    arm.Guard,
                    arm.ArrowToken,
                    arm.TargetIdentifier,
                    arm.Body);
            }

            if (expression is ArrowExpressionSyntax
                {
                    OpenParenToken: null,
                    Parameters.Count: 1,
                    ReturnType: null,
                    ExpressionBody: NameExpressionSyntax target,
                    BlockBody: null,
                } arrow)
            {
                ArrowParameterSyntax parameter = arrow.Parameters[0];
                if (parameter.ColonToken is not null || parameter.Type is not null)
                {
                    return null;
                }
                var pattern = new MatchPatternSyntax(parameter.Identifier, null, [], [], null);
                return CreateTsxTransition(
                    pattern,
                    null,
                    null,
                    arrow.ArrowToken,
                    target.IdentifierToken,
                    null);
            }

            return null;
        }

        private static FlowTransitionSyntax CreateTsxTransition(
            MatchPatternSyntax pattern,
            SyntaxToken? whenToken,
            ExpressionSyntax? guard,
            SyntaxToken arrowToken,
            SyntaxToken targetIdentifier,
            BlockStatementSyntax? body)
            => new(
                pattern.CaseIdentifier,
                pattern.CaseIdentifier,
                pattern.OpenParenToken ?? SyntheticToken(SyntaxKind.OpenParenToken, "(", pattern.CaseIdentifier),
                pattern.PayloadIdentifiers,
                pattern.CommaTokens,
                pattern.CloseParenToken ?? SyntheticToken(SyntaxKind.CloseParenToken, ")", pattern.CaseIdentifier),
                whenToken,
                guard,
                arrowToken,
                targetIdentifier,
                body,
                SyntheticToken(
                    SyntaxKind.SemicolonToken,
                    ";",
                    body?.CloseBraceToken ?? targetIdentifier));

        private FlowTerminalSyntax LowerTsxTerminal(TsXmlElementExpressionSyntax terminalElement)
        {
            string valueAttributeName = terminalElement.NameToken.Text == "Finish" ? "value" : "error";
            ValidateTsxAttributes(terminalElement, [valueAttributeName]);
            TsXmlAttributeSyntax? valueAttribute = FindTsxAttribute(terminalElement, valueAttributeName);
            if (valueAttribute is not null && valueAttribute.ExpressionValue is null && valueAttribute.StringValueToken is null)
            {
                Report("COPE-FLOW-TSX-0003", $"{terminalElement.NameToken.Text} '{valueAttributeName}' requires a value.", valueAttribute.NameToken);
            }
            if (terminalElement.SlashToken is null || terminalElement.Children.Any(child => !IsWhitespaceTsxText(child)))
            {
                Report("COPE-FLOW-TSX-0007", $"{terminalElement.NameToken.Text} must be self-closing.", terminalElement.NameToken);
            }

            ExpressionSyntax? expression = valueAttribute?.ExpressionValue;
            if (expression is null && valueAttribute?.StringValueToken is not null)
            {
                expression = new LiteralExpressionSyntax(valueAttribute.StringValueToken);
            }
            return new FlowTerminalSyntax(
                SyntheticToken(
                    SyntaxKind.IdentifierToken,
                    terminalElement.NameToken.Text == "Finish" ? "finish" : "fail",
                    terminalElement.NameToken),
                expression,
                SyntheticToken(SyntaxKind.SemicolonToken, ";", terminalElement.OpenCloseToken));
        }

        private TypeSyntax? ParseTsxTypeAttribute(
            TsXmlElementExpressionSyntax element,
            string attributeName,
            bool required = false)
        {
            TsXmlAttributeSyntax? attribute = FindTsxAttribute(element, attributeName);
            if (attribute is null)
            {
                if (required)
                {
                    Report("COPE-FLOW-TSX-0002", $"Element '{element.NameToken.Text}' requires '{attributeName}'.", element.NameToken);
                }
                return null;
            }
            if (attribute.StringValueToken?.Value is not string typeText)
            {
                Report("COPE-FLOW-TSX-0004", $"Attribute '{attributeName}' must be a static type string.", attribute.NameToken);
                return null;
            }
            return ParseTsxType(typeText, attribute.NameToken);
        }

        private TypeSyntax? ParseTsxType(string typeText, SyntaxToken anchor)
        {
            var parser = new Parser(typeText);
            TypeSyntax type = parser.ParseStandaloneType();
            if (parser.Diagnostics.Count > 0)
            {
                Report("COPE-FLOW-TSX-0011", $"'{typeText}' is not a valid Copeland type.", anchor);
                return null;
            }
            return type;
        }

        private void ValidateTsxAttributes(
            TsXmlElementExpressionSyntax element,
            IReadOnlyCollection<string> allowed)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (TsXmlAttributeSyntax attribute in element.Attributes)
            {
                if (!names.Add(attribute.NameToken.Text))
                {
                    Report("COPE-FLOW-TSX-0012", $"Duplicate attribute '{attribute.NameToken.Text}'.", attribute.NameToken);
                }
                if (!allowed.Contains(attribute.NameToken.Text))
                {
                    Report("COPE-FLOW-TSX-0006", $"Unsupported attribute '{attribute.NameToken.Text}' on '{element.NameToken.Text}'.", attribute.NameToken);
                }
            }
        }

        private string? RequireStaticStringAttribute(TsXmlElementExpressionSyntax element, string name)
        {
            TsXmlAttributeSyntax? attribute = FindTsxAttribute(element, name);
            if (attribute is null)
            {
                Report("COPE-FLOW-TSX-0002", $"Element '{element.NameToken.Text}' requires '{name}'.", element.NameToken);
                return null;
            }
            if (attribute.StringValueToken?.Value is string value && !string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
            Report("COPE-FLOW-TSX-0004", $"Attribute '{name}' must be a non-empty static string.", attribute.NameToken);
            return null;
        }

        private string? RequireStaticNameAttribute(TsXmlElementExpressionSyntax element, string name)
        {
            TsXmlAttributeSyntax? attribute = FindTsxAttribute(element, name);
            if (attribute is null)
            {
                Report("COPE-FLOW-TSX-0002", $"Element '{element.NameToken.Text}' requires '{name}'.", element.NameToken);
                return null;
            }
            if (attribute.ExpressionValue is NameExpressionSyntax identifier)
            {
                return identifier.IdentifierToken.Text;
            }
            Report("COPE-FLOW-TSX-0004", $"Attribute '{name}' must be a static symbol reference.", attribute.NameToken);
            return null;
        }

        private static TsXmlAttributeSyntax? FindTsxAttribute(TsXmlElementExpressionSyntax element, string name)
            => element.Attributes.FirstOrDefault(attribute => attribute.NameToken.Text == name);

        private static TsXmlElementExpressionSyntax? UnwrapTsXmlElement(ExpressionSyntax expression)
        {
            while (expression is ParenthesizedExpressionSyntax parenthesized)
            {
                expression = parenthesized.Expression;
            }
            return expression as TsXmlElementExpressionSyntax;
        }

        private static bool IsWhitespaceTsxText(TsXmlChildSyntax child)
            => child is TsXmlTextSyntax text && string.IsNullOrWhiteSpace(text.TextToken.Text);

        private void ReportInvalidTsxChild(
            TsXmlElementExpressionSyntax parent,
            TsXmlChildSyntax child,
            string message)
        {
            SyntaxToken anchor = child switch
            {
                TsXmlTextSyntax text => text.TextToken,
                TsXmlExpressionChildSyntax expression => expression.OpenBraceToken,
                TsXmlElementChildSyntax { Element: TsXmlElementExpressionSyntax element } => element.NameToken,
                TsXmlElementChildSyntax { Element: TsXmlFragmentExpressionSyntax fragment } => fragment.LessToken,
                _ => parent.NameToken,
            };
            Report("COPE-FLOW-TSX-0006", message, anchor);
        }

        private static SyntaxToken SyntheticToken(SyntaxKind kind, string text, SyntaxToken anchor)
            => new(kind, anchor.Position, text, text);

        private void BindFlow(FlowDeclarationSyntax declaration)
        {
            if (declaration.HasExecution)
            {
                BindExecutionFlow(declaration);
                return;
            }
            string flowName = declaration.Identifier.Text;
            TypeSymbol declaredResult = declaration.ResultType is null
                ? PrimitiveTypeSymbol.Void
                : BindType(declaration.ResultType, declaration.Identifier, "COPE-FLOW-0027", "flow result");
            TypeSymbol? declaredFailure = declaredResult is ResultTypeSymbol result ? result.ErrorType : null;
            if (declaredResult is ResultTypeSymbol resultType)
            {
                declaredResult = resultType.SuccessType;
            }
            if (_global.TryLookup(flowName, out _))
            {
                Report("COPE-FLOW-0002", $"Duplicate flow declaration '{flowName}'.", declaration.Identifier);
            }

            var boardType = new RecordTypeSymbol(
                flowName + "Board",
                new RecordTypeId(_nextRecordTypeId++),
                "flow:" + flowName + ".board");
            var boardFields = new List<BoundFlowBoardField>();
            if (declaration.Board is null)
            {
                Report("COPE-FLOW-0003", $"Flow '{flowName}' must declare a fixed board.", declaration.Identifier);
            }
            else
            {
                var fieldNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (FlowBoardFieldSyntax fieldSyntax in declaration.Board.Fields)
                {
                    if (!fieldNames.Add(fieldSyntax.Identifier.Text))
                    {
                        Report("COPE-FLOW-0004", $"Flow board '{flowName}' has duplicate field '{fieldSyntax.Identifier.Text}'.", fieldSyntax.Identifier);
                        continue;
                    }

                    TypeSymbol type;
                    BoundExpression initializer;
                    if (fieldSyntax.Initializer is null)
                    {
                        Report("COPE-FLOW-0006", $"Board field '{fieldSyntax.Identifier.Text}' requires an explicit initializer in FLOW-M1.", fieldSyntax.Identifier);
                        type = fieldSyntax.Type is null
                            ? PrimitiveTypeSymbol.Error
                            : BindType(fieldSyntax.Type, fieldSyntax.Identifier, "COPE-FLOW-0005", "board field");
                        initializer = new BoundErrorExpression();
                    }
                    else if (fieldSyntax.Type is null)
                    {
                        initializer = BindExpression(fieldSyntax.Initializer);
                        type = initializer.Type;
                    }
                    else
                    {
                        type = BindType(fieldSyntax.Type, fieldSyntax.Identifier, "COPE-FLOW-0005", "board field");
                        initializer = BindExpression(fieldSyntax.Initializer, type);
                        if (initializer.Type != PrimitiveTypeSymbol.Error && !IsAssignable(type, initializer.Type))
                        {
                            Report("COPE-FLOW-0007", $"Board initializer for '{fieldSyntax.Identifier.Text}' must have type '{type.Name}', got '{initializer.Type.Name}'.", fieldSyntax.Identifier);
                        }
                    }
                    var field = new RecordFieldSymbol(fieldSyntax.Identifier.Text, new RecordFieldId(boardType.Id, boardType.Fields.Count), type);
                    boardType.AddField(field);
                    boardFields.Add(new BoundFlowBoardField(field, initializer));
                }
            }
            _records.Add(new BoundRecordDeclaration(boardType));

            var events = new List<BoundFlowEvent>();
            var eventsByName = new Dictionary<string, BoundFlowEvent>(StringComparer.Ordinal);
            foreach (FlowEventSyntax eventSyntax in declaration.Events)
            {
                if (eventsByName.ContainsKey(eventSyntax.Identifier.Text))
                {
                    Report("COPE-FLOW-0008", $"Flow '{flowName}' has duplicate event '{eventSyntax.Identifier.Text}'.", eventSyntax.Identifier);
                    continue;
                }
                var parameters = new List<ParameterSymbol>();
                var parameterNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (ParameterSyntax parameterSyntax in eventSyntax.Parameters)
                {
                    if (!parameterNames.Add(parameterSyntax.Identifier.Text))
                    {
                        Report("COPE-FLOW-0009", $"Event '{eventSyntax.Identifier.Text}' has duplicate payload binding '{parameterSyntax.Identifier.Text}'.", parameterSyntax.Identifier);
                        continue;
                    }
                    TypeSymbol type = BindType(parameterSyntax.Type, parameterSyntax.Identifier, "COPE-FLOW-0010", "event payload");
                    parameters.Add(new ParameterSymbol(parameterSyntax.Identifier.Text, type));
                }
                var @event = new BoundFlowEvent(eventSyntax.Identifier.Text, "flow:" + flowName + ".event:" + eventSyntax.Identifier.Text, parameters);
                events.Add(@event);
                eventsByName.Add(@event.Name, @event);
            }

            var stateNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (FlowStateSyntax state in declaration.States)
            {
                if (!stateNames.Add(state.Identifier.Text))
                {
                    Report("COPE-FLOW-0011", $"Flow '{flowName}' has duplicate state '{state.Identifier.Text}'.", state.Identifier);
                }
            }
            FlowStateSyntax[] initialStates = declaration.States.Where(state => state.InitialKeyword is not null).ToArray();
            if (initialStates.Length == 0)
            {
                Report("COPE-FLOW-0012", $"Flow '{flowName}' must have exactly one initial state.", declaration.Identifier);
            }
            else if (initialStates.Length > 1)
            {
                foreach (FlowStateSyntax state in initialStates.Skip(1))
                {
                    Report("COPE-FLOW-0013", $"Flow '{flowName}' has multiple initial states.", state.InitialKeyword!);
                }
            }

            var states = new List<BoundFlowState>();
            foreach (FlowStateSyntax stateSyntax in declaration.States)
            {
                if (stateSyntax.Terminal is not null && stateSyntax.Transitions.Count > 0)
                {
                    Report(
                        "COPE-FLOW-0031",
                        $"Terminal state '{stateSyntax.Identifier.Text}' cannot declare outgoing transitions.",
                        stateSyntax.Transitions[0].OnKeyword);
                }
                var transitions = new List<BoundFlowTransition>();
                for (int transitionIndex = 0; transitionIndex < stateSyntax.Transitions.Count; transitionIndex++)
                {
                    FlowTransitionSyntax transitionSyntax = stateSyntax.Transitions[transitionIndex];
                    if (!eventsByName.TryGetValue(transitionSyntax.EventIdentifier.Text, out BoundFlowEvent? @event))
                    {
                        Report("COPE-FLOW-0014", $"State '{stateSyntax.Identifier.Text}' handles unknown event '{transitionSyntax.EventIdentifier.Text}'.", transitionSyntax.EventIdentifier);
                        continue;
                    }
                    if (!stateNames.Contains(transitionSyntax.TargetIdentifier.Text))
                    {
                        Report("COPE-FLOW-0015", $"Transition target '{transitionSyntax.TargetIdentifier.Text}' is not a state in flow '{flowName}'.", transitionSyntax.TargetIdentifier);
                    }
                    if (transitionSyntax.Bindings.Count != @event.Parameters.Count)
                    {
                        Report("COPE-FLOW-0016", $"Event '{@event.Name}' requires {@event.Parameters.Count} payload binding(s), got {transitionSyntax.Bindings.Count}.", transitionSyntax.EventIdentifier);
                    }

                    Scope previousScope = _scope;
                    _scope = new Scope(_global);
                    try
                    {
                        _scope.TryDeclare(new VariableSymbol("board", boardType, true));
                        var bindings = new List<ParameterSymbol>();
                        for (int index = 0; index < transitionSyntax.Bindings.Count && index < @event.Parameters.Count; index++)
                        {
                            var binding = new ParameterSymbol(transitionSyntax.Bindings[index].Text, @event.Parameters[index].Type);
                            bindings.Add(binding);
                            if (!_scope.TryDeclare(binding)) Report("COPE-FLOW-0017", $"Payload binding '{binding.Name}' is duplicated or shadows board.", transitionSyntax.Bindings[index]);
                        }
                        BoundExpression? guard = transitionSyntax.Guard is null ? null : EnsureBoolean(BindExpression(transitionSyntax.Guard), transitionSyntax.WhenKeyword!);
                        if (guard is not null && !IsFlowPure(guard))
                        {
                            Report("COPE-FLOW-0018", "Flow guards may use only pure local expressions and board reads in FLOW-M1.", transitionSyntax.WhenKeyword!);
                        }
                        string transitionIdentity = "flow:" + flowName
                            + ".state:" + stateSyntax.Identifier.Text
                            + ".transition:" + transitionIndex;
                        transitions.Add(new BoundFlowTransition(
                            transitionIdentity,
                            transitionIndex,
                            @event.Name,
                            transitionSyntax.TargetIdentifier.Text,
                            guard,
                            bindings,
                            BindFlowUpdates(transitionSyntax.Body, boardType),
                            CreateFlowSourceCorrelation(transitionSyntax.OnKeyword, transitionSyntax.SemicolonToken),
                            transitionSyntax.Guard is null
                                ? null
                                : CreateFlowSourceCorrelation(
                                    transitionSyntax.WhenKeyword!,
                                    transitionSyntax.ArrowToken)));
                    }
                    finally
                    {
                        _scope = previousScope;
                    }
                }

                BoundFlowTerminal? terminal = BindFlowTerminal(stateSyntax.Terminal, boardType, declaredResult, declaredFailure);
                states.Add(new BoundFlowState(
                    stateSyntax.Identifier.Text,
                    "flow:" + flowName + ".state:" + stateSyntax.Identifier.Text,
                    stateSyntax.InitialKeyword is not null,
                    transitions,
                    terminal,
                    CreateFlowSourceCorrelation(stateSyntax.StateKeyword, stateSyntax.CloseBraceToken)));
            }

            foreach (BoundFlowState state in states)
            {
                foreach (IGrouping<string, BoundFlowTransition> group in state.Transitions.GroupBy(transition => transition.EventName, StringComparer.Ordinal))
                {
                    if (group.Count() > 1)
                    {
                        Report("COPE-FLOW-0019", $"State '{state.Name}' has multiple transitions for event '{group.Key}'. FLOW-M1 rejects ambiguous transition declarations.", declaration.Identifier);
                    }
                }
            }
            string initialState = initialStates.FirstOrDefault()?.Identifier.Text ?? declaration.States.FirstOrDefault()?.Identifier.Text ?? "<missing>";
            _flows.Add(new BoundFlowDefinition(
                flowName,
                "flow:" + flowName,
                boardType,
                boardFields,
                events,
                states,
                initialState,
                declaredResult,
                declaredFailure,
                CreateFlowSourceCorrelation(declaration.FlowKeyword, declaration.CloseBraceToken)));
        }

        private FlowSourceCorrelation CreateFlowSourceCorrelation(SyntaxToken start, SyntaxToken end)
        {
            (int startLine, int startColumn) = GetLineAndColumn(start.Position);
            (int endLine, int endColumn) = GetLineAndColumn(end.Position + Math.Max(1, end.Text.Length));
            return new FlowSourceCorrelation(
                _sourcePath,
                startLine,
                startColumn,
                endLine,
                endColumn);
        }

        private IReadOnlyList<BoundFlowBoardUpdate> BindFlowUpdates(BlockStatementSyntax? body, RecordTypeSymbol boardType)
        {
            if (body is null) return [];
            var updates = new List<BoundFlowBoardUpdate>();
            foreach (StatementSyntax statement in body.Statements)
            {
                if (statement is not ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax member, Right: ExpressionSyntax value } })
                {
                    Report("COPE-FLOW-0020", "FLOW-M1 transition bodies may contain only 'board.field = expression;' updates.", body.OpenBraceToken);
                    continue;
                }
                if (member.Target is not NameExpressionSyntax { IdentifierToken.Text: "board" })
                {
                    Report("COPE-FLOW-0021", "Transition updates must assign an explicit board field.", member.NameToken);
                    continue;
                }
                RecordFieldSymbol? field = boardType.Fields.FirstOrDefault(candidate => candidate.Name == member.NameToken.Text);
                if (field is null)
                {
                    Report("COPE-FLOW-0022", $"Flow board has no field '{member.NameToken.Text}'.", member.NameToken);
                    continue;
                }
                BoundExpression expression = BindExpression(value, field.Type);
                if (expression.Type != PrimitiveTypeSymbol.Error && !IsAssignable(field.Type, expression.Type))
                {
                    Report("COPE-FLOW-0023", $"Board update for '{field.Name}' must have type '{field.Type.Name}', got '{expression.Type.Name}'.", member.NameToken);
                }
                _pendingFlowUpdateValidations.Add(new PendingFlowUpdateValidation(expression, AnchorToken(value)));
                updates.Add(new BoundFlowBoardUpdate(field, expression));
            }
            return updates;
        }

        private BoundFlowTerminal? BindFlowTerminal(FlowTerminalSyntax? syntax, RecordTypeSymbol boardType, TypeSymbol resultType, TypeSymbol? failureType)
        {
            if (syntax is null) return null;
            Scope previousScope = _scope;
            _scope = new Scope(_global);
            try
            {
                _scope.TryDeclare(new VariableSymbol("board", boardType, true));
                TypeSymbol? expectedTerminalType = syntax.Keyword.Text == "finish" ? resultType : failureType;
                BoundExpression? expression = syntax.Expression is null ? null : BindExpression(syntax.Expression, expectedTerminalType);
                if (syntax.Keyword.Text == "finish" && resultType != PrimitiveTypeSymbol.Void && expression is null)
                {
                    Report("COPE-FLOW-0029", $"Flow completion requires a value of type '{resultType.Name}'.", syntax.Keyword);
                }
                if (syntax.Keyword.Text == "finish" && expression is not null && !IsAssignable(resultType, expression.Type))
                {
                    Report("COPE-FLOW-0028", $"Flow completion requires '{resultType.Name}', got '{expression.Type.Name}'.", syntax.Keyword);
                }
                if (syntax.Keyword.Text == "fail"
                    && failureType is not null
                    && expression is null)
                {
                    Report("COPE-FLOW-0030", $"Flow failure requires a value of type '{failureType.Name}'.", syntax.Keyword);
                }
                if (syntax.Keyword.Text == "fail"
                    && expression is not null
                    && expression.Type != PrimitiveTypeSymbol.Error
                    && (failureType is null || !IsAssignable(failureType, expression.Type)))
                {
                    Report("COPE-FLOW-0026", "Flow failure does not match its declared failure type.", syntax.Keyword);
                }
                if (expression is not null && !IsFlowPure(expression))
                {
                    Report("COPE-FLOW-0025", "FLOW-M1 terminal outcomes may use only pure expressions and board reads.", syntax.Keyword);
                }
                return new BoundFlowTerminal(syntax.Keyword.Text == "fail", expression);
            }
            finally
            {
                _scope = previousScope;
            }
        }

        private static bool IsFlowPure(BoundExpression expression)
            => expression switch
            {
                BoundLiteralExpression or BoundVariableExpression or BoundUnitExpression => true,
                BoundUnaryExpression unary => IsFlowPure(unary.Operand),
                BoundBinaryExpression binary => IsFlowPure(binary.Left) && IsFlowPure(binary.Right),
                BoundRecordFieldAccessExpression access => IsFlowPure(access.Receiver),
                _ => false,
            };

        private void ValidateFlowUpdateEffects(
            IReadOnlyDictionary<FunctionSymbol, FunctionEffectSummary> functionEffects)
        {
            foreach (PendingFlowUpdateValidation pending in _pendingFlowUpdateValidations)
            {
                FlowEffectRejection? rejection = FindFlowUpdateRejection(pending.Expression, functionEffects);
                if (rejection is null)
                {
                    continue;
                }

                string message = rejection.IsUnknown
                    ? $"FLOW transition update cannot prove call '{rejection.CallName}' is pure. Only effect-qualified pure Copeland calls are allowed here."
                    : $"FLOW transition update cannot call '{rejection.CallName}' because its effect is '{rejection.Effect}'. Only effect-qualified pure Copeland calls are allowed here.";
                Report("COPE-FLOW-0024", message, pending.Anchor);
            }
        }

        private static FlowEffectRejection? FindFlowUpdateRejection(
            BoundExpression expression,
            IReadOnlyDictionary<FunctionSymbol, FunctionEffectSummary> functionEffects)
        {
            switch (expression)
            {
                case BoundLiteralExpression or BoundVariableExpression or BoundUnitExpression:
                    return null;
                case BoundUnaryExpression unary:
                    return FindFlowUpdateRejection(unary.Operand, functionEffects);
                case BoundBinaryExpression binary:
                    return FindFlowUpdateRejection(binary.Left, functionEffects)
                        ?? FindFlowUpdateRejection(binary.Right, functionEffects);
                case BoundRecordFieldAccessExpression access:
                    return FindFlowUpdateRejection(access.Receiver, functionEffects);
                case BoundCallExpression call:
                    if (Copeland.TS.Mir.MirNativeOperations.IsPortableHostOperation(call.Function.NativeOperation))
                    {
                        return new FlowEffectRejection(call.Function.Name, FunctionEffect.HostInterop.ToString(), false);
                    }
                    if (!functionEffects.TryGetValue(call.Function, out FunctionEffectSummary? summary))
                    {
                        return new FlowEffectRejection(call.Function.Name, "UnknownCall", true);
                    }
                    if (!summary.IsStaticSafe)
                    {
                        return new FlowEffectRejection(
                            call.Function.Name,
                            summary.RuntimeEffect?.ToString() ?? "UnknownCall",
                            summary.RuntimeEffect is null or FunctionEffect.UnknownCall);
                    }
                    if (summary.SafeEffects.Count > 0)
                    {
                        return new FlowEffectRejection(call.Function.Name, summary.SafeEffects[0].ToString(), false);
                    }
                    foreach (BoundExpression argument in call.Arguments)
                    {
                        FlowEffectRejection? argumentRejection = FindFlowUpdateRejection(argument, functionEffects);
                        if (argumentRejection is not null)
                        {
                            return argumentRejection;
                        }
                    }
                    return null;
                case BoundNpmCallExpression npm:
                    return new FlowEffectRejection(npm.Function.Name, FunctionEffect.IO.ToString(), false);
                case BoundNpmDirectCallExpression npm:
                    return new FlowEffectRejection(npm.Function.Name, FunctionEffect.IO.ToString(), false);
                case BoundJavaScriptHostCallExpression host:
                    return new FlowEffectRejection(host.Function.Name, FunctionEffect.HostInterop.ToString(), false);
                case BoundClrInvocationExpression:
                    return new FlowEffectRejection("<CLR invocation>", FunctionEffect.HostInterop.ToString(), false);
                case BoundClrPropertyAccessExpression:
                    return new FlowEffectRejection("<CLR property>", FunctionEffect.HostInterop.ToString(), false);
                case BoundAwaitExpression:
                    return new FlowEffectRejection("<await>", FunctionEffect.Suspension.ToString(), false);
                case BoundInvokeExpression:
                    return new FlowEffectRejection("<indirect callable>", FunctionEffect.UnknownCall.ToString(), true);
                default:
                    return new FlowEffectRejection(
                        "<" + expression.GetType().Name + ">",
                        FunctionEffect.UnknownCall.ToString(),
                        true);
            }
        }

        private sealed record FlowEffectRejection(string CallName, string Effect, bool IsUnknown);

        private BoundFunctionDeclaration BindClassConstructor(FunctionSymbol function, ClassConstructorDeclarationSyntax syntax)
            => BindClassFunctionBody(function, syntax.Body, syntax.ConstructorKeyword);

        private BoundFunctionDeclaration BindClassFunction(FunctionSymbol function, ClassAssociatedFunctionDeclarationSyntax syntax)
            => BindClassFunctionBody(function, syntax.Body, syntax.Identifier);

        private BoundFunctionDeclaration BindClassFunctionBody(FunctionSymbol function, BlockStatementSyntax bodySyntax, SyntaxToken anchor)
        {
            FunctionSymbol? previousFunction = _currentFunction;
            ClassTypeSymbol? previousClass = _currentClass;
            Dictionary<string, TypeParameterSymbol>? previousTypeParameters = _activeTypeParameters;
            Scope previousScope = _scope;
            _currentFunction = function;
            _currentClass = function.ClassOwner;
            _activeTypeParameters = CreateTypeParameterScope(function.TypeParameters);
            _scope = new Scope(_global);
            try
            {
                foreach (ParameterSymbol parameter in function.Parameters)
                {
                    if (!_scope.TryDeclare(parameter))
                    {
                        Report("COPE-BIND-0005", $"Duplicate parameter '{parameter.Name}'.", anchor);
                    }
                }
                var body = (BoundBlockStatement)BindStatement(bodySyntax);
                if (function.IsClassConstructor && !AlwaysReturns(body))
                {
                    Report("COPE-CLASS-0008", $"Constructor '{function.ClassOwner!.Name}' can fall through without returning one complete class value.", anchor);
                }
                return new BoundFunctionDeclaration(function, body);
            }
            finally
            {
                _scope = previousScope;
                _currentFunction = previousFunction;
                _currentClass = previousClass;
                _activeTypeParameters = previousTypeParameters;
            }
        }

        private static bool AlwaysReturns(BoundStatement statement)
        {
            return statement switch
            {
                BoundReturnStatement => true,
                BoundCSharpBlockStatement block when block.ExpectedResultType != PrimitiveTypeSymbol.Void => true,
                BoundBlockStatement block => block.Statements.Any(AlwaysReturns),
                BoundIfStatement { Condition: BoundLiteralExpression { Value: true } } conditional => AlwaysReturns(conditional.ThenStatement),
                BoundIfStatement conditional when conditional.ElseStatement is not null
                    => AlwaysReturns(conditional.ThenStatement) && AlwaysReturns(conditional.ElseStatement),
                _ => false,
            };
        }

        private BoundStatement BindStatement(StatementSyntax s) => s switch
        {
            BlockStatementSyntax b => BindBlock(b),
            LocalPresentationDeclarationStatementSyntax presentation => BindLocalPresentation(presentation),
            LocalContributionStreamStatementSyntax stream => BindLocalContributionStream(stream),
            VariableDeclarationStatementSyntax v => BindVariable(v),
            ComponentStateDeclarationStatementSyntax state => BindComponentState(state),
            ComponentEventHandlerStatementSyntax handler => BindComponentEventHandler(handler),
            ResourceUsingDeclarationStatementSyntax u => BindResourceUsing(u),
            CSharpBlockStatementSyntax c => BindCSharpBlock(c),
            ExpressionStatementSyntax e => BindExpressionStatement(e),
            IfStatementSyntax i => BindIf(i),
            RuntimeMatchStatementSyntax match => BindBlockMatch(match),
            WhileStatementSyntax w => BindWhile(w),
            ForStatementSyntax f => BindFor(f),
            ForOfStatementSyntax f => BindForOf(f),
            ReturnStatementSyntax r => BindReturn(r),
            YieldStatementSyntax y => BindYield(y),
            BreakStatementSyntax b => BindBreak(b),
            ContinueStatementSyntax c => BindContinue(c),
            NestedRecordDeclarationStatementSyntax nested => BindNestedRecord(nested),
            NestedTableDeclarationStatementSyntax nested => BindNestedTable(nested),
            _ => new BoundExpressionStatement(new BoundErrorExpression())
        };

        private HashSet<string>? _temporarySourceNames;

        private string BlockMatchTemporary(int position) => TemporarySourceName("block_match", position);

        private string TemporarySourceName(string purpose, int position)
        {
            _temporarySourceNames ??= _tree.Tokens.Select(token => token.Text).ToHashSet(StringComparer.Ordinal);
            string name = $"__cope_{purpose}_{position}";
            while (_temporarySourceNames.Contains(name))
            {
                name += "_";
            }
            return name;
        }

        // Lower to ordinary scoped branches so loop control still targets the
        // enclosing loop and arm exits use the enclosing function's return type.
        private BoundStatement BindBlockMatch(RuntimeMatchStatementSyntax match)
        {
            BoundExpression subject = BindExpression(match.Expression);
            if (subject.Type is not EnumTypeSymbol && subject.Type is not ResultTypeSymbol)
            {
                Report("COPE-MATCH-0001", "Block match requires an enum or Result value.", match.MatchKeyword);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            var temporary = new VariableSymbol(BlockMatchTemporary(match.MatchKeyword.Position), subject.Type, isReadOnly: true);
            var receiver = new BoundVariableExpression(temporary);
            var branches = new List<(BoundExpression Condition, BoundStatement Body)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (StaticMatchArmSyntax arm in match.Arms)
            {
                string caseName = arm.Pattern.CaseIdentifier.Text;
                IReadOnlyList<(string Name, TypeSymbol Type)>? fields = BlockMatchFields(subject.Type, arm.Pattern);
                if (fields is null)
                {
                    continue;
                }
                if (!seen.Add(caseName))
                {
                    Report("COPE-MATCH-0003", $"Duplicate match arm for case '{caseName}'.", arm.Pattern.CaseIdentifier);
                }
                if (arm.Pattern.PayloadIdentifiers.Count != fields.Count)
                {
                    Report("COPE-MATCH-0005", $"Match arm for case '{caseName}' expects {fields.Count} payload values.", arm.Pattern.CaseIdentifier);
                }

                Scope previous = _scope;
                _scope = new Scope(previous);
                var statements = new List<BoundStatement>();
                try
                {
                    for (int index = 0; index < Math.Min(fields.Count, arm.Pattern.PayloadIdentifiers.Count); index++)
                    {
                        SyntaxToken name = arm.Pattern.PayloadIdentifiers[index];
                        var variable = new VariableSymbol(BlockMatchTemporary(name.Position), fields[index].Type, isReadOnly: true);
                        if (!_scope.TryDeclare(name.Text, variable))
                        {
                            Report("COPE-MATCH-0006", $"Duplicate payload variable '{name.Text}' in match arm.", name);
                            continue;
                        }
                        statements.Add(new BoundVariableDeclaration(variable, BindNativeIntrinsic(
                            Copeland.TS.Mir.MirNativeOperation.MatchPayload, fields[index].Type,
                            receiver, new BoundLiteralExpression(caseName, PrimitiveTypeSymbol.String),
                            new BoundLiteralExpression(fields[index].Name, PrimitiveTypeSymbol.String),
                            new BoundLiteralExpression(index, PrimitiveTypeSymbol.Int))));
                    }
                    statements.AddRange(((BlockStatementSyntax)arm.Statement).Statements.Select(BindBlockItem));
                }
                finally
                {
                    _scope = previous;
                }

                BoundExpression condition = BindNativeIntrinsic(Copeland.TS.Mir.MirNativeOperation.MatchCase,
                    PrimitiveTypeSymbol.Boolean, receiver, new BoundLiteralExpression(caseName, PrimitiveTypeSymbol.String));
                branches.Add((condition, new BoundBlockStatement(statements)));
            }

            IEnumerable<string> expected = subject.Type is EnumTypeSymbol enumeration
                ? enumeration.Cases.Select(item => item.Name)
                : new[] { "ok", "err" };
            string[] missing = expected.Where(item => !seen.Contains(item)).ToArray();
            if (missing.Length > 0)
            {
                Report("COPE-MATCH-0004", $"Block match is missing cases: {string.Join(", ", missing)}.", match.MatchKeyword);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            if (branches.Count == 0)
            {
                return new BoundVariableDeclaration(temporary, subject);
            }
            BoundStatement body = branches[^1].Body;
            // Give even a single-case match a branch scope for its locals.
            for (int index = branches.Count - 2; index >= 0; index--)
            {
                body = new BoundIfStatement(branches[index].Condition, branches[index].Body, body);
            }
            if (branches.Count == 1)
            {
                body = new BoundIfStatement(new BoundLiteralExpression(true, PrimitiveTypeSymbol.Boolean), body, null);
            }
            return new BoundBlockStatement([new BoundVariableDeclaration(temporary, subject), body]);
        }

        private IReadOnlyList<(string Name, TypeSymbol Type)>? BlockMatchFields(TypeSymbol type, MatchPatternSyntax pattern)
        {
            string caseName = pattern.CaseIdentifier.Text;
            if (type is EnumTypeSymbol enumeration)
            {
                if (pattern.EnumQualifier is { } qualifier
                    && (!_enumTypes.TryGetValue(qualifier.Text, out EnumTypeSymbol? qualified)
                        || !TypeFacts.AreEquivalent(enumeration, qualified)))
                {
                    Report("COPE-MATCH-0002", "Qualified match case must belong to the subject enum.", qualifier);
                }
                EnumCaseSymbol? variant = enumeration.Cases.FirstOrDefault(item => item.Name == caseName);
                if (variant is not null)
                {
                    return variant.PayloadFields.Select(field => (field.Name, field.Type)).ToArray();
                }
            }
            else if (type is ResultTypeSymbol result && pattern.EnumQualifier is null)
            {
                if (caseName == "ok")
                {
                    return result.SuccessType == PrimitiveTypeSymbol.Void ? [] : [("Value", result.SuccessType)];
                }
                if (caseName == "err")
                {
                    return [("Error", result.ErrorType)];
                }
            }
            Report("COPE-MATCH-0002", $"Type '{type.Name}' has no match case '{caseName}'.", pattern.CaseIdentifier);
            return null;
        }

        private static BoundExpression BindNativeIntrinsic(Copeland.TS.Mir.MirNativeOperation operation, TypeSymbol type,
            params BoundExpression[] arguments)
        {
            ParameterSymbol[] parameters = arguments.Select((argument, index) => new ParameterSymbol($"argument{index}", argument.Type)).ToArray();
            var function = new FunctionSymbol(operation.ToString(), parameters, type) { NativeOperation = operation };
            return new BoundCallExpression(function, arguments);
        }

        private BoundStatement BindComponentState(ComponentStateDeclarationStatementSyntax declaration)
        {
            if (IsCopelandPresentation && presentationAdapter?.CommitProtocol == Copeland.TS.Mir.MirPresentationCommitProtocol.None)
            {
                Report("COPE-VIEW-0004", "Stateful View requires an adapter with a qualified commit protocol. Declare a lifecycle-capable target; a stateless factory cannot acknowledge effects or retire owners.", declaration.StateKeyword);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            if (_currentFunction?.ReturnType != PresentationNodeType)
            {
                Report("COPE-COMPONENT-STATE-0001", $"Component state is allowed only inside a {PresentationNodeType.Name} component function.", declaration.StateKeyword);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            if (_activeComponentState is not null)
            {
                Report("COPE-COMPONENT-STATE-0002", "A component may declare exactly one local state value in M0.", declaration.Identifier);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            TypeSymbol? explicitType = declaration.Type is null
                ? null
                : BindType(declaration.Type, declaration.Identifier, "COPE-COMPONENT-STATE-0003", "component state");
            BoundExpression initializer = BindExpression(declaration.Initializer, explicitType);
            TypeSymbol stateType = explicitType ?? initializer.Type;
            if (explicitType is not null
                && initializer.Type != PrimitiveTypeSymbol.Error
                && !IsAssignable(explicitType, initializer.Type))
            {
                Report("COPE-COMPONENT-STATE-0003", $"State initializer for '{declaration.Identifier.Text}' must have type '{explicitType.Name}', got '{initializer.Type.Name}'.", declaration.Identifier);
            }

            var state = new VariableSymbol(declaration.Identifier.Text, stateType, true);
            if (!_scope.TryDeclare(state))
            {
                Report("COPE-COMPONENT-STATE-0004", $"Component state '{state.Name}' conflicts with an existing component-local name.", declaration.Identifier);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            _activeComponentState = state;
            if (declaration.Identifier.Position == declaration.StateKeyword.Position)
            {
                _currentFunction.UsesComponentEndpoints = true;
            }
            return new BoundComponentStateDeclaration(state, initializer);
        }

        private BoundStatement BindComponentEventHandler(ComponentEventHandlerStatementSyntax handler)
        {
            if (_currentFunction?.ReturnType != PresentationNodeType)
            {
                Report("COPE-COMPONENT-STATE-0005", $"Component event handlers are allowed only inside a {PresentationNodeType.Name} component function.", handler.OnKeyword);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            if (_activeComponentState is null)
            {
                Report("COPE-COMPONENT-STATE-0006", "Declare immutable component state before declaring an event handler.", handler.OnKeyword);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            if (_activeComponentEventNames is not null && !_activeComponentEventNames.Add(handler.EventIdentifier.Text))
            {
                Report("COPE-COMPONENT-STATE-0011", $"Component state has duplicate handler for event '{handler.EventIdentifier.Text}'.", handler.EventIdentifier);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            Scope previousScope = _scope;
            _scope = new Scope(previousScope);
            try
            {
                var parameters = new List<ParameterSymbol>();
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (ParameterSyntax parameterSyntax in handler.Parameters)
                {
                    if (parameterSyntax.Type is null)
                    {
                        Report("COPE-COMPONENT-STATE-0008", $"Event parameter '{parameterSyntax.Identifier.Text}' requires an explicit type.", parameterSyntax.Identifier);
                        continue;
                    }

                    if (!names.Add(parameterSyntax.Identifier.Text))
                    {
                        Report("COPE-COMPONENT-STATE-0009", $"Event '{handler.EventIdentifier.Text}' has duplicate parameter '{parameterSyntax.Identifier.Text}'.", parameterSyntax.Identifier);
                        continue;
                    }

                    var parameter = new ParameterSymbol(
                        parameterSyntax.Identifier.Text,
                        BindType(parameterSyntax.Type, parameterSyntax.Identifier, "COPE-COMPONENT-STATE-0008", "event parameter"));
                    parameters.Add(parameter);
                    _scope.TryDeclare(parameter);
                }

                BoundExpression nextState = BindExpression(handler.NextState, _activeComponentState.Type);
                if (nextState.Type != PrimitiveTypeSymbol.Error && !IsAssignable(_activeComponentState.Type, nextState.Type))
                {
                    Report("COPE-COMPONENT-STATE-0010", $"Event '{handler.EventIdentifier.Text}' must return next state '{_activeComponentState.Type.Name}', got '{nextState.Type.Name}'.", handler.EventIdentifier);
                }

                var effects = new List<BoundComponentEffect>();
                for (int effectIndex = 0; effectIndex < handler.Effects.Count; effectIndex += 1)
                {
                    ComponentEffectSyntax effectSyntax = handler.Effects[effectIndex];
                    ComponentCompletionPhase phase = BindComponentEffectPhase(effectSyntax);
                    BoundExpression invocation = BindExpression(effectSyntax.Invocation);
                    if (invocation is not BoundCallExpression call)
                    {
                        Report("COPE-COMPONENT-EFFECT-0101", "Component effects must invoke a named typed effect function.", effectSyntax.EffectKeyword);
                        continue;
                    }

                    TypeSymbol effectResult = call.Type is AsyncTypeSymbol asyncEffect ? asyncEffect.EventualType : call.Type;
                    BoundComponentEffectCompletion? completion = null;
                    if (effectSyntax.CompletionEventIdentifier is not null)
                    {
                        Scope effectScope = _scope;
                        _scope = new Scope(effectScope);
                        ParameterSymbol? resultParameter = null;
                        if (effectResult != PrimitiveTypeSymbol.Void)
                        {
                            if (parameters.Any(parameter => parameter.Name == "result") || _activeComponentState.Name == "result")
                            {
                                Report("COPE-COMPONENT-EFFECT-0108", "Rename the state or payload named 'result'; effect completion owns that typed binding.", effectSyntax.EffectKeyword);
                            }
                            resultParameter = new ParameterSymbol("result", effectResult);
                            _scope.TryDeclare(resultParameter);
                        }
                        completion = new BoundComponentEffectCompletion(
                            effectSyntax.CompletionEventIdentifier.Text,
                            effectSyntax.CompletionArguments.Select(argument => BindExpression(argument)).ToArray(),
                            effectSyntax.CompletionEventIdentifier,
                            resultParameter);
                        _scope = effectScope;
                    }

                    effects.Add(new BoundComponentEffect(
                        _currentFunction.StableIdentity
                            + "::event::"
                            + handler.EventIdentifier.Text
                            + "::effect::"
                            + effectIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        phase,
                        call,
                        completion,
                        effectSyntax.EffectKeyword,
                        effectSyntax.PhaseIdentifier is null));
                }

                var endpointType = new CallableTypeSymbol(
                    parameters.Select(parameter => new CallableParameterTypeSymbol(parameter.Name, parameter.Type)).ToArray(),
                    PrimitiveTypeSymbol.Void);
                var endpoint = new VariableSymbol("__cope_component_on_" + handler.EventIdentifier.Text, endpointType, true);
                _activeComponentEndpoints?.Add(handler.EventIdentifier.Text, endpoint);
                if (!previousScope.TryDeclare(endpoint))
                {
                    Report("COPE-COMPONENT-ON-0003", "Rename the local binding that conflicts with the compiler-owned event endpoint '" + handler.EventIdentifier.Text + "'.", handler.EventIdentifier);
                }
                return new BoundComponentEventHandler(handler.EventIdentifier.Text, parameters, nextState, effects)
                {
                    Endpoint = endpoint,
                };
            }
            finally
            {
                _scope = previousScope;
            }
        }

        private ComponentCompletionPhase BindComponentEffectPhase(ComponentEffectSyntax effect)
        {
            if (effect.PhaseIdentifier is null)
            {
                return _currentFunction?.UsesComponentEndpoints == true
                    ? ComponentCompletionPhase.StateCommitted
                    : ComponentCompletionPhase.PresentationCommitted;
            }

            if (Enum.TryParse(effect.PhaseIdentifier.Text, ignoreCase: false, out ComponentCompletionPhase phase))
            {
                return phase;
            }

            Report("COPE-COMPONENT-EFFECT-0106", "Unknown component effect completion phase '" + effect.PhaseIdentifier.Text + "'.", effect.PhaseIdentifier);
            return ComponentCompletionPhase.PresentationCommitted;
        }

        private BoundStatement BindLocalPresentation(LocalPresentationDeclarationStatementSyntax presentation)
        {
            if (_currentFunction is null || _currentFunction.ReturnType != PresentationNodeType)
            {
                SyntaxToken anchor = presentation.Stream?.StreamKeyword ?? presentation.Layout!.LayoutKeyword;
                Report("COPE-COMPONENT-CAPSULE-0001", $"Local layout and stream declarations are supported only inside a {PresentationNodeType.Name} component function.", anchor);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            MemberSyntax declaration = presentation.Stream is not null
                ? presentation.Stream
                : presentation.Layout!;
            string name = presentation.Stream?.Identifier.Text ?? presentation.Layout!.Identifier.Text;
            LayoutDataCompilation compilation = LayoutDataCompiler.BindDeclarations(
                _tree,
                _sourcePath ?? "<memory>",
                [declaration]);
            foreach (Diagnostic diagnostic in compilation.Diagnostics)
            {
                _diagnostics.Report(diagnostic.Id, diagnostic.Message, diagnostic.Position, diagnostic.Length);
            }

            if (!compilation.Layouts.TryGetValue(name, out BoundLayoutDeclaration? boundLayout))
            {
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            string identity = _currentFunction.StableIdentity + "::presentation::" + name;
            var layout = presentation.Stream is not null
                ? new LayoutSymbol(name, identity, presentation.Stream)
                : new LayoutSymbol(name, identity, profile: null, presentation.Layout);
            layout.BoundLayout = boundLayout with { Name = _currentFunction.Name + "::" + name };
            layout.Slots = layout.BoundLayout.Slots
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(
                    pair => pair.Key,
                    pair => new LayoutSlotSymbol(pair.Key, layout, GetLayoutSemanticPath(layout.BoundLayout.Root, pair.Value), pair.Value.Kind, pair.Value.Source),
                    StringComparer.Ordinal);

            var captureContext = new ComponentCaptureContext();
            _componentCaptureContexts.Push(captureContext);
            try
            {
                var entries = new List<BoundLayoutBindingEntry>();
                var collections = new List<BoundStreamCollection>();
                if (presentation.Stream is not null)
                {
                    foreach (StreamContentNode node in EnumerateStreamContent(presentation.Stream.Nodes, presentation.Stream.Tables))
                    {
                        if (!layout.Slots.TryGetValue(node.Identifier.Text, out LayoutSlotSymbol? slot))
                        {
                            continue;
                        }

                        BoundExpression content = BindExpression(node.Content, PresentationNodeType);
                        if (content.Type != PresentationNodeType)
                        {
                            Report("COPE-STREAM-0012", $"Content for private stream region '{name}.{slot.SemanticPath}' must be a renderable '{PresentationNodeType.Name}' expression; got '{content.Type.Name}'.", node.Identifier);
                            continue;
                        }

                        entries.Add(new BoundLayoutBindingEntry(slot, new LayoutBindingEntrySyntax(node.Identifier, node.ColonToken ?? node.Identifier, node.Content, null), content));
                    }

                    foreach (StreamNodeSyntax node in EnumerateStreamNodes(presentation.Stream.Nodes).Where(node => node.KindToken?.Text == "grid" && node.Content is ArrayLiteralExpressionSyntax))
                    {
                        BoundLayoutNode? region = FindLayoutNode(layout.BoundLayout.Root, node.Identifier.Text);
                        if (region is null || node.Content is not ArrayLiteralExpressionSyntax itemsSyntax)
                        {
                            continue;
                        }

                        var items = new List<BoundExpression>();
                        foreach (ExpressionSyntax itemSyntax in itemsSyntax.Elements)
                        {
                            BoundExpression item = BindExpression(itemSyntax, PresentationNodeType);
                            if (item.Type == PresentationNodeType)
                            {
                                items.Add(item);
                            }
                        }
                        collections.Add(new BoundStreamCollection(region, node, items));
                    }
                }

                LayoutSlotSymbol[] missing = layout.Slots.Values
                    .Where(slot => slot.IsBindable && entries.All(entry => entry.Slot.Name != slot.Name))
                    .OrderBy(slot => slot.SemanticPath, StringComparer.Ordinal)
                    .ToArray();
                if (missing.Length > 0)
                {
                    Report("COPE-STREAM-0013", $"Private stream '{name}' is incomplete. Missing renderable content for: {string.Join(", ", missing.Select(slot => slot.SemanticPath))}.", presentation.Stream?.Identifier ?? presentation.Layout!.Identifier);
                }

                BoundComponentCapture[] captures = captureContext.Captures.Values
                    .OrderBy(capture => capture.StableIdentity, StringComparer.Ordinal)
                    .ToArray();
                var parameters = captures.Select(capture => new ParameterSymbol(capture.Source.Name, capture.Type)).ToArray();
                var runtimeFunction = new FunctionSymbol(name, parameters, PresentationNodeType, stableIdentity: identity + "::runtime");
                runtimeFunction.EmissionName = "__cope_component_" + SanitizeJavaScriptIdentifier(_currentFunction.Name) + "_" + SanitizeJavaScriptIdentifier(name);
                if (!_scope.TryDeclare(runtimeFunction))
                {
                    Report("COPE-COMPONENT-CAPSULE-0002", $"Duplicate local presentation declaration '{name}'.", presentation.Stream?.Identifier ?? presentation.Layout!.Identifier);
                    return new BoundExpressionStatement(new BoundErrorExpression());
                }

                IReadOnlyDictionary<string, string> classes = BuildPrivatePresentationClasses(layout.BoundLayout, identity);
                BoundLayoutNode root = layout.BoundLayout.Root.Children.Count == 1 ? layout.BoundLayout.Root.Children[0] : layout.BoundLayout.Root;
                var binding = new BoundLayoutBinding(
                    layout,
                    new LayoutTypeSymbol(name + "Shape", identity + "::shape", new BoundLayoutTypeDeclaration(name + "Shape", new BoundLayoutTypeNode(name, LayoutNodeKind.Overlay, null, [] , layout.BoundLayout.Root.Source))),
                    new LayoutBindingDeclarationSyntax(presentation.Stream?.StreamKeyword ?? presentation.Layout!.LayoutKeyword, presentation.Stream?.Identifier ?? presentation.Layout!.Identifier, presentation.Stream?.OpenBraceToken ?? presentation.Layout!.OpenBraceToken, [], presentation.Stream?.CloseBraceToken ?? presentation.Layout!.CloseBraceToken),
                    runtimeFunction,
                    PresentationFactoryName,
                    new BoundLayoutReactRealization(root, classes),
                    entries,
                    collections,
                    captures,
                    _currentFunction);
                _layoutBindings.Add(binding);
                _layouts.Add(layout.BoundLayout);
                _localPresentationCaptureArguments.Add(runtimeFunction, captures.Select(capture => CaptureExpression(capture.Source)).ToArray());
                return new BoundLocalPresentationDeclaration(binding);
            }
            finally
            {
                _componentCaptureContexts.Pop();
            }
        }

        private static string SanitizeJavaScriptIdentifier(string value)
        {
            var builder = new StringBuilder(value.Length);
            foreach (char character in value)
            {
                builder.Append(char.IsAsciiLetterOrDigit(character) ? character : '_');
            }

            return builder.ToString();
        }

        private static IReadOnlyDictionary<string, string> BuildPrivatePresentationClasses(BoundLayoutDeclaration layout, string identity)
        {
            string prefix = "m-component-" + SanitizeJavaScriptIdentifier(identity);
            var classes = new Dictionary<string, string>(StringComparer.Ordinal);
            var used = new HashSet<string>(StringComparer.Ordinal);
            Add(layout.Root, "root");
            return classes;

            void Add(BoundLayoutNode node, string path)
            {
                string className = prefix + "-" + SanitizeJavaScriptIdentifier(path);
                if (!used.Add(className))
                {
                    className += "-" + used.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    used.Add(className);
                }
                classes[node.Name] = className;
                for (int index = 0; index < node.Children.Count; index += 1)
                {
                    Add(node.Children[index], path + "-" + node.Children[index].Name + "-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
        }

        private static BoundExpression CaptureExpression(Symbol symbol)
            => symbol switch
            {
                VariableSymbol variable => new BoundVariableExpression(variable),
                ParameterSymbol parameter => new BoundVariableExpression(new VariableSymbol(parameter.Name, parameter.Type, true)),
                _ => new BoundErrorExpression(),
            };

        private BoundStatement BindNestedRecord(NestedRecordDeclarationStatementSyntax nested)
        {
            Report("COPE-REC-0001", "Record declarations are allowed only at module scope.", nested.Declaration.RecordKeyword);
            return new BoundExpressionStatement(new BoundErrorExpression());
        }

        private BoundStatement BindNestedTable(NestedTableDeclarationStatementSyntax nested)
        {
            Report("COPE-TABLE-0001", "Record table declarations are allowed only at module scope.", nested.Declaration.RecordKeyword);
            return new BoundExpressionStatement(new BoundErrorExpression());
        }

        private BoundStatement BindBlock(BlockStatementSyntax b)
        {
            var prev = _scope; _scope = new Scope(prev);
            var list = b.Statements.Select(BindBlockItem).ToArray();
            _scope = prev;
            return new BoundBlockStatement(list);
        }

        private BoundStatement BindBlockItem(StatementSyntax statement)
            => statement switch
            {
                VariableDeclarationStatementSyntax { Initializer: IndexExpressionSyntax { Index: RangeExpressionSyntax range } slice } declaration
                    => BindLocalArrayRange(declaration, slice, range),
                VariableDeclarationStatementSyntax { Initializer: CollectExpressionSyntax collect } declaration
                    => BindCollectDeclaration(declaration, collect),
                _ => BindStatement(statement),
            };

        // The list a collect body appends to, and the function whose yields it receives.
        private readonly Stack<(VariableSymbol List, TypeSymbol Element, FunctionSymbol? Owner)> _collectTargets = new();

        private BoundExpression ReportMisplacedCollect(CollectExpressionSyntax collect)
        {
            Report("COPE-COLLECT-0001", "collect builds an array as a statement-level initializer: 'const values: T[] = collect (...) { ... };' or 'return collect (...) { ... };'.", collect.CollectKeyword);
            return new BoundErrorExpression();
        }

        private BoundStatement BindCollectDeclaration(VariableDeclarationStatementSyntax declaration, CollectExpressionSyntax collect)
        {
            if (declaration.Type is null)
            {
                Report("COPE-COLLECT-0002", "Declare the element type of a collect result: 'const values: T[] = collect (...) { ... };'.", declaration.Identifier);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            TypeSymbol declared = BindType(declaration.Type, declaration.Identifier, "COPE-COLLECT-0002", "collect result");
            if (declared == PrimitiveTypeSymbol.Error)
            {
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            if (BindCollect(collect, declared) is not { } collected)
            {
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            var variable = new VariableSymbol(declaration.Identifier.Text, declared, declaration.Keyword.Kind == SyntaxKind.ConstKeyword);
            if (!_scope.TryDeclare(variable))
            {
                Report("COPE-BIND-0002", $"Duplicate declaration '{variable.Name}'.", declaration.Identifier);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            return new BoundBlockStatement([.. collected.Statements, new BoundVariableDeclaration(variable, collected.Result)]);
        }

        // Lowers collect to: a fresh MutableList, one for...of loop whose yields append to it, then
        // freeze(). The body is ordinary statements in the enclosing function: no closure, no capture.
        private (BoundStatement[] Statements, BoundExpression Result)? BindCollect(CollectExpressionSyntax collect, TypeSymbol expected)
        {
            if (expected is not ArrayTypeSymbol arrayType)
            {
                Report("COPE-COLLECT-0002", $"collect produces an array, but '{expected.Name}' is expected here.", collect.CollectKeyword);
                return null;
            }
            var listType = new MutableArrayTypeSymbol(arrayType.ElementType, isGrowable: true);
            var list = new VariableSymbol(TemporarySourceName("collect", collect.CollectKeyword.Position), listType, isReadOnly: true);
            var create = new FunctionSymbol("MutableList", [], listType)
            {
                NativeOperation = Copeland.TS.Mir.MirNativeOperation.MutableListCreate,
            };
            var loop = new ForOfStatementSyntax(collect.CollectKeyword, collect.OpenParenToken, collect.DeclarationKeyword,
                collect.Identifier, collect.OfKeyword, collect.Iterable, collect.CloseParenToken, collect.Body);
            _collectTargets.Push((list, arrayType.ElementType, _currentFunction));
            BoundStatement boundLoop;
            try
            {
                boundLoop = BindStatement(loop);
            }
            finally
            {
                _collectTargets.Pop();
            }
            return (
                [new BoundVariableDeclaration(list, new BoundCallExpression(create, [])), boundLoop],
                new BoundMutableArrayFreezeExpression(new BoundVariableExpression(list), arrayType) { ReleasesStorage = true });
        }

        private BoundStatement BindCollectYield(YieldStatementSyntax statement, VariableSymbol list, TypeSymbol element)
        {
            if (statement.Expression is null || statement.StarToken is not null || statement.BreakKeyword is not null)
            {
                Report("COPE-COLLECT-0003", "Inside collect, 'yield value;' adds one element; 'yield*' and 'yield break' are not available.", statement.YieldKeyword);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            BoundExpression value = BindExpression(statement.Expression, element);
            if (value.Type == PrimitiveTypeSymbol.Error)
            {
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            if (!IsAssignable(element, value.Type))
            {
                ReportTypeMismatch("COPE-TYPE-0005", element, value.Type, InferenceAnchor(statement.Expression));
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            var listType = (MutableArrayTypeSymbol)list.Type;
            var append = new FunctionSymbol("MutableList.append",
                [new ParameterSymbol("list", listType), new ParameterSymbol("value", element)], PrimitiveTypeSymbol.Void)
            {
                NativeOperation = Copeland.TS.Mir.MirNativeOperation.MutableListAppend,
            };
            return new BoundExpressionStatement(new BoundCallExpression(append, [new BoundVariableExpression(list), value]));
        }

        private BoundStatement BindExpressionStatement(ExpressionStatementSyntax statement)
        {
            var expression = BindExpression(statement.Expression);
            if (expression.Type is ResultTypeSymbol)
            {
                Report("COPE-TYPE-0013", "Result expression statements must be handled, stored, returned, matched, propagated, or unwrapped.", AnchorToken(statement.Expression));
            }

            return new BoundExpressionStatement(expression);
        }

        private BoundStatement BindVariable(VariableDeclarationStatementSyntax v)
        {
            if (v.Initializer is IndexExpressionSyntax { Index: RangeExpressionSyntax range })
            {
                Report("COPE-RANGE-0003", "Declare an array range as a local const inside a block.", range.OperatorToken);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }
            if (v.Keyword.Kind == SyntaxKind.VarKeyword) Report("COPE-PROFILE-0001", "'var' is not supported by Browser TypeScript Profile v1.", v.Keyword);
            ReportReservedJsonName(v.Identifier);
            if (v.Identifier.Text is "$schema" or "tsonAsset" or "tsonEncode" or "TsonEncodeError")
            {
                string message = v.Identifier.Text switch
                {
                    "$schema" => "'$schema' is reserved compilation-unit metadata and cannot be declared here.",
                    "tsonAsset" => "'tsonAsset' is a compiler intrinsic and cannot be declared or shadowed.",
                    "tsonEncode" => "'tsonEncode' is a compiler intrinsic and cannot be declared or shadowed.",
                    _ => "'TsonEncodeError' is a compiler-owned type and cannot be shadowed.",
                };
                string id = v.Identifier.Text is "tsonEncode" or "TsonEncodeError"
                    ? "COPE-TSON-ENCODE-0001"
                    : "COPE-TSON-ASSET-0001";
                Report(id, message, v.Identifier);
            }
            bool inferCallableReference = v.Type is null
                && v.Initializer is NameExpressionSyntax or GenericFunctionReferenceExpressionSyntax or CallExpressionSyntax or GenericCallExpressionSyntax or NewExpressionSyntax or ArrowExpressionSyntax or CaptureExpressionSyntax or ContributionBindingExpressionSyntax;
            bool inferArrowLocal = v.Type is null && _arrowBodyDepth > 0;
            bool inferCoalesce = v.Type is null && v.Initializer is CoalesceExpressionSyntax;
            bool inferNumericLiteral = v.Type is null && v.Initializer is LiteralExpressionSyntax;
            bool inferObjectLiteral = v.Type is null && v.Initializer is ObjectLiteralExpressionSyntax;
            bool inferWithValue = v.Type is null && v.Initializer is WithExpressionSyntax;
            bool inferRecordValue = inferObjectLiteral || inferWithValue;
            bool inferInitializer = inferCallableReference || inferArrowLocal || inferNumericLiteral || inferRecordValue || inferCoalesce;
            var type = inferInitializer
                ? PrimitiveTypeSymbol.Error
                : BindType(v.Type, v.Identifier, "COPE-TYPE-0002", "variable");
            BoundExpression init;
            if (IsJsonAssetCall(v.Initializer))
            {
                bool isSupportedPosition = !ReferenceEquals(_scope, _global)
                    && v.Keyword.Kind == SyntaxKind.ConstKeyword
                    && v.Type is not null;
                init = BindJsonAsset((CallExpressionSyntax)v.Initializer, type, isSupportedPosition);
            }
            else if (IsTsonAssetCall(v.Initializer))
            {
                bool isSupportedPosition = !ReferenceEquals(_scope, _global)
                    && v.Keyword.Kind == SyntaxKind.ConstKeyword
                    && v.Type is not null;
                init = BindTsonAsset((CallExpressionSyntax)v.Initializer, type, isSupportedPosition);
            }
            else
            {
                init = type == PrimitiveTypeSymbol.Error && !inferInitializer && v.Type is not null
                    ? new BoundErrorExpression()
                    : BindExpression(v.Initializer, inferInitializer ? null : type);
            }
            if (inferInitializer)
            {
                if (inferWithValue && init.Type is not RecordTypeSymbol)
                {
                    Report("COPE-TYPE-0002", $"Missing type annotation for variable '{v.Identifier.Text}'.", v.Identifier);
                    type = PrimitiveTypeSymbol.Error;
                }
                else
                {
                    type = init.Type;
                }
            }
            ValidateRuntimeValueType(type, v.Identifier, "variable");
            string? authoredAliasName = GetAuthoredAliasName(v.Type);
            if (!IsAssignable(type, init.Type))
            {
                ReportTypeMismatch("COPE-TYPE-0001", type, init.Type, v.Identifier, authoredAliasName);
            }
            var varSym = new VariableSymbol(
                v.Identifier.Text,
                type,
                v.Keyword.Kind == SyntaxKind.ConstKeyword,
                authoredAliasName);
            if (!_scope.TryDeclare(varSym)) Report("COPE-BIND-0002", $"Duplicate declaration '{varSym.Name}'.", v.Identifier);
            if (_batchContexts.TryPeek(out BatchBindingContext? batch))
            {
                batch.LocalBindings.Add(varSym);
            }
            return new BoundVariableDeclaration(varSym, init);
        }

        private BoundStatement BindResourceUsing(ResourceUsingDeclarationStatementSyntax declaration)
        {
            BoundExpression initializer = BindExpression(declaration.Initializer);
            if (declaration.AwaitKeyword is not null)
            {
                Report("COPE-CLR-0008", "'await using' is parsed as TypeScript resource management but asynchronous CLR disposal is deferred beyond CTS-CLR-M1.", declaration.AwaitKeyword);
            }

            if (initializer.Type is not ClrTypeSymbol clrType
                || !typeof(IDisposable).IsAssignableFrom(clrType.RuntimeType))
            {
                Report("COPE-CLR-0007", $"Resource 'using' requires a CLR IDisposable value, got '{initializer.Type.Name}'.", declaration.Identifier);
            }

            var variable = new VariableSymbol(declaration.Identifier.Text, initializer.Type, true);
            if (!_scope.TryDeclare(variable))
            {
                Report("COPE-BIND-0002", $"Duplicate declaration '{variable.Name}'.", declaration.Identifier);
            }

            return new BoundResourceUsingDeclaration(variable, initializer);
        }

        private BoundStatement BindCSharpBlock(CSharpBlockStatementSyntax block)
        {
            if (_currentFunction is null)
            {
                Report("COPE-CSHARP-0002", "Inline C# blocks are valid only inside a Copeland function.", block.CSharpKeyword);
                return new BoundCSharpBlockStatement(block.BodyText, GetLineNumber(block.BodyPosition), PrimitiveTypeSymbol.Void, []);
            }

            if (_currentFunction.IsGenerator)
            {
                Report("COPE-GEN-0010", "Inline C# blocks are not supported inside generator bodies.", block.CSharpKeyword);
            }
            if (_currentFunction.IsAsync || ContainsCSharpAwait(block.BodyText))
            {
                Report("COPE-CSHARP-0003", "Inline C# async and await are deferred beyond CTS-CSHARP-BLOCKS-M1.", block.CSharpKeyword);
            }

            IReadOnlyDictionary<string, Symbol> visible = _scope.VisibleSymbols();
            var captureCandidates = visible
                .Where(pair => pair.Value is VariableSymbol or ParameterSymbol)
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            IReadOnlySet<string> names = captureCandidates.Keys.ToHashSet(StringComparer.Ordinal);
            IReadOnlySet<string> referenced = CSharpCaptureAnalyzer.FindReferencedNames(block.BodyText, names);
            IReadOnlySet<string> assigned = CSharpCaptureAnalyzer.FindAssignedNames(block.BodyText, names);
            var captures = new List<BoundCSharpCapture>();
            foreach (string name in referenced.OrderBy(name => name, StringComparer.Ordinal))
            {
                TypeSymbol type = captureCandidates[name] switch
                {
                    VariableSymbol variable => variable.Type,
                    ParameterSymbol parameter => parameter.Type,
                    _ => PrimitiveTypeSymbol.Error,
                };
                if (!IsCSharpProjectable(type))
                {
                    Report("COPE-CSHARP-0004", $"Inline C# cannot capture '{name}' because '{type.Name}' has no CLR projection.", block.CSharpKeyword);
                    continue;
                }

                if (assigned.Contains(name))
                {
                    Report("COPE-CSHARP-0005", $"Inline C# cannot assign to captured Copeland binding '{name}'.", block.CSharpKeyword);
                }

                captures.Add(new BoundCSharpCapture(name, type));
            }

            TypeSymbol result = _currentFunction.ReturnType;
            if (!IsCSharpProjectable(result, allowVoid: true))
            {
                Report("COPE-CSHARP-0006", $"Inline C# cannot return '{result.Name}' because it has no CLR projection.", block.CSharpKeyword);
            }

            return new BoundCSharpBlockStatement(block.BodyText, GetLineNumber(block.BodyPosition), result, captures);
        }

        private int GetLineNumber(int position)
        {
            var line = 1;
            for (var index = 0; index < position && index < _tree.Text.Length; index++)
            {
                if (_tree.Text[index] == '\n') line++;
            }

            return line;
        }

        private static bool ContainsCSharpAwait(string bodyText)
            => CSharpCaptureAnalyzer.FindReferencedNames(bodyText, new HashSet<string>(["await"], StringComparer.Ordinal)).Contains("await");

        private static bool IsCSharpProjectable(TypeSymbol type, bool allowVoid = false)
        {
            if (type == PrimitiveTypeSymbol.Void)
            {
                return allowVoid;
            }

            return type is PrimitiveTypeSymbol or ArrayTypeSymbol or RecordTypeSymbol or ClrTypeSymbol;
        }

        private BoundStatement BindIf(IfStatementSyntax i)
            => new BoundIfStatement(EnsureBoolean(BindExpression(i.Condition), i.IfKeyword), BindStatement(i.ThenStatement), i.ElseStatement is null ? null : BindStatement(i.ElseStatement));

        private BoundStatement BindFor(ForStatementSyntax f)
        {
            var previousScope = _scope;
            _scope = new Scope(previousScope);
            _loopDepth++;
            try
            {
                BoundStatement? initializer = f.Initializer switch
                {
                    VariableDeclarationStatementSyntax v => BindVariable(v),
                    ExpressionSyntax e => new BoundExpressionStatement(BindExpression(e)),
                    _ => null
                };
                var condition = f.Condition is null ? null : EnsureBoolean(BindExpression(f.Condition), f.ForKeyword);
                var increment = f.Increment is null ? null : BindExpression(f.Increment);
                return new BoundForStatement(initializer, condition, increment, BindStatement(f.Body));
            }
            finally
            {
                _loopDepth--;
                _scope = previousScope;
            }
        }

        private BoundStatement BindForOf(ForOfStatementSyntax statement)
        {
            if (statement.Iterable is RangeExpressionSyntax range)
            {
                return BindIntegerRangeLoop(statement, range);
            }
            BoundExpression iterable = BindExpression(statement.Iterable);
            TypeSymbol elementType;
            if (iterable.Type is ArrayTypeSymbol array)
            {
                elementType = array.ElementType;
                iterable = new BoundArrayIterableExpression(iterable, new IterableTypeSymbol(array.ElementType));
            }
            else if (iterable.Type is MutableArrayTypeSymbol mutableArray)
            {
                elementType = mutableArray.ElementType;
                iterable = new BoundMutableArrayIterableExpression(iterable, new IterableTypeSymbol(mutableArray.ElementType));
            }
            else if (iterable.Type is IterableTypeSymbol sequence)
            {
                elementType = sequence.ElementType;
            }
            else if (iterable.Type is TableRowsTypeSymbol rows)
            {
                elementType = rows.TableType.RowType;
            }
            else
            {
                elementType = PrimitiveTypeSymbol.Error;
                Report("COPE-GEN-0008", "The source of 'for...of' must have type Iterable<T> or T[].", statement.OfKeyword);
            }

            Scope previousScope = _scope;
            _scope = new Scope(previousScope);
            _loopDepth++;
            try
            {
                var variable = new VariableSymbol(
                    statement.Identifier.Text,
                    elementType,
                    statement.DeclarationKeyword.Kind == SyntaxKind.ConstKeyword);
                if (!_scope.TryDeclare(variable))
                {
                    Report("COPE-BIND-0002", $"Duplicate declaration '{variable.Name}'.", statement.Identifier);
                }
                return new BoundForOfStatement(variable, iterable, BindStatement(statement.Body));
            }
            finally
            {
                _loopDepth--;
                _scope = previousScope;
            }
        }

        private RequirementSet BindRequirements(TypeParameterSyntax syntax, bool allowRecordSource = false)
        {
            if (syntax.ExtendsKeyword is null)
            {
                return new RequirementSet([], []);
            }
            var interfaces = new List<InterfaceSymbol>();
            var fields = new List<RequirementFieldSymbol>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (syntax.RequirementNames.Count > MaxRequirementInterfacesPerTypeParameter)
            {
                Report("COPE-REQUIREMENT-0009", $"Type parameter '{syntax.Identifier.Text}' exceeds the {MaxRequirementInterfacesPerTypeParameter} requirement-source limit.", syntax.Identifier);
            }
            foreach (var operand in syntax.RequirementNames)
            {
                if (!_interfaces.TryGetValue(operand.Text, out var @interface))
                {
                    TypeSyntax requirementType = syntax.RequirementTypes?.FirstOrDefault(type =>
                        type is GenericTypeSyntax generic && generic.Identifier.Text == operand.Text)
                        ?? new IdentifierTypeSyntax(operand);
                    if (_aliases.ContainsKey(operand.Text))
                    {
                        TypeSymbol target = BindType(requirementType, operand, "COPE-REQUIREMENT-0008", "field requirement");
                        if (target is StructuralObjectTypeSymbol structural)
                        {
                            if (!names.Add(operand.Text))
                            {
                                Report("COPE-REQUIREMENT-0002", $"Requirement '{operand.Text}' is repeated.", operand);
                                continue;
                            }
                            AddRequirementFields(fields, structural.Fields.Select(field =>
                                new RequirementFieldSymbol(field.Name, field.Type, field.Ordinal)), operand);
                            continue;
                        }
                        if (target == PrimitiveTypeSymbol.Error)
                        {
                            continue;
                        }
                    }
                    if (allowRecordSource && _recordTypes.ContainsKey(operand.Text))
                    {
                        TypeSymbol target = BindType(requirementType, operand, "COPE-REQUIREMENT-0008", "field requirement");
                        if (target is RecordTypeSymbol record)
                        {
                            if (!names.Add(operand.Text))
                            {
                                Report("COPE-REQUIREMENT-0002", $"Requirement '{operand.Text}' is repeated.", operand);
                                continue;
                            }
                            AddRequirementFields(fields, record.Fields.Select(field =>
                                new RequirementFieldSymbol(field.Name, field.Type, field.Id.Ordinal)), operand);
                            continue;
                        }
                    }
                    if (_aliases.ContainsKey(operand.Text)
                        || _recordTypes.ContainsKey(operand.Text)
                        || _enumTypes.ContainsKey(operand.Text)
                        || _tableTypes.ContainsKey(operand.Text))
                    {
                        Report("COPE-REQUIREMENT-0008", $"Constraint operand '{operand.Text}' must be an interface or a structural type alias. For nominal data, declare 'type {operand.Text}Shape = {{ ... }}' with the required fields and constrain against that shape.", operand);
                    }
                    else
                    {
                        Report("COPE-REQUIREMENT-0001", $"Unknown interface requirement '{operand.Text}'.", operand);
                    }
                    continue;
                }
                if (!names.Add(@interface.Name))
                {
                    Report("COPE-REQUIREMENT-0002", $"Requirement '{@interface.Name}' is repeated.", operand);
                    continue;
                }
                IReadOnlyList<RequirementFieldSymbol> requiredFields = @interface.Fields;
                TypeSyntax? application = syntax.RequirementTypes?.FirstOrDefault(type => type is GenericTypeSyntax generic && generic.Identifier.Text == operand.Text);
                if (@interface.TypeParameters.Count > 0)
                {
                    var arguments = BindHostArguments(@interface.TypeParameters, application is GenericTypeSyntax generic ? generic.TypeArguments : [], operand);
                    ValidateHostRequirements(@interface.TypeParameters, arguments, operand);
                    var substitutions = HostSubstitutions(@interface.TypeParameters, arguments);
                    requiredFields = @interface.Fields.Select(field => new RequirementFieldSymbol(field.Name, SubstituteType(field.Type, substitutions), field.Ordinal)).ToArray();
                }
                interfaces.Add(@interface);
                AddRequirementFields(fields, requiredFields, operand);
            }
            if (fields.Count > MaxNormalizedRequirementFields)
            {
                Report("COPE-REQUIREMENT-0010", $"Type parameter '{syntax.Identifier.Text}' exceeds the {MaxNormalizedRequirementFields} normalized requirement-field limit.", syntax.Identifier);
            }
            return new RequirementSet(interfaces, fields);
        }

        /// <summary>
        /// Templates and host generics share field normalization and satisfaction.
        /// Artifact templates also retain their existing nominal-record source syntax.
        /// </summary>
        private RequirementSet BindTemplateRequirements(TypeParameterSyntax syntax)
        {
            return BindRequirements(syntax, allowRecordSource: true);
        }

        private void AddRequirementFields(
            List<RequirementFieldSymbol> normalizedFields,
            IEnumerable<RequirementFieldSymbol> additionalFields,
            SyntaxToken operand)
        {
            foreach (RequirementFieldSymbol field in additionalFields)
            {
                RequirementFieldSymbol? existing = normalizedFields.FirstOrDefault(candidate => candidate.Name == field.Name);
                if (existing is null)
                {
                    normalizedFields.Add(new RequirementFieldSymbol(field.Name, field.Type, normalizedFields.Count));
                    continue;
                }
                if (!TypeFacts.AreEquivalent(existing.Type, field.Type))
                {
                    Report(
                        "COPE-REQUIREMENT-0003",
                        $"Requirements conflict on field '{field.Name}': '{existing.Type.Name}' versus '{field.Type.Name}'.",
                        operand);
                }
            }
        }

        private BoundStatement BindWhile(WhileStatementSyntax statement)
        {
            var condition = EnsureBoolean(BindExpression(statement.Condition), statement.WhileKeyword);
            _loopDepth++;
            try
            {
                return new BoundWhileStatement(condition, BindStatement(statement.Body));
            }
            finally
            {
                _loopDepth--;
            }
        }

        private BoundStatement BindBreak(BreakStatementSyntax statement)
        {
            if (_loopDepth == 0)
            {
                Report("COPE-CFLOW-0001", "'break' is valid only inside a loop.", statement.BreakKeyword);
            }

            return new BoundBreakStatement();
        }

        private BoundStatement BindContinue(ContinueStatementSyntax statement)
        {
            if (_loopDepth == 0)
            {
                Report("COPE-CFLOW-0002", "'continue' is valid only inside a loop.", statement.ContinueKeyword);
            }

            return new BoundContinueStatement();
        }

        private BoundStatement BindReturn(ReturnStatementSyntax r)
        {
            if (r.Expression is CollectExpressionSyntax collect && _currentFunction is { IsGenerator: false, IsAsync: false } collector)
            {
                return BindCollect(collect, collector.ReturnType) is { } collected
                    ? new BoundBlockStatement([.. collected.Statements, new BoundReturnStatement(collected.Result)])
                    : new BoundExpressionStatement(new BoundErrorExpression());
            }
            if (_currentFunction?.IsGenerator == true)
            {
                if (r.Expression is not null)
                {
                    Report("COPE-GEN-0005", "Generator functions cannot return a value; use 'return;' or 'yield break;'.", r.ReturnKeyword);
                }
                return new BoundReturnStatement(null);
            }
            var expected = _currentFunction?.ReturnType ?? PrimitiveTypeSymbol.Void;
            if (r.Expression is null)
            {
                if (expected is ResultTypeSymbol result && result.SuccessType == PrimitiveTypeSymbol.Void)
                {
                    return new BoundReturnStatement(new BoundOkExpression(new BoundUnitExpression(), result));
                }

                if (expected != PrimitiveTypeSymbol.Void) Report("COPE-TYPE-0003", $"Type mismatch: expected '{expected.Name}', got 'void'.", r.ReturnKeyword);
                return new BoundReturnStatement(null);
            }
            var expr = BindExpression(r.Expression, expected);
            if (expected == PrimitiveTypeSymbol.Void) Report("COPE-TYPE-0003", "Invalid return expression for void function.", r.ReturnKeyword);
            else if (expected is ResultTypeSymbol result)
            {
                expr = AdaptExactIntegerLiteral(expr, result.SuccessType);
                expr = InjectDirectNominalUnionCase(expr, result.SuccessType);
                if (IsAssignable(result, expr.Type))
                {
                    return new BoundReturnStatement(expr);
                }

                if (IsAssignable(result.SuccessType, expr.Type))
                {
                    return new BoundReturnStatement(new BoundOkExpression(expr, result));
                }

                Report("COPE-TYPE-0003", $"Type mismatch: expected '{result.Name}', got '{expr.Type.Name}'.", r.ReturnKeyword);
            }
            else if (!IsAssignable(expected, expr.Type))
            {
                ReportTypeMismatch(
                    "COPE-TYPE-0003",
                    expected,
                    expr.Type,
                    r.ReturnKeyword,
                    _currentFunction?.AuthoredReturnAliasName);
            }
            return new BoundReturnStatement(expr);
        }

        private BoundStatement BindYield(YieldStatementSyntax statement)
        {
            if (_collectTargets.Count > 0 && ReferenceEquals(_collectTargets.Peek().Owner, _currentFunction))
            {
                var target = _collectTargets.Peek();
                return BindCollectYield(statement, target.List, target.Element);
            }
            if (_currentFunction?.IsGenerator != true)
            {
                Report("COPE-GEN-0003", "'yield' is valid only inside a generator function.", statement.YieldKeyword);
                return new BoundExpressionStatement(new BoundErrorExpression());
            }

            if (statement.BreakKeyword is not null)
            {
                return new BoundReturnStatement(null);
            }

            if (statement.Expression is null)
            {
                Report("COPE-GEN-0004", "A yielded value is required; use 'yield break;' to complete a generator.", statement.YieldKeyword);
                return new BoundYieldStatement(new BoundErrorExpression());
            }

            IterableTypeSymbol sequence = (IterableTypeSymbol)_currentFunction.ReturnType;
            BoundExpression expression = BindExpression(statement.Expression, sequence.ElementType);
            if (statement.StarToken is not null)
            {
                if (expression.Type is not IterableTypeSymbol delegated)
                {
                    Report("COPE-GEN-0009", "The source of 'yield*' must have type Iterable<T>.", statement.StarToken);
                }
                else if (!IsAssignable(sequence.ElementType, delegated.ElementType))
                {
                    ReportTypeMismatch("COPE-GEN-0006", sequence.ElementType, delegated.ElementType, statement.StarToken, null);
                }
                return new BoundYieldStatement(expression, isDelegating: true);
            }

            if (!IsAssignable(sequence.ElementType, expression.Type))
            {
                ReportTypeMismatch("COPE-GEN-0006", sequence.ElementType, expression.Type, statement.YieldKeyword, null);
            }
            return new BoundYieldStatement(expression);
        }

        private BoundExpression BindExpression(ExpressionSyntax s, TypeSymbol? contextualType = null)
        {
            if (contextualType is OptionTypeSymbol optionContext
                && s is not NameExpressionSyntax { IdentifierToken.Text: "None" }
                && s is not CallExpressionSyntax { Target: NameExpressionSyntax { IdentifierToken.Text: "Some" } }
                && s is not MatchExpressionSyntax and not IfExpressionSyntax and not ParenthesizedExpressionSyntax)
            {
                BoundExpression inner = BindExpression(s, optionContext.ValueType);
                return InjectOptionLift(inner, optionContext);
            }

            var expression = s switch
            {
                NameExpressionSyntax { IdentifierToken.Text: "None" } n when contextualType is OptionTypeSymbol option =>
                    new BoundEnumValueExpression(option.NoneCase, []),
                LiteralExpressionSyntax l => BindLiteral(l),
                StaticExpressionSyntax staticExpression => new BoundStaticExpression(
                    staticExpression.StaticKeyword,
                    BindExpression(staticExpression.Expression, contextualType)),
                ReflectExpressionSyntax reflection => BindRuntimeReflection(reflection),
                TemplateExpressionSyntax template => BindTemplate(template),
                NameExpressionSyntax n => BindName(n),
                ParenthesizedExpressionSyntax p => BindExpression(p.Expression, contextualType),
                PropagateExpressionSyntax p => BindPropagate(p),
                UnwrapExpressionSyntax u => BindUnwrap(u),
                TryExceptExpressionSyntax t => BindTryExcept(t, contextualType),
                BatchExpressionSyntax batch => BindBatch(batch),
                CollectExpressionSyntax collect => ReportMisplacedCollect(collect),
                AwaitExpressionSyntax a => BindAwait(a),
                UnaryExpressionSyntax u => BindUnary(u),
                BinaryExpressionSyntax b => BindBinary(b),
                AssignmentExpressionSyntax a => BindAssignment(a),
                CallExpressionSyntax c => BindCall(c, contextualType),
                NewExpressionSyntax n => BindNew(n),
                GenericCallExpressionSyntax c => BindGenericCall(c, contextualType),
                GenericFunctionReferenceExpressionSyntax reference => BindGenericFunctionReference(reference),
                ArrowExpressionSyntax arrow => BindArrow(arrow, contextualType, []),
                CaptureExpressionSyntax capture => BindCapture(capture, contextualType),
                ContributionBindingExpressionSyntax binding => BindContributionBinding(binding),
                ArrayLiteralExpressionSyntax a => BindArray(a, contextualType),
                ObjectLiteralExpressionSyntax o => BindObject(o, contextualType),
                MemberAccessExpressionSyntax m => BindMember(m),
                OptionalMemberAccessExpressionSyntax m => BindOptionalMember(m),
                CoalesceExpressionSyntax c => BindCoalesce(c, contextualType),
                IndexExpressionSyntax i => BindIndex(i),
                WithExpressionSyntax w => BindWith(w),
                IfExpressionSyntax i => BindIfExpression(i, contextualType),
                MatchExpressionSyntax m => BindMatch(m, contextualType),
                TsXmlElementExpressionSyntax element => BindTsXml(element),
                TsXmlFragmentExpressionSyntax fragment => BindTsXml(fragment),
                WhenUtilityExpressionSyntax utility => BindGpuOnlyUtility(utility),
                UnsupportedExpressionSyntax u => BindUnsupportedClassExpression(u),
                _ => new BoundErrorExpression()
            };

            expression = AdaptExactIntegerLiteral(expression, contextualType);
            expression = InjectDirectNominalUnionCase(expression, contextualType);
            return InjectOptionLift(expression, contextualType);
        }

        private BoundExpression BindRuntimeReflection(ReflectExpressionSyntax reflection)
        {
            Report(
                "COPE-REFLECT-0001",
                "Semantic reflection is available only during compile-time evaluation.",
                reflection.ReflectKeyword);
            return new BoundErrorExpression();
        }

        private static BoundExpression InjectOptionLift(BoundExpression expression, TypeSymbol? contextualType)
        {
            if (contextualType is not OptionTypeSymbol option
                || expression.Type is OptionTypeSymbol
                || !IsAssignable(option.ValueType, expression.Type))
            {
                return expression;
            }

            return new BoundEnumValueExpression(option.SomeCase, [expression]);
        }

        private static BoundExpression AdaptExactIntegerLiteral(BoundExpression expression, TypeSymbol? contextualType)
        {
            if (contextualType == PrimitiveTypeSymbol.Long)
            {
                if (expression is BoundLiteralExpression { Value: int integer })
                {
                    return new BoundLiteralExpression((long)integer, PrimitiveTypeSymbol.Long);
                }
                if (expression is BoundUnaryExpression
                    { OperatorKind: SyntaxKind.MinusToken, Operand: BoundLiteralExpression { Value: int magnitude } })
                {
                    return new BoundLiteralExpression(-(long)magnitude, PrimitiveTypeSymbol.Long);
                }
            }
            if (expression is BoundLiteralExpression { Value: int } literal
                && contextualType is not null
                && TypeFacts.IsFloat(contextualType))
            {
                return new BoundLiteralExpression(Convert.ToDouble(literal.Value, System.Globalization.CultureInfo.InvariantCulture), contextualType);
            }

            if (expression is BoundUnaryExpression
                {
                    OperatorKind: SyntaxKind.MinusToken,
                    Operand: BoundLiteralExpression { Value: int } negativeLiteral
                }
                && contextualType is not null
                && TypeFacts.IsFloat(contextualType))
            {
                var adaptedOperand = new BoundLiteralExpression(
                    Convert.ToDouble(negativeLiteral.Value, System.Globalization.CultureInfo.InvariantCulture),
                    contextualType);
                return new BoundUnaryExpression(SyntaxKind.MinusToken, adaptedOperand, contextualType);
            }

            return expression;
        }

        private BoundExpression BindTemplate(TemplateExpressionSyntax template)
        {
            BoundExpression result = new BoundLiteralExpression(string.Empty, PrimitiveTypeSymbol.String);
            foreach (TemplatePartSyntax part in template.Parts)
            {
                BoundExpression next = part switch
                {
                    TemplateTextPartSyntax text => new BoundLiteralExpression(text.Text, PrimitiveTypeSymbol.String),
                    TemplateInterpolationPartSyntax interpolation => BindStringConversion(BindExpression(interpolation.Expression), template.TemplateToken, true),
                    _ => new BoundErrorExpression(),
                };
                result = new BoundBinaryExpression(result, SyntaxKind.PlusToken, next, PrimitiveTypeSymbol.String);
            }
            return result;
        }

        private BoundExpression BindTsXml(TsXmlExpressionSyntax expression)
        {
            if (expression is TsXmlElementExpressionSyntax { NameToken.Text: "Document" } documentRoot
                && _projectTypes.HasFlag(CopelandProjectTypeSet.TextDocuments))
            {
                if (!_textDocumentsByRootStart.TryGetValue(documentRoot.LessToken.Position, out BoundTextDocument? document))
                {
                    Report("COPE-DOC-RENDER-0001", "Canonical document binding is missing for this Document root.", documentRoot.NameToken);
                    return new BoundErrorExpression();
                }
                return BindTextDocument(document, documentRoot);
            }

            if (HasComponentPresentation)
            {
                return expression switch
                {
                    TsXmlElementExpressionSyntax element => BindReactTsXmlElement(element),
                    TsXmlFragmentExpressionSyntax fragment => BindReactTsXmlFragment(fragment),
                    _ => new BoundErrorExpression(),
                };
            }

            SyntaxToken token = expression switch
            {
                TsXmlElementExpressionSyntax element => element.LessToken,
                TsXmlFragmentExpressionSyntax fragment => fragment.LessToken,
                _ => throw new InvalidOperationException("Unknown TS-XML expression."),
            };
            Report(
                "COPE-TSXML-0101",
                "TS-XML syntax requires an enabled project type; select ReactComponents, VueComponents, TextDocuments, or FlowAuthoring in tsconfig.tsx.",
                token);
            return new BoundErrorExpression();
        }

        private BoundExpression BindTextDocument(BoundTextDocument document, TsXmlElementExpressionSyntax root)
        {
            var slots = new List<BoundTextValueSlot>();
            var expectedSlotIds = new HashSet<string>(EnumerateTextSlots(document.Document), StringComparer.Ordinal);
            foreach (TsXmlExpressionChildSyntax expression in EnumerateExpressionChildren(root))
            {
                string slotId = "text-slot-" + expression.OpenBraceToken.Position.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (!expectedSlotIds.Contains(slotId))
                {
                    continue;
                }

                BoundExpression value = BindExpression(expression.Expression, PrimitiveTypeSymbol.String);
                if (value.Type != PrimitiveTypeSymbol.String)
                {
                    Report("COPE-TEXT-0013", "Text value slots accept string values only. Compute an explicit string in ordinary Copeland TS before inserting it into TS-XML.", expression.OpenBraceToken);
                    continue;
                }
                slots.Add(new BoundTextValueSlot(slotId, value));
            }
            return new BoundTextDocumentExpression(document, slots);
        }

        private static IEnumerable<TsXmlExpressionChildSyntax> EnumerateExpressionChildren(TsXmlElementExpressionSyntax element)
        {
            foreach (TsXmlChildSyntax child in element.Children)
            {
                if (child is TsXmlExpressionChildSyntax expression)
                {
                    yield return expression;
                }
                else if (child is TsXmlElementChildSyntax { Element: TsXmlElementExpressionSyntax nested })
                {
                    foreach (TsXmlExpressionChildSyntax nestedExpression in EnumerateExpressionChildren(nested))
                    {
                        yield return nestedExpression;
                    }
                }
            }
        }

        private static IEnumerable<string> EnumerateTextSlots(DocumentMir document)
        {
            foreach (DocumentBlockMir block in document.Blocks)
            {
                foreach (DocumentInlineMir inline in BlockInlines(block))
                {
                    foreach (string slot in InlineSlots(inline)) yield return slot;
                }
            }

            static IEnumerable<DocumentInlineMir> BlockInlines(DocumentBlockMir block) => block switch
            {
                HeadingMir heading => heading.Inlines,
                ParagraphMir paragraph => paragraph.Inlines,
                QuoteMir quote => quote.Inlines,
                CalloutMir callout => callout.Inlines,
                ListMir list => list.Items.SelectMany(item => item.Inlines.Concat(item.ChildBlocks.SelectMany(BlockInlines))),
                _ => [],
            };
            static IEnumerable<string> InlineSlots(DocumentInlineMir inline) => inline switch
            {
                EmbeddedValueMir value => [value.SlotId],
                EmphasisMir emphasis => emphasis.Children.SelectMany(InlineSlots),
                StrongMir strong => strong.Children.SelectMany(InlineSlots),
                LinkMir link => link.Label.SelectMany(InlineSlots),
                _ => [],
            };
        }

        private BoundExpression BindReactTsXmlElement(TsXmlElementExpressionSyntax element)
        {
            if (!TryGetPresentationFactory(out NpmFunctionSymbol createElement))
            {
                Report("COPE-REACT-0001", $"TS-XML requires the bounded '{PresentationFactoryName}' import from the materialized '{PresentationPackage}' package.", element.NameToken);
                return new BoundErrorExpression();
            }

            string elementName = element.NameToken.Text;
            if (elementName == "Document")
            {
                if (!_textDocumentsByRootStart.TryGetValue(element.LessToken.Position, out BoundTextDocument? document))
                {
                    Report("COPE-DOC-RENDER-0001", "Canonical document binding is missing for this Document root.", element.NameToken);
                    return new BoundErrorExpression();
                }
                return BindCanonicalDocument(document, createElement.Name);
            }
            // Text documents are a compiler-owned semantic surface. They lower
            // to ordinary safe HTML elements, but remain distinguishable from
            // arbitrary React components while binding and inspection run.
            bool isTextDocumentElement = IsTextDocumentElement(elementName);
            bool isIntrinsic = elementName.Length > 0 && char.IsLower(elementName[0]) || isTextDocumentElement;
            BoundExpression elementType;
            IReadOnlyList<NpmComponentPropertySymbol> componentProperties;
            if (isIntrinsic)
            {
                if (!isTextDocumentElement && !IsSupportedReactIntrinsic(elementName))
                {
                    Report("COPE-REACT-0002", $"Component TS-XML intrinsic '<{elementName}>' is not supported by the bounded React M0 profile.", element.NameToken);
                }

                elementType = new BoundLiteralExpression(
                    isTextDocumentElement ? TextDocumentDomElement(element) : elementName,
                    PrimitiveTypeSymbol.String);
                componentProperties = [];
            }
            else if (TryResolveReactComponent(elementName, element.NameToken, out BoundExpression? resolvedComponent, out IReadOnlyList<NpmComponentPropertySymbol>? resolvedProperties))
            {
                elementType = resolvedComponent!;
                componentProperties = resolvedProperties!;
            }
            else
            {
                elementType = new BoundErrorExpression();
                componentProperties = [];
            }

            var properties = new List<BoundReactProperty>();
            var seenProperties = new HashSet<string>(StringComparer.Ordinal);
            foreach (TsXmlAttributeSyntax attribute in element.Attributes)
            {
                string propertyName = attribute.NameToken.Text;
                if (!seenProperties.Add(propertyName))
                {
                    Report("COPE-REACT-0012", $"Component TS-XML property '{propertyName}' is specified more than once on '<{elementName}>'.", attribute.NameToken);
                    continue;
                }

                // Semantic text roles are compiler metadata, not ARIA role
                // names. The DOM element chosen above carries the accessible
                // native semantics without emitting an invalid role value.
                if (isTextDocumentElement && propertyName == "role")
                {
                    continue;
                }

                NpmComponentPropertySymbol? componentProperty = componentProperties.FirstOrDefault(property => property.Name == propertyName);
                if (!isIntrinsic && componentProperty is null)
                {
                    Report("COPE-REACT-0013", $"Component '<{elementName}>' has no contracted property '{propertyName}'.", attribute.NameToken);
                    continue;
                }

                if (attribute.ExpressionValue is null && attribute.StringValueToken is null)
                {
                    Report("COPE-REACT-0004", $"Component TS-XML property '{propertyName}' requires a value.", attribute.NameToken);
                    continue;
                }

                if (isIntrinsic && propertyName is "onChange" or "onInput")
                {
                    ReportRepair(
                        "COPE-REACT-0017",
                        $"Native '{propertyName}' event objects are outside the current intrinsic contract. Use a contracted Input component with onValueChange: (string) => void, or an explicit typed browser adapter.",
                        attribute.NameToken,
                        "a contracted Input component with onValueChange: (string) => void",
                        "unsupported-capability");
                    continue;
                }

                TypeSymbol expectedType = componentProperty?.Type
                    ?? (propertyName == "onClick" ? new CallableTypeSymbol([], PrimitiveTypeSymbol.Void) : PrimitiveTypeSymbol.String);
                BoundExpression value = attribute.ExpressionValue is not null
                    ? BindExpression(attribute.ExpressionValue, expectedType)
                    : new BoundLiteralExpression(attribute.StringValueToken!.Value, PrimitiveTypeSymbol.String);
                bool isIntegerIntrinsic = isIntrinsic
                    && propertyName is "key" or "tabIndex"
                    && value.Type == PrimitiveTypeSymbol.Int;
                if (!isIntegerIntrinsic && !IsAssignable(expectedType, value.Type))
                {
                    ReportTypeMismatch("COPE-REACT-0014", expectedType, value.Type, attribute.NameToken);
                }

                properties.Add(new BoundReactProperty(propertyName, value));
            }

            if (!isIntrinsic)
            {
                foreach (NpmComponentPropertySymbol required in componentProperties.Where(property => property.IsRequired))
                {
                    if (!seenProperties.Contains(required.Name) && !(required.Name == "children" && element.Children.Count > 0))
                    {
                        Report("COPE-REACT-0015", $"Component '<{elementName}>' is missing required property '{required.Name}'.", element.NameToken);
                    }
                }
                bool acceptsChildren = componentProperties.Any(property => property.Name == "children");
                if (UsesDefaultSlots)
                {
                    acceptsChildren = elementType switch
                    {
                        BoundNpmComponentValueExpression component => component.Component.DefaultSlot,
                        BoundNpmComponentMemberExpression component => component.Component.DefaultSlot,
                        _ => false,
                    };
                }
                if (element.Children.Count > 0 && !acceptsChildren)
                {
                    Report("COPE-REACT-0016", $"Component '<{elementName}>' does not accept children in its selected contract.", element.NameToken);
                }
            }

            IReadOnlyList<BoundExpression> children = BindReactChildren(element.Children);
            return new BoundReactElementExpression(createElement.Name, elementType, isIntrinsic, properties, children, PresentationNodeType);
        }

        private BoundExpression BindCanonicalDocument(BoundTextDocument document, string createElementBinding)
        {
            IReadOnlyList<BoundExpression> children = document.Document.Blocks
                .Select(block => BindDocumentBlock(block, document.Presentation, createElementBinding))
                .ToArray();
            return DocumentElement("div", document.Presentation.DocumentClassName, children, createElementBinding);
        }

        private BoundExpression BindDocumentBlock(
            DocumentBlockMir block,
            TextPresentationBinding presentation,
            string createElementBinding)
        {
            string? className = presentation.NodePresentations.GetValueOrDefault(block.Metadata.NodeId)?.ClassName;
            return block switch
            {
                HeadingMir heading => DocumentElement(
                    heading.Metadata.Role == "HeroHeading" ? "h1" : "h2",
                    className,
                    BindDocumentInlines(heading.Inlines, presentation, createElementBinding),
                    createElementBinding),
                ParagraphMir paragraph => DocumentElement("p", className, BindDocumentInlines(paragraph.Inlines, presentation, createElementBinding), createElementBinding),
                QuoteMir quote => DocumentElement("blockquote", className, BindDocumentInlines(quote.Inlines, presentation, createElementBinding), createElementBinding),
                CalloutMir callout => DocumentElement("aside", className, BindDocumentInlines(callout.Inlines, presentation, createElementBinding), createElementBinding),
                CodeBlockMir code => DocumentElement("pre", className, [DocumentElement("code", null, [new BoundLiteralExpression(code.Text, PrimitiveTypeSymbol.String)], createElementBinding)], createElementBinding),
                BreakMir => DocumentElement("br", className, [], createElementBinding),
                ThematicBreakMir => DocumentElement("hr", className, [], createElementBinding),
                ListMir list => DocumentElement("ul", className, list.Items.Select(item => BindDocumentListItem(item, presentation, createElementBinding)).ToArray(), createElementBinding),
                _ => UnsupportedDocumentNode(block, createElementBinding),
            };
        }

        private BoundExpression BindDocumentListItem(ListItemMir item, TextPresentationBinding presentation, string createElementBinding)
        {
            string? className = presentation.NodePresentations.GetValueOrDefault(item.Metadata.NodeId)?.ClassName;
            var children = new List<BoundExpression>();
            children.AddRange(BindDocumentInlines(item.Inlines, presentation, createElementBinding));
            children.AddRange(item.ChildBlocks.Select(block => BindDocumentBlock(block, presentation, createElementBinding)));
            return DocumentElement("li", className, children, createElementBinding);
        }

        private IReadOnlyList<BoundExpression> BindDocumentInlines(
            IReadOnlyList<DocumentInlineMir> inlines,
            TextPresentationBinding presentation,
            string createElementBinding)
            => inlines.Select(inline => BindDocumentInline(inline, presentation, createElementBinding)).ToArray();

        private BoundExpression BindDocumentInline(DocumentInlineMir inline, TextPresentationBinding presentation, string createElementBinding)
        {
            string? className = presentation.NodePresentations.GetValueOrDefault(inline.Metadata.NodeId)?.ClassName;
            return inline switch
            {
                TextMir text => new BoundLiteralExpression(text.Text, PrimitiveTypeSymbol.String),
                CodeSpanMir code => DocumentElement("code", className, [new BoundLiteralExpression(code.Text, PrimitiveTypeSymbol.String)], createElementBinding),
                StrongMir strong => DocumentElement("strong", className, BindDocumentInlines(strong.Children, presentation, createElementBinding), createElementBinding),
                EmphasisMir emphasis => DocumentElement("em", className, BindDocumentInlines(emphasis.Children, presentation, createElementBinding), createElementBinding),
                LinkMir link => DocumentElement("a", className, BindDocumentInlines(link.Label, presentation, createElementBinding), createElementBinding, link.Target),
                _ => UnsupportedDocumentNode(inline, createElementBinding),
            };
        }

        private BoundExpression UnsupportedDocumentNode(object node, string createElementBinding)
        {
            Report("COPE-DOC-RENDER-0002", $"React renderer does not support canonical document node '{node.GetType().Name}'.", FirstToken(_tree.Root));
            return DocumentElement("span", null, [], createElementBinding);
        }

        private BoundExpression DocumentElement(
            string name,
            string? className,
            IReadOnlyList<BoundExpression> children,
            string createElementBinding,
            string? href = null)
        {
            var properties = new List<BoundReactProperty>();
            if (!string.IsNullOrWhiteSpace(className))
            {
                properties.Add(new BoundReactProperty("className", new BoundLiteralExpression(className, PrimitiveTypeSymbol.String)));
            }
            if (href is not null)
            {
                properties.Add(new BoundReactProperty("href", new BoundLiteralExpression(href, PrimitiveTypeSymbol.String)));
            }
            return new BoundReactElementExpression(
                createElementBinding,
                new BoundLiteralExpression(name, PrimitiveTypeSymbol.String),
                true,
                properties,
                children,
                PresentationNodeType);
        }

        private bool TryResolveReactComponent(string elementName, SyntaxToken anchor, out BoundExpression? component, out IReadOnlyList<NpmComponentPropertySymbol>? properties)
        {
            component = null;
            properties = null;
            string[] parts = elementName.Split('.');
            if (parts.Length == 1 && _scope.TryLookup(parts[0], out Symbol? direct) && direct is NpmComponentSymbol directComponent)
            {
                if (!ValidateComponentRenderer(directComponent, anchor)) return false;
                if (!directComponent.IsAvailableToJavaScript)
                {
                    Report("COPE-REACT-0017", $"React component '{elementName}' is unavailable for the JavaScript target.", anchor);
                    return false;
                }

                component = new BoundNpmComponentValueExpression(directComponent);
                properties = directComponent.Properties;
                return true;
            }

            if (parts.Length == 2
                && _scope.TryLookup(parts[0], out Symbol? namespaceSymbol)
                && namespaceSymbol is NpmComponentSymbol namespaceComponent)
            {
                if (!ValidateComponentRenderer(namespaceComponent, anchor)) return false;
                NpmComponentMemberSymbol? member = namespaceComponent.Members.SingleOrDefault(candidate => candidate.Name == parts[1]);
                if (member is null)
                {
                    Report("COPE-REACT-0010", $"Component namespace '{parts[0]}' has no contracted member '{parts[1]}'.", anchor);
                    return false;
                }
                if (!member.IsAvailableToJavaScript)
                {
                    Report("COPE-REACT-0017", $"React component '{elementName}' is unavailable for the JavaScript target.", anchor);
                    return false;
                }

                component = new BoundNpmComponentMemberExpression(member);
                properties = member.Properties;
                return true;
            }

            Report("COPE-REACT-0008", $"Unknown component '<{elementName}>'. Import a selected component contract before using it in TS-XML.", anchor);
            return false;
        }

        private BoundExpression BindReactTsXmlFragment(TsXmlFragmentExpressionSyntax fragment)
        {
            Report("COPE-REACT-0006", "Component TS-XML fragments are outside the bounded React M0 profile.", fragment.LessToken);
            return new BoundErrorExpression();
        }

        private IReadOnlyList<BoundExpression> BindReactChildren(IReadOnlyList<TsXmlChildSyntax> children)
        {
            var result = new List<BoundExpression>();
            foreach (TsXmlChildSyntax child in children)
            {
                switch (child)
                {
                    case TsXmlTextSyntax text:
                        string normalizedText = NormalizeReactChildText(text.TextToken.Text);
                        if (normalizedText.Length > 0)
                        {
                            result.Add(new BoundLiteralExpression(normalizedText, PrimitiveTypeSymbol.String));
                        }
                        break;
                    case TsXmlExpressionChildSyntax expression:
                    {
                        BoundExpression value = BindExpression(expression.Expression);
                        if (!IsReactChild(value.Type))
                        {
                            Report("COPE-REACT-0007", $"Component TS-XML child expressions must be string, numeric, {PresentationNodeType.Name}, or {PresentationNodeType.Name}[] values; got '{value.Type.Name}'.", expression.OpenBraceToken);
                        }
                        result.Add(value);
                        break;
                    }
                    case TsXmlElementChildSyntax nested:
                        result.Add(BindTsXml(nested.Element));
                        break;
                }
            }
            return result;
        }

        private static string NormalizeReactChildText(string text)
        {
            string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
            var normalized = new System.Text.StringBuilder();
            for (int index = 0; index < lines.Length; index++)
            {
                string line = lines[index].Replace('\t', ' ');
                if (index > 0)
                {
                    line = line.TrimStart(' ');
                }
                if (index < lines.Length - 1)
                {
                    line = line.TrimEnd(' ');
                }
                if (line.Length == 0)
                {
                    continue;
                }
                if (normalized.Length > 0)
                {
                    normalized.Append(' ');
                }
                normalized.Append(line);
            }
            return normalized.ToString();
        }

        private IReadOnlyList<BoundExpression> BindTextDocumentChildren(IReadOnlyList<TsXmlChildSyntax> children, string createElementBinding)
        {
            var result = new List<BoundExpression>();
            foreach (TsXmlChildSyntax child in children)
            {
                if (child is TsXmlTextSyntax text && !string.IsNullOrWhiteSpace(text.TextToken.Text))
                {
                    result.AddRange(BindInlineMarkdown(text.TextToken.Text.Trim(), text.TextToken, createElementBinding));
                    continue;
                }
                if (child is TsXmlExpressionChildSyntax expression)
                {
                    BoundExpression value = BindExpression(expression.Expression);
                    if (IsReactChild(value.Type)) result.Add(value);
                    else Report("COPE-TEXT-0012", "Text interpolation must be a string, number, or safe React text value.", expression.OpenBraceToken);
                    continue;
                }
                SyntaxToken invalidAnchor = child is TsXmlElementChildSyntax { Element: TsXmlElementExpressionSyntax element }
                    ? element.NameToken
                    : throw new InvalidOperationException("Unexpected TS-XML child kind.");
                Report("COPE-TEXT-0002", "Inline text blocks accept text and typed interpolation only.", invalidAnchor);
            }
            return result;
        }

        private IReadOnlyList<BoundExpression> BindInlineMarkdown(string text, SyntaxToken anchor, string createElementBinding)
        {
            var result = new List<BoundExpression>();
            var plain = new System.Text.StringBuilder();
            int cursor = 0;
            void FlushPlain()
            {
                if (plain.Length == 0) return;
                result.Add(new BoundLiteralExpression(plain.ToString(), PrimitiveTypeSymbol.String));
                plain.Clear();
            }
            BoundExpression Element(string name, IReadOnlyList<BoundExpression> children, IReadOnlyList<BoundReactProperty>? properties = null)
                => new BoundReactElementExpression(
                    createElementBinding,
                    new BoundLiteralExpression(name, PrimitiveTypeSymbol.String),
                    true,
                    properties ?? [],
                    children,
                    PresentationNodeType);

            while (cursor < text.Length)
            {
                if (text[cursor] == '\\' && cursor + 1 < text.Length && "*`[]()\\".Contains(text[cursor + 1]))
                {
                    plain.Append(text[cursor + 1]);
                    cursor += 2;
                    continue;
                }
                if (text.AsSpan(cursor).StartsWith("**", StringComparison.Ordinal))
                {
                    int close = text.IndexOf("**", cursor + 2, StringComparison.Ordinal);
                    if (close > cursor + 2)
                    {
                        FlushPlain();
                        result.Add(Element("strong", [new BoundLiteralExpression(text[(cursor + 2)..close], PrimitiveTypeSymbol.String)]));
                        cursor = close + 2;
                        continue;
                    }
                    Report("COPE-TEXT-0005", "Malformed inline emphasis; treating marker as text.", anchor);
                }
                if (text[cursor] == '*')
                {
                    int close = text.IndexOf('*', cursor + 1);
                    if (close > cursor + 1)
                    {
                        FlushPlain();
                        result.Add(Element("em", [new BoundLiteralExpression(text[(cursor + 1)..close], PrimitiveTypeSymbol.String)]));
                        cursor = close + 1;
                        continue;
                    }
                }
                if (text[cursor] == '`')
                {
                    int close = text.IndexOf('`', cursor + 1);
                    if (close > cursor)
                    {
                        FlushPlain();
                        result.Add(Element("code", [new BoundLiteralExpression(text[(cursor + 1)..close], PrimitiveTypeSymbol.String)]));
                        cursor = close + 1;
                        continue;
                    }
                    Report("COPE-TEXT-0006", "Unclosed inline code; treating marker as text.", anchor);
                }
                if (text[cursor] == '[')
                {
                    int closeLabel = text.IndexOf("](", cursor + 1, StringComparison.Ordinal);
                    int closeTarget = closeLabel < 0 ? -1 : text.IndexOf(')', closeLabel + 2);
                    if (closeLabel > cursor + 1 && closeTarget > closeLabel + 2)
                    {
                        string target = text[(closeLabel + 2)..closeTarget];
                        if (IsSafeTextLinkTarget(target))
                        {
                            FlushPlain();
                            result.Add(Element("a", [new BoundLiteralExpression(text[(cursor + 1)..closeLabel], PrimitiveTypeSymbol.String)], [new BoundReactProperty("href", new BoundLiteralExpression(target, PrimitiveTypeSymbol.String))]));
                            cursor = closeTarget + 1;
                            continue;
                        }
                        Report("COPE-TEXT-0008", "Unsafe link target; treating markup as text.", anchor);
                    }
                    else Report("COPE-TEXT-0007", "Malformed inline link; treating marker as text.", anchor);
                }
                plain.Append(text[cursor]);
                cursor += 1;
            }
            FlushPlain();
            return result;
        }

        private static bool IsInlineTextDocumentBlock(string name)
            => name is "Heading" or "Paragraph" or "Quote" or "Callout";

        private static bool IsSafeTextLinkTarget(string target)
            => target.StartsWith("/", StringComparison.Ordinal)
                || target.StartsWith("#", StringComparison.Ordinal)
                || Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" or "mailto";

        private static bool IsSupportedReactIntrinsic(string name)
            => name is "a"
                or "article"
                or "aside"
                or "br"
                or "button"
                or "label"
                or "ul"
                or "li"
                or "code"
                or "div"
                or "footer"
                or "h1"
                or "h2"
                or "h3"
                or "header"
                or "i"
                or "input"
                or "main"
                or "nav"
                or "p"
                or "pre"
                or "section"
                or "small"
                or "span"
                or "strong"
                or "table"
                or "thead"
                or "tbody"
                or "tfoot"
                or "tr"
                or "th"
                or "td"
                or "caption"
                || IsCustomElementName(name);

        private static bool IsCustomElementName(string name)
            => name.Contains('-', StringComparison.Ordinal)
                && name.All(character => char.IsLower(character) || char.IsDigit(character) || character == '-');

        private static bool IsTextDocumentElement(string name)
            => name is "Text"
                or "Document";

        private static string TextDocumentDomElement(TsXmlElementExpressionSyntax element)
            => element.NameToken.Text switch
            {
                "Text" or "Document" => "div",
                _ => "div",
            };

        private bool IsReactChild(TypeSymbol type)
            => type == PrimitiveTypeSymbol.String
                || TypeFacts.IsNumeric(type)
                || type == PresentationNodeType
                || type is ArrayTypeSymbol array && array.ElementType == PresentationNodeType;

        private BoundExpression BindAwait(AwaitExpressionSyntax awaitExpression)
        {
            BoundExpression operand = BindExpression(awaitExpression.Operand);
            if (_currentFunction?.IsGenerator == true)
            {
                Report("COPE-GEN-0007", "'await' is not supported inside a synchronous generator.", awaitExpression.AwaitKeyword);
                return new BoundErrorExpression();
            }
            if (_currentFunction?.IsAsync != true)
            {
                Report("COPE-ASYNC-0001", "'await' is valid only inside an async function.", awaitExpression.AwaitKeyword);
                return new BoundErrorExpression();
            }

            if (operand.Type is not AsyncTypeSymbol asyncType)
            {
                Report("COPE-ASYNC-0002", $"'await' requires Async<T>, got '{operand.Type.Name}'.", awaitExpression.AwaitKeyword);
                return new BoundErrorExpression();
            }

            return new BoundAwaitExpression(operand, asyncType.EventualType);
        }

        private BoundExpression BindGpuOnlyUtility(WhenUtilityExpressionSyntax expression)
        {
            Report("COPE-UTILITY-PROFILE-0001", "One-shot when utility requires a compute or graphics GPU profile.", expression.WhenToken);
            return new BoundErrorExpression();
        }

        private BoundExpression BindUnsupportedClassExpression(UnsupportedExpressionSyntax expression)
        {
            string message = expression.Token.Text switch
            {
                "new" => "'new' is not supported. Class construction is the pure call 'Person(...)'.",
                "this" => "'this' is not supported. Class operations declare ordinary explicit parameters.",
                "super" => "'super' is not supported because Copeland classes have no inheritance.",
                _ => "Unsupported class expression.",
            };
            Report("COPE-CLASS-0014", message, expression.Token);
            return new BoundErrorExpression();
        }

        private static BoundExpression InjectDirectNominalUnionCase(BoundExpression expression, TypeSymbol? contextualType)
        {
            if (contextualType is not EnumTypeSymbol { UnionProvenance: not null } unionType
                || expression.Type is not RecordTypeSymbol recordType)
            {
                return expression;
            }

            EnumCaseSymbol? matchingCase = unionType.Cases.FirstOrDefault(@case =>
                @case.PayloadFields.Count == 1
                && ReferenceEquals(@case.PayloadFields[0].Type, recordType));
            return matchingCase is null
                ? expression
                : new BoundEnumValueExpression(matchingCase, [expression]);
        }


        private BoundExpression BindIfExpression(IfExpressionSyntax ifExpression, TypeSymbol? contextualType)
        {
            var condition = BindExpression(ifExpression.Condition);
            if (condition.Type != PrimitiveTypeSymbol.Boolean)
                Report("COPE-TYPE-0017", $"If expression condition must be 'boolean', got '{condition.Type.Name}'.", ifExpression.IfKeyword);

            var thenExpression = BindExpression(ifExpression.ThenExpression, contextualType);
            var elseExpression = BindExpression(ifExpression.ElseExpression, contextualType);

            if (!TypeFacts.AreEquivalent(thenExpression.Type, elseExpression.Type))
            {
                Report("COPE-TYPE-0018", $"If expression branch type mismatch: expected '{thenExpression.Type.Name}', got '{elseExpression.Type.Name}'.", ifExpression.ElseKeyword);
                return new BoundErrorExpression();
            }

            return new BoundIfExpression(condition, thenExpression, elseExpression, thenExpression.Type);
        }

        private BoundExpression BindName(NameExpressionSyntax n)
        {
            if (_bindingLayoutValues && !_scope.TryLookup(n.IdentifierToken.Text, out _)
                && TryBindLayoutConstant(n.IdentifierToken, out BoundExpression? constant))
            {
                return constant!;
            }
            if (_activeTypeParameters?.TryGetValue(n.IdentifierToken.Text, out var staticParameter) == true && staticParameter.StaticType is not null)
            {
                return new BoundGenericStaticExpression(staticParameter.Type, staticParameter.StaticType);
            }
            if (n.IdentifierToken.Text == "tsonAsset")
            {
                Report("COPE-TSON-ASSET-0001", "'tsonAsset' is a compiler intrinsic and cannot be used as a value.", n.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (n.IdentifierToken.Text == "tsonEncode")
            {
                Report("COPE-TSON-ENCODE-0001", "'tsonEncode' is a compiler intrinsic and cannot be used as a value.", n.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (JsonIntrinsicNames.Contains(n.IdentifierToken.Text))
            {
                Report("COPE-JSON-0004", $"'{n.IdentifierToken.Text}' is a compiler intrinsic and cannot be used as a value.", n.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (!_scope.TryLookup(n.IdentifierToken.Text, out var symbol) || symbol is null)
            {
                if (n.IdentifierToken.Text == "undefined")
                {
                    ReportRepair("COPE-PROFILE-0011", "undefined has no Copeland runtime meaning. Use Option<T> with Some(value) or None.", n.IdentifierToken, "Option<T> with Some(value) or None");
                    return new BoundErrorExpression();
                }

                if (_aliases.ContainsKey(n.IdentifierToken.Text))
                {
                    Report(
                        "COPE-ALIAS-0006",
                        $"Type alias '{n.IdentifierToken.Text}' cannot be used as a runtime value or constructor.",
                        n.IdentifierToken);
                    return new BoundErrorExpression();
                }

                Report("COPE-BIND-0001", $"Undefined name '{n.IdentifierToken.Text}'.", n.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (symbol is VariableSymbol localRange && _arrayRanges.ContainsKey(localRange))
            {
                Report("COPE-RANGE-0006", "Array ranges are local views. Use indexed access or .length in the owning function.", n.IdentifierToken);
                return new BoundErrorExpression();
            }
            RecordBatchCapture(symbol);
            RecordComponentPresentationCapture(symbol);
            return symbol switch
            {
                ContributionStreamSymbol stream => CreateDirectCall(stream.Accessor, [], n.IdentifierToken),
                ClassValueSymbol classValue => ReportClassValueUse(classValue, n.IdentifierToken),
                VariableSymbol v when v.Type is TableTypeSymbol table && _tableSingletonVariables.Contains(v) => new BoundTableReferenceExpression(table),
                VariableSymbol v => new BoundVariableExpression(v),
                ParameterSymbol p => new BoundVariableExpression(new VariableSymbol(p.Name, p.Type, true)),
                FunctionSymbol function when Copeland.TS.Mir.MirNativeOperations.IsPortableHostOperation(function.NativeOperation)
                    => ReportPortableHostFunctionValue(n),
                FunctionSymbol function when function.IsGeneric => ReportOpenGenericFunctionValue(n),
                FunctionSymbol function => new BoundFunctionReferenceExpression(function),
                NpmFunctionSymbol => ReportNpmFunctionValue(n),
                NpmComponentSymbol component => new BoundNpmComponentValueExpression(component),
                JavaScriptHostFunctionSymbol => ReportJavaScriptHostFunctionValue(n),
                _ => new BoundErrorExpression()
            };
        }

        private void RecordComponentPresentationCapture(Symbol symbol)
        {
            if (_componentCaptureContexts.Count == 0 || symbol is not VariableSymbol and not ParameterSymbol)
            {
                return;
            }

            ComponentCaptureContext context = _componentCaptureContexts.Peek();
            if (context.Captures.ContainsKey(symbol))
            {
                return;
            }

            ComponentCaptureKind kind = symbol switch
            {
                ParameterSymbol => ComponentCaptureKind.Parameter,
                VariableSymbol { IsReadOnly: true } when ReferenceEquals(_scope, _global) => ComponentCaptureKind.ModuleConstant,
                VariableSymbol { IsReadOnly: true } => ComponentCaptureKind.ImmutableLocal,
                VariableSymbol => ComponentCaptureKind.ImmutableLocal,
                _ => throw new InvalidOperationException("Unreachable component capture kind."),
            };
            if (symbol is VariableSymbol { IsReadOnly: false })
            {
                Report("COPE-COMPONENT-CAPSULE-0003", $"Component-local presentation captures mutable local '{symbol.Name}'. Lexical component presentation may capture only immutable values in M1.", AnchorTokenForSymbol(symbol));
            }

            string owner = _currentFunction?.StableIdentity ?? "<component>";
            context.Captures.Add(symbol, new BoundComponentCapture(symbol, symbol is VariableSymbol variable ? variable.Type : ((ParameterSymbol)symbol).Type, kind, owner + "::capture::" + symbol.Name));
        }

        private SyntaxToken AnchorTokenForSymbol(Symbol symbol)
            => _tree.Tokens.FirstOrDefault(token => string.Equals(token.Text, symbol.Name, StringComparison.Ordinal))
                ?? new SyntaxToken(SyntaxKind.IdentifierToken, 0, symbol.Name, null);

        private static bool IsBatchPrefixStatement(StatementSyntax statement)
            => statement switch
            {
                VariableDeclarationStatementSyntax or ExpressionStatementSyntax => true,
                BlockStatementSyntax block => block.Statements.All(IsBatchPrefixStatement),
                IfStatementSyntax conditional => IsBatchPrefixStatement(conditional.ThenStatement)
                    && (conditional.ElseStatement is null || IsBatchPrefixStatement(conditional.ElseStatement)),
                _ => false,
            };

        private static BatchExpressionSyntax NormalizeBatchReturns(BatchExpressionSyntax batch)
        {
            ReturnStatementSyntax? SingleReturn(StatementSyntax? statement)
                => statement switch
                {
                    ReturnStatementSyntax returned when returned.Expression is not null => returned,
                    BlockStatementSyntax { Statements.Count: 1 } block => SingleReturn(block.Statements[0]),
                    _ => null,
                };
            var statements = batch.Body.Statements.ToList();
            if (statements.Count == 0)
            {
                return batch;
            }
            int branchIndex = statements.Count - 1;
            ReturnStatementSyntax? fallback = null;
            if (statements[^1] is ReturnStatementSyntax returned && statements.Count > 1)
            {
                fallback = returned;
                branchIndex--;
            }
            if (statements[branchIndex] is not IfStatementSyntax branch)
            {
                return batch;
            }
            ReturnStatementSyntax? thenReturn = SingleReturn(branch.ThenStatement);
            ReturnStatementSyntax? elseReturn = SingleReturn(branch.ElseStatement);
            if (branch.ElseStatement is null)
            {
                elseReturn = fallback;
            }
            if (thenReturn?.Expression is null || elseReturn?.Expression is null)
            {
                return batch;
            }
            var conditional = new IfExpressionSyntax(branch.IfKeyword, branch.Condition,
                batch.Body.OpenBraceToken, thenReturn.Expression, batch.Body.CloseBraceToken,
                branch.ElseKeyword ?? branch.IfKeyword, batch.Body.OpenBraceToken, elseReturn.Expression, batch.Body.CloseBraceToken);
            statements.RemoveRange(branchIndex, statements.Count - branchIndex);
            statements.Add(thenReturn with { Expression = conditional });
            return batch with { Body = batch.Body with { Statements = statements } };
        }

        private BoundExpression BindBatch(BatchExpressionSyntax batch)
        {
            batch = NormalizeBatchReturns(batch);

            BoundExpression input = BindExpression(batch.Input);
            if (input.Type is not ArrayTypeSymbol inputArray)
            {
                Report("COPE-BATCH-0002", $"Batch input must be a supported array, got '{input.Type.Name}'.", batch.BatchKeyword);
                return new BoundErrorExpression();
            }

            if (!IsBatchPortableType(inputArray.ElementType))
            {
                Report("COPE-BATCH-0003", $"Batch element type '{inputArray.ElementType.Name}' is not supported. Batch accepts primitive, string, and immutable record elements.", batch.BatchKeyword);
            }

            if (_batchContexts.Count != 0)
            {
                Report("COPE-BATCH-0011", "Nested batch expressions are not supported in CTS-BATCH-M1.", batch.BatchKeyword);
                return new BoundErrorExpression();
            }

            if (batch.Body.Statements.Count == 0 || batch.Body.Statements[^1] is not ReturnStatementSyntax finalReturn || finalReturn.Expression is null)
            {
                Report("COPE-BATCH-0004", "A batch body must end with exactly one value-producing 'return' statement.", batch.Body.OpenBraceToken);
                return new BoundErrorExpression();
            }

            foreach (StatementSyntax statement in batch.Body.Statements.Take(batch.Body.Statements.Count - 1))
            {
                if (!IsBatchPrefixStatement(statement))
                {
                    SyntaxToken anchor = statement is IfStatementSyntax conditional ? conditional.IfKeyword : batch.Body.OpenBraceToken;
                    ReportRepair("COPE-BATCH-0010", "This batch branch cannot return early or contain loops. Use return if (condition) { value } else { otherValue }, or call a pure helper function.", anchor,
                        "return if (condition) { value } else { otherValue };" );
                    return new BoundErrorExpression();
                }
            }

            Scope previousScope = _scope;
            var context = new BatchBindingContext { Anchor = batch.BatchKeyword };
            var item = new VariableSymbol(batch.ItemIdentifier.Text, inputArray.ElementType, true);
            _scope = new Scope(previousScope);
            if (!_scope.TryDeclare(item))
            {
                Report("COPE-BATCH-0005", $"Batch item binding '{item.Name}' conflicts with an item-local declaration.", batch.ItemIdentifier);
            }
            context.LocalBindings.Add(item);
            _batchContexts.Push(context);
            try
            {
                var prefix = new List<BoundStatement>();
                foreach (StatementSyntax statement in batch.Body.Statements.Take(batch.Body.Statements.Count - 1))
                {
                    if (statement is CSharpBlockStatementSyntax)
                    {
                        Report("COPE-BATCH-0009", "Inline C# blocks are not supported inside batch bodies.", batch.BatchKeyword);
                    }
                    prefix.Add(BindStatement(statement));
                }

                BoundExpression value = BindExpression(finalReturn.Expression);
                ValidateBatchBodyEffects(value, batch.BatchKeyword);
                foreach (BoundStatement statement in prefix)
                {
                    ValidateBatchStatementEffects(statement, batch.BatchKeyword);
                }

                if (!IsBatchPortableType(value.Type))
                {
                    Report("COPE-BATCH-0006", $"Batch result type '{value.Type.Name}' is not supported.", finalReturn.ReturnKeyword);
                }

                return new BoundBatchExpression(input, item, new BoundValueBlock(prefix, value), new ArrayTypeSymbol(value.Type));
            }
            finally
            {
                _batchContexts.Pop();
                _scope = previousScope;
            }
        }

        private void RecordBatchCapture(Symbol symbol)
        {
            if (!_batchContexts.TryPeek(out BatchBindingContext? batch)
                || symbol is not VariableSymbol and not ParameterSymbol
                || batch.LocalBindings.Contains(symbol)
                || !batch.Captures.Add(symbol))
            {
                return;
            }

            TypeSymbol type = symbol is VariableSymbol variable ? variable.Type : ((ParameterSymbol)symbol).Type;
            bool isReadOnly = symbol is not VariableSymbol mutable || mutable.IsReadOnly;
            if (!isReadOnly)
            {
                Report("COPE-BATCH-0007", $"Batch cannot capture mutable binding '{symbol.Name}'.", batch.Anchor);
            }
            else if (!IsBatchPortableType(type))
            {
                Report("COPE-BATCH-0008", $"Batch capture '{symbol.Name}' of type '{type.Name}' is not proven immutable and portable.", batch.Anchor);
            }
        }

        private static bool IsBatchPortableType(TypeSymbol type)
            => type is PrimitiveTypeSymbol primitive
                && primitive != PrimitiveTypeSymbol.Void
                && primitive != PrimitiveTypeSymbol.Error
                || type is RecordTypeSymbol and not ClassTypeSymbol
                || type is ArrayTypeSymbol array && IsBatchPortableType(array.ElementType);

        private static bool IsFilledArrayElement(TypeSymbol type)
            => type is EnumTypeSymbol
                ? IsShareableValue(type, [])
                : type is not ArrayTypeSymbol && IsBatchPortableType(type);

        private static bool IsShareableValue(TypeSymbol type, HashSet<TypeSymbol> visited)
        {
            if (!visited.Add(type))
            {
                return true;
            }
            return type switch
            {
                PrimitiveTypeSymbol primitive => primitive != PrimitiveTypeSymbol.Error && primitive != PrimitiveTypeSymbol.Void,
                ArrayTypeSymbol array => IsShareableValue(array.ElementType, visited),
                EnumTypeSymbol enumeration => enumeration.Cases.All(item =>
                    item.PayloadFields.All(field => IsShareableValue(field.Type, visited))),
                RecordTypeSymbol record when record is not ClassTypeSymbol =>
                    record.Fields.All(field => IsShareableValue(field.Type, visited)),
                ResultTypeSymbol result => (result.SuccessType == PrimitiveTypeSymbol.Void || IsShareableValue(result.SuccessType, visited))
                    && IsShareableValue(result.ErrorType, visited),
                _ => false,
            };
        }

        private void ValidateBatchStatementEffects(BoundStatement statement, SyntaxToken anchor)
        {
            switch (statement)
            {
                case BoundVariableDeclaration declaration:
                    ValidateBatchBodyEffects(declaration.Initializer, anchor);
                    break;
                case BoundExpressionStatement expression:
                    ValidateBatchBodyEffects(expression.Expression, anchor);
                    break;
                case BoundBlockStatement block:
                    foreach (BoundStatement child in block.Statements) ValidateBatchStatementEffects(child, anchor);
                    break;
                case BoundIfStatement conditional:
                    ValidateBatchBodyEffects(conditional.Condition, anchor);
                    ValidateBatchStatementEffects(conditional.ThenStatement, anchor);
                    if (conditional.ElseStatement is not null) ValidateBatchStatementEffects(conditional.ElseStatement, anchor);
                    break;
                default:
                    Report("COPE-BATCH-0010", "This statement is not supported inside a batch body.", anchor);
                    break;
            }
        }

        private void ValidateBatchBodyEffects(BoundExpression expression, SyntaxToken anchor)
        {
            switch (expression)
            {
                case BoundAwaitExpression or BoundNpmCallExpression or BoundNpmDirectCallExpression:
                    Report("COPE-BATCH-0012", "Async and npm operations are not supported inside batch bodies.", anchor);
                    return;
                case BoundClrInvocationExpression or BoundClrPropertyAccessExpression:
                    Report("COPE-BATCH-0013", "CLR interop is not supported inside batch bodies.", anchor);
                    return;
                case BoundInvokeExpression or BoundCallableConstructionExpression or BoundFunctionReferenceExpression:
                    Report("COPE-BATCH-0014", "Only direct synchronous Copeland function calls are supported inside batch bodies.", anchor);
                    return;
                case BoundPropagateExpression:
                    Report("COPE-BATCH-0015", "Result propagation cannot escape a batch item body; return an explicit Result value instead.", anchor);
                    return;
                case BoundAssignmentExpression assignment:
                    ValidateBatchBodyEffects(assignment.Expression, anchor);
                    return;
                case BoundUnaryExpression unary:
                    ValidateBatchBodyEffects(unary.Operand, anchor);
                    return;
                case BoundBinaryExpression binary:
                    ValidateBatchBodyEffects(binary.Left, anchor);
                    ValidateBatchBodyEffects(binary.Right, anchor);
                    return;
                case BoundCallExpression call:
                    if (Copeland.TS.Mir.MirNativeOperations.IsPortableHostOperation(call.Function.NativeOperation))
                    {
                        Report("COPE-WEB-0004", "Portable host calls are not supported inside batch bodies.", anchor);
                        return;
                    }
                    if (call.Function.IsAsync)
                    {
                        Report("COPE-BATCH-0012", "Async Copeland calls are not supported inside batch bodies.", anchor);
                    }
                    if (call.Function.NativeOperation is null)
                    {
                        (_batchHelperCalls ??= []).Add((call.Function, anchor));
                    }
                    foreach (BoundExpression argument in call.Arguments) ValidateBatchBodyEffects(argument, anchor);
                    return;
                case BoundArrayExpression array:
                    foreach (BoundExpression element in array.Elements) ValidateBatchBodyEffects(element, anchor);
                    return;
                case BoundArrayLengthExpression length:
                    ValidateBatchBodyEffects(length.Receiver, anchor);
                    return;
                case BoundArrayElementAccessExpression access:
                    ValidateBatchBodyEffects(access.Receiver, anchor);
                    ValidateBatchBodyEffects(access.Index, anchor);
                    return;
                case BoundArrayIterableExpression iterable:
                    ValidateBatchBodyEffects(iterable.Receiver, anchor);
                    return;
                case BoundRecordConstructionExpression record:
                    foreach (BoundRecordFieldInitializer initializer in record.Initializers) ValidateBatchBodyEffects(initializer.Value, anchor);
                    return;
                case BoundRecordFieldAccessExpression access:
                    ValidateBatchBodyEffects(access.Receiver, anchor);
                    return;
                case BoundTableChangesExpression rowUpdate:
                    foreach (BoundExpression child in rowUpdate.Children) ValidateBatchBodyEffects(child, anchor);
                    return;
                case BoundTableWithRowExpression rowUpdate:
                    foreach (BoundExpression child in rowUpdate.Children) ValidateBatchBodyEffects(child, anchor);
                    return;
                case BoundTableWithExpression update:
                    ValidateBatchBodyEffects(update.Source, anchor);
                    foreach (BoundTableColumnReplacement replacement in update.Replacements)
                    {
                        ValidateBatchBodyEffects(replacement.Value, anchor);
                    }
                    return;
                case BoundRecordWithExpression update:
                    ValidateBatchBodyEffects(update.Source, anchor);
                    foreach (BoundRecordFieldInitializer replacement in update.Replacements) ValidateBatchBodyEffects(replacement.Value, anchor);
                    return;
                case BoundIfExpression conditional:
                    ValidateBatchBodyEffects(conditional.Condition, anchor);
                    ValidateBatchBodyEffects(conditional.ThenExpression, anchor);
                    ValidateBatchBodyEffects(conditional.ElseExpression, anchor);
                    return;
            }
        }

        private BoundExpression ReportNpmFunctionValue(NameExpressionSyntax name)
        {
            Report("COPE-NPM-0006", $"Imported npm function '{name.IdentifierToken.Text}' may only be called directly.", name.IdentifierToken);
            return new BoundErrorExpression();
        }

        private BoundExpression ReportJavaScriptHostFunctionValue(NameExpressionSyntax name)
        {
            Report("COPE-HOST-0003", $"Imported JavaScript host function '{name.IdentifierToken.Text}' may only be called directly or passed through its declared callable parameter.", name.IdentifierToken);
            return new BoundErrorExpression();
        }

        private BoundExpression ReportClassValueUse(ClassValueSymbol classValue, SyntaxToken anchor)
        {
            Report("COPE-CLASS-0005", $"Class '{classValue.Name}' is a constructor namespace, not a first-class callable value. Call '{classValue.Name}(...)' or reference one of its public associated functions.", anchor);
            return new BoundErrorExpression();
        }

        private BoundExpression BindCapture(CaptureExpressionSyntax capture, TypeSymbol? contextualType)
        {
            if (capture.Identifiers.Count > MaxCaptureCount)
            {
                Report("COPE-CALL-0020", $"Callable captures support at most {MaxCaptureCount} bindings.", capture.Identifiers[MaxCaptureCount]);
            }
            var names = new HashSet<string>(StringComparer.Ordinal);
            var captures = new List<BoundExpression>();
            var captureNames = new List<string>();
            foreach (CaptureEntrySyntax entry in capture.Entries)
            {
                SyntaxToken identifier = entry.Identifier;
                if (!names.Add(identifier.Text))
                {
                    Report("COPE-CALL-0012", $"Capture '{identifier.Text}' is listed more than once.", identifier);
                    continue;
                }

                if (entry.Initializer is not null)
                {
                    BoundExpression value = BindExpression(entry.Initializer);
                    if (value.Type == PrimitiveTypeSymbol.Void)
                    {
                        Report("COPE-CALL-0013", $"Capture '{identifier.Text}' requires a runtime value; its initializer returns void.", identifier);
                    }
                    captures.Add(value);
                    captureNames.Add(identifier.Text);
                    continue;
                }

                if (!_scope.TryLookup(identifier.Text, out var symbol) || symbol is not VariableSymbol and not ParameterSymbol)
                {
                    Report("COPE-CALL-0013", $"Capture '{identifier.Text}' must name an outer lexical runtime binding.", identifier);
                    continue;
                }

                captures.Add(BindName(new NameExpressionSyntax(identifier)));
                captureNames.Add(identifier.Text);
            }

            return BindArrow(capture.Arrow, contextualType, captures, captureNames);
        }

        private BoundExpression BindArrow(
            ArrowExpressionSyntax arrow,
            TypeSymbol? contextualType,
            IReadOnlyList<BoundExpression> captures,
            IReadOnlyList<string>? captureNames = null)
        {
            if (++_callableExpressionDepth > MaxCallableExpressionNesting)
            {
                Report("COPE-CALL-0015", $"Callable expression nesting exceeds the {MaxCallableExpressionNesting} limit.", arrow.ArrowToken);
                _callableExpressionDepth--;
                return new BoundErrorExpression();
            }

            try
            {
                if (_nextLiftedCallableId >= MaxLiftedCallableDefinitions)
                {
                    Report("COPE-CALL-0016", $"Lifted callable definitions exceed the {MaxLiftedCallableDefinitions} limit.", arrow.ArrowToken);
                    return new BoundErrorExpression();
                }

                CallableTypeSymbol? expectedCallable = contextualType as CallableTypeSymbol;
                if (contextualType is not null && expectedCallable is null && contextualType != PrimitiveTypeSymbol.Error)
                {
                    Report("COPE-CALL-0007", $"Arrow expression requires a callable expected type, not '{contextualType.Name}'.", arrow.ArrowToken);
                }
                if (arrow.Parameters.Count > MaxCallableParameters)
                {
                    Report("COPE-CALL-0002", $"Callable types support at most {MaxCallableParameters} parameters.", arrow.ArrowToken);
                }

                var parameters = new List<ParameterSymbol>();
                for (var index = 0; index < arrow.Parameters.Count; index++)
                {
                    ArrowParameterSyntax parameter = arrow.Parameters[index];
                    TypeSymbol? expectedParameter = expectedCallable is not null && index < expectedCallable.Parameters.Count
                        ? expectedCallable.Parameters[index].Type
                        : null;
                    TypeSymbol parameterType;
                    if (parameter.Type is not null)
                    {
                        parameterType = BindType(parameter.Type, parameter.Identifier, "COPE-CALL-0011", "arrow parameter");
                        if (expectedParameter is not null && !TypeFacts.AreEquivalent(parameterType, expectedParameter))
                        {
                            ReportTypeMismatch("COPE-CALL-0006", expectedParameter, parameterType, parameter.Identifier);
                        }
                    }
                    else if (expectedParameter is not null)
                    {
                        parameterType = expectedParameter;
                    }
                    else
                    {
                        Report("COPE-CALL-0011", $"Arrow parameter '{parameter.Identifier.Text}' needs an explicit type or an exact contextual callable signature.", parameter.Identifier);
                        parameterType = PrimitiveTypeSymbol.Error;
                    }
                    parameters.Add(new ParameterSymbol(parameter.Identifier.Text, parameterType));
                }

                if (expectedCallable is not null && expectedCallable.Parameters.Count != parameters.Count)
                {
                    Report("COPE-CALL-0005", $"Callable invocation argument count mismatch: expected {expectedCallable.Parameters.Count}, got {parameters.Count}.", arrow.ArrowToken);
                }

                TypeSymbol returnType = arrow.ReturnType is not null
                    ? BindType(arrow.ReturnType, arrow.ArrowToken, "COPE-CALL-0011", "arrow return")
                    : expectedCallable?.ReturnType ?? PrimitiveTypeSymbol.Error;
                if (arrow.ReturnType is null && expectedCallable is null && arrow.BlockBody is not null)
                {
                    Report("COPE-CALL-0011", "A block-bodied arrow needs an explicit return type or an exact contextual callable signature.", arrow.ArrowToken);
                }

                string name = "__cope_arrow_" + _nextLiftedCallableId++.ToString(System.Globalization.CultureInfo.InvariantCulture);
                var captureParameters = captures.Select((capture, index) =>
                    new ParameterSymbol(captureNames?[index] ?? GetCaptureName(capture, index), capture.Type, isCaptured: true)).ToArray();
                var codeParameters = captureParameters.Concat(parameters).ToArray();
                string identity = (_currentFunction?.StableIdentity ?? _moduleIdentity ?? "callable") + "::" + name;
                var bindingFunction = new FunctionSymbol(name, codeParameters, returnType, stableIdentity: identity);
                var previousScope = _scope;
                var previousFunction = _currentFunction;
                bindingFunction.TypeParameters = previousFunction?.TypeParameters ?? [];
                _scope = new Scope(_global);
                _currentFunction = bindingFunction;
                foreach (ParameterSymbol parameter in codeParameters)
                {
                    if (!_scope.TryDeclare(parameter)) Report("COPE-BIND-0005", $"Duplicate parameter '{parameter.Name}'.", arrow.ArrowToken);
                }

                BoundBlockStatement body;
                _arrowBodyDepth++;
                try
                {
                    if (arrow.ExpressionBody is not null)
                    {
                        ReportImplicitArrowCaptures(arrow.ExpressionBody, previousScope, parameters, captureParameters.Select(parameter => parameter.Name).ToArray());
                        BoundExpression expression = BindExpression(arrow.ExpressionBody, returnType == PrimitiveTypeSymbol.Error ? null : returnType);
                        if (returnType == PrimitiveTypeSymbol.Error) returnType = expression.Type;
                        body = new BoundBlockStatement([new BoundReturnStatement(expression)]);
                    }
                    else
                    {
                        ReportImplicitArrowCaptures(arrow.BlockBody!, previousScope, parameters, captureParameters.Select(parameter => parameter.Name).ToArray());
                        body = (BoundBlockStatement)BindStatement(arrow.BlockBody!);
                    }
                }
                finally
                {
                    _arrowBodyDepth--;
                }
                _scope = previousScope;
                _currentFunction = previousFunction;

                if (expectedCallable is not null
                    && expectedCallable.ReturnType != PrimitiveTypeSymbol.Error
                    && !TypeFacts.AreEquivalent(returnType, expectedCallable.ReturnType))
                {
                    ReportTypeMismatch("COPE-CALL-0006", expectedCallable.ReturnType, returnType, arrow.ArrowToken);
                }
                var function = new FunctionSymbol(name, codeParameters, returnType, stableIdentity: identity);
                function.TypeParameters = previousFunction?.TypeParameters ?? [];
                var declaration = new BoundFunctionDeclaration(function, body);
                if (function.IsGeneric)
                {
                    function.GenericBody = declaration;
                    _genericBodies[function] = declaration;
                }
                else
                {
                    _functions.Add(declaration);
                }
                var callableType = new CallableTypeSymbol(
                    parameters.Select(parameter => new CallableParameterTypeSymbol(parameter.Name, parameter.Type)).ToArray(),
                    returnType);
                return captures.Count == 0
                    ? new BoundFunctionReferenceExpression(function)
                    : new BoundCallableConstructionExpression(function, captures, callableType);
            }
            finally
            {
                _callableExpressionDepth--;
            }
        }

        private void ReportImplicitArrowCaptures(SyntaxNode body, Scope outerScope, IReadOnlyList<ParameterSymbol> parameters, IReadOnlyList<string> captureIdentifiers)
        {
            var parameterNames = parameters.Select(parameter => parameter.Name)
                .Concat(captureIdentifiers)
                .ToHashSet(StringComparer.Ordinal);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            var work = new Stack<object>();
            work.Push(body);
            while (work.Count > 0)
            {
                object current = work.Pop();
                if (current is NameExpressionSyntax name
                    && !parameterNames.Contains(name.IdentifierToken.Text)
                    && outerScope.TryLookup(name.IdentifierToken.Text, out var symbol)
                    && symbol is VariableSymbol or ParameterSymbol
                    && !IsStaticEnumDeclaration(name.IdentifierToken.Text, symbol)
                    && visited.Add(name.IdentifierToken.Text))
                {
                    Report("COPE-CALL-0017", $"Implicit lexical capture of '{name.IdentifierToken.Text}' is forbidden. Use 'capture {{ {name.IdentifierToken.Text} }} ...' to snapshot it into an immutable callable environment.", name.IdentifierToken);
                    _scope.TryDeclare(new VariableSymbol(name.IdentifierToken.Text, PrimitiveTypeSymbol.Error, true));
                }

                if (current is SyntaxNode node)
                {
                    foreach (object child in node.GetChildren()) work.Push(child);
                }
            }
        }

        private bool IsStaticEnumDeclaration(string name, Symbol symbol)
        {
            return symbol is VariableSymbol variable
                && _enumTypes.TryGetValue(name, out EnumTypeSymbol? enumType)
                && ReferenceEquals(variable.Type, enumType)
                && _global.TryLookup(name, out Symbol? declaration)
                && ReferenceEquals(symbol, declaration);
        }

        private static string GetCaptureName(BoundExpression capture, int index)
            => capture is BoundVariableExpression variable
                ? variable.Variable.Name
                : "__capture_" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

        private BoundExpression ReportOpenGenericFunctionValue(NameExpressionSyntax name)
        {
            Report("COPE-CALL-0003", $"Generic function '{name.IdentifierToken.Text}' must be explicitly closed before it can be used as a callable value.", name.IdentifierToken);
            return new BoundErrorExpression();
        }

        private BoundExpression BindLiteral(LiteralExpressionSyntax l)
        {
            if (l.LiteralToken.Value is LengthLiteralTokenValue length)
            {
                EnsureLengthRecord();
                LengthTypeSymbol type = LengthTypeSymbol.Instance;
                return new BoundRecordConstructionExpression(type,
                [
                    new BoundRecordFieldInitializer(type.Fields[0], new BoundLiteralExpression(length.Value, PrimitiveTypeSymbol.Number)),
                    new BoundRecordFieldInitializer(type.Fields[1], new BoundLiteralExpression(length.Unit, PrimitiveTypeSymbol.String))
                ]);
            }
            var k = l.LiteralToken.Kind;
            return k switch
            {
                SyntaxKind.NumberToken => BindNumberLiteral(l),
                SyntaxKind.StringToken => new BoundLiteralExpression(l.LiteralToken.Value, PrimitiveTypeSymbol.String),
                SyntaxKind.TrueKeyword => new BoundLiteralExpression(true, PrimitiveTypeSymbol.Boolean),
                SyntaxKind.FalseKeyword => new BoundLiteralExpression(false, PrimitiveTypeSymbol.Boolean),
                SyntaxKind.NullKeyword => BindNullLiteral(l),
                _ => new BoundErrorExpression()
            };
        }

        private BoundExpression BindUnary(UnaryExpressionSyntax u)
        {
            if (u.OperatorToken.Kind == SyntaxKind.MinusToken
                && u.Operand is LiteralExpressionSyntax { LiteralToken.Value: MinimumLongMagnitudeTokenValue })
            {
                return new BoundLiteralExpression(long.MinValue, PrimitiveTypeSymbol.Long);
            }
            if (u.OperatorToken.Kind == SyntaxKind.MinusToken
                && u.Operand is LiteralExpressionSyntax { LiteralToken.Value: MinimumIntMagnitudeTokenValue })
            {
                return new BoundLiteralExpression(int.MinValue, PrimitiveTypeSymbol.Int);
            }
            var op = u.OperatorToken.Kind; var operand = BindExpression(u.Operand);
            if (operand.Type == PrimitiveTypeSymbol.Error) return new BoundErrorExpression();
            if (op == SyntaxKind.MinusToken && _bindingLayoutValues && operand.Type is LengthTypeSymbol lengthType)
            {
                return new BoundRecordConstructionExpression(lengthType,
                [
                    new BoundRecordFieldInitializer(lengthType.Fields[0], new BoundUnaryExpression(op,
                        new BoundRecordFieldAccessExpression(operand, lengthType, lengthType.Fields[0]), PrimitiveTypeSymbol.Number)),
                    new BoundRecordFieldInitializer(lengthType.Fields[1], new BoundRecordFieldAccessExpression(operand, lengthType, lengthType.Fields[1]))
                ]);
            }
            if (op == SyntaxKind.MinusToken && TypeFacts.IsNumeric(operand.Type)) return new BoundUnaryExpression(op, operand, operand.Type);
            if (op == SyntaxKind.BangToken && operand.Type == PrimitiveTypeSymbol.Boolean) return new BoundUnaryExpression(op, operand, PrimitiveTypeSymbol.Boolean);
            Report("COPE-TYPE-0006", $"Invalid unary operand for '{u.OperatorToken.Text}'.", u.OperatorToken);
            return new BoundErrorExpression();
        }

        private BoundExpression BindBinary(BinaryExpressionSyntax b)
        {
            if (b.OperatorToken.Kind == SyntaxKind.PipeGreaterToken)
            {
                return BindPipeline(b);
            }

            var l = BindExpression(b.Left); var r = BindExpression(b.Right); var op = b.OperatorToken.Kind;
            if (op == SyntaxKind.EqualsEqualsEqualsToken) op = SyntaxKind.EqualsEqualsToken;
            if (op == SyntaxKind.BangEqualsEqualsToken) op = SyntaxKind.BangEqualsToken;
            if (l.Type == PrimitiveTypeSymbol.Error || r.Type == PrimitiveTypeSymbol.Error) return new BoundErrorExpression();
            if (TypeFacts.IsLong(l.Type)) r = AdaptExactIntegerLiteral(r, l.Type);
            if (TypeFacts.IsLong(r.Type)) l = AdaptExactIntegerLiteral(l, r.Type);
            if (TypeFacts.IsFloat(l.Type) && r is BoundLiteralExpression { Value: int } integerLiteral)
            {
                r = new BoundLiteralExpression(Convert.ToDouble(integerLiteral.Value, System.Globalization.CultureInfo.InvariantCulture), l.Type);
            }
            else if (TypeFacts.IsFloat(r.Type) && l is BoundLiteralExpression { Value: int } integerLiteralLeft)
            {
                l = new BoundLiteralExpression(Convert.ToDouble(integerLiteralLeft.Value, System.Globalization.CultureInfo.InvariantCulture), r.Type);
            }
            if (op is SyntaxKind.EqualsEqualsToken or SyntaxKind.BangEqualsToken or SyntaxKind.EqualsEqualsEqualsToken or SyntaxKind.BangEqualsEqualsToken)
            {
                if (l.Type is AsyncTypeSymbol || r.Type is AsyncTypeSymbol)
                {
                    Report("COPE-ASYNC-0003", "Equality is not supported for Async values.", b.OperatorToken);
                    return new BoundErrorExpression();
                }
                if (l.Type is CallableTypeSymbol || r.Type is CallableTypeSymbol)
                {
                    Report("COPE-CALL-0008", "Callable equality is not supported.", b.OperatorToken);
                    return new BoundErrorExpression();
                }
                if (l.Type is TableTypeSymbol or TableRowTypeSymbol or ColumnTypeSymbol
                    || r.Type is TableTypeSymbol or TableRowTypeSymbol or ColumnTypeSymbol)
                {
                    Report("COPE-TABLE-0017", "Equality is not supported for table values, table rows, or columns.", b.OperatorToken);
                    return new BoundErrorExpression();
                }
            }
            if (op is SyntaxKind.EqualsEqualsToken or SyntaxKind.BangEqualsToken
                && (l.Type is RecordTypeSymbol || r.Type is RecordTypeSymbol))
            {
                if (l.Type is ClassTypeSymbol || r.Type is ClassTypeSymbol)
                {
                    Report("COPE-CLASS-0016", "Class equality is not supported; source programs have no class identity law.", b.OperatorToken);
                    return new BoundErrorExpression();
                }
                Report("COPE-REC-0016", "Record equality is not supported.", b.OperatorToken);
                return new BoundErrorExpression();
            }
            if (op is SyntaxKind.AmpersandToken or SyntaxKind.PipeToken or SyntaxKind.CaretToken or SyntaxKind.ShiftLeftToken or SyntaxKind.ShiftRightToken)
            {
                if (TypeFacts.IsInt(l.Type) && TypeFacts.IsInt(r.Type)) return new BoundBinaryExpression(l, op, r, PrimitiveTypeSymbol.Int);
                Report("COPE-TYPE-0007", "Bitwise operands must both have type int; use an explicit Int conversion policy.", b.OperatorToken);
                return new BoundErrorExpression();
            }
            if (TypeFacts.IsNumeric(l.Type) && TypeFacts.IsNumeric(r.Type)
                && op is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.StarToken or SyntaxKind.SlashToken or SyntaxKind.PercentToken)
            {
                if (TypeFacts.AreEquivalent(l.Type, r.Type))
                {
                    if (l is BoundLiteralExpression { Value: long left64 }
                        && r is BoundLiteralExpression { Value: long right64 })
                    {
                        try
                        {
                            long value = op switch
                            {
                                SyntaxKind.PlusToken => checked(left64 + right64),
                                SyntaxKind.MinusToken => checked(left64 - right64),
                                SyntaxKind.StarToken => checked(left64 * right64),
                                SyntaxKind.SlashToken => checked(left64 / right64),
                                SyntaxKind.PercentToken => checked(left64 % right64),
                                _ => throw new InvalidOperationException()
                            };
                            return new BoundLiteralExpression(value, PrimitiveTypeSymbol.Long);
                        }
                        catch (Exception error) when (error is OverflowException or DivideByZeroException)
                        {
                            Report("COPE-NUM-0064", "Int64 constant arithmetic overflows or divides by zero.", b.OperatorToken);
                            return new BoundErrorExpression();
                        }
                    }
                    return new BoundBinaryExpression(l, op, r, l.Type);
                }

                Report("COPE-NUM-0002", $"Cannot apply '{b.OperatorToken.Text}' to {l.Type.Name} and {r.Type.Name}. Copeland does not implicitly widen stored int values; use Float.From(integerValue).", b.OperatorToken);
                return new BoundErrorExpression();
            }
            if (op == SyntaxKind.PlusToken && l.Type == PrimitiveTypeSymbol.String && r.Type == PrimitiveTypeSymbol.String)
                return new BoundBinaryExpression(l, op, r, PrimitiveTypeSymbol.String);
            if (op is SyntaxKind.LessToken or SyntaxKind.LessOrEqualsToken or SyntaxKind.GreaterToken or SyntaxKind.GreaterOrEqualsToken)
            {
                if (TypeFacts.IsNumeric(l.Type) && TypeFacts.AreEquivalent(l.Type, r.Type)) return new BoundBinaryExpression(l, op, r, PrimitiveTypeSymbol.Boolean);
            }
            if (op is SyntaxKind.AmpersandAmpersandToken or SyntaxKind.PipePipeToken)
            {
                if (l.Type == PrimitiveTypeSymbol.Boolean && r.Type == PrimitiveTypeSymbol.Boolean) return new BoundBinaryExpression(l, op, r, PrimitiveTypeSymbol.Boolean);
            }
            if (op is SyntaxKind.EqualsEqualsToken or SyntaxKind.BangEqualsToken)
            {
                // 'number' is a transparent alias of 'float', so equivalence, not symbol identity, decides.
                if (TypeFacts.AreEquivalent(l.Type, r.Type) && IsPrimitiveEqualityType(l.Type))
                {
                    return new BoundBinaryExpression(l, op, r, PrimitiveTypeSymbol.Boolean);
                }
            }
            string diagnosticMessage = l.Type is ResultTypeSymbol || r.Type is ResultTypeSymbol
                ? $"Operator '{b.OperatorToken.Text}' cannot operate on Result values ('{l.Type.Name}' and '{r.Type.Name}'). Propagate with '?' or handle the Result before applying the operator."
                : op == SyntaxKind.PlusToken
                    && ((l.Type == PrimitiveTypeSymbol.String && TypeFacts.IsNumeric(r.Type))
                        || (TypeFacts.IsNumeric(l.Type) && r.Type == PrimitiveTypeSymbol.String))
                    ? $"Cannot add string and {(l.Type == PrimitiveTypeSymbol.String ? r.Type.Name : l.Type.Name)}. Copeland does not perform implicit conversions or host coercion; use String.From(value), String(value), interpolation, or a typed CLR formatting API where interop formatting is intentionally required."
                    : $"Operator '{b.OperatorToken.Text}' does not support operands of type '{l.Type.Name}' and '{r.Type.Name}'.";
            Report("COPE-TYPE-0007", diagnosticMessage, b.OperatorToken);
            return new BoundErrorExpression();
        }

        private BoundExpression BindAssignment(AssignmentExpressionSyntax a)
        {
            if (a.Left is IndexExpressionSyntax rangeTarget && TryGetArrayRange(rangeTarget.Target, out ArrayRangeBinding range))
            {
                return BindArrayRangeIndex(rangeTarget, range, a);
            }
            if (a.Left is IndexExpressionSyntax { Index: RangeExpressionSyntax slice })
            {
                Report("COPE-RANGE-0005", "An array range is available only as a local const initializer.", slice.OperatorToken);
                return new BoundErrorExpression();
            }
            if (a.EqualsToken.Kind != SyntaxKind.EqualsToken && a.Left is not NameExpressionSyntax)
            {
                // Ordinary assignment still owns immutable member and array diagnostics.
                if (a.Left is IndexExpressionSyntax index && BindExpression(index.Target).Type is MutableArrayTypeSymbol)
                {
                    ReportRepair("COPE-MUTATION-0001", "Compound updates of computed storage are not yet supported. Bind the receiver and index to const locals, then assign array[index] = array[index] + value.", a.EqualsToken,
                        "Bind receiver and index once; use explicit indexed assignment.");
                    return new BoundErrorExpression();
                }
            }

            if (a.Left is IndexExpressionSyntax indexed)
            {
                var receiver = BindExpression(indexed.Target);
                if (receiver.Type is ClrTypeSymbol clrIndexer)
                {
                    if (a.EqualsToken.Kind != SyntaxKind.EqualsToken)
                    {
                        ReportRepair("COPE-MUTATION-0001", "Compound CLR indexer updates require explicit indexed assignment with receiver and index bound once.", a.EqualsToken, "Bind receiver and index once; use explicit indexed assignment.");
                        return new BoundErrorExpression();
                    }
                    return BindClrIndexer(clrIndexer, receiver, indexed, a.Right);
                }
                var boundIndex = BindExpression(indexed.Index);
                if (receiver.Type is MutableArrayTypeSymbol mutableArray)
                {
                    if (boundIndex.Type != PrimitiveTypeSymbol.Int)
                    {
                        Report("COPE-ARRAY-0002", "Mutable array indexes must have type int.", indexed.OpenBracketToken);
                        return new BoundErrorExpression();
                    }
                    BoundExpression value = BindExpression(a.Right, mutableArray.ElementType);
                    if (!IsAssignable(mutableArray.ElementType, value.Type))
                    {
                        ReportTypeMismatch("COPE-TYPE-0001", mutableArray.ElementType, value.Type, a.EqualsToken);
                        return new BoundErrorExpression();
                    }
                    return new BoundMutableArrayElementAssignmentExpression(receiver, boundIndex, value, mutableArray);
                }
                string diagnosticId = receiver.Type is ColumnTypeSymbol ? "COPE-TABLE-0015" : "COPE-TABLE-0016";
                string message = receiver.Type is ArrayTypeSymbol
                    ? "Immutable arrays do not permit indexed assignment. Construct MutableArray<T> for computational storage."
                    : "Table columns and table rows are immutable.";
                if (receiver.Type is ArrayTypeSymbol)
                {
                    diagnosticId = "COPE-ARRAY-0004";
                }
                Report(diagnosticId, message, a.EqualsToken);
                return new BoundErrorExpression();
            }
            if (a.Left is MemberAccessExpressionSyntax member)
            {
                var receiver = BindExpression(member.Target);
                if (receiver.Type is TableTypeSymbol)
                {
                    Report("COPE-TABLE-0014", "Table members are immutable.", member.NameToken);
                    return new BoundErrorExpression();
                }
                if (receiver.Type is TableRowTypeSymbol)
                {
                    Report("COPE-TABLE-0016", "Table row fields are immutable.", member.NameToken);
                    return new BoundErrorExpression();
                }
                if (receiver.Type is RecordTypeSymbol recordType)
                {
                    var field = recordType.Fields.FirstOrDefault(candidate => candidate.Name == member.NameToken.Text);
                    if (field is null)
                    {
                        Report("COPE-REC-0010", $"Record '{recordType.Name}' has no field '{member.NameToken.Text}'.", member.NameToken);
                    }
                    else
                    {
                        string replacement = $"{AuthoredText(member.Target)} with {{ {field.Name}: replacementValue }}";
                        ReportRepair("COPE-REC-0011", $"Cannot assign to immutable record field '{recordType.Name}.{field.Name}'. Use {replacement} to construct an updated value.", member.NameToken, replacement);
                    }
                    return new BoundErrorExpression();
                }
            }
            if (a.Left is not NameExpressionSyntax n)
            {
                Report("COPE-BIND-0007", "Invalid assignment target.", a.EqualsToken);
                return new BoundErrorExpression();
            }
            if (!_scope.TryLookup(n.IdentifierToken.Text, out var symbol) || symbol is null)
            {
                Report("COPE-PROFILE-0004", $"Implicit global assignment is not supported: '{n.IdentifierToken.Text}'.", n.IdentifierToken);
                Report("COPE-BIND-0001", $"Undefined name '{n.IdentifierToken.Text}'.", n.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (symbol is ParameterSymbol { IsCaptured: true })
            {
                Report("COPE-CALL-0018", $"Captured binding '{n.IdentifierToken.Text}' is immutable inside the callable.", n.IdentifierToken);
                return new BoundErrorExpression();
            }

            var variable = symbol as VariableSymbol ?? (symbol is ParameterSymbol p ? new VariableSymbol(p.Name, p.Type, true) : null);
            if (variable is null) { Report("COPE-BIND-0007", "Invalid assignment target.", n.IdentifierToken); return new BoundErrorExpression(); }
            if (variable.Type is TableTypeSymbol && variable.IsReadOnly)
            {
                Report("COPE-TABLE-0014", "The authored table singleton is immutable.", n.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (variable.IsReadOnly) Report("COPE-BIND-0003", $"Cannot assign to const variable '{variable.Name}'.", n.IdentifierToken);
            ExpressionSyntax valueSyntax = a.Right;
            if (a.EqualsToken.Kind is SyntaxKind.PlusEqualsToken or SyntaxKind.MinusEqualsToken or SyntaxKind.StarEqualsToken or SyntaxKind.SlashEqualsToken or SyntaxKind.PercentEqualsToken)
            {
                SyntaxKind operation = a.EqualsToken.Kind switch
                {
                    SyntaxKind.PlusEqualsToken => SyntaxKind.PlusToken,
                    SyntaxKind.MinusEqualsToken => SyntaxKind.MinusToken,
                    SyntaxKind.StarEqualsToken => SyntaxKind.StarToken,
                    SyntaxKind.SlashEqualsToken => SyntaxKind.SlashToken,
                    _ => SyntaxKind.PercentToken,
                };
                var token = new SyntaxToken(operation, a.EqualsToken.Position, SyntaxFacts.GetText(operation)!, null);
                valueSyntax = new BinaryExpressionSyntax(a.Left, token, a.Right);
            }
            var expr = BindExpression(valueSyntax, variable.Type);
            if (!IsAssignable(variable.Type, expr.Type))
            {
                ReportTypeMismatch(
                    "COPE-TYPE-0001",
                    variable.Type,
                    expr.Type,
                    a.EqualsToken,
                    variable.AuthoredAliasName);
            }
            return new BoundAssignmentExpression(variable, expr) { ReturnsPreviousValue = a.ReturnsPreviousValue };
        }

        private BoundExpression BindCall(CallExpressionSyntax c, TypeSymbol? contextualType)
        {
            if (IsIntentBuiltinCall(c, out string intentName))
            {
                return BindIntentBuiltin(c, intentName);
            }
            if (c.Target is MemberAccessExpressionSyntax { NameToken.Text: "summarize" } summary)
            {
                BoundExpression? result = BindTableSummary(summary, c.Arguments, [], contextualType);
                if (result is not null)
                {
                    return result;
                }
            }
            if (c.Target is MemberAccessExpressionSyntax { Target: NameExpressionSyntax { IdentifierToken.Text: "on" } } endpoint
                && !_scope.TryLookup("on", out _))
            {
                return BindInvoke(c, BindMember(endpoint));
            }
            if (c.Target is NameExpressionSyntax { IdentifierToken.Text: "$number" } canonicalNumber)
            {
                if (c.Arguments.Count != 1
                    || c.Arguments[0] is not LiteralExpressionSyntax
                    {
                        LiteralToken.Kind: SyntaxKind.StringToken,
                        LiteralToken.Value: string bitsText
                    }
                    || bitsText.Length != 16
                    || !ulong.TryParse(
                        bitsText,
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,
                        out ulong bits))
                {
                    Report(
                        "COPE-TSON-0004",
                        "'$number' requires one 16-digit hexadecimal string argument.",
                        canonicalNumber.IdentifierToken);
                    return new BoundErrorExpression();
                }

                double value = BitConverter.UInt64BitsToDouble(bits);
                if (!double.IsFinite(value))
                {
                    Report(
                        "COPE-NUM-0001",
                        "Canonical non-finite TSON numbers cannot be executed as Copeland float values.",
                        canonicalNumber.IdentifierToken);
                    return new BoundErrorExpression();
                }
                return new BoundLiteralExpression(value, PrimitiveTypeSymbol.Float);
            }

            if (c.Target is NameExpressionSyntax { IdentifierToken.Text: "Some" } someName)
            {
                if (contextualType is not OptionTypeSymbol option)
                {
                    Report("COPE-OPTION-0002", "Some(value) requires an expected Option<T> type.", someName.IdentifierToken);
                    return new BoundErrorExpression();
                }
                if (c.Arguments.Count != 1)
                {
                    Report("COPE-OPTION-0003", $"Some(value) expects one argument, got {c.Arguments.Count}.", c.OpenParenToken);
                    return new BoundErrorExpression();
                }
                BoundExpression payload = BindExpression(c.Arguments[0], option.ValueType);
                if (!IsAssignable(option.ValueType, payload.Type))
                {
                    Report("COPE-OPTION-0004", $"Some payload expected '{option.ValueType.Name}', got '{payload.Type.Name}'.", c.OpenParenToken);
                }
                return new BoundEnumValueExpression(option.SomeCase, [payload]);
            }

            if (c.Target is OptionalMemberAccessExpressionSyntax optionalMember)
            {
                return BindOptionalCall(c, optionalMember);
            }

            if (c.Target is NameExpressionSyntax { IdentifierToken.Text: "ForeignComponent" } foreignTarget)
            {
                return BindForeignComponent(c, foreignTarget.IdentifierToken);
            }

            if (c.Target is MemberAccessExpressionSyntax { Target: NameExpressionSyntax componentName } privateMember
                && TryFindPrivatePresentation(componentName.IdentifierToken.Text, privateMember.NameToken.Text, out string? owner))
            {
                Report(
                    "COPE-COMPONENT-PRIVACY-0001",
                    $"'{owner}::{privateMember.NameToken.Text}' is private to component '{owner}'. The parent may position the component's outer host, but may not address its internal layout.",
                    privateMember.NameToken);
                return new BoundErrorExpression();
            }

            if (HasComponentPresentation
                && c.Target is NameExpressionSyntax { IdentifierToken.Text: "Text" } textTarget
                && _textDocumentsByRootStart.TryGetValue(textTarget.IdentifierToken.Position, out BoundTextDocument? document)
                && document.Document.Metadata.Provenance.SourceKind == DocumentSourceKind.TextPlain)
            {
                if (TryGetPresentationFactory(out NpmFunctionSymbol createElement))
                {
                    return BindCanonicalDocument(document, createElement.Name);
                }
                Report("COPE-DOC-RENDER-0001", "Canonical plain Text requires the bounded '{PresentationFactoryName}' import.", textTarget.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (c.Target is MemberAccessExpressionSyntax { Target: NameExpressionSyntax { IdentifierToken.Text: "Math" }, NameToken.Text: "imul" } multiply
                && !_scope.TryLookup("Math", out _))
            {
                string replacement = c.Arguments.Count == 2
                    ? $"(({AuthoredText(c.Arguments[0])}) * ({AuthoredText(c.Arguments[1])}))"
                    : "left * right";
                ReportRepair("COPE-NUM-0006", $"Copeland int multiplication already wraps at 32 bits. Use {replacement}.", multiply.NameToken, replacement);
                return new BoundErrorExpression();
            }

            if (TryBindNativeStringCall(c, out BoundExpression? nativeString))
            {
                return nativeString!;
            }

            if (TryBindNumericConversion(c, out BoundExpression? conversion))
            {
                return conversion!;
            }

            if (c.Target is MemberAccessExpressionSyntax staticMember
                && TryResolveClrTypeReference(staticMember.Target, out Type? staticType))
            {
                return BindClrMethodCall(c, staticType!, receiver: null, staticMember.NameToken);
            }

            if (c.Target is MemberAccessExpressionSyntax
                { Target: NameExpressionSyntax { IdentifierToken.Text: "Tensor" } } tensor
                && (tensor.NameToken.Text is "MatMul" or "CsrMatVec" || CsrOperation(tensor.NameToken.Text) is not null)
                && !_scope.TryLookup("Tensor", out _)
                && !_classTypes.ContainsKey("Tensor")
                && !_enumTypes.ContainsKey("Tensor"))
            {
                return tensor.NameToken.Text switch
                {
                    "MatMul" => BindTensorMatMul(c, tensor),
                    "CsrMatVec" => BindTensorCsrMatVec(c, tensor),
                    _ => BindCsrBatch(c, tensor, CsrOperation(tensor.NameToken.Text)!.Value),
                };
            }

            if (_projectTypes == CopelandProjectTypeSet.ReactComponents
                && c.Target is MemberAccessExpressionSyntax reactMember
                && (reactMember.Target is not NameExpressionSyntax reactTarget
                    || !_classTypes.ContainsKey(reactTarget.IdentifierToken.Text)))
            {
                BoundExpression receiver = BindExpression(reactMember.Target);
                if (receiver.Type == ReactRootTypeSymbol.Instance)
                {
                    return BindReactRootMember(c, reactMember, receiver);
                }
            }

            if (c.Target is MemberAccessExpressionSyntax { Target: NameExpressionSyntax tablesName, NameToken.Text: "apply" } apply
                && tablesName.IdentifierToken.Text == "Tables" && _globalLookup("Tables") is null)
            {
                return BindTableChanges(c, apply.NameToken);
            }

            if (c.Target is MemberAccessExpressionSyntax tableMember
                && (tableMember.Target is not NameExpressionSyntax tableTargetName
                    || (!_classTypes.ContainsKey(tableTargetName.IdentifierToken.Text)
                        && !_enumTypes.ContainsKey(tableTargetName.IdentifierToken.Text))))
            {
                BoundExpression tableReceiver = BindExpression(tableMember.Target);
                if (tableReceiver.Type is TableTypeSymbol && tableMember.NameToken.Text is "insertRow" or "deleteRow")
                {
                    return Fail("COPE-CHANGE-0003", "Use row change descriptions directly inside Tables.apply(inputRecord, { field: [changes] }).", tableMember.NameToken);
                }
                if (tableReceiver.Type is TableTypeSymbol editedType
                    && tableMember.NameToken.Text == "withRow")
                {
                    return BindTableWithRow(c, tableMember, tableReceiver, editedType);
                }
                if (tableReceiver.Type is TableTypeSymbol recalculatedType
                    && tableMember.NameToken.Text is "recalculate" or "tryRecalculate")
                {
                    return BindTableRecalculation(c, tableMember, tableReceiver, recalculatedType);
                }
                if (tableReceiver.Type is TableTypeSymbol tableType
                    && tableMember.NameToken.Text == "rows")
                {
                    if (c.Arguments.Count != 0)
                    {
                        Report("COPE-TABLE-0020", "Table rows() does not accept arguments.", c.OpenParenToken);
                        return new BoundErrorExpression();
                    }

                    return new BoundTableRowsExpression(tableReceiver, tableType);
                }

                if (tableReceiver.Type is TableRowsTypeSymbol rowsType)
                {
                    return BindTableRowsCall(c, tableMember, tableReceiver, rowsType);
                }

                if (tableReceiver.Type is ColumnTypeSymbol
                    && tableReceiver is BoundTableColumnAccessExpression columnAccess)
                {
                    return BindColumnAggregateCall(c, tableMember, columnAccess);
                }
                if (tableReceiver.Type == PrimitiveTypeSymbol.Error)
                {
                    return new BoundErrorExpression();
                }
                if (BindCollectionMethod(c, tableMember, tableReceiver) is { } collectionCall)
                {
                    return collectionCall;
                }
                if (tableReceiver.Type is MutableArrayTypeSymbol mutableArray && tableMember.NameToken.Text == "freeze")
                {
                    if (c.Arguments.Count != 0)
                    {
                        string collection = mutableArray.IsGrowable ? "MutableList" : "MutableArray";
                        Report("COPE-ARRAY-0007", $"{collection}.freeze() does not accept arguments.", c.OpenParenToken);
                        return new BoundErrorExpression();
                    }
                    return new BoundMutableArrayFreezeExpression(tableReceiver, new ArrayTypeSymbol(mutableArray.ElementType));
                }
                if (tableReceiver.Type is MutableArrayTypeSymbol { IsGrowable: true } list && tableMember.NameToken.Text == "append")
                {
                    if (c.Arguments.Count != 1)
                    {
                        Report("COPE-ARRAY-0009", "MutableList.append(value) expects one element.", c.OpenParenToken);
                        return new BoundErrorExpression();
                    }
                    BoundExpression value = BindExpression(c.Arguments[0], list.ElementType);
                    if (!IsAssignable(list.ElementType, value.Type))
                    {
                        ReportTypeMismatch("COPE-TYPE-0005", list.ElementType, value.Type, InferenceAnchor(c.Arguments[0]));
                        return new BoundErrorExpression();
                    }
                    var append = new FunctionSymbol("MutableList.append",
                        [new ParameterSymbol("list", list), new ParameterSymbol("value", list.ElementType)], PrimitiveTypeSymbol.Void)
                    {
                        NativeOperation = Copeland.TS.Mir.MirNativeOperation.MutableListAppend,
                    };
                    return new BoundCallExpression(append, [tableReceiver, value]);
                }
                if (tableReceiver.Type is ClrTypeSymbol clrReceiver)
                {
                    return BindClrMethodCall(c, clrReceiver.RuntimeType, tableReceiver, tableMember.NameToken);
                }
                if (HasDeclaredDataField(tableReceiver.Type, tableMember.NameToken.Text))
                {
                    BoundExpression field = BindMember(tableMember, tableReceiver);
                    if (field.Type == PrimitiveTypeSymbol.Error)
                    {
                        return field;
                    }
                    return BindInvoke(c, field);
                }
                ReportReceiverCall(c, tableMember, tableReceiver.Type);
                return new BoundErrorExpression();
            }

            if (IsJsonIntrinsicCall(c.Target, out string jsonIntrinsic))
            {
                var jsonName = (NameExpressionSyntax)c.Target;
                switch (jsonIntrinsic)
                {
                    case "jsonEncode":
                        return BindJsonEncode(c, jsonName);
                    case "jsonAsset":
                        BindAndDiscardArguments(c.Arguments);
                        Report("COPE-JSON-ASSET-0001", "'jsonAsset' is supported only as the initializer of an explicitly typed local const.", jsonName.IdentifierToken);
                        return new BoundErrorExpression();
                    default:
                        return ReportJsonDecodeWithoutType(c, jsonName);
                }
            }
            if (c.Target is NameExpressionSyntax tsonEncodeName
                && tsonEncodeName.IdentifierToken.Text == "tsonEncode")
            {
                return BindTsonEncode(c, tsonEncodeName);
            }
            if (IsTsonAssetCall(c))
            {
                Report(
                    "COPE-TSON-ASSET-0001",
                    "'tsonAsset' is supported only as the initializer of an explicitly typed local const.",
                    ((NameExpressionSyntax)c.Target).IdentifierToken);
                return new BoundErrorExpression();
            }
            if (c.Target is NameExpressionSyntax n && n.IdentifierToken.Text == "eval")
                Report("COPE-PROFILE-0003", "Dynamic evaluation is not supported by Browser TypeScript Profile v1.", n.IdentifierToken);

            if (c.Target is NameExpressionSyntax intrinsicName && (intrinsicName.IdentifierToken.Text is "ok" or "err"))
            {
                if (contextualType is not ResultTypeSymbol resultType)
                {
                    Report("COPE-RESULT-0001", $"Result constructor '{intrinsicName.IdentifierToken.Text}' requires an expected Result type.", intrinsicName.IdentifierToken);
                    return new BoundErrorExpression();
                }

                return BindResultConstructor(c, intrinsicName, resultType);
            }

            if (c.Target is MemberAccessExpressionSyntax aliasMember
                && aliasMember.Target is NameExpressionSyntax aliasName
                && _aliases.ContainsKey(aliasName.IdentifierToken.Text)
                && !_scope.TryLookup(aliasName.IdentifierToken.Text, out _))
            {
                Report(
                    "COPE-ALIAS-0006",
                    $"Type alias '{aliasName.IdentifierToken.Text}' cannot be used as a runtime value or constructor.",
                    aliasName.IdentifierToken);
                return new BoundErrorExpression();
            }

            if (c.Target is MemberAccessExpressionSyntax m && m.Target is NameExpressionSyntax enumName)
            {
                if (_classTypes.TryGetValue(enumName.IdentifierToken.Text, out var classType))
                {
                    return BindAssociatedFunctionCall(c, m, classType);
                }
                return BindEnumConstructorCall(c, m, enumName);
            }

            if (c.Target is not NameExpressionSyntax)
            {
                return BindInvoke(c, BindExpression(c.Target));
            }

            var targetName = (NameExpressionSyntax)c.Target;
            if (_classTypes.TryGetValue(targetName.IdentifierToken.Text, out var targetClass))
            {
                return BindClassConstructorCall(c, targetName, targetClass);
            }
            if (_scope.TryLookup(targetName.IdentifierToken.Text, out var lexicalSymbol)
                && lexicalSymbol is VariableSymbol or ParameterSymbol)
            {
                return BindInvoke(c, BindName(targetName));
            }

            if (!_scope.TryLookup(targetName.IdentifierToken.Text, out var s)
                || s is null)
            {
                if (_aliases.ContainsKey(targetName.IdentifierToken.Text))
                {
                    Report(
                        "COPE-ALIAS-0006",
                        $"Type alias '{targetName.IdentifierToken.Text}' cannot be used as a runtime value or constructor.",
                        targetName.IdentifierToken);
                    return new BoundErrorExpression();
                }

                Report("COPE-BIND-0001", "Undefined function name.", c.OpenParenToken);
                return new BoundErrorExpression();
            }
            if (s is NpmFunctionSymbol npm) return BindNpmCall(c, npm);
            if (s is CopelandPackageFunctionSymbol packageFunction) return BindCopelandPackageCall(c, packageFunction);
            if (s is JavaScriptHostFunctionSymbol host) return BindJavaScriptHostCall(c, host);
            if (s is not FunctionSymbol fn) { Report("COPE-BIND-0006", $"Cannot call non-function '{s.Name}'.", c.OpenParenToken); return new BoundErrorExpression(); }
            if (fn.IsGeneric) return BindInferredGenericCall(c, fn);
            if (_localPresentationCaptureArguments.TryGetValue(fn, out IReadOnlyList<BoundExpression>? captures)
                && c.Arguments.Count == 0)
            {
                return CreateDirectCall(fn, captures, c.OpenParenToken);
            }
            if (c.Arguments.Count != fn.Parameters.Count) Report("COPE-TYPE-0004", $"Argument count mismatch: expected {fn.Parameters.Count}, got {c.Arguments.Count}.", c.OpenParenToken);
            var args = c.Arguments.Select((a, index) => BindExpression(a, index < fn.Parameters.Count ? fn.Parameters[index].Type : null)).ToArray();
            for (var i = 0; i < Math.Min(args.Length, fn.Parameters.Count); i++)
                if (!IsAssignable(fn.Parameters[i].Type, args[i].Type))
                {
                    ReportTypeMismatch(
                        "COPE-TYPE-0005",
                        fn.Parameters[i].Type,
                        args[i].Type,
                        c.Arguments[i] is LiteralExpressionSyntax literal ? literal.LiteralToken : c.OpenParenToken,
                        fn.Parameters[i].AuthoredAliasName);
                }
            return CreateDirectCall(fn, args, c.OpenParenToken);
        }

        private BoundExpression BindForeignComponent(CallExpressionSyntax call, SyntaxToken anchor)
        {
            if (call.Arguments.Count != 2)
            {
                foreach (ExpressionSyntax argument in call.Arguments)
                {
                    _ = BindExpression(argument);
                }

                Report(
                    "COPE-RENDERER-0012",
                    "ForeignComponent requires an explicit adapter literal and one payload: ForeignComponent(\"React\", payload).",
                    anchor);
                return new BoundErrorExpression();
            }

            if (call.Arguments[0] is not LiteralExpressionSyntax { LiteralToken.Value: string adapterName }
                || !Enum.TryParse(adapterName, ignoreCase: false, out RendererAdapterIdentity adapter))
            {
                _ = BindExpression(call.Arguments[0]);
                _ = BindExpression(call.Arguments[1]);
                Report("COPE-RENDERER-0001", "ForeignComponent adapter must name an available registered adapter.", anchor);
                return new BoundErrorExpression();
            }

            BoundExpression payload = BindExpression(call.Arguments[1], ReactNodeTypeSymbol.Instance);
            if (adapter == RendererAdapterIdentity.Vue)
            {
                Report("COPE-COMPONENT-RENDERER-0001",
                    "A Vue node cannot cross a React payload contract. Select VueComponents for direct Vue component interop; mixed-framework mounts require an explicit host boundary.", anchor);
                return new BoundErrorExpression();
            }
            BoundComponentPresentation presentation;
            try
            {
                presentation = BoundComponentPresentation.ForeignBridge(adapter);
            }
            catch (ArgumentOutOfRangeException)
            {
                Report("COPE-RENDERER-0001", $"Renderer adapter '{adapterName}' is unavailable.", anchor);
                return new BoundErrorExpression();
            }

            if (adapter == RendererAdapterIdentity.CustomElement
                && (payload is not BoundReactElementExpression
                    {
                        IsIntrinsic: true,
                        ElementType: BoundLiteralExpression { Value: string elementName },
                    }
                    || !elementName.Contains('-', StringComparison.Ordinal)))
            {
                Report("COPE-RENDERER-0008", "CustomElement payload must be one typed hyphenated Custom Element.", anchor);
                return new BoundErrorExpression();
            }

            IReadOnlyList<RendererAdapterValidation> validation = RendererAdapterContracts.Validate(
                adapter,
                presentation.RequiredContentCapabilities,
                presentation.RequiredHostCapabilities,
                presentation.PayloadContract);
            if (validation.Count > 0)
            {
                foreach (RendererAdapterValidation item in validation)
                {
                    Report(item.Id, item.Message, anchor);
                }

                return new BoundErrorExpression();
            }

            return new BoundForeignComponentExpression(adapter, payload, presentation.PayloadContract);
        }

        private BoundExpression BindTableRowsCall(
            CallExpressionSyntax call,
            MemberAccessExpressionSyntax member,
            BoundExpression receiver,
            TableRowsTypeSymbol rowsType)
        {
            if (member.NameToken.Text == "where")
            {
                if (call.Arguments.Count != 1)
                {
                    Report("COPE-TABLE-0021", "Table rows.where requires exactly one predicate.", call.OpenParenToken);
                    return new BoundErrorExpression();
                }

                var predicateType = new CallableTypeSymbol(
                    [new CallableParameterTypeSymbol("row", rowsType.TableType.RowType)],
                    PrimitiveTypeSymbol.Boolean);
                BoundExpression predicate = BindExpression(call.Arguments[0], predicateType);
                if (!TypeFacts.AreEquivalent(predicate.Type, predicateType))
                {
                    Report("COPE-TABLE-0022", "A table row predicate must have type '(row) => boolean'.", member.NameToken);
                    return new BoundErrorExpression();
                }

                if (receiver is BoundTableWhereExpression filtered)
                {
                    return new BoundTableWhereExpression(
                        filtered.Source,
                        rowsType.TableType,
                        filtered.Predicates.Concat([predicate]).ToArray());
                }

                return new BoundTableWhereExpression(receiver, rowsType.TableType, [predicate]);
            }

            if (member.NameToken.Text == "select")
            {
                if (call.Arguments.Count != 1)
                {
                    Report("COPE-TABLE-0023", "Table rows.select requires exactly one projector.", call.OpenParenToken);
                    return new BoundErrorExpression();
                }

                var projectorContext = new CallableTypeSymbol(
                    [new CallableParameterTypeSymbol("row", rowsType.TableType.RowType)],
                    PrimitiveTypeSymbol.Error);
                BoundExpression projector = BindExpression(call.Arguments[0], projectorContext);
                if (projector.Type is not CallableTypeSymbol projectorType
                    || projectorType.Parameters.Count != 1
                    || !TypeFacts.AreEquivalent(projectorType.Parameters[0].Type, rowsType.TableType.RowType)
                    || projectorType.ReturnType == PrimitiveTypeSymbol.Error)
                {
                    Report("COPE-TABLE-0024", "A table row projector must accept one row and return a supported value.", member.NameToken);
                    return new BoundErrorExpression();
                }

                return new BoundTableSelectExpression(
                    receiver,
                    rowsType.TableType,
                    projector,
                    new ArrayTypeSymbol(projectorType.ReturnType));
            }

            if (member.NameToken.Text == "groupBy")
            {
                Report("COPE-SUMMARY-0010", "groupBy must be followed immediately by summarize<Record>(...).", member.NameToken);
                return new BoundErrorExpression();
            }
            Report("COPE-TABLE-0025", $"Table row views support 'where', 'select', and terminal 'summarize'; '{member.NameToken.Text}' is not available.", member.NameToken);
            return new BoundErrorExpression();
        }

        private BoundExpression BindColumnAggregateCall(
            CallExpressionSyntax call,
            MemberAccessExpressionSyntax member,
            BoundTableColumnAccessExpression column)
        {
            if (call.Arguments.Count != 0)
            {
                Report("COPE-TABLE-0026", $"Column aggregate '{member.NameToken.Text}' does not accept arguments.", call.OpenParenToken);
                return new BoundErrorExpression();
            }

            TableAggregateKind? kind = member.NameToken.Text switch
            {
                "sum" => TableAggregateKind.Sum,
                "average" => TableAggregateKind.Average,
                "min" => TableAggregateKind.Min,
                "max" => TableAggregateKind.Max,
                "count" => TableAggregateKind.Count,
                _ => null,
            };
            if (kind is null)
            {
                Report("COPE-TABLE-0027", $"Column '{column.Column.Name}' has no aggregate '{member.NameToken.Text}'.", member.NameToken);
                return new BoundErrorExpression();
            }

            if (kind == TableAggregateKind.Count)
            {
                return new BoundTableAggregateExpression(column, column.TableType, column.Column, kind.Value, PrimitiveTypeSymbol.Int);
            }
            if (!TypeFacts.IsNumeric(column.Column.Type))
            {
                Report("COPE-TABLE-0028", $"Aggregate '{member.NameToken.Text}' requires an int or number column, got '{column.Column.Type.Name}'.", member.NameToken);
                return new BoundErrorExpression();
            }
            if (kind == TableAggregateKind.Average && column.Column.Type == PrimitiveTypeSymbol.Int)
            {
                Report("COPE-TABLE-0029", "average is supported only for number columns; convert int values explicitly before averaging.", member.NameToken);
                return new BoundErrorExpression();
            }
            if (kind != TableAggregateKind.Sum && column.TableType.RowCount == 0
                && column.Receiver is BoundTableReferenceExpression)
            {
                Report(
                    "COPE-TABLE-0030",
                    $"Aggregate '{member.NameToken.Text}' is not defined for the empty column '{column.Column.Name}'. Use count() or sum(), or guard the query before aggregating.",
                    member.NameToken);
                return new BoundErrorExpression();
            }

            return new BoundTableAggregateExpression(column, column.TableType, column.Column, kind.Value, column.Column.Type);
        }

        private BoundExpression BindReactRootMember(CallExpressionSyntax call, MemberAccessExpressionSyntax member, BoundExpression root)
        {
            if (member.NameToken.Text == "render")
            {
                if (call.Arguments.Count != 1)
                {
                    Report("COPE-REACT-0008", "ReactRoot.render requires exactly one ReactNode argument.", call.OpenParenToken);
                    return new BoundErrorExpression();
                }

                BoundExpression node = BindExpression(call.Arguments[0], ReactNodeTypeSymbol.Instance);
                if (node.Type != ReactNodeTypeSymbol.Instance)
                {
                    ReportTypeMismatch("COPE-TYPE-0005", ReactNodeTypeSymbol.Instance, node.Type, call.OpenParenToken);
                }
                return new BoundReactRootRenderExpression(root, node);
            }

            if (member.NameToken.Text == "unmount" && call.Arguments.Count == 0)
            {
                return new BoundReactRootUnmountExpression(root);
            }

            Report("COPE-REACT-0009", $"ReactRoot supports only render(ReactNode) and unmount() in the bounded React M0 profile, not '{member.NameToken.Text}'.", member.NameToken);
            return new BoundErrorExpression();
        }

        private BoundExpression BindNumberLiteral(LiteralExpressionSyntax literal)
        {
            if (literal.LiteralToken.Value is long integer64)
            {
                return new BoundLiteralExpression(integer64, PrimitiveTypeSymbol.Long);
            }
            if (literal.LiteralToken.Value is int integer)
            {
                return new BoundLiteralExpression(integer, PrimitiveTypeSymbol.Int);
            }

            if (literal.LiteralToken.Value is double floating && double.IsFinite(floating))
            {
                return new BoundLiteralExpression(floating, PrimitiveTypeSymbol.Float);
            }

            Report("COPE-NUM-0001", "Invalid or unsupported numeric literal. Use signed 32-bit int, signed 64-bit long with an L suffix, or a finite float. Minimum magnitudes require unary minus.", literal.LiteralToken);
            return new BoundErrorExpression();
        }

        /// <summary>
        /// Binds <c>value |&gt; callable</c> by presenting the existing call binder
        /// with the exact same syntax shape as <c>callable(value)</c>. There is no
        /// bound pipeline node: every later phase sees an ordinary call or invoke.
        /// </summary>
        private BoundExpression BindPipeline(BinaryExpressionSyntax pipeline)
        {
            if (pipeline.Right is CallExpressionSyntax or GenericCallExpressionSyntax)
            {
                Report(
                    "COPE-PIPE-0001",
                    "The right side of '|>' must be a callable reference, not a completed call. For additional arguments, wrap the call in an arrow: value |> ((item: T) => f(item, x)).",
                    pipeline.OperatorToken);
                return new BoundErrorExpression();
            }

            var syntheticCall = new CallExpressionSyntax(
                pipeline.Right,
                pipeline.OperatorToken,
                [pipeline.Left],
                [],
                pipeline.OperatorToken);

            return BindCall(syntheticCall, contextualType: null);
        }

        private bool TryBindNumericConversion(CallExpressionSyntax call, out BoundExpression? conversion)
        {
            conversion = null;
            if (call.Target is NameExpressionSyntax name)
            {
                if (name.IdentifierToken.Text == "String")
                {
                    conversion = BindStringConversionArgument(call, name.IdentifierToken);
                    return true;
                }
                if (name.IdentifierToken.Text == "Float")
                {
                    conversion = BindFloatConversion(call, name.IdentifierToken);
                    return true;
                }
                if (name.IdentifierToken.Text == "Int")
                {
                    Report("COPE-NUM-0005", "Cannot convert float to int without a rounding policy. Use Int.Floor(value), Int.Ceil(value), Int.Round(value), or Int.Truncate(value).", name.IdentifierToken);
                    conversion = new BoundErrorExpression();
                    return true;
                }
                return false;
            }

            if (call.Target is not MemberAccessExpressionSyntax { Target: NameExpressionSyntax typeName } member)
            {
                return false;
            }

            if (typeName.IdentifierToken.Text == "String" && member.NameToken.Text == "From")
            {
                conversion = BindStringConversionArgument(call, member.NameToken);
                return true;
            }
            if (typeName.IdentifierToken.Text == "Float" && member.NameToken.Text == "From")
            {
                conversion = BindFloatConversion(call, member.NameToken);
                return true;
            }
            if (typeName.IdentifierToken.Text != "Int")
            {
                return false;
            }

            BoundNumericConversionKind? kind = member.NameToken.Text switch
            {
                "Floor" => BoundNumericConversionKind.IntFloor,
                "Ceil" => BoundNumericConversionKind.IntCeil,
                "Round" => BoundNumericConversionKind.IntRound,
                "Truncate" => BoundNumericConversionKind.IntTruncate,
                _ => null,
            };
            if (kind is not null)
            {
                conversion = BindIntRoundingConversion(call, member.NameToken, kind.Value);
                return true;
            }
            if (member.NameToken.Text == "From")
            {
                Report("COPE-NUM-0005", "Int.From accepts only int identity values. Convert float values with Int.Floor, Int.Ceil, Int.Round, or Int.Truncate.", member.NameToken);
                conversion = new BoundErrorExpression();
                return true;
            }
            return false;
        }

        private BoundExpression BindStringConversionArgument(CallExpressionSyntax call, SyntaxToken anchor)
        {
            if (call.Arguments.Count != 1)
            {
                Report("COPE-NUM-0003", "String.From expects exactly one argument.", anchor);
                return new BoundErrorExpression();
            }
            return BindStringConversion(BindExpression(call.Arguments[0]), anchor, false);
        }

        private BoundExpression BindStringConversion(BoundExpression operand, SyntaxToken anchor, bool interpolation)
        {
            if (operand.Type == PrimitiveTypeSymbol.Error) return new BoundErrorExpression();
            if (operand.Type == PrimitiveTypeSymbol.String)
            {
                return operand;
            }
            if (operand.Type == PrimitiveTypeSymbol.Boolean || TypeFacts.IsNumeric(operand.Type))
            {
                return new BoundNumericConversionExpression(BoundNumericConversionKind.StringFrom, operand, PrimitiveTypeSymbol.String);
            }
            string action = interpolation ? "interpolate" : "convert";
            Report("COPE-NUM-0004", $"Cannot {action} value of type '{operand.Type.Name}' as a canonical string. String.From supports string, boolean, int, and float.", anchor);
            return new BoundErrorExpression();
        }

        private BoundExpression BindFloatConversion(CallExpressionSyntax call, SyntaxToken anchor)
        {
            if (call.Arguments.Count != 1)
            {
                Report("COPE-NUM-0003", "Float.From expects exactly one argument.", anchor);
                return new BoundErrorExpression();
            }
            BoundExpression operand = BindExpression(call.Arguments[0]);
            if (TypeFacts.IsFloat(operand.Type)) return operand;
            if (TypeFacts.IsInt(operand.Type)) return new BoundNumericConversionExpression(BoundNumericConversionKind.IntToFloat, operand, PrimitiveTypeSymbol.Float);
            Report("COPE-NUM-0006", $"Cannot convert '{operand.Type.Name}' to float. Float.From supports int and float values; parsing text is not part of conversion.", anchor);
            return new BoundErrorExpression();
        }

        private BoundExpression BindIntRoundingConversion(CallExpressionSyntax call, SyntaxToken anchor, BoundNumericConversionKind kind)
        {
            if (call.Arguments.Count != 1)
            {
                Report("COPE-NUM-0003", $"{anchor.Text} expects exactly one argument.", anchor);
                return new BoundErrorExpression();
            }
            BoundExpression operand = BindExpression(call.Arguments[0]);
            if (!TypeFacts.IsFloat(operand.Type))
            {
                Report("COPE-NUM-0007", $"Int.{anchor.Text} requires float, got '{operand.Type.Name}'.", anchor);
                return new BoundErrorExpression();
            }
            return new BoundNumericConversionExpression(kind, operand, PrimitiveTypeSymbol.Int);
        }

        private void ReportMissingNativeMap(SyntaxToken anchor)
        {
            if (_missingNativeMapReported)
            {
                return;
            }
            _missingNativeMapReported = true;
            ReportRepair("COPE-COLLECTION-0001", "Construct a map with MutableMap<K, V>() and freeze() it into a read-only Map<K, V>; 'new' is not a Copeland construction form.", anchor,
                "MutableMap<K, V>()", "construction-form");
        }

        private TypeSymbol BindCollectionType(GenericTypeSyntax syntax)
        {
            string name = syntax.Identifier.Text;
            bool isMap = name is "Map" or "MutableMap";
            int expected = isMap ? 2 : 1;
            if (syntax.TypeArguments.Count != expected)
            {
                Report("COPE-COLLECTION-0002", isMap ? $"{name} expects a key type and a value type." : $"{name} expects one element type.", syntax.Identifier);
                return PrimitiveTypeSymbol.Error;
            }
            TypeSymbol key = BindType(syntax.TypeArguments[0], syntax.Identifier, "COPE-COLLECTION-0002", "collection key");
            if (key == PrimitiveTypeSymbol.Error || !IsCollectionKey(key, syntax.Identifier))
            {
                return PrimitiveTypeSymbol.Error;
            }
            bool isMutable = name.StartsWith("Mutable", StringComparison.Ordinal);
            if (!isMap)
            {
                return new SetTypeSymbol(key, isMutable);
            }
            TypeSymbol value = BindType(syntax.TypeArguments[1], syntax.Identifier, "COPE-COLLECTION-0002", "map value");
            if (value == PrimitiveTypeSymbol.Error)
            {
                return PrimitiveTypeSymbol.Error;
            }
            ValidateRuntimeValueType(value, syntax.Identifier, "Map value");
            return new MapTypeSymbol(key, value, isMutable);
        }

        // Keys and set elements compare by value on every backend: int, string or boolean.
        private bool IsCollectionKey(TypeSymbol type, SyntaxToken anchor)
        {
            if (TypeFacts.IsInt(type) || type == PrimitiveTypeSymbol.String || type == PrimitiveTypeSymbol.Boolean)
            {
                return true;
            }
            Report("COPE-COLLECTION-0003", $"'{type.Name}' cannot be a map key or set element; use int, string or boolean, which compare by value on every backend.", anchor);
            return false;
        }

        private BoundExpression? BindCollectionConstruction(GenericCallExpressionSyntax call)
        {
            if (call.Target is not NameExpressionSyntax { IdentifierToken.Text: "MutableMap" or "MutableSet" } name)
            {
                return null;
            }
            bool isMap = name.IdentifierToken.Text == "MutableMap";
            if (call.TypeArguments.Count != (isMap ? 2 : 1) || call.Arguments.Count != 0)
            {
                Report("COPE-COLLECTION-0002", isMap ? "MutableMap<K, V>() expects a key type, a value type and no arguments." : "MutableSet<T>() expects one element type and no arguments.", name.IdentifierToken);
                return new BoundErrorExpression();
            }
            TypeSymbol key = BindType(call.TypeArguments[0], call.LessToken, "COPE-COLLECTION-0002", "collection key");
            if (key == PrimitiveTypeSymbol.Error || !IsCollectionKey(key, name.IdentifierToken))
            {
                return new BoundErrorExpression();
            }
            TypeSymbol created;
            if (isMap)
            {
                TypeSymbol value = BindType(call.TypeArguments[1], call.LessToken, "COPE-COLLECTION-0002", "map value");
                if (value == PrimitiveTypeSymbol.Error)
                {
                    return new BoundErrorExpression();
                }
                ValidateRuntimeValueType(value, name.IdentifierToken, "Map value");
                created = new MapTypeSymbol(key, value, isMutable: true);
            }
            else
            {
                created = new SetTypeSymbol(key, isMutable: true);
            }
            var create = new FunctionSymbol(name.IdentifierToken.Text, [], created)
            {
                NativeOperation = isMap ? Copeland.TS.Mir.MirNativeOperation.MapCreate : Copeland.TS.Mir.MirNativeOperation.SetCreate,
            };
            return new BoundCallExpression(create, []);
        }

        private BoundExpression CollectionCall(string name, Copeland.TS.Mir.MirNativeOperation operation, TypeSymbol result, params (BoundExpression Value, TypeSymbol Type)[] arguments)
        {
            var parameters = arguments.Select((argument, index) => new ParameterSymbol("argument" + index, argument.Type)).ToArray();
            var function = new FunctionSymbol(name, parameters, result) { NativeOperation = operation };
            return new BoundCallExpression(function, arguments.Select(argument => argument.Value).ToArray());
        }

        private BoundExpression? BindCollectionMethod(CallExpressionSyntax call, MemberAccessExpressionSyntax member, BoundExpression receiver)
        {
            string method = member.NameToken.Text;
            if (receiver.Type is MapTypeSymbol map)
            {
                (string Name, int Arity, bool Mutating)? shape = method switch
                {
                    "set" => ("set", 2, true),
                    "get" => ("get", 1, false),
                    "has" => ("has", 1, false),
                    "keys" => ("keys", 0, false),
                    "values" => ("values", 0, false),
                    "freeze" => ("freeze", 0, true),
                    _ => null,
                };
                if (shape is null)
                {
                    Report("COPE-COLLECTION-0004", $"{map.Name} supports set, get, has, keys, values, freeze and size; '{method}' is not available.", member.NameToken);
                    return new BoundErrorExpression();
                }
                if (!CheckCollectionCall(call, member, shape.Value.Arity, shape.Value.Mutating, map.IsMutable, map.Name))
                {
                    return new BoundErrorExpression();
                }
                BoundExpression? key = shape.Value.Arity > 0 ? BindCollectionArgument(call.Arguments[0], map.KeyType) : null;
                if (shape.Value.Arity > 0 && key is null)
                {
                    return new BoundErrorExpression();
                }
                switch (method)
                {
                    case "set":
                        BoundExpression? value = BindCollectionArgument(call.Arguments[1], map.ValueType);
                        return value is null
                            ? new BoundErrorExpression()
                            : CollectionCall("MutableMap.set", Copeland.TS.Mir.MirNativeOperation.MapSet, PrimitiveTypeSymbol.Void, (receiver, map), (key!, map.KeyType), (value, map.ValueType));
                    case "get":
                        return CollectionCall("Map.get", Copeland.TS.Mir.MirNativeOperation.MapGet, GetOrCreateOptionType(map.ValueType), (receiver, map), (key!, map.KeyType));
                    case "has":
                        return CollectionCall("Map.has", Copeland.TS.Mir.MirNativeOperation.MapHas, PrimitiveTypeSymbol.Boolean, (receiver, map), (key!, map.KeyType));
                    case "keys":
                        return CollectionCall("Map.keys", Copeland.TS.Mir.MirNativeOperation.MapKeys, new ArrayTypeSymbol(map.KeyType), (receiver, map));
                    case "values":
                        return CollectionCall("Map.values", Copeland.TS.Mir.MirNativeOperation.MapValues, new ArrayTypeSymbol(map.ValueType), (receiver, map));
                    default:
                        return CollectionCall("MutableMap.freeze", Copeland.TS.Mir.MirNativeOperation.MapFreeze, new MapTypeSymbol(map.KeyType, map.ValueType, isMutable: false), (receiver, map));
                }
            }
            if (receiver.Type is SetTypeSymbol set)
            {
                (string Name, int Arity, bool Mutating)? shape = method switch
                {
                    "add" => ("add", 1, true),
                    "has" => ("has", 1, false),
                    "values" => ("values", 0, false),
                    "freeze" => ("freeze", 0, true),
                    _ => null,
                };
                if (shape is null)
                {
                    Report("COPE-COLLECTION-0004", $"{set.Name} supports add, has, values, freeze and size; '{method}' is not available.", member.NameToken);
                    return new BoundErrorExpression();
                }
                if (!CheckCollectionCall(call, member, shape.Value.Arity, shape.Value.Mutating, set.IsMutable, set.Name))
                {
                    return new BoundErrorExpression();
                }
                BoundExpression? element = shape.Value.Arity > 0 ? BindCollectionArgument(call.Arguments[0], set.ElementType) : null;
                if (shape.Value.Arity > 0 && element is null)
                {
                    return new BoundErrorExpression();
                }
                return method switch
                {
                    "add" => CollectionCall("MutableSet.add", Copeland.TS.Mir.MirNativeOperation.SetAdd, PrimitiveTypeSymbol.Void, (receiver, set), (element!, set.ElementType)),
                    "has" => CollectionCall("Set.has", Copeland.TS.Mir.MirNativeOperation.SetHas, PrimitiveTypeSymbol.Boolean, (receiver, set), (element!, set.ElementType)),
                    "values" => CollectionCall("Set.values", Copeland.TS.Mir.MirNativeOperation.SetValues, new ArrayTypeSymbol(set.ElementType), (receiver, set)),
                    _ => CollectionCall("MutableSet.freeze", Copeland.TS.Mir.MirNativeOperation.SetFreeze, new SetTypeSymbol(set.ElementType, isMutable: false), (receiver, set)),
                };
            }
            return null;
        }

        private bool CheckCollectionCall(CallExpressionSyntax call, MemberAccessExpressionSyntax member, int arity, bool mutating, bool isMutable, string typeName)
        {
            if (mutating && !isMutable)
            {
                Report("COPE-COLLECTION-0005", $"{typeName} is read-only; '{member.NameToken.Text}' needs the Mutable form it was frozen from.", member.NameToken);
                return false;
            }
            if (call.Arguments.Count != arity)
            {
                Report("COPE-COLLECTION-0004", $"{typeName}.{member.NameToken.Text} expects {arity} argument{(arity == 1 ? "" : "s")}.", call.OpenParenToken);
                return false;
            }
            return true;
        }

        private BoundExpression? BindCollectionArgument(ExpressionSyntax syntax, TypeSymbol expected)
        {
            BoundExpression value = BindExpression(syntax, expected);
            if (value.Type == PrimitiveTypeSymbol.Error)
            {
                return null;
            }
            if (!IsAssignable(expected, value.Type))
            {
                ReportTypeMismatch("COPE-TYPE-0005", expected, value.Type, InferenceAnchor(syntax));
                return null;
            }
            return value;
        }

        private BoundExpression BindNew(NewExpressionSyntax expression)
        {
            if (expression.Target is NameExpressionSyntax { IdentifierToken.Text: "Map" or "MutableMap" } map)
            {
                ReportMissingNativeMap(map.IdentifierToken);
                return new BoundErrorExpression();
            }

            if (expression.Target is NameExpressionSyntax name
                && _classTypes.ContainsKey(name.IdentifierToken.Text))
            {
                Report(
                    "COPE-CLASS-0013",
                    $"Class '{name.IdentifierToken.Text}' uses pure call construction. Write '{name.IdentifierToken.Text}(...)' instead of 'new {name.IdentifierToken.Text}(...)'.",
                    expression.NewKeyword);
                return new BoundErrorExpression();
            }

            Type? type = null;
            if (expression.TypeArguments.Count > 0 && expression.Target is NameExpressionSyntax genericName)
            {
                type = CloseGenericClrType(genericName.IdentifierToken, expression.TypeArguments);
                if (type is null) return new BoundErrorExpression();
            }
            else if (!TryResolveClrTypeReference(expression.Target, out type))
            {
                Report("COPE-CLR-0001", "CLR constructor target was not found. CLR 'using' directives resolve only CLR namespaces and types.", expression.NewKeyword);
                return new BoundErrorExpression();
            }

            if (!CopelandClrReflection.IsEnabled)
            {
                ReportClrInteropUnavailable(expression.NewKeyword);
                return new BoundErrorExpression();
            }

            ConstructorInfo[] publicConstructors = type!.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(_clrResolver.IsMemberVisible)
                .ToArray();
            if (publicConstructors.Length == 0
                && type.GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Length > 0)
            {
                Report("COPE-CLR-0004", $"CLR constructor '{type.FullName}' is inaccessible.", expression.NewKeyword);
                return new BoundErrorExpression();
            }

            return BindClrInvocation(
                expression.Arguments,
                expression.OpenParenToken,
                publicConstructors.Cast<MethodBase>(),
                receiver: null,
                memberDisplayName: type.FullName ?? type.Name);
        }

        private BoundExpression BindClrMethodCall(CallExpressionSyntax call, Type declaringType, BoundExpression? receiver, SyntaxToken memberName)
        {
            if (!CopelandClrReflection.IsEnabled)
            {
                ReportClrInteropUnavailable(memberName);
                return new BoundErrorExpression();
            }

            BindingFlags dispatchFlags = receiver is null ? BindingFlags.Static : BindingFlags.Instance;
            MethodInfo[] publicMethods = declaringType
                .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | dispatchFlags)
                .Where(method => string.Equals(method.Name, memberName.Text, StringComparison.Ordinal)
                    && !method.IsSpecialName
                    && _clrResolver.IsMemberVisible(method))
                .ToArray();
            if (publicMethods.Length == 0
                && declaringType.GetMethods(BindingFlags.NonPublic | dispatchFlags).Any(method => string.Equals(method.Name, memberName.Text, StringComparison.Ordinal)))
            {
                Report("COPE-CLR-0004", $"CLR member '{declaringType.FullName}.{memberName.Text}' is inaccessible.", memberName);
                return new BoundErrorExpression();
            }

            return BindClrInvocation(call.Arguments, call.OpenParenToken, publicMethods.Cast<MethodBase>(), receiver, declaringType.FullName + "." + memberName.Text);
        }

        private BoundExpression BindClrInvocation(
            IReadOnlyList<ExpressionSyntax> argumentSyntax,
            SyntaxToken anchor,
            IEnumerable<MethodBase> members,
            BoundExpression? receiver,
            string memberDisplayName)
        {
            MethodBase[] candidates = members.ToArray();
            BoundExpression[] arguments = BindClrArguments(argumentSyntax, candidates);
            var applicable = new List<(MethodBase Member, IReadOnlyList<TypeSymbol> GenericArguments)>();
            var unsupportedShape = false;

            foreach (MethodBase candidateMember in candidates)
            {
                if (!TryGetClrInvocationShape(candidateMember, arguments, out IReadOnlyList<TypeSymbol> candidateGenericArguments, out bool shapeUnsupported))
                {
                    unsupportedShape |= shapeUnsupported;
                    continue;
                }

                applicable.Add((candidateMember, candidateGenericArguments));
            }

            if (applicable.Count == 0)
            {
                string diagnosticId = unsupportedShape ? "COPE-CLR-0007" : "COPE-CLR-0005";
                string message = unsupportedShape
                    ? $"CLR member '{memberDisplayName}' has an unsupported member or type shape for CTS-CLR-M1."
                    : $"No applicable CLR overload for '{memberDisplayName}' with ({string.Join(", ", arguments.Select(argument => argument.Type.Name))}).";
                Report(diagnosticId, message, anchor);
                return new BoundErrorExpression();
            }

            if (applicable.Count > 1)
            {
                Report("COPE-CLR-0006", $"CLR overload resolution for '{memberDisplayName}' is ambiguous for ({string.Join(", ", arguments.Select(argument => argument.Type.Name))}).", anchor);
                return new BoundErrorExpression();
            }

            (MethodBase selectedMember, IReadOnlyList<TypeSymbol> selectedGenericArguments) = applicable[0];
            if (!TryProjectClrInvocationReturnType(selectedMember, selectedGenericArguments, out TypeSymbol resultType))
            {
                Report("COPE-CLR-0007", $"CLR return type for '{memberDisplayName}' is not supported by CTS-CLR-M1.", anchor);
                return new BoundErrorExpression();
            }

            RecordSemanticCall(CreateClrCallableIdentity(selectedMember), ReflectedCallKind.External, anchor, null);
            return new BoundClrInvocationExpression(selectedMember, receiver, selectedGenericArguments, arguments, resultType);
        }

        private BoundExpression[] BindClrArguments(IReadOnlyList<ExpressionSyntax> argumentSyntax, IReadOnlyList<MethodBase> candidates)
        {
            if (candidates.Count != 1)
            {
                return argumentSyntax.Select(argument => BindExpression(argument)).ToArray();
            }

            ParameterInfo[] parameters = candidates[0].GetParameters();
            return argumentSyntax.Select((argument, index) =>
            {
                TypeSymbol? expected = index < parameters.Length && TryProjectClrType(parameters[index].ParameterType, out TypeSymbol projected)
                    ? projected
                    : null;
                return BindExpression(argument, expected);
            }).ToArray();
        }

        private bool TryGetClrInvocationShape(MethodBase member, IReadOnlyList<BoundExpression> arguments, out IReadOnlyList<TypeSymbol> genericArguments, out bool shapeUnsupported)
        {
            genericArguments = [];
            shapeUnsupported = false;
            ParameterInfo[] parameters = member.GetParameters();
            int requiredParameterCount = parameters.Count(parameter => !parameter.IsOptional);
            if (arguments.Count < requiredParameterCount
                || arguments.Count > parameters.Length
                || parameters.Any(parameter => parameter.ParameterType.IsByRef || parameter.IsOut || parameter.GetCustomAttributes(typeof(ParamArrayAttribute), inherit: false).Length > 0))
            {
                shapeUnsupported = parameters.Any(parameter => parameter.ParameterType.IsByRef || parameter.IsOut);
                return false;
            }

            var substitutions = new Dictionary<Type, TypeSymbol>();
            if (member is MethodInfo method && method.IsGenericMethodDefinition)
            {
                foreach ((ParameterInfo parameter, BoundExpression argument) in parameters.Zip(arguments))
                {
                    if (parameter.ParameterType.IsGenericParameter)
                    {
                        if (substitutions.TryGetValue(parameter.ParameterType, out TypeSymbol? existing)
                            && !TypeFacts.AreEquivalent(existing, argument.Type))
                        {
                            return false;
                        }

                        substitutions[parameter.ParameterType] = argument.Type;
                    }
                    else if (!IsClrArgumentCompatible(argument.Type, parameter.ParameterType))
                    {
                        return false;
                    }
                }

                if (method.GetGenericArguments().Any(argument => !substitutions.ContainsKey(argument)))
                {
                    shapeUnsupported = true;
                    return false;
                }

                genericArguments = method.GetGenericArguments().Select(argument => substitutions[argument]).ToArray();
                return true;
            }

            if (member is MethodInfo nonGeneric && nonGeneric.ContainsGenericParameters)
            {
                shapeUnsupported = true;
                return false;
            }

            return parameters.Zip(arguments).All(pair => IsClrArgumentCompatible(pair.Second.Type, pair.First.ParameterType));
        }

        private bool TryProjectClrInvocationReturnType(MethodBase member, IReadOnlyList<TypeSymbol> genericArguments, out TypeSymbol projected)
        {
            if (member is ConstructorInfo constructor)
            {
                return TryProjectClrType(constructor.DeclaringType!, out projected);
            }

            MethodInfo method = (MethodInfo)member;
            if (!method.IsGenericMethodDefinition || !method.ReturnType.IsGenericParameter)
            {
                return TryProjectClrType(method.ReturnType, out projected);
            }

            int ordinal = method.ReturnType.GenericParameterPosition;
            projected = genericArguments[ordinal];
            return true;
        }

        private static bool IsClrArgumentCompatible(TypeSymbol source, Type target)
        {
            if (target == typeof(long) && source == PrimitiveTypeSymbol.Long)
            {
                return true;
            }
            if (target == typeof(int) && source == PrimitiveTypeSymbol.Int)
            {
                return true;
            }

            if (target == typeof(double) && TypeFacts.IsFloat(source))
            {
                return true;
            }

            if (target == typeof(string) && source == PrimitiveTypeSymbol.String)
            {
                return true;
            }

            if (target == typeof(bool) && source == PrimitiveTypeSymbol.Boolean)
            {
                return true;
            }

            if (target.IsArray && target.GetArrayRank() == 1 && source is ArrayTypeSymbol array)
            {
                return IsClrArgumentCompatible(array.ElementType, target.GetElementType()!);
            }

            return source is ClrTypeSymbol clr && clr.RuntimeType == target;
        }

        private bool TryProjectClrType(Type type, out TypeSymbol projected)
        {
            if (type == typeof(void)) { projected = PrimitiveTypeSymbol.Void; return true; }
            if (type == typeof(string)) { projected = PrimitiveTypeSymbol.String; return true; }
            if (type == typeof(bool)) { projected = PrimitiveTypeSymbol.Boolean; return true; }
            if (type == typeof(int)) { projected = PrimitiveTypeSymbol.Int; return true; }
            if (type == typeof(long)) { projected = PrimitiveTypeSymbol.Long; return true; }
            if (type == typeof(double)) { projected = PrimitiveTypeSymbol.Float; return true; }
            if (type == typeof(float) || type == typeof(short) || type == typeof(byte) || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort) || type == typeof(sbyte)) { projected = PrimitiveTypeSymbol.Error; return false; }
            if (type.IsArray && type.GetArrayRank() == 1 && TryProjectClrType(type.GetElementType()!, out TypeSymbol element)) { projected = new ArrayTypeSymbol(element); return true; }
            if (type.IsGenericParameter) { projected = PrimitiveTypeSymbol.Error; return false; }
            if (type == typeof(object) || type.IsEnum || Nullable.GetUnderlyingType(type) is not null || type.IsPointer || type.IsByRef || type.ContainsGenericParameters) { projected = PrimitiveTypeSymbol.Error; return false; }
            if (_clrResolver.IsTypeVisible(type)) { projected = new ClrTypeSymbol(type); return true; }
            projected = PrimitiveTypeSymbol.Error;
            return false;
        }


        private void BindClrUsingDirectives(CompilationUnitSyntax root)
        {
            foreach (ClrUsingDirectiveSyntax directive in root.Members.OfType<ClrUsingDirectiveSyntax>())
            {
                if (!_clrResolver.IsAvailable)
                {
                    ReportClrInteropUnavailable(directive.NameParts[0]);
                    continue;
                }

                string qualifiedName = directive.QualifiedName;
                IReadOnlyList<Type> exactTypes = _clrResolver.FindTypes(qualifiedName);
                IReadOnlyList<Type> namespaceTypes = _clrResolver.FindTypesInNamespace(qualifiedName);
                if (exactTypes.Count == 0 && namespaceTypes.Count == 0)
                {
                    Report("COPE-CLR-0001", $"CLR namespace or type '{qualifiedName}' was not found in the supplied framework/reference metadata.", directive.NameParts[0]);
                    continue;
                }

                if (namespaceTypes.Count > 0)
                {
                    _clrNamespaces.Add(qualifiedName);
                }

                foreach (Type type in exactTypes)
                {
                    AddClrImportedType(type, directive.NameParts[^1]);
                }

                foreach (Type type in namespaceTypes)
                {
                    AddClrImportedType(type, directive.NameParts[^1]);
                }
            }
        }

        private void ReportClrInteropUnavailable(SyntaxToken anchor)
            => Report("COPE-CLR-0011", "CLR interop requires a managed Copeland compiler targeting .NET.", anchor);

        private void AddClrImportedType(Type type, SyntaxToken anchor)
        {
            if (HasLocalClrConflict(type.Name))
            {
                Report("COPE-CLR-0009", $"CLR-imported type '{type.Name}' conflicts with a local Copeland declaration.", anchor);
                return;
            }

            if (!_clrImportedTypes.TryGetValue(type.Name, out List<Type>? candidates))
            {
                candidates = [];
                _clrImportedTypes.Add(type.Name, candidates);
            }

            if (!candidates.Contains(type))
            {
                candidates.Add(type);
            }
        }

        private bool HasLocalClrConflict(string name)
            => _recordTypes.ContainsKey(name)
                || _classTypes.ContainsKey(name)
                || _enumTypes.ContainsKey(name)
                || _tableTypes.ContainsKey(name)
                || _aliases.ContainsKey(name)
                || _interfaces.ContainsKey(name)
                || _global.TryLookup(name, out _)
                || _tree.Root.Members.OfType<FunctionDeclarationSyntax>().Any(function => function.Identifier.Text == name);

        private bool TryResolveClrTypeReference(ExpressionSyntax syntax, out Type? type)
        {
            type = null;
            if (!_clrResolver.IsAvailable || !TryGetQualifiedName(syntax, out string qualifiedName, out SyntaxToken anchor))
            {
                return false;
            }

            if (!qualifiedName.Contains('.', StringComparison.Ordinal))
            {
                if (!_clrImportedTypes.TryGetValue(qualifiedName, out List<Type>? candidates))
                {
                    return false;
                }

                if (candidates.Count != 1)
                {
                    Report("COPE-CLR-0002", $"CLR type '{qualifiedName}' is ambiguous across imported CLR namespaces: {string.Join(", ", candidates.Select(candidate => candidate.FullName))}.", anchor);
                    return false;
                }

                type = candidates[0];
                return true;
            }

            IReadOnlyList<Type> exact = _clrResolver.FindTypes(qualifiedName);
            if (exact.Count == 1)
            {
                type = exact[0];
                return true;
            }

            if (exact.Count > 1)
            {
                Report("COPE-CLR-0002", $"CLR type '{qualifiedName}' is ambiguous across supplied references.", anchor);
            }

            return false;
        }

        private static bool TryGetQualifiedName(ExpressionSyntax syntax, out string name, out SyntaxToken anchor)
        {
            var parts = new Stack<string>();
            anchor = new SyntaxToken(SyntaxKind.IdentifierToken, 0, string.Empty, null);
            ExpressionSyntax current = syntax;
            while (current is MemberAccessExpressionSyntax member)
            {
                parts.Push(member.NameToken.Text);
                anchor = member.NameToken;
                current = member.Target;
            }

            if (current is not NameExpressionSyntax root)
            {
                name = string.Empty;
                return false;
            }

            parts.Push(root.IdentifierToken.Text);
            anchor = root.IdentifierToken;
            name = string.Join('.', parts);
            return true;
        }

        private void BindCopelandPackageImports(CompilationUnitSyntax root)
        {
            foreach (ImportDeclarationSyntax import in root.Members.OfType<ImportDeclarationSyntax>())
            {
                SyntaxToken[] tokens = import.Tokens.ToArray();
                SyntaxToken? moduleToken = tokens.LastOrDefault(token => token.Kind == SyntaxKind.StringToken);
                if (moduleToken?.Value is not string specifier || IsRelativeSpecifier(specifier) || IsPortableHostSpecifier(specifier))
                {
                    continue;
                }

                if (!_packageContracts.TryGetModules(specifier, out IReadOnlyList<CopelandPackageModuleContract>? candidates))
                {
                    continue;
                }

                if (candidates.Count != 1)
                {
                    string owners = string.Join(", ", _packageContracts.Contracts
                        .Where(contract => contract.Modules.Any(module => module.Specifier == specifier))
                        .Select(contract => contract.PackageId)
                        .OrderBy(id => id, StringComparer.Ordinal));
                    Report("COPE-PACKAGE-0006", $"Copeland module '{specifier}' is ambiguous across NuGet package contracts: {owners}.", moduleToken);
                    continue;
                }

                if (_npmResolver.TryGetPackage(specifier, out CopelandNpmPackageContract? npmPackage) && npmPackage is not null)
                {
                    Report("COPE-PACKAGE-0006", $"Copeland module '{specifier}' is ambiguous between NuGet package contract '{_packageContracts.Contracts.Single(contract => contract.Modules.Contains(candidates[0])).PackageId}' and npm contract '{npmPackage.PackageName}'.", moduleToken);
                    continue;
                }

                CopelandPackageModuleContract module = candidates[0];
                CopelandPackageContract owner = _packageContracts.Contracts.Single(contract => contract.Modules.Contains(module));
                if (_packageBackend != CopelandPackageBackend.Clr || module.ClrRealization is null)
                {
                    string backend = _packageBackend == CopelandPackageBackend.JavaScriptNode ? "Node" : _packageBackend == CopelandPackageBackend.JavaScriptBrowser ? "browser" : "CLR";
                    string available = module.ClrRealization is null ? "none" : "clr.binary";
                    Report("COPE-PACKAGE-0007", $"Copeland module '{specifier}' from package '{owner.PackageId}' has no realization for {backend}; available realizations: {available}.", moduleToken);
                    continue;
                }

                int open = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.OpenBraceToken);
                int close = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.CloseBraceToken);
                if (open < 0 || close <= open)
                {
                    Report("COPE-PACKAGE-0008", "Copeland package imports must use named imports of the form 'import { name } from \"module\"'.", tokens[0]);
                    continue;
                }

                for (int index = open + 1; index < close; index += 1)
                {
                    SyntaxToken exportToken = tokens[index];
                    if (exportToken.Kind != SyntaxKind.IdentifierToken)
                    {
                        continue;
                    }

                    SyntaxToken localToken = exportToken;
                    if (index + 2 < close && tokens[index + 1].Text == "as" && tokens[index + 2].Kind == SyntaxKind.IdentifierToken)
                    {
                        localToken = tokens[index + 2];
                        index += 2;
                    }

                    CopelandPackageExportContract? export = module.Exports.SingleOrDefault(candidate => candidate.Name == exportToken.Text);
                    if (export is null)
                    {
                        Report("COPE-PACKAGE-0009", $"Copeland module '{specifier}' from package '{owner.PackageId}' has no named export '{exportToken.Text}'.", exportToken);
                        continue;
                    }
                    if (export.Kind != "function")
                    {
                        Report("COPE-PACKAGE-0010", $"Copeland package export '{export.Name}' from module '{specifier}' has unsupported kind '{export.Kind}'. M1 supports only functions.", exportToken);
                        continue;
                    }

                    if (!TryBindCopelandPackageFunction(owner, module, export, localToken, out CopelandPackageFunctionSymbol? function))
                    {
                        continue;
                    }
                    CopelandPackageFunctionSymbol resolvedFunction = function!;
                    if (_global.TryLookup(localToken.Text, out Symbol? existing))
                    {
                        if (existing is CopelandPackageFunctionSymbol existingPackage && existingPackage.StableIdentity == resolvedFunction.StableIdentity)
                        {
                            continue;
                        }
                        Report("COPE-PACKAGE-0011", $"Imported Copeland package binding '{localToken.Text}' conflicts with an existing declaration.", localToken);
                        continue;
                    }

                    _global.TryDeclare(resolvedFunction);
                    _packageImports.Add(new BoundPackageImport(resolvedFunction));
                }
            }
        }

        private bool TryBindCopelandPackageFunction(
            CopelandPackageContract owner,
            CopelandPackageModuleContract module,
            CopelandPackageExportContract export,
            SyntaxToken anchor,
            out CopelandPackageFunctionSymbol? function)
        {
            function = null;
            if (!CopelandClrReflection.IsEnabled)
            {
                ReportClrInteropUnavailable(anchor);
                return false;
            }

            CopelandClrBinaryRealization realization = module.ClrRealization!;
            Type[] types = _clrResolver.FindTypes(realization.AssemblyIdentity, export.ClrType).ToArray();
            if (types.Length != 1)
            {
                Report("COPE-PACKAGE-0012", $"Copeland package '{owner.PackageId}' contract for module '{module.Specifier}' names CLR facade '{export.ClrType}' in assembly '{realization.AssemblyIdentity}', but that public type was not resolved exactly once.", anchor);
                return false;
            }

            TypeSymbol[] parameterTypes = export.Parameters.Select(parameter => ResolveCopelandPackageType(parameter.Type, anchor)).ToArray();
            TypeSymbol returnType = ResolveCopelandPackageType(export.ReturnType, anchor);
            if (parameterTypes.Any(type => type == PrimitiveTypeSymbol.Error) || returnType == PrimitiveTypeSymbol.Error)
            {
                return false;
            }

            MethodInfo[] methods = types[0].GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(method => method.Name == export.ClrMethod && method.GetParameters().Length == parameterTypes.Length)
                .Where(method => IsCopelandPackageMethodShape(method, parameterTypes, returnType))
                .ToArray();
            if (methods.Length != 1)
            {
                Report("COPE-PACKAGE-0013", $"Copeland package '{owner.PackageId}' contract/binary mismatch for '{module.Specifier}' export '{export.Name}': expected public static {export.ClrType}.{export.ClrMethod} with the declared signature.", anchor);
                return false;
            }

            function = new CopelandPackageFunctionSymbol(
                anchor.Text,
                owner.PackageId,
                module.Specifier,
                module.NominalScope,
                export.Name,
                export.Parameters.Select((parameter, index) => new ParameterSymbol(parameter.Name, parameterTypes[index])).ToArray(),
                returnType,
                methods[0]);
            return true;
        }

        private bool IsCopelandPackageMethodShape(MethodInfo method, IReadOnlyList<TypeSymbol> parameterTypes, TypeSymbol returnType)
        {
            ParameterInfo[] parameters = method.GetParameters();
            return parameters.Select((parameter, index) => IsClrArgumentCompatible(parameterTypes[index], parameter.ParameterType)).All(result => result)
                && TryProjectClrType(method.ReturnType, out TypeSymbol projectedReturn)
                && projectedReturn == returnType;
        }

        private TypeSymbol ResolveCopelandPackageType(string type, SyntaxToken anchor)
        {
            return type switch
            {
                "int" => PrimitiveTypeSymbol.Int,
                "float" => PrimitiveTypeSymbol.Float,
                "string" => PrimitiveTypeSymbol.String,
                "boolean" => PrimitiveTypeSymbol.Boolean,
                "void" => PrimitiveTypeSymbol.Void,
                _ => ReportUnsupportedCopelandPackageType(type, anchor),
            };
        }

        private TypeSymbol ReportUnsupportedCopelandPackageType(string type, SyntaxToken anchor)
        {
            Report("COPE-PACKAGE-0014", $"Copeland package contract type '{type}' is unsupported in M1. Supported function contract types are int, float, string, boolean, and void.", anchor);
            return PrimitiveTypeSymbol.Error;
        }

        private BoundExpression BindCopelandPackageCall(CallExpressionSyntax call, CopelandPackageFunctionSymbol function)
        {
            if (call.Arguments.Count != function.Parameters.Count)
            {
                Report("COPE-TYPE-0004", $"Argument count mismatch: expected {function.Parameters.Count}, got {call.Arguments.Count}.", call.OpenParenToken);
            }
            BoundExpression[] arguments = call.Arguments.Select((argument, index) => BindExpression(argument, index < function.Parameters.Count ? function.Parameters[index].Type : null)).ToArray();
            for (int index = 0; index < Math.Min(arguments.Length, function.Parameters.Count); index += 1)
            {
                if (!IsAssignable(function.Parameters[index].Type, arguments[index].Type))
                {
                    ReportTypeMismatch("COPE-TYPE-0005", function.Parameters[index].Type, arguments[index].Type, call.OpenParenToken);
                }
            }
            if (call.Arguments.Count != function.Parameters.Count)
            {
                return new BoundErrorExpression();
            }
            RecordSemanticCall(CreateClrCallableIdentity(function.Method), ReflectedCallKind.External, call.OpenParenToken, null);
            return new BoundClrInvocationExpression(function.Method, null, [], arguments, function.ReturnType);
        }

        private static bool IsRelativeSpecifier(string specifier)
            => specifier.StartsWith("./", StringComparison.Ordinal) || specifier.StartsWith("../", StringComparison.Ordinal);

        private void BindNpmImports(CompilationUnitSyntax root)
        {
            foreach (ImportDeclarationSyntax import in root.Members.OfType<ImportDeclarationSyntax>())
            {
                SyntaxToken[] tokens = import.Tokens.ToArray();
                SyntaxToken? module = tokens.LastOrDefault(token => token.Kind == SyntaxKind.StringToken);
                if (module?.Value is not string packageName)
                {
                    Report("COPE-NPM-0001", "npm imports require a string package specifier.", tokens[0]);
                    continue;
                }
                if (packageName.StartsWith("./", StringComparison.Ordinal)
                    || packageName.StartsWith("../", StringComparison.Ordinal))
                {
                    Report(
                        "COPE-MODULE-0001",
                        $"Relative import '{packageName}' is not supported because Copeland has no source-module resolver. Keep related declarations in one Copeland file or compose generated file-module APIs from C#; npm imports require a declared package contract.",
                        module);
                    continue;
                }
                if (IsPortableHostSpecifier(packageName))
                {
                    continue;
                }
                // A declared native package module owns its bare specifier.
                // It never falls through into npm semantics after partial or
                // failed export binding.
                if (_packageContracts.TryGetModules(packageName, out _))
                {
                    continue;
                }
                if (!_npmResolver.TryGetPackage(packageName, out CopelandNpmPackageContract? package) || package is null)
                {
                    if (_hostResolver.TryGetModule(packageName, out _))
                    {
                        continue;
                    }
                    Report("COPE-NPM-0001", $"npm package '{packageName}' is unavailable in project configuration.", module);
                    continue;
                }
                if (!package.IsMaterialized)
                {
                    Report("COPE-NPM-0007", $"npm package '{packageName}' has a valid contract but no available runtime materialization.", module);
                    continue;
                }
                int open = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.OpenBraceToken);
                int close = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.CloseBraceToken);
                if (open < 0 || close <= open || tokens.Skip(close + 1).FirstOrDefault(token => token.Text == "from") is null)
                {
                    Report("COPE-NPM-0002", "Only named npm imports of the form 'import { name } from \"package\"' are supported.", tokens[0]);
                    continue;
                }
                SyntaxToken[] importTokens = tokens.Skip(open + 1).Take(close - open - 1).ToArray();
                for (int index = 0; index < importTokens.Length; index++)
                {
                    SyntaxToken exportToken = importTokens[index];
                    if (exportToken.Kind != SyntaxKind.IdentifierToken)
                    {
                        continue;
                    }

                    SyntaxToken localToken = exportToken;
                    if (index + 2 < importTokens.Length
                        && importTokens[index + 1].Kind == SyntaxKind.IdentifierToken
                        && string.Equals(importTokens[index + 1].Text, "as", StringComparison.Ordinal)
                        && importTokens[index + 2].Kind == SyntaxKind.IdentifierToken)
                    {
                        localToken = importTokens[index + 2];
                        index += 2;
                    }

                    if (package.Exports.Count == 0 && package.ComponentExports.Count == 0)
                    {
                        Report("COPE-NPM-0006", $"npm package '{packageName}' is declared but exposes no supported static contract.", exportToken);
                        continue;
                    }

                    if (localToken.Text.StartsWith("__cope_", StringComparison.Ordinal))
                    {
                        Report("COPE-NPM-0008", $"npm binding '{localToken.Text}' conflicts with compiler-reserved JavaScript helper names.", localToken);
                        continue;
                    }

                    CopelandNpmFunctionContract? export = package.Exports.SingleOrDefault(candidate => candidate.ExportName == exportToken.Text);
                    if (export is null && package.ComponentExports.Any(candidate => candidate.ExportName == exportToken.Text))
                    {
                        continue;
                    }
                    if (export is null)
                    {
                        Report("COPE-NPM-0003", $"npm package '{packageName}' has no supported named export '{exportToken.Text}'.", exportToken);
                        continue;
                    }
                    TypeSymbol[] parameters = export.ParameterTypes.Select(type => ResolveNpmType(type, exportToken)).ToArray();
                    TypeSymbol result = ResolveNpmType(export.ResultType, exportToken);
                    TypeSymbol? remoteError = export.RemoteErrorType is null ? null : ResolveNpmType(export.RemoteErrorType, exportToken);
                    var symbol = new NpmFunctionSymbol(localToken.Text, package.PackageName, package.Version, export.ExportName, parameters.Select((type, parameterIndex) => new ParameterSymbol("arg" + parameterIndex, type)).ToArray(), result, remoteError, export.IsPromise, package.IsAvailableToJavaScript, package.IsAvailableToClrSidecar);
                    if (_global.TryLookup(symbol.Name, out Symbol? existing))
                    {
                        if (existing is NpmFunctionSymbol existingNpm
                            && existingNpm.PackageName == symbol.PackageName
                            && existingNpm.PackageVersion == symbol.PackageVersion
                            && existingNpm.ExportName == symbol.ExportName)
                        {
                            continue;
                        }

                        Report("COPE-NPM-0004", $"Imported npm binding '{localToken.Text}' conflicts with an existing declaration.", localToken);
                        continue;
                    }
                    if (!_global.TryDeclare(symbol))
                    {
                        Report("COPE-NPM-0004", $"Imported npm binding '{localToken.Text}' conflicts with an existing declaration.", localToken);
                        continue;
                    }
                    _npmImports.Add(new BoundNpmImport(symbol));
                }

                BindNpmComponents(package, packageName!, tokens);
            }
        }

        private void BindNpmComponents(CopelandNpmPackageContract package, string packageName, IReadOnlyList<SyntaxToken> tokens)
        {
            SyntaxToken[] tokenArray = tokens.ToArray();
            int open = Array.FindIndex(tokenArray, token => token.Kind == SyntaxKind.OpenBraceToken);
            int close = Array.FindIndex(tokenArray, token => token.Kind == SyntaxKind.CloseBraceToken);
            if (open < 0 || close <= open)
            {
                return;
            }

            SyntaxToken[] importTokens = tokens.Skip(open + 1).Take(close - open - 1).ToArray();
            for (int index = 0; index < importTokens.Length; index++)
            {
                SyntaxToken exportToken = importTokens[index];
                if (exportToken.Kind != SyntaxKind.IdentifierToken)
                {
                    continue;
                }

                SyntaxToken localToken = exportToken;
                if (index + 2 < importTokens.Length
                    && importTokens[index + 1].Kind == SyntaxKind.IdentifierToken
                    && string.Equals(importTokens[index + 1].Text, "as", StringComparison.Ordinal)
                    && importTokens[index + 2].Kind == SyntaxKind.IdentifierToken)
                {
                    localToken = importTokens[index + 2];
                    index += 2;
                }

                CopelandNpmComponentContract? contract = package.ComponentExports.SingleOrDefault(candidate => candidate.ExportName == exportToken.Text);
                if (contract is null)
                {
                    continue;
                }

                var properties = contract.ComponentProperties
                    .Select(property => new NpmComponentPropertySymbol(property.PropertyName, ResolveNpmType(property.TypeName, exportToken), property.IsRequired))
                    .ToArray();
                var members = contract.CompoundMembers
                    .Select(member => new NpmComponentMemberSymbol(
                        member.MemberName,
                        localToken.Text,
                        package.PackageName,
                        package.Version,
                        contract.ExportName,
                        member.Properties.Select(property => new NpmComponentPropertySymbol(property.PropertyName, ResolveNpmType(property.TypeName, exportToken), property.IsRequired)).ToArray(),
                        package.IsAvailableToJavaScript,
                        member.DefaultSlot))
                    .ToArray();
                var symbol = new NpmComponentSymbol(
                    localToken.Text,
                    package.PackageName,
                    package.Version,
                    contract.ExportName,
                    properties,
                    members,
                    package.IsAvailableToJavaScript,
                    contract.Renderer,
                    contract.DefaultSlot,
                    contract.PresentationHost);
                if (_global.TryLookup(symbol.Name, out Symbol? existing))
                {
                    if (existing is NpmComponentSymbol existingComponent
                        && existingComponent.PackageName == symbol.PackageName
                        && existingComponent.PackageVersion == symbol.PackageVersion
                        && existingComponent.ExportName == symbol.ExportName)
                    {
                        continue;
                    }

                    Report("COPE-NPM-0004", $"Imported npm binding '{localToken.Text}' conflicts with an existing declaration.", localToken);
                    continue;
                }

                if (!_global.TryDeclare(symbol))
                {
                    Report("COPE-NPM-0004", $"Imported npm binding '{localToken.Text}' conflicts with an existing declaration.", localToken);
                    continue;
                }

                _npmComponentImports.Add(new BoundNpmComponentImport(symbol));
            }
        }

        private void BindJavaScriptHostImports(CompilationUnitSyntax root)
        {
            foreach (ImportDeclarationSyntax import in root.Members.OfType<ImportDeclarationSyntax>())
            {
                SyntaxToken[] tokens = import.Tokens.ToArray();
                SyntaxToken? module = tokens.LastOrDefault(token => token.Kind == SyntaxKind.StringToken);
                if (module?.Value is not string moduleSpecifier
                    || IsPortableHostSpecifier(moduleSpecifier)
                    || !_hostResolver.TryGetModule(moduleSpecifier, out CopelandJavaScriptHostModuleContract? hostModule)
                    || hostModule is null)
                {
                    continue;
                }

                int open = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.OpenBraceToken);
                int close = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.CloseBraceToken);
                if (open < 0 || close <= open || tokens.Skip(close + 1).FirstOrDefault(token => token.Text == "from") is null)
                {
                    Report("COPE-HOST-0001", "JavaScript host imports must use named imports of the form 'import { name } from \"host\"'.", tokens[0]);
                    continue;
                }

                SyntaxToken[] importTokens = tokens.Skip(open + 1).Take(close - open - 1).ToArray();
                for (int index = 0; index < importTokens.Length; index += 1)
                {
                    SyntaxToken exportToken = importTokens[index];
                    if (exportToken.Kind != SyntaxKind.IdentifierToken)
                    {
                        continue;
                    }

                    SyntaxToken localToken = exportToken;
                    if (index + 2 < importTokens.Length
                        && importTokens[index + 1].Kind == SyntaxKind.IdentifierToken
                        && string.Equals(importTokens[index + 1].Text, "as", StringComparison.Ordinal)
                        && importTokens[index + 2].Kind == SyntaxKind.IdentifierToken)
                    {
                        localToken = importTokens[index + 2];
                        index += 2;
                    }

                    CopelandJavaScriptHostFunctionContract? export = hostModule.Exports.SingleOrDefault(candidate => candidate.ExportName == exportToken.Text);
                    if (export is null)
                    {
                        Report("COPE-HOST-0002", $"JavaScript host module '{moduleSpecifier}' has no declared export '{exportToken.Text}'.", exportToken);
                        continue;
                    }

                    var typeParameters = new List<TypeParameterSymbol>();
                    var hostTypeParameters = new Dictionary<string, TypeParameterTypeSymbol>(StringComparer.Ordinal);
                    for (int typeParameterIndex = 0; typeParameterIndex < export.TypeParameters.Count; typeParameterIndex++)
                    {
                        string typeParameterName = export.TypeParameters[typeParameterIndex];
                        if (!hostTypeParameters.TryAdd(typeParameterName, new TypeParameterTypeSymbol(typeParameterName, typeParameterIndex)))
                        {
                            Report("COPE-HOST-0004", $"JavaScript host export '{export.ExportName}' declares duplicate type parameter '{typeParameterName}'.", exportToken);
                            continue;
                        }

                        typeParameters.Add(new TypeParameterSymbol(typeParameterName, hostTypeParameters[typeParameterName], new RequirementSet([], [])));
                    }

                    TypeSymbol[] parameters = export.ParameterTypes.Select(type => ResolveJavaScriptHostType(type, exportToken, hostTypeParameters)).ToArray();
                    TypeSymbol result = ResolveJavaScriptHostType(export.ResultType, exportToken, hostTypeParameters);
                    var symbol = new JavaScriptHostFunctionSymbol(
                        localToken.Text,
                        hostModule.ModuleSpecifier,
                        export.ExportName,
                        parameters.Select((type, parameterIndex) => new ParameterSymbol("arg" + parameterIndex, type)).ToArray(),
                        result,
                        typeParameters);
                    if (_global.TryLookup(symbol.Name, out _))
                    {
                        Report("COPE-HOST-0002", $"JavaScript host binding '{localToken.Text}' conflicts with an existing declaration.", localToken);
                        continue;
                    }

                    if (!_global.TryDeclare(symbol))
                    {
                        Report("COPE-HOST-0002", $"JavaScript host binding '{localToken.Text}' conflicts with an existing declaration.", localToken);
                        continue;
                    }

                    _javaScriptHostImports.Add(new BoundJavaScriptHostImport(symbol));
                }
            }
        }

        private TypeSymbol ResolveJavaScriptHostType(
            CopelandJavaScriptHostType type,
            SyntaxToken anchor,
            IReadOnlyDictionary<string, TypeParameterTypeSymbol>? typeParameters = null)
            => type switch
            {
                CopelandJavaScriptHostType.Primitive { Name: "int" } => PrimitiveTypeSymbol.Int,
                CopelandJavaScriptHostType.Primitive { Name: "string" } => PrimitiveTypeSymbol.String,
                CopelandJavaScriptHostType.Primitive { Name: "void" } => PrimitiveTypeSymbol.Void,
                CopelandJavaScriptHostType.Named { Name: "ReactMountElement" } when _projectTypes == CopelandProjectTypeSet.ReactComponents => ReactMountElementTypeSymbol.Instance,
                CopelandJavaScriptHostType.Named { Name: "VueNode" } when IsVuePresentation || IsCopelandPresentation => VueNodeTypeSymbol.Instance,
                CopelandJavaScriptHostType.Named { Name: "View" } when IsCopelandPresentation => ViewTypeSymbol.Instance,
                CopelandJavaScriptHostType.Named { Name: "ReactNode" } when _projectTypes == CopelandProjectTypeSet.ReactComponents || IsCopelandPresentation => ReactNodeTypeSymbol.Instance,
                CopelandJavaScriptHostType.Callable callable => new CallableTypeSymbol(
                    callable.Parameters.Select((parameter, index) => new CallableParameterTypeSymbol("arg" + index, ResolveJavaScriptHostType(parameter, anchor, typeParameters))).ToArray(),
                    ResolveJavaScriptHostType(callable.ReturnType, anchor, typeParameters)),
                CopelandJavaScriptHostType.TypeParameter parameter when typeParameters is not null && typeParameters.TryGetValue(parameter.Name, out TypeParameterTypeSymbol? resolved) => resolved,
                _ => ReportUnsupportedJavaScriptHostType(type, anchor),
            };

        private TypeSymbol ReportUnsupportedJavaScriptHostType(CopelandJavaScriptHostType type, SyntaxToken anchor)
        {
            Report("COPE-HOST-0004", $"JavaScript host contract type '{type}' is unsupported. Host contracts permit declared primitives, callable values, export-local type parameters, and selected opaque renderer identities.", anchor);
            return PrimitiveTypeSymbol.Error;
        }

        private BoundExpression BindJavaScriptHostCall(CallExpressionSyntax call, JavaScriptHostFunctionSymbol host)
        {
            if (call.Arguments.Count != host.Parameters.Count)
            {
                Report("COPE-TYPE-0004", $"Argument count mismatch: expected {host.Parameters.Count}, got {call.Arguments.Count}.", call.OpenParenToken);
            }

            BoundExpression[] arguments = call.Arguments
                .Select((argument, index) => BindExpression(argument, index < host.Parameters.Count ? host.Parameters[index].Type : null))
                .ToArray();
            for (int index = 0; index < Math.Min(arguments.Length, host.Parameters.Count); index += 1)
            {
                if (!IsAssignable(host.Parameters[index].Type, arguments[index].Type))
                {
                    ReportTypeMismatch("COPE-TYPE-0005", host.Parameters[index].Type, arguments[index].Type, call.OpenParenToken);
                }
            }

            RecordSemanticCall(
                CreateExternalCallableIdentity(
                    "javascript:" + host.ModuleSpecifier + "#" + host.ExportName,
                    host.Name,
                    host.ModuleSpecifier + "#" + host.ExportName,
                    host.Parameters.Select(parameter => parameter.Type.Name)),
                ReflectedCallKind.External,
                call.OpenParenToken,
                null);
            return new BoundJavaScriptHostCallExpression(host, arguments);
        }

        private TypeSymbol ResolveNpmType(string name, SyntaxToken anchor)
        {
            if ((IsVuePresentation || IsCopelandPresentation) && name == "VueNode") return VueNodeTypeSymbol.Instance;
            if (IsCopelandPresentation && name == "View") return ViewTypeSymbol.Instance;
            if (_projectTypes.HasFlag(CopelandProjectTypeSet.ReactComponents) || IsCopelandPresentation)
            {
                if (name == "ReactNode") return ReactNodeTypeSymbol.Instance;
                if (name == "ReactRoot") return ReactRootTypeSymbol.Instance;
                if (name == "ReactMountElement") return ReactMountElementTypeSymbol.Instance;
            }
            if (TryResolveNpmCallableType(name, anchor, out TypeSymbol? callable))
            {
                return callable!;
            }
            if (name.EndsWith("[]", StringComparison.Ordinal))
            {
                string elementName = name[..^2];
                if (elementName.EndsWith("[]", StringComparison.Ordinal))
                {
                    Report("COPE-NPM-0005", $"npm contract type '{name}' is unsupported; nested arrays are outside the M1 value surface.", anchor);
                    return PrimitiveTypeSymbol.Error;
                }

                return new ArrayTypeSymbol(ResolveNpmType(elementName, anchor));
            }
            if (name is "int") return PrimitiveTypeSymbol.Int;
            if (name is "float") return PrimitiveTypeSymbol.Float;
            if (name is "number") return PrimitiveTypeSymbol.Number;
            if (name is "string") return PrimitiveTypeSymbol.String;
            if (name is "boolean") return PrimitiveTypeSymbol.Boolean;
            if (name is "void") return PrimitiveTypeSymbol.Void;
            if (_recordTypes.TryGetValue(name, out RecordTypeSymbol? record) && record is not ClassTypeSymbol) return record;
            Report("COPE-NPM-0005", $"npm contract type '{name}' is unsupported or not a declared flat record.", anchor);
            return PrimitiveTypeSymbol.Error;
        }

        private bool TryResolveNpmCallableType(string name, SyntaxToken anchor, out TypeSymbol? result)
        {
            result = null;
            int arrow = name.IndexOf("=>", StringComparison.Ordinal);
            if (arrow <= 0)
            {
                return false;
            }

            string parameterText = name[..arrow].Trim();
            if (!parameterText.StartsWith("(", StringComparison.Ordinal) || !parameterText.EndsWith(")", StringComparison.Ordinal))
            {
                Report("COPE-NPM-0005", $"npm callable contract type '{name}' is malformed.", anchor);
                result = PrimitiveTypeSymbol.Error;
                return true;
            }

            string[] parameterNames = parameterText[1..^1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var parameters = new List<CallableParameterTypeSymbol>();
            for (int index = 0; index < parameterNames.Length; index++)
            {
                TypeSymbol parameterType = ResolveNpmType(parameterNames[index], anchor);
                parameters.Add(new CallableParameterTypeSymbol("arg" + index, parameterType));
            }

            result = new CallableTypeSymbol(parameters, ResolveNpmType(name[(arrow + 2)..].Trim(), anchor));
            return true;
        }

        private BoundExpression BindNpmCall(CallExpressionSyntax call, NpmFunctionSymbol npm)
        {
            if (call.Arguments.Count != npm.Parameters.Count) Report("COPE-TYPE-0004", $"Argument count mismatch: expected {npm.Parameters.Count}, got {call.Arguments.Count}.", call.OpenParenToken);
            BoundExpression[] arguments = call.Arguments.Select((argument, index) => BindExpression(argument, index < npm.Parameters.Count ? npm.Parameters[index].Type : null)).ToArray();
            for (int index = 0; index < Math.Min(arguments.Length, npm.Parameters.Count); index++)
                if (!IsAssignable(npm.Parameters[index].Type, arguments[index].Type)) ReportTypeMismatch("COPE-TYPE-0005", npm.Parameters[index].Type, arguments[index].Type, call.OpenParenToken);
            if (call.Arguments.Count != npm.Parameters.Count)
            {
                return new BoundErrorExpression();
            }

            if (npm.RemoteErrorType is null && !npm.IsPromise)
            {
                RecordSemanticCall(
                    CreateExternalCallableIdentity(
                        "npm:" + npm.PackageName + "@" + npm.PackageVersion + "#" + npm.ExportName,
                        npm.Name,
                        npm.PackageName + "#" + npm.ExportName,
                        npm.Parameters.Select(parameter => parameter.Type.Name)),
                    ReflectedCallKind.External,
                    call.OpenParenToken,
                    null);
                return new BoundNpmDirectCallExpression(npm, arguments);
            }

            if (npm.RemoteErrorType is null)
            {
                Report("COPE-NPM-0009", "Promise-returning npm functions require a declared remote error type in this profile.", call.OpenParenToken);
                return new BoundErrorExpression();
            }

            if (_schemaIdentity is null)
            {
                Report("COPE-NPM-0010", "Declare a constant $schema string before using promise or transport npm functions so their typed wire records have a stable schema identity.", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            RecordTypeSymbol argumentTupleType = GetOrCreateNpmTransportRecord("arguments", npm, npm.Parameters.Select(parameter => parameter.Type).ToArray());
            RecordTypeSymbol responseWrapperType = GetOrCreateNpmTransportRecord("response", npm, [npm.ResultType]);
            RecordTypeSymbol errorWrapperType = GetOrCreateNpmTransportRecord("error", npm, [npm.RemoteErrorType]);
            var argumentTuple = new BoundRecordConstructionExpression(
                argumentTupleType,
                arguments.Select((argument, index) => new BoundRecordFieldInitializer(argumentTupleType.Fields[index], argument)).ToArray());
            var responseWrapper = new BoundSyntheticTypeExpression(responseWrapperType);
            var errorWrapper = new BoundSyntheticTypeExpression(errorWrapperType);
            if (!TryGetOrCreateTsonEncodingPlan(argumentTuple, call.OpenParenToken, out BoundTsonEncodingPlan? requestPlan)
                || !TryGetOrCreateTsonEncodingPlan(responseWrapper, call.OpenParenToken, out BoundTsonEncodingPlan? responsePlan)
                || !TryGetOrCreateTsonEncodingPlan(errorWrapper, call.OpenParenToken, out BoundTsonEncodingPlan? errorPlan))
            {
                Report("COPE-NPM-0005", "npm function arguments, result, or remote error contain an unsupported transport value shape.", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            _usesTsonEncode = true;
            RecordSemanticCall(
                CreateExternalCallableIdentity(
                    "npm:" + npm.PackageName + "@" + npm.PackageVersion + "#" + npm.ExportName,
                    npm.Name,
                    npm.PackageName + "#" + npm.ExportName,
                    npm.Parameters.Select(parameter => parameter.Type.Name)),
                ReflectedCallKind.External,
                call.OpenParenToken,
                null);
            return new BoundNpmCallExpression(npm, arguments, argumentTuple, requestPlan!, responsePlan!, errorPlan!, responseWrapperType.Fields[0], errorWrapperType.Fields[0]);
        }

        private RecordTypeSymbol GetOrCreateNpmTransportRecord(string role, NpmFunctionSymbol npm, IReadOnlyList<TypeSymbol> fields)
        {
            string signature = string.Join("|", new[] { role, npm.PackageName, npm.PackageVersion, npm.ExportName }.Concat(fields.Select(field => field.Name)));
            if (_npmTransportRecords.TryGetValue(signature, out RecordTypeSymbol? existing))
            {
                return existing;
            }

            string identitySuffix = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(signature)))[..16].ToLowerInvariant();
            string name = "__NpmTransport_" + role + "_" + identitySuffix;
            string schemaIdentity = _schemaIdentity ?? throw new InvalidOperationException("npm transport records require validated schema metadata.");
            var record = new RecordTypeSymbol(name, new RecordTypeId(_nextRecordTypeId++), schemaIdentity + "#" + name);
            for (int index = 0; index < fields.Count; index++)
            {
                string fieldName = role == "arguments" ? "arg" + index : "value";
                record.AddField(new RecordFieldSymbol(fieldName, new RecordFieldId(record.Id, index), fields[index]));
            }

            _npmTransportRecords.Add(signature, record);
            _records.Add(new BoundRecordDeclaration(record));
            return record;
        }

        private BoundExpression BindClassConstructorCall(
            CallExpressionSyntax call,
            NameExpressionSyntax name,
            ClassTypeSymbol classType)
        {
            if (classType.Constructor is null)
            {
                Report("COPE-CLASS-0004", $"Class '{classType.Name}' has no valid primary constructor.", name.IdentifierToken);
                foreach (ExpressionSyntax argument in call.Arguments) _ = BindExpression(argument);
                return new BoundErrorExpression();
            }
            return BindKnownFunctionCall(call, classType.Constructor, "COPE-CLASS-0005");
        }

        private BoundExpression BindAssociatedFunctionCall(
            CallExpressionSyntax call,
            MemberAccessExpressionSyntax member,
            ClassTypeSymbol classType)
        {
            FunctionSymbol? function = classType.FindAssociatedFunction(member.NameToken.Text);
            if (function is null)
            {
                Report("COPE-CLASS-0006", $"Class '{classType.Name}' has no associated function '{member.NameToken.Text}'.", member.NameToken);
                foreach (ExpressionSyntax argument in call.Arguments) _ = BindExpression(argument);
                return new BoundErrorExpression();
            }
            if (!CanAccessClassMember(function.ClassOwner!, function.IsPublic))
            {
                Report("COPE-CLASS-0009", $"Private associated function '{classType.Name}.{function.MemberName}' is accessible only from code owned by '{classType.Name}'.", member.NameToken);
                foreach (ExpressionSyntax argument in call.Arguments) _ = BindExpression(argument);
                return new BoundErrorExpression();
            }
            if (function.IsGeneric)
            {
                return BindInferredGenericCall(call, function);
            }
            return BindKnownFunctionCall(call, function, "COPE-TYPE-0005");
        }

        private BoundExpression BindKnownFunctionCall(CallExpressionSyntax call, FunctionSymbol function, string typeMismatchId)
        {
            if (call.Arguments.Count != function.Parameters.Count)
            {
                Report("COPE-TYPE-0004", $"Argument count mismatch: expected {function.Parameters.Count}, got {call.Arguments.Count}.", call.OpenParenToken);
            }
            BoundExpression[] arguments = call.Arguments
                .Select((argument, index) => BindExpression(argument, index < function.Parameters.Count ? function.Parameters[index].Type : null))
                .ToArray();
            for (int index = 0; index < Math.Min(arguments.Length, function.Parameters.Count); index++)
            {
                if (!IsAssignable(function.Parameters[index].Type, arguments[index].Type))
                {
                    ReportTypeMismatch(
                        typeMismatchId,
                        function.Parameters[index].Type,
                        arguments[index].Type,
                        InferenceAnchor(call.Arguments[index]),
                        function.Parameters[index].AuthoredAliasName);
                }
            }
            return CreateDirectCall(function, arguments, call.OpenParenToken);
        }

        private BoundExpression BindInvoke(CallExpressionSyntax call, BoundExpression callee)
        {
            if (callee.Type is not CallableTypeSymbol callable)
            {
                foreach (var argument in call.Arguments) _ = BindExpression(argument);
                Report("COPE-CALL-0004", $"Cannot invoke non-callable value of type '{callee.Type.Name}'.", call.OpenParenToken);
                return new BoundErrorExpression();
            }

            if (call.Arguments.Count != callable.Parameters.Count)
            {
                Report("COPE-CALL-0005", $"Callable invocation argument count mismatch: expected {callable.Parameters.Count}, got {call.Arguments.Count}.", call.OpenParenToken);
            }

            var arguments = call.Arguments
                .Select((argument, index) => BindExpression(argument, index < callable.Parameters.Count ? callable.Parameters[index].Type : null))
                .ToArray();
            for (var index = 0; index < Math.Min(arguments.Length, callable.Parameters.Count); index++)
            {
                if (!IsAssignable(callable.Parameters[index].Type, arguments[index].Type))
                {
                    ReportTypeMismatch("COPE-CALL-0006", callable.Parameters[index].Type, arguments[index].Type, InferenceAnchor(call.Arguments[index]));
                }
            }

            RecordSemanticCall(null, ReflectedCallKind.Dynamic, call.OpenParenToken, "callable invocation");
            return new BoundInvokeExpression(callee, arguments, callable);
        }

        private sealed class InferenceSlot(TypeParameterSymbol parameter)
        {
            public TypeParameterSymbol Parameter { get; } = parameter;
            public TypeSymbol? Candidate { get; private set; }
            public SyntaxToken? FirstEvidence { get; private set; }
            public int EvidenceCount { get; private set; }
            public bool HasConflict { get; private set; }

            public bool AddEvidence(TypeSymbol candidate, SyntaxToken evidence, BinderImpl binder)
            {
                if (Candidate is null)
                {
                    Candidate = candidate;
                    FirstEvidence = evidence;
                    EvidenceCount = 1;
                    return true;
                }

                if (!TypeFacts.AreEquivalent(Candidate, candidate))
                {
                    if (!HasConflict)
                    {
                        binder.Report(
                            "COPE-INFER-0002",
                            $"Conflicting inference for '{Parameter.Name}': argument at {FirstEvidence!.Position} gives canonical '{Candidate.Name}', but argument at {evidence.Position} gives canonical '{candidate.Name}'. Use explicit type arguments only if one concrete type makes every argument valid.",
                            evidence);
                        HasConflict = true;
                    }

                    return false;
                }

                EvidenceCount++;
                if (EvidenceCount > MaxInferenceEvidencePerTypeParameter)
                {
                    binder.Report(
                        "COPE-INFER-0007",
                        $"Inference for '{Parameter.Name}' exceeded the {MaxInferenceEvidencePerTypeParameter} evidence-entry limit.",
                        evidence);
                    return false;
                }

                return true;
            }
        }

        private BoundExpression BindInferredGenericCall(CallExpressionSyntax call, FunctionSymbol function)
        {
            if (_currentFunction == function)
            {
                Report("COPE-GENERIC-0014", "Generic recursion is unsupported.", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            if (call.Arguments.Count != function.Parameters.Count)
            {
                Report("COPE-TYPE-0004", $"Argument count mismatch: expected {function.Parameters.Count}, got {call.Arguments.Count}.", call.OpenParenToken);
                return new BoundErrorExpression();
            }

            var slots = function.TypeParameters.Select(parameter => new InferenceSlot(parameter)).ToArray();
            var arguments = new BoundExpression[call.Arguments.Count];
            var deferred = new List<int>();
            bool failed = false;

            for (var index = 0; index < call.Arguments.Count; index++)
            {
                ExpressionSyntax argument = call.Arguments[index];
                if (RequiresInferenceContext(argument))
                {
                    deferred.Add(index);
                    continue;
                }

                BoundExpression bound = BindExpression(argument);
                arguments[index] = bound;
                failed |= !CollectInferenceEvidence(function.Parameters[index].Type, bound.Type, slots, InferenceAnchor(argument));
            }

            foreach (InferenceSlot slot in slots.Where(slot => slot.Candidate is null))
            {
                if (slot.Parameter.DefaultType is { } defaultType)
                {
                    slot.AddEvidence(defaultType, call.OpenParenToken, this);
                }
                else if (slot.Parameter.StaticType is not null && slot.Parameter.StaticDefault is not null)
                {
                    int index = Array.IndexOf(slots, slot);
                    slot.AddEvidence(BindHostStaticDefault(function.TypeParameters, slots.Select(item => item.Candidate).ToArray(), index, call.OpenParenToken), call.OpenParenToken, this);
                }
            }
            var unresolved = slots.Where(slot => slot.Candidate is null).ToArray();
            if (unresolved.Length > 0)
            {
                foreach (int index in deferred.ToArray())
                {
                    if (call.Arguments[index] is not ObjectLiteralExpressionSyntax
                        || !ContainsUnresolvedInferenceParameter(function.Parameters[index].Type, slots))
                    {
                        continue;
                    }

                    BoundExpression bound = BindExpression(call.Arguments[index]);
                    arguments[index] = bound;
                    failed |= !CollectInferenceEvidence(
                        function.Parameters[index].Type,
                        bound.Type,
                        slots,
                        InferenceAnchor(call.Arguments[index]));
                    deferred.Remove(index);
                }
                unresolved = slots.Where(slot => slot.Candidate is null).ToArray();
            }
            if (unresolved.Length > 0)
            {
                string names = string.Join(", ", unresolved.Select(slot => slot.Parameter.Name));
                string explicitArguments = string.Join(", ", function.TypeParameters.Select(parameter => parameter.Name));
                SyntaxToken anchor = deferred.Count > 0 ? InferenceAnchor(call.Arguments[deferred[0]]) : call.OpenParenToken;
                string contextDetail = deferred.Count > 0 ? DescribeMissingContext(call.Arguments[deferred[0]]) + " " : string.Empty;
                Report(
                    "COPE-INFER-0001",
                    $"Cannot infer type parameter{(unresolved.Length == 1 ? string.Empty : "s")} {names} for '{function.Name}'. {contextDetail}Provide explicit arguments, for example '{function.Name}<{explicitArguments}>(...)'.",
                    anchor);
                return new BoundErrorExpression();
            }

            if (failed || slots.Any(slot => slot.HasConflict)) return new BoundErrorExpression();

            TypeSymbol[] typeArguments = slots.Select(slot => slot.Candidate!).ToArray();
            try
            {
                foreach (TypeSymbol typeArgument in typeArguments)
                {
                    ValidateClosedTypeDepth(typeArgument, MaxClosedTypeDepth);
                }
            }
            catch (InvalidOperationException)
            {
                Report("COPE-GENERIC-0015", $"Generic instantiation exceeded the closed-type nesting limit of {MaxClosedTypeDepth}.", call.OpenParenToken);
                return new BoundErrorExpression();
            }

            for (var index = 0; index < typeArguments.Length; index++)
            {
                if (!Satisfies(SubstituteHostRequirements(function.TypeParameters[index].Requirements, HostSubstitutions(function.TypeParameters, typeArguments)), typeArguments[index], call.OpenParenToken))
                {
                    return new BoundErrorExpression();
                }
            }

            if (_currentFunction?.IsGeneric == true)
            {
                var map = HostSubstitutions(function.TypeParameters, typeArguments);
                foreach (int index in deferred)
                {
                    arguments[index] = BindExpression(call.Arguments[index], SubstituteType(function.Parameters[index].Type, map));
                }
                for (int index = 0; index < arguments.Length; index++)
                {
                    TypeSymbol expected = SubstituteType(function.Parameters[index].Type, map);
                    if (!IsAssignable(expected, arguments[index].Type))
                    {
                        ReportTypeMismatch("COPE-TYPE-0005", expected, arguments[index].Type, InferenceAnchor(call.Arguments[index]));
                    }
                }
                return new BoundOpenGenericCallExpression(function, typeArguments, arguments, SubstituteType(function.ReturnType, map), call.OpenParenToken);
            }
            BoundFunctionDeclaration specialization = GetOrCreateClosedInstantiation(function, typeArguments, call.OpenParenToken);
            if (specialization.Symbol.Name == "<error>") return new BoundErrorExpression();

            foreach (int index in deferred)
            {
                arguments[index] = BindExpression(call.Arguments[index], specialization.Symbol.Parameters[index].Type);
            }

            for (var index = 0; index < arguments.Length; index++)
            {
                if (!IsAssignable(specialization.Symbol.Parameters[index].Type, arguments[index].Type))
                {
                    ReportTypeMismatch("COPE-TYPE-0005", specialization.Symbol.Parameters[index].Type, arguments[index].Type, InferenceAnchor(call.Arguments[index]));
                    failed = true;
                }
            }

            return failed ? new BoundErrorExpression() : CreateDirectCall(specialization.Symbol, arguments, call.OpenParenToken);
        }

        private static bool ContainsUnresolvedInferenceParameter(
            TypeSymbol root,
            IReadOnlyList<InferenceSlot> slots)
        {
            var pending = new Stack<TypeSymbol>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                TypeSymbol type = pending.Pop();
                if (type is TypeParameterTypeSymbol parameter)
                {
                    InferenceSlot? slot = slots.FirstOrDefault(candidate => ReferenceEquals(candidate.Parameter.Type, parameter));
                    if (slot?.Candidate is null)
                    {
                        return true;
                    }
                    continue;
                }
                switch (type)
                {
                    case ArrayTypeSymbol array:
                        pending.Push(array.ElementType);
                        break;
                    case SpanTypeSymbol span:
                        pending.Push(span.ElementType);
                        break;
                    case ResultTypeSymbol result:
                        pending.Push(result.SuccessType);
                        pending.Push(result.ErrorType);
                        break;
                    case ColumnTypeSymbol column:
                        pending.Push(column.ElementType);
                        break;
                }
            }
            return false;
        }

        private bool CollectInferenceEvidence(TypeSymbol pattern, TypeSymbol actual, IReadOnlyList<InferenceSlot> slots, SyntaxToken anchor)
        {
            var worklist = new Stack<(TypeSymbol Pattern, TypeSymbol Actual, int Depth)>();
            worklist.Push((pattern, actual, 0));
            int steps = 0;
            bool succeeded = true;

            while (worklist.Count > 0)
            {
                var item = worklist.Pop();
                if (++steps > MaxInferenceMatchSteps)
                {
                    Report("COPE-INFER-0006", $"Generic inference exceeded the {MaxInferenceMatchSteps} structural matching-step limit.", anchor);
                    return false;
                }
                if (item.Depth > MaxInferenceMatchDepth)
                {
                    Report("COPE-INFER-0005", $"Generic inference exceeded the {MaxInferenceMatchDepth} structural matching-depth limit.", anchor);
                    return false;
                }

                if (item.Pattern is TypeParameterTypeSymbol typeParameter)
                {
                    InferenceSlot? slot = slots.FirstOrDefault(candidate => ReferenceEquals(candidate.Parameter.Type, typeParameter));
                    if (slot is null)
                    {
                        Report("COPE-INFER-0003", $"Generic inference encountered unsupported open type parameter '{typeParameter.Name}'.", anchor);
                        return false;
                    }
                    succeeded &= slot.AddEvidence(item.Actual, anchor, this);
                    continue;
                }

                switch (item.Pattern, item.Actual)
                {
                    case (RecordTypeSymbol { GenericDefinition: not null } expected, RecordTypeSymbol { GenericDefinition: not null } received)
                        when ReferenceEquals(expected.GenericDefinition, received.GenericDefinition):
                        for (int index = expected.GenericArguments.Count - 1; index >= 0; index--)
                            worklist.Push((expected.GenericArguments[index], received.GenericArguments[index], item.Depth + 1));
                        break;
                    case (ArrayTypeSymbol expected, ArrayTypeSymbol received):
                        worklist.Push((expected.ElementType, received.ElementType, item.Depth + 1));
                        break;
                    case (SpanTypeSymbol expected, SpanTypeSymbol received):
                        worklist.Push((expected.ElementType, received.ElementType, item.Depth + 1));
                        break;
                    case (SpanTypeSymbol expected, ArrayTypeSymbol received):
                        worklist.Push((expected.ElementType, received.ElementType, item.Depth + 1));
                        break;
                    case (ResultTypeSymbol expected, ResultTypeSymbol received):
                        worklist.Push((expected.ErrorType, received.ErrorType, item.Depth + 1));
                        worklist.Push((expected.SuccessType, received.SuccessType, item.Depth + 1));
                        break;
                    case (ColumnTypeSymbol expected, ColumnTypeSymbol received):
                        worklist.Push((expected.ElementType, received.ElementType, item.Depth + 1));
                        break;
                    default:
                        if (!TypeFacts.AreEquivalent(item.Pattern, item.Actual))
                        {
                            Report("COPE-INFER-0003", $"Generic inference structural mismatch: parameter pattern '{item.Pattern.Name}' does not exactly match argument type '{item.Actual.Name}'.", anchor);
                            return false;
                        }
                        break;
                }
            }

            return succeeded;
        }

        private static bool RequiresInferenceContext(ExpressionSyntax expression)
            => expression is ObjectLiteralExpressionSyntax
                || expression is ArrayLiteralExpressionSyntax { Elements.Count: 0 }
                || expression is CallExpressionSyntax
                {
                    Target: NameExpressionSyntax { IdentifierToken.Text: "ok" or "err" }
                };

        private static string DescribeMissingContext(ExpressionSyntax expression)
            => expression switch
            {
                ArrayLiteralExpressionSyntax => "An empty array provides no element-type evidence.",
                ObjectLiteralExpressionSyntax => "A contextual record literal could not provide independent type evidence.",
                CallExpressionSyntax => "A bare Result constructor provides incomplete Result evidence.",
                _ => "This argument requires a contextual parameter type."
            };

        private static SyntaxToken InferenceAnchor(ExpressionSyntax expression)
            => expression switch
            {
                ArrayLiteralExpressionSyntax array => array.OpenBracketToken,
                ObjectLiteralExpressionSyntax record => record.OpenBraceToken,
                CallExpressionSyntax call => call.OpenParenToken,
                LiteralExpressionSyntax literal => literal.LiteralToken,
                NameExpressionSyntax name => name.IdentifierToken,
                _ => expression.GetChildren().OfType<SyntaxToken>().FirstOrDefault()
                    ?? new SyntaxToken(SyntaxKind.BadToken, 0, "?", null)
            };

        private BoundExpression BindGenericCall(GenericCallExpressionSyntax call, TypeSymbol? contextualType)
        {
            if (call.Target is MemberAccessExpressionSyntax { NameToken.Text: "summarize" } summary)
            {
                BoundExpression? result = BindTableSummary(summary, call.Arguments, call.TypeArguments, contextualType);
                if (result is not null)
                {
                    return result;
                }
            }
            if (CopelandClrReflection.IsEnabled && call.Target is NameExpressionSyntax clrName
                && IsImportedGenericClrName(clrName.IdentifierToken.Text))
            {
                Type? closed = CloseGenericClrType(clrName.IdentifierToken, call.TypeArguments);
                if (closed is null) return new BoundErrorExpression();
                return BindClrInvocation(call.Arguments, call.OpenParenToken,
                    closed.GetConstructors().Where(_clrResolver.IsMemberVisible), null, closed.FullName ?? closed.Name);
            }

            if (BindCollectionConstruction(call) is { } collection)
            {
                return collection;
            }
            if (BindJsonDecode(call) is { } decoded)
            {
                return decoded;
            }
            if (call.Target is NameExpressionSyntax { IdentifierToken.Text: "MutableList" } listName)
            {
                if (call.TypeArguments.Count != 1 || call.Arguments.Count != 0)
                {
                    Report("COPE-ARRAY-0009", "MutableList<T>() expects one element type and no arguments.", listName.IdentifierToken);
                    return new BoundErrorExpression();
                }
                TypeSymbol elementType = BindType(call.TypeArguments[0], call.LessToken, "COPE-ARRAY-0009", "mutable list element");
                if (elementType == PrimitiveTypeSymbol.Error)
                {
                    return new BoundErrorExpression();
                }
                if (elementType == PrimitiveTypeSymbol.Void)
                {
                    Report("COPE-ARRAY-0009", "MutableList<T>() requires a value element type.", call.LessToken);
                    return new BoundErrorExpression();
                }
                var create = new FunctionSymbol("MutableList", [], new MutableArrayTypeSymbol(elementType, isGrowable: true))
                {
                    NativeOperation = Copeland.TS.Mir.MirNativeOperation.MutableListCreate,
                };
                return new BoundCallExpression(create, []);
            }
            if (call.Target is NameExpressionSyntax { IdentifierToken.Text: "MutableArray" } mutableArrayName)
            {
                if (call.TypeArguments.Count != 1 || call.Arguments.Count is not 1 and not 2)
                {
                    Report("COPE-ARRAY-0005", "MutableArray<T>(length[, initializer]) expects one element type, an int length, and optionally an immutable initializer value.", mutableArrayName.IdentifierToken);
                    return new BoundErrorExpression();
                }
                TypeSymbol elementType = BindType(call.TypeArguments[0], call.LessToken, "COPE-ARRAY-0005", "mutable array element");
                if (call.Arguments.Count == 1 && !TypeFacts.IsNumeric(elementType) && elementType != PrimitiveTypeSymbol.Boolean)
                {
                    Report("COPE-ARRAY-0008", $"MutableArray<{elementType.Name}> has no null-less default value. M0 fixed-length storage supports int, float/number, and boolean elements.", call.LessToken);
                    return new BoundErrorExpression();
                }
                BoundExpression length = BindExpression(call.Arguments[0], PrimitiveTypeSymbol.Int);
                if (length.Type != PrimitiveTypeSymbol.Int)
                {
                    Report("COPE-ARRAY-0006", "MutableArray length must have type int.", call.OpenParenToken);
                    return new BoundErrorExpression();
                }
                if (length is BoundUnaryExpression { OperatorKind: SyntaxKind.MinusToken }
                    || length is BoundLiteralExpression { Value: int value } && value < 0)
                {
                    Report("COPE-ARRAY-0006", "MutableArray length cannot be negative.", call.OpenParenToken);
                    return new BoundErrorExpression();
                }
                var arrayType = new MutableArrayTypeSymbol(elementType);
                if (call.Arguments.Count == 2)
                {
                    bool isReactValue = elementType == PresentationNodeType;
                    bool isDeferred = _currentFunction?.IsGeneric == true && ContainsOpenTypeParameter(elementType);
                    if (!IsFilledArrayElement(elementType) && !isReactValue && !isDeferred)
                    {
                        Report("COPE-ARRAY-0008", "MutableArray initializer elements must be primitive values, strings, immutable records or enums, or opaque ReactNode values. Use columnar arrays for computational storage.", call.LessToken);
                        return new BoundErrorExpression();
                    }
                    BoundExpression initializer = BindExpression(call.Arguments[1], elementType);
                    if (!IsAssignable(elementType, initializer.Type))
                    {
                        ReportTypeMismatch("COPE-TYPE-0005", elementType, initializer.Type, InferenceAnchor(call.Arguments[1]));
                        return new BoundErrorExpression();
                    }
                    var filledArrayFunction = new FunctionSymbol("MutableArray", [new ParameterSymbol("length", PrimitiveTypeSymbol.Int), new ParameterSymbol("initializer", elementType)], arrayType)
                    {
                        NativeOperation = Copeland.TS.Mir.MirNativeOperation.MutableArrayFilled,
                    };
                    return new BoundCallExpression(filledArrayFunction, [length, initializer]);
                }
                return new BoundMutableArrayConstructionExpression(length, arrayType);
            }
            if (call.Target is NameExpressionSyntax transportName
                && transportName.IdentifierToken.Text == "tsonCall")
            {
                return BindTsonTransport(call, transportName);
            }

            if (call.Target is NameExpressionSyntax hostName
                && _global.TryLookup(hostName.IdentifierToken.Text, out var hostSymbol)
                && hostSymbol is JavaScriptHostFunctionSymbol host)
            {
                return BindGenericJavaScriptHostCall(call, host);
            }

            FunctionSymbol? function = null;
            if (call.Target is NameExpressionSyntax name
                && _global.TryLookup(name.IdentifierToken.Text, out var symbol)
                && symbol is FunctionSymbol namedFunction)
            {
                function = namedFunction;
            }
            else if (call.Target is MemberAccessExpressionSyntax member
                && member.Target is NameExpressionSyntax className
                && _classTypes.TryGetValue(className.IdentifierToken.Text, out var classType))
            {
                function = classType.FindAssociatedFunction(member.NameToken.Text);
                if (function is null)
                {
                    Report("COPE-CLASS-0006", $"Class '{classType.Name}' has no associated function '{member.NameToken.Text}'.", member.NameToken);
                    return new BoundErrorExpression();
                }
                if (!CanAccessClassMember(classType, function.IsPublic))
                {
                    Report("COPE-CLASS-0009", $"Private associated function '{classType.Name}.{function.MemberName}' is accessible only from code owned by '{classType.Name}'.", member.NameToken);
                    return new BoundErrorExpression();
                }
            }
            if (function is null)
            {
                Report("COPE-GENERIC-0004", "Explicit type arguments require a named function.", call.LessToken);
                return new BoundErrorExpression();
            }
            if (!function.IsGeneric)
            {
                Report("COPE-GENERIC-0005", $"Function '{function.Name}' does not accept type arguments.", call.LessToken);
                return new BoundErrorExpression();
            }
            if (_currentFunction == function)
            {
                Report("COPE-GENERIC-0014", "Generic recursion is unsupported.", call.LessToken);
                return new BoundErrorExpression();
            }
            if (call.TypeArguments.Any(argument => argument is IdentifierTypeSyntax identifier && _interfaces.ContainsKey(identifier.Identifier.Text)))
            {
                foreach (var argument in call.TypeArguments.OfType<IdentifierTypeSyntax>().Where(argument => _interfaces.ContainsKey(argument.Identifier.Text)))
                {
                    Report("COPE-GENERIC-0008", $"Interface '{argument.Identifier.Text}' cannot be used as a generic type argument.", argument.Identifier);
                }

                return new BoundErrorExpression();
            }
            var typeArguments = BindHostArguments(function.TypeParameters, call.TypeArguments, call.LessToken);
            if (_currentFunction?.IsGeneric != true && typeArguments.Any(IsOpenOrIllegalTypeArgument))
            {
                Report("COPE-GENERIC-0008", "Generic type arguments must be closed value types.", call.LessToken);
                return new BoundErrorExpression();
            }
            try
            {
                foreach (var typeArgument in typeArguments)
                {
                    ValidateClosedTypeDepth(typeArgument, MaxClosedTypeDepth);
                }
            }
            catch (InvalidOperationException)
            {
                Report("COPE-GENERIC-0015", $"Generic instantiation exceeded the closed-type nesting limit of {MaxClosedTypeDepth}.", call.LessToken);
                return new BoundErrorExpression();
            }
            for (var index = 0; index < typeArguments.Length; index++)
            {
                if (!Satisfies(SubstituteHostRequirements(function.TypeParameters[index].Requirements, HostSubstitutions(function.TypeParameters, typeArguments)), typeArguments[index], call.LessToken))
                {
                    return new BoundErrorExpression();
                }
            }
            if (_currentFunction?.IsGeneric == true)
            {
                return BindHostOpenCall(function, typeArguments, call.Arguments, call.LessToken);
            }
            var specialization = GetOrCreateClosedInstantiation(function, typeArguments, call.LessToken);
            var arguments = call.Arguments.Select((argument, index) => BindExpression(argument, index < specialization.Symbol.Parameters.Count ? specialization.Symbol.Parameters[index].Type : null)).ToArray();
            if (arguments.Length != specialization.Symbol.Parameters.Count)
            {
                Report("COPE-TYPE-0004", $"Argument count mismatch: expected {specialization.Symbol.Parameters.Count}, got {arguments.Length}.", call.OpenParenToken);
            }
            for (var index = 0; index < Math.Min(arguments.Length, specialization.Symbol.Parameters.Count); index++)
            {
                if (!IsAssignable(specialization.Symbol.Parameters[index].Type, arguments[index].Type))
                {
                    ReportTypeMismatch("COPE-TYPE-0005", specialization.Symbol.Parameters[index].Type, arguments[index].Type, call.OpenParenToken);
                }
            }
            return CreateDirectCall(specialization.Symbol, arguments, call.OpenParenToken);
        }

        private BoundExpression BindGenericJavaScriptHostCall(
            GenericCallExpressionSyntax call,
            JavaScriptHostFunctionSymbol host)
        {
            if (!host.IsGeneric)
            {
                Report("COPE-GENERIC-0005", $"Function '{host.Name}' does not accept type arguments.", call.LessToken);
                return new BoundErrorExpression();
            }

            if (call.TypeArguments.Count != host.TypeParameters.Count)
            {
                Report("COPE-GENERIC-0007", $"Generic host function '{host.Name}' expects {host.TypeParameters.Count} type arguments, got {call.TypeArguments.Count}.", call.LessToken);
                return new BoundErrorExpression();
            }

            TypeSymbol[] typeArguments = call.TypeArguments
                .Select(argument => BindType(argument, call.LessToken, "COPE-GENERIC-0008", "type argument"))
                .ToArray();
            if (typeArguments.Any(IsOpenOrIllegalTypeArgument))
            {
                Report("COPE-GENERIC-0008", "Generic type arguments must be closed value types; interfaces and open type parameters are not allowed.", call.LessToken);
                return new BoundErrorExpression();
            }

            var substitutions = host.TypeParameters
                .Select((parameter, index) => new KeyValuePair<TypeSymbol, TypeSymbol>(parameter.Type, typeArguments[index]))
                .ToDictionary(pair => pair.Key, pair => pair.Value);
            var specialized = new JavaScriptHostFunctionSymbol(
                host.Name,
                host.ModuleSpecifier,
                host.ExportName,
                host.Parameters
                    .Select(parameter => new ParameterSymbol(parameter.Name, SubstituteType(parameter.Type, substitutions), parameter.AuthoredAliasName))
                    .ToArray(),
                SubstituteType(host.ReturnType, substitutions));

            if (call.Arguments.Count != specialized.Parameters.Count)
            {
                Report("COPE-TYPE-0004", $"Argument count mismatch: expected {specialized.Parameters.Count}, got {call.Arguments.Count}.", call.OpenParenToken);
            }

            BoundExpression[] arguments = call.Arguments
                .Select((argument, index) => BindExpression(argument, index < specialized.Parameters.Count ? specialized.Parameters[index].Type : null))
                .ToArray();
            for (int index = 0; index < Math.Min(arguments.Length, specialized.Parameters.Count); index++)
            {
                if (!IsAssignable(specialized.Parameters[index].Type, arguments[index].Type))
                {
                    ReportTypeMismatch("COPE-TYPE-0005", specialized.Parameters[index].Type, arguments[index].Type, call.OpenParenToken);
                }
            }

            RecordSemanticCall(
                CreateExternalCallableIdentity(
                    "javascript:" + specialized.ModuleSpecifier + "#" + specialized.ExportName,
                    specialized.Name,
                    specialized.ModuleSpecifier + "#" + specialized.ExportName,
                    specialized.Parameters.Select(parameter => parameter.Type.Name)),
                ReflectedCallKind.External,
                call.OpenParenToken,
                null);
            return new BoundJavaScriptHostCallExpression(specialized, arguments);
        }

        private BoundExpression BindTsonTransport(GenericCallExpressionSyntax call, NameExpressionSyntax intrinsicName)
        {
            if (call.TypeArguments.Count != 2 || call.Arguments.Count != 2)
            {
                foreach (ExpressionSyntax argument in call.Arguments)
                {
                    _ = BindExpression(argument);
                }
                Report("COPE-TSON-TRANSPORT-0001", "'tsonCall<Response, RemoteError>' requires two type arguments and two arguments: an operation string and a request record.", intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }

            TypeSymbol responseType = BindType(call.TypeArguments[0], call.LessToken, "COPE-TSON-TRANSPORT-0001", "response type");
            TypeSymbol remoteErrorType = BindType(call.TypeArguments[1], call.LessToken, "COPE-TSON-TRANSPORT-0001", "remote error type");
            BoundExpression operation = BindExpression(call.Arguments[0], PrimitiveTypeSymbol.String);
            BoundExpression request = BindExpression(call.Arguments[1]);
            if (!IsAssignable(PrimitiveTypeSymbol.String, operation.Type)
                || request.Type is not RecordTypeSymbol
                || responseType is not RecordTypeSymbol
                || remoteErrorType is not RecordTypeSymbol)
            {
                Report("COPE-TSON-TRANSPORT-0001", "'tsonCall' requires a string operation plus nominal record request, response, and remote-error types.", intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (_schemaIdentity is null)
            {
                Report("COPE-TSON-TRANSPORT-0002", "A compilation unit using 'tsonCall' requires one valid top-level '$schema' declaration.", intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (!TryGetOrCreateTsonEncodingPlan(request, intrinsicName.IdentifierToken, out BoundTsonEncodingPlan? requestPlan)
                || !TryGetOrCreateTsonEncodingPlan(new BoundSyntheticTypeExpression(responseType), intrinsicName.IdentifierToken, out BoundTsonEncodingPlan? responsePlan)
                || !TryGetOrCreateTsonEncodingPlan(new BoundSyntheticTypeExpression(remoteErrorType), intrinsicName.IdentifierToken, out BoundTsonEncodingPlan? remoteErrorPlan))
            {
                return new BoundErrorExpression();
            }
            _usesTsonEncode = true;
            var resultType = new ResultTypeSymbol(responseType, remoteErrorType);
            return new BoundTsonTransportExpression(operation, request, requestPlan!, responsePlan!, remoteErrorPlan!, new AsyncTypeSymbol(resultType));
        }

        private BoundExpression BindGenericFunctionReference(GenericFunctionReferenceExpressionSyntax reference)
        {
            FunctionSymbol? function = null;
            if (reference.Target is NameExpressionSyntax name
                && _scope.TryLookup(name.IdentifierToken.Text, out var symbol)
                && symbol is FunctionSymbol namedFunction)
            {
                function = namedFunction;
            }
            else if (reference.Target is MemberAccessExpressionSyntax member
                && member.Target is NameExpressionSyntax className
                && _classTypes.TryGetValue(className.IdentifierToken.Text, out var classType))
            {
                function = classType.FindAssociatedFunction(member.NameToken.Text);
                if (function is not null && !CanAccessClassMember(classType, function.IsPublic))
                {
                    Report("COPE-CLASS-0009", $"Private associated function '{classType.Name}.{function.MemberName}' is accessible only from code owned by '{classType.Name}'.", member.NameToken);
                    return new BoundErrorExpression();
                }
            }
            if (function is null)
            {
                Report("COPE-GENERIC-0004", "Explicit type arguments require an unshadowed named function.", reference.LessToken);
                return new BoundErrorExpression();
            }
            if (!function.IsGeneric)
            {
                Report("COPE-GENERIC-0005", $"Function '{function.Name}' does not accept type arguments.", reference.LessToken);
                return new BoundErrorExpression();
            }
            var typeArguments = BindHostArguments(function.TypeParameters, reference.TypeArguments, reference.LessToken);
            if (typeArguments.Any(IsOpenOrIllegalTypeArgument))
            {
                Report("COPE-GENERIC-0008", "Generic type arguments must be closed value types; interfaces and open type parameters are not allowed.", reference.LessToken);
                return new BoundErrorExpression();
            }
            try
            {
                foreach (var argument in typeArguments) ValidateClosedTypeDepth(argument, MaxClosedTypeDepth);
            }
            catch (InvalidOperationException)
            {
                Report("COPE-GENERIC-0015", $"Generic instantiation exceeded the closed-type nesting limit of {MaxClosedTypeDepth}.", reference.LessToken);
                return new BoundErrorExpression();
            }
            for (var index = 0; index < typeArguments.Length; index++)
            {
                if (!Satisfies(SubstituteHostRequirements(function.TypeParameters[index].Requirements,
                    HostSubstitutions(function.TypeParameters, typeArguments)), typeArguments[index], reference.LessToken)) return new BoundErrorExpression();
            }

            var specialization = GetOrCreateClosedInstantiation(function, typeArguments, reference.LessToken);
            return specialization.Symbol.Name == "<error>"
                ? new BoundErrorExpression()
                : new BoundFunctionReferenceExpression(specialization.Symbol);
        }

        private bool Satisfies(
            RequirementSet requirements,
            TypeSymbol candidate,
            SyntaxToken anchor,
            string? destinationTemplateName = null)
        {
            if (requirements.Fields.Count == 0) return true;
            TypeParameterSymbol? sourceParameter = candidate is TypeParameterTypeSymbol typeParameter
                ? _activeTypeParameters?.Values.FirstOrDefault(parameter => ReferenceEquals(parameter.Type, typeParameter))
                : null;
            IReadOnlyList<(string Name, TypeSymbol Type)> fields = sourceParameter is not null
                ? sourceParameter.Requirements.Fields.Select(field => (field.Name, field.Type)).ToArray()
                : candidate switch
            {
                ClassTypeSymbol @class => @class.Fields.Where(field => field.IsPublic).Select(field => (field.Name, field.Type)).ToArray(),
                RecordTypeSymbol record => record.Fields.Select(field => (field.Name, field.Type)).ToArray(),
                TableRowTypeSymbol row => row.Fields.Select(field => (field.Name, field.Type)).ToArray(),
                StructuralObjectTypeSymbol structural => structural.Fields.Select(field => (field.Name, field.Type)).ToArray(),
                _ => []
            };
            if (fields.Count == 0)
            {
                if (sourceParameter is not null && destinationTemplateName is not null)
                {
                    ReportForwardedConstraintFailure(
                        sourceParameter,
                        destinationTemplateName,
                        requirements,
                        requirements.Fields,
                        [],
                        anchor);
                    return false;
                }
                Report("COPE-REQUIREMENT-0005", $"Type '{candidate.Name}' cannot satisfy field requirements.", anchor);
                return false;
            }
            var missingFields = new List<RequirementFieldSymbol>();
            var mismatchedFields = new List<(RequirementFieldSymbol Requirement, TypeSymbol ActualType)>();
            foreach (var requirement in requirements.Fields)
            {
                var actual = fields.FirstOrDefault(field => field.Name == requirement.Name);
                if (actual.Name is null)
                {
                    missingFields.Add(requirement);
                    continue;
                }
                if (!TypeFacts.AreEquivalent(requirement.Type, actual.Type))
                {
                    mismatchedFields.Add((requirement, actual.Type));
                }
            }
            if (sourceParameter is not null
                && destinationTemplateName is not null
                && (missingFields.Count > 0 || mismatchedFields.Count > 0))
            {
                ReportForwardedConstraintFailure(
                    sourceParameter,
                    destinationTemplateName,
                    requirements,
                    missingFields,
                    mismatchedFields,
                    anchor);
                return false;
            }
            if (missingFields.Count > 0)
            {
                Report(
                    "COPE-REQUIREMENT-0006",
                    BuildRequirementFieldListMessage(
                        $"Type '{candidate.Name}' is missing required field",
                        missingFields.Select(field => $"{field.Name}: {field.Type.Name}").ToArray()),
                    anchor);
            }

            if (mismatchedFields.Count > 0)
            {
                var descriptions = mismatchedFields
                    .Select(item => $"{item.Requirement.Name}: required {item.Requirement.Type.Name}, actual {item.ActualType.Name}")
                    .ToArray();
                Report(
                    "COPE-REQUIREMENT-0007",
                    BuildRequirementFieldListMessage(
                        $"Type '{candidate.Name}' has incompatible required field",
                        descriptions),
                    anchor);
            }

            return missingFields.Count == 0 && mismatchedFields.Count == 0;
        }

        private void ReportForwardedConstraintFailure(
            TypeParameterSymbol sourceParameter,
            string destinationTemplateName,
            RequirementSet destinationRequirements,
            IReadOnlyList<RequirementFieldSymbol> missingFields,
            IReadOnlyList<(RequirementFieldSymbol Requirement, TypeSymbol ActualType)> mismatchedFields,
            SyntaxToken anchor)
        {
            string required = FormatRequirementEvidence(destinationRequirements);
            string known = FormatRequirementEvidence(sourceParameter.Requirements);
            var failures = new List<string>();
            failures.AddRange(missingFields.Select(field => $"missing {field.Name}: {field.Type.Name}"));
            failures.AddRange(mismatchedFields.Select(item =>
                $"{item.Requirement.Name}: required {item.Requirement.Type.Name}, known {item.ActualType.Name}"));
            string detail = string.Join(", ", failures);
            Report(
                "COPE-REQUIREMENT-0011",
                $"Template argument '{sourceParameter.Name}' does not satisfy constraint '{required}' required by '{destinationTemplateName}': {detail}. Known constraints for '{sourceParameter.Name}': {known}.",
                anchor);
        }

        private static string FormatRequirementEvidence(RequirementSet requirements)
        {
            if (requirements.Interfaces.Count > 0)
            {
                return string.Join(" & ", requirements.Interfaces.Select(@interface => @interface.Name));
            }
            if (requirements.Fields.Count > 0)
            {
                return "{ "
                    + string.Join("; ", requirements.Fields.Select(field => $"{field.Name}: {field.Type.Name}"))
                    + "; }";
            }
            return "none";
        }

        private static bool IsOpenOrIllegalTypeArgument(TypeSymbol type)
        {
            return type switch
            {
                TypeParameterTypeSymbol => true,
                StaticExpressionArgumentTypeSymbol => true,
                OptionTypeSymbol option => IsOpenOrIllegalTypeArgument(option.ValueType),
                RecordTypeSymbol record => record.GenericArguments.Any(IsOpenOrIllegalTypeArgument),
                ArrayTypeSymbol array => IsOpenOrIllegalTypeArgument(array.ElementType),
                MutableArrayTypeSymbol array => IsOpenOrIllegalTypeArgument(array.ElementType),
                MapTypeSymbol map => IsOpenOrIllegalTypeArgument(map.KeyType) || IsOpenOrIllegalTypeArgument(map.ValueType),
                SetTypeSymbol set => IsOpenOrIllegalTypeArgument(set.ElementType),
                SpanTypeSymbol span => IsOpenOrIllegalTypeArgument(span.ElementType),
                ResultTypeSymbol result => IsOpenOrIllegalTypeArgument(result.SuccessType) || IsOpenOrIllegalTypeArgument(result.ErrorType),
                _ => false
            };
        }

        private BoundFunctionDeclaration GetOrCreateClosedInstantiation(FunctionSymbol generic, IReadOnlyList<TypeSymbol> typeArguments, SyntaxToken anchor)
        {
            string identity;
            try
            {
                identity = generic.StableIdentity + "<" + string.Join(",", typeArguments.Select(type => ClosedTypeIdentity(type, MaxClosedTypeDepth))) + ">";
            }
            catch (InvalidOperationException)
            {
                Report("COPE-GENERIC-0015", $"Generic instantiation exceeded the closed-type nesting limit of {MaxClosedTypeDepth}.", anchor);
                return new BoundFunctionDeclaration(new FunctionSymbol("<error>", [], PrimitiveTypeSymbol.Error), new BoundBlockStatement([]));
            }
            if (_closedInstantiations.TryGetValue(identity, out var existing)) return existing;
            if (_closedInstantiationCounts.TryGetValue(generic, out var perGenericCount)
                && perGenericCount >= MaxClosedInstantiationsPerGenericDefinition)
            {
                Report("COPE-GENERIC-0012", $"Generic function '{generic.Name}' exceeded the {MaxClosedInstantiationsPerGenericDefinition} closed-instantiation limit.", anchor);
                return new BoundFunctionDeclaration(new FunctionSymbol("<error>", [], PrimitiveTypeSymbol.Error), new BoundBlockStatement([]));
            }
            if (_closedInstantiations.Count >= MaxClosedInstantiationsPerCompilation)
            {
                Report("COPE-GENERIC-0009", $"The compilation exceeded the {MaxClosedInstantiationsPerCompilation} closed generic instantiation limit.", anchor);
                return new BoundFunctionDeclaration(new FunctionSymbol("<error>", [], PrimitiveTypeSymbol.Error), new BoundBlockStatement([]));
            }
            if (!_genericBodies.TryGetValue(generic, out var openBody) && generic.GenericBody is null)
            {
                Report("COPE-GENERIC-0010", $"Generic function '{generic.Name}' is not available for closed instantiation.", anchor);
                return new BoundFunctionDeclaration(new FunctionSymbol("<error>", [], PrimitiveTypeSymbol.Error), new BoundBlockStatement([]));
            }
            openBody ??= generic.GenericBody!;
            foreach (BoundNpmImport import in generic.GenericNpmImports ?? [])
            {
                BoundNpmImport? existingBinding = _npmImports.FirstOrDefault(candidate => candidate.Function.Name == import.Function.Name);
                if (existingBinding is null)
                {
                    _npmImports.Add(import);
                }
                else if (existingBinding.Function.PackageName != import.Function.PackageName
                    || existingBinding.Function.PackageVersion != import.Function.PackageVersion
                    || existingBinding.Function.ExportName != import.Function.ExportName)
                {
                    Report("COPE-GENERIC-0010", $"Generic function '{generic.Name}' requires external binding '{import.Function.Name}' from '{import.Function.PackageName}'. Rename the conflicting external import in the calling module.", anchor);
                }
            }
            foreach (BoundNpmComponentImport import in generic.GenericNpmComponentImports)
            {
                BoundNpmComponentImport? existingBinding = _npmComponentImports.FirstOrDefault(candidate => candidate.Component.Name == import.Component.Name);
                if (existingBinding is null)
                {
                    _npmComponentImports.Add(import);
                }
                else if (existingBinding.Component.PackageName != import.Component.PackageName
                    || existingBinding.Component.PackageVersion != import.Component.PackageVersion
                    || existingBinding.Component.ExportName != import.Component.ExportName)
                {
                    Report("COPE-GENERIC-0010", $"Generic function '{generic.Name}' requires external component '{import.Component.Name}' from '{import.Component.PackageName}'. Rename the conflicting external import in the calling module.", anchor);
                }
            }
            foreach (BoundJavaScriptHostImport import in generic.GenericHostImports)
            {
                BoundJavaScriptHostImport? existingBinding = _javaScriptHostImports.FirstOrDefault(candidate => candidate.Function.Name == import.Function.Name);
                if (existingBinding is null)
                {
                    _javaScriptHostImports.Add(import);
                }
                else if (existingBinding.Function.ModuleSpecifier != import.Function.ModuleSpecifier
                    || existingBinding.Function.ExportName != import.Function.ExportName)
                {
                    Report("COPE-GENERIC-0010", $"Generic function '{generic.Name}' requires host binding '{import.Function.Name}' from '{import.Function.ModuleSpecifier}'. Rename the conflicting host import in the calling module.", anchor);
                }
            }
            if (!_activeGenericSpecializations.Add(generic))
            {
                Report("COPE-GENERIC-0014", "Recursive generic specialization: " + generic.Name, anchor);
                return new(new FunctionSymbol("<error>", [], PrimitiveTypeSymbol.Error), new([]));
            }
            var substitutions = generic.TypeParameters
                .Select((parameter, index) => (Open: (TypeSymbol)parameter.Type, Closed: typeArguments[index]))
                .ToDictionary(pair => pair.Open, pair => pair.Closed);
            var specializedParameters = generic.Parameters
                .Select(parameter => new ParameterSymbol(parameter.Name, SubstituteType(parameter.Type, substitutions), parameter.AuthoredAliasName))
                .ToArray();
            // Function bodies specialize in the consuming module. Distinguish
            // those emitted copies while their nominal record carriers remain
            // shared by the generic definition across the project.
            string emissionIdentity = _moduleIdentity is null ? identity : identity + "|owner:" + _moduleIdentity;
            var specializedName = CreateSpecializationName(generic, emissionIdentity, typeArguments);
            var specializedSymbol = new FunctionSymbol(
                specializedName,
                specializedParameters,
                SubstituteType(generic.ReturnType, substitutions),
                generic.AuthoredReturnAliasName,
                identity);
            var rewriter = new ClosedInstantiationRewriter(this, substitutions);
            var specialized = new BoundFunctionDeclaration(specializedSymbol, rewriter.RewriteBlock(openBody.Body));
            _activeGenericSpecializations.Remove(generic);
            _closedInstantiations.Add(identity, specialized);
            _closedInstantiationCounts[generic] = _closedInstantiationCounts.TryGetValue(generic, out perGenericCount)
                ? perGenericCount + 1
                : 1;
            _functions.Add(specialized);
            return specialized;
        }

        private string CreateSpecializationName(FunctionSymbol generic, string specializationIdentity, IReadOnlyList<TypeSymbol> typeArguments)
        {
            string displaySuffix = string.Join("_", typeArguments.Select(type => ClosedTypeIdentifier(type, MaxClosedTypeDepth)));
            string hash = ComputeStableHashHex(specializationIdentity);
            foreach (int suffixLength in new[] { 16, 24, 32, hash.Length })
            {
                string specializedName = generic.Name + "__" + displaySuffix + "__" + hash[..suffixLength];
                if (!_closedInstantiationNames.TryGetValue(specializedName, out var existingIdentity)
                    || string.Equals(existingIdentity, specializationIdentity, StringComparison.Ordinal))
                {
                    _closedInstantiationNames[specializedName] = specializationIdentity;
                    return specializedName;
                }
            }

            // A full SHA-256 collision is not expected, but a valid program must never fail
            // because a display hash is ambiguous. The canonical semantic identity is injective.
            string escapedIdentity = Convert.ToHexString(Encoding.UTF8.GetBytes(specializationIdentity));
            string fallbackName = generic.Name + "__" + displaySuffix + "__identity_" + escapedIdentity;
            _closedInstantiationNames[fallbackName] = specializationIdentity;
            return fallbackName;
        }

        private static string ClosedTypeIdentity(TypeSymbol type, int depthRemaining)
        {
            if (depthRemaining <= 0)
            {
                throw new InvalidOperationException("Closed type identity exceeded the configured nesting limit.");
            }

            return type switch
            {
                StaticArgumentTypeSymbol value => "static:" + ClosedTypeIdentity(value.ValueType, depthRemaining - 1) + ":" + value.CanonicalValue,
                StaticExpressionArgumentTypeSymbol plan => "static-plan:" + plan.ValueType.Name + ":" + plan.Identity,
                TypeParameterTypeSymbol parameter => "parameter:" + parameter.StableIdentity,
                PrimitiveTypeSymbol primitive => "primitive:" + primitive.Name,
                ErrorNominalTypeSymbol error => "error:" + error.Name,
                OptionTypeSymbol option => "option(" + ClosedTypeIdentity(option.ValueType, depthRemaining - 1) + ")",
                EnumTypeSymbol @enum => "enum:" + (@enum.StableIdentity ?? @enum.Name),
                RecordTypeSymbol record => "record:" + (record.StableIdentity ?? record.Name),
                TableTypeSymbol table => "table:" + table.StableIdentity,
                TableRowTypeSymbol row => "row:" + row.StableIdentity,
                ColumnTypeSymbol column => "column(" + ClosedTypeIdentity(column.ElementType, depthRemaining - 1) + ")",
                ArrayTypeSymbol array => "array(" + ClosedTypeIdentity(array.ElementType, depthRemaining - 1) + ")",
                MutableArrayTypeSymbol array => (array.IsGrowable ? "mutable-list(" : "mutable-array(") + ClosedTypeIdentity(array.ElementType, depthRemaining - 1) + ")",
                MapTypeSymbol map => (map.IsMutable ? "mutable-map(" : "map(") + ClosedTypeIdentity(map.KeyType, depthRemaining - 1) + "," + ClosedTypeIdentity(map.ValueType, depthRemaining - 1) + ")",
                SetTypeSymbol set => (set.IsMutable ? "mutable-set(" : "set(") + ClosedTypeIdentity(set.ElementType, depthRemaining - 1) + ")",
                SpanTypeSymbol span => "span(" + ClosedTypeIdentity(span.ElementType, depthRemaining - 1) + ")",
                ResultTypeSymbol result => "result(" + ClosedTypeIdentity(result.SuccessType, depthRemaining - 1) + "," + ClosedTypeIdentity(result.ErrorType, depthRemaining - 1) + ")",
                CallableTypeSymbol callable => "callable(" + string.Join(",", callable.Parameters.Select(parameter => ClosedTypeIdentity(parameter.Type, depthRemaining - 1))) + ")->" + ClosedTypeIdentity(callable.ReturnType, depthRemaining - 1),
                _ => "type:" + type.Name
            };
        }

        private static string ClosedTypeIdentifier(TypeSymbol type, int depthRemaining)
        {
            var identity = ClosedTypeIdentity(type, depthRemaining);
            var builder = new StringBuilder(identity.Length);
            foreach (var ch in identity)
            {
                builder.Append(char.IsLetterOrDigit(ch) ? ch : '_');
            }

            return builder.ToString();
        }

        private static string ComputeStableHashHex(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            return Convert.ToHexString(SHA256.HashData(bytes));
        }

        internal static IReadOnlyDictionary<string, string> AllocateSpecializationNamesForTesting(
            string genericName,
            string displaySuffix,
            IEnumerable<string> semanticIdentities,
            Func<string, string>? hashProvider = null)
        {
            hashProvider ??= ComputeStableHashHex;
            var remaining = semanticIdentities
                .Distinct(StringComparer.Ordinal)
                .OrderBy(identity => identity, StringComparer.Ordinal)
                .ToList();
            var names = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (int suffixLength in new[] { 16, 24, 32, 64 })
            {
                var groups = remaining.GroupBy(
                    identity => genericName + "__" + displaySuffix + "__" + hashProvider(identity)[..suffixLength],
                    StringComparer.Ordinal)
                    .OrderBy(group => group.Key, StringComparer.Ordinal)
                    .ToArray();
                remaining.Clear();

                foreach (var group in groups)
                {
                    if (group.Count() == 1)
                    {
                        names.Add(group.Single(), group.Key);
                    }
                    else if (suffixLength == 64)
                    {
                        foreach (string identity in group.OrderBy(identity => identity, StringComparer.Ordinal))
                        {
                            string escapedIdentity = Convert.ToHexString(Encoding.UTF8.GetBytes(identity));
                            names.Add(identity, group.Key + "__identity_" + escapedIdentity);
                        }
                    }
                    else
                    {
                        remaining.AddRange(group.OrderBy(identity => identity, StringComparer.Ordinal));
                    }
                }

                if (remaining.Count == 0)
                {
                    break;
                }
            }

            return names;
        }

        private string CreateFunctionStableIdentity(string name)
            => "function:" + (CreateDeclarationStableIdentity(name) ?? name);

        private CallableIdentity CreateCallableIdentity(FunctionSymbol function)
        {
            string? module = _moduleIdentity;
            string? containingType = function.ClassOwner?.Name;
            string displayName = containingType is null
                ? function.Name
                : containingType + "." + (function.MemberName ?? function.Name);
            return new CallableIdentity(
                function.StableIdentity,
                function.MemberName ?? function.Name,
                displayName,
                module,
                containingType,
                function.Parameters.Select(parameter => parameter.Type.Name).ToArray(),
                function.TypeParameters.Count);
        }

        private BoundCallExpression CreateDirectCall(
            FunctionSymbol callee,
            IReadOnlyList<BoundExpression> arguments,
            SyntaxToken anchor)
        {
            RecordSemanticCall(callee, anchor);
            return new BoundCallExpression(callee, arguments);
        }

        private void RecordSemanticCall(FunctionSymbol callee, SyntaxToken anchor)
            => RecordSemanticCall(CreateCallableIdentity(callee), ReflectedCallKind.Direct, anchor, null);

        private void RecordSemanticCall(
            CallableIdentity? callee,
            ReflectedCallKind kind,
            SyntaxToken anchor,
            string? unresolvedDisplayName)
        {
            if (_currentFunction is null)
            {
                return;
            }

            (int startLine, int startColumn) = GetLineAndColumn(anchor.Position);
            (int endLine, int endColumn) = GetLineAndColumn(anchor.Position + Math.Max(1, anchor.Text.Length));
            _semanticCallSites.Add(new BoundSemanticCallSite(
                CreateCallableIdentity(_currentFunction),
                callee,
                kind,
                new CallSourceCorrelation(_sourcePath, startLine, startColumn, endLine, endColumn),
                unresolvedDisplayName));
        }

        private CallableIdentity CreateExternalCallableIdentity(
            string id,
            string name,
            string displayName,
            IEnumerable<string> parameterTypes)
            => new(
                "external:" + id,
                name,
                displayName,
                null,
                null,
                parameterTypes.ToArray(),
                0);

        private CallableIdentity CreateClrCallableIdentity(MethodBase member)
        {
            string owner = member.DeclaringType?.FullName ?? "<global>";
            string[] parameterTypes = member.GetParameters()
                .Select(parameter => parameter.ParameterType.FullName ?? parameter.ParameterType.Name)
                .ToArray();
            string signature = owner + "::" + member.Name + "(" + string.Join(",", parameterTypes) + ")";
            return CreateExternalCallableIdentity(signature, member.Name, owner + "." + member.Name, parameterTypes);
        }

        private (int Line, int Column) GetLineAndColumn(int position)
        {
            int bounded = Math.Clamp(position, 0, _tree.Text.Length);
            int line = 1;
            int column = 1;
            for (int index = 0; index < bounded; index++)
            {
                if (_tree.Text[index] == '\n')
                {
                    line++;
                    column = 1;
                }
                else
                {
                    column++;
                }
            }
            return (line, column);
        }

        private string? CreateDeclarationStableIdentity(string name)
        {
            // A declared schema owns the transport identity even when the
            // declaration is compiled as one module in a project graph.  The
            // previous module-first order made otherwise valid npm contracts
            // unusable from tscl projects because their TSON plans require a
            // schema-owned record identity.
            if (_schemaIdentity is not null) return $"{_schemaIdentity}#{name}";
            return _moduleIdentity is null ? null : $"module:{_moduleIdentity}#{name}";
        }

        private static Dictionary<string, TypeParameterSymbol> CreateTypeParameterScope(IReadOnlyList<TypeParameterSymbol> typeParameters)
        {
            var scope = new Dictionary<string, TypeParameterSymbol>(StringComparer.Ordinal);
            foreach (var parameter in typeParameters)
            {
                if (!scope.ContainsKey(parameter.Name))
                {
                    scope.Add(parameter.Name, parameter);
                }
            }

            return scope;
        }

        private static void ValidateClosedTypeDepth(TypeSymbol type, int depthRemaining)
        {
            if (depthRemaining <= 0)
            {
                throw new InvalidOperationException("Closed type nesting exceeded the configured limit.");
            }

            switch (type)
            {
                case ArrayTypeSymbol array:
                    ValidateClosedTypeDepth(array.ElementType, depthRemaining - 1);
                    break;
                case SpanTypeSymbol span:
                    ValidateClosedTypeDepth(span.ElementType, depthRemaining - 1);
                    break;
                case ResultTypeSymbol result:
                    ValidateClosedTypeDepth(result.SuccessType, depthRemaining - 1);
                    ValidateClosedTypeDepth(result.ErrorType, depthRemaining - 1);
                    break;
                case ColumnTypeSymbol column:
                    ValidateClosedTypeDepth(column.ElementType, depthRemaining - 1);
                    break;
                case CallableTypeSymbol callable:
                    foreach (var parameter in callable.Parameters) ValidateClosedTypeDepth(parameter.Type, depthRemaining - 1);
                    ValidateClosedTypeDepth(callable.ReturnType, depthRemaining - 1);
                    break;
            }
        }

        private static string BuildRequirementFieldListMessage(string prefix, IReadOnlyList<string> descriptions)
        {
            var shown = descriptions.Take(MaxDiagnosticRequirementFields).ToArray();
            var builder = new StringBuilder();
            builder.Append(prefix);
            if (shown.Length == 1)
            {
                builder.Append(' ').Append('\'').Append(shown[0]).Append('\'');
            }
            else
            {
                builder.Append("s: ");
                builder.Append(string.Join("; ", shown));
            }

            if (descriptions.Count > shown.Length)
            {
                builder.Append(" (+").Append(descriptions.Count - shown.Length).Append(" more)");
            }

            builder.Append('.');
            return builder.ToString();
        }

        private TypeSymbol SubstituteType(TypeSymbol type, IReadOnlyDictionary<TypeSymbol, TypeSymbol> substitutions)
        {
            if (substitutions.TryGetValue(type, out var replacement)) return replacement;
            return type switch
            {
                StaticExpressionArgumentTypeSymbol plan => CloseHostStaticArgument(plan, substitutions),
                OptionTypeSymbol option => GetOrCreateOptionType(SubstituteType(option.ValueType, substitutions)),
                RecordTypeSymbol { GenericDefinition: not null } record => CloseHostRecord(record.GenericDefinition, record.GenericArguments.Select(argument => SubstituteType(argument, substitutions)).ToArray()),
                ArrayTypeSymbol array => new ArrayTypeSymbol(SubstituteType(array.ElementType, substitutions)),
                MutableArrayTypeSymbol array => new MutableArrayTypeSymbol(SubstituteType(array.ElementType, substitutions), array.IsGrowable),
                MapTypeSymbol map => new MapTypeSymbol(SubstituteType(map.KeyType, substitutions), SubstituteType(map.ValueType, substitutions), map.IsMutable),
                SetTypeSymbol set => new SetTypeSymbol(SubstituteType(set.ElementType, substitutions), set.IsMutable),
                SpanTypeSymbol span => new SpanTypeSymbol(SubstituteType(span.ElementType, substitutions)),
                IterableTypeSymbol iterable => new IterableTypeSymbol(SubstituteType(iterable.ElementType, substitutions)),
                ResultTypeSymbol result => new ResultTypeSymbol(SubstituteType(result.SuccessType, substitutions), SubstituteType(result.ErrorType, substitutions)),
                ColumnTypeSymbol column => new ColumnTypeSymbol(SubstituteType(column.ElementType, substitutions)),
                CallableTypeSymbol callable => new CallableTypeSymbol(callable.Parameters.Select(parameter => new CallableParameterTypeSymbol(parameter.Name, SubstituteType(parameter.Type, substitutions))).ToArray(), SubstituteType(callable.ReturnType, substitutions)),
                StructuralProjectionTypeSymbol projection => new StructuralProjectionTypeSymbol(
                    projection.Operation,
                    SubstituteType(projection.Source, substitutions),
                    SubstituteStructuralFields(projection.Fields, substitutions)),
                StructuralObjectTypeSymbol structural => new StructuralObjectTypeSymbol(
                    SubstituteStructuralFields(structural.Fields, substitutions)),
                _ => type
            };
        }

        private IReadOnlyList<StructuralFieldSymbol> SubstituteStructuralFields(
            IReadOnlyList<StructuralFieldSymbol> fields,
            IReadOnlyDictionary<TypeSymbol, TypeSymbol> substitutions)
        {
            return fields.Select(field => new StructuralFieldSymbol(
                field.Name,
                SubstituteType(field.Type, substitutions),
                field.Ordinal,
                field.IsOptional,
                field.IsReadOnly)).ToArray();
        }

        private sealed class ClosedInstantiationRewriter(BinderImpl owner, IReadOnlyDictionary<TypeSymbol, TypeSymbol> substitutions)
        {
            private BoundTableChangesExpression RewriteTableChanges(BoundTableChangesExpression changes)
            {
                var record = (RecordTypeSymbol)owner.SubstituteType(changes.Record, substitutions);
                var fields = record.Fields.ToDictionary(field => field.Name, StringComparer.Ordinal);
                return new BoundTableChangesExpression(RewriteExpression(changes.Source), record,
                    changes.Fields.Select(field => fields[field.Name]).ToArray(),
                    changes.Operations.Select(operation => operation with
                    {
                        Field = fields[operation.Field.Name],
                        Row = operation.Row is null ? null : RewriteExpression(operation.Row),
                        Values = operation.Values.Select(value => new BoundTableCellReplacement(value.Column, RewriteExpression(value.Value))).ToArray(),
                    }).ToArray(), (ResultTypeSymbol)owner.SubstituteType(changes.Type, substitutions));
            }

            private readonly Dictionary<VariableSymbol, VariableSymbol> _variables = [];
            private BoundArrayExpression RewriteInitializer(BoundArrayExpression array)
            {
                int[]? counts = array.Counts?.ToArray();
                var deferred = new Dictionary<int, BoundExpression>();
                foreach (var pair in array.DeferredCounts ?? new Dictionary<int, BoundExpression>())
                {
                    BoundExpression count = RewriteExpression(pair.Value);
                    if (OpenStaticIdentity(count) is not null)
                    {
                        deferred.Add(pair.Key, count);
                    }
                    else
                    {
                        SyntaxToken anchor = (array.Syntax?.Elements[pair.Key] as RepeatedInitializerSyntax)?.EllipsisToken
                            ?? new SyntaxToken(SyntaxKind.EllipsisToken, 0, "...", null);
                        counts![pair.Key] = owner.ResolveInitializerCount(count, anchor);
                    }
                }
                if (counts is not null && counts.Sum(count => (long)count) > StaticEvaluationLimits.Default.MaximumArrayLength)
                {
                    owner.Report("COPE-INIT-0004", "Combined repetition exceeds the 65536-element initializer limit.", array.Syntax?.OpenBracketToken ?? new SyntaxToken(SyntaxKind.EllipsisToken, 0, "...", null));
                    Array.Fill(counts, 0);
                }
                return new BoundArrayExpression(array.Elements.Select(RewriteExpression).ToArray(), SubstituteType(array.Type, substitutions), counts, deferred.Count == 0 ? null : deferred, array.Syntax);
            }
            private TypeSymbol SubstituteType(TypeSymbol type, IReadOnlyDictionary<TypeSymbol, TypeSymbol> map) => owner.SubstituteType(type, map);
            public BoundBlockStatement RewriteBlock(BoundBlockStatement block)
                => new(block.Statements.Select(RewriteStatement).ToArray());

            private BoundStatement RewriteStatement(BoundStatement statement) => statement switch
            {
                BoundBlockStatement block => RewriteBlock(block),
                BoundVariableDeclaration variable => new BoundVariableDeclaration(RewriteVariable(variable.Variable), RewriteExpression(variable.Initializer)),
                BoundExpressionStatement expression => new BoundExpressionStatement(RewriteExpression(expression.Expression)),
                BoundIfStatement conditional => new BoundIfStatement(RewriteExpression(conditional.Condition), RewriteStatement(conditional.ThenStatement), conditional.ElseStatement is null ? null : RewriteStatement(conditional.ElseStatement)),
                BoundWhileStatement loop => new BoundWhileStatement(RewriteExpression(loop.Condition), RewriteStatement(loop.Body)),
                BoundForStatement loop => new BoundForStatement(loop.Initializer is null ? null : RewriteStatement(loop.Initializer), loop.Condition is null ? null : RewriteExpression(loop.Condition), loop.Increment is null ? null : RewriteExpression(loop.Increment), RewriteStatement(loop.Body)),
                BoundForOfStatement loop => new BoundForOfStatement(RewriteVariable(loop.Variable), RewriteExpression(loop.Iterable), RewriteStatement(loop.Body)),
                BoundReturnStatement @return => new BoundReturnStatement(@return.Expression is null ? null : RewriteExpression(@return.Expression)),
                BoundYieldStatement yield => new BoundYieldStatement(yield.Expression is null ? null : RewriteExpression(yield.Expression), yield.IsDelegating),
                _ => statement
            };

            public BoundExpression RewriteExpression(BoundExpression expression) => expression switch
            {
                BoundGenericStaticExpression value => owner.CloseStaticValue(value, substitutions),
                BoundOpenGenericCallExpression call => owner.CloseOpenGenericCall(call, substitutions, call.Arguments.Select(RewriteExpression).ToArray()),
                BoundLiteralExpression literal => new BoundLiteralExpression(literal.Value, SubstituteType(literal.Type, substitutions)),
                BoundStaticExpression staticExpression => new BoundStaticExpression(
                    staticExpression.Anchor,
                    RewriteExpression(staticExpression.Expression)),
                BoundVariableExpression variable => new BoundVariableExpression(RewriteVariable(variable.Variable)),
                BoundAssignmentExpression assignment => new BoundAssignmentExpression(RewriteVariable(assignment.Variable), RewriteExpression(assignment.Expression)) { ReturnsPreviousValue = assignment.ReturnsPreviousValue },
                BoundUnaryExpression unary => new BoundUnaryExpression(unary.OperatorKind, RewriteExpression(unary.Operand), SubstituteType(unary.Type, substitutions)),
                BoundBinaryExpression binary => new BoundBinaryExpression(RewriteExpression(binary.Left), binary.OperatorKind, RewriteExpression(binary.Right), SubstituteType(binary.Type, substitutions)),
                BoundCallExpression call => RewriteCall(call),
                BoundFunctionReferenceExpression reference => new BoundFunctionReferenceExpression(RewriteFunction(reference.Function)),
                BoundCallableConstructionExpression construction => new BoundCallableConstructionExpression(
                    RewriteFunction(construction.Code),
                    construction.Captures.Select(RewriteExpression).ToArray(),
                    (CallableTypeSymbol)SubstituteType(construction.CallableType, substitutions)),
                BoundInvokeExpression invoke => new BoundInvokeExpression(RewriteExpression(invoke.Callee), invoke.Arguments.Select(RewriteExpression).ToArray(), (CallableTypeSymbol)SubstituteType(invoke.CallableType, substitutions)),
                BoundEnumValueExpression value => new BoundEnumValueExpression(RewriteCase(value.Case), value.Arguments.Select(RewriteExpression).ToArray()),
                BoundForeignComponentExpression foreign => new BoundForeignComponentExpression(
                    foreign.Adapter,
                    RewriteExpression(foreign.Payload),
                    foreign.PayloadContract),
                BoundPropagateExpression propagate => new BoundPropagateExpression(RewriteExpression(propagate.Operand), (ResultTypeSymbol)SubstituteType(propagate.ResultType, substitutions), propagate.Target),
                BoundUnwrapExpression unwrap => new BoundUnwrapExpression(RewriteExpression(unwrap.Operand), (ResultTypeSymbol)SubstituteType(unwrap.ResultType, substitutions)),
                BoundOkExpression ok => new BoundOkExpression(RewriteExpression(ok.Payload), (ResultTypeSymbol)SubstituteType(ok.Type, substitutions)),
                BoundErrExpression err => new BoundErrExpression(RewriteExpression(err.Payload), (ResultTypeSymbol)SubstituteType(err.Type, substitutions)),
                BoundArrayExpression array => RewriteInitializer(array),
                BoundArrayLengthExpression length => new BoundArrayLengthExpression(RewriteExpression(length.Receiver)),
                BoundArrayElementAccessExpression access => new BoundArrayElementAccessExpression(RewriteExpression(access.Receiver), RewriteExpression(access.Index), (ArrayTypeSymbol)SubstituteType(access.ArrayType, substitutions)),
                BoundArrayIterableExpression iterable => new BoundArrayIterableExpression(RewriteExpression(iterable.Receiver), (IterableTypeSymbol)SubstituteType(iterable.Type, substitutions)),
                BoundMutableArrayConstructionExpression array => new BoundMutableArrayConstructionExpression(
                    RewriteExpression(array.Length),
                    (MutableArrayTypeSymbol)SubstituteType(array.Type, substitutions)),
                BoundMutableArrayLengthExpression length => new BoundMutableArrayLengthExpression(RewriteExpression(length.Receiver)),
                BoundMutableArrayElementAccessExpression access => new BoundMutableArrayElementAccessExpression(
                    RewriteExpression(access.Receiver),
                    RewriteExpression(access.Index),
                    (MutableArrayTypeSymbol)SubstituteType(access.ArrayType, substitutions)),
                BoundMutableArrayElementAssignmentExpression assignment => new BoundMutableArrayElementAssignmentExpression(
                    RewriteExpression(assignment.Receiver),
                    RewriteExpression(assignment.Index),
                    RewriteExpression(assignment.Value),
                    (MutableArrayTypeSymbol)SubstituteType(assignment.ArrayType, substitutions)),
                BoundMutableArrayIterableExpression iterable => new BoundMutableArrayIterableExpression(
                    RewriteExpression(iterable.Receiver),
                    (IterableTypeSymbol)SubstituteType(iterable.Type, substitutions)),
                BoundMutableArrayFreezeExpression freeze => new BoundMutableArrayFreezeExpression(
                    RewriteExpression(freeze.Receiver),
                    (ArrayTypeSymbol)SubstituteType(freeze.Type, substitutions)),
                BoundRequirementFieldAccessExpression requirement => RewriteRequirementAccess(requirement),
                BoundRecordFieldAccessExpression access => owner.CloseRecordAccess(access, RewriteExpression(access.Receiver), substitutions),
                BoundTableRowFieldAccessExpression access => new BoundTableRowFieldAccessExpression(RewriteExpression(access.Receiver), access.RowType, access.Field),
                BoundTableReferenceExpression table => table,
                BoundTableRecalculationExpression recalculation => new BoundTableRecalculationExpression(
                    recalculation.TableType,
                    recalculation.Inputs.Select(input => new BoundTableRecalculationInput(input.TableType, RewriteExpression(input.Value))).ToArray(),
                    recalculation.Steps, recalculation.CheckedResult),
                BoundTableColumnAccessExpression access => new BoundTableColumnAccessExpression(RewriteExpression(access.Receiver), access.TableType, access.Column),
                BoundTableRowAccessExpression access => new BoundTableRowAccessExpression(RewriteExpression(access.Receiver), RewriteExpression(access.Index), access.TableType, (ResultTypeSymbol)SubstituteType(access.Type, substitutions)),
                BoundColumnElementAccessExpression access => new BoundColumnElementAccessExpression(RewriteExpression(access.Receiver), RewriteExpression(access.Index), (ResultTypeSymbol)SubstituteType(access.Type, substitutions)),
                BoundTableChangesExpression changes => RewriteTableChanges(changes),
                BoundTableWithRowExpression update => new BoundTableWithRowExpression(
                    RewriteExpression(update.Source), update.TableType, update.KeyColumn, RewriteExpression(update.Key),
                    update.Replacements.Select(field => new BoundTableCellReplacement(field.Column, RewriteExpression(field.Value))).ToArray(),
                    (ResultTypeSymbol)SubstituteType(update.Type, substitutions)),
                BoundTableWithExpression withExpression => new BoundTableWithExpression(
                    RewriteExpression(withExpression.Source),
                    withExpression.TableType,
                    withExpression.Replacements
                        .Select(replacement => new BoundTableColumnReplacement(
                            replacement.Column,
                            (BoundArrayExpression)RewriteExpression(replacement.Value)))
                        .ToArray()),
                BoundRecordConstructionExpression construction => owner.CloseRecordConstruction(construction.RecordType, construction.Initializers.Select(field => new BoundRecordFieldInitializer(field.Field, RewriteExpression(field.Value))).ToArray(), substitutions),
                BoundRecordWithExpression withExpression => owner.CloseRecordWith(RewriteExpression(withExpression.Source), withExpression.RecordType, withExpression.Replacements.Select(field => new BoundRecordFieldInitializer(field.Field, RewriteExpression(field.Value))).ToArray(), substitutions),
                BoundIfExpression conditional => new BoundIfExpression(RewriteExpression(conditional.Condition), RewriteExpression(conditional.ThenExpression), RewriteExpression(conditional.ElseExpression), SubstituteType(conditional.Type, substitutions)),
                BoundMatchExpression match => RewriteMatch(match),
                BoundReactElementExpression element => RewriteReactElement(element),
                BoundResultMatchExpression match => new BoundResultMatchExpression(RewriteExpression(match.Scrutinee), RewriteVariable(match.OkVariable), RewriteExpression(match.OkExpression), RewriteVariable(match.ErrVariable), RewriteExpression(match.ErrExpression), SubstituteType(match.Type, substitutions)),
                BoundTsonEncodeExpression encode => new BoundTsonEncodeExpression(RewriteExpression(encode.Operand), encode.Plan, (ResultTypeSymbol)SubstituteType(encode.ResultType, substitutions)),
                BoundTryExceptExpression attempt => new BoundTryExceptExpression(attempt.HandlerId, RewriteValueBlock(attempt.Protected), RewriteVariable(attempt.HandlerBinding), SubstituteType(attempt.HandledErrorType, substitutions), RewriteValueBlock(attempt.Handler), SubstituteType(attempt.Type, substitutions)),
                _ => expression
            };

            private BoundMatchExpression RewriteMatch(BoundMatchExpression match)
            {
                BoundExpression scrutinee = RewriteExpression(match.Scrutinee);
                var enumType = (EnumTypeSymbol)SubstituteType(match.EnumType, substitutions);
                BoundMatchArm[] arms = match.Arms.Select(arm => new BoundMatchArm(
                    RewriteCase(arm.Case),
                    arm.PayloadVariables.Select(RewriteVariable).ToArray(),
                    RewriteExpression(arm.Expression))).ToArray();
                return new BoundMatchExpression(
                    scrutinee,
                    enumType,
                    arms,
                    SubstituteType(match.Type, substitutions));
            }

            private BoundReactElementExpression RewriteReactElement(BoundReactElementExpression element)
            {
                BoundReactProperty[] properties = element.Properties.Select(property =>
                    new BoundReactProperty(property.Name, RewriteExpression(property.Value))).ToArray();
                return new BoundReactElementExpression(
                    element.CreateElementBinding,
                    RewriteExpression(element.ElementType),
                    element.IsIntrinsic,
                    properties,
                    element.Children.Select(RewriteExpression).ToArray(),
                    element.Type);
            }

            private EnumCaseSymbol RewriteCase(EnumCaseSymbol value)
            {
                var type = (EnumTypeSymbol)SubstituteType(value.EnumType, substitutions);
                return type.Cases.Single(item => item.Name == value.Name);
            }

            private FunctionSymbol RewriteFunction(FunctionSymbol function)
            {
                if (!function.IsGeneric)
                {
                    return function;
                }
                TypeSymbol[] arguments = function.TypeParameters
                    .Select(parameter => SubstituteType(parameter.Type, substitutions))
                    .ToArray();
                return owner.GetOrCreateClosedInstantiation(function, arguments, new SyntaxToken(SyntaxKind.IdentifierToken, 0, function.Name, null)).Symbol;
            }

            private BoundExpression RewriteCall(BoundCallExpression call)
            {
                BoundExpression[] arguments = call.Arguments.Select(RewriteExpression).ToArray();
                if (call.Function.NativeOperation is not { } operation)
                {
                    return new BoundCallExpression(RewriteFunction(call.Function), arguments);
                }
                TypeSymbol resultType = SubstituteType(call.Function.ReturnType, substitutions);
                if (operation == Copeland.TS.Mir.MirNativeOperation.MutableArrayFilled
                    && resultType is MutableArrayTypeSymbol array
                    && (!IsFilledArrayElement(array.ElementType)
                        && array.ElementType != owner.PresentationNodeType))
                {
                    owner.Report("COPE-ARRAY-0008", $"MutableArray initializer type '{array.ElementType.Name}' is not supported after specialization.", new SyntaxToken(SyntaxKind.IdentifierToken, 0, call.Function.Name, null));
                    return new BoundErrorExpression();
                }
                ParameterSymbol[] parameters = call.Function.Parameters.Select(parameter =>
                    new ParameterSymbol(parameter.Name, SubstituteType(parameter.Type, substitutions))).ToArray();
                var function = new FunctionSymbol(call.Function.Name, parameters, resultType,
                    stableIdentity: call.Function.StableIdentity, isAsync: call.Function.IsAsync)
                {
                    NativeOperation = operation,
                };
                return new BoundCallExpression(function, arguments);
            }

            private BoundExpression RewriteRequirementAccess(BoundRequirementFieldAccessExpression access)
            {
                var receiver = RewriteExpression(access.Receiver);
                var candidate = SubstituteType(access.TypeParameter, substitutions);
                return candidate switch
                {
                    RecordTypeSymbol record => new BoundRecordFieldAccessExpression(receiver, record, record.Fields.Single(field => field.Name == access.Field.Name)),
                    TableRowTypeSymbol row => new BoundTableRowFieldAccessExpression(receiver, row, row.Fields.Single(field => field.Name == access.Field.Name)),
                    _ => new BoundErrorExpression()
                };
            }

            private BoundValueBlock RewriteValueBlock(BoundValueBlock block)
                => new(block.PrefixStatements.Select(RewriteStatement).ToArray(), RewriteExpression(block.ValueExpression));

            private VariableSymbol RewriteVariable(VariableSymbol variable)
            {
                if (!_variables.TryGetValue(variable, out VariableSymbol? rewritten))
                {
                    rewritten = new VariableSymbol(variable.Name, SubstituteType(variable.Type, substitutions), variable.IsReadOnly, variable.AuthoredAliasName);
                    _variables.Add(variable, rewritten);
                }
                return rewritten;
            }
        }

        private BoundExpression BindTsonEncode(CallExpressionSyntax call, NameExpressionSyntax intrinsicName)
        {
            if (call.Arguments.Count != 1)
            {
                foreach (ExpressionSyntax argument in call.Arguments)
                {
                    _ = BindExpression(argument);
                }
                Report("COPE-TSON-ENCODE-0001", "'tsonEncode' requires exactly one argument.", call.OpenParenToken);
                return new BoundErrorExpression();
            }

            BoundExpression operand = BindExpression(call.Arguments[0]);
            bool isNominalRoot = operand.Type is RecordTypeSymbol or EnumTypeSymbol;
            bool isAuthoredTableSingleton = operand is BoundTableReferenceExpression
                && operand.Type is TableTypeSymbol;
            if (!isNominalRoot && !isAuthoredTableSingleton)
            {
                Report(
                    "COPE-TSON-ENCODE-0001",
                    $"'tsonEncode' requires one nominal record, payload enum, or authored table singleton, not '{operand.Type.Name}'.",
                    intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }

            if (_schemaIdentity is null)
            {
                Report(
                    "COPE-TSON-ENCODE-0002",
                    "A compilation unit using 'tsonEncode' requires one valid top-level '$schema' declaration.",
                    intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }

            if (!TryGetOrCreateTsonEncodingPlan(operand, intrinsicName.IdentifierToken, out BoundTsonEncodingPlan? plan))
            {
                return new BoundErrorExpression();
            }

            if (_tsonEncodeErrorType is null)
            {
                throw new InvalidOperationException("Compiler-owned TsonEncodeError was not predeclared.");
            }

            _usesTsonEncode = true;
            var resultType = new ResultTypeSymbol(PrimitiveTypeSymbol.String, _tsonEncodeErrorType);
            return new BoundTsonEncodeExpression(operand, plan!, resultType);
        }

        private bool TryGetOrCreateTsonEncodingPlan(
            BoundExpression operand,
            SyntaxToken anchor,
            out BoundTsonEncodingPlan? plan)
        {
            TypeSymbol rootType = operand.Type;
            if (_tsonEncodingPlans.TryGetValue(rootType, out plan))
            {
                return true;
            }

            string schemaIdentity = _schemaIdentity
                ?? throw new InvalidOperationException("TSON encoding plan creation requires validated schema metadata.");

            var reachable = new HashSet<TypeSymbol>();
            var visiting = new HashSet<TypeSymbol>();
            BoundTsonTablePlan? tablePlan = null;
            bool valid;
            if (operand is BoundTableReferenceExpression tableReference)
            {
                BoundTableDefinition? table = _tables.SingleOrDefault(
                    definition => ReferenceEquals(definition.TableType, tableReference.TableType));
                if (table is null)
                {
                    Report("COPE-TSON-ENCODE-0003", "TSON table encoding requires one declaration-owned table singleton.", anchor);
                    plan = null;
                    return false;
                }

                var columns = new List<BoundTsonTableColumnPlan>(table.Columns.Count);
                valid = true;
                foreach (BoundTableColumnDefinition column in table.Columns)
                {
                    if (!IsEligibleTsonTableCellType(column.Column.Type))
                    {
                        Report("COPE-TSON-ENCODE-0003", $"TSON table encoding does not support column '{column.Column.Name}' of type '{column.Column.Type.Name}'.", anchor);
                        valid = false;
                        continue;
                    }

                    valid &= VisitTsonType(column.Column.Type, table.TableType.Name + "." + column.Column.Name, anchor, reachable, visiting);
                    columns.Add(new BoundTsonTableColumnPlan(column.Column, column.Cells.Count));
                }

                tablePlan = new BoundTsonTablePlan(table.TableType, table.RowCount, columns);
            }
            else
            {
                valid = VisitTsonType(rootType, rootType.Name, anchor, reachable, visiting);
            }
            if (!valid)
            {
                plan = null;
                return false;
            }

            TypeSymbol[] definitions = reachable
                .Where(type => type is RecordTypeSymbol or EnumTypeSymbol)
                .OrderBy(type => type is OptionTypeSymbol option ? option.EmissionName : type.Name, StringComparer.Ordinal)
                .ToArray();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (TypeSymbol definition in definitions)
            {
                string? identity = definition is OptionTypeSymbol option
                    ? $"{schemaIdentity}#{option.EmissionName}"
                    : GetStableIdentity(definition);
                if (identity is null || !identity.StartsWith(schemaIdentity + "#", StringComparison.Ordinal))
                {
                    Report("COPE-TSON-ENCODE-0005", $"Reachable type '{definition.Name}' does not belong to schema '{schemaIdentity}'.", anchor);
                    valid = false;
                    continue;
                }
                if (!identities.Add(identity))
                {
                    Report("COPE-TSON-ENCODE-0004", $"Stable TSON identity collision at '{identity}'.", anchor);
                    valid = false;
                }
            }
            if (!valid)
            {
                plan = null;
                return false;
            }

            plan = new BoundTsonEncodingPlan(
                $"tson{_tsonEncodingPlans.Count}",
                schemaIdentity,
                rootType,
                definitions,
                tablePlan);
            _tsonEncodingPlans.Add(rootType, plan);
            return true;
        }

        private bool VisitTsonType(
            TypeSymbol type,
            string path,
            SyntaxToken anchor,
            HashSet<TypeSymbol> reachable,
            HashSet<TypeSymbol> visiting)
        {
            if (TypeFacts.IsLong(type))
            {
                Report("COPE-TSON-ENCODE-0003", $"TSON numbers currently use binary64; encode Int64 as a canonical decimal string at '{path}'.", anchor);
                return false;
            }
            if (type is ClassTypeSymbol)
            {
                Report("COPE-CLASS-0017", $"Classes are invariant boundaries and cannot participate in TSON at '{path}'. Project to an ordinary record DTO first.", anchor);
                return false;
            }
            if (type == PrimitiveTypeSymbol.Boolean
                || TypeFacts.IsNumeric(type)
                || type == PrimitiveTypeSymbol.String)
            {
                return true;
            }
            if (type is ArrayTypeSymbol array)
            {
                return VisitTsonType(array.ElementType, path + "[]", anchor, reachable, visiting);
            }
            if (type is not RecordTypeSymbol and not EnumTypeSymbol)
            {
                Report("COPE-TSON-ENCODE-0003", $"TSON encoding does not support reachable type '{type.Name}' at '{path}'.", anchor);
                return false;
            }
            if (reachable.Contains(type))
            {
                return true;
            }
            if (!visiting.Add(type))
            {
                Report("COPE-TSON-ENCODE-0004", $"TSON encoding schema cycle involves '{type.Name}'.", anchor);
                return false;
            }

            bool valid = true;
            IEnumerable<(string Name, TypeSymbol Type)> children = type switch
            {
                RecordTypeSymbol record => record.Fields.Select(field => (field.Name, field.Type)),
                EnumTypeSymbol @enum => @enum.Cases.SelectMany(@case => @case.PayloadFields.Select(field => ($"{@case.Name}.{field.Name}", field.Type))),
                _ => [],
            };
            foreach ((string name, TypeSymbol childType) in children)
            {
                valid &= VisitTsonType(childType, $"{path}.{name}", anchor, reachable, visiting);
            }
            visiting.Remove(type);
            reachable.Add(type);
            return valid;
        }

        private static string? GetStableIdentity(TypeSymbol type)
            => type switch
            {
                RecordTypeSymbol record => record.StableIdentity,
                EnumTypeSymbol @enum => @enum.StableIdentity,
                _ => null,
            };

        private static bool IsTsonAssetCall(ExpressionSyntax expression)
        {
            return expression is CallExpressionSyntax call
                && call.Target is NameExpressionSyntax name
                && name.IdentifierToken.Text == "tsonAsset";
        }

        private BoundExpression BindTsonAsset(
            CallExpressionSyntax call,
            TypeSymbol expectedType,
            bool isSupportedPosition)
        {
            var intrinsicName = (NameExpressionSyntax)call.Target;
            if (!isSupportedPosition)
            {
                Report(
                    "COPE-TSON-ASSET-0001",
                    "'tsonAsset' requires an explicitly typed local const initializer.",
                    intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }

            if (expectedType is ClassTypeSymbol)
            {
                Report(
                    "COPE-CLASS-0017",
                    $"'tsonAsset' cannot construct class '{expectedType.Name}'. Use a public associated projection to a record DTO.",
                    intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }
            if (expectedType is not RecordTypeSymbol && expectedType is not EnumTypeSymbol)
            {
                Report(
                    "COPE-TSON-ASSET-0001",
                    $"'tsonAsset' expected type must be one nominal record or payload enum, not '{expectedType.Name}'.",
                    intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }

            if (call.Arguments.Count != 1
                || call.Arguments[0] is not LiteralExpressionSyntax pathLiteral
                || pathLiteral.LiteralToken.Kind != SyntaxKind.StringToken)
            {
                Report(
                    "COPE-TSON-ASSET-0001",
                    "'tsonAsset' requires exactly one string-literal relative path.",
                    call.OpenParenToken);
                return new BoundErrorExpression();
            }

            string? expectedIdentity = expectedType switch
            {
                RecordTypeSymbol record => record.StableIdentity,
                EnumTypeSymbol @enum => @enum.StableIdentity,
                _ => null,
            };
            if (_schemaIdentity is null || expectedIdentity is null)
            {
                Report(
                    "COPE-TSON-ASSET-0004",
                    "A compilation unit using 'tsonAsset' requires one valid top-level '$schema' declaration.",
                    intrinsicName.IdentifierToken);
                return new BoundErrorExpression();
            }

            if (_assetResolver is null)
            {
                Report(
                    "COPE-TSON-ASSET-0002",
                    "This compilation has no source path, compilation root, and asset source for resolving TSON assets.",
                    pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }

            string authoredPath = (string)pathLiteral.LiteralToken.Value!;
            if (authoredPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                Report("COPE-TSON-ASSET-0002", $"'{authoredPath}' is JSON; load it with jsonAsset.", pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }
            if (!_assetResolver.TryResolve(authoredPath, out var asset, out string? resolutionError))
            {
                Report(
                    "COPE-TSON-ASSET-0002",
                    resolutionError ?? "The TSON asset could not be resolved.",
                    pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }

            TsonDocumentProfile profile = asset!.NormalizedPath.EndsWith(".obj.ts", StringComparison.OrdinalIgnoreCase)
                ? TsonDocumentProfile.ObjectTypeScript
                : TsonDocumentProfile.CanonicalTson;
            TsonReadResult read = TsonDocumentReader.ReadSelfDescribed(asset.SourceText, profile);
            if (!read.Success)
            {
                foreach (var diagnostic in read.SyntaxDiagnostics)
                {
                    _diagnostics.Report(
                        diagnostic.Id,
                        $"TSON asset '{asset.NormalizedPath}': {diagnostic.Message}",
                        diagnostic.Position,
                        Math.Max(1, diagnostic.Length),
                        asset.NormalizedPath);
                }

                foreach (var diagnostic in read.Diagnostics)
                {
                    _diagnostics.Report(
                        diagnostic.Code,
                        $"TSON asset '{asset.NormalizedPath}': {diagnostic.Message}",
                        diagnostic.Position,
                        diagnostic.Length,
                        asset.NormalizedPath);
                }

                return new BoundErrorExpression();
            }

            if (read.Document!.Root is not TsonRecord && read.Document.Root is not TsonEnum)
            {
                ReportAssetUnsupported(
                    asset.NormalizedPath,
                    $"M1b requires one nominal record or payload-enum root; actual root is '{DescribeTsonValue(read.Document.Root)}'.",
                    pathLiteral.LiteralToken);
                return new BoundErrorExpression();
            }

            if (!ValidateTsonSchema(read.Document.Catalog, expectedType, asset.NormalizedPath, pathLiteral.LiteralToken))
            {
                return new BoundErrorExpression();
            }

            if (!TryLowerTsonValue(
                    read.Document.Root,
                    expectedType,
                    asset.NormalizedPath,
                    pathLiteral.LiteralToken,
                    out BoundExpression? expression))
            {
                return new BoundErrorExpression();
            }

            return expression!;
        }

        private bool ValidateTsonSchema(
            TsonCatalog catalog,
            TypeSymbol expectedType,
            string assetPath,
            SyntaxToken callSite)
        {
            var visited = new HashSet<TypeSymbol>();
            if (ValidateTsonSchemaType(catalog, expectedType, visited, out string? mismatch))
            {
                return true;
            }

            ReportAssetMismatch(assetPath, mismatch ?? "The asset schema does not match the compiled declaration graph.", callSite);
            return false;
        }

        private static bool ValidateTsonSchemaType(
            TsonCatalog catalog,
            TypeSymbol type,
            HashSet<TypeSymbol> visited,
            out string? mismatch)
        {
            mismatch = null;
            if (!visited.Add(type))
            {
                return true;
            }

            if (type is RecordTypeSymbol record)
            {
                if (!catalog.TryGetDefinition(record.Name, out TsonNominalDefinition? nominal)
                    || nominal is not TsonRecordDefinition definition
                    || definition.Identity != record.StableIdentity)
                {
                    mismatch = $"Expected record schema '{record.StableIdentity}' was not declared exactly by the asset.";
                    return false;
                }

                if (definition.Fields.Count != record.Fields.Count)
                {
                    mismatch = $"Record schema '{record.StableIdentity}' has a different field count.";
                    return false;
                }

                for (int index = 0; index < record.Fields.Count; index++)
                {
                    RecordFieldSymbol field = record.Fields[index];
                    TsonFieldDefinition authored = definition.Fields[index];
                    string identity = $"{record.StableIdentity}.{field.Name}";
                    if (authored.Name != field.Name
                        || authored.Identity != identity
                        || !TsonTypeMatches(authored.Type, field.Type))
                    {
                        mismatch = $"Record field schema mismatch: expected '{identity}'.";
                        return false;
                    }

                    if (!ValidateTsonSchemaType(catalog, field.Type, visited, out mismatch))
                    {
                        return false;
                    }
                }

                return true;
            }

            if (type is EnumTypeSymbol enumType)
            {
                if (!catalog.TryGetDefinition(enumType.Name, out TsonNominalDefinition? nominal)
                    || nominal is not TsonEnumDefinition definition
                    || definition.Identity != enumType.StableIdentity)
                {
                    mismatch = $"Expected enum schema '{enumType.StableIdentity}' was not declared exactly by the asset.";
                    return false;
                }

                if (definition.Cases.Count != enumType.Cases.Count)
                {
                    mismatch = $"Enum schema '{enumType.StableIdentity}' has a different case count.";
                    return false;
                }

                for (int caseIndex = 0; caseIndex < enumType.Cases.Count; caseIndex++)
                {
                    EnumCaseSymbol enumCase = enumType.Cases[caseIndex];
                    TsonEnumCaseDefinition authoredCase = definition.Cases[caseIndex];
                    string caseIdentity = $"{enumType.StableIdentity}.{enumCase.Name}";
                    if (authoredCase.Name != enumCase.Name
                        || authoredCase.Identity != caseIdentity
                        || authoredCase.Payloads.Count != enumCase.PayloadFields.Count)
                    {
                        mismatch = $"Enum case schema mismatch: expected '{caseIdentity}'.";
                        return false;
                    }

                    for (int payloadIndex = 0; payloadIndex < enumCase.PayloadFields.Count; payloadIndex++)
                    {
                        EnumPayloadFieldSymbol payload = enumCase.PayloadFields[payloadIndex];
                        TsonFieldDefinition authoredPayload = authoredCase.Payloads[payloadIndex];
                        string payloadIdentity = $"{caseIdentity}.{payload.Name}";
                        if (authoredPayload.Name != payload.Name
                            || authoredPayload.Identity != payloadIdentity
                            || !TsonTypeMatches(authoredPayload.Type, payload.Type))
                        {
                            mismatch = $"Enum payload schema mismatch: expected '{payloadIdentity}'.";
                            return false;
                        }

                        if (!ValidateTsonSchemaType(catalog, payload.Type, visited, out mismatch))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }

            if (type is ArrayTypeSymbol array)
            {
                if (!IsSupportedTsonArrayElementType(array.ElementType))
                {
                    mismatch = $"Array element type '{array.ElementType.Name}' is unsupported in TSON assets.";
                    return false;
                }

                return ValidateTsonSchemaType(catalog, array.ElementType, visited, out mismatch);
            }

            if (TypeFacts.IsLong(type))
            {
                mismatch = "TSON numbers currently use binary64; represent Int64 as a canonical decimal string.";
                return false;
            }
            if (type is PrimitiveTypeSymbol primitive
                && primitive != PrimitiveTypeSymbol.Boolean
                && !TypeFacts.IsNumeric(primitive)
                && primitive != PrimitiveTypeSymbol.String)
            {
                mismatch = $"Type '{type.Name}' is unsupported in TSON assets.";
                return false;
            }

            if (type is not PrimitiveTypeSymbol)
            {
                mismatch = $"Type '{type.Name}' is unsupported in TSON assets.";
                return false;
            }

            return true;
        }

        private static bool TsonTypeMatches(TsonTypeReference authored, TypeSymbol compiled)
        {
            var pending = new Stack<(TsonTypeReference Authored, TypeSymbol Compiled)>();
            pending.Push((authored, compiled));
            while (pending.Count > 0)
            {
                var pair = pending.Pop();
                switch (pair.Authored.Kind, pair.Compiled)
                {
                    case (TsonTypeKind.Boolean, PrimitiveTypeSymbol boolean)
                        when boolean == PrimitiveTypeSymbol.Boolean:
                    case (TsonTypeKind.Number, PrimitiveTypeSymbol number)
                        when TypeFacts.IsNumeric(number) && !TypeFacts.IsLong(number):
                    case (TsonTypeKind.String, PrimitiveTypeSymbol text)
                        when text == PrimitiveTypeSymbol.String:
                        break;
                    case (TsonTypeKind.Record, RecordTypeSymbol record)
                        when pair.Authored.NominalName == record.Name:
                    case (TsonTypeKind.Enum, EnumTypeSymbol enumType)
                        when pair.Authored.NominalName == enumType.Name:
                        break;
                    case (TsonTypeKind.Array, ArrayTypeSymbol array)
                        when pair.Authored.ElementType is not null:
                        pending.Push((pair.Authored.ElementType, array.ElementType));
                        break;
                    default:
                        return false;
                }
            }

            return true;
        }

        private static bool IsSupportedTsonArrayElementType(TypeSymbol type)
        {
            return type switch
            {
                PrimitiveTypeSymbol primitive => primitive == PrimitiveTypeSymbol.Boolean
                    || (TypeFacts.IsNumeric(primitive) && !TypeFacts.IsLong(primitive))
                    || primitive == PrimitiveTypeSymbol.String,
                RecordTypeSymbol => true,
                EnumTypeSymbol => true,
                ArrayTypeSymbol nested => IsSupportedTsonArrayElementType(nested.ElementType),
                _ => false,
            };
        }

        private bool TryLowerTsonValue(
            TsonValue value,
            TypeSymbol expectedType,
            string assetPath,
            SyntaxToken callSite,
            out BoundExpression? expression)
        {
            expression = null;
            switch (expectedType)
            {
                case PrimitiveTypeSymbol primitive when primitive == PrimitiveTypeSymbol.Boolean && value is TsonBoolean boolean:
                    expression = new BoundLiteralExpression(boolean.Value, primitive);
                    return true;
                case PrimitiveTypeSymbol primitive when TypeFacts.IsNumeric(primitive) && !TypeFacts.IsLong(primitive) && value is TsonNumber number:
                    expression = primitive == PrimitiveTypeSymbol.Int && number.Value == Math.Truncate(number.Value) && number.Value >= int.MinValue && number.Value <= int.MaxValue
                        ? new BoundLiteralExpression((int)number.Value, primitive)
                        : new BoundLiteralExpression(number.Value, primitive);
                    return true;
                case PrimitiveTypeSymbol primitive when primitive == PrimitiveTypeSymbol.String && value is TsonString text:
                    expression = new BoundLiteralExpression(text.Value, primitive);
                    return true;
                case RecordTypeSymbol record:
                    return TryLowerTsonRecord(value, record, assetPath, callSite, out expression);
                case EnumTypeSymbol @enum:
                    return TryLowerTsonEnum(value, @enum, assetPath, callSite, out expression);
                case ArrayTypeSymbol array:
                    return TryLowerTsonArray(value, array, assetPath, callSite, out expression);
                case PrimitiveTypeSymbol primitive
                    when primitive == PrimitiveTypeSymbol.Boolean
                        || TypeFacts.IsNumeric(primitive)
                        || primitive == PrimitiveTypeSymbol.String:
                    ReportAssetMismatch(
                        assetPath,
                        $"TSON value type mismatch: expected '{expectedType.Name}', actual '{DescribeTsonValue(value)}'.",
                        callSite);
                    return false;
                default:
                    ReportAssetUnsupported(
                        assetPath,
                        $"TSON asset value type is unsupported in M1b; expected '{expectedType.Name}'.",
                        callSite);
                    return false;
            }
        }

        private bool TryLowerTsonArray(
            TsonValue value,
            ArrayTypeSymbol arrayType,
            string assetPath,
            SyntaxToken callSite,
            out BoundExpression? expression)
        {
            expression = null;
            if (value is not TsonArray tsonArray)
            {
                ReportAssetMismatch(
                    assetPath,
                    $"TSON value type mismatch: expected '{arrayType.Name}', actual '{DescribeTsonValue(value)}'.",
                    callSite);
                return false;
            }

            if (!TsonTypeMatches(tsonArray.Schema.ElementType, arrayType.ElementType))
            {
                ReportAssetMismatch(
                    assetPath,
                    $"TSON array element schema does not match expected '{arrayType.ElementType.Name}'.",
                    callSite);
                return false;
            }

            var elements = new List<BoundExpression>(tsonArray.Elements.Count);
            for (var index = 0; index < tsonArray.Elements.Count; index++)
            {
                if (!TryLowerTsonValue(
                        tsonArray.Elements[index],
                        arrayType.ElementType,
                        assetPath,
                        callSite,
                        out BoundExpression? element))
                {
                    return false;
                }

                elements.Add(element!);
            }

            expression = new BoundArrayExpression(elements, arrayType);
            return true;
        }

        private bool TryLowerTsonRecord(
            TsonValue value,
            RecordTypeSymbol record,
            string assetPath,
            SyntaxToken callSite,
            out BoundExpression? expression)
        {
            expression = null;
            if (value is not TsonRecord tsonRecord)
            {
                if (value is TsonObject)
                {
                    ReportAssetUnsupported(assetPath, "A structural TSON object cannot become a compiled runtime record or root.", callSite);
                    return false;
                }

                ReportAssetMismatch(assetPath, $"Expected nominal record identity '{record.StableIdentity}', but the asset root/value is '{DescribeTsonValue(value)}'.", callSite);
                return false;
            }

            if (!string.Equals(record.StableIdentity, tsonRecord.Identity, StringComparison.Ordinal))
            {
                ReportAssetMismatch(assetPath, $"Stable identity mismatch: expected '{record.StableIdentity}', actual '{tsonRecord.Identity}'.", callSite);
                return false;
            }

            if (record.Fields.Count != tsonRecord.Fields.Count)
            {
                ReportAssetMismatch(assetPath, $"Record '{record.StableIdentity}' field count does not match the compiled declaration.", callSite);
                return false;
            }

            var initializers = new List<BoundRecordFieldInitializer>();
            for (int index = 0; index < record.Fields.Count; index++)
            {
                RecordFieldSymbol field = record.Fields[index];
                TsonField tsonField = tsonRecord.Fields[index];
                string fieldIdentity = $"{record.StableIdentity}.{field.Name}";
                if (field.Name != tsonField.Name || tsonField.Identity != fieldIdentity)
                {
                    ReportAssetMismatch(assetPath, $"Record field mismatch: expected '{fieldIdentity}', actual '{tsonField.Identity ?? tsonField.Name}'.", callSite);
                    return false;
                }

                if (!TryLowerTsonValue(tsonField.Value, field.Type, assetPath, callSite, out BoundExpression? child))
                {
                    return false;
                }

                initializers.Add(new BoundRecordFieldInitializer(field, child!));
            }

            expression = new BoundRecordConstructionExpression(record, initializers);
            return true;
        }

        private bool TryLowerTsonEnum(
            TsonValue value,
            EnumTypeSymbol enumType,
            string assetPath,
            SyntaxToken callSite,
            out BoundExpression? expression)
        {
            expression = null;
            if (value is not TsonEnum tsonEnum)
            {
                if (value is TsonObject)
                {
                    ReportAssetUnsupported(assetPath, "A structural TSON object cannot become a compiled runtime enum or root.", callSite);
                    return false;
                }

                ReportAssetMismatch(assetPath, $"Expected nominal enum identity '{enumType.StableIdentity}', but the asset root/value is '{DescribeTsonValue(value)}'.", callSite);
                return false;
            }

            if (!string.Equals(enumType.StableIdentity, tsonEnum.EnumIdentity, StringComparison.Ordinal))
            {
                ReportAssetMismatch(assetPath, $"Stable identity mismatch: expected '{enumType.StableIdentity}', actual '{tsonEnum.EnumIdentity}'.", callSite);
                return false;
            }

            EnumCaseSymbol? enumCase = enumType.Cases.FirstOrDefault(candidate => candidate.Name == tsonEnum.CaseName);
            string expectedCaseIdentity = $"{enumType.StableIdentity}.{tsonEnum.CaseName}";
            if (enumCase is null || tsonEnum.CaseIdentity != expectedCaseIdentity)
            {
                ReportAssetMismatch(assetPath, $"Enum case mismatch for '{enumType.StableIdentity}': actual '{tsonEnum.CaseIdentity}'.", callSite);
                return false;
            }

            if (enumCase.PayloadFields.Count != tsonEnum.Payloads.Count)
            {
                ReportAssetMismatch(assetPath, $"Enum case '{expectedCaseIdentity}' payload count does not match the compiled declaration.", callSite);
                return false;
            }

            var arguments = new List<BoundExpression>();
            for (int index = 0; index < enumCase.PayloadFields.Count; index++)
            {
                EnumPayloadFieldSymbol payload = enumCase.PayloadFields[index];
                TsonField tsonPayload = tsonEnum.Payloads[index];
                string payloadIdentity = $"{expectedCaseIdentity}.{payload.Name}";
                if (payload.Name != tsonPayload.Name || tsonPayload.Identity != payloadIdentity)
                {
                    ReportAssetMismatch(assetPath, $"Enum payload mismatch: expected '{payloadIdentity}', actual '{tsonPayload.Identity ?? tsonPayload.Name}'.", callSite);
                    return false;
                }

                if (!TryLowerTsonValue(tsonPayload.Value, payload.Type, assetPath, callSite, out BoundExpression? child))
                {
                    return false;
                }

                arguments.Add(child!);
            }

            expression = new BoundEnumValueExpression(enumCase, arguments);
            return true;
        }

        private static string DescribeTsonValue(TsonValue value)
        {
            return value switch
            {
                TsonRecord record => record.Identity,
                TsonEnum @enum => @enum.EnumIdentity,
                TsonObject => "structural object",
                TsonBoolean => "boolean",
                TsonNumber => "number",
                TsonString => "string",
                TsonArray array => array.Schema.ElementType.Kind == TsonTypeKind.Array
                    ? "array"
                    : DisplayTsonArrayType(array.Schema.ElementType) + "[]",
                _ => "unsupported value",
            };
        }

        private static string DisplayTsonArrayType(TsonTypeReference type)
        {
            return type.Kind == TsonTypeKind.Array
                ? DisplayTsonArrayType(type.ElementType!) + "[]"
                : type.NominalName ?? type.Kind.ToString().ToLowerInvariant();
        }

        private void ReportAssetMismatch(string assetPath, string message, SyntaxToken callSite)
        {
            _diagnostics.Report(
                "COPE-TSON-ASSET-0003",
                $"TSON asset '{assetPath}': {message}",
                callSite.Position,
                Math.Max(1, callSite.Text.Length));
        }

        private void ReportAssetUnsupported(string assetPath, string message, SyntaxToken callSite)
        {
            _diagnostics.Report(
                "COPE-TSON-ASSET-0005",
                $"TSON asset '{assetPath}': {message}",
                callSite.Position,
                Math.Max(1, callSite.Text.Length));
        }

        private BoundExpression BindTryExcept(TryExceptExpressionSyntax tryExcept, TypeSymbol? contextualType)
        {
            var handlerId = new BoundHandlerId(_nextHandlerId++);
            var target = new PropagationTargetContext(handlerId);
            var previousScope = _scope;

            _scope = new Scope(previousScope);
            _propagationTargets.Add(target);
            var protectedBlock = BindValueBlock(tryExcept.Protected, contextualType);
            _propagationTargets.RemoveAt(_propagationTargets.Count - 1);
            _scope = previousScope;

            if (!target.WasTargeted)
            {
                Report("COPE-TRY-0004", "A try protected block must contain at least one '?' targeting its own except handler.", tryExcept.TryKeyword);
            }

            var handledErrorType = target.ErrorType ?? PrimitiveTypeSymbol.Error;
            var handlerBinding = new VariableSymbol(tryExcept.BindingIdentifier.Text, handledErrorType, true);
            _scope = new Scope(previousScope);
            if (!IsUsableHandlerBinding(tryExcept.BindingIdentifier) || !_scope.TryDeclare(handlerBinding))
            {
                Report("COPE-TRY-0006", "The except binding must form one read-only inferred error binding.", tryExcept.BindingIdentifier);
            }

            var handlerBlock = BindValueBlock(tryExcept.Handler, contextualType ?? protectedBlock.Type);
            _scope = previousScope;

            if (protectedBlock.Type != PrimitiveTypeSymbol.Error
                && handlerBlock.Type != PrimitiveTypeSymbol.Error
                && !TypeFacts.AreEquivalent(protectedBlock.Type, handlerBlock.Type))
            {
                Report("COPE-TRY-0002", $"Try protected value type '{protectedBlock.Type.Name}' does not match handler value type '{handlerBlock.Type.Name}'.", tryExcept.ExceptKeyword);
            }

            var resultType = protectedBlock.Type != PrimitiveTypeSymbol.Error
                ? protectedBlock.Type
                : handlerBlock.Type;
            return new BoundTryExceptExpression(handlerId, protectedBlock, handlerBinding, handledErrorType, handlerBlock, resultType);
        }

        private BoundValueBlock BindValueBlock(TryValueBlockSyntax block, TypeSymbol? contextualType)
        {
            var prefix = block.PrefixStatements.Select(BindStatement).ToArray();
            var value = BindExpression(block.ValueExpression, contextualType);
            return new BoundValueBlock(prefix, value);
        }

        private static bool IsUsableHandlerBinding(SyntaxToken binding)
            => binding.Kind == SyntaxKind.IdentifierToken && !string.IsNullOrWhiteSpace(binding.Text);

        private BoundExpression BindResultConstructor(CallExpressionSyntax call, NameExpressionSyntax name, ResultTypeSymbol resultType)
        {
            if (call.Arguments.Count != 1)
            {
                Report("COPE-RESULT-0002", $"Result constructor '{name.IdentifierToken.Text}' expects exactly one payload.", call.OpenParenToken);
                return new BoundErrorExpression();
            }

            var expectedPayloadType = name.IdentifierToken.Text == "ok" ? resultType.SuccessType : resultType.ErrorType;
            var payload = BindExpression(call.Arguments[0], expectedPayloadType);
            if (!IsAssignable(expectedPayloadType, payload.Type))
            {
                Report("COPE-RESULT-0003", $"Result constructor '{name.IdentifierToken.Text}' expected payload type '{expectedPayloadType.Name}', got '{payload.Type.Name}'.", call.OpenParenToken);
            }

            return name.IdentifierToken.Text == "ok"
                ? new BoundOkExpression(payload, resultType)
                : new BoundErrExpression(payload, resultType);
        }

        private BoundExpression BindArray(ArrayLiteralExpressionSyntax a, TypeSymbol? contextual)
        {
            return BindArrayInitializer(a, contextual);
        }

        private BoundExpression BindObject(ObjectLiteralExpressionSyntax literal, TypeSymbol? contextualType)
        {
            if (contextualType is TableRowTypeSymbol)
            {
                Report("COPE-TABLE-0016", "Table-owned rows cannot be constructed from object literals.", literal.OpenBraceToken);
                return new BoundErrorExpression();
            }
            if (contextualType is null)
            {
                return BindInferredRecordObject(literal);
            }
            if (contextualType is not RecordTypeSymbol recordType)
            {
                Report("COPE-REC-0005", "A record literal requires one expected nominal record type.", literal.OpenBraceToken);
                return new BoundErrorExpression();
            }
            if (recordType is ClassTypeSymbol classType && !ReferenceEquals(_currentClass, classType))
            {
                Report("COPE-CLASS-0010", $"Class '{classType.Name}' can be constructed only by its primary constructor or associated code.", literal.OpenBraceToken);
                return new BoundErrorExpression();
            }

            var initializers = new List<BoundRecordFieldInitializer>();
            var seen = new HashSet<RecordFieldId>();
            foreach (var property in literal.Properties)
            {
                var field = recordType.Fields.FirstOrDefault(candidate => candidate.Name == property.NameToken.Text);
                if (field is null || property.NameToken.Kind != SyntaxKind.IdentifierToken)
                {
                    string diagnosticId = recordType is ClassTypeSymbol ? "COPE-CLASS-0007" : "COPE-REC-0007";
                    string subject = recordType is ClassTypeSymbol ? "Class" : "Record";
                    Report(diagnosticId, $"{subject} '{recordType.Name}' has no returned field '{property.NameToken.Text}'.", property.NameToken);
                    BindExpression(property.ValueExpression);
                    continue;
                }
                if (!seen.Add(field.Id))
                {
                    Report(recordType is ClassTypeSymbol ? "COPE-CLASS-0007" : "COPE-REC-0008", $"Field '{field.Name}' is initialized more than once.", property.NameToken);
                }

                var value = BindExpression(property.ValueExpression, field.Type);
                if (!IsAssignable(field.Type, value.Type))
                {
                    Report(recordType is ClassTypeSymbol ? "COPE-CLASS-0007" : "COPE-REC-0009", $"Initializer for '{recordType.Name}.{field.Name}' expected '{field.Type.Name}', got '{value.Type.Name}'.", property.NameToken);
                }
                initializers.Add(new BoundRecordFieldInitializer(field, value));
            }

            foreach (RecordFieldSymbol optionalField in recordType.Fields.Where(field => field.IsOptional && !seen.Contains(field.Id)))
            {
                var option = (OptionTypeSymbol)optionalField.Type;
                initializers.Add(new BoundRecordFieldInitializer(
                    optionalField,
                    new BoundEnumValueExpression(option.NoneCase, [])));
                seen.Add(optionalField.Id);
            }

            var missing = recordType.Fields.Where(field => !seen.Contains(field.Id)).Select(field => field.Name).ToArray();
            if (missing.Length > 0)
            {
                string subject = recordType is ClassTypeSymbol ? "Class" : "Record";
                Report(recordType is ClassTypeSymbol ? "COPE-CLASS-0007" : "COPE-REC-0006", $"{subject} '{recordType.Name}' is missing fields: {string.Join(", ", missing)}.", literal.OpenBraceToken);
            }
            return new BoundRecordConstructionExpression(recordType, initializers);
        }

        private BoundExpression BindInferredRecordObject(ObjectLiteralExpressionSyntax literal)
        {
            var authoredFields = new List<(ObjectPropertySyntax Property, BoundExpression Value)>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (ObjectPropertySyntax property in literal.Properties)
            {
                BoundExpression value = BindExpression(property.ValueExpression);
                if (property.NameToken.Kind != SyntaxKind.IdentifierToken)
                {
                    Report("COPE-REC-0007", $"Inferred record fields require identifier names, got '{property.NameToken.Text}'.", property.NameToken);
                    continue;
                }
                if (!names.Add(property.NameToken.Text))
                {
                    Report("COPE-REC-0008", $"Field '{property.NameToken.Text}' is initialized more than once.", property.NameToken);
                    continue;
                }
                authoredFields.Add((property, value));
            }

            if (authoredFields.Any(field => ContainsOpenTypeParameter(field.Value.Type)))
            {
                Report(
                    "COPE-REC-0005",
                    "An inferred record literal in a generic body cannot contain open type parameters. Use a named closed record at the generic boundary.",
                    literal.OpenBraceToken);
                return new BoundErrorExpression();
            }

            string shapeIdentity = CreateInferredRecordShapeIdentity(authoredFields);
            if (!_inferredRecordShapes.TryGetValue(shapeIdentity, out RecordTypeSymbol? recordType))
            {
                string displayName = "{ " + string.Join("; ", authoredFields.Select(field => field.Property.NameToken.Text + ": " + field.Value.Type.Name)) + " }";
                string hash = ComputeStableHashHex(shapeIdentity);
                recordType = new RecordTypeSymbol(
                    displayName,
                    new RecordTypeId(_nextRecordTypeId++),
                    "copeland:inferred-record:" + shapeIdentity)
                {
                    EmissionName = "__CopeInferredRecord_" + hash
                };
                for (int index = 0; index < authoredFields.Count; index++)
                {
                    var authoredField = authoredFields[index];
                    recordType.AddField(new RecordFieldSymbol(
                        authoredField.Property.NameToken.Text,
                        new RecordFieldId(recordType.Id, index),
                        authoredField.Value.Type));
                }
                _inferredRecordShapes.Add(shapeIdentity, recordType);
                _records.Add(new BoundRecordDeclaration(recordType));
            }

            var initializers = authoredFields.Select(authoredField =>
            {
                RecordFieldSymbol field = recordType.Fields.Single(candidate => candidate.Name == authoredField.Property.NameToken.Text);
                return new BoundRecordFieldInitializer(field, authoredField.Value);
            }).ToArray();
            return new BoundRecordConstructionExpression(recordType, initializers);
        }

        private static bool ContainsOpenTypeParameter(TypeSymbol root)
        {
            var pending = new Stack<TypeSymbol>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                TypeSymbol type = pending.Pop();
                switch (type)
                {
                    case TypeParameterTypeSymbol:
                        return true;
                    case ArrayTypeSymbol array:
                        pending.Push(array.ElementType);
                        break;
                    case MutableArrayTypeSymbol array:
                        pending.Push(array.ElementType);
                        break;
                    case MapTypeSymbol map:
                        pending.Push(map.KeyType);
                        pending.Push(map.ValueType);
                        break;
                    case SetTypeSymbol set:
                        pending.Push(set.ElementType);
                        break;
                    case SpanTypeSymbol span:
                        pending.Push(span.ElementType);
                        break;
                    case ResultTypeSymbol result:
                        pending.Push(result.SuccessType);
                        pending.Push(result.ErrorType);
                        break;
                    case CallableTypeSymbol callable:
                        foreach (CallableParameterTypeSymbol parameter in callable.Parameters)
                        {
                            pending.Push(parameter.Type);
                        }
                        pending.Push(callable.ReturnType);
                        break;
                }
            }
            return false;
        }

        private static string CreateInferredRecordShapeIdentity(
            IReadOnlyList<(ObjectPropertySyntax Property, BoundExpression Value)> fields)
        {
            var identity = new StringBuilder("ordered{");
            foreach (var field in fields)
            {
                string name = field.Property.NameToken.Text;
                string typeIdentity = TypeFacts.IsFloat(field.Value.Type)
                    ? "primitive:float"
                    : ClosedTypeIdentity(field.Value.Type, MaxClosedTypeDepth);
                identity.Append(name.Length).Append(':').Append(name);
                identity.Append('=').Append(typeIdentity.Length).Append(':').Append(typeIdentity).Append(';');
            }
            return identity.Append('}').ToString();
        }
        private BoundExpression BindMatch(MatchExpressionSyntax match, TypeSymbol? contextualType)
        {
            var scrutinee = BindExpression(match.Expression);
            if (scrutinee.Type is ResultTypeSymbol resultType)
            {
                return BindResultMatch(match, scrutinee, resultType, contextualType);
            }

            if (scrutinee.Type is not EnumTypeSymbol enumType)
            {
                Report("COPE-MATCH-0001", "Match expression requires an enum value.", match.MatchKeyword);
                return new BoundErrorExpression();
            }

            var boundArms = new List<BoundMatchArm>();
            var seenCases = new HashSet<string>(StringComparer.Ordinal);
            TypeSymbol? expectedArmType = null;

            foreach (var arm in match.Arms)
            {
                if (arm.Pattern.EnumQualifier is { } qualifier
                    && (!_enumTypes.TryGetValue(qualifier.Text, out var qualifiedType) || (qualifiedType != enumType
                        && (enumType.StableIdentity is null || qualifiedType.StableIdentity != enumType.StableIdentity))))
                {
                    Report("COPE-MATCH-0002", "Qualified match case must belong to the subject enum.", qualifier);
                }
                var caseName = arm.Pattern.CaseIdentifier.Text;
                var enumCase = enumType.Cases.FirstOrDefault(c => c.Name == caseName);
                if (enumCase is null)
                {
                    Report("COPE-MATCH-0002", $"Enum '{enumType.Name}' has no case '{caseName}'.", arm.Pattern.CaseIdentifier);
                    continue;
                }

                if (!seenCases.Add(caseName))
                {
                    Report("COPE-MATCH-0003", $"Duplicate match arm for case '{caseName}'.", arm.Pattern.CaseIdentifier);
                }

                var payloadCount = arm.Pattern.PayloadIdentifiers.Count;
                if (payloadCount != enumCase.PayloadFields.Count)
                {
                    Report("COPE-MATCH-0005", $"Match arm for case '{caseName}' expects {enumCase.PayloadFields.Count} payload values, got {payloadCount}.", arm.Pattern.CaseIdentifier);
                }

                var prevScope = _scope;
                _scope = new Scope(prevScope);
                var payloadVars = new List<VariableSymbol>();
                var seenPayload = new HashSet<string>(StringComparer.Ordinal);
                for (var i = 0; i < Math.Min(payloadCount, enumCase.PayloadFields.Count); i++)
                {
                    var payloadIdentifier = arm.Pattern.PayloadIdentifiers[i];
                    if (!seenPayload.Add(payloadIdentifier.Text))
                    {
                        Report("COPE-MATCH-0006", $"Duplicate payload variable '{payloadIdentifier.Text}' in match arm for case '{caseName}'.", payloadIdentifier);
                        continue;
                    }

                    var symbol = new VariableSymbol(payloadIdentifier.Text, enumCase.PayloadFields[i].Type, true);
                    _scope.TryDeclare(symbol);
                    payloadVars.Add(symbol);
                }

                var armExpression = BindExpression(arm.Expression, contextualType ?? expectedArmType);
                _scope = prevScope;

                if (expectedArmType is null && armExpression.Type != PrimitiveTypeSymbol.Error)
                {
                    expectedArmType = armExpression.Type;
                }
                else if (expectedArmType is not null && armExpression.Type != PrimitiveTypeSymbol.Error && !IsAssignable(expectedArmType, armExpression.Type))
                {
                    Report("COPE-MATCH-0007", $"Match arm type mismatch: expected '{expectedArmType.Name}', got '{armExpression.Type.Name}'.", arm.ArrowToken);
                }

                boundArms.Add(new BoundMatchArm(enumCase, payloadVars, armExpression));
            }

            var missingCases = enumType.Cases.Where(c => !seenCases.Contains(c.Name)).Select(c => c.Name).ToArray();
            if (missingCases.Length > 0)
            {
                Report("COPE-MATCH-0004", $"Match expression for enum '{enumType.Name}' is missing cases: {string.Join(", ", missingCases)}.", match.MatchKeyword);
            }

            return new BoundMatchExpression(scrutinee, enumType, boundArms, expectedArmType ?? PrimitiveTypeSymbol.Error);
        }

        private BoundExpression BindResultMatch(MatchExpressionSyntax match, BoundExpression scrutinee, ResultTypeSymbol resultType, TypeSymbol? contextualType)
        {
            BoundExpression? okExpression = null;
            BoundExpression? errExpression = null;
            VariableSymbol? okVariable = null;
            VariableSymbol? errVariable = null;
            TypeSymbol? armType = null;
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (var arm in match.Arms)
            {
                var alternative = arm.Pattern.CaseIdentifier.Text;
                if (alternative is not "ok" and not "err")
                {
                    Report("COPE-RESULT-0004", "Result match arms must be 'ok' or 'err'.", arm.Pattern.CaseIdentifier);
                    continue;
                }

                if (!seen.Add(alternative))
                {
                    Report("COPE-RESULT-0005", $"Duplicate Result match arm '{alternative}'.", arm.Pattern.CaseIdentifier);
                }

                if (arm.Pattern.PayloadIdentifiers.Count != 1)
                {
                    Report("COPE-RESULT-0006", $"Result match arm '{alternative}' expects exactly one payload binding.", arm.Pattern.CaseIdentifier);
                }

                var payloadType = alternative == "ok" ? resultType.SuccessType : resultType.ErrorType;
                var payloadName = arm.Pattern.PayloadIdentifiers.FirstOrDefault();
                var previousScope = _scope;
                _scope = new Scope(previousScope);
                VariableSymbol? payloadVariable = null;
                if (payloadName is not null)
                {
                    payloadVariable = new VariableSymbol(payloadName.Text, payloadType, true);
                    _scope.TryDeclare(payloadVariable);
                }

                var expression = BindExpression(arm.Expression, contextualType ?? armType);
                _scope = previousScope;
                if (armType is null && expression.Type != PrimitiveTypeSymbol.Error)
                {
                    armType = expression.Type;
                }
                else if (armType is not null && expression.Type != PrimitiveTypeSymbol.Error && !IsAssignable(armType, expression.Type))
                {
                    Report("COPE-RESULT-0007", $"Result match arm type mismatch: expected '{armType.Name}', got '{expression.Type.Name}'.", arm.ArrowToken);
                }

                if (alternative == "ok")
                {
                    okExpression = expression;
                    okVariable = payloadVariable;
                }
                else
                {
                    errExpression = expression;
                    errVariable = payloadVariable;
                }
            }

            if (!seen.Contains("ok") || !seen.Contains("err"))
            {
                var missing = new[] { "ok", "err" }.Where(alternative => !seen.Contains(alternative));
                Report("COPE-RESULT-0008", $"Result match is missing arms: {string.Join(", ", missing)}.", match.MatchKeyword);
            }

            return new BoundResultMatchExpression(
                scrutinee,
                okVariable ?? new VariableSymbol("<ok>", resultType.SuccessType, true),
                okExpression ?? new BoundErrorExpression(),
                errVariable ?? new VariableSymbol("<err>", resultType.ErrorType, true),
                errExpression ?? new BoundErrorExpression(),
                armType ?? contextualType ?? PrimitiveTypeSymbol.Error);
        }

        private bool HasDeclaredDataField(TypeSymbol receiverType, string name)
        {
            if (receiverType is RecordTypeSymbol record)
            {
                return record.Fields.Any(field => field.Name == name);
            }
            if (receiverType is TableRowTypeSymbol row)
            {
                return row.Fields.Any(field => field.Name == name);
            }
            if (receiverType is TypeParameterTypeSymbol typeParameter)
            {
                TypeParameterSymbol? parameter = _currentFunction?.TypeParameters.FirstOrDefault(candidate =>
                    ReferenceEquals(candidate.Type, typeParameter));
                return parameter?.Requirements.Fields.Any(field => field.Name == name) == true;
            }
            return false;
        }

        private BoundExpression BindMember(MemberAccessExpressionSyntax m, BoundExpression? boundReceiver = null)
        {
            if (boundReceiver is null && TryGetArrayRange(m.Target, out ArrayRangeBinding range))
            {
                if (m.NameToken.Text == "length") return new BoundVariableExpression(range.Length);
                Report("COPE-RANGE-0006", "Array ranges support indexed access and .length.", m.NameToken);
                return new BoundErrorExpression();
            }
            if (m.Target is NameExpressionSyntax { IdentifierToken.Text: "String" }
                && m.NameToken.Text == "NewLine"
                && !_scope.TryLookup("String", out _))
            {
                return new BoundLiteralExpression("\n", PrimitiveTypeSymbol.String);
            }

            if (m.Target is NameExpressionSyntax { IdentifierToken.Text: "on" }
                && !_scope.TryLookup("on", out _))
            {
                if (_activeComponentEndpoints is null
                    || !_activeComponentEndpoints.TryGetValue(m.NameToken.Text, out VariableSymbol? endpoint))
                {
                    Report("COPE-COMPONENT-ON-0001", "Declare 'on " + m.NameToken.Text + "(...) => nextState' before taking its endpoint inside the owning component.", m.NameToken);
                    return new BoundErrorExpression();
                }
                if (_arrowBodyDepth > 0)
                {
                    Report("COPE-COMPONENT-ON-0002", "Capture the endpoint explicitly before using it in an arrow: capture { send: on." + m.NameToken.Text + " } (...) => send(...).", m.NameToken);
                    return new BoundErrorExpression();
                }
                _componentEndpointOwner!.UsesComponentEndpoints = true;
                RecordBatchCapture(endpoint);
                RecordComponentPresentationCapture(endpoint);
                return new BoundVariableExpression(endpoint);
            }
            if (m.Target is NameExpressionSyntax componentName
                && TryFindPrivatePresentation(componentName.IdentifierToken.Text, m.NameToken.Text, out string? owner))
            {
                Report(
                    "COPE-COMPONENT-PRIVACY-0001",
                    $"'{owner}::{m.NameToken.Text}' is private to component '{owner}'. The parent may position the component's outer host, but may not address its internal layout.",
                    m.NameToken);
                return new BoundErrorExpression();
            }

            if (TryResolveClrTypeReference(m.Target, out Type? staticType))
            {
                return BindClrProperty(m, staticType!, receiver: null);
            }

            BoundExpression? clrReceiver = null;
            if (m.Target is not NameExpressionSyntax name || !_classTypes.ContainsKey(name.IdentifierToken.Text))
            {
                clrReceiver = boundReceiver ?? BindExpression(m.Target);
                if (clrReceiver.Type is ClrTypeSymbol clrType)
                {
                    return BindClrProperty(m, clrType.RuntimeType, clrReceiver);
                }
            }

            if (m.Target is NameExpressionSyntax className
                && _classTypes.TryGetValue(className.IdentifierToken.Text, out var classType))
            {
                if (classType.FindContributionStream(m.NameToken.Text) is ContributionStreamSymbol stream)
                {
                    if (!CanAccessClassMember(classType, stream.IsPublic))
                    {
                        Report("COPE-CLASS-0009", $"Private contribution stream '{classType.Name}.{stream.Name}' is accessible only from code owned by '{classType.Name}'.", m.NameToken);
                        return new BoundErrorExpression();
                    }
                    return CreateDirectCall(stream.Accessor, [], m.NameToken);
                }
                FunctionSymbol? function = classType.FindAssociatedFunction(m.NameToken.Text);
                if (function is null)
                {
                    Report("COPE-CLASS-0006", $"Class '{classType.Name}' has no associated function '{m.NameToken.Text}'.", m.NameToken);
                    return new BoundErrorExpression();
                }
                if (!CanAccessClassMember(classType, function.IsPublic))
                {
                    Report("COPE-CLASS-0009", $"Private associated function '{classType.Name}.{function.MemberName}' is accessible only from code owned by '{classType.Name}'.", m.NameToken);
                    return new BoundErrorExpression();
                }
                if (function.IsGeneric)
                {
                    Report("COPE-CALL-0003", $"Generic associated function '{classType.Name}.{function.MemberName}' must be explicitly closed before it can be used as a callable value.", m.NameToken);
                    return new BoundErrorExpression();
                }
                return new BoundFunctionReferenceExpression(function);
            }
            if (m.Target is NameExpressionSyntax n && _enumTypes.TryGetValue(n.IdentifierToken.Text, out var enumType))
            {
                UseEnumType(enumType);
                var @case = enumType.Cases.FirstOrDefault(c => c.Name == m.NameToken.Text);
                if (@case is null)
                {
                    Report("COPE-ENUM-0004", $"Enum '{enumType.Name}' has no case '{m.NameToken.Text}'.", m.NameToken);
                    return new BoundErrorExpression();
                }
                if (@case.HasPayload)
                {
                    Report("COPE-ENUM-0007", $"Enum case '{enumType.Name}.{@case.Name}' requires arguments.", m.NameToken);
                    return new BoundErrorExpression();
                }
                return new BoundEnumValueExpression(@case, []);
            }
            var receiver = clrReceiver ?? BindExpression(m.Target);
            if (receiver.Type == PrimitiveTypeSymbol.Error)
            {
                return new BoundErrorExpression();
            }
            if (receiver.Type == PrimitiveTypeSymbol.String)
            {
                if (m.NameToken.Text == "length")
                {
                    return new BoundArrayLengthExpression(receiver);
                }

                if (m.NameToken.Text == "Length")
                {
                    ReportRepair("COPE-STRING-0001", "string does not expose .Length. Use .length.", m.NameToken, ".length");
                }
                else
                {
                    Report("COPE-STRING-0001", $"String values support only the 'length' property; '{m.NameToken.Text}' is not available.", m.NameToken);
                }
                return new BoundErrorExpression();
            }
            if (receiver.Type is ArrayTypeSymbol)
            {
                if (m.NameToken.Text == "length")
                {
                    return new BoundArrayLengthExpression(receiver);
                }

                Report("COPE-ARRAY-0001", $"Array values support only the 'length' property; '{m.NameToken.Text}' is not available.", m.NameToken);
                return new BoundErrorExpression();
            }
            if (receiver.Type is SpanTypeSymbol)
            {
                if (m.NameToken.Text == "length")
                {
                    return new BoundArrayLengthExpression(receiver);
                }

                Report("COPE-SPAN-0002", $"Span values support only the 'length' property; '{m.NameToken.Text}' is not available.", m.NameToken);
                return new BoundErrorExpression();
            }
            if (receiver.Type is MapTypeSymbol or SetTypeSymbol)
            {
                if (m.NameToken.Text != "size")
                {
                    Report("COPE-COLLECTION-0004", $"{receiver.Type.Name} has one property, 'size'; '{m.NameToken.Text}' is not available.", m.NameToken);
                    return new BoundErrorExpression();
                }
                return receiver.Type is MapTypeSymbol sized
                    ? CollectionCall("Map.size", Copeland.TS.Mir.MirNativeOperation.MapSize, PrimitiveTypeSymbol.Int, (receiver, sized))
                    : CollectionCall("Set.size", Copeland.TS.Mir.MirNativeOperation.SetSize, PrimitiveTypeSymbol.Int, (receiver, receiver.Type));
            }
            if (receiver.Type is MutableArrayTypeSymbol mutableArray)
            {
                if (m.NameToken.Text == "length")
                {
                    return new BoundMutableArrayLengthExpression(receiver);
                }
                Report("COPE-ARRAY-0001", $"MutableArray values support 'length' and freeze(); '{m.NameToken.Text}' is not available as a property.", m.NameToken);
                return new BoundErrorExpression();
            }
            if (receiver.Type is TableTypeSymbol tableType)
            {
                var column = tableType.Columns.FirstOrDefault(candidate => candidate.Name == m.NameToken.Text);
                if (column is null) { Report("COPE-TABLE-0012", $"Table '{tableType.Name}' has no column '{m.NameToken.Text}'.", m.NameToken); return new BoundErrorExpression(); }
                return new BoundTableColumnAccessExpression(receiver, tableType, column);
            }
            if (receiver.Type is TableRowTypeSymbol rowType)
            {
                var field = rowType.Fields.FirstOrDefault(candidate => candidate.Name == m.NameToken.Text);
                if (field is null) { Report("COPE-TABLE-0012", $"Row '{rowType.Name}' has no field '{m.NameToken.Text}'.", m.NameToken); return new BoundErrorExpression(); }
                return new BoundTableRowFieldAccessExpression(receiver, rowType, field);
            }
            if (receiver.Type is RecordTypeSymbol recordType)
            {
                var field = recordType.Fields.FirstOrDefault(candidate => candidate.Name == m.NameToken.Text);
                if (field is null)
                {
                    if (recordType is ClassTypeSymbol classReceiver
                        && classReceiver.FindAssociatedFunction(m.NameToken.Text) is not null)
                    {
                        Report("COPE-CLASS-0011", $"Instance call syntax is not supported. Use '{classReceiver.Name}.{m.NameToken.Text}({GuessInstanceArgument(m.Target)})'.", m.NameToken);
                        return new BoundErrorExpression();
                    }
                    Report("COPE-REC-0010", $"Record '{recordType.Name}' has no field '{m.NameToken.Text}'.", m.NameToken);
                    return new BoundErrorExpression();
                }
                if (recordType is ClassTypeSymbol owningClass && !field.IsPublic && !CanAccessClassMember(owningClass, false))
                {
                    Report("COPE-CLASS-0009", $"Private field '{owningClass.Name}.{field.Name}' is accessible only from code owned by '{owningClass.Name}'.", m.NameToken);
                    return new BoundErrorExpression();
                }
                return new BoundRecordFieldAccessExpression(receiver, recordType, field);
            }
            if (receiver.Type is TypeParameterTypeSymbol typeParameter)
            {
                var parameter = _currentFunction?.TypeParameters.FirstOrDefault(candidate => ReferenceEquals(candidate.Type, typeParameter));
                var field = parameter?.Requirements.Fields.FirstOrDefault(candidate => candidate.Name == m.NameToken.Text);
                if (field is null)
                {
                    Report("COPE-REQUIREMENT-0004", $"Type parameter '{typeParameter.Name}' has no required field '{m.NameToken.Text}'.", m.NameToken);
                    return new BoundErrorExpression();
                }
                return new BoundRequirementFieldAccessExpression(receiver, typeParameter, field);
            }
            Report("COPE-REC-0010", $"Field access requires a record receiver, got '{receiver.Type.Name}'.", m.DotToken);
            return new BoundErrorExpression();
        }

        private BoundExpression BindOptionalMember(OptionalMemberAccessExpressionSyntax syntax)
        {
            BoundExpression receiver = BindExpression(syntax.Target);
            if (receiver.Type is ResultTypeSymbol)
            {
                var propagatedTarget = new PropagateExpressionSyntax(syntax.Target, syntax.QuestionToken);
                return BindMember(new MemberAccessExpressionSyntax(propagatedTarget, syntax.DotToken, syntax.NameToken));
            }

            return BindOptionalProjection(
                receiver,
                syntax.QuestionToken,
                payloadTarget => BindMember(new MemberAccessExpressionSyntax(payloadTarget, syntax.DotToken, syntax.NameToken)));
        }

        private BoundExpression BindOptionalCall(CallExpressionSyntax call, OptionalMemberAccessExpressionSyntax syntax)
        {
            BoundExpression receiver = BindExpression(syntax.Target);
            if (receiver.Type is ResultTypeSymbol)
            {
                var propagatedTarget = new PropagateExpressionSyntax(syntax.Target, syntax.QuestionToken);
                var member = new MemberAccessExpressionSyntax(propagatedTarget, syntax.DotToken, syntax.NameToken);
                var propagatedCall = new CallExpressionSyntax(member, call.OpenParenToken, call.Arguments, call.CommaTokens, call.CloseParenToken);
                return BindCall(propagatedCall, contextualType: null);
            }

            return BindOptionalProjection(
                receiver,
                syntax.QuestionToken,
                payloadTarget =>
                {
                    var member = new MemberAccessExpressionSyntax(payloadTarget, syntax.DotToken, syntax.NameToken);
                    var projectedCall = new CallExpressionSyntax(member, call.OpenParenToken, call.Arguments, call.CommaTokens, call.CloseParenToken);
                    return BindCall(projectedCall, contextualType: null);
                });
        }

        private BoundExpression BindOptionalProjection(
            BoundExpression receiver,
            SyntaxToken anchor,
            Func<ExpressionSyntax, BoundExpression> bindProjection)
        {
            if (receiver.Type is not OptionTypeSymbol sourceOption)
            {
                Report("COPE-OPTION-0005", $"Optional chaining requires Option<T>, got '{receiver.Type.Name}'.", anchor);
                return new BoundErrorExpression();
            }

            string bindingName = "$option" + _nextOptionBindingId++;
            var bindingToken = new SyntaxToken(SyntaxKind.IdentifierToken, anchor.Position, bindingName, null);
            var binding = new VariableSymbol(bindingName, sourceOption.ValueType, true);
            Scope previousScope = _scope;
            _scope = new Scope(previousScope);
            _scope.TryDeclare(binding);
            BoundExpression projection = bindProjection(new NameExpressionSyntax(bindingToken));
            _scope = previousScope;

            if (projection.Type == PrimitiveTypeSymbol.Error)
            {
                return projection;
            }

            OptionTypeSymbol resultOption;
            BoundExpression someExpression;
            if (projection.Type is OptionTypeSymbol projectedOption)
            {
                resultOption = projectedOption;
                someExpression = projection;
            }
            else
            {
                resultOption = GetOrCreateOptionType(projection.Type);
                someExpression = new BoundEnumValueExpression(resultOption.SomeCase, [projection]);
            }

            BoundExpression noneExpression = new BoundEnumValueExpression(resultOption.NoneCase, []);
            return new BoundMatchExpression(
                receiver,
                sourceOption,
                [
                    new BoundMatchArm(sourceOption.SomeCase, [binding], someExpression),
                    new BoundMatchArm(sourceOption.NoneCase, [], noneExpression),
                ],
                resultOption);
        }

        private BoundExpression BindCoalesce(CoalesceExpressionSyntax syntax, TypeSymbol? contextualType)
        {
            BoundExpression left = BindExpression(syntax.Left);
            if (left.Type == PrimitiveTypeSymbol.Error) return new BoundErrorExpression();
            if (left.Type is not OptionTypeSymbol option)
            {
                Report("COPE-OPTION-0006", $"The left operand of '??' must be Option<T>, got '{left.Type.Name}'.", syntax.FirstQuestionToken);
                BindExpression(syntax.Right, contextualType);
                return new BoundErrorExpression();
            }

            BoundExpression fallback = BindExpression(syntax.Right, option.ValueType);
            if (!IsAssignable(option.ValueType, fallback.Type))
            {
                Report("COPE-OPTION-0007", $"The fallback for '{option.Name}' expected '{option.ValueType.Name}', got '{fallback.Type.Name}'.", syntax.SecondQuestionToken);
            }

            string bindingName = "$coalesce" + _nextOptionBindingId++;
            var binding = new VariableSymbol(bindingName, option.ValueType, true);
            return new BoundMatchExpression(
                left,
                option,
                [
                    new BoundMatchArm(option.SomeCase, [binding], new BoundVariableExpression(binding)),
                    new BoundMatchArm(option.NoneCase, [], fallback),
                ],
                option.ValueType);
        }

        private bool TryFindPrivatePresentation(string componentName, string presentationName, out string? owner)
        {
            owner = null;
            FunctionDeclarationSyntax? component = _tree.Root.Members
                .OfType<FunctionDeclarationSyntax>()
                .FirstOrDefault(function => function.Identifier.Text == componentName);
            if (component is null)
            {
                return false;
            }

            foreach (LocalPresentationDeclarationStatementSyntax declaration in component.Body.Statements.OfType<LocalPresentationDeclarationStatementSyntax>())
            {
                string? name = declaration.Stream?.Identifier.Text ?? declaration.Layout?.Identifier.Text;
                if (!string.Equals(name, presentationName, StringComparison.Ordinal))
                {
                    continue;
                }

                owner = componentName;
                return true;
            }

            return false;
        }

        private BoundExpression BindClrProperty(MemberAccessExpressionSyntax syntax, Type declaringType, BoundExpression? receiver)
        {
            if (!CopelandClrReflection.IsEnabled)
            {
                ReportClrInteropUnavailable(syntax.NameToken);
                return new BoundErrorExpression();
            }

            BindingFlags flags = BindingFlags.Public | (receiver is null ? BindingFlags.Static : BindingFlags.Instance);
            PropertyInfo[] properties = declaringType
                .GetProperties(BindingFlags.Public | BindingFlags.NonPublic | (receiver is null ? BindingFlags.Static : BindingFlags.Instance))
                .Where(property => string.Equals(property.Name, syntax.NameToken.Text, StringComparison.Ordinal)
                    && property.GetMethod is not null
                    && property.GetIndexParameters().Length == 0
                    && _clrResolver.IsMemberVisible(property.GetMethod))
                .ToArray();
            if (properties.Length == 0)
            {
                // CLR constants are values, not runtime reflection operations.
                // Keep their native primitive identity, including all 64 bits.
                FieldInfo? constant = declaringType.GetField(syntax.NameToken.Text, flags);
                if (constant is { IsLiteral: true }
                    && TryProjectClrType(constant.FieldType, out TypeSymbol constantType))
                {
                    return new BoundLiteralExpression(constant.GetRawConstantValue(), constantType);
                }
                if (declaringType.GetProperties(BindingFlags.NonPublic | (receiver is null ? BindingFlags.Static : BindingFlags.Instance))
                    .Any(property => string.Equals(property.Name, syntax.NameToken.Text, StringComparison.Ordinal)))
                {
                    Report("COPE-CLR-0004", $"CLR property '{declaringType.FullName}.{syntax.NameToken.Text}' is inaccessible.", syntax.NameToken);
                    return new BoundErrorExpression();
                }
                Report("COPE-CLR-0003", $"CLR type '{declaringType.FullName}' has no readable supported member '{syntax.NameToken.Text}'.", syntax.NameToken);
                return new BoundErrorExpression();
            }

            if (properties.Length > 1)
            {
                Report("COPE-CLR-0006", $"CLR property lookup for '{declaringType.FullName}.{syntax.NameToken.Text}' is ambiguous.", syntax.NameToken);
                return new BoundErrorExpression();
            }

            PropertyInfo property = properties[0];
            if (!TryProjectClrType(property.PropertyType, out TypeSymbol resultType))
            {
                Report("COPE-CLR-0007", $"CLR property '{declaringType.FullName}.{property.Name}' has unsupported type '{property.PropertyType}'.", syntax.NameToken);
                return new BoundErrorExpression();
            }

            return new BoundClrPropertyAccessExpression(property, receiver, resultType);
        }

        private bool CanAccessClassMember(ClassTypeSymbol owner, bool isPublic)
            => isPublic || ReferenceEquals(_currentClass, owner);

        private static string GuessInstanceArgument(ExpressionSyntax expression)
            => expression is NameExpressionSyntax name ? name.IdentifierToken.Text : "value";

        private BoundExpression BindIndex(IndexExpressionSyntax index)
        {
            if (TryGetArrayRange(index.Target, out ArrayRangeBinding range))
            {
                return BindArrayRangeIndex(index, range);
            }
            if (index.Index is RangeExpressionSyntax slice)
            {
                Report("COPE-RANGE-0005", "An array range is available only as a local const initializer.", slice.OperatorToken);
                return new BoundErrorExpression();
            }
            var receiver = BindExpression(index.Target);
            if (receiver.Type is ClrTypeSymbol clrIndexer) return BindClrIndexer(clrIndexer, receiver, index, null);
            if (receiver.Type == PrimitiveTypeSymbol.Error) return new BoundErrorExpression();
            var boundIndex = BindExpression(index.Index);
            if (receiver.Type is ArrayTypeSymbol array)
            {
                if (boundIndex.Type != PrimitiveTypeSymbol.Int)
                {
                    Report("COPE-ARRAY-0002", $"Array indexes must have type int. Found: {boundIndex.Type.Name}. Use Int.Floor, Int.Ceil, Int.Round, or Int.Truncate if an explicit float-to-int policy is intended.", index.OpenBracketToken);
                    return new BoundErrorExpression();
                }

                if (boundIndex is BoundUnaryExpression { OperatorKind: SyntaxKind.MinusToken, Operand: BoundLiteralExpression { Value: int } }
                    || boundIndex is BoundLiteralExpression { Value: int value } && value < 0)
                {
                    Report("COPE-ARRAY-0003", "Array indexes must be greater than or equal to zero.", index.OpenBracketToken);
                    return new BoundErrorExpression();
                }

                return new BoundArrayElementAccessExpression(receiver, boundIndex, array);
            }
            if (receiver.Type is SpanTypeSymbol span)
            {
                if (boundIndex.Type != PrimitiveTypeSymbol.Int)
                {
                    Report("COPE-SPAN-0003", "Span indexes must have type int.", index.OpenBracketToken);
                    return new BoundErrorExpression();
                }
                return new BoundArrayElementAccessExpression(receiver, boundIndex, new ArrayTypeSymbol(span.ElementType));
            }
            if (receiver.Type is MutableArrayTypeSymbol mutableArray)
            {
                if (boundIndex.Type != PrimitiveTypeSymbol.Int)
                {
                    Report("COPE-ARRAY-0002", "Mutable array indexes must have type int.", index.OpenBracketToken);
                    return new BoundErrorExpression();
                }
                return new BoundMutableArrayElementAccessExpression(receiver, boundIndex, mutableArray);
            }
            if (!TypeFacts.IsNumeric(boundIndex.Type))
            {
                Report("COPE-TABLE-0013", "Table and column indexes must have type 'number'.", index.OpenBracketToken);
                return new BoundErrorExpression();
            }
            TypeSymbol errorType = _tableBoundsErrorType as TypeSymbol ?? PrimitiveTypeSymbol.Error;
            return receiver.Type switch
            {
                TableTypeSymbol table => new BoundTableRowAccessExpression(receiver, boundIndex, table, new ResultTypeSymbol(table.RowType, errorType)),
                ColumnTypeSymbol column => new BoundColumnElementAccessExpression(receiver, boundIndex, new ResultTypeSymbol(column.ElementType, errorType)),
                _ => ReportInvalidIndex(index)
            };
        }

        private BoundExpression BindClrIndexer(ClrTypeSymbol owner, BoundExpression receiver, IndexExpressionSyntax index, ExpressionSyntax? assignedValue)
        {
            if (!CopelandClrReflection.IsEnabled)
            {
                ReportClrInteropUnavailable(index.OpenBracketToken);
                return new BoundErrorExpression();
            }

            IEnumerable<MethodBase> accessors = owner.RuntimeType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.GetIndexParameters().Length > 0)
                .Select(property => assignedValue is null ? property.GetMethod : property.SetMethod)
                .OfType<MethodBase>()
                .Where(_clrResolver.IsMemberVisible);
            IReadOnlyList<ExpressionSyntax> arguments = assignedValue is null ? [index.Index] : [index.Index, assignedValue];
            return BindClrInvocation(arguments, index.OpenBracketToken, accessors, receiver, owner.Name + " indexer");
        }

        private BoundExpression ReportInvalidIndex(IndexExpressionSyntax index)
        {
            Report("COPE-TABLE-0011", "Indexing is supported for arrays, record tables, and columns.", index.OpenBracketToken);
            return new BoundErrorExpression();
        }

        private BoundExpression BindWith(WithExpressionSyntax withExpression)
        {
            var source = BindExpression(withExpression.Source);
            if (source.Type is TableRowTypeSymbol)
            {
                Report("COPE-TABLE-0016", "Table-owned rows cannot be updated with 'with'.", withExpression.WithKeyword);
                return new BoundErrorExpression();
            }
            if (source.Type is TableTypeSymbol tableType)
            {
                return BindTableWith(withExpression, source, tableType);
            }
            if (source.Type is ColumnTypeSymbol)
            {
                Report("COPE-TABLE-0014", "Table columns cannot be updated with 'with'.", withExpression.WithKeyword);
                return new BoundErrorExpression();
            }
            if (source.Type is not RecordTypeSymbol recordType)
            {
                Report("COPE-REC-0012", $"A 'with' expression requires a record source, got '{source.Type.Name}'.", withExpression.WithKeyword);
                return new BoundErrorExpression();
            }
            if (recordType is ClassTypeSymbol classType && !ReferenceEquals(_currentClass, classType))
            {
                Report("COPE-CLASS-0012", $"Class '{classType.Name}' can be updated with 'with' only by its associated code.", withExpression.WithKeyword);
                return new BoundErrorExpression();
            }
            if (withExpression.Replacements.Properties.Count == 0)
            {
                Report("COPE-REC-0013", "A 'with' expression requires at least one replacement.", withExpression.WithKeyword);
            }

            var replacements = new List<BoundRecordFieldInitializer>();
            var seen = new HashSet<RecordFieldId>();
            foreach (var property in withExpression.Replacements.Properties)
            {
                var field = recordType.Fields.FirstOrDefault(candidate => candidate.Name == property.NameToken.Text);
                if (field is null || property.NameToken.Kind != SyntaxKind.IdentifierToken)
                {
                    Report("COPE-REC-0007", $"Record '{recordType.Name}' has no field '{property.NameToken.Text}'.", property.NameToken);
                    BindExpression(property.ValueExpression);
                    continue;
                }
                if (recordType is ClassTypeSymbol owningClass && !field.IsPublic && !CanAccessClassMember(owningClass, false))
                {
                    Report("COPE-CLASS-0009", $"Private field '{owningClass.Name}.{field.Name}' is accessible only from code owned by '{owningClass.Name}'.", property.NameToken);
                    BindExpression(property.ValueExpression);
                    continue;
                }
                if (!seen.Add(field.Id))
                {
                    Report("COPE-REC-0008", $"Field '{field.Name}' is replaced more than once.", property.NameToken);
                }
                var value = BindExpression(property.ValueExpression, field.Type);
                if (!IsAssignable(field.Type, value.Type))
                {
                    Report("COPE-REC-0014", $"Replacement for '{recordType.Name}.{field.Name}' expected '{field.Type.Name}', got '{value.Type.Name}'.", property.NameToken);
                }
                replacements.Add(new BoundRecordFieldInitializer(field, value));
            }
            return new BoundRecordWithExpression(source, recordType, replacements);
        }

        private BoundExpression BindTableWith(
            WithExpressionSyntax withExpression,
            BoundExpression source,
            TableTypeSymbol tableType)
        {
            if (withExpression.Replacements.Properties.Count == 0)
            {
                Report("COPE-TABLE-0020", "A table 'with' expression requires at least one replacement column.", withExpression.WithKeyword);
            }

            BoundTableDefinition? definition = _tables.SingleOrDefault(candidate => candidate.TableType.Id == tableType.Id);
            if (definition is BoundDerivedTableDefinition)
            {
                Report("COPE-DERIVE-0009", $"Derived table '{tableType.Name}' is read-only and cannot be updated with 'with'.", withExpression.WithKeyword);
                foreach (ObjectPropertySyntax property in withExpression.Replacements.Properties)
                {
                    BindExpression(property.ValueExpression);
                }
                return new BoundErrorExpression();
            }
            var replacements = new List<BoundTableColumnReplacement>();
            var seen = new HashSet<TableColumnId>();
            foreach (ObjectPropertySyntax property in withExpression.Replacements.Properties)
            {
                TableColumnSymbol? column = tableType.Columns.FirstOrDefault(
                    candidate => candidate.Name == property.NameToken.Text);
                if (column is null || property.NameToken.Kind != SyntaxKind.IdentifierToken)
                {
                    Report("COPE-TABLE-0012", $"Table '{tableType.Name}' has no column '{property.NameToken.Text}'.", property.NameToken);
                    BindExpression(property.ValueExpression);
                    continue;
                }
                if (!seen.Add(column.Id))
                {
                    Report("COPE-TABLE-0021", $"Column '{column.Name}' is replaced more than once.", property.NameToken);
                }

                BoundExpression value = property.ValueExpression is ArrayLiteralExpressionSyntax literal
                    ? BindArrayInitializer(literal, new ArrayTypeSymbol(column.Type), definition?.RowCount)
                    : BindExpression(property.ValueExpression, new ArrayTypeSymbol(column.Type));
                if (value is not BoundArrayExpression array)
                {
                    Report(
                        "COPE-TABLE-0022",
                        $"Replacement for '{tableType.Name}.{column.Name}' must be an authored array literal.",
                        property.NameToken);
                    continue;
                }
                if (definition is not null && array.Length != definition.RowCount)
                {
                    Report(
                        "COPE-TABLE-0008",
                        $"Replacement column '{tableType.Name}.{column.Name}' has {array.Length} cells; expected {definition.RowCount}.",
                        property.NameToken);
                }
                foreach (BoundExpression element in array.Elements)
                {
                    if (BindTableConstant(element) is null)
                    {
                        Report(
                            "COPE-TABLE-0009",
                            $"Replacement cells for '{tableType.Name}.{column.Name}' must be static deeply immutable constants.",
                            property.NameToken);
                        break;
                    }
                }
                replacements.Add(new BoundTableColumnReplacement(column, array));
            }

            foreach (BoundTableColumnReplacement replacement in replacements)
            {
                BoundTableConstant?[] values = replacement.Value.MapLogicalElements(BindTableConstant)
                    .ToArray();
                if (values.Any(value => value is null))
                {
                    continue;
                }

                BoundTableConstant[] constants = values.Cast<BoundTableConstant>().ToArray();
                if (tableType.KeyColumn?.Id == replacement.Column.Id)
                {
                    ValidateUniqueKeyValues(tableType, constants, withExpression.WithKeyword);
                }

                TableReferenceSymbol? reference = replacement.Column.Reference;
                if (reference is not null)
                {
                    BoundTableDefinition? targetDefinition = _tables.SingleOrDefault(
                        candidate => candidate.TableType.Id == reference.TargetTable.Id);
                    BoundTableColumnDefinition? targetKey = targetDefinition?.Columns.SingleOrDefault(
                        candidate => candidate.Column.Id == reference.TargetKey.Id);
                    if (targetKey is not null)
                    {
                        ValidateReferenceValues(reference, constants, targetKey.Cells, withExpression.WithKeyword);
                    }
                }
            }
            return new BoundTableWithExpression(source, tableType, replacements);
        }

        private TypeSymbol BindType(TypeSyntax? type, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            if (type is null) { Report(missingId, $"Missing type annotation for {missingPrefix} '{anchor.Text}'.", anchor); return PrimitiveTypeSymbol.Error; }
            return type switch
            {
                PredefinedTypeSyntax p => p.Keyword.Kind switch
                {
                    SyntaxKind.NumberKeyword => PrimitiveTypeSymbol.Number,
                    SyntaxKind.IntKeyword => PrimitiveTypeSymbol.Int,
                    SyntaxKind.LongKeyword => PrimitiveTypeSymbol.Long,
                    SyntaxKind.FloatKeyword => PrimitiveTypeSymbol.Float,
                    SyntaxKind.StringKeyword => PrimitiveTypeSymbol.String,
                    SyntaxKind.BooleanKeyword => PrimitiveTypeSymbol.Boolean,
                    SyntaxKind.VoidKeyword => PrimitiveTypeSymbol.Void,
                    SyntaxKind.NullKeyword => ReportedNullType(p.Keyword),
                    _ => PrimitiveTypeSymbol.Error
                },
                ArrayTypeSyntax a => new ArrayTypeSymbol(BindType(a.ElementType, anchor, missingId, missingPrefix)),
                StructuralObjectTypeSyntax o => BindStructuralObjectType(o, anchor, missingId, missingPrefix),
                UnionTypeSyntax u => new UnionTypeSymbol([BindType(u.Left, anchor, missingId, missingPrefix), BindType(u.Right, anchor, missingId, missingPrefix)]),
                IntersectionTypeSyntax i => new IntersectionTypeSymbol([BindType(i.Left, anchor, missingId, missingPrefix), BindType(i.Right, anchor, missingId, missingPrefix)]),
                GenericTypeSyntax generic => generic.Identifier.Text is "MutableArray" or "MutableList"
                    ? BindMutableArrayType(generic, anchor, missingId, missingPrefix)
                    : generic.Identifier.Text == "Span"
                        ? BindSpanType(generic, anchor, missingId, missingPrefix)
                    : generic.Identifier.Text == "Option"
                        ? BindOptionType(generic, anchor, missingId, missingPrefix)
                        : BindGenericClrOrStructuralType(generic, anchor, missingId, missingPrefix),
                LiteralTypeSyntax literal => ReportInvalidLiteralType(literal.LiteralToken),
                AsyncTypeSyntax a => new AsyncTypeSymbol(BindType(a.EventualType, anchor, missingId, missingPrefix)),
                IterableTypeSyntax i => new IterableTypeSymbol(BindType(i.ElementType, anchor, missingId, missingPrefix)),
                ColumnTypeSyntax c => new ColumnTypeSymbol(BindType(c.ElementType, anchor, "COPE-TABLE-0019", "column element")),
                CallableTypeSyntax c => BindCallableType(c, anchor, missingId, missingPrefix),
                QualifiedRowTypeSyntax q => ResolveQualifiedRowType(q),
                ParenthesizedTypeSyntax p => BindType(p.Type, anchor, missingId, missingPrefix),
                ResultTypeSyntax r => BindResultType(r, anchor, missingId, missingPrefix),
                IdentifierTypeSyntax i => ResolveIdentifierType(i),
                _ => PrimitiveTypeSymbol.Error
            };
        }

        private bool IsImportedGenericClrName(string name)
            => _clrImportedTypes.Keys.Any(key => key.StartsWith(name + "`", StringComparison.Ordinal));

        private TypeSymbol BindGenericClrOrStructuralType(GenericTypeSyntax syntax, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            TypeSymbol? authored = BindAuthoredGenericType(syntax);
            if (authored is not null) return authored;
            if (syntax.Identifier.Text is "Map" or "MutableMap" or "Set" or "MutableSet")
            {
                return BindCollectionType(syntax);
            }

            if (!IsImportedGenericClrName(syntax.Identifier.Text)) return BindStructuralProjection(syntax, anchor, missingId, missingPrefix);
            Type? closed = CloseGenericClrType(syntax.Identifier, syntax.TypeArguments);
            return closed is null ? PrimitiveTypeSymbol.Error : new ClrTypeSymbol(closed);
        }

        private Type? CloseGenericClrType(SyntaxToken name, IReadOnlyList<TypeSyntax> typeArguments)
        {
            if (!CopelandClrReflection.IsEnabled)
            {
                ReportClrInteropUnavailable(name);
                return null;
            }

            if (!_clrImportedTypes.TryGetValue(name.Text + "`" + typeArguments.Count, out List<Type>? candidates))
            {
                Report("COPE-CLR-GENERIC-0001", $"CLR generic type '{name.Text}' does not accept {typeArguments.Count} type arguments.", name);
                return null;
            }
            if (candidates.Count != 1)
            {
                Report("COPE-CLR-0002", $"CLR generic type '{name.Text}' is ambiguous across imports.", name);
                return null;
            }
            var runtimeArguments = new List<Type>();
            foreach (TypeSyntax argumentSyntax in typeArguments)
            {
                TypeSymbol argument = BindType(argumentSyntax, name, "COPE-CLR-GENERIC-0002", "CLR type argument");
                if (argument == PrimitiveTypeSymbol.Error) return null;
                Type? runtime = argument switch
                {
                    ClrTypeSymbol clr => clr.RuntimeType,
                    PrimitiveTypeSymbol primitive when TypeFacts.IsInt(primitive) => typeof(int),
                    PrimitiveTypeSymbol primitive when TypeFacts.IsLong(primitive) => typeof(long),
                    PrimitiveTypeSymbol primitive when TypeFacts.IsFloat(primitive) => typeof(double),
                    PrimitiveTypeSymbol primitive when primitive == PrimitiveTypeSymbol.String => typeof(string),
                    PrimitiveTypeSymbol primitive when primitive == PrimitiveTypeSymbol.Boolean => typeof(bool),
                    _ => null,
                };
                if (runtime is null)
                {
                    Report("COPE-CLR-GENERIC-0002", $"'{argument.Name}' has no admitted CLR generic type-argument mapping. Use int, float, string, boolean, or an imported CLR type.", name);
                    return null;
                }
                runtimeArguments.Add(runtime);
            }
            Type definition = candidates[0];
            if (definition.IsNested)
            {
                Report("COPE-CLR-GENERIC-0003", "Nested CLR generic owners are not yet supported. Use a non-nested imported CLR collection type.", name);
                return null;
            }
            try
            {
                Type closed = definition.MakeGenericType(runtimeArguments.ToArray());
                if (!_clrResolver.IsTypeVisible(closed))
                {
                    Report("COPE-CLR-0004", $"CLR generic type '{name.Text}' is inaccessible.", name);
                    return null;
                }
                return closed;
            }
            catch (ArgumentException)
            {
                Report("COPE-CLR-GENERIC-0002", $"Type arguments do not satisfy the CLR constraints of '{name.Text}'. Use arguments satisfying its declared CLR constraints.", name);
                return null;
            }
        }

        private TypeSymbol BindMutableArrayType(GenericTypeSyntax syntax, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            if (syntax.TypeArguments.Count != 1)
            {
                Report("COPE-ARRAY-0005", $"{syntax.Identifier.Text} expects exactly one element type.", syntax.Identifier);
                return PrimitiveTypeSymbol.Error;
            }
            TypeSymbol element = BindType(syntax.TypeArguments[0], anchor, missingId, missingPrefix);
            bool isGrowable = syntax.Identifier.Text == "MutableList";
            if (isGrowable && element == PrimitiveTypeSymbol.Void)
            {
                Report("COPE-ARRAY-0009", "MutableList<T> requires a value element type.", syntax.Identifier);
                return PrimitiveTypeSymbol.Error;
            }
            return new MutableArrayTypeSymbol(element, isGrowable);
        }

        private TypeSymbol BindSpanType(GenericTypeSyntax syntax, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            if (syntax.TypeArguments.Count != 1)
            {
                Report("COPE-SPAN-0001", "Span expects exactly one element type.", syntax.Identifier);
                return PrimitiveTypeSymbol.Error;
            }

            return new SpanTypeSymbol(BindType(syntax.TypeArguments[0], anchor, missingId, missingPrefix));
        }

        private TypeSymbol BindOptionType(GenericTypeSyntax syntax, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            if (syntax.TypeArguments.Count != 1)
            {
                Report("COPE-OPTION-0001", "Option expects exactly one value type.", syntax.Identifier);
                return PrimitiveTypeSymbol.Error;
            }

            TypeSymbol valueType = BindType(syntax.TypeArguments[0], anchor, missingId, missingPrefix);
            ValidateRuntimeValueType(valueType, syntax.Identifier, "Option value");
            return valueType == PrimitiveTypeSymbol.Error
                ? PrimitiveTypeSymbol.Error
                : GetOrCreateOptionType(valueType);
        }

        private OptionTypeSymbol GetOrCreateOptionType(TypeSymbol valueType)
        {
            string key = ContainsOpenTypeParameter(valueType)
                ? ClosedTypeIdentity(valueType, MaxClosedTypeDepth)
                : valueType.Name;
            if (_optionTypes.TryGetValue(key, out OptionTypeSymbol? existing))
            {
                return existing;
            }

            byte[] digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key));
            string suffix = Convert.ToHexString(digest.AsSpan(0, 8));
            var created = new OptionTypeSymbol(valueType, "__CopeOption_" + suffix);
            _optionTypes.Add(key, created);
            return created;
        }

        private TypeSymbol BindStructuralProjection(GenericTypeSyntax syntax, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            string operation = syntax.Identifier.Text;
            if (operation is not ("Pick" or "Omit" or "Partial" or "Required" or "Readonly"))
            {
                Report("COPE-STATIC-0009", $"Unsupported generic structural type '{operation}'.", syntax.Identifier);
                return PrimitiveTypeSymbol.Error;
            }
            int expectedArgumentCount = operation is "Pick" or "Omit" ? 2 : 1;
            if (syntax.TypeArguments.Count != expectedArgumentCount)
            {
                Report("COPE-STATIC-0009", $"{operation} expects {expectedArgumentCount} type argument(s).", syntax.Identifier);
                return PrimitiveTypeSymbol.Error;
            }
            TypeSymbol source = BindType(syntax.TypeArguments[0], anchor, missingId, missingPrefix);
            IReadOnlyList<StructuralFieldSymbol> sourceFields = EnumerateStructuralFields(source).ToArray();
            if (sourceFields.Count == 0 && source is not StructuralObjectTypeSymbol and not RecordTypeSymbol)
            {
                Report("COPE-STATIC-0011", $"{operation} requires a structural type or record, not '{source.Name}'.", syntax.Identifier);
                return PrimitiveTypeSymbol.Error;
            }
            var fields = sourceFields.ToList();
            if (operation is "Pick" or "Omit")
            {
                if (syntax.TypeArguments[1] is not LiteralTypeSyntax { LiteralToken.Value: string key })
                {
                    Report("COPE-STATIC-0009", $"{operation} keys must be statically known string literals.", syntax.Identifier);
                    return PrimitiveTypeSymbol.Error;
                }
                bool found = fields.Any(field => field.Name == key);
                if (!found)
                {
                    Report("COPE-STATIC-0009", $"{operation} key '{key}' is not a field of '{source.Name}'.", syntax.Identifier);
                    return PrimitiveTypeSymbol.Error;
                }
                fields = operation == "Pick"
                    ? fields.Where(field => field.Name == key).ToList()
                    : fields.Where(field => field.Name != key).ToList();
            }
            else if (operation == "Partial")
            {
                fields = fields.Select(field => new StructuralFieldSymbol(field.Name, field.Type, field.Ordinal, true, field.IsReadOnly)).ToList();
            }
            else if (operation == "Required")
            {
                fields = fields.Select(field => new StructuralFieldSymbol(field.Name, field.Type, field.Ordinal, false, field.IsReadOnly)).ToList();
            }
            else
            {
                fields = fields.Select(field => new StructuralFieldSymbol(field.Name, field.Type, field.Ordinal, field.IsOptional, true)).ToList();
            }
            return new StructuralProjectionTypeSymbol(operation, source, fields);
        }

        private TypeSymbol ReportInvalidLiteralType(SyntaxToken token)
        {
            Report("COPE-STATIC-0009", $"Literal type '{token.Text}' is valid only as a Pick or Omit key.", token);
            return PrimitiveTypeSymbol.Error;
        }

        private StructuralObjectTypeSymbol BindStructuralObjectType(
            StructuralObjectTypeSyntax syntax,
            SyntaxToken anchor,
            string missingId,
            string missingPrefix)
        {
            var fields = new List<StructuralFieldSymbol>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (StructuralTypeFieldSyntax field in syntax.Fields)
            {
                if (!names.Add(field.Identifier.Text))
                {
                    Report("COPE-STATIC-0003", $"Duplicate structural field '{field.Identifier.Text}'.", field.Identifier);
                    continue;
                }
                fields.Add(new StructuralFieldSymbol(
                    field.Identifier.Text,
                    BindType(field.Type, field.Identifier, missingId, missingPrefix),
                    fields.Count,
                    field.QuestionToken is not null,
                    field.ReadonlyKeyword is not null));
            }
            return new StructuralObjectTypeSymbol(fields);
        }

        private TypeSymbol BindCallableType(CallableTypeSyntax syntax, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            if (syntax.Parameters.Count > MaxCallableParameters)
            {
                Report("COPE-CALL-0001", $"Callable types support at most {MaxCallableParameters} parameters.", syntax.Parameters[MaxCallableParameters].Identifier);
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var parameters = syntax.Parameters.Select(parameter =>
            {
                if (!names.Add(parameter.Identifier.Text))
                {
                    Report("COPE-BIND-0005", $"Duplicate callable parameter '{parameter.Identifier.Text}'.", parameter.Identifier);
                }
                return new CallableParameterTypeSymbol(parameter.Identifier.Text, BindType(parameter.Type, parameter.Identifier, missingId, missingPrefix));
            }).ToArray();
            var callable = new CallableTypeSymbol(parameters, BindType(syntax.ReturnType, anchor, missingId, missingPrefix));
            if (GetCallableTypeDepth(callable) > MaxCallableTypeDepth)
            {
                Report("COPE-CALL-0002", $"Callable type nesting exceeds the limit of {MaxCallableTypeDepth}.", syntax.ArrowToken);
            }
            return callable;
        }

        private static int GetCallableTypeDepth(TypeSymbol root)
        {
            var worklist = new Stack<(TypeSymbol Type, int CallableDepth)>();
            worklist.Push((root, 0));
            var maximum = 0;
            while (worklist.Count > 0)
            {
                var (type, callableDepth) = worklist.Pop();
                switch (type)
                {
                    case CallableTypeSymbol callable:
                        callableDepth++;
                        maximum = Math.Max(maximum, callableDepth);
                        foreach (var parameter in callable.Parameters) worklist.Push((parameter.Type, callableDepth));
                        worklist.Push((callable.ReturnType, callableDepth));
                        break;
                    case ArrayTypeSymbol array:
                        worklist.Push((array.ElementType, callableDepth));
                        break;
                    case ResultTypeSymbol result:
                        worklist.Push((result.SuccessType, callableDepth));
                        worklist.Push((result.ErrorType, callableDepth));
                        break;
                    case ColumnTypeSymbol column:
                        worklist.Push((column.ElementType, callableDepth));
                        break;
                }
            }
            return maximum;
        }

        private TypeSymbol ResolveQualifiedRowType(QualifiedRowTypeSyntax type)
        {
            if (_tableTypes.TryGetValue(type.TableIdentifier.Text, out var table) && type.RowIdentifier.Text == "Row") return table.RowType;
            if (_aliases.TryGetValue(type.TableIdentifier.Text, out var alias)
                && alias.CanonicalType is TableTypeSymbol aliasedTable
                && type.RowIdentifier.Text == "Row")
            {
                return aliasedTable.RowType;
            }
            Report("COPE-TABLE-0019", $"Unknown table row type '{type.TableIdentifier.Text}.{type.RowIdentifier.Text}'.", type.TableIdentifier);
            return PrimitiveTypeSymbol.Error;
        }

        private TypeSymbol BindResultType(ResultTypeSyntax type, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            if (type.ErrorType is ResultTypeSyntax)
            {
                Report("COPE-RESULT-0009", "Repeated '!' in a type requires parentheses around the nested Result type.", type.BangToken);
            }

            return new ResultTypeSymbol(
                BindType(type.SuccessType, anchor, missingId, missingPrefix),
                BindResultErrorType(type.ErrorType, anchor, missingId, missingPrefix));
        }


        private BoundExpression BindPropagate(PropagateExpressionSyntax p)
        {
            var operand = BindExpression(p.Operand);
            if (operand.Type is not ResultTypeSymbol operandResult)
            {
                Report("COPE-TYPE-0016", "'?' can only be applied to a Result expression.", p.QuestionToken);
                return new BoundErrorExpression();
            }

            if (_propagationTargets.Count > 0)
            {
                var handler = _propagationTargets[^1];
                if (handler.ErrorType is null)
                {
                    handler.ErrorType = operandResult.ErrorType;
                }
                else if (!TypeFacts.AreEquivalent(handler.ErrorType, operandResult.ErrorType))
                {
                    Report("COPE-TRY-0003", $"Propagation error type '{operandResult.ErrorType.Name}' does not match inferred except error type '{handler.ErrorType.Name}'.", p.QuestionToken);
                    return new BoundErrorExpression();
                }

                handler.WasTargeted = true;
                return new BoundPropagateExpression(operand, operandResult, new BoundPropagationTarget.LexicalExcept(handler.HandlerId));
            }

            if (_currentFunction?.ReturnType is not ResultTypeSymbol functionResult)
            {
                Report("COPE-TYPE-0014", "'?' can only be used inside a function returning a compatible Result type or a protected try block.", p.QuestionToken);
                return new BoundErrorExpression();
            }
            if (!TypeFacts.AreEquivalent(functionResult.ErrorType, operandResult.ErrorType))
            {
                Report("COPE-TYPE-0015", $"Cannot propagate error type '{operandResult.ErrorType.Name}' from function returning error type '{functionResult.ErrorType.Name}'.", p.QuestionToken);
                return new BoundErrorExpression();
            }

            return new BoundPropagateExpression(operand, operandResult, new BoundPropagationTarget.FunctionReturn());
        }

        private BoundExpression BindUnwrap(UnwrapExpressionSyntax u)
        {
            var operand = BindExpression(u.Operand);
            if (operand.Type is not ResultTypeSymbol resultType)
            {
                Report("COPE-TYPE-0019", "'!' can only be applied to a Result expression.", u.BangToken);
                return new BoundErrorExpression();
            }

            return new BoundUnwrapExpression(operand, resultType);
        }

        private BoundExpression BindNullLiteral(LiteralExpressionSyntax l)
        {
            ReportRepair("COPE-PROFILE-0005", "Null is not supported in Browser TypeScript Profile v1. Use Option<T> with Some(value) or None.", l.LiteralToken, "Option<T> with Some(value) or None");
            return new BoundErrorExpression();
        }

        private TypeSymbol BindResultErrorType(TypeSyntax type, SyntaxToken anchor, string missingId, string missingPrefix)
        {
            return type switch
            {
                IdentifierTypeSyntax i when _activeTypeParameters is not null && _activeTypeParameters.TryGetValue(i.Identifier.Text, out var typeParameter) => HostParameterType(typeParameter, i.Identifier),
                IdentifierTypeSyntax i when _aliases.TryGetValue(i.Identifier.Text, out var alias) => alias.CanonicalType,
                IdentifierTypeSyntax i when _enumTypes.TryGetValue(i.Identifier.Text, out var enumType) => UseEnumType(enumType),
                IdentifierTypeSyntax i when _recordTypes.TryGetValue(i.Identifier.Text, out var recordType) => recordType,
                IdentifierTypeSyntax i => new ErrorNominalTypeSymbol(i.Identifier.Text),
                PredefinedTypeSyntax p when p.Keyword.Kind == SyntaxKind.NullKeyword => ReportedNullType(p.Keyword),
                PredefinedTypeSyntax => BindType(type, anchor, missingId, missingPrefix),
                ArrayTypeSyntax a => new ArrayTypeSymbol(BindResultErrorType(a.ElementType, anchor, missingId, missingPrefix)),
                ParenthesizedTypeSyntax p => BindResultErrorType(p.Type, anchor, missingId, missingPrefix),
                ResultTypeSyntax r => new ResultTypeSymbol(
                    BindType(r.SuccessType, anchor, missingId, missingPrefix),
                    BindResultErrorType(r.ErrorType, anchor, missingId, missingPrefix)),
                _ => PrimitiveTypeSymbol.Error
            };
        }

        private TypeSymbol ReportedNullType(SyntaxToken token)
        {
            Report("COPE-PROFILE-0005", "Null is not supported in Browser TypeScript Profile v1. Use fallible functions or an explicit option type when available.", token);
            return PrimitiveTypeSymbol.Error;
        }

        private TypeSymbol ResolveIdentifierType(IdentifierTypeSyntax i)
        {
            if (i.Identifier.Text == "Length")
            {
                return LengthTypeSymbol.Instance;
            }
            if (i.Identifier.Text == "Layout") return LayoutValueTypeSymbol.Instance;
            if (_aliases.TryGetValue(i.Identifier.Text, out var genericAlias) && genericAlias.TypeParameters.Count > 0)
            {
                var arguments = BindHostArguments(genericAlias.TypeParameters, [], i.Identifier);
                ValidateHostRequirements(genericAlias.TypeParameters, arguments, i.Identifier);
                return SubstituteType(genericAlias.CanonicalType, HostSubstitutions(genericAlias.TypeParameters, arguments));
            }
            if (_recordTypes.TryGetValue(i.Identifier.Text, out var genericRecord) && genericRecord.TypeParameters.Count > 0)
            {
                var arguments = BindHostArguments(genericRecord.TypeParameters, [], i.Identifier);
                ValidateHostRequirements(genericRecord.TypeParameters, arguments, i.Identifier);
                return CloseHostRecord(genericRecord, arguments);
            }
            if (i.Identifier.Text == "any")
            {
                ReportRepair("COPE-PROFILE-0012", "any erases the type needed for deterministic layout. Use a concrete value type, a nominal record, or a generic <T extends FieldRequirement>.", i.Identifier, "a concrete value type, a nominal record, or a generic <T extends FieldRequirement>");
                return PrimitiveTypeSymbol.Error;
            }

            if (i.Identifier.Text == ArtifactTypeSymbol.ProjectTree.Name) return ArtifactTypeSymbol.ProjectTree;
            if (i.Identifier.Text == ArtifactTypeSymbol.FileArtifact.Name) return ArtifactTypeSymbol.FileArtifact;
            if (i.Identifier.Text == ArtifactTypeSymbol.DirectoryArtifact.Name) return ArtifactTypeSymbol.DirectoryArtifact;
            if (i.Identifier.Text == ArtifactTypeSymbol.TextFileArtifact.Name) return ArtifactTypeSymbol.TextFileArtifact;
            if (i.Identifier.Text == ArtifactTypeSymbol.SourceFileArtifact.Name) return ArtifactTypeSymbol.SourceFileArtifact;
            if (i.Identifier.Text == ArtifactTypeSymbol.ProjectFile.Name) return ArtifactTypeSymbol.ProjectFile;
            if (i.Identifier.Text == ArtifactTypeSymbol.TestFile.Name) return ArtifactTypeSymbol.TestFile;
            if (i.Identifier.Text == ArtifactTypeSymbol.DotNetSolution.Name) return ArtifactTypeSymbol.DotNetSolution;
            if (i.Identifier.Text == ArtifactTypeSymbol.DotNetProject.Name) return ArtifactTypeSymbol.DotNetProject;
            if (i.Identifier.Text == ArtifactTypeSymbol.TypeScriptWorkspace.Name) return ArtifactTypeSymbol.TypeScriptWorkspace;
            if (i.Identifier.Text == ArtifactTypeSymbol.NpmPackageManifest.Name) return ArtifactTypeSymbol.NpmPackageManifest;
            if (i.Identifier.Text == ArtifactTypeSymbol.NpmDependency.Name) return ArtifactTypeSymbol.NpmDependency;
            if (i.Identifier.Text == ArtifactTypeSymbol.CopelandSourceSet.Name) return ArtifactTypeSymbol.CopelandSourceSet;
            if (i.Identifier.Text == ArtifactTypeSymbol.CopelandProjectTypeSet.Name) return ArtifactTypeSymbol.CopelandProjectTypeSet;
            if (i.Identifier.Text == ArtifactTypeSymbol.Diagram.Name) return ArtifactTypeSymbol.Diagram;
            if (i.Identifier.Text == ArtifactTypeSymbol.DiagramNode.Name) return ArtifactTypeSymbol.DiagramNode;
            if (i.Identifier.Text == ArtifactTypeSymbol.DiagramEdge.Name) return ArtifactTypeSymbol.DiagramEdge;
            if (_projectTypes.HasFlag(CopelandProjectTypeSet.TextDocuments) && i.Identifier.Text == "Document") return DocumentTypeSymbol.Instance;
            if ((IsVuePresentation || IsCopelandPresentation) && i.Identifier.Text == "VueNode") return VueNodeTypeSymbol.Instance;
            if (IsCopelandPresentation && i.Identifier.Text == "View") return ViewTypeSymbol.Instance;
            if (_projectTypes.HasFlag(CopelandProjectTypeSet.ReactComponents) || IsCopelandPresentation)
            {
                if (i.Identifier.Text == "ReactNode") return ReactNodeTypeSymbol.Instance;
                if (i.Identifier.Text == "ReactRoot") return ReactRootTypeSymbol.Instance;
                if (i.Identifier.Text == "ReactMountElement") return ReactMountElementTypeSymbol.Instance;
            }
            if (_aliases.TryGetValue(i.Identifier.Text, out var alias))
                return alias.CanonicalType;
            if (_activeTypeParameters is not null && _activeTypeParameters.TryGetValue(i.Identifier.Text, out var typeParameter))
                return HostParameterType(typeParameter, i.Identifier);
            if (_interfaces.ContainsKey(i.Identifier.Text))
            {
                Report(
                    "COPE-INTERFACE-0005",
                    $"Interface '{i.Identifier.Text}' is a field requirement, not a storage type. Use it as a generic constraint, for example '<T extends {i.Identifier.Text}>(value: T)'.",
                    i.Identifier);
                return PrimitiveTypeSymbol.Error;
            }
            if (i.Identifier.Text == "CsrBatch" && !_enumTypes.ContainsKey(i.Identifier.Text)
                && !_recordTypes.ContainsKey(i.Identifier.Text) && !_tableTypes.ContainsKey(i.Identifier.Text)
                && !_clrImportedTypes.ContainsKey(i.Identifier.Text))
            {
                return PrimitiveTypeSymbol.CsrBatch;
            }
            if (_enumTypes.TryGetValue(i.Identifier.Text, out var enumType))
                return UseEnumType(enumType);
            if (_recordTypes.TryGetValue(i.Identifier.Text, out var recordType))
                return recordType;
            if (_tableTypes.TryGetValue(i.Identifier.Text, out var tableType))
                return tableType;
            if (_clrImportedTypes.TryGetValue(i.Identifier.Text, out List<Type>? clrCandidates))
            {
                if (clrCandidates.Count == 1 && _clrResolver.IsTypeVisible(clrCandidates[0]))
                {
                    if (clrCandidates[0] == typeof(long)) return PrimitiveTypeSymbol.Long;
                    return new ClrTypeSymbol(clrCandidates[0]);
                }

                Report("COPE-CLR-0002", $"CLR type '{i.Identifier.Text}' is ambiguous across imported CLR namespaces.", i.Identifier);
                return PrimitiveTypeSymbol.Error;
            }
            if (_currentAliasDeclaration is not null)
            {
                Report(
                    "COPE-ALIAS-0004",
                    $"Unknown type '{i.Identifier.Text}' in alias '{_currentAliasDeclaration.Identifier.Text}'.",
                    i.Identifier);
            }
            else
            {
                Report("COPE-BIND-0004", $"Unknown type '{i.Identifier.Text}'.", i.Identifier);
            }
            return PrimitiveTypeSymbol.Error;
        }

        // `value.Method(...)` on a Copeland value (string, record, array, ...) is
        // not a receiver call and not an enum case. Without this check the call
        // fell through to enum construction and reported COPE-ENUM-0010 against
        // the variable, which names neither the value nor the missing method.
        private bool TryBindNativeStringCall(CallExpressionSyntax call, out BoundExpression? result)
        {
            result = null;
            if (call.Target is not MemberAccessExpressionSyntax
                { Target: NameExpressionSyntax { IdentifierToken.Text: "String" } } member
                || _scope.TryLookup("String", out _))
            {
                return false;
            }
            Copeland.TS.Mir.MirNativeOperation? operation = member.NameToken.Text switch
            {
                "Split" => Copeland.TS.Mir.MirNativeOperation.StringSplit,
                "IndexOf" when call.Arguments.Count == 3 => Copeland.TS.Mir.MirNativeOperation.StringIndexOfFrom,
                "IndexOf" => Copeland.TS.Mir.MirNativeOperation.StringIndexOf,
                "CodeAt" => Copeland.TS.Mir.MirNativeOperation.StringCodeAt,
                "FromCode" => Copeland.TS.Mir.MirNativeOperation.StringFromCode,
                "Slice" => Copeland.TS.Mir.MirNativeOperation.StringSlice,
                "Join" => Copeland.TS.Mir.MirNativeOperation.StringJoin,
                "AsciiLower" => Copeland.TS.Mir.MirNativeOperation.StringAsciiLower,
                "AsciiUpper" => Copeland.TS.Mir.MirNativeOperation.StringAsciiUpper,
                "Matches" => Copeland.TS.Mir.MirNativeOperation.StringMatches,
                _ => null,
            };
            if (operation is null)
            {
                return false;
            }
            var signature = Copeland.TS.Mir.MirNativeOperations.Signature(operation.Value);
            TypeSymbol Project(Copeland.TS.Mir.MirType type)
            {
                if (type is Copeland.TS.Mir.MirArrayType)
                {
                    return new ArrayTypeSymbol(PrimitiveTypeSymbol.String);
                }
                return type.Name == "int" ? PrimitiveTypeSymbol.Int : PrimitiveTypeSymbol.String;
            }
            if (call.Arguments.Count != signature.Parameters.Count)
            {
                string count = operation == Copeland.TS.Mir.MirNativeOperation.StringIndexOf
                    ? "2 or 3"
                    : signature.Parameters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Report("COPE-STRING-0002", $"String.{member.NameToken.Text} expects {count} arguments.", member.NameToken);
                result = new BoundErrorExpression();
                return true;
            }
            var parameters = signature.Parameters.Select((type, index) => new ParameterSymbol("argument" + index, Project(type))).ToArray();
            var arguments = new List<BoundExpression>();
            bool failed = false;
            for (int index = 0; index < parameters.Length; index++)
            {
                BoundExpression argument = BindExpression(call.Arguments[index], parameters[index].Type);
                arguments.Add(argument);
                if (argument.Type == PrimitiveTypeSymbol.Error)
                {
                    failed = true;
                }
                else if (!IsAssignable(parameters[index].Type, argument.Type))
                {
                    ReportTypeMismatch("COPE-TYPE-0005", parameters[index].Type, argument.Type, InferenceAnchor(call.Arguments[index]));
                    failed = true;
                }
            }
            if (!failed && operation == Copeland.TS.Mir.MirNativeOperation.StringMatches && !ValidatePortablePattern(call.Arguments[1]))
            {
                failed = true;
            }
            var function = new FunctionSymbol("String." + member.NameToken.Text, parameters, Project(signature.Result))
            {
                NativeOperation = operation,
            };
            result = failed ? new BoundErrorExpression() : new BoundCallExpression(function, arguments);
            return true;
        }

        private string AuthoredText(SyntaxNode node)
        {
            IEnumerable<SyntaxToken> Tokens(object current)
            {
                if (current is SyntaxToken token)
                {
                    yield return token;
                }
                else
                {
                    foreach (object child in ((SyntaxNode)current).GetChildren())
                    {
                        foreach (SyntaxToken nested in Tokens(child)) yield return nested;
                    }
                }
            }
            SyntaxToken[] tokens = Tokens(node).ToArray();
            int start = tokens.Min(token => token.Position);
            int end = tokens.Max(token => token.Position + token.Text.Length);
            return _tree.Text[start..end];
        }

        private void ReportReceiverCall(CallExpressionSyntax call, MemberAccessExpressionSyntax member, TypeSymbol receiverType)
        {
            string method = member.NameToken.Text;
            string? nativeMethod = method switch
            {
                "split" or "Split" => "Split",
                "indexOf" or "IndexOf" => "IndexOf",
                "charCodeAt" or "codeAt" or "CodeAt" => "CodeAt",
                "slice" or "Slice" => "Slice",
                "toLowerCase" => "AsciiLower",
                "toUpperCase" => "AsciiUpper",
                "match" => "Matches",
                _ => null,
            };
            if (receiverType == PrimitiveTypeSymbol.String && nativeMethod is not null)
            {
                string arguments = string.Join(", ", call.Arguments.Select(AuthoredText));
                if (nativeMethod == "Slice" && call.Arguments.Count == 1)
                {
                    arguments += $", {AuthoredText(member.Target)}.length";
                }
                string replacement = $"String.{nativeMethod}({AuthoredText(member.Target)}{(arguments.Length == 0 ? "" : ", " + arguments)})";
                ReportRepair("COPE-CALL-0021", $"'{method}' is not a receiver method of '{AuthoredText(member.Target)}' of type 'string'. Use {replacement}.", member.NameToken, replacement);
                return;
            }
            string repair = receiverType is ArrayTypeSymbol && method == "map"
                ? "Use batch values as item { return transform(item); } with a pure transform function and the receiver in place of values."
                : receiverType is ArrayTypeSymbol && method == "push"
                ? "Build a fixed MutableArray<T>(length), assign elements, then freeze(). For CLR-only growth use using System.Collections.Generic; new List<T>(); Add(value); ToArray(). Native growable lists are not yet supported."
                : "Pass the value to a Copeland function.";
            ReportRepair("COPE-CALL-0021", $"'{method}' is not a receiver method on '{receiverType.Name}'. {repair}", member.NameToken, repair);
        }

        private void ReportRepair(string id, string message, SyntaxToken token, string replacement, string repairKind = "canonical-form")
        {
            _diagnostics.Report(id, message, token.Position, token.Text.Length, _sourcePath, suggestedReplacement: replacement, repairKind: repairKind);
        }

        private bool TryReportValueMemberCall(MemberAccessExpressionSyntax member, NameExpressionSyntax receiverName)
        {
            if (!_scope.TryLookup(receiverName.IdentifierToken.Text, out Symbol? symbol))
            {
                return false;
            }

            TypeSymbol? receiverType = symbol switch
            {
                VariableSymbol variable => variable.Type,
                ParameterSymbol parameter => parameter.Type,
                _ => null,
            };
            if (receiverType is null)
            {
                return false;
            }

            if (ReferenceEquals(receiverType, PrimitiveTypeSymbol.Error))
            {
                return true;
            }

            Report(
                "COPE-CALL-0021",
                $"'{member.NameToken.Text}' is not a method of '{receiverName.IdentifierToken.Text}' of type '{receiverType.Name}'. Copeland values have no receiver methods; pass the value to a function or a CLR static API instead.",
                member.NameToken);
            return true;
        }

        private BoundExpression BindEnumConstructorCall(CallExpressionSyntax call, MemberAccessExpressionSyntax member, NameExpressionSyntax enumName)
        {
            if (!_enumTypes.TryGetValue(enumName.IdentifierToken.Text, out var enumType))
            {
                if (TryReportValueMemberCall(member, enumName))
                {
                    return new BoundErrorExpression();
                }

                Report("COPE-BIND-0001", $"Undefined name '{enumName.IdentifierToken.Text}'.", enumName.IdentifierToken);
                return new BoundErrorExpression();
            }
            var @case = enumType.Cases.FirstOrDefault(c => c.Name == member.NameToken.Text);
            if (@case is null)
            {
                Report("COPE-ENUM-0004", $"Enum '{enumType.Name}' has no case '{member.NameToken.Text}'.", member.NameToken);
                return new BoundErrorExpression();
            }
            if (!@case.HasPayload)
            {
                Report("COPE-ENUM-0008", $"Enum case '{enumType.Name}.{@case.Name}' does not take arguments.", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            if (call.Arguments.Count != @case.PayloadFields.Count)
                Report("COPE-ENUM-0005", $"Enum case '{enumType.Name}.{@case.Name}' expects {@case.PayloadFields.Count} argument{(@case.PayloadFields.Count == 1 ? "" : "s")}, got {call.Arguments.Count}.", call.OpenParenToken);
            var args = call.Arguments.Select((a, index) => BindExpression(a, index < @case.PayloadFields.Count ? @case.PayloadFields[index].Type : null)).ToArray();
            for (var i = 0; i < Math.Min(args.Length, @case.PayloadFields.Count); i++)
            {
                if (!IsAssignable(@case.PayloadFields[i].Type, args[i].Type))
                    Report("COPE-ENUM-0006", $"Argument {i + 1} for enum case '{enumType.Name}.{@case.Name}' expected '{@case.PayloadFields[i].Type.Name}', got '{args[i].Type.Name}'.", call.OpenParenToken);
            }
            return new BoundEnumValueExpression(@case, args);
        }

        private static bool IsFileArtifact(TypeSymbol? type) =>
            type == ArtifactTypeSymbol.FileArtifact || type == ArtifactTypeSymbol.TextFileArtifact
            || type == ArtifactTypeSymbol.SourceFileArtifact || type == ArtifactTypeSymbol.ProjectFile
            || type == ArtifactTypeSymbol.TestFile;

        private static bool IsAssignable(TypeSymbol target, TypeSymbol actual)
        {
            if (target == PrimitiveTypeSymbol.Error || actual == PrimitiveTypeSymbol.Error || TypeFacts.AreEquivalent(target, actual))
            {
                return true;
            }
            if (target == ArtifactTypeSymbol.FileArtifact)
            {
                return IsFileArtifact(actual);
            }
            if (target is UnionTypeSymbol union)
            {
                return union.Alternatives.Any(candidate => IsAssignable(candidate, actual));
            }
            if (target is IntersectionTypeSymbol intersection)
            {
                return intersection.Parts.All(candidate => IsAssignable(candidate, actual));
            }
            if (target is StructuralObjectTypeSymbol expected)
            {
                foreach (StructuralFieldSymbol required in expected.Fields.Where(field => !field.IsOptional))
                {
                    if (!TryGetStructuralField(actual, required.Name, out StructuralFieldSymbol? actualField)
                        || !IsAssignable(required.Type, actualField!.Type))
                    {
                        return false;
                    }
                }
                return true;
            }
            if (target is OptionTypeSymbol option)
            {
                return IsAssignable(option.ValueType, actual);
            }
            if (target is SpanTypeSymbol span && actual is ArrayTypeSymbol array)
            {
                return IsAssignable(span.ElementType, array.ElementType);
            }
            return false;
        }

        private static bool TryGetStructuralField(TypeSymbol type, string name, out StructuralFieldSymbol? field)
        {
            switch (type)
            {
                case StructuralObjectTypeSymbol structural:
                    field = structural.Fields.FirstOrDefault(candidate => candidate.Name == name);
                    return field is not null;
                case RecordTypeSymbol record:
                    RecordFieldSymbol? recordField = record.Fields.FirstOrDefault(candidate => candidate.Name == name);
                    if (recordField is not null)
                    {
                        field = new StructuralFieldSymbol(recordField.Name, recordField.Type, recordField.Id.Ordinal, false, false);
                        return true;
                    }
                    break;
                case IntersectionTypeSymbol intersection:
                    foreach (TypeSymbol part in intersection.Parts)
                    {
                        if (TryGetStructuralField(part, name, out field)) return true;
                    }
                    break;
            }
            field = null;
            return false;
        }

        private void ReportStaticArgumentMismatch(ParameterSymbol parameter, BoundTemplateValue value, SyntaxToken anchor)
        {
            if (parameter.Type is StructuralObjectTypeSymbol expected
                && value.Type is StructuralObjectTypeSymbol actual)
            {
                foreach (StructuralFieldSymbol field in expected.Fields.Where(field => !field.IsOptional))
                {
                    StructuralFieldSymbol? actualField = actual.Fields.FirstOrDefault(candidate => candidate.Name == field.Name);
                    if (actualField is null)
                    {
                        Report("COPE-STATIC-0007", $"Static argument '{parameter.Name}.{field.Name}' is required by '{parameter.Type.Name}'.", anchor);
                        return;
                    }
                    if (!IsAssignable(field.Type, actualField.Type))
                    {
                        Report("COPE-STATIC-0007", $"Static argument '{parameter.Name}.{field.Name}' must be '{field.Type.Name}', but received '{actualField.Type.Name}'.", anchor);
                        return;
                    }
                }
                foreach (StructuralFieldSymbol supplied in actual.Fields)
                {
                    if (!expected.Fields.Any(field => field.Name == supplied.Name))
                    {
                        Report("COPE-STATIC-0008", $"Static object literal supplied unknown field '{parameter.Name}.{supplied.Name}'.", anchor);
                        return;
                    }
                }
            }
            Report("COPE-STATIC-0007", $"Static argument '{parameter.Name}' must be '{parameter.Type.Name}', but received '{value.Type.Name}'.", anchor);
        }

        private void ValidateRuntimeValueType(TypeSymbol type, SyntaxToken anchor, string position)
        {
            if (!IsLegalTypeForPosition(type, allowDirectVoid: false))
            {
                Report(
                    "COPE-TYPE-0020",
                    $"Type 'void' is not legal in a {position} position.",
                    anchor);
            }
        }

        private void ValidateFunctionReturnType(TypeSymbol type, SyntaxToken anchor)
        {
            if (!IsLegalTypeForPosition(type, allowDirectVoid: true))
            {
                Report(
                    "COPE-TYPE-0020",
                    "Type 'void' is legal only as a direct function return or Result success type.",
                    anchor);
            }
        }

        private static bool IsLegalTypeForPosition(TypeSymbol root, bool allowDirectVoid)
        {
            var pending = new Stack<(TypeSymbol Type, bool AllowDirectVoid)>();
            pending.Push((root, allowDirectVoid));
            while (pending.Count > 0)
            {
                (TypeSymbol type, bool allowVoid) = pending.Pop();
                if (type == PrimitiveTypeSymbol.Void)
                {
                    if (!allowVoid)
                    {
                        return false;
                    }

                    continue;
                }

                switch (type)
                {
                    case ArrayTypeSymbol array:
                        pending.Push((array.ElementType, false));
                        break;
                    case SpanTypeSymbol span:
                        pending.Push((span.ElementType, false));
                        break;
                    case ColumnTypeSymbol column:
                        pending.Push((column.ElementType, false));
                        break;
                    case IterableTypeSymbol iterable:
                        pending.Push((iterable.ElementType, false));
                        break;
                    case ResultTypeSymbol result:
                        pending.Push((result.ErrorType, false));
                        pending.Push((result.SuccessType, true));
                        break;
                    case CallableTypeSymbol callable:
                        foreach (var parameter in callable.Parameters)
                        {
                            pending.Push((parameter.Type, false));
                        }
                        pending.Push((callable.ReturnType, true));
                        break;
                }
            }

            return true;
        }

        private static bool ContainsCallable(TypeSymbol type) => type switch
        {
            CallableTypeSymbol => true,
            ArrayTypeSymbol array => ContainsCallable(array.ElementType),
            MutableArrayTypeSymbol array => ContainsCallable(array.ElementType),
            SpanTypeSymbol span => ContainsCallable(span.ElementType),
            ResultTypeSymbol result => ContainsCallable(result.SuccessType) || ContainsCallable(result.ErrorType),
            ColumnTypeSymbol column => ContainsCallable(column.ElementType),
            _ => false,
        };

        private static bool IsPrimitiveEqualityType(TypeSymbol type)
            => TypeFacts.IsNumeric(type)
                || type == PrimitiveTypeSymbol.String
                || type == PrimitiveTypeSymbol.Boolean;

        private string? GetAuthoredAliasName(TypeSyntax? syntax)
        {
            return syntax is IdentifierTypeSyntax identifier
                && _aliases.ContainsKey(identifier.Identifier.Text)
                    ? identifier.Identifier.Text
                    : null;
        }

        private void ReportTypeMismatch(
            string fallbackId,
            TypeSymbol expected,
            TypeSymbol actual,
            SyntaxToken anchor,
            string? authoredAliasName = null)
        {
            if (expected is EnumTypeSymbol { UnionProvenance: not null } expectedUnion
                && actual is RecordTypeSymbol actualRecord)
            {
                Report(
                    "COPE-UNION-0009",
                    $"Record '{actualRecord.Name}' is not an alternative of nominal union '{expectedUnion.Name}'.",
                    anchor);
                return;
            }
            if (expected is RecordTypeSymbol expectedRecord
                && actual is EnumTypeSymbol { UnionProvenance: not null } actualUnion)
            {
                Report(
                    "COPE-UNION-0010",
                    $"Nominal union '{actualUnion.Name}' cannot be assigned to alternative record '{expectedRecord.Name}'.",
                    anchor);
                return;
            }
            if (expected is EnumTypeSymbol { UnionProvenance: not null } targetUnion
                && actual is EnumTypeSymbol { UnionProvenance: not null } sourceUnion)
            {
                Report(
                    "COPE-UNION-0011",
                    $"Nominal union '{sourceUnion.Name}' is not assignable to unrelated nominal union '{targetUnion.Name}'.",
                    anchor);
                return;
            }
            if (expected is RecordTypeSymbol && actual is RecordTypeSymbol)
            {
                Report("COPE-REC-0015", $"Nominal record type mismatch: expected '{expected.Name}', got '{actual.Name}'.", anchor);
                return;
            }
            if (expected is TableRowTypeSymbol && actual is TableRowTypeSymbol)
            {
                Report("COPE-TABLE-0018", $"Nominal table row type mismatch: expected '{expected.Name}', got '{actual.Name}'.", anchor);
                return;
            }
            string expectedText = authoredAliasName is null
                ? $"'{expected.Name}'"
                : $"'{authoredAliasName}' (alias of '{expected.Name}')";
            Report(fallbackId, $"Type mismatch: expected {expectedText}, got '{actual.Name}'.", anchor);
        }

        private BoundExpression EnsureBoolean(BoundExpression e, SyntaxToken at)
        {
            if (e.Type != PrimitiveTypeSymbol.Boolean && e.Type != PrimitiveTypeSymbol.Error)
                Report("COPE-TYPE-0001", $"Type mismatch: expected 'boolean', got '{e.Type.Name}'.", at);
            return e;
        }

        private static SyntaxToken AnchorToken(ExpressionSyntax s) => s switch
        {
            CallExpressionSyntax c => c.OpenParenToken,
            GenericCallExpressionSyntax c => c.OpenParenToken,
            AwaitExpressionSyntax a => a.AwaitKeyword,
            BinaryExpressionSyntax b => b.OperatorToken,
            UnaryExpressionSyntax u => u.OperatorToken,
            AssignmentExpressionSyntax a => a.EqualsToken,
            ParenthesizedExpressionSyntax p => p.OpenParenToken,
            PropagateExpressionSyntax p => p.QuestionToken,
            UnwrapExpressionSyntax u => u.BangToken,
            NameExpressionSyntax n => n.IdentifierToken,
            LiteralExpressionSyntax l => l.LiteralToken,
            ArrayLiteralExpressionSyntax a => a.OpenBracketToken,
            MatchExpressionSyntax m => m.MatchKeyword,
            TryExceptExpressionSyntax t => t.TryKeyword,
            ObjectLiteralExpressionSyntax o => o.OpenBraceToken,
            MemberAccessExpressionSyntax m => m.DotToken,
            WithExpressionSyntax w => w.WithKeyword,
            _ => throw new InvalidOperationException("No anchor token for expression kind.")
        };

        private void Report(string id, string msg, SyntaxToken at) => _diagnostics.Report(id, msg, at.Position, at.Text.Length, _sourcePath);

        private void ValidateRemoteFunction(FunctionDeclarationSyntax declaration, FunctionSymbol function)
        {
            if (function.IsAsync || function.IsGenerator)
            {
                Report("COPE-BRIDGE-0001", "Remote operations must use the synchronous CLR realization; the browser boundary supplies asynchrony.", declaration.RemoteKeyword!);
            }

            if (function.IsGeneric)
            {
                Report("COPE-BRIDGE-0002", "Remote operations cannot declare type parameters in bridge M0.", declaration.RemoteKeyword!);
            }

            if (function.Parameters.Count != 1 || function.Parameters[0].Type is not RecordTypeSymbol request)
            {
                Report("COPE-BRIDGE-0003", "Remote operations require exactly one nominal record request parameter.", declaration.RemoteKeyword!);
            }
            else
            {
                ValidateRemoteRecord(request, "request", declaration.RemoteKeyword!);
            }

            if (function.ReturnType is not ResultTypeSymbol result
                || !TypeFacts.AreEquivalent(result.SuccessType, PrimitiveTypeSymbol.String)
                || result.ErrorType is not RecordTypeSymbol error)
            {
                Report("COPE-BRIDGE-0004", "Remote operations must return string ! <nominal error record> in bridge M0.", declaration.RemoteKeyword!);
            }
            else
            {
                ValidateRemoteRecord(error, "error", declaration.RemoteKeyword!);
            }
        }

        private void ValidateRemoteRecord(RecordTypeSymbol record, string role, SyntaxToken anchor)
        {
            foreach (RecordFieldSymbol field in record.Fields)
            {
                bool supported = TypeFacts.AreEquivalent(field.Type, PrimitiveTypeSymbol.Int)
                    || TypeFacts.AreEquivalent(field.Type, PrimitiveTypeSymbol.Boolean)
                    || TypeFacts.AreEquivalent(field.Type, PrimitiveTypeSymbol.String);
                if (!supported)
                {
                    Report(
                        "COPE-BRIDGE-0005",
                        $"Remote {role} record field '{field.Name}' has unsupported type '{field.Type.Name}'. Bridge M0 permits only int, bool, and string fields.",
                        anchor);
                }
            }
        }
    }
}
