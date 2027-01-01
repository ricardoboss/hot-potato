using HotPotato.Grammar;
using System.Text;
using System.Text.RegularExpressions;
using HotPotato.Syntax;

namespace HotPotato.Tooling.Formatting;

/// <summary>
/// Normalize horizontal whitespace and indentation without rewriting tokens, comments or line breaks.
/// </summary>
public static partial class SourceFormatter
{
	[GeneratedRegex("\r\n|\r|\n")]
	private static partial Regex Newlines();

	public static string? Format(ParseResult result)
	{
		if (!result.Succeeded)
			return null;

		var hints = new FormattingHints(result.Root);
		var output = new StringBuilder();
		var indentation = 0;
		var bodyIndentation = 0;
		using var changes = hints.IndentationChanges.GetEnumerator();
		var hasChange = changes.MoveNext();
		var lineStart = true;
		SyntaxToken? previous = null;

		foreach (var token in result.Tokens)
		{
			if (token.Kind == SyntaxTokenKind.Eof)
				break;

			if (token.Kind == SyntaxTokenKind.Whitespace)
			{
				foreach (Match newline in Newlines().Matches(token.Text))
				{
					_ = output.Append(newline.Value);
					lineStart = true;
					previous = null;
				}

				continue;
			}

			while (hasChange && changes.Current.Key <= token.Span.Start)
			{
				bodyIndentation += changes.Current.Value;
				hasChange = changes.MoveNext();
			}

			if (token.Text == "}")
				indentation = Math.Max(0, indentation - 1);

			if (lineStart)
				_ = output.Append(' ', (indentation + bodyIndentation + (token.Text == "where" ? 1 : 0)) * 4);
			else if (previous is not null && TokenSpacing.NeedsSpace(previous, token, hints))
				_ = output.Append(' ');

			_ = output.Append(token.Text);
			lineStart = token.Text.EndsWith('\n') || token.Text.EndsWith('\r');
			previous = lineStart ? null : token;

			if (token.Text == "{")
				indentation++;
		}

		var formatted = output.ToString();
		var check = new HotPotatoParserService().Tokenize(formatted);

		return check.Succeeded && Significant(result.Tokens).SequenceEqual(Significant(check.Tokens))
			? formatted
			: null;
	}

	private static IEnumerable<(SyntaxTokenKind Kind, string Text)> Significant(IReadOnlyList<SyntaxToken> tokens) =>
		tokens.Where(token => token.Kind != SyntaxTokenKind.Whitespace).Select(token => (token.Kind, token.Text));
}
