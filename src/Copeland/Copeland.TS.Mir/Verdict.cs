namespace Copeland.TS.Mir;

internal enum VerdictKind : byte
{
    Unknown,
    Proven,
    Disproven,
}

/// <summary>A compiler analysis result with a payload only for the selected outcome.</summary>
internal readonly struct Verdict<TEvidence, TRefutation>
{
    private readonly TEvidence _evidence;
    private readonly TRefutation _refutation;

    private Verdict(VerdictKind kind, TEvidence evidence, TRefutation refutation)
    {
        Kind = kind;
        _evidence = evidence;
        _refutation = refutation;
    }

    public VerdictKind Kind { get; }

    public static Verdict<TEvidence, TRefutation> Unknown => default;

    public static Verdict<TEvidence, TRefutation> Proven(TEvidence evidence)
        => new(VerdictKind.Proven, evidence, default!);

    public static Verdict<TEvidence, TRefutation> Disproven(TRefutation refutation)
        => new(VerdictKind.Disproven, default!, refutation);

    public bool TryGetEvidence([global::System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out TEvidence evidence)
    {
        evidence = _evidence;
        return Kind == VerdictKind.Proven;
    }

    public bool TryGetRefutation([global::System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out TRefutation refutation)
    {
        refutation = _refutation;
        return Kind == VerdictKind.Disproven;
    }
}
