namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspSignatureInformation(
	string Label,
	LspParameterInformation[] Parameters,
	LspMarkup? Documentation,
	int? ActiveParameter);
