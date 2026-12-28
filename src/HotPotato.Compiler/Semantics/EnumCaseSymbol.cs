namespace HotPotato.Compiler.Semantics;

internal sealed record EnumCaseSymbol(string Name, int Tag, IReadOnlyList<ValueTypeSymbol> Payload)
{
	public int ByteCount => Payload.Sum(value => value.ByteCount);
}
