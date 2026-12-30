namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspCodeAction(string Title, string Kind, LspWorkspaceEdit Edit);
