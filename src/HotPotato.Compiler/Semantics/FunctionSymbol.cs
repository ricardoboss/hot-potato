using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record FunctionSymbol(
	string Name,
	PrimitiveType ReturnType,
	IReadOnlyList<ParameterSymbol> Parameters,
	AstNode Declaration,
	AstNode Body,
	SourceScope? Scope = null,
	ComponentSymbol? Component = null)
{
	public byte? ExternalEffects { get; init; }

	public bool EntryPoint { get; init; }
}
