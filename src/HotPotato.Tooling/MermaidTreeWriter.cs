using System.Globalization;
using System.Text;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Tooling;

public static class MermaidTreeWriter
{
    public static string Write(SyntaxNode root) => Write(root, SyntaxLabels.Describe, node => node.Children);

    public static string Write(AstNode root) => Write(root, SyntaxLabels.Describe, node => node.Children);

    private static string Write<T>(T root, Func<T, string> label, Func<T, IReadOnlyList<T>> children)
    {
        var builder = new StringBuilder("flowchart LR\n");
        var nextId = 0;
        Append(root, null);
        return builder.ToString();

        void Append(T node, int? parent)
        {
            var id = nextId++;
            builder.Append("    n").Append(id).Append("[\"")
                .Append(Escape(label(node))).AppendLine("\"]");
            if (parent is { } parentId)
                builder.Append("    n").Append(parentId).Append(" --> n").AppendLine(id.ToString(CultureInfo.InvariantCulture));

            foreach (var child in children(node))
                Append(child, id);
        }
    }

    private static string Escape(string value)
    {
        var builder = new StringBuilder();
        foreach (var character in value)
        {
            if (character is '"' or '#' or '&' or '<' or '>' or '\\' or (char)96)
                builder.Append('#').Append(((int)character).ToString(CultureInfo.InvariantCulture)).Append(';');
            else
                builder.Append(character);
        }
        return builder.ToString();
    }
}
