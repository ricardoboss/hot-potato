namespace HotPotato.Compiler.Semantics;

[Flags]
internal enum GenericTypeConstraint
{
	None = 0,
	Copyable = 1 << 0,
	Defaultable = 1 << 1,
	Class = 1 << 2,
	Struct = 1 << 3,
	Enum = 1 << 4,
}
