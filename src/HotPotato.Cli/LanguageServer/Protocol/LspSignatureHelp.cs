namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspSignatureHelp(
	LspSignatureInformation[] Signatures,
	int ActiveSignature,
	int? ActiveParameter);
