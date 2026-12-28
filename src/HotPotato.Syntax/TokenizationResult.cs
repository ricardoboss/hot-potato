namespace HotPotato.Syntax;

public sealed record TokenizationResult(
	SourceText Source,
	IReadOnlyList<SyntaxToken> Tokens,
	IReadOnlyList<SyntaxDiagnostic> Diagnostics)
{
	public bool Succeeded => Diagnostics.Count == 0;
}
