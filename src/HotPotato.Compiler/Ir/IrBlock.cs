namespace HotPotato.Compiler.Ir;

public sealed record IrBlock(int Id, IReadOnlyList<IrInstruction> Instructions, IrTerminator Terminator);
