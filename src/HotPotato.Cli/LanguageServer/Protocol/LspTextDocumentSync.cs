namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspTextDocumentSync(bool OpenClose, int Change, bool Save);
