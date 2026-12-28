using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ComponentEventSymbol(
	string Name,
	int Index,
	ValueTypeSymbol Payload,
	bool Coalescing,
	AstNode Declaration);
