namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspInitializeResult(LspCapabilities Capabilities, LspServerInfo ServerInfo);
