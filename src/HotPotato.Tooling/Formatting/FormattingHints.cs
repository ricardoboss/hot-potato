using HotPotato.Grammar;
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

		if (node.RuleKind is SyntaxRuleKind.GenericArguments or SyntaxRuleKind.GenericParameters or SyntaxRuleKind.TypedNumericLiteral)
		{
			foreach (var token in tokens)
			{
				if (token.Text == "<")
				{
					if (node.RuleKind != SyntaxRuleKind.TypedNumericLiteral)
						_ = tightBefore.Add(token.Span.Start);
					_ = tightAfter.Add(token.Span.Start);
				}
				else if (token.Text == ">")
				{
					_ = tightBefore.Add(token.Span.Start);
					if (node.RuleKind == SyntaxRuleKind.TypedNumericLiteral)
						_ = tightAfter.Add(token.Span.Start);
				}
			}
		}

		if (node.RuleKind is SyntaxRuleKind.TypeSuffix or SyntaxRuleKind.PostfixPart)
			foreach (var token in tokens.Where(token => token.Text is "[" or "?"))
				_ = tightBefore.Add(token.Span.Start);

		if (node.RuleKind is SyntaxRuleKind.ShiftOperator or SyntaxRuleKind.AssignmentOperator && tokens.Length == 2)
			_ = tightBefore.Add(tokens[1].Span.Start);

		if (node.RuleKind == SyntaxRuleKind.IncrementStatement)
		{
			var token = tokens.Single();
			if (node.Children[0].Token is not null)
				_ = tightAfter.Add(token.Span.Start);
			else
				_ = tightBefore.Add(token.Span.Start);
		}

		if (node.RuleKind == SyntaxRuleKind.CallableSuffix)
			foreach (var token in tokens.Where(token => token.Text == "("))
				_ = tightBefore.Add(token.Span.Start);

		if (node.RuleKind == SyntaxRuleKind.UnaryExpression)
			foreach (var token in tokens.Where(token => token.Text is "!" or "~" or "+" or "-" or ")"))
				_ = tightAfter.Add(token.Span.Start);

		foreach (var child in node.Children)
			Visit(child);
	}
}
