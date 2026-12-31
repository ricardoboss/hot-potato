using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Semantics;

internal sealed class EnumSymbol(string name, bool isResult, PrimitiveType tag)
{
	public string Name { get; } = name;

	public string DisplayName { get; init; } = name;

	public bool IsResult { get; } = isResult;

	public PrimitiveType TagType { get; } = tag;

	public Dictionary<string, EnumCaseSymbol> Cases { get; } = new(StringComparer.Ordinal);

	public List<PrimitiveType> Layout { get; } = [tag];

	public bool IsOwned => Cases.Values.Any(member => member.Payload.Any(value => value.IsOwned));

	public int HandleOffset { get; set; }
}
