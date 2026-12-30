namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspCompletionItem(
	string Label,
	int Kind,
	string? Detail = null,
	LspMarkup? Documentation = null,
	LspTextEdit? TextEdit = null,
	LspTextEdit[]? AdditionalTextEdits = null);
