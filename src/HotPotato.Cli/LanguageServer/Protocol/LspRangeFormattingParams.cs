namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspRangeFormattingParams(LspDocumentIdentifier TextDocument, LspRange Range);
