using Blism.Core;
using HotPotato.Grammar;
using HotPotato.Syntax;
using HotPotato.Tooling;

namespace HotPotato.Website.Content;

internal sealed class HotPotatoBlismTokenizer : ITokenizer<SyntaxHighlightKind>
{
	public IEnumerable<Blism.Core.SyntaxToken<SyntaxHighlightKind>> Tokenize(string code)
	{
		var offset = 0;

		foreach (var token in new HotPotatoParserService().Tokenize(code)
			         .Tokens.Where(token => token.Kind != SyntaxTokenKind.Eof))
		{
			if (token.Span.Start > offset)
				yield return new()
				{
					Type = SyntaxHighlightKind.Plain,
					Value = code[offset..token.Span.Start],
				};

			yield return new()
			{
				Type = SyntaxHighlighting.Classify(token),
				Value = code.Substring(token.Span.Start, token.Span.Length),
			};
			offset = token.Span.Start + token.Span.Length;
		}

		if (offset < code.Length)
			yield return new()
			{
				Type = SyntaxHighlightKind.Plain,
				Value = code[offset..],
			};
	}
}
