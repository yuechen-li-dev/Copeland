namespace Copeland.TS.Mir;

/// <summary>Runs a simple, non-escaping execution flow in the caller's typed locals.</summary>
public static class MirLocalFlowLowering
{
    private static readonly MirNamedType Int = new("int");
    private static readonly MirNamedType Boolean = new("boolean");

    public static MirProgram Apply(MirProgram program)
    {
        if (program.Flows.Count == 0) return program;

        var functions = program.Functions.ToDictionary(function => function.Name, StringComparer.Ordinal);
        var records = program.Records.ToDictionary(record => record.Id);
        var shapes = new Dictionary<MirRecordTypeId, FlowShape>();
        foreach (MirFlowDefinition flow in program.Flows)
        {
            if (FindShape(flow, functions, records) is { } shape)
            {
                shapes.TryAdd(shape.FrameId, shape);
            }
        }
        if (shapes.Count == 0) return program;

        var reserved = new HashSet<string>(functions.Keys, StringComparer.Ordinal);
        reserved.UnionWith(program.ModuleValues.Select(value => value.Name));
        reserved.UnionWith(program.NpmImports.Select(import => import.LocalBinding));
        reserved.UnionWith(program.JavaScriptHostImports.Select(import => import.LocalBinding));
        reserved.UnionWith(program.PackageImports.Select(import => import.LocalBinding));
        var flowFunctions = program.Flows.SelectMany(flow => flow.Execution?.Functions ?? [])
            .Select(function => function.Name).ToHashSet(StringComparer.Ordinal);
        var enums = program.Enums.Select(enumeration => enumeration.Name).ToHashSet(StringComparer.Ordinal);
        var scalarHelpers = program.Functions.Where(function => IsScalarHelper(function, enums))
            .Select(function => function.Name).ToHashSet(StringComparer.Ordinal);

        bool changed = false;
        var rewritten = new List<MirFunction>(program.Functions.Count);
        foreach (MirFunction function in program.Functions)
        {
            MirFunction result = function;
            if (IsSynchronous(function) && HasUniqueBindings(function) && !flowFunctions.Contains(function.Name))
            {
                foreach (MirLocal local in function.Locals)
                {
                    if (!local.IsReadOnly && local.Type is MirRecordType type
                        && shapes.TryGetValue(type.RecordTypeId, out FlowShape? shape))
                    {
                        result = new LocalFlow(result, local, shape, reserved, scalarHelpers).Lower();
                    }
                }
            }
            changed |= !ReferenceEquals(result, function);
            rewritten.Add(result);
        }

        if (!changed) return program;
        return new MirProgram(
            program.Enums, program.Records, program.Tables, program.TsonEncodingPlans,
            program.NpmImports, rewritten, program.CSharpUsings, program.CSharpSourcePath,
            program.Flows, program.JavaScriptHostImports, program.PackageImports, program.ExecutableArtifacts)
        {
            ModuleValues = program.ModuleValues,
            PresentationAdapter = program.PresentationAdapter,
        };
    }

    private static bool IsSynchronous(MirFunction function)
        => !function.IsAsync && !function.IsGenerator && !function.IsRemote
            && function.ComponentState is null && function.SuspensionAutomaton is null;

    private static bool IsScalarHelper(MirFunction function, HashSet<string> enums)
    {
        // A leaf decoder can move with a state body when it only reads scalar
        // arguments and has no way to access caller state or invoke host code.
        bool IsValueType(MirType type) => type is MirNamedType named
            && (named.Identifier is "int" or "number" or "float" or "boolean" or "string"
                || enums.Contains(named.Identifier));

        if (!IsSynchronous(function) || !IsValueType(function.ReturnType)
            || !function.Parameters.All(parameter => IsValueType(parameter.Type)))
        {
            return false;
        }

        var parameters = function.Parameters.Select(parameter => parameter.Name).ToHashSet(StringComparer.Ordinal);
        bool IsValue(MirExpression value) => IsValueType(value.Type) && value switch
        {
            MirLiteralExpression => true,
            MirVariableExpression variable => parameters.Contains(variable.Name),
            MirUnaryExpression unary => IsValue(unary.Operand),
            MirBinaryExpression binary => IsValue(binary.Left) && IsValue(binary.Right),
            MirNumericConversionExpression conversion => IsValue(conversion.Operand),
            MirEnumValueExpression enumeration => enumeration.Arguments.All(IsValue),
            _ => false,
        };
        bool IsStatement(MirStatement statement) => statement switch
        {
            MirReturnStatement { Expression: { } value } => IsValue(value),
            MirIfStatement conditional => IsValue(conditional.Condition)
                && conditional.ThenStatements.All(IsStatement)
                && (conditional.ElseStatements is null || conditional.ElseStatements.All(IsStatement)),
            _ => false,
        };

        return function.Body.All(IsStatement);
    }

    private static bool HasUniqueBindings(MirFunction function)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        return function.Parameters.All(parameter => names.Add(parameter.Name))
            && function.Locals.All(local => names.Add(local.Name));
    }

    private sealed record FlowShape(
        MirRecordTypeId FrameId, MirRecordTypeId BoardId,
        MirRecordFieldId StateField, MirRecordFieldId BoardField, MirRecordFieldId OutcomeField,
        string StateEnum, string OutcomeEnum, MirFunction Start, MirFunction Step,
        MirRecordConstructionExpression InitialBoard, int InitialState,
        IReadOnlyList<(MirRecordFieldId Field, int Argument)> StoredParameters,
        IReadOnlyList<MirFunction> Handlers, IReadOnlyDictionary<string, int> Tags);

    private static FlowShape? FindShape(
        MirFlowDefinition flow, IReadOnlyDictionary<string, MirFunction> functions,
        IReadOnlyDictionary<MirRecordTypeId, MirRecordDefinition> records)
    {
        // The ordinary snapshot path handles terminal results, composed flows, and larger dispatches.
        if (flow.Execution is not { } plan || plan.States.Count is < 1 or > 8
            || plan.States.Any(state => state.EntryParameters.Count != 0
                || state.Controls.Any(control => control.Kind is not ("transition" or "yield")))
            || !functions.TryGetValue(plan.StartFunction, out MirFunction? start)
            || !functions.TryGetValue(plan.StepFunction, out MirFunction? step)
            || !IsSynchronous(start) || !IsSynchronous(step)
            || !records.TryGetValue(plan.FrameType.RecordTypeId, out MirRecordDefinition? frame)
            || !records.TryGetValue(flow.BoardType.RecordTypeId, out MirRecordDefinition? board)
            || frame.IsClass || board.IsClass || board.Fields.Count > 8
            || board.Fields.Any(field => field.Type is not MirNamedType { Identifier: "int" or "number" or "float" or "boolean" or "string" })
            || start.Body is not [MirReturnStatement { Expression: MirRecordConstructionExpression initial }]
            || step.Parameters is not [var stepFrame]
            || step.Body is not
                [
                    MirIfStatement {
                        Condition: MirMatchExpression status,
                        ThenStatements: [MirReturnStatement { Expression: MirVariableExpression returned }],
                        ElseStatements: null },
                    MirReturnStatement { Expression: MirMatchExpression dispatch }
                ]
            || returned.Name != stepFrame.Name
            || status.Scrutinee is not MirRecordFieldAccessExpression { Receiver: MirVariableExpression statusFrame } outcome
            || statusFrame.Name != stepFrame.Name || outcome.RecordTypeId != frame.Id
            || dispatch.Scrutinee is not MirRecordFieldAccessExpression { Receiver: MirVariableExpression dispatchFrame } stateField
            || dispatchFrame.Name != stepFrame.Name || stateField.RecordTypeId != frame.Id
            || !Continues(status, "Active") || !Continues(status, "Yielded")
            || initial.RecordTypeId != frame.Id
            || initial.Initializers.FirstOrDefault(field => field.FieldId == stateField.FieldId)?.Value
                is not MirEnumValueExpression { Arguments.Count: 0 } initialState
            || initial.Initializers.FirstOrDefault(field => field.FieldId == outcome.FieldId)?.Value
                is not MirEnumValueExpression { CaseName: "Active", Arguments.Count: 0 } initialOutcome)
        {
            return null;
        }

        MirRecordFieldDefinition? boardField = frame.Fields.FirstOrDefault(field => field.Name == "board");
        if (boardField?.Type is not MirRecordType boardType || boardType.RecordTypeId != board.Id
            || initial.Initializers.FirstOrDefault(field => field.FieldId == boardField.Id)?.Value
                is not MirRecordConstructionExpression initialBoard || initialBoard.RecordTypeId != board.Id)
        {
            return null;
        }

        var stored = new List<(MirRecordFieldId, int)>();
        foreach (MirRecordFieldValue field in initial.Initializers)
        {
            if (field.FieldId == stateField.FieldId || field.FieldId == boardField.Id || field.FieldId == outcome.FieldId)
            {
                continue;
            }

            if (field.Value is not MirVariableExpression variable) return null;
            int argument = -1;
            for (int index = 0; index < start.Parameters.Count; index++)
            {
                if (start.Parameters[index].Name == variable.Name) argument = index;
            }
            if (argument < 0) return null;
            stored.Add((field.FieldId, argument));
        }

        var handlers = new List<MirFunction>();
        var tags = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (MirMatchArm arm in dispatch.Arms)
        {
            var state = plan.States.FirstOrDefault(state => state.Name == arm.CaseName);
            if (state is null || arm.PayloadBindings.Count != 0
                || arm.Expression is not MirCallExpression { NativeOperation: null, Arguments: [MirVariableExpression receiver] } call
                || receiver.Name != stepFrame.Name || call.FunctionName != state.BodyFunction
                || !functions.TryGetValue(call.FunctionName, out MirFunction? handler)
                || handler.Parameters.Count != 1 || !IsSynchronous(handler) || !HasUniqueBindings(handler)
                || !tags.TryAdd(arm.CaseName, handlers.Count))
            {
                return null;
            }
            handlers.Add(handler);
        }
        if (handlers.Count != plan.States.Count || !tags.TryGetValue(initialState.CaseName, out int tag)) return null;

        return new(frame.Id, board.Id, stateField.FieldId, boardField.Id, outcome.FieldId,
            initialState.EnumName, initialOutcome.EnumName, start, step, initialBoard, tag, stored, handlers, tags);
    }

    private static bool Continues(MirMatchExpression status, string name)
        => status.Arms.Any(arm => arm.CaseName == name && arm.PayloadBindings.Count == 0
            && arm.Expression is MirLiteralExpression { Value: false });

    private sealed class LocalFlow(MirFunction function, MirLocal frame, FlowShape shape,
        HashSet<string> reserved, HashSet<string> scalarHelpers)
    {
        private readonly FlowShape _shape = shape;
        private readonly HashSet<string> _names = new(
            reserved.Concat(function.Parameters.Select(p => p.Name)).Concat(function.Locals.Select(l => l.Name)),
            StringComparer.Ordinal);
        private readonly List<MirLocal> _locals = [];
        private readonly Dictionary<MirRecordFieldId, MirLocal> _board = [];
        private readonly Dictionary<MirRecordFieldId, MirLocal> _parameters = [];
        private MirLocal _state = null!;
        private bool _started;
        private bool _stepped;
        private bool _unsupported;
        private int _sequence;

        private bool CanMoveCall(MirCallExpression call) => call.NativeOperation switch
        {
            MirNativeOperation.MatchCase or MirNativeOperation.MatchPayload => MirNativeOperations.IsValid(call),
            null => scalarHelpers.Contains(call.FunctionName)
                && !function.Parameters.Any(parameter => parameter.Name == call.FunctionName)
                && !function.Locals.Any(local => local.Name == call.FunctionName),
            _ => false,
        };

        public MirFunction Lower()
        {
            IReadOnlyList<MirStatement> body = RewriteCaller(function.Body);
            if (_unsupported || !_started || !_stepped) return function;
            return new MirFunction(function.Name, function.Parameters, function.ReturnType,
                function.Locals.Where(local => local != frame).Concat(_locals).ToArray(), body);
        }

        private MirLocal Local(MirType type, bool readOnly)
        {
            string name;
            do
            {
                name = "__flow_local_" + _sequence++;
            } while (!_names.Add(name));

            var local = new MirLocal(name, type, readOnly);
            _locals.Add(local);
            return local;
        }

        private static MirVariableExpression Read(MirLocal local) => new(local.Name, local.Type);

        private static MirExpressionStatement Write(MirLocal local, MirExpression value)
            => new(new MirAssignmentExpression(local.Name, value, local.Type));

        private IReadOnlyList<MirStatement> RewriteCaller(IReadOnlyList<MirStatement> body, bool inLoop = false)
        {
            var rewritten = new List<MirStatement>();
            foreach (MirStatement statement in body)
            {
                switch (statement)
                {
                    case MirVariableDeclarationStatement declaration when declaration.Local == frame:
                        if (_started || declaration.Initializer is not MirCallExpression { NativeOperation: null } start
                            || start.FunctionName != _shape.Start.Name || start.Arguments.Count != _shape.Start.Parameters.Count)
                        {
                            return Reject(body);
                        }
                        rewritten.AddRange(Start(start));
                        break;
                    case MirExpressionStatement { Expression: MirAssignmentExpression { ReturnsPreviousValue: false } assignment }
                        when assignment.Name == frame.Name:
                        if (!_started || !inLoop || _stepped || assignment.Expression is not MirCallExpression
                            { NativeOperation: null, Arguments: [MirVariableExpression argument] } step
                            || step.FunctionName != _shape.Step.Name || argument.Name != frame.Name)
                        {
                            return Reject(body);
                        }
                        rewritten.Add(Step());
                        _stepped = true;
                        break;
                    case MirIfStatement conditional:
                        rewritten.Add(conditional with
                        {
                            Condition = CallerExpression(conditional.Condition),
                            ThenStatements = RewriteCaller(conditional.ThenStatements, inLoop),
                            ElseStatements = conditional.ElseStatements is null ? null : RewriteCaller(conditional.ElseStatements, inLoop),
                        });
                        break;
                    case MirForStatement loop:
                        rewritten.Add(loop with
                        {
                            Initializer = loop.Initializer is null ? null : RewriteLeaf(loop.Initializer),
                            Condition = loop.Condition is null ? null : CallerExpression(loop.Condition),
                            Increment = loop.Increment is null ? null : CallerExpression(loop.Increment),
                            BodyStatements = RewriteCaller(loop.BodyStatements, inLoop: true),
                        });
                        break;
                    case MirWhileStatement loop:
                        rewritten.Add(loop with
                        {
                            Condition = CallerExpression(loop.Condition),
                            BodyStatements = RewriteCaller(loop.BodyStatements, inLoop: true),
                        });
                        break;
                    case MirForOfStatement loop:
                        if (loop.Local.Name == frame.Name) return Reject(body);
                        rewritten.Add(loop with
                        {
                            Iterable = CallerExpression(loop.Iterable),
                            BodyStatements = RewriteCaller(loop.BodyStatements, inLoop: true),
                        });
                        break;
                    default:
                        rewritten.Add(RewriteLeaf(statement));
                        break;
                }
                if (_unsupported) return body;
            }
            return rewritten;
        }

        private MirStatement RewriteLeaf(MirStatement statement) => statement switch
        {
            MirVariableDeclarationStatement local when local.Local.Name == frame.Name => Reject(statement),
            MirVariableDeclarationStatement local => local with { Initializer = CallerExpression(local.Initializer) },
            MirExpressionStatement expression => expression with { Expression = CallerExpression(expression.Expression) },
            MirReturnStatement { Expression: not null } returned => returned with { Expression = CallerExpression(returned.Expression) },
            MirReturnStatement or MirBreakStatement or MirContinueStatement => statement,
            _ => Reject(statement),
        };

        private IEnumerable<MirStatement> Start(MirCallExpression start)
        {
            var arguments = new MirLocal[start.Arguments.Count];
            var names = new Dictionary<string, MirLocal>(StringComparer.Ordinal);
            for (int index = 0; index < arguments.Length; index++)
            {
                MirParameter parameter = _shape.Start.Parameters[index];
                MirLocal local = arguments[index] = Local(parameter.Type, readOnly: true);
                names.Add(parameter.Name, local);
                yield return new MirVariableDeclarationStatement(local, CallerExpression(start.Arguments[index]));
            }
            foreach (var (field, argument) in _shape.StoredParameters)
            {
                _parameters.Add(field, arguments[argument]);
            }
            _state = Local(Int, readOnly: false);
            yield return new MirVariableDeclarationStatement(_state, new MirLiteralExpression(_shape.InitialState, Int));
            foreach (MirRecordFieldValue field in _shape.InitialBoard.Initializers)
            {
                MirLocal local = Local(field.Value.Type, readOnly: false);
                _board.Add(field.FieldId, local);
                yield return new MirVariableDeclarationStatement(local, Expression(field.Value,
                    expression => expression is MirVariableExpression variable
                        ? names.TryGetValue(variable.Name, out MirLocal? value) ? Read(value) : Reject(expression)
                        : null, allowCalls: false));
            }
            _started = true;
        }

        private MirIfStatement Step()
        {
            // Start and every accepted state exit produce one of these tags. The last arm
            // is therefore exhaustive. No terminal outcome or snapshot can reach this site.
            IReadOnlyList<MirStatement>? next = null;
            for (int index = _shape.Handlers.Count - 1; index >= 0; index--)
            {
                var handler = new StateBody(this, _shape.Handlers[index]);
                var body = handler.Rewrite();
                if (next is null && index != 0)
                {
                    next = body;
                    continue;
                }
                MirExpression condition = next is null
                    ? new MirLiteralExpression(true, Boolean)
                    : new MirBinaryExpression("==", Read(_state), new MirLiteralExpression(index, Int), Boolean);
                var branch = new MirIfStatement(condition, body, next);
                if (index == 0) return branch;
                next = [branch];
            }
            throw new InvalidOperationException("An execution flow must have a state.");
        }

        private MirExpression CallerExpression(MirExpression expression)
            => Expression(expression, item =>
            {
                if (item is MirRecordFieldAccessExpression { Receiver: MirRecordFieldAccessExpression
                        { Receiver: MirVariableExpression owner } board } access
                    && owner.Name == frame.Name && board.RecordTypeId == _shape.FrameId
                    && board.FieldId == _shape.BoardField && access.RecordTypeId == _shape.BoardId
                    && _board.TryGetValue(access.FieldId, out MirLocal? local))
                {
                    return Read(local);
                }
                if (item is MirVariableExpression variable && variable.Name == frame.Name
                    || item is MirAssignmentExpression assignment && assignment.Name == frame.Name)
                {
                    return Reject(item);
                }
                return null;
            });

        private T Reject<T>(T original)
        {
            _unsupported = true;
            return original;
        }

        private MirExpression Expression(MirExpression expression, Func<MirExpression, MirExpression?> substitute, bool allowCalls = true)
        {
            MirExpression Rewrite(MirExpression value) => Expression(value, substitute, allowCalls);
            if (substitute(expression) is { } rewritten) return rewritten;

            return expression switch
            {
                MirLiteralExpression or MirVariableExpression or MirUnitExpression => expression,
                MirAssignmentExpression value => value with { Expression = Rewrite(value.Expression) },
                MirUnaryExpression value => value with { Operand = Rewrite(value.Operand) },
                MirBinaryExpression value => value with { Left = Rewrite(value.Left), Right = Rewrite(value.Right) },
                MirNumericConversionExpression value => value with { Operand = Rewrite(value.Operand) },
                MirCallExpression value when allowCalls => value with { Arguments = value.Arguments.Select(Rewrite).ToArray() },
                MirRecordFieldAccessExpression value => value with { Receiver = Rewrite(value.Receiver) },
                MirRecordConstructionExpression value => value with { Initializers = RewriteFields(value.Initializers, Rewrite) },
                MirRecordWithExpression value => value with
                {
                    Source = Rewrite(value.Source), Replacements = RewriteFields(value.Replacements, Rewrite),
                },
                MirArrayExpression value => value with { Elements = value.Elements.Select(Rewrite).ToArray() },
                MirArrayLengthExpression value => value with { Receiver = Rewrite(value.Receiver) },
                MirArrayElementAccessExpression value => value with { Receiver = Rewrite(value.Receiver), Index = Rewrite(value.Index) },
                MirMutableArrayConstructionExpression value => value with { Length = Rewrite(value.Length) },
                MirMutableArrayLengthExpression value => value with { Receiver = Rewrite(value.Receiver) },
                MirMutableArrayElementAccessExpression value => value with { Receiver = Rewrite(value.Receiver), Index = Rewrite(value.Index) },
                MirMutableArrayElementAssignmentExpression value => value with
                {
                    Receiver = Rewrite(value.Receiver), Index = Rewrite(value.Index), Value = Rewrite(value.Value),
                },
                MirEnumValueExpression value => value with { Arguments = value.Arguments.Select(Rewrite).ToArray() },
                _ => Reject(expression),
            };
        }

        private static MirRecordFieldValue[] RewriteFields(IReadOnlyList<MirRecordFieldValue> fields,
            Func<MirExpression, MirExpression> rewrite)
            => fields.Select(field => new MirRecordFieldValue(field.FieldId, rewrite(field.Value))).ToArray();

        private sealed class StateBody(LocalFlow owner, MirFunction handler)
        {
            private readonly Dictionary<string, MirLocal> _bindings = new(StringComparer.Ordinal);
            private readonly string _frameName = handler.Parameters[0].Name;
            private string? _boardName;

            public IReadOnlyList<MirStatement> Rewrite()
            {
                if (handler.Body.FirstOrDefault() is not MirVariableDeclarationStatement
                    {
                        Initializer: MirRecordFieldAccessExpression { Receiver: MirVariableExpression receiver } access,
                    } declaration || receiver.Name != _frameName || access.RecordTypeId != owner._shape.FrameId
                    || access.FieldId != owner._shape.BoardField)
                {
                    return owner.Reject(handler.Body);
                }
                _boardName = declaration.Local.Name;
                var (body, terminal) = RewriteBlock(handler.Body, start: 1);
                return terminal ? body : owner.Reject(body);
            }

            private (IReadOnlyList<MirStatement> Statements, bool Terminal) RewriteBlock(
                IReadOnlyList<MirStatement> statements, int start = 0)
            {
                var rewritten = new List<MirStatement>();
                for (int index = start; index < statements.Count; index++)
                {
                    switch (statements[index])
                    {
                        case MirVariableDeclarationStatement declaration:
                            Declare(declaration, rewritten);
                            break;
                        case MirExpressionStatement { Expression: MirAssignmentExpression assignment } when assignment.Name == _boardName:
                            UpdateBoard(assignment, rewritten);
                            break;
                        case MirExpressionStatement expression:
                            rewritten.Add(expression with { Expression = RewriteExpression(expression.Expression) });
                            break;
                        case MirReturnStatement returned:
                            FinishStep(returned, rewritten);
                            return (rewritten, true);
                        case MirIfStatement conditional:
                            MirExpression condition = RewriteExpression(conditional.Condition);
                            var (then, thenEnds) = RewriteBlock(conditional.ThenStatements);
                            var (otherwise, elseEnds) = RewriteBlock(conditional.ElseStatements ?? []);
                            if (thenEnds != elseEnds)
                            {
                                // After an early transition, only the arm that continues can run the suffix.
                                var (tail, tailEnds) = RewriteBlock(statements, index + 1);
                                // A partially returning block would also need its parent's continuation.
                                if (!tailEnds) return (owner.Reject(rewritten), false);
                                if (thenEnds) otherwise = otherwise.Concat(tail).ToArray();
                                else then = then.Concat(tail).ToArray();
                                rewritten.Add(new MirIfStatement(condition, then, otherwise));
                                return (rewritten, true);
                            }
                            rewritten.Add(new MirIfStatement(condition, then, otherwise.Count == 0 ? null : otherwise));
                            if (thenEnds) return (rewritten, true);
                            break;
                        default:
                            return (owner.Reject(rewritten), false);
                    }
                    if (owner._unsupported) return (rewritten, false);
                }
                return (rewritten, false);
            }

            private void Declare(MirVariableDeclarationStatement declaration, List<MirStatement> output)
            {
                if (declaration.Local.Name == _boardName || _bindings.ContainsKey(declaration.Local.Name))
                {
                    owner.Reject(declaration);
                    return;
                }
                MirExpression initializer = RewriteExpression(declaration.Initializer);
                MirLocal local = owner.Local(declaration.Local.Type, declaration.Local.IsReadOnly);
                _bindings.Add(declaration.Local.Name, local);
                output.Add(new MirVariableDeclarationStatement(local, initializer));
            }

            private void UpdateBoard(MirAssignmentExpression assignment, List<MirStatement> output)
            {
                var changes = assignment.Expression switch
                {
                    MirRecordWithExpression { Source: MirVariableExpression value } with
                        when value.Name == _boardName && with.RecordTypeId == owner._shape.BoardId => with.Replacements,
                    MirRecordConstructionExpression record when record.RecordTypeId == owner._shape.BoardId => record.Initializers,
                    _ => null,
                };
                if (changes is null || changes.Any(change => !owner._board.ContainsKey(change.FieldId)))
                {
                    owner.Reject(assignment);
                    return;
                }

                var updates = new List<MirStatement>();
                foreach (MirRecordFieldValue change in changes)
                {
                    MirLocal target = owner._board[change.FieldId];
                    MirExpression expression = RewriteExpression(change.Value);
                    if (changes.Count > 1)
                    {
                        // All replacements see the old board and are evaluated in source order.
                        MirLocal temporary = owner.Local(expression.Type, readOnly: true);
                        output.Add(new MirVariableDeclarationStatement(temporary, expression));
                        expression = Read(temporary);
                    }
                    updates.Add(Write(target, expression));
                }
                output.AddRange(updates);
            }

            private void FinishStep(MirReturnStatement returned, List<MirStatement> output)
            {
                if (returned.Expression is not MirRecordWithExpression
                    { Source: MirVariableExpression value } update
                    || value.Name != _frameName || update.RecordTypeId != owner._shape.FrameId
                    || update.Replacements.FirstOrDefault(field => field.FieldId == owner._shape.BoardField)?.Value
                        is not MirVariableExpression board || board.Name != _boardName
                    || update.Replacements.FirstOrDefault(field => field.FieldId == owner._shape.OutcomeField)?.Value
                        is not MirEnumValueExpression { Arguments.Count: 0 } outcome
                    || outcome.EnumName != owner._shape.OutcomeEnum)
                {
                    owner.Reject(returned);
                    return;
                }

                if (outcome.CaseName == "Yielded" && update.Replacements.Count == 2) return;
                if (outcome.CaseName == "Active" && update.Replacements.Count == 3
                    && update.Replacements.FirstOrDefault(field => field.FieldId == owner._shape.StateField)?.Value
                        is MirEnumValueExpression { Arguments.Count: 0 } state && state.EnumName == owner._shape.StateEnum
                    && owner._shape.Tags.TryGetValue(state.CaseName, out int tag))
                {
                    output.Add(Write(owner._state, new MirLiteralExpression(tag, Int)));
                    return;
                }
                owner.Reject(returned);
            }

            private MirExpression RewriteExpression(MirExpression expression)
                => owner.Expression(expression, item => item switch
                {
                    MirRecordFieldAccessExpression { Receiver: MirVariableExpression value } access
                        when value.Name == _boardName && access.RecordTypeId == owner._shape.BoardId
                            && owner._board.TryGetValue(access.FieldId, out MirLocal? board)
                        => Read(board),
                    MirRecordFieldAccessExpression { Receiver: MirVariableExpression value } access
                        when value.Name == _frameName && access.RecordTypeId == owner._shape.FrameId
                            && owner._parameters.TryGetValue(access.FieldId, out MirLocal? parameter)
                        => Read(parameter),
                    MirVariableExpression value => _bindings.TryGetValue(value.Name, out MirLocal? local)
                        ? Read(local) : owner.Reject(item),
                    MirAssignmentExpression value => _bindings.TryGetValue(value.Name, out MirLocal? local)
                        ? value with { Name = local.Name, Expression = RewriteExpression(value.Expression) }
                        : owner.Reject(item),
                    MirCallExpression value when owner.CanMoveCall(value)
                        => value with { Arguments = value.Arguments.Select(RewriteExpression).ToArray() },
                    _ => null,
                }, allowCalls: false);
        }
    }
}
