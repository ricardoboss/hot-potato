using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ComponentSymbol(string Name, AstNode Declaration, SourceScope? Scope)
{
	public string StateTypeName { get; init; } = Name;

	public SourceScope? StateScope { get; init; } = Scope;

	public Dictionary<string, ComponentFieldSymbol> Fields { get; } = new(StringComparer.Ordinal);

	public Dictionary<string, FunctionSymbol> Methods { get; } = new(StringComparer.Ordinal);
}
