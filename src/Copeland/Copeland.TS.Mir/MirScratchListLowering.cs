namespace Copeland.TS.Mir;

/// <summary>Reuses the storage of an append-only integer list whose loop-local result is only read.</summary>
public static class MirScratchListLowering
{
    private static readonly MirNamedType Int = new("int");

    public static MirProgram Apply(MirProgram program)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (MirFunction function in program.Functions)
        {
            names.Add(function.Name);
            names.UnionWith(function.Parameters.Select(parameter => parameter.Name));
            names.UnionWith(function.Locals.Select(local => local.Name));
        }
        names.UnionWith(program.ModuleValues.Select(value => value.Name));
        names.UnionWith(program.NpmImports.Select(import => import.LocalBinding));
        names.UnionWith(program.JavaScriptHostImports.Select(import => import.LocalBinding));
        names.UnionWith(program.PackageImports.Select(import => import.LocalBinding));

        var producers = new Dictionary<string, MirFunction>(StringComparer.Ordinal);
        foreach (MirFunction function in program.Functions)
        {
            if (TrySpecializeProducer(function, names) is { } producer)
            {
                producers.Add(function.Name, producer);
            }
        }
        if (producers.Count == 0) return program;

        var used = new HashSet<string>(StringComparer.Ordinal);
        var functions = new List<MirFunction>(program.Functions.Count);
        foreach (MirFunction function in program.Functions)
        {
            functions.Add(IsOrdinary(function) ? new Caller(function, producers, names, used).Lower() : function);
        }
        if (used.Count == 0) return program;
        functions.AddRange(producers.Values.Where(function => used.Contains(function.Name)));

        return new MirProgram(program.Enums, program.Records, program.Tables, program.TsonEncodingPlans,
            program.NpmImports, functions, program.CSharpUsings, program.CSharpSourcePath,
            program.Flows, program.JavaScriptHostImports, program.PackageImports, program.ExecutableArtifacts)
        {
            ModuleValues = program.ModuleValues,
            PresentationAdapter = program.PresentationAdapter,
        };
    }

    private static bool IsOrdinary(MirFunction function)
        => !function.IsAsync && !function.IsGenerator && !function.IsRemote
            && function.ComponentState is null && function.SuspensionAutomaton is null;

    private static bool IsIntList(MirType type)
        => type is MirMutableArrayType { IsGrowable: true, ElementType.Identifier: "int" };

    private static bool IsUniqueLocal(MirFunction function, MirLocal local)
        => function.Locals.Count(other => other.Name == local.Name) == 1
            && !function.Parameters.Any(parameter => parameter.Name == local.Name);

    private static string AllocateName(HashSet<string> names, string stem)
    {
        int suffix = 0;
        while (!names.Add(stem + suffix)) suffix++;
        return stem + suffix;
    }

    private static MirCallExpression Native(MirNativeOperation operation, params MirExpression[] arguments)
        => new(operation.ToString(), arguments, Int) { NativeOperation = operation };

    private static MirFunction? TrySpecializeProducer(MirFunction function, HashSet<string> names)
    {
        if (!IsOrdinary(function) || !IsIntList(function.ReturnType)
            || function.Body.Count < 3
            || function.Body[0] is not MirVariableDeclarationStatement
            {
                Local: { IsReadOnly: true } local,
                Initializer: MirCallExpression { NativeOperation: MirNativeOperation.MutableListCreate, Arguments.Count: 0 } create,
            }
            || !IsIntList(local.Type) || !IsIntList(create.Type) || !IsUniqueLocal(function, local)
            || function.Body[^1] is not MirReturnStatement { Expression: MirVariableExpression result }
            || result.Name != local.Name || !IsIntList(result.Type))
        {
            return null;
        }

        var buffer = new MirVariableExpression(AllocateName(names, "__cope_scratch_buffer_"), local.Type);
        var length = new MirLocal(local.Name, Int, isReadOnly: false);
        var rewrite = new ScopedUse(local.Name, buffer, append: true);
        IReadOnlyList<MirStatement> middle = rewrite.Block(function.Body.Skip(1).SkipLast(1));
        if (!rewrite.IsValid || !rewrite.SawUse) return null;

        return new MirFunction(
            AllocateName(names, "__cope_scratch_producer_"),
            [.. function.Parameters, new MirParameter(buffer.Name, buffer.Type)],
            Int,
            function.Locals.Select(existing => existing == local ? length : existing).ToArray(),
            [new MirVariableDeclarationStatement(length, Native(MirNativeOperation.ScratchListBegin, buffer)),
                .. middle, new MirReturnStatement(new MirVariableExpression(length.Name, Int))])
        {
            IsCompilerGenerated = true,
        };
    }

    private sealed class Caller(MirFunction function, IReadOnlyDictionary<string, MirFunction> producers,
        HashSet<string> names, HashSet<string> used)
    {
        private readonly List<MirVariableDeclarationStatement> _buffers = [];
        private readonly Dictionary<MirLocal, MirLocal> _lengths = [];

        public MirFunction Lower()
        {
            IReadOnlyList<MirStatement> body = Walk(function.Body, loopBody: false);
            if (_buffers.Count == 0) return function;
            return new MirFunction(function.Name, function.Parameters, function.ReturnType,
                [.. function.Locals.Select(local => _lengths.GetValueOrDefault(local, local)), .. _buffers.Select(buffer => buffer.Local)],
                [.. _buffers, .. body]);
        }

        private IReadOnlyList<MirStatement> Walk(IReadOnlyList<MirStatement> block, bool loopBody)
        {
            if (loopBody && TryRewriteLoop(block) is { } rewritten) block = rewritten;
            return block.Select(statement => statement switch
            {
                MirForStatement loop => loop with { BodyStatements = Walk(loop.BodyStatements, loopBody: true) },
                MirWhileStatement loop => loop with { BodyStatements = Walk(loop.BodyStatements, loopBody: true) },
                MirIfStatement conditional => conditional with
                {
                    ThenStatements = Walk(conditional.ThenStatements, loopBody: false),
                    ElseStatements = conditional.ElseStatements is { } alternative ? Walk(alternative, loopBody: false) : null,
                },
                _ => statement,
            }).ToArray();
        }

        private IReadOnlyList<MirStatement>? TryRewriteLoop(IReadOnlyList<MirStatement> block)
        {
            if (block.Count < 2 || block[0] is not MirVariableDeclarationStatement
                {
                    Local: { IsReadOnly: true } local,
                    Initializer: MirCallExpression { NativeOperation: null } call,
                }
                || !IsIntList(local.Type) || !IsIntList(call.Type) || !IsUniqueLocal(function, local)
                || !producers.TryGetValue(call.FunctionName, out MirFunction? producer))
            {
                return null;
            }

            var buffer = new MirLocal(AllocateName(names, "__cope_scratch_buffer_"), local.Type, isReadOnly: true);
            var storage = new MirVariableExpression(buffer.Name, buffer.Type);
            var rewrite = new ScopedUse(local.Name, storage, append: false);
            IReadOnlyList<MirStatement> remainder = rewrite.Block(block.Skip(1));
            if (!rewrite.IsValid || !rewrite.SawUse) return null;

            var length = new MirLocal(local.Name, Int, isReadOnly: true);
            _buffers.Add(new MirVariableDeclarationStatement(buffer, new MirCallExpression("MutableListCreate", [], local.Type)
            {
                NativeOperation = MirNativeOperation.MutableListCreate,
            }));
            _lengths.Add(local, length);
            used.Add(producer.Name);
            return [new MirVariableDeclarationStatement(length, new MirCallExpression(producer.Name, [.. call.Arguments, storage], Int)), .. remainder];
        }
    }

    // Unknown syntax invalidates the proof. The buffer can only be observed through the
    // operations below, and the proof is confined to the lifetime of this lexical local.
    private sealed class ScopedUse(string list, MirVariableExpression buffer, bool append)
    {
        private readonly MirVariableExpression _length = new(list, Int);
        public bool IsValid { get; private set; } = true;
        public bool SawUse { get; private set; }

        public IReadOnlyList<MirStatement> Block(IEnumerable<MirStatement> statements)
            => statements.Select(Statement).ToArray();

        private bool IsList(MirExpression expression)
            => expression is MirVariableExpression local && local.Name == list && IsIntList(local.Type);

        private MirStatement Statement(MirStatement statement) => statement switch
        {
            MirExpressionStatement { Expression: MirCallExpression
                { NativeOperation: MirNativeOperation.MutableListAppend, Arguments: [var receiver, var value] } }
                when append && IsList(receiver) => Append(value),
            MirExpressionStatement expression => expression with { Expression = Expression(expression.Expression) },
            MirVariableDeclarationStatement declaration when declaration.Local.Name != list
                => declaration with { Initializer = Expression(declaration.Initializer) },
            MirReturnStatement { Expression: { } value } returned when !append
                => returned with { Expression = Expression(value) },
            MirReturnStatement when !append => statement,
            MirBreakStatement or MirContinueStatement => statement,
            MirIfStatement conditional => conditional with
            {
                Condition = Expression(conditional.Condition),
                ThenStatements = Block(conditional.ThenStatements),
                ElseStatements = conditional.ElseStatements is { } alternative ? Block(alternative) : null,
            },
            MirForStatement loop => loop with
            {
                Initializer = loop.Initializer is { } initializer ? Statement(initializer) : null,
                Condition = loop.Condition is { } condition ? Expression(condition) : null,
                Increment = loop.Increment is { } increment ? Expression(increment) : null,
                BodyStatements = Block(loop.BodyStatements),
            },
            MirWhileStatement loop => loop with { Condition = Expression(loop.Condition), BodyStatements = Block(loop.BodyStatements) },
            _ => Reject(statement),
        };

        private MirStatement Append(MirExpression value)
        {
            SawUse = true;
            return new MirExpressionStatement(new MirAssignmentExpression(list,
                Native(MirNativeOperation.ScratchListAppend, buffer, _length, Expression(value)), Int));
        }

        private MirExpression Expression(MirExpression expression) => expression switch
        {
            MirLiteralExpression or MirUnitExpression or MirFunctionReferenceExpression => expression,
            MirVariableExpression variable when variable.Name != list => expression,
            MirAssignmentExpression assignment when assignment.Name != list
                => assignment with { Expression = Expression(assignment.Expression) },
            MirUnaryExpression unary => unary with { Operand = Expression(unary.Operand) },
            MirBinaryExpression binary => binary with { Left = Expression(binary.Left), Right = Expression(binary.Right) },
            MirNumericConversionExpression conversion => conversion with { Operand = Expression(conversion.Operand) },
            MirCallExpression call => call with { Arguments = call.Arguments.Select(Expression).ToArray() },
            MirRecordFieldAccessExpression field => field with { Receiver = Expression(field.Receiver) },
            MirMutableArrayLengthExpression length when !append && IsList(length.Receiver) => ReadLength(),
            MirMutableArrayElementAccessExpression access when !append && IsList(access.Receiver) && access.Type.Identifier == "int"
                => ReadElement(access.Index),
            MirMutableArrayLengthExpression length => length with { Receiver = Expression(length.Receiver) },
            MirMutableArrayElementAccessExpression access => access with { Receiver = Expression(access.Receiver), Index = Expression(access.Index) },
            MirMutableArrayElementAssignmentExpression assignment => assignment with
            {
                Receiver = Expression(assignment.Receiver),
                Index = Expression(assignment.Index),
                Value = Expression(assignment.Value),
            },
            _ => Reject(expression),
        };

        private MirExpression ReadLength()
        {
            SawUse = true;
            return _length;
        }

        private MirExpression ReadElement(MirExpression index)
        {
            SawUse = true;
            return Native(MirNativeOperation.ScratchListRead, buffer, Expression(index), _length);
        }

        private T Reject<T>(T node)
        {
            IsValid = false;
            return node;
        }
    }
}
