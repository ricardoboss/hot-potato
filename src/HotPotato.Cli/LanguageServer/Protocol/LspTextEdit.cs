namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspTextEdit(LspRange Range, string NewText);
