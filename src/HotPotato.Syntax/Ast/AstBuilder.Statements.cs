namespace HotPotato.Syntax.Ast;

public static partial class AstBuilder
{
    private static AstNode Local(SyntaxNode node)
    {
        var children = Rules(node).Select(Lower).ToList();
        if (Has(node, "var"))
            children.Insert(0, Make(node, "type", "var"));
        if (Has(node, "const"))
            children.Insert(0, Make(node, "modifier", "const"));
        return Make(node, "variable", TokenText(node, "Identifier"), children);
    }

    private static AstNode Statement(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        var keyword = FirstToken(node);
        return keyword switch
        {
            "if" or "while" or "for" or "return" or "break" or "continue" or "keep" =>
                Make(node, keyword, children: rules.Select(Lower)),
            "foreach" => Make(node, "foreach", TokenText(node, "Identifier"), Has(node, "var") ? new[] { Make(Tokens(node).Single(token => token.Token!.Text == "var"), "type", "var") }.Concat(rules.Select(Lower)) : rules.Select(Lower)),
            _ when rules.Length == 1 && rules[0].Kind is "localDeclaration" or "block" => Lower(rules[0]),
            _ => Make(node, "expressionStatement", children: rules.Select(Lower))
        };
    }

    private static AstNode MatchArm(SyntaxNode node)
    {
        var children = Rules(node).Select(Lower).ToArray();
        if (Has(node, "return"))
            return Make(node, "matchArm", children: [children[0], Make(node, "return", children: children.Skip(1))]);
        return Make(node, "matchArm", children: children);
    }

    private static AstNode Pattern(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        var name = rules.FirstOrDefault(rule => rule.Kind == "qualifiedName");
        return Make(node, "pattern", name is null ? FirstToken(node) : Text(name),
            rules.Where(rule => rule.Kind == "pattern").Select(Lower));
    }
}
