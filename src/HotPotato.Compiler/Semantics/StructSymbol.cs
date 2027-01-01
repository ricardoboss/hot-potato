using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed class StructSymbol(string name)
{
	public string Name { get; } = name;

	public bool IsValueKey { get; init; }

	public Dictionary<string, StructField> Fields { get; } = new(StringComparer.Ordinal);

	public List<PrimitiveType> Layout { get; } = [];
	public List<InterfaceSymbol> Interfaces { get; } = [];
	public List<FunctionSymbol> StaticMembers { get; } = [];
}
