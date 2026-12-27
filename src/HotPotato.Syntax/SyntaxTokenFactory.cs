using Antlr4.Runtime;
using HotPotato.Grammar;

namespace HotPotato.Syntax;

internal sealed class SyntaxTokenFactory(SourceText source)
{
	public SyntaxToken Create(IToken token)
	{
		var span = token.StartIndex < 0
			? source.SpanAt(token.Line, token.Column + 1, 0)
			: source.Span(token.StartIndex, Math.Max(0, token.StopIndex - token.StartIndex + 1));

		return new((SyntaxTokenKind)token.Type, token.Text ?? "", span, token.Channel != TokenConstants.DefaultChannel);
	}
}
