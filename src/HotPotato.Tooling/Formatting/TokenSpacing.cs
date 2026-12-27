using HotPotato.Syntax;

namespace HotPotato.Tooling.Formatting;

internal static class TokenSpacing
{
    private static readonly HashSet<string> JoinedOperators =
    [
        "++", "--", "==", "!=", "<=", ">=", "&&", "||", "+=", "-=", "*=", "/=", "%=", "=>", "//", "/*"
    ];

    public static bool NeedsSpace(SyntaxToken previous, SyntaxToken next, FormattingHints hints)
    {
        if (previous.Kind is "LineComment" or "BlockComment" || next.Kind is "LineComment" or "BlockComment")
            return true;

        // Never introduce a different token by joining distinct operators.
        if (previous.Text.Length > 0 && next.Text.Length > 0 &&
            JoinedOperators.Contains($"{previous.Text[^1]}{next.Text[0]}"))
            return true;

        if (hints.TightBefore(next) || hints.TightAfter(previous))
            return false;

        if (next.Text is "," or ";" or ")" or "]" or "." || previous.Text is "(" or "[" or ".")
            return false;

        if (previous.Text == "{" && next.Text == "}")
            return false;

        if (next.Text == "(" && (previous.Kind == "Identifier" || previous.Text is ")" or "]" or ">"))
            return false;

        return true;
    }
}
