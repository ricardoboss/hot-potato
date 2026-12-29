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

		return new TokenizationResult(source, tokens, [.. diagnostics]);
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
		var builder = new SyntaxTreeBuilder(source);
		var tree = builder.Build(root);
		if (diagnostics.Count == 0)
			GenericConstraintValidator.Validate(tree, diagnostics);

		return new ParseResult(source, tree, tokens, [.. diagnostics]);
	}

	/// <summary>Parse an existing expression fragment for editor queries.</summary>
	public ParseResult ParseExpression(string text, string? path = null)
	{
		var source = new SourceText(text, path);
		var diagnostics = new List<SyntaxDiagnostic>();
		var (stream, tokens) = Lex(source, diagnostics);
		var parser = new HotPotatoParser(stream);
		parser.RemoveErrorListeners();
		parser.AddErrorListener(new SyntaxErrorListener(source, diagnostics));
		var root = parser.expression();
		if (stream.LA(1) != TokenConstants.EOF)
			diagnostics.Add(
				new("HP1002", "Unexpected token after expression.", source.Span(stream.LT(1).StartIndex, 1)));

		return new(source, new SyntaxTreeBuilder(source).Build(root), tokens, [.. diagnostics]);
	}

	private static (CommonTokenStream Stream, SyntaxToken[] Tokens) Lex(SourceText source,
		List<SyntaxDiagnostic> diagnostics)
	{
		var lexer = new HotPotatoLexer(new AntlrInputStream(source.Text));
		lexer.RemoveErrorListeners();
		lexer.AddErrorListener(new SyntaxErrorListener(source, diagnostics));
		var stream = new CommonTokenStream(lexer);
		stream.Fill();
		var factory = new SyntaxTokenFactory(source);
		var tokens = stream.GetTokens().Select(factory.Create).ToArray();
		LiteralValidator.Validate(source, tokens, diagnostics);

		return (stream, tokens);
	}
}
