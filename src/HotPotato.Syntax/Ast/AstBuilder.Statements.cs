using HotPotato.Grammar;

namespace HotPotato.Syntax.Ast;

public static partial class AstBuilder
{
	private static AstNode Local(SyntaxNode node)
	{
		var children = Rules(node).Select(Lower).ToList();
		if (Has(node, SyntaxTokenKind.KeywordVar))
			children.Insert(0, Make(node, AstKind.Type, "var"));
		if (Has(node, SyntaxTokenKind.KeywordConst))
			children.Insert(0, Make(node, AstKind.Modifier, "const"));

		return Make(node, AstKind.Variable, TokenText(node, SyntaxTokenKind.Identifier), children);
	}

	private static AstNode Statement(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var keyword = FirstTokenKind(node);

		return keyword switch
		{
			SyntaxTokenKind.KeywordIf => Make(node, AstKind.If, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordWhile => Make(node, AstKind.While, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordFor => Make(node, AstKind.For, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordReturn => Make(node, AstKind.Return, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordBreak => Make(node, AstKind.Break, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordContinue => Make(node, AstKind.Continue, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordKeep => Make(node, AstKind.Keep, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordForeach => Make(node,
				AstKind.Foreach,
				TokenText(node, SyntaxTokenKind.Identifier),
				Has(node, SyntaxTokenKind.KeywordVar)
					? new[]
					{
						Make(Tokens(node).Single(token => token.Token!.Kind == SyntaxTokenKind.KeywordVar),
							AstKind.Type,
							"var"),
					}.Concat(rules.Select(Lower))
					: rules.Select(Lower)),
			_ when rules.Length == 1 && rules[0].RuleKind is SyntaxRuleKind.LocalDeclaration or SyntaxRuleKind.Block =>
				Lower(rules[0]),
			_ => Make(node, AstKind.ExpressionStatement, children: rules.Select(Lower)),
		};
	}

	private static AstNode MatchArm(SyntaxNode node)
	{
		var children = Rules(node).Select(Lower).ToArray();

		if (Has(node, SyntaxTokenKind.KeywordReturn))
			return Make(node,
				AstKind.MatchArm,
				children: [children[0], Make(node, AstKind.Return, children: children.Skip(1))]);

		return Make(node, AstKind.MatchArm, children: children);
	}

	private static AstNode Pattern(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var name = rules.FirstOrDefault(rule => rule.RuleKind == SyntaxRuleKind.QualifiedName);

		return Make(node,
			AstKind.Pattern,
			name is null ? FirstToken(node) : Text(name),
			rules.Where(rule => rule.RuleKind == SyntaxRuleKind.Pattern).Select(Lower));
	}
}
