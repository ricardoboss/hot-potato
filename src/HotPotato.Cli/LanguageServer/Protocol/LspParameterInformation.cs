namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspParameterInformation(string Label, LspMarkup? Documentation = null);
