namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspPublishDiagnosticsParams(string Uri, int? Version, LspDiagnostic[] Diagnostics);
