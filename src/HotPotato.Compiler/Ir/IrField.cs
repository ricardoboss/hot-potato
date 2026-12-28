using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Ir;

public sealed record IrField(int Index, string Name, PrimitiveType Type, ulong InitialBits = 0);
