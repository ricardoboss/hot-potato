using Antlr4.Runtime;

namespace HotPotato.Syntax;

internal sealed class SyntaxErrorListener(SourceText source, List<SyntaxDiagnostic> diagnostics)
    : BaseErrorListener, IAntlrErrorListener<int>
{
    public override void SyntaxError(TextWriter output, IRecognizer recognizer, IToken offendingSymbol,
        int line, int charPositionInLine, string msg, RecognitionException e)
    {
        var span = offendingSymbol.StartIndex >= 0
            ? source.Span(offendingSymbol.StartIndex, Math.Max(0, offendingSymbol.StopIndex - offendingSymbol.StartIndex + 1))
            : source.SpanAt(line, charPositionInLine + 1, 0);
        diagnostics.Add(new SyntaxDiagnostic("HP1002", msg, span));
    }

    public void SyntaxError(TextWriter output, IRecognizer recognizer, int offendingSymbol,
        int line, int charPositionInLine, string msg, RecognitionException e)
    {
        diagnostics.Add(new SyntaxDiagnostic("HP1001", msg, source.SpanAt(line, charPositionInLine + 1)));
    }
}
