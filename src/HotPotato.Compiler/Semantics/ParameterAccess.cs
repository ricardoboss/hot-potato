namespace HotPotato.Compiler.Semantics;

internal enum ParameterAccess
{
	Copy,
	Move,
	Borrow,
	BorrowMutable,
}
