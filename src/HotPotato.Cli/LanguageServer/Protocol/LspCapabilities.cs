namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspCapabilities(
	string PositionEncoding,
	LspTextDocumentSync TextDocumentSync,
	bool CodeActionProvider,
	bool DefinitionProvider,
	bool ReferencesProvider,
	bool RenameProvider,
	bool HoverProvider,
	bool InlayHintProvider,
	bool DocumentSymbolProvider,
	LspTriggerOptions SignatureHelpProvider,
	LspTriggerOptions CompletionProvider);
