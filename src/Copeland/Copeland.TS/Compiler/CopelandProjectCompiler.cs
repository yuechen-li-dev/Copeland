using Copeland.TS.Diagnostics;
using Copeland.TS.Lowering;
using Copeland.TS.MachinaSource;
using Copeland.TS.Mir;
using Copeland.TS.Semantics;
using Copeland.TS.Semantics.Bound;
using Copeland.TS.Syntax;
using Copeland.TS.Templates;
using Copeland.TS.Workspace;

namespace Copeland.TS.Compiler;

/// <summary>
/// Resolves the deliberately small Copeland source-module law. A source module
/// is available only when its normalized logical path was supplied by the host
/// project; this resolver never probes the file system.
/// </summary>
public static class CopelandProjectCompiler
{
    public static CopelandProjectCompilation CompileToMir(
        IReadOnlyList<CopelandProjectSource> sources,
        CopelandCompilationOptions? options = null)
        => CreateSnapshot(sources, options).CompileToMir();

    /// <summary>
    /// Uses the ordinary project snapshot/module resolver, then evaluates the
    /// resulting bound template plans. This deliberately shares imports,
    /// aliases, diagnostics, and unsaved source overlays with normal compilation.
    /// </summary>
    public static TemplateEvaluationResult CompileTemplates(
        IReadOnlyList<CopelandProjectSource> sources,
        string? entryName = null,
        CopelandCompilationOptions? options = null)
        => CreateSnapshot(sources, options).CompileTemplates(entryName);

    public static TemplateEvaluationResult CompileTemplates(
        IReadOnlyList<CopelandProjectSource> sources,
        string? entryName,
        IReadOnlyList<object?> entryArguments,
        CopelandCompilationOptions? options = null)
        => CreateSnapshot(sources, options).CompileTemplates(entryName, entryArguments);

    /// <summary>
    /// Creates the one reusable source-of-truth model for a Copeland project.
    /// Hosts can layer unsaved buffers without recreating module resolution or binding.
    /// </summary>
    public static CopelandProjectSnapshot CreateSnapshot(
        IReadOnlyList<CopelandProjectSource> sources,
        CopelandCompilationOptions? options = null)
        => new(sources, options ?? new CopelandCompilationOptions());

    internal static IReadOnlyList<Diagnostic> CheckSnapshot(CopelandProjectSnapshot snapshot)
    {
        BindSnapshot(snapshot, snapshot.Options.BackendTarget?.Backend != CopelandBackend.JavaScript, out _, out var diagnostics);
        return diagnostics;
    }

    internal static CopelandProjectCompilation CompileSnapshot(CopelandProjectSnapshot snapshot)
    {
        IReadOnlyList<ProjectModule> modules = BindSnapshot(snapshot, allowClrInterop: true, out var ordered, out var diagnostics);
        if (diagnostics.Count > 0)
        {
            return new CopelandProjectCompilation(null, diagnostics, modules: CreateModuleCompilations(modules));
        }

        ConfigureDuplicateFunctionEmissionNames(ordered);
        ConfigureDuplicateRecordEmissionNames(ordered);
        ConfigureDuplicateEnumEmissionNames(ordered);
        foreach (ProjectModule module in ordered)
        {
            MirCompilation mir = MirLowerer.Lower(module.Bound!);
            module.Mir = mir.Program;
            diagnostics.AddRange(mir.Diagnostics.Select(diagnostic => diagnostic with { SourcePath = module.Source.SourcePath }));
            if (diagnostics.Count > 0) return new CopelandProjectCompilation(null, diagnostics, modules: CreateModuleCompilations(modules));
        }

        MirProgram aggregate = CombinePrograms(ordered.Select(module => module.Mir!).ToArray());
        MirProjectGraph graph = BuildMirProjectGraph(aggregate, ordered);
        var compiled = new CopelandCompilation(
            CopelandCompilationStage.Mir,
            [],
            null,
            null,
            new MirCompilation(aggregate, []),
            MirTextWriter.Write(aggregate));
        return new CopelandProjectCompilation(compiled, diagnostics, graph, CreateModuleCompilations(modules));
    }

    private static IReadOnlyList<ProjectModule> BindSnapshot(
        CopelandProjectSnapshot snapshot,
        bool allowClrInterop,
        out IReadOnlyList<ProjectModule> ordered,
        out List<Diagnostic> diagnostics)
    {
        IReadOnlyList<CopelandProjectSource> sources = snapshot.Sources;
        CopelandCompilationOptions options = snapshot.Options;
        diagnostics = [];
        ordered = [];
        foreach (CopelandProjectSource source in sources)
        {
            SourceFileProfile profile = SourceFileProfiles.Read(source.SourceText);
            diagnostics.AddRange(profile.Diagnostics.Select(diagnostic => new Diagnostic(
                diagnostic.Code, diagnostic.Message, diagnostic.Position, diagnostic.Length, source.SourcePath)));
            if (profile.CheckOwner("tscl") is SourceProfileDiagnostic ownerDiagnostic)
            {
                diagnostics.Add(new Diagnostic(ownerDiagnostic.Code, ownerDiagnostic.Message,
                    ownerDiagnostic.Position, ownerDiagnostic.Length, source.SourcePath));
            }
            diagnostics.AddRange(SourceProfileChecks.Validate(profile, source.SourcePath, options.BackendTarget));
        }
        if (diagnostics.Count > 0)
        {
            return [];
        }
        IReadOnlyList<ProjectModule> modules = CreateModules(sources, diagnostics);
        var byPath = modules.ToDictionary(module => module.LogicalPath, StringComparer.OrdinalIgnoreCase);

        foreach (ProjectModule module in modules)
        {
            ResolveImports(module, byPath, diagnostics);
        }

        ValidateModulePrivacy(modules, diagnostics);
        DetectCycles(modules, diagnostics);
        if (diagnostics.Count > 0)
        {
            return modules;
        }

        ordered = OrderModules(modules);
        var npmResolver = new CopelandNpmContractResolver(options.NpmDependencies ?? new CopelandNpmDependencyGraph(options.NpmPackages));
        var hostResolver = new CopelandJavaScriptHostContractResolver(options.JavaScriptHostModules);
        var clrResolver = new CopelandClrMetadataResolver(options.ClrReferences, allowClrInterop);
        var packageContracts = new CopelandPackageContractMap(options.PackageContracts);
        foreach (ProjectModule module in ordered)
        {
            BoundModuleImports imports = CreateImports(module, diagnostics);
            SyntaxTree tree = module.TakeBindingTree();
            diagnostics.AddRange(tree.Diagnostics.Select(diagnostic => diagnostic with { SourcePath = module.Source.SourcePath }));
            if (tree.Diagnostics.Count > 0)
            {
                continue;
            }

            BoundCompilation bound = Binder.Bind(tree, null, npmResolver, hostResolver, clrResolver, packageContracts, options.PackageBackend, options.ProjectTypes, module.Source.SourcePath, module.LogicalPath, imports, options.PresentationAdapter);
            module.Bound = bound;
            diagnostics.AddRange(bound.Diagnostics.Select(diagnostic => diagnostic with { SourcePath = module.Source.SourcePath }));
        }

        if (diagnostics.Count > 0) return modules;

        ClassifyProjectFunctionEffects(ordered, diagnostics);
        if (diagnostics.Count > 0) return modules;
        BoundFunctionDeclaration[] componentFunctions = ordered.SelectMany(module => module.Bound!.Program.Functions).ToArray();
        BoundLayoutBinding[] componentLayouts = ordered.SelectMany(module => module.Bound!.Program.LayoutBindings).ToArray();
        IReadOnlySet<string> immutablePresentationBindings = ordered.SelectMany(module => module.Bound!.Program.ModuleStreams)
            .Select(stream => stream.Storage.Name).ToHashSet(StringComparer.Ordinal);
        foreach (ProjectModule module in ordered)
        {
            diagnostics.AddRange(ComponentEndpointValidation.Validate(module.Bound!.Program, componentFunctions, componentLayouts, immutablePresentationBindings)
                .Select(diagnostic => diagnostic with { SourcePath = module.Source.SourcePath }));
        }
        if (diagnostics.Count > 0) return modules;
        BoundCompilation[] boundCompilations = ordered
            .Select(module => module.Bound!)
            .ToArray();
        foreach (BoundCompilation compilation in boundCompilations)
        {
            compilation.Program.ComponentEndpointsQualified = true;
        }
        var staticSourcePaths = ordered.ToDictionary(
            module => module.Bound!,
            module => (string?)module.Source.SourcePath);
        diagnostics.AddRange(StaticEvaluationPass.Evaluate(
            boundCompilations,
            sourcePaths: staticSourcePaths));
        return modules;
    }

    private static IReadOnlyList<CopelandProjectModuleCompilation> CreateModuleCompilations(IReadOnlyList<ProjectModule> modules)
        => modules.Select(module => new CopelandProjectModuleCompilation(
                module.LogicalPath,
                module.Source,
                module.Bound,
                module.Exports.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                module.Imports.SelectMany(import => import.Bindings.Select(binding => new CopelandProjectImport(
                    import.Specifier,
                    import.Target?.LogicalPath,
                    binding.ExportedName,
                    binding.LocalName,
                    binding.Position,
                    binding.Length))).ToArray()))
            .ToArray();

    private static void ClassifyProjectFunctionEffects(IReadOnlyList<ProjectModule> modules, List<Diagnostic> diagnostics)
    {
        BoundFunctionDeclaration[] functions = modules
            .SelectMany(module => module.Bound!.Program.Functions)
            .ToArray();
        IReadOnlyDictionary<FunctionSymbol, FunctionEffectSummary> summaries = FunctionEffectClassifier.Classify(functions);

        foreach (ProjectModule module in modules)
        {
            BoundProgram program = module.Bound!.Program;
            program.FunctionEffects = program.Functions.ToDictionary(function => function.Symbol, function => summaries[function.Symbol]);
            diagnostics.AddRange(FunctionEffectClassifier.ValidatePortableHostBatchCalls(program, summaries)
                .Select(diagnostic => diagnostic with { SourcePath = module.Source.SourcePath }));
        }
    }

    public static bool ContainsRelativeImports(IReadOnlyList<CopelandProjectSource> sources)
        => sources.Any(source => ReadImports(source).Any(import => import.Specifier.StartsWith("./", StringComparison.Ordinal)
            || import.Specifier.StartsWith("../", StringComparison.Ordinal)));

    private static IReadOnlyList<ProjectModule> CreateModules(IReadOnlyList<CopelandProjectSource> sources, List<Diagnostic> diagnostics)
    {
        var result = new List<ProjectModule>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CopelandProjectSource source in sources)
        {
            string logicalPath;
            try
            {
                logicalPath = NormalizeLogicalPath(source.LogicalPath);
            }
            catch (ArgumentException exception)
            {
                diagnostics.Add(new Diagnostic("COPE-MODULE-0003", exception.Message, 0, 1, source.SourcePath));
                continue;
            }

            if (!paths.Add(logicalPath))
            {
                diagnostics.Add(new Diagnostic(
                    "COPE-MODULE-0003",
                    $"Copeland project source '{logicalPath}' is included more than once after path normalization.",
                    0,
                    1,
                    source.SourcePath));
                continue;
            }

            string visibleSource = EmbeddedSourceBlockScanner.MaskBodies(source.SourceText);
            SyntaxTree visibleSyntax = SyntaxTree.Parse(visibleSource, source.SourcePath);
            SyntaxTree importSyntax = SourceFileKindExtensions.FromSourcePath(source.SourcePath)
                == SourceFileKindExtensions.FromSourcePath(source.LogicalPath)
                ? visibleSyntax
                : SyntaxTree.Parse(visibleSource, source.LogicalPath);
            SyntaxTree? textXmlSyntax = SourceFileKindExtensions.FromSourcePath(source.LogicalPath) == SourceFileKind.TypeScriptXml
                ? importSyntax
                : null;
            SyntaxToken[] tokens = ReadModuleTokens(visibleSource, textXmlSyntax);
            SyntaxTree sourceSyntax = ReferenceEquals(visibleSource, source.SourceText)
                ? visibleSyntax
                : SyntaxTree.Parse(source.SourceText, source.SourcePath);
            IReadOnlyList<ProjectImport> imports = ReadImports(importSyntax);
            IReadOnlySet<string> exports = ReadExports(tokens, out var exportOffsets);
            bool rewritesSource = exportOffsets.Count != 0 || imports.Any(import => IsRelative(import.Specifier));
            result.Add(new ProjectModule(source, logicalPath, imports, exports,
                ReadDeclarations(tokens, sourceSyntax), exportOffsets, tokens, visibleSyntax.Root,
                rewritesSource ? null : sourceSyntax));
        }

        return result.OrderBy(module => module.LogicalPath, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static void ResolveImports(ProjectModule module, IReadOnlyDictionary<string, ProjectModule> byPath, List<Diagnostic> diagnostics)
    {
        var aliases = new HashSet<string>(StringComparer.Ordinal);
        foreach (ProjectImport import in module.Imports)
        {
            if (!IsRelative(import.Specifier))
            {
                continue;
            }

            if (!TryResolve(module.LogicalPath, import.Specifier, byPath, out ProjectModule? target, out string? error))
            {
                diagnostics.Add(new Diagnostic("COPE-MODULE-0002", error!, import.Position, import.Length, module.Source.SourcePath));
                continue;
            }

            ProjectModule resolvedTarget = target!;
            import.Target = resolvedTarget;
            foreach (ProjectImportBinding binding in import.Bindings)
            {
                if (!aliases.Add(binding.LocalName))
                {
                    diagnostics.Add(new Diagnostic(
                        "COPE-MODULE-0005",
                        $"Local module import alias '{binding.LocalName}' is declared more than once in '{module.LogicalPath}'.",
                        binding.Position,
                        binding.Length,
                        module.Source.SourcePath));
                }

                if (!resolvedTarget.Exports.Contains(binding.ExportedName))
                {
                    diagnostics.Add(new Diagnostic(
                        "COPE-MODULE-0004",
                        $"Module '{resolvedTarget.LogicalPath}' does not export '{binding.ExportedName}'. Only named exported declarations may be imported.",
                        binding.Position,
                        binding.Length,
                        module.Source.SourcePath));
                }
            }
        }
    }

    private static bool TryResolve(
        string importingPath,
        string specifier,
        IReadOnlyDictionary<string, ProjectModule> byPath,
        out ProjectModule? target,
        out string? error)
    {
        target = null;
        error = null;
        string extension = Path.GetExtension(specifier);
        bool isSourceExtension = string.Equals(extension, ".ts", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".tsx", StringComparison.OrdinalIgnoreCase);
        bool isLayoutTypeStem = specifier.EndsWith(".layout-type", StringComparison.OrdinalIgnoreCase);
        if (extension.Length > 0 && !isSourceExtension && !isLayoutTypeStem)
        {
            error = $"Local Copeland module '{specifier}' has unsupported extension '{extension}'. Relative imports support only project-owned .ts and .tsx modules.";
            return false;
        }

        string basePath = NormalizeLogicalPath(Path.Combine(Path.GetDirectoryName(importingPath) ?? string.Empty, specifier));
        string[] candidates = !isSourceExtension
            ? [basePath + ".ts", basePath + ".tsx"]
            : [basePath];
        ProjectModule[] matches = candidates
            .Where(byPath.ContainsKey)
            .Select(candidate => byPath[candidate])
            .Distinct()
            .ToArray();
        if (matches.Length == 1)
        {
            target = matches[0];
            return true;
        }

        if (matches.Length > 1)
        {
            error = $"Local Copeland module '{specifier}' is ambiguous. Matching project-owned modules: {string.Join(", ", matches.Select(match => match.LogicalPath))}.";
            return false;
        }

        error = $"Cannot resolve local Copeland module '{specifier}'. Relative imports resolve only project-owned .ts or .tsx files included in @(CopelandCompile); they do not fall back to npm or CLR resolution.";
        return false;
    }

    private static void DetectCycles(IReadOnlyList<ProjectModule> modules, List<Diagnostic> diagnostics)
    {
        var visiting = new HashSet<ProjectModule>();
        var visited = new HashSet<ProjectModule>();
        var path = new List<ProjectModule>();

        foreach (ProjectModule module in modules)
        {
            Visit(module);
        }

        void Visit(ProjectModule module)
        {
            if (visited.Contains(module)) return;
            if (!visiting.Add(module))
            {
                int start = path.IndexOf(module);
                string cycle = string.Join(" → ", path.Skip(start).Append(module).Select(item => item.LogicalPath));
                diagnostics.Add(new Diagnostic("COPE-MODULE-0006", $"Local Copeland module cycles are not supported: {cycle}.", 0, 1, module.Source.SourcePath));
                return;
            }

            path.Add(module);
            foreach (ProjectModule dependency in module.Imports.Where(import => import.Target is not null).Select(import => import.Target!).OrderBy(item => item.LogicalPath, StringComparer.OrdinalIgnoreCase))
            {
                Visit(dependency);
            }
            path.RemoveAt(path.Count - 1);
            visiting.Remove(module);
            visited.Add(module);
        }
    }

    private static void ValidateModulePrivacy(IReadOnlyList<ProjectModule> modules, List<Diagnostic> diagnostics)
    {
        var functions = modules
            .SelectMany(module => module.Declarations
                .Where(declaration => declaration.Kind == "function")
                .Select(declaration => (Name: declaration.Name, Module: module)))
            .GroupBy(item => item.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

        var types = modules
            .SelectMany(owner => owner.Declarations
                .Where(declaration => declaration.Kind is "record" or "enum" or "type" or "interface" or "class" or "table")
                .Select(declaration => (declaration.Name, Owner: owner)))
            .GroupBy(item => item.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

        var functionNames = functions.GetAlternateLookup<ReadOnlySpan<char>>();
        var typeNames = types.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (ProjectModule module in modules)
        {
            var allowedImports = module.Imports
                .Where(import => import.Target is not null)
                .SelectMany(import => import.Bindings.Select(binding => binding.LocalName))
                .ToHashSet(StringComparer.Ordinal);
            var (tokens, syntax) = module.TakePrivacyInput();
            IReadOnlySet<int>? nonCallIdentifiers = null;
            IReadOnlySet<int>? genericParameterIdentifiers = null;
            Dictionary<string, List<SyntaxToken>>? functionHits = null;
            Dictionary<string, List<SyntaxToken>>? typeHits = null;
            for (int index = 0; index < tokens.Length; index++)
            {
                SyntaxToken token = tokens[index];
                if (token.Kind != SyntaxKind.IdentifierToken)
                {
                    continue;
                }

                SyntaxKind before = index > 0 ? tokens[index - 1].Kind : SyntaxKind.EndOfFileToken;
                SyntaxKind after = index + 1 < tokens.Length ? tokens[index + 1].Kind : SyntaxKind.EndOfFileToken;
                if (after == SyntaxKind.OpenParenToken && before is not (SyntaxKind.DotToken or SyntaxKind.FunctionKeyword)
                    && functionNames.TryGetValue(token.TextSpan, out string? functionName, out var declarations)
                    && declarations.Length == 1 && declarations[0].Module != module && !allowedImports.Contains(functionName)
                    && !(nonCallIdentifiers ??= NonCallIdentifierPositions(syntax)).Contains(token.Position))
                {
                    AddPrivacyHit(functionHits ??= new(StringComparer.Ordinal), functionName, token);
                }

                if ((before == SyntaxKind.ColonToken || after == SyntaxKind.DotToken)
                    && typeNames.TryGetValue(token.TextSpan, out string? typeName, out var owners)
                    && owners.Length == 1 && owners[0].Owner != module && !allowedImports.Contains(typeName)
                    && !(genericParameterIdentifiers ??= GenericParameterIdentifierPositions(syntax)).Contains(token.Position))
                {
                    AddPrivacyHit(typeHits ??= new(StringComparer.Ordinal), typeName, token);
                }
            }

            // Report names in the same declaration order as the module graph.
            if (functionHits is not null)
            {
                foreach (var pair in functions)
                {
                    if (!functionHits.TryGetValue(pair.Key, out var hits)) continue;
                    foreach (SyntaxToken token in hits)
                    {
                        diagnostics.Add(new Diagnostic(
                            "COPE-MODULE-0007",
                            $"Function '{pair.Key}' belongs to module '{pair.Value[0].Module.LogicalPath}' and is not imported into '{module.LogicalPath}'. Module-private declarations may not be referenced across Copeland modules.",
                            token.Position, token.TextLength, module.Source.SourcePath));
                    }
                }
            }
            if (typeHits is not null)
            {
                foreach (var pair in types)
                {
                    if (!typeHits.TryGetValue(pair.Key, out var hits)) continue;
                    foreach (SyntaxToken token in hits)
                    {
                        diagnostics.Add(new Diagnostic(
                            "COPE-MODULE-0007",
                            $"Declaration '{pair.Key}' belongs to module '{pair.Value[0].Owner.LogicalPath}' and is not imported into '{module.LogicalPath}'. Module-private declarations may not be referenced across Copeland modules.",
                            token.Position, token.TextLength, module.Source.SourcePath));
                    }
                }
            }
        }
    }

    private static void AddPrivacyHit(Dictionary<string, List<SyntaxToken>> hits, string name, SyntaxToken token)
    {
        if (!hits.TryGetValue(name, out var tokens))
        {
            tokens = [];
            hits.Add(name, tokens);
        }
        tokens.Add(token);
    }

    private static IReadOnlySet<int> GenericParameterIdentifierPositions(SyntaxNode root)
    {
        var positions = new HashSet<int>();
        Visit(root, new HashSet<string>(StringComparer.Ordinal));
        return positions;

        void Visit(SyntaxNode node, IReadOnlySet<string> inherited)
        {
            GenericParameterListSyntax? parameters = node switch
            {
                FunctionDeclarationSyntax function => function.GenericParameters,
                RecordDeclarationSyntax record => record.GenericParameters,
                InterfaceDeclarationSyntax @interface => @interface.GenericParameters,
                TypeAliasDeclarationSyntax alias => alias.GenericParameters,
                _ => null,
            };
            IEnumerable<string> names = parameters?.Types.Select(parameter => parameter.Identifier.Text) ?? [];
            if (node is FunctionDeclarationSyntax functionDeclaration)
            {
                names = names.Concat(functionDeclaration.TypeParameters.Select(parameter => parameter.Identifier.Text));
            }
            var owned = new HashSet<string>(inherited, StringComparer.Ordinal);
            owned.UnionWith(names);
            foreach (object child in node.GetChildren())
            {
                if (child is SyntaxToken token && owned.Contains(token.Text))
                {
                    positions.Add(token.Position);
                }
                else if (child is SyntaxNode syntax)
                {
                    Visit(syntax, owned);
                }
            }
        }
    }

    private static IReadOnlySet<int> NonCallIdentifierPositions(SyntaxNode root)
    {
        var positions = new HashSet<int>();
        var pending = new Stack<SyntaxNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            SyntaxNode node = pending.Pop();
            if (node is EnumCaseSyntax enumCase)
            {
                positions.Add(enumCase.Identifier.Position);
            }
            else if (node is MatchPatternSyntax pattern)
            {
                positions.Add(pattern.CaseIdentifier.Position);
            }
            else if (node is ComponentEventHandlerStatementSyntax handler)
            {
                positions.Add(handler.EventIdentifier.Position);
            }
            else if (node is ComponentEffectSyntax { CompletionEventIdentifier: not null } effect)
            {
                positions.Add(effect.CompletionEventIdentifier.Position);
            }
            foreach (object child in node.GetChildren())
            {
                if (child is SyntaxNode syntax)
                {
                    pending.Push(syntax);
                }
            }
        }
        return positions;
    }

    private static IReadOnlyList<ProjectModule> OrderModules(IReadOnlyList<ProjectModule> modules)
    {
        var ordered = new List<ProjectModule>();
        var visited = new HashSet<ProjectModule>();
        foreach (ProjectModule module in modules)
        {
            Add(module);
        }
        return ordered;

        void Add(ProjectModule module)
        {
            if (!visited.Add(module)) return;
            foreach (ProjectModule dependency in module.Imports.Where(import => import.Target is not null).Select(import => import.Target!).OrderBy(item => item.LogicalPath, StringComparer.OrdinalIgnoreCase))
            {
                Add(dependency);
            }
            ordered.Add(module);
        }
    }

    private static string RewriteModule(ProjectModule module)
    {
        char[]? text = null;
        foreach (ProjectImport import in module.Imports)
        {
            if (IsRelative(import.Specifier))
            {
                text ??= module.Source.SourceText.ToCharArray();
                text.AsSpan(import.Start, import.End - import.Start).Fill(' ');
            }
        }

        foreach (int position in module.ExportOffsets)
        {
            text ??= module.Source.SourceText.ToCharArray();
            text.AsSpan(position, "export".Length).Fill(' ');
        }
        return text is null ? module.Source.SourceText : new string(text);
    }

    private static BoundModuleImports CreateImports(ProjectModule module, List<Diagnostic> diagnostics)
    {
        var declarations = new Dictionary<string, Symbol>(StringComparer.Ordinal);
        var aliases = new Dictionary<string, TypeAliasSymbol>(StringComparer.Ordinal);
        var interfaces = new Dictionary<string, InterfaceSymbol>(StringComparer.Ordinal);
        var genericBodies = new Dictionary<FunctionSymbol, BoundFunctionDeclaration>();
        var tables = new Dictionary<TableTypeId, BoundTableDefinition>();
        foreach (ProjectImport import in module.Imports.Where(import => import.Target is not null))
        {
            if (import.Target!.Bound?.ModuleScope is not BoundModuleScope scope)
            {
                diagnostics.Add(new Diagnostic(
                    "COPE-MODULE-0009",
                    $"Module '{import.Target.LogicalPath}' could not be bound because it contains earlier diagnostics.",
                    import.Start,
                    import.End - import.Start,
                    module.Source.SourcePath));
                continue;
            }
            foreach (BoundTableDefinition table in scope.Tables)
            {
                tables.TryAdd(table.TableType.Id, table);
            }
            foreach (ProjectImportBinding binding in import.Bindings)
            {
                if (import.Target.Declarations.Any(declaration => declaration.Name == binding.ExportedName && declaration.Kind == "flow"))
                {
                    diagnostics.Add(new Diagnostic(
                        "COPE-MODULE-0008",
                        $"Flow '{binding.ExportedName}' is exported by '{import.Target.LogicalPath}', but local flow imports are deferred: Flow M1 exposes only provisional backend-facing session APIs and has no source-level flow value model.",
                        binding.Position,
                        binding.Length,
                        module.Source.SourcePath));
                    continue;
                }
                if (scope.Declarations.TryGetValue(binding.ExportedName, out Symbol? symbol))
                {
                    declarations[binding.LocalName] = symbol;
                    if (symbol is FunctionSymbol function && scope.GenericBodies.TryGetValue(function, out BoundFunctionDeclaration? body)) genericBodies[function] = body;
                    continue;
                }
                if (scope.Aliases.TryGetValue(binding.ExportedName, out TypeAliasSymbol? alias))
                {
                    aliases[binding.LocalName] = alias;
                    continue;
                }
                if (scope.Interfaces.TryGetValue(binding.ExportedName, out InterfaceSymbol? @interface))
                {
                    interfaces[binding.LocalName] = @interface;
                    continue;
                }
                diagnostics.Add(new Diagnostic("COPE-MODULE-0004", $"Module '{import.Target.LogicalPath}' does not expose semantic declaration '{binding.ExportedName}'.", binding.Position, binding.Length, module.Source.SourcePath));
            }
        }
        return new BoundModuleImports(declarations, aliases, interfaces, genericBodies, tables.Values.ToArray());
    }

    private static IReadOnlyList<MirRecordDefinition> CombineRecords(IReadOnlyList<MirProgram> programs)
    {
        // Length is one compiler-owned carrier, shared by all modules. Authored
        // duplicate identities remain visible to MIR validation.
        string lengthIdentity = LengthTypeSymbol.Instance.Id.ToString();
        string jsonErrorIdentity = JsonTypeSymbols.DecodeErrorId.ToString();
        return programs.SelectMany(program => program.Records)
            .GroupBy(record => record.Id.Value)
            .SelectMany(group => group.Key == lengthIdentity || group.Key == jsonErrorIdentity ? group.Take(1) : group)
            .ToArray();
    }

    private static MirProgram CombinePrograms(IReadOnlyList<MirProgram> programs)
        => new(
            CombineEnums(programs),
            CombineRecords(programs),
            programs.SelectMany(program => program.Tables).ToArray(),
            programs.SelectMany(program => program.TsonEncodingPlans).ToArray(),
            programs.SelectMany(program => program.NpmImports)
                .GroupBy(import => import.LocalBinding, StringComparer.Ordinal)
                .Select(group => group.First())
                .ToArray(),
            programs.SelectMany(program => program.Functions).ToArray(),
            programs.SelectMany(program => program.CSharpUsings).Distinct(StringComparer.Ordinal).ToArray(),
            null,
            programs.SelectMany(program => program.Flows).ToArray(),
            programs.SelectMany(program => program.JavaScriptHostImports).ToArray(),
            programs.SelectMany(program => program.PackageImports).ToArray())
        {
            ModuleValues = programs.SelectMany(program => program.ModuleValues).ToArray(),
            PresentationAdapter = programs.Select(program => program.PresentationAdapter).FirstOrDefault(adapter => adapter is not null),
        };

    private static IReadOnlyList<MirEnum> CombineEnums(IReadOnlyList<MirProgram> programs)
    {
        var result = new List<MirEnum>();
        foreach (IGrouping<string, MirEnum> group in programs
            .SelectMany(program => program.Enums)
            .GroupBy(@enum => @enum.Name, StringComparer.Ordinal))
        {
            if ((group.Key.StartsWith("__CopeOption_", StringComparison.Ordinal)
                    || group.Key is "TableBoundsError" or "TableKeyError" or "TableEditError" or "TableRelationError"
                        or MirJson.EncodeErrorEnum or MirJson.DecodeErrorKindEnum)
                && group.Skip(1).All(candidate => OptionEnumShapeEquals(group.First(), candidate)))
            {
                result.Add(group.First());
                continue;
            }
            result.AddRange(group);
        }
        return result;
    }

    private static bool OptionEnumShapeEquals(MirEnum left, MirEnum right)
        => left.Cases.Count == right.Cases.Count
            && left.Cases.Zip(right.Cases).All(pair =>
                pair.First.Name == pair.Second.Name
                && pair.First.PayloadFields.Count == pair.Second.PayloadFields.Count
                && pair.First.PayloadFields.Zip(pair.Second.PayloadFields).All(fields =>
                    fields.First.Name == fields.Second.Name
                    && fields.First.Type == fields.Second.Type));

    private static void ConfigureDuplicateFunctionEmissionNames(IReadOnlyList<ProjectModule> modules)
    {
        var duplicates = modules
            .SelectMany(module => module.Bound!.ModuleScope!.Declarations.Values.OfType<FunctionSymbol>())
            .GroupBy(function => function.Name, StringComparer.Ordinal)
            .Where(group => group.Select(function => function.StableIdentity).Distinct(StringComparer.Ordinal).Skip(1).Any())
            .SelectMany(group => group)
            .ToHashSet();
        foreach (ProjectModule module in modules)
        {
            foreach (FunctionSymbol function in module.Bound!.ModuleScope!.Declarations.Values.OfType<FunctionSymbol>())
            {
                if (!duplicates.Contains(function)) continue;
                function.EmissionName = "__cope_" + Sanitize(module.LogicalPath) + "_" + function.Name;
            }

            foreach (BoundFunctionDeclaration lifted in module.Bound.Program.Functions.Where(function => function.Symbol.Name.StartsWith("__cope_arrow_", StringComparison.Ordinal)))
            {
                lifted.Symbol.EmissionName = "__cope_" + Sanitize(module.LogicalPath) + "_" + lifted.Symbol.Name;
            }
        }
    }

    private static string Sanitize(string logicalPath)
        => string.Concat(logicalPath.Select(character => char.IsLetterOrDigit(character) ? character : '_'));

    private static void ConfigureDuplicateEnumEmissionNames(IReadOnlyList<ProjectModule> modules)
    {
        var duplicates = modules
            .SelectMany(module => module.Bound!.ModuleScope!.Declarations.Values
                .OfType<VariableSymbol>()
                .Select(variable => variable.Type)
                .OfType<EnumTypeSymbol>())
            .GroupBy(@enum => @enum.Name, StringComparer.Ordinal)
            .Where(group => group.Select(@enum => @enum.StableIdentity).Distinct(StringComparer.Ordinal).Skip(1).Any())
            .SelectMany(group => group)
            .ToHashSet();
        foreach (ProjectModule module in modules)
        {
            foreach (EnumTypeSymbol @enum in module.Bound!.ModuleScope!.Declarations.Values
                .OfType<VariableSymbol>()
                .Select(variable => variable.Type)
                .OfType<EnumTypeSymbol>())
            {
                if (!duplicates.Contains(@enum)) continue;
                @enum.EmissionName = "__cope_" + Sanitize(module.LogicalPath) + "_" + @enum.Name;
            }
        }
    }

    private static void ConfigureDuplicateRecordEmissionNames(IReadOnlyList<ProjectModule> modules)
    {
        var duplicates = modules
            .SelectMany(module => module.Bound!.ModuleScope!.Declarations.Values
                .OfType<VariableSymbol>()
                .Select(variable => variable.Type)
                .OfType<RecordTypeSymbol>())
            .GroupBy(record => record.Name, StringComparer.Ordinal)
            .Where(group => group.Select(record => record.StableIdentity).Distinct(StringComparer.Ordinal).Skip(1).Any())
            .SelectMany(group => group)
            .ToHashSet();
        foreach (ProjectModule module in modules)
        {
            foreach (RecordTypeSymbol record in module.Bound!.ModuleScope!.Declarations.Values
                .OfType<VariableSymbol>()
                .Select(variable => variable.Type)
                .OfType<RecordTypeSymbol>())
            {
                if (!duplicates.Contains(record)) continue;
                record.EmissionName = "__cope_" + Sanitize(module.LogicalPath) + "_" + record.Name;
            }
        }
    }

    private static MirProjectGraph BuildMirProjectGraph(MirProgram aggregateProgram, IReadOnlyList<ProjectModule> modules)
    {
        MirProjectModule[] mirModules = modules.Select(module =>
        {
            MirModuleImport[] imports = module.Imports
                .SelectMany(import => import.Bindings.Select(binding => new MirModuleImport(
                    import.Specifier,
                    import.Target is null ? null : new MirModuleId(import.Target.LogicalPath),
                    binding.ExportedName,
                    binding.LocalName)))
                .ToArray();
            MirModuleExport[] exports = module.Exports
                .OrderBy(name => name, StringComparer.Ordinal)
                .Select(name => new MirModuleExport(
                    name,
                    module.Declarations.FirstOrDefault(declaration => declaration.Name == name)?.Kind ?? "declaration",
                    GetRuntimeIdentity(module, name)))
                .ToArray();
            string[] privateDeclarations = module.Declarations
                .Where(declaration => !module.Exports.Contains(declaration.Name))
                .Select(declaration => declaration.Name)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            MirFunction[] moduleFunctions = module.Mir!.Functions.ToArray();
            return new MirProjectModule(
                new MirModuleId(module.LogicalPath),
                imports,
                exports,
                privateDeclarations,
                moduleFunctions,
                module.Mir!.NpmImports,
                module.Mir.JavaScriptHostImports);
        }).ToArray();
        return new MirProjectGraph(aggregateProgram, mirModules);
    }

    private static string? GetRuntimeIdentity(ProjectModule module, string name)
    {
        if (!module.Bound!.ModuleScope!.Declarations.TryGetValue(name, out Symbol? symbol)) return null;
        return symbol switch
        {
            FunctionSymbol function => function.EmissionName,
            ContributionStreamSymbol stream => stream.Accessor.EmissionName,
            VariableSymbol { Type: RecordTypeSymbol record } when record.TypeParameters.Count == 0 => record.Id.ToString(),
            VariableSymbol { Type: EnumTypeSymbol @enum } => @enum.EmissionName,
            _ => null,
        };
    }

    internal static IReadOnlyList<SourceImport> ReadSourceImports(CopelandProjectSource source)
        => ReadImports(source).Select(import => new SourceImport(import.Specifier, import.Bindings, import.Position, import.Length)).ToArray();

    internal sealed record SourceImport(string Specifier, IReadOnlyList<ProjectImportBinding> Bindings, int Position, int Length);

    private static IReadOnlyList<ProjectImport> ReadImports(CopelandProjectSource source)
        => ReadImports(SyntaxTree.Parse(EmbeddedSourceBlockScanner.MaskBodies(source.SourceText), source.LogicalPath));

    private static IReadOnlyList<ProjectImport> ReadImports(SyntaxTree tree)
    {
        return tree.Root.Members.OfType<ImportDeclarationSyntax>().Select(import =>
        {
            SyntaxToken[] tokens = import.Tokens.ToArray();
            SyntaxToken? specifier = tokens.LastOrDefault(token => token.Kind == SyntaxKind.StringToken);
            var bindings = new List<ProjectImportBinding>();
            int open = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.OpenBraceToken);
            int close = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.CloseBraceToken);
            if (open >= 0 && close > open)
            {
                for (int index = open + 1; index < close; index++)
                {
                    if (tokens[index].Kind != SyntaxKind.IdentifierToken) continue;
                    SyntaxToken exported = tokens[index];
                    SyntaxToken local = exported;
                    if (index + 2 < close && tokens[index + 1].Text == "as" && tokens[index + 2].Kind == SyntaxKind.IdentifierToken)
                    {
                        local = tokens[index + 2];
                        index += 2;
                    }
                    bindings.Add(new ProjectImportBinding(exported.Text, local.Text, local.Position, local.Text.Length));
                }
            }

            int start = tokens.FirstOrDefault()?.Position ?? 0;
            SyntaxToken last = tokens.LastOrDefault() ?? tokens.First();
            return new ProjectImport(specifier?.Value as string ?? string.Empty, bindings, specifier?.Position ?? start, specifier?.Text.Length ?? 1, start, last.Position + last.Text.Length);
        }).ToArray();
    }

    /// <summary>Reads the authored export names without resolving imports or binding the module.</summary>
    public static IReadOnlySet<string> ReadExports(CopelandProjectSource source)
    {
        string visibleSource = EmbeddedSourceBlockScanner.MaskBodies(source.SourceText);
        SyntaxTree? syntax = SourceFileKindExtensions.FromSourcePath(source.LogicalPath) == SourceFileKind.TypeScriptXml
            ? SyntaxTree.Parse(visibleSource, source.LogicalPath)
            : null;
        return ReadExports(ReadModuleTokens(visibleSource, syntax), out _);
    }

    private static SyntaxToken[] ReadModuleTokens(string text, SyntaxTree? syntax)
    {
        // Module keywords inside TS-XML prose and code samples are literal text.
        char[]? masked = null;
        if (syntax is not null)
        {
            foreach (SyntaxToken token in syntax.Tokens)
            {
                if (token.Kind != SyntaxKind.TsXmlTextToken)
                {
                    continue;
                }

                masked ??= text.ToCharArray();
                int end = token.Position + token.Text.Length;
                for (int position = token.Position; position < end; position++)
                {
                    if (masked[position] is not ('\n' or '\r'))
                    {
                        masked[position] = ' ';
                    }
                }
            }
        }

        return SyntaxTree.ParseTokens(masked is null ? text : new string(masked)).Tokens.ToArray();
    }

    private static IReadOnlySet<string> ReadExports(SyntaxToken[] tokens, out IReadOnlyList<int> exportOffsets)
    {
        var exports = new HashSet<string>(StringComparer.Ordinal);
        var offsets = new List<int>();
        exportOffsets = offsets;
        for (int index = 0; index + 1 < tokens.Length; index++)
        {
            if (tokens[index].Kind != SyntaxKind.IdentifierToken || !tokens[index].TextEquals("export")) continue;
            offsets.Add(tokens[index].Position);
            int nameIndex = tokens[index + 1].TextSpan switch
            {
                "remote" when index + 4 < tokens.Length && tokens[index + 2].Kind == SyntaxKind.FunctionKeyword => index + 3,
                "remote" when index + 5 < tokens.Length && tokens[index + 2].Kind == SyntaxKind.AsyncKeyword && tokens[index + 3].Kind == SyntaxKind.FunctionKeyword => index + 4,
                "async" when index + 3 < tokens.Length && tokens[index + 2].Kind == SyntaxKind.FunctionKeyword => index + 3,
                _ when tokens[index + 1].Kind == SyntaxKind.FunctionKeyword && tokens[index + 2].Kind == SyntaxKind.StarToken => index + 3,
                _ when tokens[index + 1].Kind == SyntaxKind.FunctionKeyword => index + 2,
                "type" or "interface" or "flow" or "class" => index + 2,
                _ when tokens[index + 1].Kind == SyntaxKind.TemplateKeyword => TemplateNameIndex(tokens, index + 2),
                _ when tokens[index + 1].Kind == SyntaxKind.LayoutKeyword => LayoutNameIndex(tokens, index + 2),
                "layers" when index + 2 < tokens.Length => index + 2,
                _ when tokens[index + 1].Kind == SyntaxKind.RecordKeyword && tokens[index + 2].Kind == SyntaxKind.TableKeyword => index + 3,
                _ when tokens[index + 1].Kind is SyntaxKind.EnumKeyword or SyntaxKind.RecordKeyword => index + 2,
                "const" when index + 3 < tokens.Length && tokens[index + 2].Kind == SyntaxKind.RecordKeyword => index + 3,
                "const" or "stream" when index + 2 < tokens.Length => index + 2,
                _ => -1,
            };
            if (nameIndex >= 0 && nameIndex < tokens.Length && tokens[nameIndex].Kind == SyntaxKind.IdentifierToken)
            {
                exports.Add(tokens[nameIndex].Text);
            }
        }
        return exports;
    }

    private static IReadOnlyList<ProjectDeclaration> ReadDeclarations(SyntaxToken[] tokens, SyntaxTree tree)
    {
        var declarations = new List<ProjectDeclaration>();
        for (int index = 0; index + 1 < tokens.Length; index++)
        {
            string? kind = tokens[index].Kind switch
            {
                SyntaxKind.FunctionKeyword => "function",
                SyntaxKind.TemplateKeyword => "template",
                SyntaxKind.EnumKeyword => "enum",
                SyntaxKind.RecordKeyword when tokens[index + 1].Kind == SyntaxKind.TableKeyword => "table",
                SyntaxKind.RecordKeyword => "record",
                SyntaxKind.LayoutKeyword => "layout",
                _ when tokens[index].Kind == SyntaxKind.IdentifierToken && tokens[index].TextEquals("layers") => "layers",
                _ when tokens[index].Kind == SyntaxKind.IdentifierToken && tokens[index].TextEquals("type") => "type",
                _ when tokens[index].Kind == SyntaxKind.IdentifierToken && tokens[index].TextEquals("interface") => "interface",
                _ when tokens[index].Kind == SyntaxKind.IdentifierToken && tokens[index].TextEquals("flow") => "flow",
                _ when tokens[index].Kind == SyntaxKind.IdentifierToken && tokens[index].TextEquals("class") => "class",
                _ => null,
            };
            int nameIndex = kind == "table"
                ? index + 2
                : kind == "layout"
                ? LayoutNameIndex(tokens, index + 1)
                : kind == "template"
                ? TemplateNameIndex(tokens, index + 1)
                : kind == "function" && tokens[index + 1].Kind == SyntaxKind.StarToken
                ? index + 2
                : index + 1;
            if (kind is null || nameIndex >= tokens.Length || tokens[nameIndex].Kind != SyntaxKind.IdentifierToken)
            {
                continue;
            }

            if (kind == "template" && nameIndex > 0
                && tokens[nameIndex - 1].Text is "function" or "record" or "type" or "interface")
            {
                // The declaration keyword is visited separately. The prefix only supplies parameters.
                continue;
            }

            if (kind == "layout" && index > 0 && tokens[index - 1].Kind == SyntaxKind.GreaterToken)
            {
                continue;
            }
            declarations.Add(new ProjectDeclaration(tokens[nameIndex].Text, kind));
        }
        foreach (ContributionStreamDeclarationSyntax stream in tree.Root.Members.OfType<ContributionStreamDeclarationSyntax>())
        {
            declarations.Add(new ProjectDeclaration(stream.Identifier.Text, "stream"));
        }
        return declarations;
    }

    private static int TemplateNameIndex(IReadOnlyList<SyntaxToken> tokens, int start)
    {
        if (start >= tokens.Count || tokens[start].Kind != SyntaxKind.LessToken)
        {
            return start;
        }

        int depth = 0;
        for (int index = start; index < tokens.Count; index++)
        {
            if (tokens[index].Kind == SyntaxKind.LessToken)
            {
                depth++;
            }
            else if (tokens[index].Kind == SyntaxKind.GreaterToken && --depth == 0)
            {
                int declaration = index + 1;
                if (declaration < tokens.Count && tokens[declaration].Kind == SyntaxKind.LayoutKeyword)
                {
                    return LayoutNameIndex(tokens, declaration + 1);
                }
                if (declaration < tokens.Count && tokens[declaration].Text is "function" or "record" or "type" or "interface")
                    return declaration + 1;
                return index + 1;
            }
        }
        return -1;
    }

    private static int LayoutNameIndex(IReadOnlyList<SyntaxToken> tokens, int candidate)
    {
        if (candidate + 2 < tokens.Count
            && tokens[candidate].Kind is SyntaxKind.IdentifierToken or SyntaxKind.TableKeyword
            && tokens[candidate + 1].Kind == SyntaxKind.IdentifierToken
            && tokens[candidate + 2].Kind is SyntaxKind.LessToken or SyntaxKind.OpenBraceToken or SyntaxKind.EqualsToken)
        {
            return candidate + 1;
        }
        return candidate;
    }

    private static bool IsRelative(string specifier) => specifier.StartsWith("./", StringComparison.Ordinal) || specifier.StartsWith("../", StringComparison.Ordinal);

    private static string NormalizeLogicalPath(string path)
    {
        string normalized = path.Replace('\\', '/');
        var parts = new List<string>();
        foreach (string part in normalized.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part == "..")
            {
                if (parts.Count == 0) throw new ArgumentException("Copeland module logical paths may not escape the project root.");
                parts.RemoveAt(parts.Count - 1);
                continue;
            }
            parts.Add(part);
        }
        if (parts.Count == 0) throw new ArgumentException("Copeland module logical paths must identify a .ts or .tsx project source.");
        return string.Join('/', parts);
    }

    private sealed class ProjectModule(
        CopelandProjectSource source,
        string logicalPath,
        IReadOnlyList<ProjectImport> imports,
        IReadOnlySet<string> exports,
        IReadOnlyList<ProjectDeclaration> declarations,
        IReadOnlyList<int> exportOffsets,
        SyntaxToken[] metadataTokens,
        CompilationUnitSyntax visibleSyntax,
        SyntaxTree? sourceSyntax)
    {
        private (SyntaxToken[], CompilationUnitSyntax)? _privacyInput = (metadataTokens, visibleSyntax);
        private SyntaxTree? _sourceSyntax = sourceSyntax;

        public CopelandProjectSource Source { get; } = source;
        public string LogicalPath { get; } = logicalPath;
        public IReadOnlyList<ProjectImport> Imports { get; } = imports;
        public IReadOnlySet<string> Exports { get; } = exports;
        public IReadOnlyList<ProjectDeclaration> Declarations { get; } = declarations;
        public IReadOnlyList<int> ExportOffsets { get; } = exportOffsets;
        public BoundCompilation? Bound { get; set; }
        public MirProgram? Mir { get; set; }

        public (SyntaxToken[] Tokens, CompilationUnitSyntax Syntax) TakePrivacyInput()
        {
            var input = _privacyInput!.Value;
            _privacyInput = null;
            return input;
        }

        public SyntaxTree TakeBindingTree()
        {
            SyntaxTree? existing = _sourceSyntax;
            _sourceSyntax = null;
            return existing ?? SyntaxTree.Parse(RewriteModule(this), Source.SourcePath);
        }
    }

    private sealed class ProjectImport(string specifier, IReadOnlyList<ProjectImportBinding> bindings, int position, int length, int start, int end)
    {
        public string Specifier { get; } = specifier;
        public IReadOnlyList<ProjectImportBinding> Bindings { get; } = bindings;
        public int Position { get; } = position;
        public int Length { get; } = length;
        public int Start { get; } = start;
        public int End { get; } = end;
        public ProjectModule? Target { get; set; }
    }

    internal sealed record ProjectImportBinding(string ExportedName, string LocalName, int Position, int Length);
    private sealed record ProjectDeclaration(string Name, string Kind);
}

public sealed record CopelandProjectSource(string LogicalPath, string SourcePath, string SourceText);

/// <summary>
/// Immutable project inputs shared by normal compilation and long-lived hosts.
/// The snapshot owns no file handles; callers own disk discovery and may replace
/// a source text with an in-memory editor overlay.
/// </summary>
public sealed class CopelandProjectSnapshot
{
    private readonly IReadOnlyList<CopelandProjectSource> _sources;

    internal CopelandProjectSnapshot(IReadOnlyList<CopelandProjectSource> sources, CopelandCompilationOptions options)
    {
        _sources = sources
            .OrderBy(source => source.LogicalPath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Options = options;
    }

    public IReadOnlyList<CopelandProjectSource> Sources => _sources;
    public CopelandCompilationOptions Options { get; }

    public CopelandProjectSnapshot WithSourceText(string sourcePath, string sourceText)
    {
        bool replaced = false;
        CopelandProjectSource[] sources = _sources.Select(source =>
        {
            if (!string.Equals(Path.GetFullPath(source.SourcePath), Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase))
            {
                return source;
            }

            replaced = true;
            return source with { SourceText = sourceText };
        }).ToArray();
        if (!replaced)
        {
            throw new ArgumentException("The source overlay must target a source already present in this project snapshot.", nameof(sourcePath));
        }

        return new CopelandProjectSnapshot(sources, Options);
    }

    public CopelandProjectCompilation CompileToMir() => CopelandProjectCompiler.CompileSnapshot(this);

    /// <summary>
    /// Checks the module graph, bindings, effects, and static evaluation without lowering to MIR.
    /// </summary>
    public IReadOnlyList<Diagnostic> Check() => CopelandProjectCompiler.CheckSnapshot(this);

    public TemplateEvaluationResult CompileTemplates(string? entryName = null)
        => CompileTemplates(entryName, []);

    public TemplateEvaluationResult CompileTemplates(string? entryName, IReadOnlyList<object?> entryArguments)
    {
        CopelandProjectCompilation compilation = CompileToMir();
        if (compilation.Diagnostics.Count > 0)
        {
            return new TemplateEvaluationResult(entryName ?? string.Empty, null, compilation.Diagnostics, []);
        }
        BoundCompilation[] modules = compilation.Modules
            .Select(module => module.BoundCompilation)
            .OfType<BoundCompilation>()
            .ToArray();
        return TemplateCompiler.Evaluate(modules, entryName, entryArguments);
    }
}

public sealed record CopelandProjectImport(
    string Specifier,
    string? TargetLogicalPath,
    string ExportedName,
    string LocalName,
    int Position,
    int Length);

/// <summary>Per-module compiler facts retained by the project compilation for language hosts.</summary>
public sealed class CopelandProjectModuleCompilation(
    string logicalPath,
    CopelandProjectSource source,
    BoundCompilation? boundCompilation,
    IReadOnlyList<string> exports,
    IReadOnlyList<CopelandProjectImport> imports)
{
    public string LogicalPath { get; } = logicalPath;
    public CopelandProjectSource Source { get; } = source;
    public BoundCompilation? BoundCompilation { get; } = boundCompilation;
    public IReadOnlyList<string> Exports { get; } = exports;
    public IReadOnlyList<CopelandProjectImport> Imports { get; } = imports;
}

public sealed class CopelandProjectCompilation(
    CopelandCompilation? compilation,
    IReadOnlyList<Diagnostic> diagnostics,
    MirProjectGraph? mirProjectGraph = null,
    IReadOnlyList<CopelandProjectModuleCompilation>? modules = null)
{
    public CopelandCompilation? Compilation { get; } = compilation;
    public IReadOnlyList<Diagnostic> Diagnostics { get; } = diagnostics;
    public MirProjectGraph? MirProjectGraph { get; } = mirProjectGraph;
    public IReadOnlyList<CopelandProjectModuleCompilation> Modules { get; } = modules ?? [];
    /// <summary>Canonical documents retained by the normal bound compiler phase.</summary>
    public IReadOnlyList<BoundTextDocument> TextDocuments { get; } = (modules ?? [])
        .SelectMany(module => module.BoundCompilation is null
            ? []
            : module.BoundCompilation.TextDocuments)
        .ToArray();
    public bool Success => Compilation is not null && Diagnostics.Count == 0 && Compilation.Success;
}
