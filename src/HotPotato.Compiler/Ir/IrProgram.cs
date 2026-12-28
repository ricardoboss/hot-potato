namespace HotPotato.Compiler.Ir;

public sealed record IrProgram(IReadOnlyList<IrFunction> Functions, IReadOnlyList<IrGlobal> Globals)
{
	public IReadOnlyList<IrComponent> Components { get; init; } = [];
}
