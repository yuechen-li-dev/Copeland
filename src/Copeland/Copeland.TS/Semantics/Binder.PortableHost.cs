using Copeland.TS.Mir;
using Copeland.TS.Semantics.Bound;
using Copeland.TS.Syntax;

namespace Copeland.TS.Semantics;

public static partial class Binder
{
    private sealed partial class BinderImpl
    {
        private const string PortableWebModule = "copeland:web";
        private List<(FunctionSymbol Function, SyntaxToken Site)>? _batchHelperCalls;

        private static bool IsPortableHostSpecifier(string specifier)
            => specifier.StartsWith("copeland:", StringComparison.Ordinal);

        private void BindPortableHostImports(CompilationUnitSyntax root)
        {
            foreach (ImportDeclarationSyntax import in root.Members.OfType<ImportDeclarationSyntax>())
            {
                SyntaxToken[] tokens = import.Tokens.ToArray();
                SyntaxToken? module = tokens.LastOrDefault(token => token.Kind == SyntaxKind.StringToken);
                if (module?.Value is not string specifier || !IsPortableHostSpecifier(specifier))
                {
                    continue;
                }
                if (specifier != PortableWebModule)
                {
                    Report("COPE-WEB-0001", $"Unknown portable host module '{specifier}'.", module);
                    continue;
                }

                int open = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.OpenBraceToken);
                int close = Array.FindIndex(tokens, token => token.Kind == SyntaxKind.CloseBraceToken);
                if (open != 1 || close <= open + 1 || tokens.Skip(close + 1).FirstOrDefault()?.Text != "from")
                {
                    Report("COPE-WEB-0001", "Import one or more named exports from 'copeland:web'.", tokens[0]);
                    continue;
                }

                for (int index = open + 1; index < close; index++)
                {
                    SyntaxToken export = tokens[index];
                    if (export.Kind != SyntaxKind.IdentifierToken)
                    {
                        Report("COPE-WEB-0001", "Expected a portable host export name.", export);
                        break;
                    }

                    SyntaxToken local = export;
                    if (index + 1 < close && tokens[index + 1].Text == "as")
                    {
                        index += 2;
                        if (index >= close || tokens[index].Kind != SyntaxKind.IdentifierToken)
                        {
                            Report("COPE-WEB-0001", "Expected a local name after 'as'.", tokens[index - 1]);
                            break;
                        }
                        local = tokens[index];
                    }

                    BindPortableWebExport(export, local);
                    if (++index < close && tokens[index].Kind != SyntaxKind.CommaToken)
                    {
                        Report("COPE-WEB-0001", "Expected a comma between portable host imports.", tokens[index]);
                        break;
                    }
                }
            }
        }

        private void BindPortableWebExport(SyntaxToken export, SyntaxToken local)
        {
            MirNativeOperation? operation = export.Text switch
            {
                "log" => MirNativeOperation.WebLog,
                "sleep" => MirNativeOperation.WebSleep,
                "randomUUID" => MirNativeOperation.WebRandomUuid,
                _ => null,
            };
            if (operation is null)
            {
                Report("COPE-WEB-0002", $"Portable host module '{PortableWebModule}' has no export '{export.Text}'.", export);
                return;
            }

            var signature = MirNativeOperations.Signature(operation.Value);
            bool isAsync = signature.Result is MirAsyncType;
            MirType eventualType = signature.Result is MirAsyncType asyncResult ? asyncResult.EventualType : signature.Result;
            ParameterSymbol[] parameters = signature.Parameters.Select((type, index) =>
                new ParameterSymbol(index == 0 && operation == MirNativeOperation.WebSleep ? "milliseconds" : "message",
                    BindPortableWebPrimitive(type))).ToArray();
            var function = new FunctionSymbol(local.Text, parameters, BindPortableWebPrimitive(eventualType),
                stableIdentity: PortableWebModule + "/" + export.Text, isAsync: isAsync)
            {
                NativeOperation = operation,
            };
            if (!_global.TryDeclare(function))
            {
                Report("COPE-WEB-0002", $"Portable host binding '{local.Text}' conflicts with an existing declaration.", local);
            }
        }

        private static PrimitiveTypeSymbol BindPortableWebPrimitive(MirType type)
            => type.Identifier switch
            {
                "string" => PrimitiveTypeSymbol.String,
                "int" => PrimitiveTypeSymbol.Int,
                "void" => PrimitiveTypeSymbol.Void,
                _ => throw new InvalidOperationException($"Unsupported portable host signature type '{type.Name}'."),
            };

        private BoundErrorExpression ReportPortableHostFunctionValue(NameExpressionSyntax name)
        {
            Report("COPE-WEB-0003", "Call portable host functions directly or wrap the call in an ordinary Copeland function.", name.IdentifierToken);
            return new BoundErrorExpression();
        }
    }
}
