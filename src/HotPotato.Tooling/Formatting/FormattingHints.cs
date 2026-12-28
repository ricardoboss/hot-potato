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
		if (node.RuleKind is null)
			return;

		var tokens = node.Children.Where(child => child.Token is not null).Select(child => child.Token!).ToArray();

		switch (node.RuleKind)
		{
			case SyntaxRuleKind.GenericArguments:
			case SyntaxRuleKind.GenericParameters:
			case SyntaxRuleKind.TypedNumericLiteral:
				MarkAngles(tokens, node.RuleKind == SyntaxRuleKind.TypedNumericLiteral);

				break;
			case SyntaxRuleKind.TypeSuffix:
			case SyntaxRuleKind.PostfixPart:
				foreach (var token in tokens.Where(token => token.Text is "[" or "?"))
					_ = tightBefore.Add(token.Span.Start);

				break;
			case SyntaxRuleKind.ShiftOperator or SyntaxRuleKind.AssignmentOperator when tokens.Length == 2:
				_ = tightBefore.Add(tokens[1].Span.Start);

				break;
			case SyntaxRuleKind.IncrementStatement:
				var adjacent = node.Children[0].Token is not null ? tightAfter : tightBefore;
				_ = adjacent.Add(tokens.Single().Span.Start);

				break;
			case SyntaxRuleKind.CallableSuffix:
				foreach (var token in tokens.Where(token => token.Text == "("))
					_ = tightBefore.Add(token.Span.Start);

				break;
			case SyntaxRuleKind.UnaryExpression:
				foreach (var token in tokens.Where(token => token.Text is "!" or "~" or "+" or "-" or ")"))
					_ = tightAfter.Add(token.Span.Start);

				break;
		}

		foreach (var child in node.Children)
			Visit(child);
	}

	private void MarkAngles(IEnumerable<SyntaxToken> tokens, bool typedLiteral)
	{
		foreach (var token in tokens)
		{
			switch (token.Text)
			{
				case "<":
					if (!typedLiteral)
						_ = tightBefore.Add(token.Span.Start);
					_ = tightAfter.Add(token.Span.Start);

					break;
				case ">":
					_ = tightBefore.Add(token.Span.Start);
					if (typedLiteral)
						_ = tightAfter.Add(token.Span.Start);

					break;
			}
		}
	}
}
