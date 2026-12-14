using Copeland.TS.Mir;

namespace Copeland.TS.Backend.CSharp;

// Option<T> without wrapper objects. When no T value can be null, Option<T> is T? : a nullable value
// type (no allocation) when T is a value type, and a nullable reference whose null is None otherwise.
// Some(x) is x itself. Options whose payload could be null (a nested Option, void) or whose C#
// representation is not known to be non-null keep the case-record representation. Every site that
// constructs, matches or reads an Option goes through the helpers here.
public static partial class CSharpBackend
{
    private static readonly AsyncLocal<IReadOnlyDictionary<string, MirEnum>?> CurrentEnums = new();

    private sealed record NicheOption(MirEnum Definition, MirType Payload, bool IsValueType);

    private static NicheOption? FindNicheOption(MirType type)
    {
        if (type is not MirNamedType named
            || CurrentEnums.Value is not { } enums
            || !enums.TryGetValue(named.Identifier, out MirEnum? definition))
        {
            return null;
        }
        return NicheOptionFor(definition, enums);
    }

    private static NicheOption? NicheOptionFor(MirEnum definition, IReadOnlyDictionary<string, MirEnum> enums)
    {
        if (!definition.IsOption || definition.Cases.Count != 2)
        {
            return null;
        }
        MirEnumCase? some = definition.Cases.SingleOrDefault(candidate => candidate.PayloadFields.Count == 1);
        if (some is null)
        {
            return null;
        }
        MirType payload = some.PayloadFields[0].Type;
        if (IsCSharpValueType(payload))
        {
            return new NicheOption(definition, payload, IsValueType: true);
        }
        if (IsNeverNullReference(payload, enums))
        {
            return new NicheOption(definition, payload, IsValueType: false);
        }
        return null;
    }

    private static bool IsCSharpValueType(MirType type)
        => type is MirNamedType { Identifier: "int" or "long" or "float" or "number" or "boolean" } or MirResultType;

    // Allow-list: C# references that Copeland code never leaves null.
    private static bool IsNeverNullReference(MirType type, IReadOnlyDictionary<string, MirEnum> enums)
    {
        switch (type)
        {
            case MirNamedType { Identifier: "string" }:
            case MirArrayType:
            case MirRecordType:
            case MirMapType:
            case MirSetType:
            case MirCallableType:
                return true;
            case MirNamedType named:
                return enums.TryGetValue(named.Identifier, out MirEnum? definition) && !definition.IsOption;
            default:
                return false;
        }
    }

    private static string NicheOptionType(NicheOption niche) => MapType(niche.Payload) + "?";

    // Construction of one Option case from already-emitted payload values.
    private static string OptionCaseValue(MirType optionType, string caseName, IReadOnlyList<string> payload)
    {
        if (FindNicheOption(optionType) is { } niche)
        {
            string type = NicheOptionType(niche);
            return payload.Count == 0 ? $"(({type})null)" : $"(({type})({payload[0]}))";
        }
        string option = CSharpNameMangler.Mangle(optionType.Identifier);
        string caseType = $"{option}.{CSharpNameMangler.Mangle(caseName)}";
        return payload.Count == 0
            ? $"{caseType}.__Singleton"
            : $"(({option})new {caseType}({string.Join(", ", payload)}))";
    }

    // A C# pattern for one enum case, binding its payload to the given names.
    private static string EnumCasePattern(MirType enumType, string caseName, IReadOnlyList<string> bindings)
    {
        if (FindNicheOption(enumType) is { } niche)
        {
            bool isSome = niche.Definition.Cases.Single(candidate => candidate.Name == caseName).PayloadFields.Count == 1;
            if (!isSome)
            {
                return "null";
            }
            // On a nullable value type, { } binds the underlying value.
            return bindings.Count == 0 ? "{ }" : "{ } " + bindings[0];
        }
        string caseType = $"{CSharpNameMangler.Mangle(enumType.Identifier)}.{CSharpNameMangler.Mangle(caseName)}";
        return bindings.Count == 0 ? caseType + " _" : $"{caseType}({string.Join(", ", bindings.Select(binding => "var " + binding))})";
    }

    // Whether a value is one case, as a C# boolean expression.
    private static string EnumCaseTest(MirType enumType, string caseName, string subject)
    {
        if (FindNicheOption(enumType) is { } niche)
        {
            bool isSome = niche.Definition.Cases.Single(candidate => candidate.Name == caseName).PayloadFields.Count == 1;
            return isSome ? $"({subject} is not null)" : $"({subject} is null)";
        }
        return $"({subject} is {CSharpNameMangler.Mangle(enumType.Identifier)}.{CSharpNameMangler.Mangle(caseName)})";
    }

    // One payload field of a value already known to be the given case.
    private static string EnumPayloadRead(MirType enumType, string caseName, string fieldName, string subject)
    {
        if (FindNicheOption(enumType) is { } niche)
        {
            return niche.IsValueType ? $"({subject}).Value" : $"({subject})!";
        }
        string caseType = $"{CSharpNameMangler.Mangle(enumType.Identifier)}.{CSharpNameMangler.Mangle(caseName)}";
        return $"(({caseType})({subject})).{CSharpNameMangler.Mangle(fieldName)}";
    }
}
