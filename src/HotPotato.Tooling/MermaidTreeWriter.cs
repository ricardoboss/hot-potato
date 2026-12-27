using System.Globalization;
using System.Text;
using HotPotato.Syntax;

namespace HotPotato.Tooling;

public static class MermaidTreeWriter
{
    public static string Write(SyntaxNode root)
    {
        var builder = new StringBuilder("flowchart TD\n");
        var nextId = 0;
        Append(root, null);
        return builder.ToString();

        void Append(SyntaxNode node, int? parent)
        {
            var id = nextId++;
            builder.Append("    n").Append(id).Append("[\"")
                .Append(Escape(SyntaxLabels.Describe(node))).AppendLine("\"]");
            if (parent is { } parentId)
                builder.Append("    n").Append(parentId).Append(" --> n").AppendLine(id.ToString(CultureInfo.InvariantCulture));

            foreach (var child in node.Children)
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
