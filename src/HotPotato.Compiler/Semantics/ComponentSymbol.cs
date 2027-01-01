using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record ComponentSymbol(string Name, AstNode Declaration, SourceScope? Scope)
{
	public string StateTypeName { get; init; } = Name;

	public SourceScope? StateScope { get; init; } = Scope;

	public Dictionary<string, ComponentFieldSymbol> Fields { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, ConfigurationPropertySymbol> Configuration { get; } = new(StringComparer.Ordinal);
	public Dictionary<string, ComponentEventSymbol> Events { get; } = new(StringComparer.Ordinal);
	public FunctionSymbol? Constructor { get; set; }

	public string ConfigurationDefault(ConfigurationPropertySymbol property) =>
		$"$configuration:{Name}:{property.Name}";

	public string ConfigurationDefault(ConfigurationPropertySymbol property, int word) =>
		$"{ConfigurationDefault(property)}:{word}";

	public string StateMemberName(string name) => $"{StateTypeName}.{name}";

	public Dictionary<string, FunctionSymbol> Methods { get; } = new(StringComparer.Ordinal);
	public List<FunctionSymbol> SpecializedMethods { get; } = [];
}
