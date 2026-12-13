using Copeland.TS.Mir;
using Copeland.TS.MachinaSource;
using Copeland.TS.Semantics;
using Copeland.TS.Semantics.Bound;
using Copeland.Markdown;
using Copeland.TS.Syntax;

namespace Copeland.TS.Lowering;

public static class MirLowerer
{
    public static MirCompilation Lower(SyntaxTree tree)
    {
        var bound = Binder.Bind(tree);
        return Lower(bound);
    }

    public static MirCompilation Lower(BoundCompilation bound)
    {
        if (bound.Diagnostics.Any(d => d.Id.StartsWith("COPE-", StringComparison.Ordinal)))
            return new MirCompilation(null, bound.Diagnostics);

        if (!bound.Program.ComponentEndpointsQualified)
        {
            IReadOnlyList<Copeland.TS.Diagnostics.Diagnostic> endpointDiagnostics =
                ComponentEndpointValidation.Validate(bound.Program, bound.Program.Functions);
            if (endpointDiagnostics.Count > 0)
            {
                return new MirCompilation(null, bound.Diagnostics.Concat(endpointDiagnostics).ToArray());
            }
            bound.Program.ComponentEndpointsQualified = true;
        }

        IReadOnlyList<Copeland.TS.Diagnostics.Diagnostic> staticDiagnostics = StaticEvaluationPass.Evaluate([bound]);
        if (staticDiagnostics.Count > 0)
        {
            return new MirCompilation(null, bound.Diagnostics.Concat(staticDiagnostics).ToArray());
        }

        MirProgram program = LowerProgram(bound.Program);
        IReadOnlyList<MirValidationDiagnostic> moduleDiagnostics = MirModuleValueValidator.Validate(program);
        if (moduleDiagnostics.Count > 0)
        {
            return new MirCompilation(null, bound.Diagnostics.Concat(moduleDiagnostics.Select(diagnostic =>
            {
                ContributionStreamSymbol? owner = bound.Program.ModuleStreams.FirstOrDefault(stream =>
                    diagnostic.Message.Contains(stream.Storage.Name, StringComparison.Ordinal));
                string message = diagnostic.Message;
                foreach (ContributionStreamSymbol stream in bound.Program.ModuleStreams)
                {
                    string name = stream.ClassOwner is null ? stream.Name : stream.ClassOwner.Name + "." + stream.Name;
                    message = message.Replace(stream.Storage.Name, name, StringComparison.Ordinal)
                        .Replace(stream.Initializer.EmissionName, name + " initializer", StringComparison.Ordinal)
                        .Replace(stream.Accessor.EmissionName, name + " reader", StringComparison.Ordinal);
                }
                return new Copeland.TS.Diagnostics.Diagnostic("COPE-STREAM-CONTENT-0007", message,
                    owner?.Anchor?.Position ?? 0, Math.Max(1, owner?.Anchor?.Text.Length ?? 1));
            })).ToArray());
        }
        return new MirCompilation(program, bound.Diagnostics);
    }

    public static MirProgram LowerProgram(BoundProgram program)
    {
        var enums = program.Enums.Select(LowerEnum).ToArray();
        IReadOnlySet<RecordTypeId> flowBoardIds = program.Flows.Where(flow => flow.Execution is null).Select(flow => flow.BoardType.Id).ToHashSet();
        var records = program.Records.Select(declaration =>
        {
            MirRecordDefinition record = LowerRecord(declaration);
            return flowBoardIds.Contains(declaration.RecordType.Id)
                ? new MirRecordDefinition(record.Id, record.Name, record.Fields, isClass: true)
                : record;
        }).ToArray();
        var tables = program.Tables.Select(LowerTable).ToArray();
        var tsonEncodingPlans = program.TsonEncodingPlans.Select(LowerTsonEncodingPlan).ToArray();
        var functions = program.Functions.Select(LowerFunction)
            .Concat(program.Functions.Where(function => function.Symbol.UsesComponentEndpoints).SelectMany(LowerComponentFunctions))
            .Concat(program.LayoutBindings.Select(LowerLayoutBinding))
            .ToArray();
        MirNpmImport[] npmImports = program.NpmImports.Select(import => new MirNpmImport(
            import.Function.PackageName,
            import.Function.PackageVersion,
            import.Function.ExportName,
            import.Function.Name,
            import.Function.IsPromise,
            import.Function.IsAvailableToJavaScript,
            import.Function.IsAvailableToClrSidecar,
            IsFallible: import.Function.RemoteErrorType is not null)).Concat(program.NpmComponentImports.Select(import => new MirNpmImport(
                import.Component.PackageName,
                import.Component.PackageVersion,
                import.Component.ExportName,
                import.Component.Name,
                false,
                import.Component.IsAvailableToJavaScript,
                false,
                true,
                import.Component.PresentationHost))).ToArray();
        MirJavaScriptHostImport[] javaScriptHostImports = program.JavaScriptHostImports.Select(import => new MirJavaScriptHostImport(
            import.Function.ModuleSpecifier,
            import.Function.ExportName,
            import.Function.Name)).ToArray();
        MirPackageImport[] packageImports = program.PackageImports.Select(import => new MirPackageImport(
            import.Function.PackageId,
            import.Function.ModuleSpecifier,
            import.Function.NominalScope,
            import.Function.ExportName,
            import.Function.Method.DeclaringType!.Assembly.GetName().Name!,
            import.Function.Method.DeclaringType.FullName!,
            import.Function.Method.Name,
            import.Function.Name)).ToArray();
        MirFlowDefinition[] flows = program.Flows.Select(LowerFlow).ToArray();
        return new MirProgram(enums, records, tables, tsonEncodingPlans, npmImports, functions, program.CSharpUsings, program.CSharpSourcePath, flows, javaScriptHostImports, packageImports)
        {
            PresentationAdapter = program.PresentationAdapter,
            ModuleValues = program.ModuleStreams.Select(stream => new MirModuleValue(
                stream.Storage.Name, ToMirType(stream.Type), stream.Initializer.EmissionName)).ToArray(),
        };
    }

    private static MirFlowDefinition LowerFlow(BoundFlowDefinition flow)
        => new(
            flow.Name,
            flow.StableIdentity,
            (MirRecordType)ToMirType(flow.BoardType),
            flow.BoardFields.Select(field => new MirFlowBoardField(
                ToMirRecordFieldId(field.Field.Id),
                field.Field.Name,
                ToMirType(field.Field.Type),
                LowerExpression(field.Initializer))).ToArray(),
            flow.Events.Select(@event => new MirFlowEvent(
                @event.Name,
                @event.StableIdentity,
                @event.Parameters.Select(parameter => new MirParameter(parameter.Name, ToMirType(parameter.Type))).ToArray())).ToArray(),
            flow.States.Select(state => new MirFlowState(
                state.Name,
                state.StableIdentity,
                state.IsInitial,
                state.Transitions.Select(transition => new MirFlowTransition(
                    transition.EventName,
                    transition.TargetState,
                    transition.Guard is null ? null : LowerExpression(transition.Guard),
                    transition.Bindings.Select(binding => new MirParameter(binding.Name, ToMirType(binding.Type))).ToArray(),
                    transition.Updates.Select(update => new MirFlowBoardUpdate(ToMirRecordFieldId(update.Field.Id), LowerExpression(update.Value))).ToArray())).ToArray(),
                state.Terminal is null ? null : new MirFlowTerminal(
                    state.Terminal.IsFailure,
                    state.Terminal.Expression is null ? null : LowerExpression(state.Terminal.Expression)))).ToArray(),
            flow.InitialState,
            ToMirType(flow.ResultType),
            flow.FailureType is null ? null : ToMirType(flow.FailureType))
        {
            Execution = flow.Execution is null ? null : new MirFlowExecutionPlan(
                (MirRecordType)ToMirType(flow.Execution.FrameType),
                flow.Execution.StartFunction,
                flow.Execution.StepFunction,
                flow.Execution.Parameters.Select(parameter => new MirParameter(parameter.Name, ToMirType(parameter.Type))).ToArray(),
                flow.Execution.Functions.Select(LowerFunction).ToArray(),
                flow.Execution.States.Select(state => new MirFlowExecutionState(state.Name, state.BodyFunction,
                    state.EntryParameters.Select(parameter => new MirParameter(parameter.Name, ToMirType(parameter.Type))).ToArray(),
                    state.Controls.Select(control => new MirFlowExecutionControl(control.Kind, control.SuccessTarget, control.FailureTarget, control.ChildFlow)).ToArray())).ToArray()),
        };

    private static MirTsonEncodingPlan LowerTsonEncodingPlan(BoundTsonEncodingPlan plan)
    {
        MirTsonTablePlan? tablePlan = plan.TablePlan is null
            ? null
            : LowerTsonTablePlan(plan.TablePlan, plan.SchemaIdentity);
        return new MirTsonEncodingPlan(
            new MirTsonEncodingPlanId(plan.Id),
            plan.SchemaIdentity,
            ToMirType(plan.RootType),
            tablePlan is null
                ? LowerTsonValuePlan(plan.RootType)
                : new MirTsonTableValuePlan(tablePlan.TableId),
            plan.Definitions.Select(type => LowerTsonNominalPlan(type, plan.SchemaIdentity)).ToArray(),
            new MirTsonEncodingLimits(1_048_576, 262_144),
            tablePlan);
    }

    private static MirTsonTablePlan LowerTsonTablePlan(BoundTsonTablePlan plan, string schemaIdentity)
    {
        var tableId = new MirTableId(plan.TableType.Id.ToString());
        return new MirTsonTablePlan(
            tableId,
            plan.TableType.Name,
            schemaIdentity + "#" + plan.TableType.Name,
            plan.ExpectedRowCount,
            plan.Columns.Select(column => new MirTsonTableColumnPlan(
                new MirTableColumnId(column.Column.Id.ToString()),
                column.Column.Name,
                schemaIdentity + "#" + plan.TableType.Name + "." + column.Column.Name,
                LowerTsonValuePlan(column.Column.Type),
                column.ExpectedElementCount)).ToArray());
    }

    private static MirTsonNominalPlan LowerTsonNominalPlan(TypeSymbol type, string schemaIdentity)
    {
        return type switch
        {
            RecordTypeSymbol record => new MirTsonRecordPlan(
                ToMirRecordTypeId(record.Id),
                record.Name,
                record.StableIdentity ?? throw new InvalidOperationException("TSON record plan has no stable identity."),
                record.Fields.Select(field => new MirTsonRecordFieldPlan(
                    ToMirRecordFieldId(field.Id),
                    field.Name,
                    $"{record.StableIdentity}.{field.Name}",
                    LowerTsonValuePlan(field.Type))).ToArray()),
            OptionTypeSymbol option => LowerTsonEnumPlan(option, option.EmissionName, $"{schemaIdentity}#{option.EmissionName}"),
            EnumTypeSymbol @enum => LowerTsonEnumPlan(@enum, @enum.Name,
                @enum.StableIdentity ?? throw new InvalidOperationException("TSON enum plan has no stable identity.")),
            _ => throw new InvalidOperationException($"Unsupported TSON nominal plan type '{type.Name}'."),
        };
    }

    private static MirTsonEnumPlan LowerTsonEnumPlan(EnumTypeSymbol type, string name, string identity)
        => new(name, identity, type.Cases.Select(@case => new MirTsonEnumCasePlan(
            @case.Name,
            $"{identity}.{@case.Name}",
            @case.PayloadFields.Select(field => new MirTsonEnumPayloadPlan(
                field.Name,
                $"{identity}.{@case.Name}.{field.Name}",
                LowerTsonValuePlan(field.Type))).ToArray())).ToArray());

    private static MirTsonValuePlan LowerTsonValuePlan(TypeSymbol type)
    {
        if (type == PrimitiveTypeSymbol.Boolean) return new MirTsonBooleanPlan();
        if (type == PrimitiveTypeSymbol.Number) return new MirTsonNumberPlan();
        if (type == PrimitiveTypeSymbol.String) return new MirTsonStringPlan();
        return type switch
        {
            RecordTypeSymbol record => new MirTsonRecordValuePlan(ToMirRecordTypeId(record.Id)),
            OptionTypeSymbol option => new MirTsonEnumValuePlan(option.EmissionName),
            EnumTypeSymbol @enum => new MirTsonEnumValuePlan(@enum.Name),
            ArrayTypeSymbol array => new MirTsonArrayPlan(LowerTsonValuePlan(array.ElementType)),
            _ => throw new InvalidOperationException($"Unsupported TSON value plan type '{type.Name}'."),
        };
    }

    private static MirTableDefinition LowerTable(BoundTableDefinition definition)
        => new(
            new MirTableId(definition.TableType.Id.ToString()),
            definition.TableType.Name,
            definition.TableType.RowType.TableId + ".row",
            (definition is BoundDerivedTableDefinition derived ? derived.Projections.Select(projection => projection.Column) : definition.Columns.Select(column => column.Column)).Select(column => new MirTableColumnDefinition(
                new MirTableColumnId(column.Id.ToString()),
                column.Name,
                ToMirType(column.Type),
                definition is BoundDerivedTableDefinition ? [] : LowerTableCells(definition.Columns.Single(candidate => candidate.Column == column).Cells),
                column.Reference is null
                    ? null
                    : new MirTableReferenceDefinition(
                        new MirTableId(column.Reference.TargetTable.Id.ToString()),
                        new MirTableColumnId(column.Reference.TargetKey.Id.ToString())))).ToArray(),
            definition.RowCount,
            definition.IsExported,
            definition.TableType.KeyColumn is null
                ? null
                : new MirTableColumnId(definition.TableType.KeyColumn.Id.ToString()),
            definition is BoundDerivedTableDefinition derivedDefinition
                ? new MirDerivedTablePlan(
                    new MirTableId(derivedDefinition.SourceTable.Id.ToString()),
                    derivedDefinition.SourceAlias,
                    derivedDefinition.TableType.StableIdentity + "<-" + derivedDefinition.SourceTable.StableIdentity + string.Concat(derivedDefinition.Joins.Select(join => "|" + join.JoinedTable.StableIdentity + ":" + join.Relationship.SourceColumn.Name)),
                    derivedDefinition.Joins.Select(join => new MirRelationJoin(
                        new MirTableId(join.JoinedTable.Id.ToString()),
                        join.Alias,
                        join.LookupAlias,
                        new MirTableColumnId(join.LookupColumn.Id.ToString()),
                        new MirTableId(join.Relationship.SourceTable.Id.ToString()),
                        new MirTableColumnId(join.Relationship.SourceColumn.Id.ToString()),
                        new MirTableId(join.Relationship.TargetTable.Id.ToString()),
                        new MirTableColumnId(join.Relationship.TargetKey.Id.ToString()),
                        new MirTableColumnId(join.JoinedLookupColumn.Id.ToString()),
                        join.IsOneToOne,
                        join.AuthoredPosition)).ToArray(),
                    derivedDefinition.Projections.Select(projection => new MirDerivedTableColumnPlan(
                        new MirTableColumnId(projection.Column.Id.ToString()),
                        LowerExpression(projection.Expression),
                        projection.CopiedSourceColumn,
                        projection.SourceColumns,
                        projection.Relationships.Select(join => join.Relationship.SourceTable.StableIdentity + "." + join.Relationship.SourceColumn.Name + "->" + join.Relationship.TargetTable.StableIdentity + "." + join.Relationship.TargetKey.Name).ToArray(),
                        projection.ExpressionPosition)).ToArray(),
                    derivedDefinition.Locals.Select(local => new MirDerivedTableLocal(
                        local.Name, local.Variable.Name, ToMirType(local.Variable.Type), LowerExpression(local.Expression), local.AuthoredPosition)).ToArray())
                : null);

    private static IReadOnlyList<MirTableConstant> LowerTableCells(IReadOnlyList<BoundTableConstant> cells)
    {
        return cells is InitializerSequence<BoundTableConstant> sequence
            ? sequence.Map(LowerTableConstant)
            : cells.Select(LowerTableConstant).ToArray();
    }

    private static MirTableConstant LowerTableConstant(BoundTableConstant constant)
        => constant switch
        {
            BoundTableLiteralConstant literal => new MirTableLiteralConstant(literal.Value, ToMirType(literal.Type)),
            BoundTableArrayConstant array => new MirTableArrayConstant(
                (MirArrayType)ToMirType(array.ArrayType),
                LowerTableCells(array.Elements)),
            BoundTableRecordConstant record => new MirTableRecordConstant(
                ToMirRecordTypeId(record.RecordType.Id),
                record.Fields.Select(field => new MirTableRecordFieldConstant(ToMirRecordFieldId(field.Field.Id), LowerTableConstant(field.Value))).ToArray(),
                ToMirType(record.Type)),
            BoundTableEnumConstant value => new MirTableEnumConstant(
                value.Case.EnumType.Name,
                value.Case.Name,
                value.Payloads.Select(LowerTableConstant).ToArray(),
                ToMirType(value.Type)),
            BoundTableResultConstant result => new MirTableResultConstant(
                result.IsOk,
                LowerTableConstant(result.Payload),
                (MirResultType)ToMirType(result.Type)),
            _ => throw new InvalidOperationException($"Unsupported table constant {constant.GetType().Name}."),
        };

    private static MirRecordDefinition LowerRecord(BoundRecordDeclaration declaration)
    {
        var recordType = declaration.RecordType;
        return new MirRecordDefinition(
            ToMirRecordTypeId(recordType.Id),
            recordType.EmissionName,
            recordType.Fields.Select(field => new MirRecordFieldDefinition(
                ToMirRecordFieldId(field.Id),
                field.Name,
                ToMirType(field.Type),
                field.IsPublic)).ToArray(),
            recordType is ClassTypeSymbol);
    }

    private static MirEnum LowerEnum(BoundEnumDeclaration declaration)
        => new(
            declaration.EnumType.EmissionName,
            declaration.EnumType.Cases.Select(@case =>
                new MirEnumCase(
                    @case.Name,
                    @case.PayloadFields.Select(field => new MirEnumPayloadField(field.Name, ToMirType(field.Type))).ToArray()))
                .ToArray()) { IsOption = declaration.EnumType is OptionTypeSymbol };

    private static MirFunction LowerFunction(BoundFunctionDeclaration function)
    {
        var locals = new Dictionary<string, MirLocal>(StringComparer.Ordinal);
        var body = LowerStatements(function.Body.Statements, locals);
        MirSuspensionAutomaton? automaton = function.Symbol.IsAsync
            ? BuildSuspensionAutomaton(function.Symbol.Name, function.Symbol.Parameters, locals.Values, body, ToMirType(function.Symbol.ReturnType))
            : null;
        if (function.Symbol.UsesComponentEndpoints)
        {
            foreach (BoundComponentEventHandler handler in function.Body.Statements.OfType<BoundComponentEventHandler>())
            {
                locals.Add(handler.Endpoint!.Name, new MirLocal(handler.Endpoint.Name, ToMirType(handler.Endpoint.Type), true));
            }
        }
        return new MirFunction(
            function.Symbol.EmissionName,
            function.Symbol.Parameters.Select(p => new MirParameter(p.Name, ToMirType(p.Type))).ToArray(),
            ToMirType(function.Symbol.ReturnType),
            locals.Values.OrderBy(l => l.Name, StringComparer.Ordinal).ToArray(),
            body,
            function.Symbol.IsAsync,
            function.Symbol.IsGenerator,
            automaton,
            isRemote: function.Symbol.IsRemote)
        {
            ComponentState = function.Symbol.UsesComponentEndpoints ? LowerComponentModel(function) : null,
        };
    }

    private static MirComponentStateModel LowerComponentModel(BoundFunctionDeclaration function)
    {
        string prefix = function.Symbol.EmissionName + "__component";
        return new MirComponentStateModel(
            function.Symbol.StableIdentity,
            prefix + "_initial",
            prefix + "_present",
            prefix + "_host",
            function.Body.Statements.OfType<BoundComponentEventHandler>().Select(handler => new MirComponentEventEndpoint(
                handler.Name,
                handler.Endpoint!.Name,
                prefix + "_on_" + handler.Name,
                (MirCallableType)ToMirType(handler.Endpoint.Type),
                handler.Effects.Select((effect, index) => LowerComponentEffect(effect,
                    prefix + "_on_" + handler.Name + "_effect_" + index)).ToArray())).ToArray());
    }

    private static MirComponentEffect LowerComponentEffect(BoundComponentEffect effect, string prefix)
    {
        return new MirComponentEffect(effect.StableIdentity, effect.Phase.ToString(), prefix + "_execute",
            effect.Invocation.Arguments.Select((argument, index) => new MirComponentEffectArgument(
                prefix + "_argument_" + index, ToMirType(argument.Type))).ToArray(),
            ToMirType(effect.Invocation.Type), effect.Completion?.EventName,
            (effect.Completion?.Arguments ?? []).Select((argument, index) => new MirComponentEffectArgument(
                prefix + "_completion_" + index, ToMirType(argument.Type))).ToArray(),
            effect.Completion?.ResultParameter is { } result ? ToMirType(result.Type) : null);
    }

    private static IEnumerable<MirFunction> LowerComponentFunctions(BoundFunctionDeclaration function)
    {
        MirComponentStateModel model = LowerComponentModel(function);
        BoundComponentStateDeclaration state = function.Body.Statements.OfType<BoundComponentStateDeclaration>().Single();
        MirParameter[] inputs = function.Symbol.Parameters.Select(parameter => new MirParameter(parameter.Name, ToMirType(parameter.Type))).ToArray();
        var stateParameter = new MirParameter(state.State.Name, ToMirType(state.State.Type));
        yield return new MirFunction(model.InitializerFunction, inputs, stateParameter.Type, [],
            [new MirReturnStatement(LowerExpression(state.Initializer))]);

        var locals = new Dictionary<string, MirLocal>(StringComparer.Ordinal);
        IReadOnlyList<MirStatement> presentation = LowerStatements(function.Body.Statements
            .Where(statement => statement is not BoundComponentStateDeclaration and not BoundComponentEventHandler).ToArray(), locals);
        yield return new MirFunction(model.PresentationFunction,
            inputs.Concat([stateParameter]).Concat(model.Endpoints.Select(endpoint => new MirParameter(endpoint.LocalName, endpoint.CallableType))).ToArray(),
            ToMirType(function.Symbol.ReturnType), locals.Values.ToArray(), presentation);

        foreach (BoundComponentEventHandler handler in function.Body.Statements.OfType<BoundComponentEventHandler>())
        {
            MirComponentEventEndpoint endpoint = model.Endpoints.Single(endpoint => endpoint.Name == handler.Name);
            yield return new MirFunction(endpoint.TransitionFunction,
                new[] { stateParameter }.Concat(handler.Parameters.Select(parameter => new MirParameter(parameter.Name, ToMirType(parameter.Type)))).ToArray(),
                stateParameter.Type, [], [new MirReturnStatement(LowerExpression(handler.NextState))]);
            MirParameter[] captures = new[] { stateParameter }.Concat(handler.Parameters.Select(parameter =>
                new MirParameter(parameter.Name, ToMirType(parameter.Type)))).ToArray();
            for (int effectIndex = 0; effectIndex < handler.Effects.Count; effectIndex += 1)
            {
                BoundComponentEffect effect = handler.Effects[effectIndex];
                MirComponentEffect metadata = endpoint.Effects[effectIndex];
                MirParameter[] executeParameters = effect.Invocation.Arguments.Select((argument, index) =>
                    new MirParameter("argument" + index, ToMirType(argument.Type))).ToArray();
                yield return new MirFunction(metadata.ExecuteFunction, executeParameters, metadata.ReturnType, [],
                    [new MirReturnStatement(new MirCallExpression(effect.Invocation.Function.EmissionName,
                        executeParameters.Select(parameter => (MirExpression)new MirVariableExpression(parameter.Name, parameter.Type)).ToArray(),
                        metadata.ReturnType))]);
                for (int index = 0; index < metadata.Arguments.Count; index += 1)
                {
                    yield return new MirFunction(metadata.Arguments[index].CaptureFunction, captures, metadata.Arguments[index].Type, [],
                        [new MirReturnStatement(LowerExpression(effect.Invocation.Arguments[index]))]);
                }
                if (effect.Completion is not null)
                {
                    MirParameter[] completionInputs = effect.Completion.ResultParameter is { } result
                        ? captures.Append(new MirParameter(result.Name, ToMirType(result.Type))).ToArray()
                        : captures;
                    for (int index = 0; index < metadata.CompletionArguments.Count; index += 1)
                    {
                        yield return new MirFunction(metadata.CompletionArguments[index].CaptureFunction, completionInputs,
                            metadata.CompletionArguments[index].Type, [],
                            [new MirReturnStatement(LowerExpression(effect.Completion.Arguments[index]))]);
                    }
                }
            }
        }
    }

    private static MirFunction LowerLayoutBinding(BoundLayoutBinding binding)
    {
        var entriesBySlot = binding.Entries.ToDictionary(entry => entry.Slot.Name, StringComparer.Ordinal);
        MirExpression root = LowerLayoutHost(binding, binding.Realization.Root, entriesBySlot);
        return new MirFunction(
            binding.RuntimeFunction.EmissionName,
            binding.RuntimeFunction.Parameters.Select(parameter => new MirParameter(parameter.Name, ToMirType(parameter.Type))).ToArray(),
            ToMirType(binding.RuntimeFunction.ReturnType),
            [],
            [new MirReturnStatement(root)]);
    }

    private static MirExpression LowerLayoutHost(
        BoundLayoutBinding binding,
        BoundLayoutNode node,
        IReadOnlyDictionary<string, BoundLayoutBindingEntry> entriesBySlot)
    {
        if (!binding.Realization.ClassesByNode.TryGetValue(node.Name, out string? className))
        {
            throw new InvalidOperationException($"Layout binding '{binding.Layout.Name}' has no generated class for realized node '{node.Name}'.");
        }

        BoundStreamCollection? collection = binding.Collections.FirstOrDefault(candidate => ReferenceEquals(candidate.Region, node));
        IReadOnlyList<MirExpression> children = collection is not null
            ? collection.Items.Select(LowerExpression).ToArray()
            : node.Kind == LayoutNodeKind.Slot
            ? [LowerExpression(entriesBySlot[node.Name].Component)]
            : node.Children.Select(child => LowerLayoutHost(binding, child, entriesBySlot)).ToArray();
        string hostClassName = collection is null
            ? className
            : className + " " + CollectionClassName(binding.Layout.Name, node.Name);
        var properties = new List<MirReactProperty>
        {
            new(binding.RuntimeFunction.ReturnType is ViewTypeSymbol or VueNodeTypeSymbol ? "class" : "className", new MirLiteralExpression(hostClassName, new MirType("string"))),
            new("data-machina-layout", new MirLiteralExpression(binding.Layout.Name, new MirType("string"))),
            new("data-machina-box", new MirLiteralExpression(node.Name, new MirType("string"))),
            new("data-machina-overflow", new MirLiteralExpression(node.ResolvedOverflow.Policy.ToString().ToLowerInvariant(), new MirType("string"))),
        };
        if (node.TextFit is BoundTextFitPolicy textFit)
        {
            properties.Add(new MirReactProperty("data-machina-text-fit", new MirLiteralExpression(textFit.Fit.ToString().ToLowerInvariant(), new MirType("string"))));
            properties.Add(new MirReactProperty("data-machina-text-preferred-size", new MirLiteralExpression(textFit.PreferredFontSize.Px.ToString(System.Globalization.CultureInfo.InvariantCulture), new MirType("string"))));
            properties.Add(new MirReactProperty("data-machina-text-minimum-size", new MirLiteralExpression(textFit.MinimumFontSize.Px.ToString(System.Globalization.CultureInfo.InvariantCulture), new MirType("string"))));
            properties.Add(new MirReactProperty("data-machina-text-lines", new MirLiteralExpression(textFit.MaximumLines.ToString(System.Globalization.CultureInfo.InvariantCulture), new MirType("string"))));
            properties.Add(new MirReactProperty("data-machina-text-wrap", new MirLiteralExpression(textFit.Wrap.ToString().ToLowerInvariant(), new MirType("string"))));
            properties.Add(new MirReactProperty("data-machina-text-fallback", new MirLiteralExpression(textFit.Fallback.ToString().ToLowerInvariant(), new MirType("string"))));
        }
        return new MirReactElementExpression(
            binding.CreateElementBinding,
            new MirLiteralExpression("div", new MirType("string")),
            IsIntrinsic: true,
            properties,
            children,
            ToMirType(binding.RuntimeFunction.ReturnType));
    }

    private static string CollectionClassName(string layoutName, string regionName)
        => "m-stream-collection-" + layoutName + "-" + regionName;

    /// <summary>
    /// Creates the backend-neutral control-flow skeleton used by the async
    /// emitters.  The authored statements remain structured MIR; the machine
    /// records every real suspension boundary and every value which must have
    /// frame storage when execution resumes.
    /// </summary>
    private static MirSuspensionAutomaton BuildSuspensionAutomaton(
        string functionName,
        IReadOnlyList<ParameterSymbol> parameters,
        IEnumerable<MirLocal> locals,
        IReadOnlyList<MirStatement> body,
        MirType returnType)
    {
        var frameSlots = new List<MirFrameSlot>();
        foreach (ParameterSymbol parameter in parameters)
        {
            frameSlots.Add(new MirFrameSlot(
                new MirFrameSlotId("parameter_" + parameter.Name),
                ToMirType(parameter.Type),
                "parameter " + parameter.Name,
                isReadOnly: true));
        }

        foreach (MirLocal local in locals.OrderBy(local => local.Name, StringComparer.Ordinal))
        {
            frameSlots.Add(new MirFrameSlot(
                new MirFrameSlotId("local_" + local.Name),
                local.Type,
                "local " + local.Name,
                local.IsReadOnly));
        }

        MirAwaitExpression[] awaits = EnumerateAwaits(body).ToArray();
        var awaitSlots = new Dictionary<MirAwaitExpression, MirFrameSlotId>(ReferenceEqualityComparer.Instance);
        var awaitValueSlots = new Dictionary<MirAwaitExpression, MirFrameSlotId>(ReferenceEqualityComparer.Instance);
        for (int index = 0; index < awaits.Length; index++)
        {
            MirFrameSlotId slotId = new("await_" + index);
            MirFrameSlotId valueSlotId = new("await_value_" + index);
            awaitSlots.Add(awaits[index], slotId);
            awaitValueSlots.Add(awaits[index], valueSlotId);
            frameSlots.Add(new MirFrameSlot(
                slotId,
                awaits[index].Operand.Type,
                "await operand " + index,
                isReadOnly: true));
            frameSlots.Add(new MirFrameSlot(
                valueSlotId,
                awaits[index].Type,
                "await result " + index));
        }

        var entry = new MirAutomatonStateId("entry");
        var complete = new MirAutomatonStateId("complete");
        var cancelled = new MirAutomatonStateId("cancelled");
        var states = new List<MirAutomatonState>
        {
            new MirTerminalAutomatonState(entry, MirAutomatonStateKind.Entry, "function entry"),
            new MirCompletionAutomatonState(complete, "function completion", returnType),
        };
        if (awaits.Length > 0)
        {
            states.Add(new MirTerminalAutomatonState(cancelled, MirAutomatonStateKind.Cancelled, "cancellation"));
        }
        var transitions = new List<MirAutomatonTransition>();
        MirAutomatonStateId previous = entry;
        for (int index = 0; index < awaits.Length; index++)
        {
            var suspension = new MirAutomatonStateId("await_" + index);
            var resumed = new MirAutomatonStateId("resume_" + index);
            states.Add(new MirAwaitSuspensionAutomatonState(
                suspension,
                "await " + index,
                new MirFrameSlotId("await_" + index),
                awaits[index].Type));
            states.Add(new MirExecutionAutomatonState(
                resumed,
                "resume " + index,
                frameSlots.Select(slot => slot.Id).ToArray(),
                []));
            transitions.Add(new MirAutomatonTransition(previous, suspension, MirAutomatonTransitionKind.Unconditional, "reach await " + index));
            transitions.Add(new MirAutomatonTransition(suspension, resumed, MirAutomatonTransitionKind.ResumeSuccess, "resume await " + index));
            transitions.Add(new MirAutomatonTransition(suspension, cancelled, MirAutomatonTransitionKind.Cancellation, "cancel await " + index));
            previous = resumed;
        }

        transitions.Add(new MirAutomatonTransition(previous, complete, MirAutomatonTransitionKind.Unconditional, "complete function"));
        return new MirSuspensionAutomaton(
            "async_" + functionName,
            functionName,
            entry,
            frameSlots,
            states,
            transitions,
            BuildAsyncExecutionPlan(body, awaitSlots, awaitValueSlots, frameSlots));
    }

    private static MirAsyncExecutionPlan BuildAsyncExecutionPlan(
        IReadOnlyList<MirStatement> body,
        IReadOnlyDictionary<MirAwaitExpression, MirFrameSlotId> awaitSlots,
        IReadOnlyDictionary<MirAwaitExpression, MirFrameSlotId> awaitValueSlots,
        ICollection<MirFrameSlot> frameSlots)
    {
        var states = new List<MirAsyncExecutionState>();
        var frameVariables = new Dictionary<string, MirFrameSlotId>(StringComparer.Ordinal);
        var activeHandlers = new Dictionary<MirHandlerId, AsyncHandlerContext>();
        int nextId = 0;
        int nextTemporarySlot = 0;

        MirAsyncExecutionStateId Add(MirAsyncExecutionState state)
        {
            states.Add(state);
            return state.Id;
        }

        MirAsyncExecutionStateId NewId() => new("exec_" + nextId++);

        MirFrameSlotId NewTemporarySlot(MirType type)
        {
            MirFrameSlotId id = new("expression_" + nextTemporarySlot++);
            frameSlots.Add(new MirFrameSlot(id, type, "async expression temporary " + id.Value));
            return id;
        }

        MirAsyncExecutionStateId AddFrameEvaluation(
            MirFrameSlotId targetSlot,
            MirExpression expression,
            MirAsyncExecutionStateId nextStateId)
        {
            MirAsyncExecutionStateId id = NewId();
            Add(new MirAsyncEvaluateExpressionState(id, targetSlot, expression, nextStateId));
            return id;
        }

        MirAsyncExecutionStateId AddStatement(MirStatement statement, MirAsyncExecutionStateId nextStateId)
        {
            MirAsyncExecutionStateId id = NewId();
            Add(new MirAsyncStatementExecutionState(id, statement, nextStateId));
            return id;
        }

        MirAsyncExecutionStateId AddReturn(MirReturnStatement statement)
        {
            MirAsyncExecutionStateId id = NewId();
            Add(new MirAsyncReturnExecutionState(id, statement));
            return id;
        }

        MirAsyncExecutionStateId LowerArguments(
            IReadOnlyList<MirExpression> arguments,
            int index,
            List<MirExpression> lowered,
            Func<IReadOnlyList<MirExpression>, MirAsyncExecutionStateId> continuation)
        {
            if (index == arguments.Count)
            {
                return continuation(lowered);
            }

            return LowerExpression(arguments[index], value =>
            {
                var nextLowered = new List<MirExpression>(lowered.Count + 1);
                nextLowered.AddRange(lowered);
                nextLowered.Add(value);
                return LowerArguments(arguments, index + 1, nextLowered, continuation);
            });
        }

        MirAsyncExecutionStateId LowerRecordInitializers(
            MirRecordConstructionExpression construction,
            int index,
            List<MirRecordFieldValue> lowered,
            Func<MirExpression, MirAsyncExecutionStateId> continuation)
        {
            if (index == construction.Initializers.Count)
            {
                return continuation(new MirRecordConstructionExpression(
                    construction.RecordTypeId,
                    lowered,
                    construction.Type));
            }

            MirRecordFieldValue initializer = construction.Initializers[index];
            return LowerExpression(initializer.Value, value =>
            {
                var nextLowered = new List<MirRecordFieldValue>(lowered.Count + 1);
                nextLowered.AddRange(lowered);
                nextLowered.Add(new MirRecordFieldValue(initializer.FieldId, value));
                return LowerRecordInitializers(construction, index + 1, nextLowered, continuation);
            });
        }

        MirAsyncExecutionStateId LowerShortCircuit(
            MirBinaryExpression binary,
            Func<MirExpression, MirAsyncExecutionStateId> continuation)
        {
            return LowerExpression(binary.Left, left =>
            {
                MirFrameSlotId resultSlot = NewTemporarySlot(binary.Type);
                var result = new MirAsyncFrameSlotExpression(resultSlot, binary.Type);
                MirAsyncExecutionStateId nextState = continuation(result);
                MirExpression shortCircuitValue = new MirLiteralExpression(binary.Operator == "||", binary.Type);
                MirAsyncExecutionStateId shortCircuitState = NewId();
                Add(new MirAsyncEvaluateExpressionState(shortCircuitState, resultSlot, shortCircuitValue, nextState));
                MirAsyncExecutionStateId rightState = LowerExpression(binary.Right, right =>
                {
                    MirAsyncExecutionStateId evaluation = NewId();
                    Add(new MirAsyncEvaluateExpressionState(evaluation, resultSlot, right, nextState));
                    return evaluation;
                });
                MirAsyncExecutionStateId branch = NewId();
                bool evaluatesRightWhenTrue = binary.Operator == "&&";
                Add(new MirAsyncBranchExecutionState(
                    branch,
                    left,
                    evaluatesRightWhenTrue ? rightState : shortCircuitState,
                    evaluatesRightWhenTrue ? shortCircuitState : rightState));
                return branch;
            });
        }

        MirAsyncExecutionStateId LowerIfExpression(
            MirIfExpression conditional,
            Func<MirExpression, MirAsyncExecutionStateId> continuation)
        {
            return LowerExpression(conditional.Condition, condition =>
            {
                MirFrameSlotId resultSlot = NewTemporarySlot(conditional.Type);
                var result = new MirAsyncFrameSlotExpression(resultSlot, conditional.Type);
                MirAsyncExecutionStateId nextState = continuation(result);
                MirAsyncExecutionStateId thenState = LowerExpression(conditional.ThenExpression, value =>
                {
                    MirAsyncExecutionStateId evaluation = NewId();
                    Add(new MirAsyncEvaluateExpressionState(evaluation, resultSlot, value, nextState));
                    return evaluation;
                });
                MirAsyncExecutionStateId elseState = LowerExpression(conditional.ElseExpression, value =>
                {
                    MirAsyncExecutionStateId evaluation = NewId();
                    Add(new MirAsyncEvaluateExpressionState(evaluation, resultSlot, value, nextState));
                    return evaluation;
                });
                MirAsyncExecutionStateId branch = NewId();
                Add(new MirAsyncBranchExecutionState(branch, condition, thenState, elseState));
                return branch;
            });
        }

        MirAsyncExecutionStateId LowerRepeatedArray(
            MirArrayExpression array,
            Func<MirExpression, MirAsyncExecutionStateId> continuation)
        {
            var arrayType = (MirArrayType)array.Type;
            var storageType = new MirMutableArrayType(arrayType.ElementType);
            var intType = new MirNamedType("int");
            MirFrameSlotId storageSlot = NewTemporarySlot(storageType);
            MirFrameSlotId indexSlot = NewTemporarySlot(intType);
            var storage = new MirAsyncFrameSlotExpression(storageSlot, storageType);
            var indexValue = new MirAsyncFrameSlotExpression(indexSlot, intType);
            MirAsyncExecutionStateId nextState = continuation(new MirMutableArrayFreezeExpression(storage, arrayType));
            int end = array.Length;
            for (int segment = array.Elements.Count - 1; segment >= 0; segment--)
            {
                int count = array.Counts![segment];
                if (count > 0)
                {
                    MirAsyncExecutionStateId head = NewId();
                    MirAsyncExecutionStateId increment = AddFrameEvaluation(indexSlot,
                        new MirBinaryExpression("+", indexValue, new MirLiteralExpression(1, intType), intType), head);
                    MirAsyncExecutionStateId body = LowerExpression(array.Elements[segment], value =>
                        AddStatement(new MirExpressionStatement(new MirMutableArrayElementAssignmentExpression(storage, indexValue, value, arrayType.ElementType)), increment));
                    Add(new MirAsyncBranchExecutionState(head,
                        new MirBinaryExpression("<", indexValue, new MirLiteralExpression(end, intType), new MirNamedType("boolean")), body, nextState));
                    nextState = head;
                }
                end -= count;
            }
            MirAsyncExecutionStateId initializeIndex = AddFrameEvaluation(indexSlot, new MirLiteralExpression(0, intType), nextState);
            return AddFrameEvaluation(storageSlot,
                new MirMutableArrayConstructionExpression(new MirLiteralExpression(array.Length, intType), storageType), initializeIndex);
        }

        MirAsyncExecutionStateId LowerExpression(
            MirExpression expression,
            Func<MirExpression, MirAsyncExecutionStateId> continuation)
        {
            return expression switch
            {
                MirAwaitExpression awaited => LowerExpression(awaited.Operand, operand =>
                {
                    MirAsyncExecutionStateId nextState = continuation(new MirAsyncFrameSlotExpression(awaitValueSlots[awaited], awaited.Type));
                    MirAsyncExecutionStateId id = NewId();
                    Add(new MirAsyncAwaitExecutionState(id, operand, awaitSlots[awaited], awaitValueSlots[awaited], nextState));
                    return id;
                }),
                MirVariableExpression variable when frameVariables.TryGetValue(variable.Name, out MirFrameSlotId slot) =>
                    continuation(new MirAsyncFrameSlotExpression(slot, variable.Type)),
                MirAssignmentExpression assignment when frameVariables.TryGetValue(assignment.Name, out MirFrameSlotId assignmentSlot) =>
                    LowerExpression(assignment.Expression, value =>
                    {
                        MirAsyncExecutionStateId nextState = continuation(new MirAsyncFrameSlotExpression(assignmentSlot, assignment.Type));
                        return AddFrameEvaluation(assignmentSlot, value, nextState);
                    }),
                MirAssignmentExpression assignment => LowerExpression(
                    assignment.Expression,
                    value => continuation(assignment with { Expression = value })),
                MirUnaryExpression unary => LowerExpression(
                    unary.Operand,
                    value => continuation(new MirUnaryExpression(unary.Operator, value, unary.Type))),
                MirBinaryExpression { Operator: "&&" or "||" } binary => LowerShortCircuit(binary, continuation),
                MirBinaryExpression binary => LowerExpression(binary.Left, left => LowerExpression(
                    binary.Right,
                    right => continuation(new MirBinaryExpression(binary.Operator, left, right, binary.Type)))),
                MirCallExpression call => LowerArguments(call.Arguments, 0, [], arguments =>
                    continuation(call with { Arguments = arguments })),
                MirTsonTransportExpression transport => LowerExpression(transport.Operation, operation =>
                    LowerExpression(transport.Request, request => continuation(new MirTsonTransportExpression(
                        operation,
                        request,
                        transport.RequestPlanId,
                        transport.ResponsePlanId,
                        transport.RemoteErrorPlanId,
                        transport.AsyncType)))),
                MirCallableConstructionExpression construction => LowerArguments(construction.Captures, 0, [], captures =>
                    continuation(new MirCallableConstructionExpression(construction.CodeFunctionName, captures, construction.CallableType))),
                MirInvokeExpression invoke => LowerExpression(invoke.Callee, callee => LowerArguments(invoke.Arguments, 0, [], arguments =>
                    continuation(new MirInvokeExpression(callee, arguments, invoke.Type)))),
                MirRecordConstructionExpression construction => LowerRecordInitializers(construction, 0, [], continuation),
                MirRecordFieldAccessExpression access => LowerExpression(access.Receiver, receiver =>
                    continuation(new MirRecordFieldAccessExpression(receiver, access.RecordTypeId, access.FieldId, access.Type))),
                MirEnumValueExpression value => LowerArguments(value.Arguments, 0, [], arguments =>
                    continuation(new MirEnumValueExpression(value.EnumName, value.CaseName, arguments, value.Type))),
                MirArrayExpression { Counts: not null } array => LowerRepeatedArray(array, continuation),
                MirArrayExpression array => LowerArguments(array.Elements, 0, [], elements =>
                    continuation(new MirArrayExpression(elements, array.Type))),
                MirArrayLengthExpression length => LowerExpression(length.Receiver, receiver =>
                    continuation(new MirArrayLengthExpression(receiver))),
                MirArrayElementAccessExpression access => LowerExpression(access.Receiver, receiver => LowerExpression(access.Index, index =>
                    continuation(new MirArrayElementAccessExpression(receiver, index, access.Type)))),
                MirArrayIterableExpression iterable => LowerExpression(iterable.Receiver, receiver =>
                    continuation(new MirArrayIterableExpression(receiver, iterable.IterableType))),
                MirOkExpression ok => LowerExpression(ok.Payload, value =>
                    continuation(new MirOkExpression(value, (MirResultType)ok.Type))),
                MirErrExpression err => LowerExpression(err.Payload, value =>
                    continuation(new MirErrExpression(value, (MirResultType)err.Type))),
                MirPropagateExpression propagation => LowerExpression(propagation.Operand, result =>
                {
                    MirFrameSlotId successSlot = NewTemporarySlot(propagation.Type);
                    MirAsyncExecutionStateId nextState = continuation(new MirAsyncFrameSlotExpression(successSlot, propagation.Type));
                    MirAsyncExecutionStateId id = NewId();
                    if (propagation.Target is MirPropagationTarget.LexicalExcept lexical)
                    {
                        if (!activeHandlers.TryGetValue(lexical.HandlerId, out AsyncHandlerContext? handler))
                        {
                            throw new InvalidOperationException($"Async propagation target '{lexical.HandlerId}' is not active during executable lowering.");
                        }

                        Add(new MirAsyncPropagateExecutionState(
                            id,
                            result,
                            propagation.Target,
                            successSlot,
                            nextState,
                            handler.EntryStateId,
                            handler.ErrorSlot));
                    }
                    else
                    {
                        Add(new MirAsyncPropagateExecutionState(id, result, propagation.Target, successSlot, nextState));
                    }
                    return id;
                }),
                MirIfExpression conditional => LowerIfExpression(conditional, continuation),
                MirTryExpression attempt => LowerTryExpression(attempt, continuation),
                _ => continuation(expression),
            };
        }

        MirAsyncExecutionStateId LowerValueBlock(
            MirValueBlock block,
            Func<MirExpression, MirAsyncExecutionStateId> continuation)
        {
            var previousBindings = new List<(string Name, MirFrameSlotId? Previous)>();
            foreach (MirVariableDeclarationStatement declaration in block.PrefixStatements.OfType<MirVariableDeclarationStatement>())
            {
                MirFrameSlotId? previous = frameVariables.TryGetValue(declaration.Local.Name, out MirFrameSlotId existing)
                    ? existing
                    : null;
                previousBindings.Add((declaration.Local.Name, previous));
                frameVariables[declaration.Local.Name] = NewTemporarySlot(declaration.Local.Type);
            }

            MirAsyncExecutionStateId current = LowerExpression(block.ValueExpression, continuation);
            for (int index = block.PrefixStatements.Count - 1; index >= 0; index--)
            {
                MirStatement prefix = block.PrefixStatements[index];
                MirAsyncExecutionStateId nextState = current;
                current = prefix switch
                {
                    MirVariableDeclarationStatement declaration => LowerExpression(
                        declaration.Initializer,
                        value => AddFrameEvaluation(frameVariables[declaration.Local.Name], value, nextState)),
                    MirExpressionStatement expression => LowerExpression(
                        expression.Expression,
                        value => AddStatement(new MirExpressionStatement(value), nextState)),
                    _ => throw new InvalidOperationException($"Async try value block contains unsupported prefix statement '{prefix.GetType().Name}'."),
                };
            }

            for (int index = previousBindings.Count - 1; index >= 0; index--)
            {
                (string name, MirFrameSlotId? previous) = previousBindings[index];
                if (previous is { } previousSlot)
                {
                    frameVariables[name] = previousSlot;
                }
                else
                {
                    frameVariables.Remove(name);
                }
            }

            return current;
        }

        MirAsyncExecutionStateId LowerTryExpression(
            MirTryExpression attempt,
            Func<MirExpression, MirAsyncExecutionStateId> continuation)
        {
            MirFrameSlotId resultSlot = NewTemporarySlot(attempt.Type);
            MirFrameSlotId errorSlot = NewTemporarySlot(attempt.HandledErrorType);
            var result = new MirAsyncFrameSlotExpression(resultSlot, attempt.Type);
            MirAsyncExecutionStateId nextState = continuation(result);
            MirAsyncExecutionStateId handlerEntry = NewId();

            bool hadPriorHandler = activeHandlers.TryGetValue(attempt.HandlerId, out AsyncHandlerContext? priorHandler);
            activeHandlers[attempt.HandlerId] = new AsyncHandlerContext(handlerEntry, errorSlot);
            MirAsyncExecutionStateId protectedEntry = LowerValueBlock(
                attempt.Protected,
                value => AddFrameEvaluation(resultSlot, value, nextState));
            if (hadPriorHandler)
            {
                activeHandlers[attempt.HandlerId] = priorHandler!;
            }
            else
            {
                activeHandlers.Remove(attempt.HandlerId);
            }

            MirFrameSlotId? previousBinding = frameVariables.TryGetValue(attempt.HandlerBinding.Name, out MirFrameSlotId previousSlot)
                ? previousSlot
                : null;
            frameVariables[attempt.HandlerBinding.Name] = errorSlot;
            MirAsyncExecutionStateId handlerBody = LowerValueBlock(
                attempt.Handler,
                value => AddFrameEvaluation(resultSlot, value, nextState));
            if (previousBinding is { } previous)
            {
                frameVariables[attempt.HandlerBinding.Name] = previous;
            }
            else
            {
                frameVariables.Remove(attempt.HandlerBinding.Name);
            }

            Add(new MirAsyncJumpExecutionState(handlerEntry, handlerBody));
            return protectedEntry;
        }

        MirAsyncExecutionStateId LowerStatement(MirStatement statement, MirAsyncExecutionStateId nextStateId)
        {
            return statement switch
            {
                MirVariableDeclarationStatement declaration => LowerExpression(
                    declaration.Initializer,
                    value => AddStatement(new MirVariableDeclarationStatement(declaration.Local, value), nextStateId)),
                MirExpressionStatement expression => LowerExpression(
                    expression.Expression,
                    value => AddStatement(new MirExpressionStatement(value), nextStateId)),
                MirReturnStatement { Expression: not null } returned => LowerExpression(
                    returned.Expression,
                    value => AddReturn(new MirReturnStatement(value))),
                MirReturnStatement returned => AddReturn(returned),
                _ => AddStatement(statement, nextStateId),
            };
        }

        MirAsyncExecutionStateId Build(IReadOnlyList<MirStatement> statements, MirAsyncExecutionStateId continuation, MirAsyncExecutionStateId? breakTarget = null, MirAsyncExecutionStateId? continueTarget = null)
        {
            MirAsyncExecutionStateId current = continuation;
            for (int index = statements.Count - 1; index >= 0; index--)
            {
                MirStatement statement = statements[index];
                switch (statement)
                {
                    case MirReturnStatement returned:
                    {
                        current = LowerStatement(returned, current);
                        break;
                    }
                    case MirIfStatement conditional:
                    {
                        MirAsyncExecutionStateId thenState = Build(conditional.ThenStatements, current, breakTarget, continueTarget);
                        MirAsyncExecutionStateId elseState = conditional.ElseStatements is null
                            ? current
                            : Build(conditional.ElseStatements, current, breakTarget, continueTarget);
                        current = LowerExpression(conditional.Condition, condition =>
                        {
                            MirAsyncExecutionStateId id = NewId();
                            Add(new MirAsyncBranchExecutionState(id, condition, thenState, elseState));
                            return id;
                        });
                        break;
                    }
                    case MirWhileStatement loop:
                    {
                        MirAsyncExecutionStateId conditionEntry = NewId();
                        MirAsyncExecutionStateId bodyState = Build(loop.BodyStatements, conditionEntry, current, conditionEntry);
                        MirAsyncExecutionStateId conditionState = LowerExpression(loop.Condition, condition =>
                        {
                            MirAsyncExecutionStateId branch = NewId();
                            Add(new MirAsyncBranchExecutionState(branch, condition, bodyState, current));
                            return branch;
                        });
                        Add(new MirAsyncJumpExecutionState(conditionEntry, conditionState));
                        current = conditionEntry;
                        break;
                    }
                    case MirForStatement loop:
                    {
                        MirExpression condition = loop.Condition ?? new MirLiteralExpression(true, new MirNamedType("boolean"));
                        MirAsyncExecutionStateId conditionEntry = NewId();
                        MirAsyncExecutionStateId incrementId = conditionEntry;
                        if (loop.Increment is not null)
                        {
                            incrementId = LowerStatement(new MirExpressionStatement(loop.Increment), conditionEntry);
                        }
                        MirAsyncExecutionStateId bodyState = Build(loop.BodyStatements, incrementId, current, incrementId);
                        MirAsyncExecutionStateId conditionState = LowerExpression(condition, value =>
                        {
                            MirAsyncExecutionStateId branch = NewId();
                            Add(new MirAsyncBranchExecutionState(branch, value, bodyState, current));
                            return branch;
                        });
                        Add(new MirAsyncJumpExecutionState(conditionEntry, conditionState));
                        current = loop.Initializer is null
                            ? conditionEntry
                            : Build([loop.Initializer], conditionEntry, breakTarget, continueTarget);
                        break;
                    }
                    case MirBreakStatement:
                    {
                        MirAsyncExecutionStateId id = NewId();
                        Add(new MirAsyncJumpExecutionState(id, breakTarget ?? current));
                        current = id;
                        break;
                    }
                    case MirContinueStatement:
                    {
                        MirAsyncExecutionStateId id = NewId();
                        Add(new MirAsyncJumpExecutionState(id, continueTarget ?? current));
                        current = id;
                        break;
                    }
                    default:
                    {
                        current = LowerStatement(statement, current);
                        break;
                    }
                }
            }
            return current;
        }

        MirAsyncExecutionStateId terminal = NewId();
        Add(new MirAsyncReturnExecutionState(terminal, new MirReturnStatement(null)));
        MirAsyncExecutionStateId entry = Build(body, terminal);
        return new MirAsyncExecutionPlan(entry, states);
    }

    private sealed class AsyncHandlerContext(MirAsyncExecutionStateId entryStateId, MirFrameSlotId errorSlot)
    {
        public MirAsyncExecutionStateId EntryStateId { get; } = entryStateId;
        public MirFrameSlotId ErrorSlot { get; } = errorSlot;
    }

    private static IEnumerable<MirAwaitExpression> EnumerateAwaits(IEnumerable<MirStatement> statements)
    {
        foreach (MirStatement statement in statements)
        {
            foreach (MirExpression expression in EnumerateStatementExpressions(statement))
            {
                foreach (MirAwaitExpression awaitExpression in EnumerateAwaits(expression))
                {
                    yield return awaitExpression;
                }
            }
        }
    }

    private static IEnumerable<MirExpression> EnumerateStatementExpressions(MirStatement statement)
    {
        switch (statement)
        {
            case MirVariableDeclarationStatement declaration:
                yield return declaration.Initializer;
                break;
            case MirExpressionStatement expression:
                yield return expression.Expression;
                break;
            case MirReturnStatement { Expression: not null } returned:
                yield return returned.Expression;
                break;
            case MirIfStatement conditional:
                yield return conditional.Condition;
                foreach (MirExpression nested in EnumerateStatements(conditional.ThenStatements)) yield return nested;
                if (conditional.ElseStatements is not null) foreach (MirExpression nested in EnumerateStatements(conditional.ElseStatements)) yield return nested;
                break;
            case MirWhileStatement loop:
                yield return loop.Condition;
                foreach (MirExpression nested in EnumerateStatements(loop.BodyStatements)) yield return nested;
                break;
            case MirForStatement loop:
                if (loop.Initializer is not null) foreach (MirExpression nested in EnumerateStatementExpressions(loop.Initializer)) yield return nested;
                if (loop.Condition is not null) yield return loop.Condition;
                if (loop.Increment is not null) yield return loop.Increment;
                foreach (MirExpression nested in EnumerateStatements(loop.BodyStatements)) yield return nested;
                break;
        }
    }

    private static IEnumerable<MirExpression> EnumerateStatements(IEnumerable<MirStatement> statements)
    {
        foreach (MirStatement statement in statements)
        {
            foreach (MirExpression expression in EnumerateStatementExpressions(statement)) yield return expression;
        }
    }

    private static IEnumerable<MirAwaitExpression> EnumerateAwaits(MirExpression expression)
    {
        if (expression is MirAwaitExpression awaitExpression)
        {
            yield return awaitExpression;
        }

        foreach (MirExpression child in EnumerateChildExpressions(expression))
        {
            foreach (MirAwaitExpression nested in EnumerateAwaits(child))
            {
                yield return nested;
            }
        }
    }

    private static IEnumerable<MirExpression> EnumerateChildExpressions(MirExpression expression)
    {
        switch (expression)
        {
            case MirAssignmentExpression assignment:
                yield return assignment.Expression;
                break;
            case MirUnaryExpression unary:
                yield return unary.Operand;
                break;
            case MirAwaitExpression awaited:
                yield return awaited.Operand;
                break;
            case MirBinaryExpression binary:
                yield return binary.Left;
                yield return binary.Right;
                break;
            case MirCallExpression call:
                foreach (MirExpression argument in call.Arguments) yield return argument;
                break;
            case MirCallableConstructionExpression construction:
                foreach (MirExpression capture in construction.Captures) yield return capture;
                break;
            case MirInvokeExpression invoke:
                yield return invoke.Callee;
                foreach (MirExpression argument in invoke.Arguments) yield return argument;
                break;
            case MirArrayExpression array:
                foreach (MirExpression element in array.Elements) yield return element;
                break;
            case MirArrayLengthExpression length:
                yield return length.Receiver;
                break;
            case MirArrayElementAccessExpression access:
                yield return access.Receiver;
                yield return access.Index;
                break;
            case MirArrayIterableExpression iterable:
                yield return iterable.Receiver;
                break;
            case MirRecordConstructionExpression construction:
                foreach (MirRecordFieldValue initializer in construction.Initializers) yield return initializer.Value;
                break;
            case MirRecordFieldAccessExpression access:
                yield return access.Receiver;
                break;
            case MirTableColumnAccessExpression access:
                yield return access.Receiver;
                break;
            case MirTableRowAccessExpression access:
                yield return access.Receiver;
                yield return access.Index;
                break;
            case MirColumnElementAccessExpression access:
                yield return access.Receiver;
                yield return access.Index;
                break;
            case MirTableRowFieldAccessExpression access:
                yield return access.Receiver;
                break;
            case MirRecordWithExpression withExpression:
                yield return withExpression.Source;
                foreach (MirRecordFieldValue replacement in withExpression.Replacements) yield return replacement.Value;
                break;
            case MirEnumValueExpression value:
                foreach (MirExpression argument in value.Arguments) yield return argument;
                break;
            case MirMatchExpression match:
                yield return match.Scrutinee;
                foreach (MirMatchArm arm in match.Arms) yield return arm.Expression;
                break;
            case MirIfExpression conditional:
                yield return conditional.Condition;
                yield return conditional.ThenExpression;
                yield return conditional.ElseExpression;
                break;
            case MirTsonEncodeExpression encode:
                yield return encode.Operand;
                break;
            case MirTsonTransportExpression transport:
                yield return transport.Operation;
                yield return transport.Request;
                break;
            case MirOkExpression ok:
                yield return ok.Payload;
                break;
            case MirErrExpression err:
                yield return err.Payload;
                break;
            case MirResultMatchExpression match:
                yield return match.Scrutinee;
                yield return match.OkExpression;
                yield return match.ErrExpression;
                break;
            case MirPropagateExpression propagation:
                yield return propagation.Operand;
                break;
            case MirUnwrapExpression unwrap:
                yield return unwrap.Operand;
                break;
            case MirTryExpression tryExpression:
                foreach (MirExpression nested in EnumerateStatements(tryExpression.Protected.PrefixStatements)) yield return nested;
                yield return tryExpression.Protected.ValueExpression;
                foreach (MirExpression nested in EnumerateStatements(tryExpression.Handler.PrefixStatements)) yield return nested;
                yield return tryExpression.Handler.ValueExpression;
                break;
        }
    }

    private static IReadOnlyList<MirStatement> LowerStatements(IReadOnlyList<BoundStatement> statements, Dictionary<string, MirLocal> locals)
        => statements.SelectMany(s => LowerStatement(s, locals)).ToArray();

    private static IReadOnlyList<MirStatement> LowerStatement(BoundStatement statement, Dictionary<string, MirLocal> locals)
    {
        return statement switch
        {
            BoundBlockStatement b => LowerStatements(b.Statements, locals),
            BoundVariableDeclaration v => [LowerVariable(v, locals)],
            // Component state is lowered as an immutable lexical value for
            // ordinary function emission. Its transition metadata remains in
            // the component capsule and is realized by ComponentStateFrame.
            BoundComponentStateDeclaration state => [LowerComponentState(state, locals)],
            BoundComponentEventHandler => [],
            BoundResourceUsingDeclaration u => [LowerResourceUsing(u, locals)],
            BoundCSharpBlockStatement c => [new MirCSharpBlockStatement(
                c.BodyText,
                c.SourceLine,
                ToMirType(c.ExpectedResultType),
                c.Captures.Select(capture => new MirCSharpCapture(capture.Name, ToMirType(capture.Type))).ToArray())],
            BoundExpressionStatement e => [new MirExpressionStatement(LowerExpression(e.Expression))],
            BoundReturnStatement r => [new MirReturnStatement(r.Expression is null ? null : LowerExpression(r.Expression))],
            BoundIfStatement i => [new MirIfStatement(LowerExpression(i.Condition), LowerStatement(i.ThenStatement, locals), i.ElseStatement is null ? null : LowerStatement(i.ElseStatement, locals))],
            BoundWhileStatement w => [new MirWhileStatement(LowerExpression(w.Condition), LowerStatement(w.Body, locals))],
            BoundForStatement f => [new MirForStatement(f.Initializer is null ? null : LowerStatement(f.Initializer, locals).Single(), f.Condition is null ? null : LowerExpression(f.Condition), f.Increment is null ? null : LowerExpression(f.Increment), LowerStatement(f.Body, locals))],
            BoundForOfStatement f => [new MirForOfStatement(new MirLocal(f.Variable.Name, ToMirType(f.Variable.Type), f.Variable.IsReadOnly), LowerExpression(f.Iterable), LowerStatement(f.Body, locals))],
            BoundBreakStatement => [new MirBreakStatement()],
            BoundContinueStatement => [new MirContinueStatement()],
            BoundYieldStatement y => [new MirYieldStatement(y.Expression is null ? null : LowerExpression(y.Expression), y.IsDelegating)],
            _ => []
        };
    }

    private static MirStatement LowerVariable(BoundVariableDeclaration v, Dictionary<string, MirLocal> locals)
    {
        var local = new MirLocal(v.Variable.Name, ToMirType(v.Variable.Type), v.Variable.IsReadOnly);
        locals.TryAdd(local.Name, local);
        return new MirVariableDeclarationStatement(local, LowerExpression(v.Initializer));
    }

    private static MirStatement LowerComponentState(BoundComponentStateDeclaration declaration, Dictionary<string, MirLocal> locals)
    {
        var local = new MirLocal(declaration.State.Name, ToMirType(declaration.State.Type), true);
        locals.TryAdd(local.Name, local);
        return new MirVariableDeclarationStatement(local, LowerExpression(declaration.Initializer));
    }

    private static MirStatement LowerResourceUsing(BoundResourceUsingDeclaration declaration, Dictionary<string, MirLocal> locals)
    {
        var local = new MirLocal(declaration.Variable.Name, ToMirType(declaration.Variable.Type), true);
        locals.TryAdd(local.Name, local);
        return new MirResourceUsingDeclarationStatement(local, LowerExpression(declaration.Initializer));
    }

    private static MirExpression LowerExpression(BoundExpression expression)
        => expression switch
        {
            BoundLiteralExpression l => new MirLiteralExpression(l.Value, ToMirType(l.Type)),
            BoundStaticExpression { EvaluatedExpression: not null } staticExpression => LowerExpression(staticExpression.EvaluatedExpression),
            BoundStaticExpression => throw new InvalidOperationException("Static expression reached MIR before post-static evaluation."),
            BoundVariableExpression v => new MirVariableExpression(v.Variable.Name, ToMirType(v.Type)),
            BoundAssignmentExpression a => new MirAssignmentExpression(a.Variable.Name, LowerExpression(a.Expression), ToMirType(a.Type)) { ReturnsPreviousValue = a.ReturnsPreviousValue },
            BoundUnaryExpression u => new MirUnaryExpression(OperatorName(u.OperatorKind), LowerExpression(u.Operand), ToMirType(u.Type)),
            BoundAwaitExpression a => new MirAwaitExpression(LowerExpression(a.Operand), ToMirType(a.Type)),
            BoundBinaryExpression b => new MirBinaryExpression(OperatorName(b.OperatorKind), LowerExpression(b.Left), LowerExpression(b.Right), ToMirType(b.Type)),
            BoundNumericConversionExpression conversion => new MirNumericConversionExpression(
                conversion.Kind switch
                {
                    BoundNumericConversionKind.StringFrom => MirNumericConversionKind.StringFrom,
                    BoundNumericConversionKind.IntToFloat => MirNumericConversionKind.IntToFloat,
                    BoundNumericConversionKind.IntFloor => MirNumericConversionKind.IntFloor,
                    BoundNumericConversionKind.IntCeil => MirNumericConversionKind.IntCeil,
                    BoundNumericConversionKind.IntRound => MirNumericConversionKind.IntRound,
                    BoundNumericConversionKind.IntTruncate => MirNumericConversionKind.IntTruncate,
                    _ => throw new InvalidOperationException("Unsupported numeric conversion."),
                },
                LowerExpression(conversion.Operand),
                ToMirType(conversion.Type)),
            BoundCallExpression c => new MirCallExpression(c.Function.EmissionName, c.Arguments.Select(LowerExpression).ToArray(), ToMirType(c.Type)) { NativeOperation = c.Function.NativeOperation },
            BoundFunctionReferenceExpression reference => new MirFunctionReferenceExpression(reference.Function.EmissionName, (MirCallableType)ToMirType(reference.Type)),
            BoundCallableConstructionExpression construction => new MirCallableConstructionExpression(
                construction.Code.EmissionName,
                construction.Captures.Select(LowerExpression).ToArray(),
                (MirCallableType)ToMirType(construction.CallableType)),
            BoundInvokeExpression invoke => new MirInvokeExpression(LowerExpression(invoke.Callee), invoke.Arguments.Select(LowerExpression).ToArray(), ToMirType(invoke.Type)),
            BoundEnumValueExpression e => new MirEnumValueExpression(e.Case.EnumType.EmissionName, e.Case.Name, e.Arguments.Select(LowerExpression).ToArray(), ToMirType(e.Type)),
            BoundMatchExpression m => new MirMatchExpression(LowerExpression(m.Scrutinee), m.Arms.Select(arm => new MirMatchArm(arm.Case.Name, arm.PayloadVariables.Select(v => new MirMatchPayloadBinding(v.Name, ToMirType(v.Type))).ToArray(), LowerExpression(arm.Expression))).ToArray(), ToMirType(m.Type)),
            BoundResultMatchExpression m => new MirResultMatchExpression(LowerExpression(m.Scrutinee), new MirResultBinding(m.OkVariable.Name, ToMirType(m.OkVariable.Type)), LowerExpression(m.OkExpression), new MirResultBinding(m.ErrVariable.Name, ToMirType(m.ErrVariable.Type)), LowerExpression(m.ErrExpression), ToMirType(m.Type)),
            BoundIfExpression i => new MirIfExpression(LowerExpression(i.Condition), LowerExpression(i.ThenExpression), LowerExpression(i.ElseExpression), ToMirType(i.Type)),
            BoundTsonEncodeExpression encode => new MirTsonEncodeExpression(
                LowerExpression(encode.Operand),
                new MirTsonEncodingPlanId(encode.Plan.Id),
                (MirResultType)ToMirType(encode.ResultType)),
            BoundTsonTransportExpression transport => new MirTsonTransportExpression(
                LowerExpression(transport.Operation),
                LowerExpression(transport.Request),
                new MirTsonEncodingPlanId(transport.RequestPlan.Id),
                new MirTsonEncodingPlanId(transport.ResponsePlan.Id),
                new MirTsonEncodingPlanId(transport.RemoteErrorPlan.Id),
                (MirAsyncType)ToMirType(transport.Type)),
            BoundNpmCallExpression npm => new MirNpmCallExpression(
                npm.Function.Name,
                npm.Function.PackageName,
                npm.Function.PackageVersion,
                npm.Function.ExportName,
                npm.Arguments.Select(LowerExpression).ToArray(),
                LowerExpression(npm.ArgumentTuple),
                new MirTsonEncodingPlanId(npm.RequestPlan.Id),
                new MirTsonEncodingPlanId(npm.ResponsePlan.Id),
                new MirTsonEncodingPlanId(npm.RemoteErrorPlan.Id),
                ToMirRecordFieldId(npm.ResponseValueField.Id),
                ToMirRecordFieldId(npm.RemoteErrorValueField.Id),
                (MirAsyncType)ToMirType(npm.Type)),
            BoundNpmDirectCallExpression npm => new MirNpmDirectCallExpression(
                npm.Function.Name,
                npm.Function.PackageName,
                npm.Function.PackageVersion,
                npm.Function.ExportName,
                npm.Arguments.Select(LowerExpression).ToArray(),
                ToMirType(npm.Type)),
            BoundNpmComponentValueExpression component => new MirNpmComponentExpression(
                component.Component.Name,
                component.Component.PackageName,
                component.Component.PackageVersion,
                component.Component.ExportName,
                null,
                ToMirType(component.Type)),
            BoundNpmComponentMemberExpression component => new MirNpmComponentExpression(
                component.Component.LocalBinding,
                component.Component.PackageName,
                component.Component.PackageVersion,
                component.Component.ExportName,
                component.Component.Name,
                ToMirType(component.Type)),
            BoundReactElementExpression element => new MirReactElementExpression(
                element.CreateElementBinding,
                LowerExpression(element.ElementType),
                element.IsIntrinsic,
                element.Properties.Select(property => new MirReactProperty(property.Name, LowerExpression(property.Value))).ToArray(),
                element.Children.Select(LowerExpression).ToArray(),
                ToMirType(element.Type)),
            BoundTextDocumentExpression document => new MirTextDocumentExpression(
                LowerTextDocument(document.Document.Document),
                document.Slots.Select(slot => new MirTextValueSlot(slot.SlotId, LowerExpression(slot.Expression))).ToArray(),
                ToMirType(document.Type)),
            BoundForeignComponentExpression foreign => LowerExpression(foreign.Payload),
            BoundReactRootRenderExpression render => new MirReactRootRenderExpression(
                LowerExpression(render.Root),
                LowerExpression(render.Node)),
            BoundReactRootUnmountExpression unmount => new MirReactRootUnmountExpression(LowerExpression(unmount.Root)),
            BoundJavaScriptHostCallExpression host => new MirJavaScriptHostCallExpression(
                host.Function.Name,
                host.Function.ModuleSpecifier,
                host.Function.ExportName,
                host.Arguments.Select(LowerExpression).ToArray(),
                ToMirType(host.Type)),
            BoundClrInvocationExpression invocation => new MirClrInvocationExpression(
                LowerClrMemberIdentity(invocation.Member, invocation.GenericArguments, invocation.Type),
                invocation.Receiver is null ? null : LowerExpression(invocation.Receiver),
                invocation.Arguments.Select(LowerExpression).ToArray(),
                ToMirType(invocation.Type)),
            BoundClrPropertyAccessExpression property => new MirClrPropertyAccessExpression(
                LowerClrMemberIdentity(property.Property, [], property.Type),
                property.Receiver is null ? null : LowerExpression(property.Receiver),
                ToMirType(property.Type)),
            BoundPropagateExpression p => new MirPropagateExpression(LowerExpression(p.Operand), LowerPropagationTarget(p.Target), ToMirType(p.Type)),
            BoundUnwrapExpression u => new MirUnwrapExpression(LowerExpression(u.Operand), ToMirType(u.Type)),
            BoundTryExceptExpression t => new MirTryExpression(
                new MirHandlerId(t.HandlerId.Value),
                LowerValueBlock(t.Protected),
                new MirTryBinding(t.HandlerBinding.Name, ToMirType(t.HandlerBinding.Type)),
                ToMirType(t.HandledErrorType),
                LowerValueBlock(t.Handler),
                ToMirType(t.Type)),
            BoundOkExpression ok => new MirOkExpression(LowerExpression(ok.Payload), (MirResultType)ToMirType(ok.Type)),
            BoundErrExpression err => new MirErrExpression(LowerExpression(err.Payload), (MirResultType)ToMirType(err.Type)),
            BoundUnitExpression => new MirUnitExpression(),
            BoundArrayExpression a => new MirArrayExpression(a.Elements.Select(LowerExpression).ToArray(), ToMirType(a.Type), a.Counts),
            BoundArrayLengthExpression length => new MirArrayLengthExpression(LowerExpression(length.Receiver)),
            BoundArrayElementAccessExpression access => new MirArrayElementAccessExpression(LowerExpression(access.Receiver), LowerExpression(access.Index), ToMirType(access.Type)),
            BoundArrayIterableExpression iterable => new MirArrayIterableExpression(LowerExpression(iterable.Receiver), (MirIterableType)ToMirType(iterable.Type)),
            BoundMutableArrayConstructionExpression construction => new MirMutableArrayConstructionExpression(LowerExpression(construction.Length), (MirMutableArrayType)ToMirType(construction.Type)),
            BoundMutableArrayLengthExpression length => new MirMutableArrayLengthExpression(LowerExpression(length.Receiver)),
            BoundMutableArrayElementAccessExpression access => new MirMutableArrayElementAccessExpression(LowerExpression(access.Receiver), LowerExpression(access.Index), ToMirType(access.Type)),
            BoundMutableArrayElementAssignmentExpression assignment => new MirMutableArrayElementAssignmentExpression(LowerExpression(assignment.Receiver), LowerExpression(assignment.Index), LowerExpression(assignment.Value), ToMirType(assignment.Type)),
            BoundMutableArrayIterableExpression iterable => new MirMutableArrayIterableExpression(LowerExpression(iterable.Receiver), (MirIterableType)ToMirType(iterable.Type)),
            BoundMutableArrayFreezeExpression freeze => new MirMutableArrayFreezeExpression(LowerExpression(freeze.Receiver), (MirArrayType)ToMirType(freeze.Type))
            {
                ReleasesStorage = freeze.ReleasesStorage,
            },
            BoundBatchExpression batch => new MirBatchExpression(
                LowerExpression(batch.Input),
                new MirLocal(batch.Item.Name, ToMirType(batch.Item.Type), true),
                LowerValueBlock(batch.Body),
                (MirArrayType)ToMirType(batch.Type)),
            BoundRecordConstructionExpression construction => new MirRecordConstructionExpression(
                ToMirRecordTypeId(construction.RecordType.Id),
                construction.Initializers.Select(LowerRecordFieldValue).ToArray(),
                (MirRecordType)ToMirType(construction.Type)),
            BoundRecordFieldAccessExpression access => new MirRecordFieldAccessExpression(
                LowerExpression(access.Receiver),
                ToMirRecordTypeId(access.RecordType.Id),
                ToMirRecordFieldId(access.Field.Id),
                ToMirType(access.Type)),
            BoundTableReferenceExpression table => new MirTableReferenceExpression(new MirTableId(table.TableType.Id.ToString()), ToMirType(table.Type)),
            BoundTableColumnAccessExpression access => new MirTableColumnAccessExpression(LowerExpression(access.Receiver), new MirTableId(access.TableType.Id.ToString()), new MirTableColumnId(access.Column.Id.ToString()), ToMirType(access.Type)),
            BoundTableRowAccessExpression access => new MirTableRowAccessExpression(LowerExpression(access.Receiver), LowerExpression(access.Index), new MirTableId(access.TableType.Id.ToString()), ToMirType(access.Type)),
            BoundColumnElementAccessExpression access => new MirColumnElementAccessExpression(LowerExpression(access.Receiver), LowerExpression(access.Index), ToMirType(access.Type)),
            BoundTableRowFieldAccessExpression access => new MirTableRowFieldAccessExpression(LowerExpression(access.Receiver), access.RowType.TableId + ".row", access.Field.Id.ToString(), ToMirType(access.Type)),
            BoundTableRowsExpression rows => new MirTableRowsExpression(
                LowerExpression(rows.Table),
                new MirTableId(rows.TableType.Id.ToString()),
                new MirIterableType(ToMirType(rows.TableType.RowType))),
            BoundTableRecalculationExpression recalculation => new MirTableRecalculationExpression(
                new MirTableId(recalculation.TableType.Id.ToString()),
                recalculation.Inputs.Select(input => new MirTableRecalculationInput(
                    new MirTableId(input.TableType.Id.ToString()), LowerExpression(input.Value))).ToArray(),
                recalculation.Steps.Select(step => new MirTableRecalculationStep(
                    new MirTableId(step.TableType.Id.ToString()),
                    step.Inputs.Select(input => new MirTableId(input.Id.ToString())).ToArray())).ToArray(),
                (MirTableType)ToMirType(recalculation.TableType),
                recalculation.CheckedResult is null ? null : (MirResultType)ToMirType(recalculation.CheckedResult)),
            BoundTableWhereExpression where => new MirTableWhereExpression(
                LowerExpression(where.Source),
                new MirTableId(where.TableType.Id.ToString()),
                where.Predicates.Select(LowerExpression).ToArray(),
                new MirIterableType(ToMirType(where.TableType.RowType))),
            BoundTableSelectExpression select => new MirTableSelectExpression(
                LowerExpression(select.Source),
                new MirTableId(select.TableType.Id.ToString()),
                LowerExpression(select.Projector),
                (MirArrayType)ToMirType(select.Type)),
            BoundTableSummaryExpression summary => new MirTableSummaryExpression(
                LowerExpression(summary.Source),
                new MirTableId(summary.TableType.Id.ToString()),
                new MirRecordTypeId(summary.RecordType.Id.ToString()),
                ToMirType(summary.RecordType),
                summary.GroupKeys.Select(key => new MirTableSummaryKey(new MirTableColumnId(key.Id.ToString()), ToMirType(key.Type))).ToArray(),
                summary.Fields.Select(field => new MirTableSummaryField(
                    new MirRecordFieldId(field.Field.Id.ToString()),
                    field.Input is null ? null : new MirTableColumnId(field.Input.Id.ToString()),
                    field.Aggregate is null ? null : (MirTableAggregateKind)field.Aggregate,
                    ToMirType(field.Field.Type),
                    field.Provenance.Inputs,
                    field.Provenance.Relationships)).ToArray(),
                summary.IsGrouped,
                ToMirType(summary.Type)),
            BoundTableAggregateExpression aggregate => new MirTableAggregateExpression(
                LowerExpression(aggregate.Receiver),
                new MirTableId(aggregate.TableType.Id.ToString()),
                new MirTableColumnId(aggregate.Column.Id.ToString()),
                (MirTableAggregateKind)aggregate.Kind,
                ToMirType(aggregate.Type)),
            BoundTableChangesExpression changes => new MirTableChangesExpression(
                LowerExpression(changes.Source), new MirRecordTypeId(changes.Record.Id.ToString()),
                changes.Fields.Select(field => new MirTableChangeField(new MirRecordFieldId(field.Id.ToString()), new MirTableId(((TableTypeSymbol)field.Type).Id.ToString()))).ToArray(),
                changes.Operations.Select(operation => new MirTableChangeOperation(
                    new MirRecordFieldId(operation.Field.Id.ToString()), new MirTableId(operation.Table.Id.ToString()), operation.Insert,
                    operation.Row is null ? null : LowerExpression(operation.Row),
                    operation.Values.Select(value => new MirTableCellReplacement(new MirTableColumnId(value.Column.Id.ToString()), LowerExpression(value.Value))).ToArray())).ToArray(),
                (MirResultType)ToMirType(changes.Type)),
            BoundTableWithRowExpression update => new MirTableWithRowExpression(
                LowerExpression(update.Source), new MirTableId(update.TableType.Id.ToString()),
                new MirTableColumnId(update.KeyColumn.Id.ToString()), LowerExpression(update.Key),
                update.Replacements.Select(field => new MirTableCellReplacement(new MirTableColumnId(field.Column.Id.ToString()), LowerExpression(field.Value))).ToArray(),
                (MirResultType)ToMirType(update.Type)),
            BoundTableWithExpression withExpression => new MirTableWithExpression(
                LowerExpression(withExpression.Source),
                new MirTableId(withExpression.TableType.Id.ToString()),
                withExpression.Replacements
                    .Select(replacement => new MirTableColumnReplacement(
                        new MirTableColumnId(replacement.Column.Id.ToString()),
                        (MirArrayExpression)LowerExpression(replacement.Value)))
                    .ToArray(),
                ToMirType(withExpression.Type)),
            BoundRecordWithExpression withExpression => new MirRecordWithExpression(
                LowerExpression(withExpression.Source),
                ToMirRecordTypeId(withExpression.RecordType.Id),
                withExpression.Replacements.Select(LowerRecordFieldValue).ToArray(),
                (MirRecordType)ToMirType(withExpression.Type)),
            _ => new MirLiteralExpression("<error>", new MirNamedType("error"))
        };

    private static MirRecordFieldValue LowerRecordFieldValue(BoundRecordFieldInitializer initializer)
        => new(ToMirRecordFieldId(initializer.Field.Id), LowerExpression(initializer.Value));

    private static MirValueBlock LowerValueBlock(BoundValueBlock block)
    {
        var locals = new Dictionary<string, MirLocal>(StringComparer.Ordinal);
        return new MirValueBlock(LowerStatements(block.PrefixStatements, locals), LowerExpression(block.ValueExpression));
    }

    private static MirPropagationTarget LowerPropagationTarget(BoundPropagationTarget target)
        => target switch
        {
            BoundPropagationTarget.FunctionReturn => new MirPropagationTarget.FunctionReturn(),
            BoundPropagationTarget.LexicalExcept lexical => new MirPropagationTarget.LexicalExcept(new MirHandlerId(lexical.HandlerId.Value)),
            _ => throw new InvalidOperationException($"Unsupported propagation target {target.GetType().Name}.")
        };

    private static MirTextNode LowerTextDocument(DocumentMir document)
        => new("Document", [], document.Blocks.Select(block => new MirTextChild(LowerTextBlock(block))).ToArray());

    private static MirTextNode LowerTextBlock(DocumentBlockMir block)
    {
        var attributes = new List<MirTextAttribute>();
        if (!string.IsNullOrWhiteSpace(block.Metadata.Role)) attributes.Add(new MirTextAttribute("role", block.Metadata.Role!));
        return block switch
        {
            HeadingMir heading => new MirTextNode("Heading", [new MirTextAttribute("level", heading.Level.ToString(System.Globalization.CultureInfo.InvariantCulture)), .. attributes], LowerTextInlines(heading.Inlines)),
            ParagraphMir paragraph => new MirTextNode("Paragraph", attributes, LowerTextInlines(paragraph.Inlines)),
            QuoteMir quote => new MirTextNode("Quote", attributes, LowerTextInlines(quote.Inlines)),
            CalloutMir callout => new MirTextNode("Callout", attributes, LowerTextInlines(callout.Inlines)),
            CodeBlockMir code => new MirTextNode("CodeBlock", code.Language is null ? attributes : [new MirTextAttribute("language", code.Language), .. attributes], [new MirTextRun(code.Text)]),
            BreakMir => new MirTextNode("Break", attributes, []),
            ThematicBreakMir => new MirTextNode("ThematicBreak", attributes, []),
            ListMir list => new MirTextNode("List", [new MirTextAttribute("kind", list.Kind.ToString()), .. attributes], list.Items.Select(item => new MirTextChild(LowerTextItem(item))).ToArray()),
            _ => throw new InvalidOperationException($"Unsupported canonical text block '{block.GetType().Name}'."),
        };
    }

    private static MirTextNode LowerTextItem(ListItemMir item)
    {
        var children = new List<MirTextContent>();
        children.AddRange(LowerTextInlines(item.Inlines));
        children.AddRange(item.ChildBlocks.Select(block => new MirTextChild(LowerTextBlock(block))));
        return new MirTextNode("Item", [], children);
    }

    private static IReadOnlyList<MirTextContent> LowerTextInlines(IReadOnlyList<DocumentInlineMir> inlines)
        => inlines.Select(LowerTextInline).ToArray();

    private static MirTextContent LowerTextInline(DocumentInlineMir inline) => inline switch
    {
        TextMir text => new MirTextRun(text.Text),
        EmbeddedValueMir value => new MirTextSlot(value.SlotId),
        CodeSpanMir code => new MirTextChild(new MirTextNode("InlineCode", [], [new MirTextRun(code.Text)])),
        StrongMir strong => new MirTextChild(new MirTextNode("Strong", [], LowerTextInlines(strong.Children))),
        EmphasisMir emphasis => new MirTextChild(new MirTextNode("Emphasis", [], LowerTextInlines(emphasis.Children))),
        LinkMir link => new MirTextChild(new MirTextNode("Link", [new MirTextAttribute("target", link.Target)], LowerTextInlines(link.Label))),
        _ => throw new InvalidOperationException($"Unsupported canonical text inline '{inline.GetType().Name}'."),
    };

    private static MirType ToMirType(TypeSymbol type) => type switch
    {
        ArrayTypeSymbol array => new MirArrayType(ToMirType(array.ElementType)),
        SpanTypeSymbol span => new MirArrayType(ToMirType(span.ElementType)),
        MutableArrayTypeSymbol array => new MirMutableArrayType(ToMirType(array.ElementType), array.IsGrowable),
        MapTypeSymbol map => new MirMapType(ToMirType(map.KeyType), ToMirType(map.ValueType), map.IsMutable),
        SetTypeSymbol set => new MirSetType(ToMirType(set.ElementType), set.IsMutable),
        AsyncTypeSymbol async => new MirAsyncType(ToMirType(async.EventualType)),
        IterableTypeSymbol iterable => new MirIterableType(ToMirType(iterable.ElementType)),
        TableRowsTypeSymbol rows => new MirIterableType(ToMirType(rows.TableType.RowType)),
        ResultTypeSymbol result => new MirResultType(ToMirType(result.SuccessType), ToMirType(result.ErrorType)),
        CallableTypeSymbol callable => new MirCallableType(callable.Parameters.Select(parameter => new MirCallableParameter(parameter.Name, ToMirType(parameter.Type))).ToArray(), ToMirType(callable.ReturnType)),
        RecordTypeSymbol record => new MirRecordType(ToMirRecordTypeId(record.Id), record.EmissionName),
        EnumTypeSymbol @enum => new MirNamedType(@enum.EmissionName),
        ClrTypeSymbol clr => LowerClrType(clr.RuntimeType),
        TableTypeSymbol table => new MirTableType(new MirTableId(table.Id.ToString()), table.Name),
        TableRowTypeSymbol row => new MirTableRowType(row.TableId + ".row", row.Name),
        ColumnTypeSymbol column => new MirColumnType(ToMirType(column.ElementType)),
        _ when type == PrimitiveTypeSymbol.CsrBatch => new MirNamedType(MirNativeOperations.CsrBatchType),
        _ => new MirNamedType(type.Name)
    };

    private static MirClrMemberIdentity LowerClrMemberIdentity(System.Reflection.MethodBase member, IReadOnlyList<TypeSymbol> genericArguments, TypeSymbol resultType)
    {
        Type declaringType = member.DeclaringType ?? throw new InvalidOperationException("CLR member has no declaring type.");
        return new MirClrMemberIdentity(
            declaringType.Assembly.FullName ?? declaringType.Assembly.GetName().Name ?? "<unknown>",
            declaringType.Namespace ?? string.Empty,
            declaringType.FullName?.Replace('+', '.') ?? declaringType.Name,
            member is System.Reflection.ConstructorInfo ? ".ctor" : member.Name,
            member.IsStatic,
            member is System.Reflection.ConstructorInfo,
            member.GetParameters().Select(parameter => ToMirTypeFromRuntimeType(parameter.ParameterType)).ToArray(),
            ToMirType(resultType),
            genericArguments.Select(ToMirType).ToArray())
        {
            DeclaringTypeIdentity = LowerClrType(declaringType),
            IsIndexerGetter = declaringType.GetProperties().Any(property => property.GetIndexParameters().Length > 0 && property.GetMethod == member),
            IsIndexerSetter = declaringType.GetProperties().Any(property => property.GetIndexParameters().Length > 0 && property.SetMethod == member),
        };
    }

    private static MirClrMemberIdentity LowerClrMemberIdentity(System.Reflection.PropertyInfo property, IReadOnlyList<TypeSymbol> genericArguments, TypeSymbol resultType)
    {
        Type declaringType = property.DeclaringType ?? throw new InvalidOperationException("CLR property has no declaring type.");
        return new MirClrMemberIdentity(
            declaringType.Assembly.FullName ?? declaringType.Assembly.GetName().Name ?? "<unknown>",
            declaringType.Namespace ?? string.Empty,
            declaringType.FullName?.Replace('+', '.') ?? declaringType.Name,
            property.Name,
            property.GetMethod?.IsStatic == true,
            false,
            [],
            ToMirType(resultType),
            genericArguments.Select(ToMirType).ToArray()) { DeclaringTypeIdentity = LowerClrType(declaringType) };
    }

    private static MirType ToMirTypeFromRuntimeType(Type type)
    {
        if (type == typeof(void)) return new MirNamedType("void");
        if (type == typeof(string)) return new MirNamedType("string");
        if (type == typeof(bool)) return new MirNamedType("boolean");
        if (type == typeof(int)) return new MirNamedType("int");
        if (type == typeof(long)) return new MirNamedType("long");
        if (type == typeof(double)) return new MirNamedType("float");
        if (type.IsArray && type.GetArrayRank() == 1) return new MirArrayType(ToMirTypeFromRuntimeType(type.GetElementType()!));
        return LowerClrType(type);
    }

    private static MirClrType LowerClrType(Type type)
    {
        Type definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        return new MirClrType(type.Assembly.FullName ?? type.Assembly.GetName().Name ?? "<unknown>",
            type.Namespace ?? string.Empty, definition.FullName?.Replace('+', '.') ?? definition.Name)
        {
            TypeArguments = type.IsGenericType ? type.GetGenericArguments().Select(ToMirTypeFromRuntimeType).ToArray() : [],
        };
    }

    private static MirRecordTypeId ToMirRecordTypeId(RecordTypeId id) => new(id.ToString());

    private static MirRecordFieldId ToMirRecordFieldId(RecordFieldId id) => new(id.ToString());

    private static string OperatorName(SyntaxKind kind) => kind switch
    {
        SyntaxKind.AmpersandToken => "&",
        SyntaxKind.PipeToken => "|",
        SyntaxKind.CaretToken => "^",
        SyntaxKind.ShiftLeftToken => "<<",
        SyntaxKind.ShiftRightToken => ">>",
        SyntaxKind.PlusToken => "+",
        SyntaxKind.MinusToken => "-",
        SyntaxKind.StarToken => "*",
        SyntaxKind.SlashToken => "/",
        SyntaxKind.PercentToken => "%",
        SyntaxKind.BangToken => "!",
        SyntaxKind.LessToken => "<",
        SyntaxKind.LessOrEqualsToken => "<=",
        SyntaxKind.GreaterToken => ">",
        SyntaxKind.GreaterOrEqualsToken => ">=",
        SyntaxKind.EqualsEqualsToken => "==",
        SyntaxKind.BangEqualsToken => "!=",
        SyntaxKind.EqualsEqualsEqualsToken => "===",
        SyntaxKind.BangEqualsEqualsToken => "!==",
        SyntaxKind.AmpersandAmpersandToken => "&&",
        SyntaxKind.PipePipeToken => "||",
        _ => kind.ToString()
    };
}
