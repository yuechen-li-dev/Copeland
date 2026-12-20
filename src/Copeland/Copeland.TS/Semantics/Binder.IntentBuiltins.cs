using Copeland.TS.Mir;
using Copeland.TS.Semantics.Bound;
using Copeland.TS.Syntax;

namespace Copeland.TS.Semantics;

public static partial class Binder
{
    private sealed partial class BinderImpl
    {
        // Intent builtins name the result a loop computes: Count(items, item => item.active).
        // Each call becomes one generated function holding a plain loop with the lambda body
        // inlined. Locals the body reads are passed as arguments, so no closure is created and
        // nothing is captured: the lambda can never outlive the call.
        private static readonly HashSet<string> IntentBuiltinNames = new(StringComparer.Ordinal)
        {
            "Count", "Sum", "Any", "All", "Find", "MinBy", "MaxBy", "SortedBy", "SortedByDescending",
            "Top", "Tally", "GroupBy", "IndexBy",
        };

        private int _nextIntentHelperId;

        private bool IsIntentBuiltinCall(CallExpressionSyntax call, out string name)
        {
            name = call.Target is NameExpressionSyntax target ? target.IdentifierToken.Text : string.Empty;
            return IntentBuiltinNames.Contains(name) && !_scope.TryLookup(name, out _);
        }

        private BoundExpression BindIntentBuiltin(CallExpressionSyntax call, string name)
        {
            int lambdaIndex = name == "Top" ? 2 : 1;
            if (call.Arguments.Count != lambdaIndex + 1)
            {
                string shape = name == "Top" ? "Top(items, count, item => key)" : $"{name}(items, item => ...)";
                Report("COPE-INTENT-0001", $"{name} expects {shape}.", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            if (call.Arguments[lambdaIndex] is not ArrowExpressionSyntax { ExpressionBody: not null, Parameters.Count: 1 } arrow)
            {
                Report("COPE-INTENT-0002", $"The last argument of {name} is a one-parameter arrow with an expression body, written inline: item => ...", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            BoundExpression items = BindExpression(call.Arguments[0]);
            if (items.Type == PrimitiveTypeSymbol.Error)
            {
                return new BoundErrorExpression();
            }
            if (items.Type is not ArrayTypeSymbol arrayType)
            {
                Report("COPE-INTENT-0001", $"{name} reads an array; '{items.Type.Name}' is not one.", call.OpenParenToken);
                return new BoundErrorExpression();
            }
            BoundExpression? count = null;
            if (name == "Top")
            {
                count = BindExpression(call.Arguments[1], PrimitiveTypeSymbol.Int);
                if (count.Type != PrimitiveTypeSymbol.Int)
                {
                    ReportTypeMismatch("COPE-TYPE-0005", PrimitiveTypeSymbol.Int, count.Type, InferenceAnchor(call.Arguments[1]));
                    return new BoundErrorExpression();
                }
            }

            TypeSymbol element = arrayType.ElementType;
            ArrowParameterSyntax parameter = arrow.Parameters[0];
            if (parameter.Type is not null)
            {
                TypeSymbol declared = BindType(parameter.Type, parameter.Identifier, "COPE-INTENT-0002", "intent parameter");
                if (!TypeFacts.AreEquivalent(declared, element))
                {
                    ReportTypeMismatch("COPE-CALL-0006", element, declared, parameter.Identifier);
                    return new BoundErrorExpression();
                }
            }

            List<(string Name, TypeSymbol Type, BoundExpression Value)>? captured = CollectIntentCaptures(arrow, parameter.Identifier.Text);
            if (captured is null)
            {
                return new BoundErrorExpression();
            }

            string helperName = "__cope_" + name.ToLowerInvariant() + "_" + _nextIntentHelperId++.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var parameters = new List<ParameterSymbol> { new("__items", arrayType) };
            if (count is not null)
            {
                parameters.Add(new ParameterSymbol("__count", PrimitiveTypeSymbol.Int));
            }
            parameters.AddRange(captured.Select(capture => new ParameterSymbol(capture.Name, capture.Type)));

            var previousScope = _scope;
            var previousFunction = _currentFunction;
            var helperScope = new Scope(_global);
            foreach (ParameterSymbol helperParameter in parameters)
            {
                helperScope.TryDeclare(helperParameter);
            }
            // The body is bound inside the helper, where the item is the loop variable.
            var item = new VariableSymbol(parameter.Identifier.Text, element, isReadOnly: true);
            var bodyScope = new Scope(helperScope);
            bodyScope.TryDeclare(item);
            var placeholder = new FunctionSymbol(helperName, parameters, PrimitiveTypeSymbol.Void) { TypeParameters = previousFunction?.TypeParameters ?? [] };
            _scope = bodyScope;
            _currentFunction = placeholder;
            BoundExpression body;
            try
            {
                body = BindExpression(arrow.ExpressionBody!, IntentBodyExpectation(name));
            }
            finally
            {
                _scope = previousScope;
                _currentFunction = previousFunction;
            }
            if (body.Type == PrimitiveTypeSymbol.Error)
            {
                return new BoundErrorExpression();
            }

            (TypeSymbol ReturnType, BoundStatement[] Statements)? shaped = ShapeIntentLoop(name, arrow, arrayType, item, body);
            if (shaped is null)
            {
                return new BoundErrorExpression();
            }
            string identity = (previousFunction?.StableIdentity ?? _moduleIdentity ?? "intent") + "::" + helperName;
            var helper = new FunctionSymbol(helperName, parameters, shaped.Value.ReturnType, stableIdentity: identity)
            {
                TypeParameters = previousFunction?.TypeParameters ?? [],
            };
            var declaration = new BoundFunctionDeclaration(helper, new BoundBlockStatement(shaped.Value.Statements));
            if (helper.IsGeneric)
            {
                helper.GenericBody = declaration;
                _genericBodies[helper] = declaration;
            }
            else
            {
                _functions.Add(declaration);
            }

            var arguments = new List<BoundExpression> { items };
            if (count is not null)
            {
                arguments.Add(count);
            }
            arguments.AddRange(captured.Select(capture => capture.Value));
            return new BoundCallExpression(helper, arguments);
        }

        private TypeSymbol? IntentBodyExpectation(string name)
            => name is "Count" or "Any" or "All" or "Find" ? PrimitiveTypeSymbol.Boolean : null;

        // Outer locals and parameters the lambda body reads become helper parameters of the same
        // name. The body may not assign them: it runs on copies, so a write would be lost.
        private List<(string Name, TypeSymbol Type, BoundExpression Value)>? CollectIntentCaptures(ArrowExpressionSyntax arrow, string itemName)
        {
            var captured = new List<(string Name, TypeSymbol Type, BoundExpression Value)>();
            var seen = new HashSet<string>(StringComparer.Ordinal) { itemName };
            var work = new Stack<object>();
            work.Push(arrow.ExpressionBody!);
            bool valid = true;
            while (work.Count > 0)
            {
                object current = work.Pop();
                if (current is AssignmentExpressionSyntax assignment)
                {
                    Report("COPE-INTENT-0003", "An intent builtin's body computes a value; it cannot assign.", assignment.EqualsToken);
                    valid = false;
                }
                if (current is NameExpressionSyntax nameSyntax
                    && seen.Add(nameSyntax.IdentifierToken.Text)
                    && _scope.TryLookup(nameSyntax.IdentifierToken.Text, out Symbol? symbol)
                    && !IsStaticEnumDeclaration(nameSyntax.IdentifierToken.Text, symbol!))
                {
                    switch (symbol)
                    {
                        case VariableSymbol variable:
                            captured.Add((variable.Name, variable.Type, new BoundVariableExpression(variable)));
                            break;
                        case ParameterSymbol outerParameter:
                            captured.Add((outerParameter.Name, outerParameter.Type,
                                new BoundVariableExpression(new VariableSymbol(outerParameter.Name, outerParameter.Type, true))));
                            break;
                    }
                }
                if (current is SyntaxNode node)
                {
                    foreach (object child in node.GetChildren()) work.Push(child);
                }
            }
            return valid ? captured : null;
        }

        private static BoundExpression ItemsReference(ArrayTypeSymbol arrayType)
            => new BoundVariableExpression(new VariableSymbol("__items", arrayType, true));

        private static BoundStatement Assign(VariableSymbol variable, BoundExpression value)
            => new BoundExpressionStatement(new BoundAssignmentExpression(variable, value));

        private static BoundExpression Read(VariableSymbol variable) => new BoundVariableExpression(variable);

        private static BoundExpression IntLiteral(int value) => new BoundLiteralExpression(value, PrimitiveTypeSymbol.Int);

        private static BoundExpression BoolLiteral(bool value) => new BoundLiteralExpression(value, PrimitiveTypeSymbol.Boolean);

        private static BoundStatement Loop(VariableSymbol item, ArrayTypeSymbol arrayType, params BoundStatement[] body)
            => new BoundForOfStatement(
                item,
                new BoundArrayIterableExpression(ItemsReference(arrayType), new IterableTypeSymbol(arrayType.ElementType)),
                new BoundBlockStatement(body));

        // The loop each builtin stands for. Keys that sort or group must compare by value on
        // every backend: int, float or string for ordering, int, string or boolean for maps.
        private (TypeSymbol ReturnType, BoundStatement[] Statements)? ShapeIntentLoop(
            string name, ArrowExpressionSyntax arrow, ArrayTypeSymbol arrayType, VariableSymbol item, BoundExpression body)
        {
            TypeSymbol element = arrayType.ElementType;
            switch (name)
            {
                case "Count":
                {
                    var total = new VariableSymbol("__total", PrimitiveTypeSymbol.Int, isReadOnly: false);
                    return (PrimitiveTypeSymbol.Int, [
                        new BoundVariableDeclaration(total, IntLiteral(0)),
                        Loop(item, arrayType, new BoundIfStatement(body,
                            Assign(total, new BoundBinaryExpression(Read(total), SyntaxKind.PlusToken, IntLiteral(1), PrimitiveTypeSymbol.Int)), null)),
                        new BoundReturnStatement(Read(total)),
                    ]);
                }
                case "Sum":
                {
                    if (!TypeFacts.IsInt(body.Type) && !TypeFacts.IsFloat(body.Type))
                    {
                        Report("COPE-INTENT-0004", $"Sum adds int or float values; the body has type '{body.Type.Name}'.", arrow.ArrowToken);
                        return null;
                    }
                    var total = new VariableSymbol("__total", body.Type, isReadOnly: false);
                    BoundExpression zero = TypeFacts.IsInt(body.Type) ? IntLiteral(0) : new BoundLiteralExpression(0.0, body.Type);
                    return (body.Type, [
                        new BoundVariableDeclaration(total, zero),
                        Loop(item, arrayType, Assign(total, new BoundBinaryExpression(Read(total), SyntaxKind.PlusToken, body, body.Type))),
                        new BoundReturnStatement(Read(total)),
                    ]);
                }
                case "Any":
                case "All":
                {
                    bool any = name == "Any";
                    BoundExpression test = any ? body : new BoundUnaryExpression(SyntaxKind.BangToken, body, PrimitiveTypeSymbol.Boolean);
                    return (PrimitiveTypeSymbol.Boolean, [
                        Loop(item, arrayType, new BoundIfStatement(test, new BoundReturnStatement(BoolLiteral(any)), null)),
                        new BoundReturnStatement(BoolLiteral(!any)),
                    ]);
                }
                case "Find":
                {
                    OptionTypeSymbol option = GetOrCreateOptionType(element);
                    return (option, [
                        Loop(item, arrayType, new BoundIfStatement(body,
                            new BoundReturnStatement(new BoundEnumValueExpression(option.SomeCase, [Read(item)])), null)),
                        new BoundReturnStatement(new BoundEnumValueExpression(option.NoneCase, [])),
                    ]);
                }
                case "MinBy":
                case "MaxBy":
                {
                    if (!TypeFacts.IsInt(body.Type) && !TypeFacts.IsFloat(body.Type))
                    {
                        Report("COPE-INTENT-0004", $"{name} compares int or float keys; the key has type '{body.Type.Name}'.", arrow.ArrowToken);
                        return null;
                    }
                    // The first item with the smallest (or largest) key wins ties.
                    OptionTypeSymbol option = GetOrCreateOptionType(element);
                    var best = new VariableSymbol("__best", option, isReadOnly: false);
                    var bestKey = new VariableSymbol("__best_key", body.Type, isReadOnly: false);
                    var found = new VariableSymbol("__found", PrimitiveTypeSymbol.Boolean, isReadOnly: false);
                    var key = new VariableSymbol("__key", body.Type, isReadOnly: true);
                    SyntaxKind better = name == "MinBy" ? SyntaxKind.LessToken : SyntaxKind.GreaterToken;
                    BoundExpression improves = new BoundBinaryExpression(
                        new BoundUnaryExpression(SyntaxKind.BangToken, Read(found), PrimitiveTypeSymbol.Boolean),
                        SyntaxKind.PipePipeToken,
                        new BoundBinaryExpression(Read(key), better, Read(bestKey), PrimitiveTypeSymbol.Boolean),
                        PrimitiveTypeSymbol.Boolean);
                    BoundExpression zero = TypeFacts.IsInt(body.Type) ? IntLiteral(0) : new BoundLiteralExpression(0.0, body.Type);
                    return (option, [
                        new BoundVariableDeclaration(best, new BoundEnumValueExpression(option.NoneCase, [])),
                        new BoundVariableDeclaration(bestKey, zero),
                        new BoundVariableDeclaration(found, BoolLiteral(false)),
                        Loop(item, arrayType,
                            new BoundVariableDeclaration(key, body),
                            new BoundIfStatement(improves, new BoundBlockStatement([
                                Assign(best, new BoundEnumValueExpression(option.SomeCase, [Read(item)])),
                                Assign(bestKey, Read(key)),
                                Assign(found, BoolLiteral(true)),
                            ]), null)),
                        new BoundReturnStatement(Read(best)),
                    ]);
                }
                case "SortedBy":
                case "SortedByDescending":
                case "Top":
                {
                    if (!TypeFacts.IsInt(body.Type) && !TypeFacts.IsFloat(body.Type) && body.Type != PrimitiveTypeSymbol.String)
                    {
                        Report("COPE-INTENT-0004", $"{name} orders by int, float or string keys; the key has type '{body.Type.Name}'.", arrow.ArrowToken);
                        return null;
                    }
                    bool descending = name != "SortedBy";
                    var keysType = new MutableArrayTypeSymbol(body.Type, isGrowable: true);
                    var keys = new VariableSymbol("__keys", keysType, isReadOnly: true);
                    var arguments = new List<BoundExpression>
                    {
                        ItemsReference(arrayType),
                        new BoundMutableArrayFreezeExpression(Read(keys), new ArrayTypeSymbol(body.Type)) { ReleasesStorage = true },
                        BoolLiteral(descending),
                        name == "Top"
                            ? new BoundVariableExpression(new VariableSymbol("__count", PrimitiveTypeSymbol.Int, true))
                            : IntLiteral(-1),
                    };
                    var sort = IntentNative("SortByKeys", MirNativeOperation.SortByKeys, arrayType,
                        [arrayType, new ArrayTypeSymbol(body.Type), PrimitiveTypeSymbol.Boolean, PrimitiveTypeSymbol.Int]);
                    return (arrayType, [
                        new BoundVariableDeclaration(keys, new BoundCallExpression(IntentNative("MutableList", MirNativeOperation.MutableListCreate, keysType, []), [])),
                        Loop(item, arrayType, Append(keys, keysType, body)),
                        new BoundReturnStatement(new BoundCallExpression(sort, arguments)),
                    ]);
                }
                case "Tally":
                case "IndexBy":
                {
                    if (!IsCollectionKey(body.Type, arrow.ArrowToken))
                    {
                        return null;
                    }
                    bool tally = name == "Tally";
                    TypeSymbol valueType = tally ? PrimitiveTypeSymbol.Int : element;
                    var mutable = new MapTypeSymbol(body.Type, valueType, isMutable: true);
                    var frozen = new MapTypeSymbol(body.Type, valueType, isMutable: false);
                    var map = new VariableSymbol("__map", mutable, isReadOnly: true);
                    var key = new VariableSymbol("__key", body.Type, isReadOnly: true);
                    BoundExpression value;
                    if (tally)
                    {
                        // Tally: the count so far, or 0, plus one.
                        OptionTypeSymbol option = GetOrCreateOptionType(PrimitiveTypeSymbol.Int);
                        BoundExpression previous = CollectionCall("Map.get", MirNativeOperation.MapGet, option, (Read(map), mutable), (Read(key), body.Type));
                        var previousValue = new VariableSymbol("__previous", option, isReadOnly: true);
                        var count = new VariableSymbol("__count_so_far", PrimitiveTypeSymbol.Int, isReadOnly: false);
                        return (frozen, [
                            new BoundVariableDeclaration(map, CollectionCall("MutableMap", MirNativeOperation.MapCreate, mutable)),
                            Loop(item, arrayType,
                                new BoundVariableDeclaration(key, body),
                                new BoundVariableDeclaration(previousValue, previous),
                                new BoundVariableDeclaration(count, IntLiteral(1)),
                                new BoundExpressionStatement(IntentOptionIncrement(previousValue, option, count)),
                                new BoundExpressionStatement(CollectionCall("MutableMap.set", MirNativeOperation.MapSet, PrimitiveTypeSymbol.Void,
                                    (Read(map), mutable), (Read(key), body.Type), (Read(count), PrimitiveTypeSymbol.Int)))),
                            new BoundReturnStatement(CollectionCall("MutableMap.freeze", MirNativeOperation.MapFreeze, frozen, (Read(map), mutable))),
                        ]);
                    }
                    value = Read(item);
                    return (frozen, [
                        new BoundVariableDeclaration(map, CollectionCall("MutableMap", MirNativeOperation.MapCreate, mutable)),
                        Loop(item, arrayType,
                            new BoundVariableDeclaration(key, body),
                            new BoundExpressionStatement(CollectionCall("MutableMap.set", MirNativeOperation.MapSet, PrimitiveTypeSymbol.Void,
                                (Read(map), mutable), (Read(key), body.Type), (value, element)))),
                        new BoundReturnStatement(CollectionCall("MutableMap.freeze", MirNativeOperation.MapFreeze, frozen, (Read(map), mutable))),
                    ]);
                }
                case "GroupBy":
                {
                    if (!IsCollectionKey(body.Type, arrow.ArrowToken))
                    {
                        return null;
                    }
                    var keysType = new MutableArrayTypeSymbol(body.Type, isGrowable: true);
                    var keys = new VariableSymbol("__keys", keysType, isReadOnly: true);
                    var groups = new MapTypeSymbol(body.Type, arrayType, isMutable: false);
                    var group = IntentNative("GroupByKeys", MirNativeOperation.GroupByKeys, groups, [arrayType, new ArrayTypeSymbol(body.Type)]);
                    return (groups, [
                        new BoundVariableDeclaration(keys, new BoundCallExpression(IntentNative("MutableList", MirNativeOperation.MutableListCreate, keysType, []), [])),
                        Loop(item, arrayType, Append(keys, keysType, body)),
                        new BoundReturnStatement(new BoundCallExpression(group, [
                            ItemsReference(arrayType),
                            new BoundMutableArrayFreezeExpression(Read(keys), new ArrayTypeSymbol(body.Type)) { ReleasesStorage = true },
                        ])),
                    ]);
                }
                default:
                    throw new InvalidOperationException($"Unknown intent builtin '{name}'.");
            }
        }

        // count = match previous { Some(value) => value + 1, None => 1 } written as an assignment.
        private BoundExpression IntentOptionIncrement(VariableSymbol previous, OptionTypeSymbol option, VariableSymbol count)
        {
            var value = new VariableSymbol("__value", PrimitiveTypeSymbol.Int, isReadOnly: true);
            BoundExpression increment = new BoundBinaryExpression(Read(value), SyntaxKind.PlusToken, IntLiteral(1), PrimitiveTypeSymbol.Int);
            var match = new BoundMatchExpression(Read(previous), option, [
                new BoundMatchArm(option.SomeCase, [value], increment),
                new BoundMatchArm(option.NoneCase, [], IntLiteral(1)),
            ], PrimitiveTypeSymbol.Int);
            return new BoundAssignmentExpression(count, match);
        }

        private static FunctionSymbol IntentNative(string name, MirNativeOperation operation, TypeSymbol result, IReadOnlyList<TypeSymbol> parameters)
            => new(name, parameters.Select((type, index) => new ParameterSymbol("argument" + index, type)).ToArray(), result)
            {
                NativeOperation = operation,
            };

        private static BoundStatement Append(VariableSymbol list, MutableArrayTypeSymbol listType, BoundExpression value)
        {
            var append = new FunctionSymbol("MutableList.append",
                [new ParameterSymbol("list", listType), new ParameterSymbol("value", listType.ElementType)], PrimitiveTypeSymbol.Void)
            {
                NativeOperation = MirNativeOperation.MutableListAppend,
            };
            return new BoundExpressionStatement(new BoundCallExpression(append, [new BoundVariableExpression(list), value]));
        }
    }
}
