using HotPotato.Grammar;

namespace HotPotato.Syntax.Ast;

public sealed partial class AstBuilder
{
	private AstNode Assignment(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();

		return Make(node, AstKind.Assignment, Text(rules[1]), [Lower(rules[0]), Lower(rules[2])]);
	}

	private AstNode Conditional(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();

		return rules.Length == 1 ? Lower(rules[0]) : Make(node, AstKind.Conditional, children: rules.Select(Lower));
	}

	private AstNode Binary(SyntaxNode node)
	{
		var left = Lower(node.Children[0]);

		for (var index = 1; index < node.Children.Count; index += 2)
		{
			var op = Text(node.Children[index]);
			var right = Lower(node.Children[index + 1]);
			left = new(AstKind.Binary,
				Cover(node.Children[0].Span, node.Children[index + 1].Span),
				op,
				[left, right]);
		}

		return left;
	}

	private AstNode Unary(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();

		if (rules is [{ RuleKind: SyntaxRuleKind.PostfixExpression, } postfix])
			return Lower(postfix);

		if (rules is [{ RuleKind: SyntaxRuleKind.CastType, } cast, var operand])
			return Make(node, AstKind.Cast, Text(cast), [Lower(operand)]);

		return Make(node,
			AstKind.Unary,
			string.Join(" ", Tokens(node).Select(token => token.Token!.Text)),
			rules.Select(Lower));
	}

	private AstNode Postfix(SyntaxNode node)
	{
		var parts = Rules(node).ToArray();
		var result = Lower(parts[0]);

		foreach (var part in parts.Skip(1))
		{
			var prefix = FirstToken(part);
			var children = new[]
			{
				result,
			}.Concat(Rules(part).Select(Lower));
			result = prefix switch
			{
				"." => Make(part, AstKind.MemberAccess, TokenText(part, SyntaxTokenKind.Identifier), children),
				"[" => Make(part, AstKind.IndexAccess, children: children),

				_ => Make(part, AstKind.Call, children: children),
			};
			result = result with
			{
				Span = Cover(parts[0].Span, part.Span),
			};
		}

		return result;
	}

	private AstNode GenericTypeReceiver(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();
		var receiver = Make(rules[0], AstKind.Type, Text(rules[0]), [Lower(rules[1])]);

		return Make(node,
			AstKind.MemberAccess,
			Tokens(node).Last().Token!.Text,
			[receiver]);
	}

	private AstNode Primary(SyntaxNode node)
	{
		var rules = Rules(node).ToArray();

		if (rules is
		    [
			    {
				    RuleKind: SyntaxRuleKind.TypedNumericLiteral or SyntaxRuleKind.MatchExpression
				    or SyntaxRuleKind.GenericTypeReceiver or SyntaxRuleKind.DoMatchExpression
				    or SyntaxRuleKind.IfExpression,
			    } literal,
		    ])
			return Lower(literal);

		var first = Tokens(node).First();

		return first.Token!.Text switch
		{
			"(" => Lower(rules.Single()),
			"[" => Make(node, AstKind.Array, children: rules.Select(Lower)),
			"new" => Make(node, AstKind.New, children: rules.Select(Lower)),
			"_" => Make(node, AstKind.Discard),
			_ when first.Token.Kind == SyntaxTokenKind.InterpolatedString => Make(node,
				AstKind.InterpolatedString,
				children: InterpolationParser.Parse(first.Token, [])
					.Select(part => new AstNode(part.Kind, part.Span, part.Value, []))),
			_ when first.Token.Kind == SyntaxTokenKind.Identifier => Make(node, AstKind.Identifier, first.Token.Text),
			_ => Make(node, AstKind.Literal, first.Token.Text),
		};
	}
}
