namespace HotPotato.Compiler.Ir;

public sealed record IrComponent(
	string Name,
	IReadOnlyList<IrField> Fields,
	IReadOnlyList<string> Methods,
	byte[] CodeIdentity)
{
	public byte[]? LayoutIdentity { get; init; }

	public IReadOnlyList<IrField> Configuration { get; init; } = [];
	public IReadOnlyList<IrEvent> Events { get; init; } = [];

	public IReadOnlyList<IrFunction> DebugGetters { get; init; } = [];
}
