namespace HotPotato.Cli.LanguageServer.Protocol;

internal sealed record RpcNotification<T>(string Method, T Params)
{
	public string Jsonrpc => LspProtocol.JsonRpcVersion;
}
