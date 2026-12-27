using HotPotato.Syntax.Ast;
using HotPotato.Tooling;
using Spectre.Console;

namespace HotPotato.Cli;

internal static class AstTreeRenderer
{
    public static Tree Render(AstNode root)
    {
        var tree = new Tree(Label(root));
        foreach (var child in root.Children)
            Append(tree.AddNode(Label(child)), child);
        return tree;
    }

    private static void Append(TreeNode parent, AstNode node)
    {
        foreach (var child in node.Children)
            Append(parent.AddNode(Label(child)), child);
    }

    private static string Label(AstNode node) => node.Value is { } value
        ? $"{Markup.Escape(node.Kind)}: [grey]{Markup.Escape(SyntaxLabels.DisplayText(value))}[/]"
        : Markup.Escape(node.Kind);
}
