using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Caching;

internal sealed record ParsedSource(SourceText Source, AstNode? Ast, IReadOnlyList<SyntaxDiagnostic> Diagnostics)
{
	public static ParsedSource From(ParseResult result) =>
		new(result.Source, AstBuilder.Build(result), result.Diagnostics);
}
