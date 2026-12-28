using HotPotato.Compiler.Types;

namespace HotPotato.Compiler.Ir;

public sealed record IrInitializer(string ErrorType, PrimitiveType Tag, IReadOnlyList<string> Cases);
