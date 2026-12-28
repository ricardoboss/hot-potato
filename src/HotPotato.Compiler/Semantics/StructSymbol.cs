using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed class StructSymbol(string name)
{
	public string Name { get; } = name;

	public Dictionary<string, StructField> Fields { get; } = new(StringComparer.Ordinal);

	public List<PrimitiveType> Layout { get; } = [];
}
