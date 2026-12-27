using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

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

    public static string Describe(AstNode node) => node.Value is { } value
        ? $"{node.Kind}: {DisplayText(value)}"
        : node.Kind;
}
