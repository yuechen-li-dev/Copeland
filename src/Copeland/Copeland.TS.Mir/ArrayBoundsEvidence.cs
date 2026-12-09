namespace Copeland.TS.Mir;

internal enum ArrayBoundsRequirement
{
    InBounds,
    BelowLength,
}

internal enum ArrayBoundsViolation
{
    NegativeIndex,
    IndexAtOrAboveLength,
}

/// <summary>Evidence applies only to this access within the analyzed function.</summary>
internal readonly record struct ArrayBoundsEvidence(
    MirFunction Function, MirExpression Access, ArrayBoundsRequirement Requirement);

internal readonly record struct ArrayBoundsRefutation(ArrayBoundsViolation Violation, int Index, int? Length = null);
