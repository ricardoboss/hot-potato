namespace HotPotato.Compiler;

public sealed record EditorSignature(
	string Label,
	IReadOnlyList<EditorParameter> Parameters,
	int? ActiveParameter,
	EditorDefinition? Definition);
