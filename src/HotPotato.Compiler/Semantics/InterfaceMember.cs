using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record InterfaceMember(
	AstNode Declaration,
	ValueTypeSymbol ReturnType,
	IReadOnlyList<ParameterSymbol> Parameters)
{
	public string Name => Declaration.Value!;
}
