using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Ir;

public sealed record IrEvent(string Name, IReadOnlyList<PrimitiveType> Payload, bool Coalescing);
