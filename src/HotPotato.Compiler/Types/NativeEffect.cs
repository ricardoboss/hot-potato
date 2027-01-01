namespace HotPotato.Compiler.Types;

[Flags]
public enum NativeEffect : byte
{
	None = 0,
	Pure = 1 << 0,
	ReadOnly = 1 << 1,
	NoAlloc = 1 << 2,
	MayBlock = 1 << 3,
}
