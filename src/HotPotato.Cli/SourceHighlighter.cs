using HotPotato.Grammar;
using System.Text;
using HotPotato.Syntax;
using Spectre.Console;

namespace HotPotato.Cli;

internal static class SourceHighlighter
{
	public static string Render(TokenizationResult source)
	{
		var builder = new StringBuilder();
		var offset = 0;

		foreach (var token in source.Tokens.Where(token => token.Kind != SyntaxTokenKind.Eof))
		{
			if (token.Span.Start > offset)
				_ = builder.Append("[red]").Append(Markup.Escape(source.Source.Text[offset..token.Span.Start])).Append("[/]");
			var text = Markup.Escape(source.Source.Text.Substring(token.Span.Start, token.Span.Length));
			var color = Color(token);
			_ = builder.Append(color is null ? text : $"[{color}]{text}[/]");
			offset = token.Span.Start + token.Span.Length;
		}

		if (offset < source.Source.Text.Length)
			_ = builder.Append(Markup.Escape(source.Source.Text[offset..]));

		return builder.ToString();
	}

	internal static string RenderRange(TokenizationResult source, int start, int length)
	{
		var end = start + length;
		var offset = start;
		var builder = new StringBuilder();
		foreach (var token in source.Tokens.Where(token => token.Span.Start < end && token.Span.Start + token.Span.Length > start))
		{
			var tokenStart = Math.Max(start, token.Span.Start);
			var tokenEnd = Math.Min(end, token.Span.Start + token.Span.Length);
			if (tokenStart > offset)
				_ = builder.Append(Markup.Escape(DiagnosticRenderer.ExpandTabs(source.Source.Text[offset..tokenStart])));
			var text = Markup.Escape(DiagnosticRenderer.ExpandTabs(source.Source.Text[tokenStart..tokenEnd]));
			var color = Color(token);
			_ = builder.Append(color is null ? text : $"[{color}]{text}[/]");
			offset = tokenEnd;
		}

		if (offset < end)
			_ = builder.Append(Markup.Escape(DiagnosticRenderer.ExpandTabs(source.Source.Text[offset..end])));

		return builder.ToString();
	}

	private static string? Color(SyntaxToken token) => token.Kind switch
	{
		SyntaxTokenKind.LineComment or SyntaxTokenKind.BlockComment => "grey",
		SyntaxTokenKind.String or SyntaxTokenKind.Character or SyntaxTokenKind.InterpolatedString => "green",
		SyntaxTokenKind.Number => "yellow",
		SyntaxTokenKind.Identifier or SyntaxTokenKind.Whitespace => null,
		_ when token.Text.Length > 0 && char.IsLetter(token.Text[0]) => "blue",
		_ => "grey",
	};
}
