namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspPositionParams(LspDocumentIdentifier TextDocument, LspPosition Position);
