using HotPotato.Compiler.Types;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Ir;

public sealed record IrProgram(IReadOnlyList<IrFunction> Functions, IReadOnlyList<IrGlobal> Globals);

public sealed record IrGlobal(string Name, PrimitiveType Type, ulong Bits);

public sealed record IrSlot(int Index, PrimitiveType Type, string? Name = null);

public sealed record IrFunction(
    string Name,
    PrimitiveType ReturnType,
    IReadOnlyList<IrSlot> Parameters,
    IReadOnlyList<IrSlot> Slots,
    IReadOnlyList<IrBlock> Blocks,
    SourceSpan Span);

public sealed record IrBlock(int Id, IReadOnlyList<IrInstruction> Instructions, IrTerminator Terminator);

public enum BinaryOperator
{
    Add, Subtract, Multiply, Divide, Remainder,
    Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual
}
