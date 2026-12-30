namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspCodeActionContext(string[]? Only = null);
