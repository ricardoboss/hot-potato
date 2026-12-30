namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspCodeActionParams(
	LspDocumentIdentifier TextDocument,
	LspRange Range,
	LspCodeActionContext? Context = null);
