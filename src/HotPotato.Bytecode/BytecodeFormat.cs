namespace HotPotato.Bytecode;

public static class BytecodeFormat
{
	public const ushort Version = 2;

	public static ReadOnlySpan<byte> Magic => "HPBC"u8;
}
