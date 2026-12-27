using HotPotato.Syntax;
using HotPotato.Tooling;
using Spectre.Console;

namespace HotPotato.Cli;

internal static class SyntaxTreeRenderer
{
    public static Tree Render(SyntaxNode root)
    {
        var tree = new Tree(Markup.Escape(SyntaxLabels.Describe(root)));
        foreach (var child in root.Children)
            Append(tree.AddNode(Label(child)), child);
        return tree;
    }

    private static void Append(TreeNode parent, SyntaxNode node)
    {
        foreach (var child in node.Children)
            Append(parent.AddNode(Label(child)), child);
    }

    private static string Label(SyntaxNode node)
    {
        var label = Markup.Escape(SyntaxLabels.Describe(node));
        return node.IsError ? $"[red]{label}[/]" : node.Token is not null ? $"[grey]{label}[/]" : label;
    }
}
