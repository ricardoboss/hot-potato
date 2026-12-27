using HotPotato.Syntax;

namespace HotPotato.Bytecode;

public sealed record BytecodeSourceLocation(int FunctionIndex, int Offset, SourceSpan Span);
