using Antlr4.Runtime;
using HotPotato.Grammar;

namespace HotPotato.Syntax;

public sealed class HotPotatoParserService
{
    public ParseResult Parse(string text, string? path = null)
    {
        var source = new SourceText(text, path);
        var diagnostics = new List<SyntaxDiagnostic>();
        var listener = new SyntaxErrorListener(source, diagnostics);
        var lexer = new HotPotatoLexer(new AntlrInputStream(text));
        lexer.RemoveErrorListeners();
        lexer.AddErrorListener(listener);
        var tokenStream = new CommonTokenStream(lexer);
        tokenStream.Fill();

        var parser = new HotPotatoParser(tokenStream);
        parser.RemoveErrorListeners();
        parser.AddErrorListener(listener);
        var root = parser.compilationUnit();
        var builder = new SyntaxTreeBuilder(source, parser);
        var tokens = tokenStream.GetTokens().Select(builder.Token).ToArray();
        return new ParseResult(source, builder.Build(root), tokens, diagnostics.ToArray());
    }
}
