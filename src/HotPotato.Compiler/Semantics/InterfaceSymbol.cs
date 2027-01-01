namespace HotPotato.Compiler.Semantics;

internal sealed record InterfaceSymbol(
	string Name,
	IReadOnlyList<InterfaceSymbol> Bases,
	IReadOnlyList<InterfaceMember> Members,
	IReadOnlyList<GenericTypeParameter> Requirements)
{
	public IEnumerable<InterfaceSymbol> Contracts()
	{
		yield return this;

		foreach (var basis in Bases)
		foreach (var contract in basis.Contracts())
			yield return contract;
	}
}
