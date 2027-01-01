using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed record EditorDocumentSymbol(
	string Name,
	AstKind Kind,
	SourceSpan Span,
	SourceSpan Selection,
	IReadOnlyList<EditorDocumentSymbol> Children);
