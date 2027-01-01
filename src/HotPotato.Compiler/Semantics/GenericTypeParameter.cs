namespace HotPotato.Compiler.Semantics;

internal sealed record GenericTypeParameter(
	string Name,
	GenericTypeConstraint Constraints,
	IReadOnlyList<InterfaceSymbol>? Interfaces = null);
