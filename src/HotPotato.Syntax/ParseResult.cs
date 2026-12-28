namespace HotPotato.Syntax;

public sealed record ParseResult(
	SourceText Source,
	SyntaxNode Root,
	IReadOnlyList<SyntaxToken> Tokens,
	IReadOnlyList<SyntaxDiagnostic> Diagnostics)
{
	public bool Succeeded => Diagnostics.Count == 0;
}
