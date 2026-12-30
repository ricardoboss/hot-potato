namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspDocumentItem(string Uri, int Version, string Text, string? LanguageId = null);
