using HotPotato.Syntax;

namespace HotPotato.Compiler;

public sealed record EditorFunctionEffect(
	SourceSpan Span,
	bool MayBlock,
	bool ExplicitMayBlock,
	IReadOnlyList<string> Guarantees);
