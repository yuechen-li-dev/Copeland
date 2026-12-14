using Copeland.TS.Mir;

namespace Copeland.TS.Backend.CSharp;

public static partial class CSharpBackend
{
    private sealed record BufferedStringAppends(string Builder, IReadOnlyDictionary<MirExpressionStatement, MirExpression> Values);

    private static void EmitFunctionBody(
        CSharpTextWriter writer,
        MirFunction function,
        IReadOnlySet<string> enumNames,
        ref int tempIndex,
        List<CSharpDiagnostic> diagnostics)
    {
        CSharpEmissionState state = CurrentEmissionState.Value!;
        for (int index = 0; index < function.Body.Count; index++)
        {
            MirStatement statement = function.Body[index];
            EmitStatement(writer, statement, function, enumNames, ref tempIndex, diagnostics);
            if (index + 1 == function.Body.Count || function.IsRemote || function.ComponentState is not null
                || statement is not MirVariableDeclarationStatement
                {
                    Local: { IsReadOnly: false, Type.Identifier: "string" } local,
                    Initializer: MirLiteralExpression { Value: "" },
                })
            {
                continue;
            }

            if (function.Body[index + 1] is not (MirForStatement or MirWhileStatement))
            {
                continue;
            }
            MirStatement loop = function.Body[index + 1];
            var proof = new StringAppendLoop(local.Name);
            if (!proof.Visit(loop) || proof.Appends.Count == 0)
            {
                continue;
            }

            string builder;
            do
            {
                builder = $"__cope_string_builder_{tempIndex++}";
            }
            while (proof.UsedNames.Any(name => CSharpNameMangler.Mangle(name) == builder)
                || function.Locals.Any(binding => CSharpNameMangler.Mangle(binding.Name) == builder)
                || function.Parameters.Any(binding => CSharpNameMangler.Mangle(binding.Name) == builder));

            writer.WriteLine("{");
            writer.Indent();
            writer.WriteLine($"var {builder} = __cope_string_builder_acquire();");
            UsesStringBuilderCache.Value = true;
            state.StringAppends = new BufferedStringAppends(builder, proof.Appends);
            try
            {
                EmitStatement(writer, loop, function, enumNames, ref tempIndex, diagnostics);
            }
            finally
            {
                state.StringAppends = null;
            }
            writer.WriteLine($"{CSharpNameMangler.Mangle(local.Name)} = __cope_string_builder_release({builder});");
            writer.Unindent();
            writer.WriteLine("}");
            index++;
        }
    }

    // Append loops reuse one StringBuilder per thread. Acquire takes the cached builder out of the
    // slot, so two live loops (nested calls, recursion, async continuations) never share one. A
    // builder whose loop throws is simply not returned. On string-build this halved the .NET time.
    private static void EmitStringBuilderCache(CSharpTextWriter writer)
    {
        const string source = """
            [global::System.ThreadStatic]
            private static global::System.Text.StringBuilder? __cope_string_builder_cached;

            private static global::System.Text.StringBuilder __cope_string_builder_acquire()
            {
                var builder = __cope_string_builder_cached;
                if (builder is null)
                {
                    return new global::System.Text.StringBuilder(256);
                }
                __cope_string_builder_cached = null;
                builder.Clear();
                return builder;
            }

            private static string __cope_string_builder_release(global::System.Text.StringBuilder builder)
            {
                string text = builder.ToString();
                if (builder.Capacity <= 65536)
                {
                    __cope_string_builder_cached = builder;
                }
                return text;
            }
            """;
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
        writer.WriteLine();
    }

    // This proof starts at a fresh local in the function body. The loop may only
    // see it as the prefix of a discarded append, so no partial string escapes.
    // Unrecognized statements and expressions keep their ordinary string lowering.
    private sealed class StringAppendLoop(string target)
    {
        public HashSet<string> UsedNames { get; } = new(StringComparer.Ordinal);
        public Dictionary<MirExpressionStatement, MirExpression> Appends { get; } = new(ReferenceEqualityComparer.Instance);

        public bool Visit(MirStatement statement)
        {
            if (statement is MirExpressionStatement
                {
                    Expression: MirAssignmentExpression
                    {
                        Name: var name,
                        ReturnsPreviousValue: false,
                        Expression: MirBinaryExpression
                        {
                            Operator: "+",
                            Type.Identifier: "string",
                            Left: MirVariableExpression { Name: var prefix },
                            Right: { Type.Identifier: "string" } fragment,
                        },
                    },
                } append
                && name == target && prefix == target && IsIndependent(fragment))
            {
                Appends[append] = fragment;
                return true;
            }

            return statement switch
            {
                MirVariableDeclarationStatement declaration => IsOtherName(declaration.Local.Name) && IsIndependent(declaration.Initializer),
                MirExpressionStatement expression => IsIndependent(expression.Expression),
                MirIfStatement branch => IsIndependent(branch.Condition)
                    && branch.ThenStatements.All(Visit)
                    && (branch.ElseStatements is null || branch.ElseStatements.All(Visit)),
                MirForStatement loop => (loop.Initializer is null || Visit(loop.Initializer))
                    && IsIndependent(loop.Condition) && IsIndependent(loop.Increment)
                    && loop.BodyStatements.All(Visit),
                MirWhileStatement loop => IsIndependent(loop.Condition) && loop.BodyStatements.All(Visit),
                MirBreakStatement or MirContinueStatement => true,
                _ => false,
            };
        }

        private bool IsIndependent(MirExpression? expression) => expression switch
        {
            null or MirLiteralExpression => true,
            MirVariableExpression variable => IsOtherName(variable.Name),
            MirAssignmentExpression assignment => IsOtherName(assignment.Name) && IsIndependent(assignment.Expression),
            MirUnaryExpression unary => IsIndependent(unary.Operand),
            MirBinaryExpression binary => IsIndependent(binary.Left) && IsIndependent(binary.Right),
            MirNumericConversionExpression conversion => IsIndependent(conversion.Operand),
            MirIfExpression conditional => IsIndependent(conditional.Condition)
                && IsIndependent(conditional.ThenExpression) && IsIndependent(conditional.ElseExpression),
            MirCallExpression call => IsOtherName(call.FunctionName) && call.Arguments.All(IsIndependent),
            _ => false,
        };

        private bool IsOtherName(string name)
        {
            UsedNames.Add(name);
            return name != target;
        }
    }
}
