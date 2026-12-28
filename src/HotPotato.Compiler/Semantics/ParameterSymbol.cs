using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ParameterSymbol(
	string Name,
	PrimitiveType Type,
	AstNode Declaration,
	bool Named,
	AstNode? DefaultValue)
{
	public string DefaultKey(string function) => $"$parameter:{function}:{Name}";
}
