namespace HotPotato.Syntax.Ast;

public static partial class AstBuilder
{
    private static AstNode Declaration(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        var declaration = Lower(rules[^1]);
        var modifiers = rules[..^1].Select(Lower).ToList();
        if (Has(node, "static"))
            modifiers.Add(Make(node, "modifier", "static"));
        return declaration with { Span = node.Span, Children = [.. modifiers, .. declaration.Children] };
    }

    private static AstNode Declared(SyntaxNode node)
    {
        var kind = node.Kind switch
        {
            "typeDeclaration" => FirstToken(node)!,
            "functionDeclaration" => "function",
            "constructorDeclaration" => "constructor",
            "constantDeclaration" => "constant",
            "propertyDeclaration" => "property",
            "fieldDeclaration" => "field",
            "enumCase" => "case",
            "accessor" => "accessor",
            _ => throw new InvalidOperationException(node.Kind)
        };
        var name = node.Kind == "accessor"
            ? Tokens(node).Select(token => token.Token!.Text).First(text => text is "get" or "set" or "init")
            : TokenText(node, "Identifier");
        return Make(node, kind, name, Rules(node).Select(Lower));
    }

    private static AstNode Parameter(SyntaxNode node)
    {
        var name = TokenText(node, "Identifier") ?? (Has(node, "_") ? "_" : null);
        var children = Rules(node).Select(Lower).ToList();
        if (Has(node, "const"))
            children.Insert(0, Make(node, "modifier", "const"));
        return Make(node, node.Kind, name, children);
    }

    private static AstNode Type(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        var baseRule = rules.FirstOrDefault(rule => rule.Kind is "numericType" or "qualifiedName");
        var type = Make(node, "type", baseRule is null ? FirstToken(node) : Text(baseRule),
            rules.Where(rule => rule.Kind == "genericArguments").Select(Lower));
        foreach (var suffix in rules.Where(rule => rule.Kind == "typeSuffix"))
            type = Make(node, Has(suffix, "?") ? "nullableType" : "arrayType", children: new[] { type }.Concat(Rules(suffix).Select(Lower)));
        return type;
    }

    private static AstNode CallableType(SyntaxNode node)
    {
        var rules = Rules(node).ToArray();
        var type = Lower(rules.Single(rule => rule.Kind == "ordinaryType"));
        var modifiers = rules.TakeWhile(rule => rule.Kind != "ordinaryType").Select(Lower).ToArray();
        foreach (var suffix in rules.SkipWhile(rule => rule.Kind != "ordinaryType").Skip(1))
        {
            if (suffix.Kind == "callableSuffix")
            {
                var children = new[] { type }.Concat(Rules(suffix).Select(Lower));
                type = Make(node, "callableType", children: modifiers.Concat(children));
                modifiers = [];
            }
            else
                type = Make(node, Has(suffix, "?") ? "nullableType" : "arrayType", children: new[] { type }.Concat(Rules(suffix).Select(Lower)));
        }
        return type;
    }
}
