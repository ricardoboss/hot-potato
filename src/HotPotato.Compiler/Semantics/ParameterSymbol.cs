using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ParameterSymbol(
	string Name,
	ValueTypeSymbol Type,
	AstNode Declaration,
	bool Named,
	AstNode? DefaultValue,
	ParameterAccess Access = ParameterAccess.Copy)
{
	public string DefaultKey(string function) => $"$parameter:{function}:{Name}";
}
