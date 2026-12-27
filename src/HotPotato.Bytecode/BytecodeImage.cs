namespace HotPotato.Bytecode;

public sealed record BytecodeImage(byte[] Bytes, IReadOnlyList<BytecodeSourceLocation> SourceMap);
