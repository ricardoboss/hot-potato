using HotPotato.Syntax;

namespace HotPotato.Tooling.Formatting;

internal sealed class FormattingHints
{
    private readonly HashSet<int> tightBefore = [];
    private readonly HashSet<int> tightAfter = [];

    public FormattingHints(SyntaxNode root) => Visit(root);

    public bool TightBefore(SyntaxToken token) => tightBefore.Contains(token.Span.Start);
    public bool TightAfter(SyntaxToken token) => tightAfter.Contains(token.Span.Start);

    private void Visit(SyntaxNode node)
    {
        var tokens = node.Children.Where(child => child.Token is not null).Select(child => child.Token!).ToArray();

        if (node.Kind is "genericArguments" or "genericParameters" or "typedNumericLiteral")
        {
            foreach (var token in tokens)
            {
                if (token.Text == "<")
                {
                    if (node.Kind != "typedNumericLiteral")
                        tightBefore.Add(token.Span.Start);
                    tightAfter.Add(token.Span.Start);
                }
                else if (token.Text == ">")
                {
                    tightBefore.Add(token.Span.Start);
                    if (node.Kind == "typedNumericLiteral")
                        tightAfter.Add(token.Span.Start);
                }
            }
        }

        if (node.Kind is "typeSuffix" or "postfixPart")
            foreach (var token in tokens.Where(token => token.Text is "[" or "?"))
                tightBefore.Add(token.Span.Start);

        if (node.Kind is "shiftOperator" or "assignmentOperator" && tokens.Length == 2)
            tightBefore.Add(tokens[1].Span.Start);

        if (node.Kind == "incrementStatement")
        {
            var token = tokens.Single();
            if (node.Children[0].Token is not null)
                tightAfter.Add(token.Span.Start);
            else
                tightBefore.Add(token.Span.Start);
        }

        if (node.Kind == "callableSuffix")
            foreach (var token in tokens.Where(token => token.Text == "("))
                tightBefore.Add(token.Span.Start);

        if (node.Kind == "unaryExpression")
            foreach (var token in tokens.Where(token => token.Text is "!" or "~" or "+" or "-" or ")"))
                tightAfter.Add(token.Span.Start);

        foreach (var child in node.Children)
            Visit(child);
    }
}
