namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspDocumentSymbol(
	string Name,
	int Kind,
	LspRange Range,
	LspRange SelectionRange,
	LspDocumentSymbol[] Children);
