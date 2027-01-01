using HotPotato.Grammar;
using HotPotato.Syntax;

namespace HotPotato.Tooling.Formatting;

internal sealed class FormattingHints
{
	private readonly HashSet<int> tightBefore = [];
	private readonly HashSet<int> tightAfter = [];
	private readonly SortedDictionary<int, int> indentationChanges = new();

	public IEnumerable<KeyValuePair<int, int>> IndentationChanges => indentationChanges;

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
			case SyntaxRuleKind.Statement:
				MarkStatementBodies(node);

				break;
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

	private void MarkStatementBodies(SyntaxNode node)
	{
		for (var index = 1; index < node.Children.Count; index++)
		{
			var body = node.Children[index];
			if (body.RuleKind != SyntaxRuleKind.Statement || body.Children[0].RuleKind == SyntaxRuleKind.Block)
				continue;

			var preceding = node.Children[index - 1];
			if (preceding.Token?.Text == "else" && body.Children[0].Token?.Text == "if")
				continue;

			AddIndentationChange(preceding.Span.Start + preceding.Span.Length, 1);
			AddIndentationChange(body.Span.Start + body.Span.Length, -1);
		}
	}

	private void AddIndentationChange(int offset, int delta) =>
		indentationChanges[offset] = indentationChanges.GetValueOrDefault(offset) + delta;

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
