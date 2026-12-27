using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Ir;

public sealed record IrSlot(int Index, PrimitiveType Type, string? Name = null);
