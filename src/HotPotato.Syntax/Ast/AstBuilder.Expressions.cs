namespace HotPotato.Syntax.Ast;

public static partial class AstBuilder
{
    private static AstNode Assignment(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        return Make(node, "assignment", Text(rules[1]), [Lower(rules[0]), Lower(rules[2])]);
    }

    private static AstNode Conditional(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        return rules.Length == 1 ? Lower(rules[0]) : Make(node, "conditional", children: rules.Select(Lower));
    }

    private static AstNode Binary(SyntaxNode node)
    {
        var left = Lower(node.Children[0]);
        for (var index = 1; index < node.Children.Count; index += 2)
        {
            var op = Text(node.Children[index]);
            var right = Lower(node.Children[index + 1]);
            left = new AstNode("binary", Cover(node.Children[0].Span, node.Children[index + 1].Span), op, [left, right]);
        }
        return left;
    }

    private static AstNode Unary(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        if (rules.Length == 1 && rules[0].Kind == "postfixExpression")
            return Lower(rules[0]);
        if (rules.Length == 2 && rules[0].Kind == "castType")
            return Make(node, "cast", Text(rules[0]), [Lower(rules[1])]);
        return Make(node, "unary", string.Join(" ", Tokens(node).Select(token => token.Token!.Text)), rules.Select(Lower));
    }

    private static AstNode Postfix(SyntaxNode node)
    {
        var parts = Rules(node).ToArray();
        var result = Lower(parts[0]);
        foreach (var part in parts.Skip(1))
        {
            var prefix = FirstToken(part);
            var children = new[] { result }.Concat(Rules(part).Select(Lower));
            result = prefix switch
            {
                "." => Make(part, "memberAccess", TokenText(part, "Identifier"), children),
                "[" => Make(part, "indexAccess", children: children),

                _ => Make(part, "call", children: children)
            };
            result = result with { Span = Cover(parts[0].Span, part.Span) };
        }
        return result;
    }

    private static AstNode Primary(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        if (rules.Length == 1 && rules[0].Kind is "typedNumericLiteral" or "matchExpression")
            return Lower(rules[0]);
        var first = Tokens(node).First();
        return first.Token!.Text switch
        {
            "(" => Lower(rules.Single()),
            "[" => Make(node, "array", children: rules.Select(Lower)),
            "new" => Make(node, "new", children: rules.Select(Lower)),
            "_" => Make(node, "discard"),
            _ when first.Kind == "InterpolatedString" => Make(node, "interpolatedString", children: InterpolationParser.Parse(first.Token, []).Select(part => new AstNode(part.Kind, part.Span, part.Value, []))),
            _ when first.Kind == "Identifier" => Make(node, "identifier", first.Token.Text),
            _ => Make(node, "literal", first.Token.Text)
        };
    }
}
