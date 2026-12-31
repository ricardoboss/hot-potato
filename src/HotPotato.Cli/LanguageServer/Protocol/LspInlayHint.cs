namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record LspInlayHint(LspPosition Position, string Label, bool PaddingRight);
