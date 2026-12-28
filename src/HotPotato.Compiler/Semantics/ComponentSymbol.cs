using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ComponentSymbol(string Name, AstNode Declaration, SourceScope? Scope)
{
	public string StateTypeName { get; init; } = Name;

	public SourceScope? StateScope { get; init; } = Scope;

	public Dictionary<string, ComponentFieldSymbol> Fields { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, ComponentFieldSymbol> Configuration { get; } = new(StringComparer.Ordinal);
	public FunctionSymbol? Constructor { get; set; }

	public string ConfigurationDefault(ComponentFieldSymbol property) => $"$configuration:{Name}:{property.Field.Name}";

	public Dictionary<string, FunctionSymbol> Methods { get; } = new(StringComparer.Ordinal);
}
