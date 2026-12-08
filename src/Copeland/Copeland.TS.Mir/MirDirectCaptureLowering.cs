namespace Copeland.TS.Mir;

/// <summary>Snapshots captures into scalar locals when an immutable callable is only invoked within its scope.</summary>
public static class MirDirectCaptureLowering
{
    public static MirProgram Apply(MirProgram program, IReadOnlySet<string>? boundaryFunctions = null)
    {
        var functions = program.Functions.ToDictionary(function => function.Name, StringComparer.Ordinal);
        var reservedNames = new HashSet<string>(functions.Keys, StringComparer.Ordinal);
        reservedNames.UnionWith(program.ModuleValues.Select(value => value.Name));
        reservedNames.UnionWith(program.NpmImports.Select(import => import.LocalBinding));
        reservedNames.UnionWith(program.JavaScriptHostImports.Select(import => import.LocalBinding));
        reservedNames.UnionWith(program.PackageImports.Select(import => import.LocalBinding));
        var factories = new Dictionary<string, Factory>(StringComparer.Ordinal);
        foreach (MirFunction function in program.Functions)
        {
            if (boundaryFunctions?.Contains(function.Name) == true || !IsSynchronous(function)
                || function.Body is not [MirReturnStatement { Expression: MirCallableConstructionExpression capture }]
                || !function.Parameters.All(parameter => IsScalar(parameter.Type)))
            {
                continue;
            }

            var slots = new List<int>();
            foreach (MirExpression expression in capture.Captures)
            {
                if (expression is not MirVariableExpression variable)
                {
                    break;
                }
                int index = FindParameter(function.Parameters, variable.Name);
                if (index < 0)
                {
                    break;
                }
                slots.Add(index);
            }
            if (slots.Count == capture.Captures.Count)
            {
                factories.Add(function.Name, new Factory(capture.CodeFunctionName, slots));
            }
        }

        bool changed = false;
        var rewritten = new List<MirFunction>(program.Functions.Count);
        foreach (MirFunction function in program.Functions)
        {
            MirFunction lowered = function;
            if (IsSynchronous(function) && function.Locals.Any(local => local.IsReadOnly && local.Type is MirCallableType))
            {
                lowered = new FunctionLowering(function, factories, reservedNames).Lower();
            }
            changed |= !ReferenceEquals(lowered, function);
            rewritten.Add(lowered);
        }
        if (!changed)
        {
            return program;
        }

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

    private static bool IsScalar(MirType type)
        => type is MirNamedType { Identifier: "int" or "number" or "float" or "boolean" or "string" };

    private static int FindParameter(IReadOnlyList<MirParameter> parameters, string name)
    {
        for (int index = 0; index < parameters.Count; index++)
        {
            if (parameters[index].Name == name)
            {
                return index;
            }
        }
        return -1;
    }

    private sealed record Factory(string Code, IReadOnlyList<int> Slots);

    private sealed class Binding(Factory factory, IReadOnlyList<MirExpression> values)
    {
        public Factory Factory { get; } = factory;
        public IReadOnlyList<MirExpression> Values { get; } = values;
        public bool Escapes { get; set; }
        public bool Invoked { get; set; }
        public IReadOnlyList<MirExpression> Snapshots { get; set; } = [];
        public bool CanElide => Invoked && !Escapes;
    }

    private sealed class FunctionLowering(
        MirFunction function, IReadOnlyDictionary<string, Factory> factories, IReadOnlySet<string> reservedNames)
    {
        private readonly Dictionary<string, Binding> _bindings = new(StringComparer.Ordinal);
        private readonly HashSet<string> _inScope = new(StringComparer.Ordinal);
        private readonly List<MirLocal> _snapshots = [];
        private readonly HashSet<string> _names = new(reservedNames, StringComparer.Ordinal);
        private bool _analyzing = true;
        private bool _unsupported;

        public MirFunction Lower()
        {
            string[] locals = function.Locals.Select(local => local.Name)
                .Concat(function.Parameters.Select(parameter => parameter.Name)).ToArray();
            if (locals.Distinct(StringComparer.Ordinal).Count() != locals.Length)
            {
                return function;
            }
            _names.UnionWith(locals);
            FindBindings(function.Body);
            if (_bindings.Count == 0 || _unsupported)
            {
                return function;
            }

            RewriteBlock(function.Body);
            if (_unsupported || !_bindings.Values.Any(binding => binding.CanElide))
            {
                return function;
            }

            _analyzing = false;
            IReadOnlyList<MirStatement> body = RewriteBlock(function.Body);
            MirLocal[] rewrittenLocals = function.Locals
                .Where(local => !_bindings.TryGetValue(local.Name, out Binding? binding) || !binding.CanElide)
                .Concat(_snapshots).ToArray();
            return new MirFunction(function.Name, function.Parameters, function.ReturnType, rewrittenLocals, body);
        }

        private void FindBindings(IReadOnlyList<MirStatement> statements)
        {
            foreach (MirStatement statement in statements)
            {
                switch (statement)
                {
                    case MirVariableDeclarationStatement { Local: { IsReadOnly: true, Type: MirCallableType } } declaration:
                        Binding? binding = declaration.Initializer switch
                        {
                            MirCallExpression { NativeOperation: null } call => BindFactoryCall(call),
                            MirCallableConstructionExpression capture when capture.Captures.All(value => IsScalar(value.Type)) =>
                                new(new Factory(capture.CodeFunctionName, Enumerable.Range(0, capture.Captures.Count).ToArray()), capture.Captures),
                            _ => null,
                        };
                        if (binding is not null && !_bindings.TryAdd(declaration.Local.Name, binding))
                        {
                            _unsupported = true;
                        }
                        break;
                    case MirIfStatement conditional:
                        FindBindings(conditional.ThenStatements);
                        if (conditional.ElseStatements is not null)
                        {
                            FindBindings(conditional.ElseStatements);
                        }
                        break;
                    case MirWhileStatement loop:
                        FindBindings(loop.BodyStatements);
                        break;
                    case MirForStatement loop:
                        FindBindings(loop.BodyStatements);
                        break;
                    case MirForOfStatement loop:
                        FindBindings(loop.BodyStatements);
                        break;
                }
            }
        }

        private Binding? BindFactoryCall(MirCallExpression call)
        {
            if (!factories.TryGetValue(call.FunctionName, out Factory? factory))
            {
                return null;
            }
            for (int index = 0; index < call.Arguments.Count; index++)
            {
                if (!factory.Slots.Contains(index)
                    && call.Arguments[index] is not (MirLiteralExpression or MirCallExpression { NativeOperation: null } or MirInvokeExpression))
                {
                    // Keep the original call if an unused argument needs a dedicated discard form.
                    return null;
                }
            }
            return new Binding(factory, call.Arguments);
        }

        private IReadOnlyList<MirStatement> RewriteBlock(IReadOnlyList<MirStatement> statements)
        {
            var rewritten = new List<MirStatement>(statements.Count);
            var declarations = new List<string>();
            foreach (MirStatement statement in statements)
            {
                if (statement is MirVariableDeclarationStatement declaration
                    && _bindings.TryGetValue(declaration.Local.Name, out Binding? binding))
                {
                    if (_analyzing || !binding.CanElide)
                    {
                        rewritten.Add(RewriteStatement(statement));
                    }
                    else
                    {
                        EmitSnapshots(binding, rewritten);
                    }
                    _inScope.Add(declaration.Local.Name);
                    declarations.Add(declaration.Local.Name);
                }
                else
                {
                    rewritten.Add(RewriteStatement(statement));
                }
            }
            _inScope.ExceptWith(declarations);
            return rewritten;
        }

        private void EmitSnapshots(Binding binding, List<MirStatement> statements)
        {
            var values = new List<MirExpression>();
            for (int index = 0; index < binding.Values.Count; index++)
            {
                // Evaluate all original factory arguments, including unused ones, in source order.
                MirExpression initializer = RewriteExpression(binding.Values[index]);
                if (!binding.Factory.Slots.Contains(index))
                {
                    if (initializer is not MirLiteralExpression)
                    {
                        statements.Add(new MirExpressionStatement(initializer));
                    }
                    values.Add(initializer);
                    continue;
                }
                string name = "__cope_capture_arg_" + _names.Count;
                while (!_names.Add(name))
                {
                    name += "_";
                }
                var local = new MirLocal(name, initializer.Type, isReadOnly: true);
                _snapshots.Add(local);
                statements.Add(new MirVariableDeclarationStatement(local, initializer));
                values.Add(new MirVariableExpression(name, local.Type));
            }
            binding.Snapshots = binding.Factory.Slots.Select(index => values[index]).ToArray();
        }

        private MirStatement RewriteStatement(MirStatement statement) => statement switch
        {
            MirVariableDeclarationStatement value => value with { Initializer = RewriteExpression(value.Initializer) },
            MirExpressionStatement value => value with { Expression = RewriteExpression(value.Expression) },
            MirReturnStatement { Expression: { } expression } value => value with { Expression = RewriteExpression(expression) },
            MirReturnStatement or MirBreakStatement or MirContinueStatement => statement,
            MirIfStatement value => value with
            {
                Condition = RewriteExpression(value.Condition),
                ThenStatements = RewriteBlock(value.ThenStatements),
                ElseStatements = value.ElseStatements is null ? null : RewriteBlock(value.ElseStatements),
            },
            MirWhileStatement value => value with
            {
                Condition = RewriteExpression(value.Condition),
                BodyStatements = RewriteBlock(value.BodyStatements),
            },
            MirForStatement value => value with
            {
                Initializer = value.Initializer is null ? null : RewriteStatement(value.Initializer),
                Condition = value.Condition is null ? null : RewriteExpression(value.Condition),
                Increment = value.Increment is null ? null : RewriteExpression(value.Increment),
                BodyStatements = RewriteBlock(value.BodyStatements),
            },
            MirForOfStatement value => value with { Iterable = RewriteExpression(value.Iterable), BodyStatements = RewriteBlock(value.BodyStatements) },
            _ => Unsupported(statement),
        };

        private MirExpression RewriteExpression(MirExpression expression) => expression switch
        {
            MirLiteralExpression or MirUnitExpression or MirFunctionReferenceExpression => expression,
            MirVariableExpression value => Escape(value.Name, value),
            MirAssignmentExpression value => Escape(value.Name, value with { Expression = RewriteExpression(value.Expression) }),
            MirUnaryExpression value => value with { Operand = RewriteExpression(value.Operand) },
            MirNumericConversionExpression value => value with { Operand = RewriteExpression(value.Operand) },
            MirBinaryExpression value => value with { Left = RewriteExpression(value.Left), Right = RewriteExpression(value.Right) },
            MirCallExpression value => value with { Arguments = RewriteArguments(value.Arguments) },
            MirCallableConstructionExpression value => value with { Captures = RewriteArguments(value.Captures) },
            MirInvokeExpression value => RewriteInvoke(value),
            MirArrayExpression value => value with { Elements = RewriteArguments(value.Elements) },
            MirArrayLengthExpression value => value with { Receiver = RewriteExpression(value.Receiver) },
            MirArrayElementAccessExpression value => value with { Receiver = RewriteExpression(value.Receiver), Index = RewriteExpression(value.Index) },
            MirMutableArrayConstructionExpression value => value with { Length = RewriteExpression(value.Length) },
            MirMutableArrayLengthExpression value => value with { Receiver = RewriteExpression(value.Receiver) },
            MirMutableArrayElementAccessExpression value => value with { Receiver = RewriteExpression(value.Receiver), Index = RewriteExpression(value.Index) },
            MirMutableArrayElementAssignmentExpression value => value with
            {
                Receiver = RewriteExpression(value.Receiver),
                Index = RewriteExpression(value.Index),
                Value = RewriteExpression(value.Value),
            },
            _ => Unsupported(expression),
        };

        private MirExpression RewriteInvoke(MirInvokeExpression invoke)
        {
            IReadOnlyList<MirExpression> arguments = RewriteArguments(invoke.Arguments);
            if (invoke.Callee is MirVariableExpression variable && _inScope.Contains(variable.Name))
            {
                Binding binding = _bindings[variable.Name];
                if (_analyzing)
                {
                    binding.Invoked = true;
                }
                else if (binding.CanElide)
                {
                    return new MirCallExpression(binding.Factory.Code, binding.Snapshots.Concat(arguments).ToArray(), invoke.Type);
                }
                return invoke with { Arguments = arguments };
            }
            return invoke with { Callee = RewriteExpression(invoke.Callee), Arguments = arguments };
        }

        private IReadOnlyList<MirExpression> RewriteArguments(IReadOnlyList<MirExpression> arguments)
            => arguments.Select(RewriteExpression).ToArray();

        private MirExpression Escape(string name, MirExpression expression)
        {
            if (_analyzing && _bindings.TryGetValue(name, out Binding? binding))
            {
                binding.Escapes = true;
            }
            return expression;
        }

        private T Unsupported<T>(T node)
        {
            // An unvisited subtree might inspect or mutate the local, so leave the entire function alone.
            _unsupported = true;
            return node;
        }
    }
}
