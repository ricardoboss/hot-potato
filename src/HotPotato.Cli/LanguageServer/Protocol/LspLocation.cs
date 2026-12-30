namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspLocation(string Uri, LspRange Range);
