using HotPotato.Syntax;

namespace HotPotato.Tooling;

public static class SyntaxLabels
{
    public static string DisplayText(string text) => text
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\r", "\\r", StringComparison.Ordinal)
        .Replace("\n", "\\n", StringComparison.Ordinal)
        .Replace("\t", "\\t", StringComparison.Ordinal);

    public static string Describe(SyntaxNode node) => node.Token is { } token
        ? $"{node.Kind}: {DisplayText(token.Text)}"
        : node.Kind;
}
