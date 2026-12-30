namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspDidChangeParams(LspVersionedDocument TextDocument, LspContentChange[] ContentChanges);
