using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Ir;

public sealed record IrGlobal(string Name, PrimitiveType Type, ulong Bits);
