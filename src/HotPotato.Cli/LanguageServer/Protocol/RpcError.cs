namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record RpcError(int Code, string Message);
