namespace HotPotato.Compiler;

public sealed record CompletionSymbol(
	string Name,
	CompletionKind Kind,
	string? Detail = null,
	string? ImportNamespace = null,
	EditorDefinition? Definition = null);
