using System.Text;
using System.Text.Encodings.Web;
using HotPotato.Grammar;
using HotPotato.Syntax;

namespace HotPotato.Tooling;

public static class HtmlSyntaxHighlighter
{
	public static string Render(string source)
	{
		var builder = new StringBuilder();
		var offset = 0;

		foreach (var token in new HotPotatoParserService().Tokenize(source)
			         .Tokens.Where(token => token.Kind != SyntaxTokenKind.Eof))
		{
			if (token.Span.Start > offset)
				_ = builder.Append(HtmlEncoder.Default.Encode(source[offset..token.Span.Start]));

			var text = HtmlEncoder.Default.Encode(source.Substring(token.Span.Start, token.Span.Length));
			var kind = SyntaxHighlighting.Classify(token);
			_ = builder.Append(kind == SyntaxHighlightKind.Plain
				? text
				: $"<span class=\"token-{kind.ToString().ToLowerInvariant()}\">{text}</span>");
			offset = token.Span.Start + token.Span.Length;
		}

		if (offset < source.Length)
			_ = builder.Append(HtmlEncoder.Default.Encode(source[offset..]));

		return builder.ToString();
	}
}
