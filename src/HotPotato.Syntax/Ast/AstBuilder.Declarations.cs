using HotPotato.Grammar;

namespace HotPotato.Syntax.Ast;

public sealed partial class AstBuilder
{
	private AstNode Declaration(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var declaration = Lower(rules[^1]);
		var modifiers = rules[..^1].Select(Lower).ToList();
		if (Tokens(node).FirstOrDefault(token => token.Token?.Kind == SyntaxTokenKind.KeywordStatic) is { } modifier)
			modifiers.Add(Make(modifier, AstKind.Modifier, "static"));

		return declaration with
		{
			Span = node.Span,
			Children = [.. modifiers, .. declaration.Children],
		};
	}

	private AstNode Declared(SyntaxNode node, AstKind kind)
	{
		var name = kind == AstKind.Accessor
			? Tokens(node)
				.Select(token => token.Token!)
				.First(token =>
					token.Kind is SyntaxTokenKind.KeywordGet or SyntaxTokenKind.KeywordSet
						or SyntaxTokenKind.KeywordInit)
				.Text
			: TokenText(node, SyntaxTokenKind.Identifier);

		var children = Rules(node).Select(Lower).ToList();
		if (kind == AstKind.Accessor && Tokens(node).FirstOrDefault(token =>
			    token.Token?.Kind == SyntaxTokenKind.KeywordPrivate) is { } visibility)
			children.Insert(0, Make(visibility, AstKind.Visibility, "private"));

		foreach (var modifier in Tokens(node).Where(token => token.Token?.Kind is
		         SyntaxTokenKind.KeywordExternal or SyntaxTokenKind.KeywordAbstract or
		         SyntaxTokenKind.KeywordOverride or SyntaxTokenKind.KeywordVirtual))
			children.Insert(0, Make(modifier, AstKind.Modifier, modifier.Token!.Text));

		return Make(node, kind, name, children);
	}

	private AstNode PrimitiveDeclaration(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var integer = rules.FirstOrDefault(rule => rule.RuleKind == SyntaxRuleKind.IntegerType);

		return Make(node, AstKind.PrimitiveDeclaration, integer is null ? "bool" : Text(integer),
			rules.Where(rule => rule != integer).Select(Lower));
	}

	private AstNode Operator(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var symbol = rules.Single(rule => rule.RuleKind == SyntaxRuleKind.OperatorSymbol);
		var children = rules.Where(rule => rule != symbol).Select(Lower).ToList();
		if (Tokens(node).FirstOrDefault(token => token.Token?.Kind == SyntaxTokenKind.KeywordAbstract) is { } modifier)
			children.Insert(0, Make(modifier, AstKind.Modifier, "abstract"));

		return Make(node, AstKind.Operator, Text(symbol), children);
	}

	private AstNode Parameter(SyntaxNode node, AstKind kind)
	{
		var name = TokenText(node, SyntaxTokenKind.Identifier) ?? (Has(node, "_") ? "_" : null);
		var children = Rules(node).Select(Lower).ToList();
		if (Tokens(node).FirstOrDefault(token => token.Token?.Kind == SyntaxTokenKind.KeywordConst) is { } modifier)
			children.Insert(0, Make(modifier, AstKind.Modifier, "const"));

		return Make(node, kind, name, children);
	}

	private AstNode Type(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var baseRule = rules.FirstOrDefault(rule =>
			rule.RuleKind is SyntaxRuleKind.NumericType or SyntaxRuleKind.QualifiedName);
		var type = Make(node,
			AstKind.Type,
			baseRule is null ? FirstToken(node) : Text(baseRule),
			rules.Where(rule => rule.RuleKind == SyntaxRuleKind.GenericArguments).Select(Lower));
		foreach (var suffix in rules.Where(rule => rule.RuleKind == SyntaxRuleKind.TypeSuffix))
			type = Make(node,
				Has(suffix, "?") ? AstKind.NullableType : AstKind.ArrayType,
				children: new[]
				{
					type,
				}.Concat(Rules(suffix).Select(Lower)));

		return type;
	}

	private AstNode CallableType(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var type = Lower(rules.Single(rule => rule.RuleKind == SyntaxRuleKind.OrdinaryType));
		var modifiers = rules.TakeWhile(rule => rule.RuleKind != SyntaxRuleKind.OrdinaryType).Select(Lower).ToArray();

		foreach (var suffix in rules.SkipWhile(rule => rule.RuleKind != SyntaxRuleKind.OrdinaryType).Skip(1))
		{
			if (suffix.RuleKind == SyntaxRuleKind.CallableSuffix)
			{
				var children = new[]
				{
					type,
				}.Concat(Rules(suffix).Select(Lower));
				type = Make(node, AstKind.CallableType, children: modifiers.Concat(children));
				modifiers = [];
			}
			else
				type = Make(node,
					Has(suffix, "?") ? AstKind.NullableType : AstKind.ArrayType,
					children: new[]
					{
						type,
					}.Concat(Rules(suffix).Select(Lower)));
		}

		return type;
	}
}
