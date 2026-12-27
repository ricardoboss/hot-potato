using Antlr4.Runtime;
using HotPotato.Grammar;

namespace HotPotato.Syntax;

public sealed class HotPotatoParserService
{
    public TokenizationResult Tokenize(string text, string? path = null)
    {
        var source = new SourceText(text, path);
        var diagnostics = new List<SyntaxDiagnostic>();
        var (_, tokens) = Lex(source, diagnostics);
        return new TokenizationResult(source, tokens, diagnostics.ToArray());
    }

    public ParseResult Parse(string text, string? path = null)
    {
        var source = new SourceText(text, path);
        var diagnostics = new List<SyntaxDiagnostic>();
        var (tokenStream, tokens) = Lex(source, diagnostics);

        var parser = new HotPotatoParser(tokenStream);
        parser.RemoveErrorListeners();
        parser.AddErrorListener(new SyntaxErrorListener(source, diagnostics));
        var root = parser.compilationUnit();
        var builder = new SyntaxTreeBuilder(source, parser);
        var tree = builder.Build(root);
        if (diagnostics.Count == 0)
            GenericConstraintValidator.Validate(tree, diagnostics);
        return new ParseResult(source, tree, tokens, diagnostics.ToArray());
    }

    private static (CommonTokenStream Stream, SyntaxToken[] Tokens) Lex(SourceText source, List<SyntaxDiagnostic> diagnostics)
    {
        var lexer = new HotPotatoLexer(new AntlrInputStream(source.Text));
        lexer.RemoveErrorListeners();
        lexer.AddErrorListener(new SyntaxErrorListener(source, diagnostics));
        var stream = new CommonTokenStream(lexer);
        stream.Fill();
        var factory = new SyntaxTokenFactory(source, lexer.Vocabulary);
        var tokens = stream.GetTokens().Select(factory.Create).ToArray();
        LiteralValidator.Validate(source, tokens, diagnostics);
        return (stream, tokens);
    }
}
