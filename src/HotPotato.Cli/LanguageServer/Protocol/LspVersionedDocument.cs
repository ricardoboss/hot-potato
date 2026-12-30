namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspVersionedDocument(string Uri, int Version);
