namespace HotPotato.Syntax.Ast;

public static partial class AstBuilder
{
	private static AstNode Local(SyntaxNode node)
	{
		var children = Rules(node).Select(Lower).ToList();
		if (Has(node, "var"))
			children.Insert(0, Make(node, AstKind.Type, "var"));
		if (Has(node, "const"))
			children.Insert(0, Make(node, AstKind.Modifier, "const"));

		return Make(node, AstKind.Variable, TokenText(node, "Identifier"), children);
	}

	private static AstNode Statement(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var keyword = FirstToken(node);

		return keyword switch
		{
			"if" or "while" or "for" or "return" or "break" or "continue" or "keep" =>
				Make(node, WrapperKind(keyword!), children: rules.Select(Lower)),
			"foreach" => Make(node, AstKind.Foreach, TokenText(node, "Identifier"), Has(node, "var") ? new[] { Make(Tokens(node).Single(token => token.Token!.Text == "var"), AstKind.Type, "var"), }.Concat(rules.Select(Lower)) : rules.Select(Lower)),
			_ when rules.Length == 1 && rules[0].Kind is "localDeclaration" or "block" => Lower(rules[0]),
			_ => Make(node, AstKind.ExpressionStatement, children: rules.Select(Lower)),
		};
	}

	private static AstNode MatchArm(SyntaxNode node)
	{
		var children = Rules(node).Select(Lower).ToArray();
		if (Has(node, "return"))
			return Make(node, AstKind.MatchArm, children: [children[0], Make(node, AstKind.Return, children: children.Skip(1)),]);

		return Make(node, AstKind.MatchArm, children: children);
	}

	private static AstNode Pattern(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var name = rules.FirstOrDefault(rule => rule.Kind == "qualifiedName");

		return Make(node, AstKind.Pattern, name is null ? FirstToken(node) : Text(name),
			rules.Where(rule => rule.Kind == "pattern").Select(Lower));
	}
}
