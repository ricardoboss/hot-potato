namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspDiagnostic(
	LspRange Range,
	int Severity,
	string Code,
	string Message,
	int[]? Tags = null,
	string Source = "Hot Potato");
