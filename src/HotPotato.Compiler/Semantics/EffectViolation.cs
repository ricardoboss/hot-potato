namespace HotPotato.Compiler.Semantics;

[Flags]
internal enum EffectViolation
{
	None = 0,
	Mutation = 1,
	Impure = 2,
	Allocation = 4,
	Blocking = 8,
	Unknown = 16,
	All = Mutation | Impure | Allocation | Blocking | Unknown,
}
