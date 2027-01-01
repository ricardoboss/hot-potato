using HotPotato.Grammar;

namespace HotPotato.Syntax.Ast;

public sealed partial class AstBuilder
{
	private AstNode Local(SyntaxNode node)
	{
		var children = Rules(node).Select(Lower).ToList();
		if (Tokens(node).FirstOrDefault(token => token.Token?.Kind == SyntaxTokenKind.KeywordVar) is { } type)
			children.Insert(0, Make(type, AstKind.Type, "var"));
		if (Tokens(node).FirstOrDefault(token => token.Token?.Kind == SyntaxTokenKind.KeywordConst) is { } modifier)
			children.Insert(0, Make(modifier, AstKind.Modifier, "const"));

		return Make(node, AstKind.Variable, TokenText(node, SyntaxTokenKind.Identifier), children);
	}

	private AstNode Statement(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var keyword = FirstTokenKind(node);

		return keyword switch
		{
			SyntaxTokenKind.KeywordIf => Make(node, AstKind.If, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordWhile => Make(node, AstKind.While, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordFor => Make(node, AstKind.For, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordReturn => Make(node, AstKind.Return, children: rules.Select(Lower)),
			SyntaxTokenKind.KeywordYield => Make(node, AstKind.Yield, children: rules.Select(Lower)),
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
			_ when rules is [{ RuleKind: SyntaxRuleKind.LocalDeclaration or SyntaxRuleKind.Block }] =>
				Lower(rules[0]),
			_ => Make(node, AstKind.ExpressionStatement, children: rules.Select(Lower)),
		};
	}

	private AstNode MatchArm(SyntaxNode node) => Children(node, AstKind.MatchArm);

	private AstNode MatchBody(SyntaxNode node) =>
		Has(node, SyntaxTokenKind.KeywordReturn)
			? Make(node, AstKind.Return, children: Rules(node).Select(Lower))
			: Lower(Rules(node).Single());

	private AstNode DoErrorPattern(SyntaxNode node)
	{
		var tokens = Tokens(node).ToArray();
		var binding = tokens[^2];

		return Make(node,
			AstKind.DoErrorPattern,
			tokens[0].Token!.Text,
			[Lower(Rules(node).Single()), Make(binding, AstKind.Pattern, binding.Token!.Text)]);
	}

	private AstNode Pattern(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var name = rules.FirstOrDefault(rule => rule.RuleKind == SyntaxRuleKind.QualifiedName);

		return Make(node,
			AstKind.Pattern,
			name is null ? FirstToken(node) : Text(name),
			rules.Where(rule => rule.RuleKind == SyntaxRuleKind.Pattern).Select(Lower));
	}
}
