namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspInlayHintParams(LspDocumentIdentifier TextDocument, LspRange Range);
