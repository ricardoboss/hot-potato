namespace HotPotato.Syntax;

public sealed record SyntaxDiagnostic(string Code, string Message, SourceSpan Span)
{
	public bool IsWarning { get; init; }
}
