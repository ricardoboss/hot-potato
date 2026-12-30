namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspWorkspaceEdit(Dictionary<string, LspTextEdit[]> Changes);
