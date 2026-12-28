using HotPotato.Grammar;
using HotPotato.Syntax;

namespace HotPotato.Tooling;

public static class SyntaxHighlighting
{
	public static SyntaxHighlightKind Classify(SyntaxToken token) => token.Kind switch
	{
		SyntaxTokenKind.LineComment or SyntaxTokenKind.BlockComment => SyntaxHighlightKind.Comment,
		SyntaxTokenKind.String or SyntaxTokenKind.Character or SyntaxTokenKind.InterpolatedString => SyntaxHighlightKind
			.String,
		SyntaxTokenKind.Number => SyntaxHighlightKind.Number,
		SyntaxTokenKind.Identifier or SyntaxTokenKind.Whitespace => SyntaxHighlightKind.Plain,
		_ when token.Text.Length > 0 && char.IsLetter(token.Text[0]) => SyntaxHighlightKind.Keyword,
		_ => SyntaxHighlightKind.Punctuation,
	};
}
