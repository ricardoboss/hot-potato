namespace HotPotato.Compiler.Semantics;

internal sealed record StructField(
	string Name,
	ValueTypeSymbol Type,
	int Offset,
	bool Public,
	bool Writable,
	bool Initializable);
