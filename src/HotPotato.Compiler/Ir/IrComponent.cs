namespace HotPotato.Compiler.Ir;

public sealed record IrComponent(
	string Name,
	IReadOnlyList<IrField> Fields,
	IReadOnlyList<string> Methods,
	byte[] CodeIdentity)
{
	public IReadOnlyList<IrField> Configuration { get; init; } = [];
}
