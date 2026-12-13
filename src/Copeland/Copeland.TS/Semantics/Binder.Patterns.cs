using Copeland.TS.Syntax;

namespace Copeland.TS.Semantics;

public static partial class Binder
{
    private sealed partial class BinderImpl
    {
        // String.Matches(text, "pattern") returns every non-overlapping match, like JavaScript's
        // text.match(/pattern/g). The pattern is a string literal checked here against the subset
        // that JavaScript RegExp and .NET Regex (ECMAScript mode) read identically: literal
        // characters and escapes, character classes with ranges, \d \D \w \W, greedy quantifiers,
        // groups, alternation and anchors. '.', \s and lazy quantifiers differ between the engines
        // and are rejected.
        private bool ValidatePortablePattern(ExpressionSyntax argument)
        {
            if (argument is not LiteralExpressionSyntax { LiteralToken.Kind: SyntaxKind.StringToken, LiteralToken.Value: string pattern } literal)
            {
                Report("COPE-PATTERN-0001", "String.Matches needs its pattern as a string literal, so the compiler can check it.", AnchorToken(argument));
                return false;
            }
            string? problem = FindPatternProblem(pattern);
            if (problem is null)
            {
                return true;
            }
            Report("COPE-PATTERN-0002", $"Pattern \"{pattern}\" is outside the portable subset: {problem}.", literal.LiteralToken);
            return false;
        }

        private static string? FindPatternProblem(string pattern)
        {
            if (pattern.Length == 0)
            {
                return "an empty pattern matches nothing useful";
            }
            int depth = 0;
            bool inClass = false;
            bool canQuantify = false;
            for (int index = 0; index < pattern.Length; index++)
            {
                char current = pattern[index];
                if (current == '\\')
                {
                    if (index + 1 >= pattern.Length)
                    {
                        return "it ends with a lone backslash";
                    }
                    char escaped = pattern[++index];
                    if (escaped is 's' or 'S' or 'b' or 'B')
                    {
                        return $"\\{escaped} differs between JavaScript and .NET";
                    }
                    if (char.IsLetterOrDigit(escaped) && escaped is not ('d' or 'D' or 'w' or 'W' or 'n' or 't' or 'r'))
                    {
                        return $"\\{escaped} is not a portable escape";
                    }
                    canQuantify = !inClass;
                    continue;
                }
                if (inClass)
                {
                    if (current == ']')
                    {
                        inClass = false;
                        canQuantify = true;
                    }
                    else if (current == '[')
                    {
                        return "a '[' inside a character class must be escaped";
                    }
                    continue;
                }
                switch (current)
                {
                    case '[':
                        inClass = true;
                        if (index + 1 < pattern.Length && pattern[index + 1] == ']')
                        {
                            return "an empty character class";
                        }
                        break;
                    case '.':
                        return "'.' matches different line breaks in JavaScript and .NET; use a character class such as [^\\n]";
                    case '(':
                        if (index + 1 < pattern.Length && pattern[index + 1] == '?'
                            && !(index + 2 < pattern.Length && pattern[index + 2] == ':'))
                        {
                            return "only (?: ) groups are portable; lookaround and named groups are not";
                        }
                        if (index + 2 < pattern.Length && pattern[index + 1] == '?')
                        {
                            index += 2;
                        }
                        depth++;
                        canQuantify = false;
                        break;
                    case ')':
                        if (depth == 0)
                        {
                            return "an unmatched ')'";
                        }
                        depth--;
                        canQuantify = true;
                        break;
                    case '*':
                    case '+':
                    case '?':
                    case '{':
                        if (!canQuantify)
                        {
                            return $"'{current}' has nothing to repeat";
                        }
                        if (current == '{')
                        {
                            int close = pattern.IndexOf('}', index);
                            if (close < 0 || !IsRepeatCount(pattern[(index + 1)..close]))
                            {
                                return "'{' must be a repeat count such as {2} or {1,3}";
                            }
                            index = close;
                        }
                        if (index + 1 < pattern.Length && pattern[index + 1] is '?' or '+')
                        {
                            return "lazy and possessive quantifiers are not portable";
                        }
                        canQuantify = false;
                        break;
                    case '|':
                    case '^':
                    case '$':
                        canQuantify = false;
                        break;
                    case '}':
                    case ']':
                        return $"an unmatched '{current}'";
                    default:
                        canQuantify = true;
                        break;
                }
            }
            if (inClass)
            {
                return "an unclosed character class";
            }
            return depth == 0 ? null : "an unclosed group";
        }

        private static bool IsRepeatCount(string text)
        {
            string[] parts = text.Split(',');
            if (parts.Length > 2 || parts[0].Length == 0 || !parts[0].All(char.IsAsciiDigit))
            {
                return false;
            }
            return parts.Length == 1 || parts[1].All(char.IsAsciiDigit);
        }
    }
}
