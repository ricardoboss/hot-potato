namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspInlayHint(LspPosition Position, string Label, int? Kind, bool PaddingRight);
