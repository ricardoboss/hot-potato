using Blism.Core;
using HotPotato.Tooling;

namespace HotPotato.Website.Content;

internal sealed class HotPotatoBlismStyleMapper : ITokenStyleMapper<SyntaxHighlightKind>
{
	public StyleTokenType MapTokenType(SyntaxHighlightKind tokenType) => tokenType switch
	{
		SyntaxHighlightKind.Comment => StyleTokenType.Comment,
		SyntaxHighlightKind.Keyword => StyleTokenType.Keyword,
		SyntaxHighlightKind.Number => StyleTokenType.Number,
		SyntaxHighlightKind.String => StyleTokenType.String,
		SyntaxHighlightKind.Punctuation => StyleTokenType.Punctuation,
		_ => StyleTokenType.Identifier,
	};
}
