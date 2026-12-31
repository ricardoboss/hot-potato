namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspRenameParams(LspDocumentIdentifier TextDocument, LspPosition Position, string NewName);
