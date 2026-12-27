using Antlr4.Runtime;

namespace HotPotato.Syntax;

internal sealed class SyntaxTokenFactory(SourceText source, IVocabulary vocabulary)
{
    public SyntaxToken Create(IToken token)
    {
        var span = token.StartIndex < 0
            ? source.SpanAt(token.Line, token.Column + 1, 0)
            : source.Span(token.StartIndex, Math.Max(0, token.StopIndex - token.StartIndex + 1));
        var kind = token.Type == TokenConstants.EOF ? "EOF" : vocabulary.GetDisplayName(token.Type);
        return new SyntaxToken(kind, token.Text ?? "", span, token.Channel != TokenConstants.DefaultChannel);
    }
}
