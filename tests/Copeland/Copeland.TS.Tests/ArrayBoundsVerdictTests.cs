using Copeland.TS.Compiler;
using Copeland.TS.Mir;
using Xunit;

namespace Copeland.TS.Tests;

public sealed class ArrayBoundsVerdictTests
{
    [Fact]
    public void Access_evidence_is_scoped_and_retains_partial_proofs()
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir("""
            function guarded(length: int, index: int): int {
                const values: MutableArray<int> = MutableArray<int>(length);
                if (index < 0 || index >= values.length) {
                    return -1;
                }
                return values[index];
            }

            function partial(length: int, index: int): int {
                const values: MutableArray<int> = MutableArray<int>(length);
                if (index < values.length) {
                    return values[index];
                }
                return -1;
            }

            function reassigned(length: int, first: int, replacement: int): int {
                const values: MutableArray<int> = MutableArray<int>(length);
                let index: int = first;
                if (index < 0 || index >= values.length) {
                    return -1;
                }
                index = replacement;
                return values[index];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        MirProgram program = compilation.MirCompilation!.Program!;
        var bounds = new MirFixedArrayBounds();

        MirFunction guarded = Assert.Single(program.Functions, function => function.Name == "guarded");
        var returned = Assert.IsType<MirReturnStatement>(guarded.Body[^1]);
        var access = Assert.IsType<MirMutableArrayElementAccessExpression>(returned.Expression);
        var verdict = bounds.GetVerdict(guarded, access);
        Assert.Equal(VerdictKind.Proven, verdict.Kind);
        Assert.True(verdict.TryGetEvidence(out ArrayBoundsEvidence evidence));
        Assert.Same(guarded, evidence.Function);
        Assert.Same(access, evidence.Access);
        Assert.Equal(ArrayBoundsRequirement.InBounds, evidence.Requirement);
        Assert.False(verdict.TryGetRefutation(out _));

        MirFunction partial = Assert.Single(program.Functions, function => function.Name == "partial");
        var branch = Assert.Single(partial.Body.OfType<MirIfStatement>());
        var partialReturn = Assert.IsType<MirReturnStatement>(Assert.Single(branch.ThenStatements));
        var partialAccess = Assert.IsType<MirMutableArrayElementAccessExpression>(partialReturn.Expression);
        Assert.Equal(VerdictKind.Unknown, bounds.GetVerdict(partial, partialAccess).Kind);
        Assert.True(bounds.GetVerdict(partial, partialAccess, ArrayBoundsRequirement.BelowLength).TryGetEvidence(out var upper));
        Assert.Equal(ArrayBoundsRequirement.BelowLength, upper.Requirement);
        Assert.Equal(VerdictKind.Unknown, bounds.GetVerdict(partial, access).Kind);

        MirFunction reassigned = Assert.Single(program.Functions, function => function.Name == "reassigned");
        var read = Assert.IsType<MirReturnStatement>(reassigned.Body[^1]);
        var afterAssignment = Assert.IsType<MirMutableArrayElementAccessExpression>(read.Expression);
        var missing = bounds.GetVerdict(reassigned, afterAssignment);
        Assert.Equal(VerdictKind.Unknown, missing.Kind);
        Assert.False(missing.TryGetEvidence(out _));
        Assert.False(missing.TryGetRefutation(out _));
    }

    [Theory]
    [InlineData("-1", -1, null)]
    [InlineData("4", 4, 4)]
    public void Literal_counterexamples_carry_the_index_and_exact_length_when_required(
        string expression, int index, int? length)
    {
        CopelandCompilation compilation = CopelandCompiler.CompileToMir($$"""
            function run(): int {
                const values: MutableArray<int> = MutableArray<int>(4);
                return values[{{expression}}];
            }
            """);
        Assert.True(compilation.Success, string.Join(Environment.NewLine, compilation.Diagnostics));
        MirFunction function = Assert.Single(compilation.MirCompilation!.Program!.Functions);
        var returned = Assert.IsType<MirReturnStatement>(function.Body[^1]);
        var access = Assert.IsType<MirMutableArrayElementAccessExpression>(returned.Expression);

        var bounds = new MirFixedArrayBounds();
        var verdict = bounds.GetVerdict(function, access);
        Assert.Equal(VerdictKind.Disproven, verdict.Kind);
        Assert.False(verdict.TryGetEvidence(out _));
        Assert.True(verdict.TryGetRefutation(out ArrayBoundsRefutation refutation));
        Assert.Equal(index < 0 ? ArrayBoundsViolation.NegativeIndex : ArrayBoundsViolation.IndexAtOrAboveLength,
            refutation.Violation);
        Assert.Equal(index, refutation.Index);
        Assert.Equal(length, refutation.Length);
        var upper = bounds.GetVerdict(function, access, ArrayBoundsRequirement.BelowLength);
        Assert.Equal(index < 0 ? VerdictKind.Unknown : VerdictKind.Disproven, upper.Kind);
    }
}
