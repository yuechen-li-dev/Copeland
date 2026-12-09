namespace Copeland.TS.Syntax;

public sealed record RuntimeMatchStatementSyntax(
    SyntaxToken MatchKeyword,
    ExpressionSyntax Expression,
    SyntaxToken OpenBraceToken,
    IReadOnlyList<StaticMatchArmSyntax> Arms,
    SyntaxToken CloseBraceToken) : StatementSyntax
{
    public override SyntaxKind Kind => SyntaxKind.RuntimeMatchStatement;

    public override IEnumerable<object> GetChildren()
    {
        yield return MatchKeyword;
        yield return Expression;
        yield return OpenBraceToken;
        foreach (var arm in Arms)
        {
            yield return arm;
        }
        yield return CloseBraceToken;
    }
}

public sealed record TransitionMatchStatementSyntax(
    SyntaxToken TransitionKeyword,
    RuntimeMatchStatementSyntax Match,
    SyntaxToken? SemicolonToken) : StatementSyntax
{
    public override SyntaxKind Kind => SyntaxKind.TransitionMatchStatement;

    public override IEnumerable<object> GetChildren()
    {
        yield return TransitionKeyword;
        yield return Match;
        if (SemicolonToken is not null) yield return SemicolonToken;
    }
}
