namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspReferenceParams(
	LspDocumentIdentifier TextDocument,
	LspPosition Position,
	LspReferenceContext Context);
